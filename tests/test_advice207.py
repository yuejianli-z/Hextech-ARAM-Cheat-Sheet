"""Offline advisor wake-up, shutdown, and hero lookup contract."""
import ast
from contextlib import closing
import json
import os
from pathlib import Path
import tempfile
import time
import unittest
from unittest.mock import Mock, patch

import live_advisor
import live_feed
from event_journal import DetectorJournal


WATCH = Path(live_feed.__file__).with_name('watch_slots.py')


def detector_log(path, signal):
    tree = ast.parse(WATCH.read_text('utf8'))
    log = next(n for n in tree.body if isinstance(n, ast.FunctionDef) and n.name == 'log')
    scope = dict(advice_signal=signal, OUT=str(path), json=json, slot_journal=DetectorJournal(path, Mock()))
    exec(compile(ast.Module(body=[log], type_ignores=[]), str(WATCH), 'exec'), scope)
    return scope['log']


class Advice207(unittest.TestCase):
    def test_complete_records_before_notify(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp)/'rows'
            signal = Mock()
            actual = []
            def check():
                data = path.read_bytes()
                self.assertTrue(data.endswith(b'\n'))
                actual.append(json.loads(data.splitlines()[-1])['event'])
            signal.notify.side_effect = check
            publish = detector_log(path, signal)
            required = ['game_ready', 'choice_observation', 'headliner', 'game_end']
            for event in required:
                publish(dict(event=event, caption='英雄'))
                publish(dict(t=4, m='idle'))
                publish(dict(t=5, page_visible=True))
            publish(dict(event='stopped'))
            self.assertEqual(actual, required)

    def test_real_auto_reset_isolation_and_release(self):
        # No live channel or window. Use two handles and a separate session.
        if os.name != 'nt':
            with patch.object(live_feed.time, 'sleep') as sleep:
                live_feed.OfferSignal().wait(.1)
                sleep.assert_called_once_with(.1)
            return
        with patch.dict(os.environ, {live_feed.ENV: os.urandom(16).hex()}), \
                closing(live_feed.OfferSignal()) as sender, closing(live_feed.OfferSignal()) as reader:
            with patch.dict(os.environ, {live_feed.ENV: os.urandom(16).hex()}), \
                    closing(live_feed.OfferSignal()) as unrelated:
                self.assertTrue(sender.handle and reader.handle and unrelated.handle)
                self.assertNotEqual(reader.handle, sender.handle)
                api = reader.api
                for _ in range(3):
                    sender.notify()
                self.assertEqual(api.WaitForSingleObject(unrelated.handle, 0), api.WAIT_TIMEOUT)
                self.assertEqual(api.WaitForSingleObject(reader.handle, 0), api.WAIT_OBJECT_0)
                self.assertEqual(api.WaitForSingleObject(reader.handle, 0), api.WAIT_TIMEOUT)
                sender.notify()
                reader.wait(.025)
                self.assertEqual(api.WaitForSingleObject(reader.handle, 0), api.WAIT_TIMEOUT)
        for item in (sender, reader, unrelated):
            item.close()
            item.notify()
            self.assertIsNone(item.handle)

    def test_heartbeat_fallback_unavailable_and_replay(self):
        with patch.object(live_feed.time, 'sleep') as sleep:
            for token, enabled in [('', True), ('a'*32, False), ('bad', True)]:
                with patch.dict(os.environ, {live_feed.ENV: token}):
                    signal = live_feed.OfferSignal(enabled=enabled)
                    self.assertIsNone(signal.handle)
                    signal.notify()
                    signal.wait(.025)
                    sleep.assert_called_with(.025)
                    signal.wait(.1)
                    sleep.assert_called_with(.1)
            self.assertEqual(sleep.call_count, 6)

    def test_broken_wait_or_send_does_not_break_reader(self):
        for op in ['wait','notify']:
            signal = live_feed.OfferSignal(enabled=False)
            signal.api, signal.handle = Mock(), 42
            signal.api.WaitForSingleObject.side_effect = OSError()
            signal.api.SetEvent.side_effect = OSError()
            with patch.object(live_feed.time, 'sleep') as sleep:
                if op == 'notify':
                    signal.notify()
                signal.wait(.025)
                sleep.assert_called_once_with(.025)
                signal.close()
                signal.api.CloseHandle.assert_called_once_with(42)
                self.assertIsNone(signal.handle)

    def test_coalescing_does_not_drop_rows_across_limit(self):
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp)/'rows'
            with patch.object(live_advisor, 'STOP', str(path.with_name('STOP'))):
                publish = detector_log(path, Mock())
                publish(dict(event='game_end', seq=-1))
                rows = live_advisor.detector_rows(str(path), False)
                self.assertIsNone(next(rows))
                for i in range(130):
                    publish(dict(event='game_ready', t=i, seq=i))
                self.assertEqual([next(rows)['seq'] for _ in range(130)], list(range(130)))
                self.assertIsNone(next(rows))
                Path(live_advisor.STOP).touch()
                self.assertIsNone(next(rows, None))

    def test_managed_worker_obeys_stop_beyond_twelve_hours(self):
        tree = ast.parse(WATCH.read_text('utf8'))
        end = next(n.value for n in tree.body if isinstance(n, ast.Assign) and
                   getattr(n.targets[0], 'id', None) == 'END')
        condition = next(n.test for n in ast.walk(tree) if isinstance(n, ast.While)
                         and any(getattr(m, 'id', None) == 'END' for m in ast.walk(n.test)))
        for managed in (True, False):
            scope = dict(time=Mock(), live_feed=Mock(), os=Mock(), STOP='only-in-test')
            scope['live_feed'].managed.return_value = managed
            scope['time'].monotonic.return_value = 100
            scope['os'].path.exists.return_value = False
            scope['END'] = eval(compile(ast.Expression(end), str(WATCH), 'eval'), scope)
            test = compile(ast.Expression(condition), str(WATCH), 'eval')
            self.assertTrue(eval(test, scope))
            scope['time'].monotonic.return_value += 13*3600
            self.assertEqual(eval(test, scope), managed)
            scope['os'].path.exists.return_value = True
            self.assertFalse(eval(test, scope))

    def test_supervisor_closes_its_files_and_shares_session(self):
        import start
        with tempfile.TemporaryDirectory() as temp:
            path = Path(temp)
            opened, tokens = [], []
            def spawn(cmd, **opts):
                stream = opts['stdout']
                self.assertFalse(stream.closed)
                self.assertIs(stream, opts['stderr'])
                self.assertTrue(all(f.closed for f in opened))
                opened.append(stream)
                tokens.append((opts['env'] or {}).get(live_feed.ENV))
                self.assertEqual(opts['creationflags'], start.CREATE_NO_WINDOW)
                return Mock(pid=1000+len(opened))
            def finish(_):
                (path/'STOP').touch()
            with patch.multiple(start, OUT=temp, LOCK=str(path/'pid'), STOP=str(path/'STOP'),
                                write_health=Mock(), log=Mock()), \
                    patch.object(start.subprocess, 'Popen', spawn), patch.object(start.time, 'sleep', finish):
                self.assertEqual(start._run(), 0)
            self.assertEqual(len(opened), 4)
            self.assertTrue(all(f.closed for f in opened))
            self.assertEqual(tokens, [tokens[0], tokens[0], None, tokens[0]])
            self.assertRegex(tokens[0], '^[a-f0-9]{32}$')

    def test_ambiguous_alias_or_name_cannot_identify_the_hero(self):
        heroes = [dict(id=1, name='乙', alias='Beta'), dict(id=2, name='甲', alias='Alpha'),
                  dict(id=3, name='乙', alias='alpha'), dict(id=1, name='乙', alias='Beta')]
        index = live_advisor._hero_lookup(heroes)
        # Catalog order cannot disambiguate two IDs that share the same key.
        for alias, name in [('game_aLpHa', '乙'), ('game_aLpHa', None), ('', '乙')]:
            with self.subTest(alias=alias, name=name):
                data = self._live(rawChampionName=alias, championName=name)
                self.assertIsNone(live_advisor.hero_from_live(data, heroes)[0])
                self.assertIsNone(live_advisor.hero_from_live(data, index, indexed=True)[0])
        # Repeated rows for the same ID are still a unique match.
        for alias, name, result in [('game_bEtA', None, (1, '乙')), ('', '甲', (2, '甲')),
                                    (None, '丙', (None, '丙')), ('', None, (None, None))]:
            with self.subTest(alias=alias, name=name):
                data = self._live(rawChampionName=alias, championName=name)
                self.assertEqual(live_advisor.hero_from_live(data, heroes), result)
                self.assertEqual(live_advisor.hero_from_live(data, index, indexed=True), result)

    @staticmethod
    def _live(**fields):
        other = dict(riotId='other', championId=1, championName='安妮')
        return dict(activePlayer={'riotId': 'local'}, allPlayers=[other, dict(riotId='local', **fields)])

    def test_known_local_champion_id_wins_even_when_names_disagree_or_are_absent(self):
        index = live_advisor._bundled_hero_index()
        for names in ({}, dict(rawChampionName='Character_Annie_Name', championName='阿狸'),
                      dict(rawChampionName='game_Annie', championName='安妮')):
            with self.subTest(names=names):
                live = self._live(championId=147, **names)
                self.assertEqual(live_advisor.hero_from_live(live, index, indexed=True), (147, '萨勒芬妮'))
                live['activePlayer']['riotId'] = 'missing'
                self.assertEqual(live_advisor.hero_from_live(live, index, indexed=True), (None, None))

    def test_invalid_or_unknown_champion_id_needs_independent_name_evidence(self):
        index = live_advisor._bundled_hero_index()
        # True and 1.0 compare equal to Annie's integer ID in Python.
        for value in (None, True, False, 0, -1, 1.0, '1', [], {}, 999999):
            with self.subTest(championId=value):
                live = self._live(championId=value)
                self.assertIsNone(live_advisor.hero_from_live(live, index, indexed=True)[0])
                live = self._live(championId=value, championName='萨勒芬妮')
                self.assertEqual(live_advisor.hero_from_live(live, index, indexed=True), (147, '萨勒芬妮'))

    def test_either_name_field_accepts_bundled_keys_names_and_titles(self):
        index = live_advisor._bundled_hero_index()
        for field in ('rawChampionName', 'championName'):
            for value in ('Character_Kaisa_Name', 'game_character_displayname_Kaisa',
                          'Kaisa', "Kai'Sa", '卡莎', '虚空之女'):
                with self.subTest(field=field, value=value):
                    live = self._live(**{field: value})
                    self.assertEqual(live_advisor.hero_from_live(live, index, indexed=True), (145, '卡莎'))

    def test_character_name_key_resolves_only_known_local_heroes(self):
        import game_states as states
        index = live_advisor._bundled_hero_index()
        key = 'Character_Seraphine_Name'
        other = dict(riotId='other', rawChampionName='Character_Annie_Name')
        with patch.object(states, '_refresh_champions'):
            # With no trusted ID, contradictory names must not select either champion.
            for raw, name, expected in (
                    (key, '安妮', None), (key, '萨勒芬妮', 147),
                    (None, key, 147), (key.lower(), None, 147),
                    ('game_character_displayname_Seraphine', None, 147),
                    ('Character_NotAHero_Name', None, None),
                    ('Character_Unknown_Name_Seraphine', None, None),
                    ('Character_Seraphine_Name_extra', None, None)):
                local = dict(riotId='local', rawChampionName=raw, championName=name)
                live = dict(activePlayer={'riotId':'local'}, allPlayers=[other, local],
                            gameData=dict(gameMode='KIWI', gameTime=90))
                with self.subTest(raw=raw, name=name):
                    self.assertEqual(states.sample_of(live)['heroId'], expected)
                    self.assertEqual(live_advisor.hero_from_live(live, index, indexed=True)[0], expected)
            live['activePlayer']['riotId'] = 'missing'
            self.assertIsNone(states.sample_of(live)['heroId'])
            self.assertEqual(live_advisor.hero_from_live(live, index, indexed=True), (None, None))

    def test_character_name_reaches_managed_offer_without_changing_session_key(self):
        key = 'Character_Seraphine_Name'
        frame = dict(gameMode='KIWI', liveSession='one', liveRecovery=0,
                     rawChampionName=key, championName=None, spells=[])
        worker = Mock()
        worker.query.return_value = {'candidates': []}
        with patch.object(live_feed, 'managed', return_value=True), \
                patch.object(live_feed, 'read', side_effect=frame.copy):
            self.assertEqual(live_feed.detector_state()['champion'], key)
            advise = live_advisor.make_advise_fn(worker, require_offers=True)
            reply = advise(dict(gt=90, lv=3, liveSession='one', liveRecovery=0,
                                offerScope=('hand', 'one'), slots=[['珠光护手']]))
        self.assertEqual((reply['heroId'], reply['hero']), (147, '萨勒芬妮'))
        payload = json.loads(worker.query.call_args.args[1])
        self.assertEqual(payload['heroId'], 147)
        self.assertEqual(payload['liveData']['allPlayers'][0]['rawChampionName'], key)

    def test_managed_offer_forwards_champion_id_through_advisor_state(self):
        frame = dict(gameMode='KIWI', liveSession='one', liveRecovery=0, spells=[],
                     championId=147, rawChampionName=None, championName=None)
        worker = Mock()
        worker.query.return_value = {'candidates': []}
        with patch.object(live_feed, 'managed', return_value=True), \
                patch.object(live_feed, 'read', side_effect=frame.copy):
            advise = live_advisor.make_advise_fn(worker, require_offers=True)
            reply = advise(dict(gt=90, lv=3, liveSession='one', liveRecovery=0,
                                offerScope=('hand', 'one'), slots=[['珠光护手']]))
        self.assertEqual((reply['heroId'], reply['hero']), (147, '萨勒芬妮'))
        worker.query.assert_called_once()
        payload = json.loads(worker.query.call_args.args[1])
        self.assertEqual(payload['heroId'], 147)
        self.assertEqual(payload['liveData']['allPlayers'][0]['championId'], 147)

    def test_standalone_offer_keeps_only_the_local_champion_id(self):
        worker = Mock()
        worker.query.return_value = {'candidates': []}
        with patch.object(live_feed, 'managed', return_value=False), \
                patch.object(live_advisor, 'fetch_live', return_value=self._live(championId=147)):
            advise = live_advisor.make_advise_fn(worker)
            reply = advise(dict(gt=90, lv=3, offerScope=('hand', 'one'), slots=[['珠光护手']]))
        self.assertEqual((reply['heroId'], reply['hero']), (147, '萨勒芬妮'))
        payload = json.loads(worker.query.call_args.args[1])
        self.assertEqual(payload['heroId'], 147)
        self.assertEqual(payload['liveData']['allPlayers'], [dict(riotId='local', championId=147)])
