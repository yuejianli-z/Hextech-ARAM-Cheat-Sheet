"""Regression tests for client discovery during a game, without a running client."""
import json
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

sys.path.append(str(Path(__file__).parent / 'src'))
import game_states as gs


class LiveStatePoll(unittest.TestCase):
    def simulate(self, samples, drafts):
        with TemporaryDirectory() as folder, \
                patch.dict(gs._pt_cache, {'phase': None, 'log_phase': None}), \
                patch.object(gs, 'champ_select_payload', side_effect=drafts) as discover, \
                patch.object(gs, 'fetch', side_effect=samples) as fetch, \
                patch.object(gs, 'sample_of', side_effect=lambda data: data):
            path = Path(folder) / 'state.jsonl'
            gs.run(str(path), interval=0, max_ticks=len(samples), heartbeat=3600)
            self.assertEqual(fetch.call_count, len(samples))
            events = [json.loads(line) for line in path.read_text(encoding='utf-8').splitlines()]
            return discover.call_count, events

    def test_live_player_skips_discovery_until_game_feed_drops(self):
        samples = [dict(t=t, isDead=t in (10, 11, 12), gameMode='KIWI') for t in range(151)]
        calls, events = self.simulate(samples + [None], [None, None])
        self.assertEqual(calls, 2)
        self.assertEqual([e['state'] for e in events],
                         [gs.WAITING, gs.IN_GAME, gs.DEATH, gs.IN_GAME, gs.OFFLINE])

    def test_lost_game_feed_can_enter_new_draft_on_same_tick(self):
        draft = dict(state=gs.CHAMP_SELECT, source='fixture', heroId=1, hero='A')
        calls, events = self.simulate([dict(t=10, isDead=False), None], [None, draft])
        self.assertEqual(calls, 2)
        self.assertEqual([e['state'] for e in events], [gs.IN_GAME, gs.CHAMP_SELECT])
        self.assertEqual(events[-1]['heroId'], 1)

    def test_drop_then_reconnect_without_stale_state(self):
        playing = dict(t=10, isDead=False)
        calls, events = self.simulate([playing, None, playing, playing], [None] * 3)
        self.assertEqual(calls, 3)
        self.assertEqual([e['state'] for e in events], [gs.IN_GAME, gs.OFFLINE, gs.IN_GAME])

    def test_discovery_does_not_decode_localized_error_output(self):
        with patch.dict(gs._pt_cache, {'pt':None, 'neg_at':0.0}), \
                patch.object(gs, '_lcu_client_presence', return_value=(7,)), \
                patch.object(gs.subprocess, 'run', return_value=subprocess.CompletedProcess([], 1, '')) as run:
            self.assertIsNone(gs.lcu_port_token())
            self.assertEqual(run.call_args.kwargs['stderr'], subprocess.DEVNULL)
            self.assertEqual(run.call_args.kwargs['errors'], 'replace')
