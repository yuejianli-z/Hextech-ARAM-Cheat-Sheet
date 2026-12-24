"""Anonymous draft -> game launch reproductions. No running client or endpoints."""
import json
import os
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).parent / 'src'))
import game_states as gs
import league_draft_log as logs


def phase(name):
    return f"rcp-be-lol-gameflow| GameflowStateMachine LogStateEntry:OnEnter{name} 'Gameflow::{name}'"


def session(own):
    return 'rcp-be-lol-champ-select| /lol-champ-select/v1/session: ' + json.dumps(dict(
        localPlayerCellId=1, benchEnabled=True, allowSubsetChampionPicks=True,
        myTeam=[dict(cellId=1, championId=own), dict(cellId=2, championId=11)],
        actions=[[dict(actorCellId=1, type='pick', completed=bool(own))]]))


PICK = [phase('ChampSelect'), session(136)]
START = [phase('GameStart'), phase('InProgress'), 'rcp-be-lol-champ-select| Deleting champ select session.']


class LiveLoadingTransition(unittest.TestCase):
    def simulate(self, *ticks):
        with TemporaryDirectory() as folder:
            path = Path(folder) / 'client.log'
            out = Path(folder) / 'events.jsonl'
            index, now = -1, 1700000000.

            def advance(_):
                nonlocal index, now
                index += 1
                if index == len(ticks):
                    return
                tick = ticks[index]
                now += tick.get('after', .4)
                gs._pt_cache.update(phase=tick.get('lcu'), league_client_pids=(tick.get('client', 1),))
                if tick.get('lines'):
                    with path.open('a', encoding='utf-8') as f:
                        for line in tick['lines']:
                            f.write('000143.404| ALWAYS|    ' + line + '\n')
                    stamp = now - tick.get('age', 0)
                    os.utime(path, (stamp, stamp))

            with patch.dict(gs._pt_cache, clear=True), patch.dict(gs._champ), \
                    patch.object(gs, '_client_log', gs._LiveDraftLog(gs._parse_draft)), \
                    patch.object(logs, 'locate', return_value=path), patch.object(gs, 'Metrics'), \
                    patch.object(gs, '_lcu_client_presence', return_value=(2,)), \
                    patch.object(gs, '_refresh_champions'), patch.object(gs, 'CHAMPS', {'A': dict(id=136, zh='A')}), \
                    patch.object(gs, 'lcu_phase', side_effect=lambda **kw: gs._pt_cache['phase']), \
                    patch.object(gs, 'lcu_champion', return_value=(15, 'B')), patch.object(gs, 'lcu_draft', return_value=None), \
                    patch.object(gs, 'lcu_loading_roster', return_value=None) as roster, \
                    patch.object(gs, 'fetch', side_effect=lambda **kw: ticks[index].get('sample')), \
                    patch.object(gs, 'sample_of', side_effect=lambda value: value), \
                    patch.object(gs.time, 'time', side_effect=lambda: now), patch.object(gs.time, 'sleep', side_effect=advance):
                advance(0)
                gs.run(str(out), max_ticks=len(ticks), heartbeat=0)
                if not any(t.get('lcu') for t in ticks):
                    roster.assert_not_called()
            return [json.loads(row) for row in out.read_text(encoding='utf-8').splitlines()]

    def test_launch_and_deletion_in_one_poll_waits_for_live_cards(self):
        roster = {'allies': [15, 11], 'enemies': [22]}
        sample = dict(t=.03, heroId=15, hero='B', isDead=False, loadingRoster=roster)
        events = self.simulate(dict(lines=PICK), dict(lines=START), dict(after=13.3),
                               dict(sample=sample), dict(sample=dict(sample, t=1.5)), {})
        self.assertEqual([e['state'] for e in events],
                         ['champ_select', 'waiting', 'waiting', 'waiting', 'in_game', 'offline'])
        for event in events[1:3]:
            self.assertEqual((event['heroId'], event['hero'], event['source']), (136, 'A', 'client-log-gameflow'))
            self.assertNotIn('loadingRoster', event)
            self.assertNotIn('draft', event)
        self.assertEqual((events[3]['heroId'], events[3]['loadingRoster'], events[3]['source']), (15, roster, 'lcu2999'))

    def test_confirmed_mode_only_crosses_its_own_launch(self):
        for qid in (2400, 3270, 450, 420, 830, None):
            with self.subTest(queue=qid):
                data = session(136).replace('{"localPlayerCellId"', '{"queueId":' + json.dumps(qid) + ',"localPlayerCellId"')
                active = dict(t=2., heroId=15, hero='B', isDead=False, gameMode='CLASSIC')
                events = self.simulate(dict(lines=[phase('ChampSelect'), data]), {},
                                       dict(lines=START[:1]), dict(lines=START[1:]),
                                       dict(sample=active), {})
                self.assertEqual([e['state'] for e in events[:4]],
                                 ['champ_select','champ_select','loading','waiting'])
                self.assertEqual([e.get('gameMode') for e in events[:4]],
                                 (['KIWI'] if qid in (2400,3270) else [None])*4)
                self.assertEqual(events[4]['gameMode'], 'CLASSIC')
                self.assertNotIn('gameMode', events[5])

    def test_separate_phases_cannot_extend_the_launch_deadline(self):
        events = self.simulate(dict(lines=PICK), dict(lines=START[:1]), dict(lines=START[1:], after=12),
                               dict(lines=['unrelated'], after=gs._LOG_LOADING_TTL - 11))
        self.assertEqual([e['state'] for e in events], ['champ_select', 'loading', 'waiting', 'offline'])

    def test_no_launch_without_an_uninterrupted_confirmed_draft(self):
        for ticks in (
                [dict(lines=PICK + START)], [dict(lines=START)],
                [dict(lines=[phase('ChampSelect'), session(0)]), dict(lines=START)],
                [dict(lines=PICK), dict(lines=START[1:])],
                [dict(lines=PICK), dict(lines=START, age=5)],
                [dict(lines=PICK), dict(lines=START, client=9)],
                [dict(lines=PICK), dict(lines=[phase('EndOfGame')] + START)],
                [dict(lines=PICK), dict(lines=START), dict(lines=[phase('Lobby')])],
                [dict(lines=PICK), dict(lines=START), dict(client=9)],
                [dict(lines=PICK), dict(lines=START), dict(lines=[phase('WaitingForStats')])]):
            with self.subTest(ticks=ticks):
                self.assertEqual(self.simulate(*ticks)[-1]['state'], 'offline')

    def test_authoritative_phase_clears_log_bridge(self):
        events = self.simulate(dict(lines=PICK), dict(lines=START), dict(lcu='GameStart'), dict(lcu='Lobby'))
        self.assertEqual((events[2]['state'], events[2]['heroId'], events[2]['source']), ('loading', 15, 'lcu2999'))
        self.assertEqual(events[3]['state'], 'offline')
        self.assertTrue(events[3]['lobbyConfirmed'])


if __name__ == '__main__':
    unittest.main()
