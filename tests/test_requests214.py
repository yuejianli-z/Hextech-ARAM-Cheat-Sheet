"""Deterministic state-loop replay. No live client, sockets, files or worker processes."""
from collections import Counter
from contextlib import ExitStack
import io
import json
import os
from pathlib import Path
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import MagicMock, Mock, patch
from urllib.error import HTTPError

root = Path(__file__).resolve().parent
for src in (root / 'src', root.parent / 'src', root.parent, root, root / '项目资料/智库原项目/mvp/vision'):
    if (src / 'game_states.py').is_file():
        sys.path.append(str(src))
import game_states as gs


def replay(steps, module=gs):
    """400 ms ticks with optional delays inside the mocked loopback transport."""
    steps = [dict(phase=item) if isinstance(item, str) else item for item in steps]
    requests, events = [], []
    tick, elapsed = 0, 0.

    def now():
        return round(1000. + elapsed, 4)

    def sleep(seconds):
        nonlocal tick, elapsed
        assert seconds == .4
        tick += 1
        elapsed += seconds

    def processes():
        module._pt_cache['game_process'] = steps[tick].get('playing', False)
        return (10,)

    def get(req, timeout):
        nonlocal elapsed
        arg = steps[tick]
        url = getattr(req, 'full_url', req)
        assert isinstance(req, str) or req.get_method() == 'GET'
        name = url.rsplit('/', 1)[-1]
        if name == 'session' and '/lol-gameflow/' in url:
            name = 'flow'
        requests.append((tick, name))
        qid = arg.get('qid', 2400)
        mode = arg.get('mode', 'KIWI')
        if name == 'allgamedata':
            elapsed += arg.get('delay', 0.)
            if not arg.get('live'):
                raise TimeoutError()
            player = dict(summonerName='fixture', championName='Alpha', level=5,
                          isDead=arg.get('dead', False), respawnTimer=2.)
            data = dict(gameData=dict(gameTime=5. + tick, gameMode=mode),
                        activePlayer=player, allPlayers=[player])
        elif name == 'gameflow-phase':
            data = arg['phase']
        elif name == 'session':
            elapsed += arg.get('session_delay', 0.)
            data = dict(queueId=qid, localPlayerCellId=1,
                        myTeam=[dict(cellId=1, championId=arg.get('hero', 11))],
                        allowSubsetChampionPicks=arg.get('pending', False), actions=[])
            data.update(arg.get('extra', {}))
        elif name == 'flow':
            data = dict(phase=arg['phase'], gameData=dict(queue=dict(id=qid, gameMode=mode)))
        elif name == 'subset-champion-list':
            data = [11, 13]
        else:
            raise AssertionError(url)
        if arg.get('timeout') == name:
            raise TimeoutError()
        if arg.get('fail') == name:
            raise HTTPError('offline', 404, '', {}, None)
        return io.BytesIO(json.dumps(data).encode())

    cache = dict(pt=('12345', 'fixture'), phase=None, phase_at=0., at=now(), neg_at=0.,
                 lookup_pool=object(), endpoint_owner=(10,))
    def write(row):
        events.append((tick, dict(row)))
        return True

    journal = SimpleNamespace(failures=0, write=write)
    with ExitStack() as stack:
        stack.enter_context(patch.dict(module._pt_cache, cache, clear=True))
        stack.enter_context(patch.dict(module._draft, dict(at=0., phase=None, data=None), clear=True))
        stack.enter_context(patch.dict(module._champ, dict(at=0., id=None, name=None), clear=True))
        stack.enter_context(patch.multiple(module, os=SimpleNamespace(path=os.path, makedirs=Mock()),
            time=SimpleNamespace(time=now, sleep=sleep, monotonic=now),
            Metrics=MagicMock(), progress=Mock(), EventJournal=lambda *_:journal,
            _poll_draft_log=Mock(), _client_log=module._LiveDraftLog(module._parse_draft),
            _lcu_process_ids=processes, _refresh_champions=Mock(),
            CHAMPS={'Alpha': dict(zh='A', id=11)}, _OPENER=SimpleNamespace(open=get)))
        module._run_state('in-memory', .4, 5., len(steps), None)
    assert tick == len(steps)
    return requests, events


def scenarios():
    live = dict(phase='InProgress', live=True, playing=True)
    return {
        'veto_then_pick': [dict(phase='GameStart', extra=dict(gameMode='ARAM'))] * 5 +
                          ['ChampSelect', 'GameStart'],
        'slow_pick': ['InProgress'] * 4 + [dict(phase='ChampSelect', delay=.65, pending=True)],
        'slow_other': ['InProgress'] * 4 + [dict(phase='ChampSelect', delay=.65, pending=True,
                                               qid=450, mode='ARAM')],
        'slow_lobby': ['InProgress'] * 4 + [dict(phase='Lobby', delay=.65)],
        'slow_same': ['InProgress'] * 4 + [dict(phase='InProgress', delay=.65)],
        'late_launch': [dict(phase='GameStart', timeout='session'), 'GameStart', 'GameStart',
                        dict(phase='ChampSelect', delay=.65, session_delay=.2, pending=True,
                             qid=450, mode='ARAM')],
        'new_after_live': [live, live, 'ChampSelect', 'GameStart'],
        'lost_live': [live, 'InProgress', 'InProgress', live],
        'veto_hold': [dict(phase='GameStart', extra=dict(gameMode='ARAM'))] * 12,
        'draft_error': ['ChampSelect', dict(phase='ChampSelect', fail='session'), 'ChampSelect'],
    }


def steady():
    draft = dict(phase='ChampSelect', pending=True)
    live = dict(phase='InProgress', live=True, playing=True)
    return {
        'offline': 'None', 'lobby': 'Lobby', 'queue': 'Matchmaking', 'ready': 'ReadyCheck',
        'draft': 'ChampSelect', 'pending': draft, 'custom': dict(draft, qid=3270),
        'ordinary': dict(draft, qid=450, mode='ARAM'),
        'ai': dict(draft, extra=dict(isCoopVsAI=True)),
        'loading': dict(phase='GameStart', fail='session'),
        'waiting': 'InProgress', 'live': live, 'dead': dict(live, dead=True),
        'end': 'EndOfGame',
    }


class RequestBoundaries(unittest.TestCase):
    def test_steady_request_budget_and_first_state(self):
        # phase / selection / flow / subset / game. Real phase cache, fake processes.
        for kind, frame in steady().items():
            with self.subTest(kind=kind):
                calls, rows = replay([frame]*25)
                expected = {
                    'lobby': (13,0,0,0,0),  # first tick, then every other tick
                    'draft': (25,25,0,0,0), 'pending': (25,25,0,25,0), 'custom': (25,25,0,25,0),
                    'ordinary': (25,25,0,0,0), 'ai': (25,25,0,0,0),
                    'loading': (5,1,5,0,25), 'waiting': (5,0,5,0,25),
                    'live': (1,0,0,0,25), 'dead': (1,0,0,0,25), 'end': (5,0,0,0,0),
                }.get(kind, (25,0,0,0,0))
                names = ('gameflow-phase','session','flow','subset-champion-list','allgamedata')
                self.assertEqual(Counter(k for _,k in calls), Counter(dict(zip(names, expected))))
                self.assertEqual(rows[0][0], 0)
                if kind in ('ordinary', 'ai'):
                    self.assertTrue(all('gameMode' not in row for _,row in rows))
                if kind in ('pending', 'custom'):
                    self.assertEqual(rows[0][1]['draft']['initialChoices'], [11,13])
                if kind == 'dead':
                    self.assertIn((gs.CONFIRM-1, gs.DEATH), [(t,row['state']) for t,row in rows])

    def test_long_live_miss_hands_off_to_normal_draft_on_same_tick(self):
        for case, expected, mode in [('slow_pick','subset-champion-list','KIWI'),
                                     ('slow_other',None,None)]:
            with self.subTest(case=case):
                calls, rows = replay(scenarios()[case])
                self.assertEqual([k for t,k in calls if t == 4],
                                 ['allgamedata','gameflow-phase','session']+([expected] if expected else []))
                tick, row = rows[-1]
                self.assertEqual((tick, row['state'], row.get('gameMode')), (4,gs.CHAMP_SELECT,mode))
                self.assertEqual(row['draft']['initialChoices'], [11,13] if mode else [])
                self.assertEqual(row['wall'],1002.25)

    def test_slow_launch_lookup_refreshes_before_subsets(self):
        calls, rows = replay(scenarios()['late_launch'])
        self.assertEqual([k for t,k in calls if t == 3],
                         ['allgamedata','session','gameflow-phase','session'])
        self.assertEqual(rows[-1][1]['state'],gs.CHAMP_SELECT)
        self.assertNotIn('gameMode',rows[-1][1])

    def test_waiting_uses_cached_hero_and_draft_only(self):
        with patch.object(gs, 'lcu_champion', side_effect=AssertionError('late champion query')), \
                patch.object(gs, 'lcu_draft', side_effect=AssertionError('late draft query')):
            calls, rows = replay(['InProgress']*12)
            self.assertTrue(all(row['state'] == gs.WAITING for _,row in rows))
            self.assertFalse(any(k == 'session' for _,k in calls))

    def test_slow_live_miss_retracts_mode_on_lobby_and_keeps_waiting_quiet(self):
        for same in (False, True):
            calls, rows = replay(scenarios()['slow_same' if same else 'slow_lobby'])
            self.assertEqual([k for t,k in calls if t == 4], ['allgamedata','gameflow-phase'])
            if same:
                self.assertEqual(len(rows),1)
            else:
                self.assertEqual((rows[-1][0], rows[-1][1]['state']),(4,gs.OFFLINE))
                self.assertTrue(rows[-1][1]['lobbyConfirmed'])
                self.assertNotIn('gameMode',rows[-1][1])

    def test_veto_blocks_same_launch_only(self):
        calls, rows = replay(scenarios()['veto_hold'])
        self.assertFalse(any(k=='flow' for _,k in calls))
        self.assertTrue(all('gameMode' not in row for _,row in rows))
        calls, rows = replay(scenarios()['veto_then_pick'])
        self.assertEqual([t for t,k in calls if k=='flow'],[6])
        self.assertEqual([(t,r['state'],r.get('gameMode')) for t,r in rows],
                         [(0,gs.LOADING,None),(5,gs.CHAMP_SELECT,'KIWI'),(6,gs.LOADING,'KIWI')])
        other = dict(phase='ChampSelect', extra=dict(isSpectating=True))
        calls, rows = replay(scenarios()['veto_then_pick'][:5]+[other, 'GameStart'])
        self.assertFalse(any(k in ('flow','subset-champion-list') for _,k in calls))
        self.assertTrue(all('gameMode' not in row for _,row in rows))

    def test_recoveries_do_not_retry_game_in_same_tick(self):
        for case, states in {
            'new_after_live': [(0,gs.IN_GAME),(2,gs.CHAMP_SELECT),(3,gs.LOADING)],
            'lost_live': [(0,gs.IN_GAME),(1,gs.WAITING),(3,gs.IN_GAME)],
            'draft_error': [(0,gs.CHAMP_SELECT),(1,gs.CHAMP_SELECT),(2,gs.CHAMP_SELECT)],
        }.items():
            with self.subTest(case=case):
                calls, rows = replay(scenarios()[case])
                self.assertEqual([(t,row['state']) for t,row in rows], states)
                self.assertEqual(len(calls), len(set(calls)))
                self.assertEqual(rows[-1][1]['gameMode'], 'KIWI')
                if case != 'new_after_live':
                    self.assertNotIn('gameMode', rows[1][1])


if __name__ == '__main__':
    unittest.main()
