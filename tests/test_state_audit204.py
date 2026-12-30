"""Replay state-to-shared-feed transitions, without opening a socket or game."""
from collections import Counter
from contextlib import contextmanager, redirect_stdout
from io import BytesIO, StringIO
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import game_states as gs
import live_feed as lf


def packet(**fields):
    return dict(activePlayer=dict(riotId='self', level=7, isDead=True, respawnTimer=4.1),
                allPlayers=[dict(riotId='other', level=18, isDead=False, respawnTimer=0),
                            dict(riotId='self', championName='Alpha', **fields)],
                gameData=dict(gameMode='KIWI', gameTime=94.1))


class _Audit:
    def __init__(self):
        self.spans = Counter()
        self.counts = Counter()
        self.edges = []

    @contextmanager
    def span(self, name):
        try:
            yield
        finally:
            self.spans[name] += 1

    def count(self, name):
        self.counts[name] += 1

    def flush(self, force=False):
        if force:
            self.edges.append((self.spans.copy(), self.counts.copy()))


class StateAudit204(unittest.TestCase):
    def setUp(self):
        self.metrics = _Audit()
        self.enterContext(patch.dict(gs._pt_cache,
                                     dict(phase='InProgress', log_phase=None,
                                          request_metrics=self.metrics), clear=True))
        self.enterContext(patch.dict(gs._draft, dict(data=None, phase=None, at=0.), clear=True))
        self.enterContext(patch.dict(gs._champ, dict(id=None, name=None, at=0.), clear=True))
        self.enterContext(patch.object(gs, 'CHAMPS', {'Alpha': dict(id=11, zh='A')}))
        self.enterContext(patch.object(gs, '_refresh_champions'))
        self.enterContext(patch.object(gs, 'lcu_port_token', return_value=('12345','offline')))
        self.enterContext(patch.object(gs, 'Metrics', return_value=self.metrics))
        self.enterContext(patch.object(gs, 'champ_select_payload', return_value=None))
        self.enterContext(patch.object(gs, '_client_log', gs._LiveDraftLog(gs._parse_draft)))

    def simulate(self, frames):
        results = []
        with TemporaryDirectory() as tmp, patch.object(lf,'_open',return_value=bytearray(lf.SIZE)), \
                patch.object(gs,'fetch',side_effect=frames) as network, \
                patch.object(gs,'_local_player',wraps=gs._local_player) as identity, \
                patch.object(gs.time,'sleep',side_effect=lambda _:results.append(lf._load(writer.page))), \
                redirect_stdout(StringIO()):
            writer = lf.Publisher()
            path = Path(tmp)/'s.jsonl'
            gs._run_state(str(path),0.,5.,len(frames),writer)
            states = [json.loads(line) for line in path.read_text(encoding='utf8').splitlines()]
            self.assertEqual(network.call_count,len(frames))
        return results, states, identity.call_count

    def test_panel_inputs_follow_live_reply_and_skip_heartbeats(self):
        def me(level, **extra):
            return packet(isDead=False, level=level, respawnTimer=0, **extra)
        start = me(5, items=[])
        level = me(6, items=[])
        missing = me(6)
        corrupt = me(6, items=[dict(itemID=True)])
        paid = me(6, items=[dict(itemID=3006, count=2)])
        other = me(6, items=[])
        other['allPlayers'][1]['championName']='UnknownFixture'
        frames, rows, reads = self.simulate([start,start,level,other,level,missing,corrupt,paid,paid])
        self.assertEqual(reads, 9)
        # An unreadable label for the same local champion no longer clears
        # all panels for one tick or restarts card recognition.
        self.assertEqual([x['championId'] for x in frames], [11] * 9)
        self.assertEqual(len({x['liveSession'] for x in frames}), 1)
        self.assertEqual([x['heroId'] for x in rows], [11] * 4)
        self.assertEqual([x['level'] for x in rows], [5,6,6,6])
        self.assertEqual([x['inventoryIds'] for x in rows], [[],[],None,[3006,3006]])
        self.assertTrue(all(x['source']=='lcu2999' for x in rows))
        self.assertEqual(self.metrics.counts['live_inventory_unavailable'],2)
        self.assertEqual(self.metrics.counts['live_hero_unavailable'],0)
        self.assertNotIn('riotId', json.dumps(rows))

    def test_identity_gap_is_not_another_player_or_a_new_game(self):
        def me(**kw):
            row = packet(level=5, isDead=False, respawnTimer=0)
            row['allPlayers'][1].update(kw)
            return row
        first = me(championId=11, championName='bad')
        absent = me()
        absent['allPlayers'].pop()
        blank = me(championName='')
        new = me(championName='')
        new['gameData']['gameTime'] = .1
        frames, _, _ = self.simulate([first, absent, blank, new])
        self.assertIsNone(frames[1])
        self.assertEqual(frames[2]['championId'], 11)
        self.assertIsNone(frames[3]['championId'])
        self.assertNotEqual(frames[0]['liveSession'],frames[3]['liveSession'])

    def test_changing_local_owner_or_level_revokes_cached_id(self):
        first = packet(level=8)
        for change in ('owner', 'level'):
            other = packet(level=8)
            me = other['allPlayers'][1]
            me['championName'] = ''
            if change == 'owner':
                me['riotId'] = other['activePlayer']['riotId'] = 'second'
            else:
                me['level'] = 3
            frames, _, _ = self.simulate([first, other])
            self.assertEqual(frames[0]['championId'], 11)
            self.assertIsNone(frames[1]['championId'])

    def test_direct_live_id_can_correct_a_cached_number(self):
        first = packet(level=3)
        second = packet(level=3, championId=12)
        with patch.object(gs, 'CHAMPS', dict(gs.CHAMPS, Beta=dict(id=12, zh='B'))):
            frames, rows, _ = self.simulate([first, second])
        self.assertEqual([r['heroId'] for r in rows], [11, 12])
        self.assertEqual([r['championId'] for r in frames], [11, 12])
        self.assertNotEqual(frames[0]['liveSession'], frames[1]['liveSession'])

    def test_shared_first_death_sample_does_not_wait_for_second_display_sample(self):
        raw = packet()
        frames, rows, reads = self.simulate([raw,raw])
        self.assertEqual(reads, 2)
        self.assertEqual([x['state'] for x in rows], [gs.IN_GAME,gs.DEATH])
        self.assertEqual(rows[-1]['respawn'],4.1)
        self.assertEqual(frames[0]['liveSession'],frames[1]['liveSession'])
        self.assertEqual((frames[0]['lv'],frames[0]['dead'],frames[0]['resp']),(7,True,4.1))
        self.assertNotIn('isDead', raw['allPlayers'][1])
        self.assertNotIn('riotId',json.dumps(frames))

    def test_own_row_with_valid_zero_and_false_has_priority(self):
        raw = packet(level=3,isDead=False,respawnTimer=0)
        frames, _, count = self.simulate([raw])
        self.assertEqual(count,1)
        self.assertEqual((frames[0]['lv'],frames[0]['dead'],frames[0]['resp']),(3,False,0))
        self.assertIs(gs._player_packet(raw)[1],raw['allPlayers'][1])

    def test_only_same_packet_same_confirmed_identity_can_fill_missing_values(self):
        gap = packet(level=7)
        gap['activePlayer'].pop('isDead')
        duplicate = packet()
        duplicate['allPlayers'].append(dict(duplicate['allPlayers'][1]))
        wrong = packet()
        wrong['activePlayer']['riotId'] = 'unknown'
        incomplete = packet()
        incomplete['activePlayer'].pop('respawnTimer')
        for bad in (gap,duplicate,wrong,incomplete,packet(isDead='false'),packet(level=True)):
            with self.subTest(case=bad):
                frames, _, _ = self.simulate([packet(),bad,packet()])
                self.assertIsNotNone(frames[0])
                self.assertIsNone(frames[1])
                self.assertIsNotNone(frames[2])
        self.assertEqual(self.metrics.counts['live_identity_unavailable'],2)
        self.assertEqual(self.metrics.counts['live_fields_unavailable'],2)

    def test_mode_rejected_even_when_active_player_can_fill_the_fields(self):
        for mode in (dict(gameMode='ARAM'),dict(isSpectating=True),dict(isCoopVsAI=True)):
            raw = packet()
            raw['gameData'].update(mode)
            frames, _, _ = self.simulate([packet(),raw,packet()])
            self.assertEqual(frames[1],dict(gameMode=None))
            self.assertNotEqual(frames[0]['liveSession'],frames[2]['liveSession'])

    def test_failure_flush_accounts_for_actual_read_duration_on_same_edge(self):
        self.simulate([packet(), None, packet()])
        lost, recovered = self.metrics.edges
        self.assertEqual(lost[0]['game_api'],2)
        self.assertEqual(lost[1]['game_api_lost'],1)
        self.assertEqual(recovered[0]['game_api'],3)
        self.assertEqual(recovered[1]['game_api_recovered'],1)

    def test_count_only_real_gets_including_errors_not_phase_or_draft_cache_hits(self):
        responses = [BytesIO(b'"ChampSelect"'),
                     BytesIO(b'{"localPlayerCellId":1,"myTeam":[{"cellId":1}],'
                             b'"allowSubsetChampionPicks":true}'),
                     BytesIO(b'{"phase":"ChampSelect","gameData":{"queue":{"id":2400}}}'),
                     TimeoutError()]
        with patch.object(gs._OPENER, 'open', side_effect=responses) as transport, \
                patch.object(gs.time, 'time', return_value=100.):
            gs._pt_cache['phase_at']=0.
            draft = gs.lcu_draft(require_kiwi=True)
            self.assertTrue(draft['kiwiConfirmed'])
            self.assertIs(gs.lcu_draft(require_kiwi=True), draft)
            self.assertEqual(gs.lcu_phase(),'ChampSelect')
            self.assertEqual(transport.call_count,4)
            self.assertTrue(all(call.args[0].get_method()=='GET' for call in transport.call_args_list))
            self.assertEqual(self.metrics.spans,{'lcu_http_'+k:1 for k in ('phase','session','flow','choices')})
            self.assertEqual(self.metrics.counts['lcu_choices_timeout'],1)

    def test_launch_failure_does_not_keep_querying_a_closed_session(self):
        from urllib.error import HTTPError
        with patch.object(gs, 'lcu_phase', return_value='GameStart'), \
                patch.object(gs._OPENER, 'open', side_effect=HTTPError('local',404,'',{},None)) as transport:
            for _ in range(5):
                gs.lcu_champion(min_gap=0.)
        self.assertEqual(transport.call_count,1)
        self.assertEqual(self.metrics.spans['lcu_http_launch'],1)
        self.assertEqual(self.metrics.counts['lcu_launch_http_404'],1)
