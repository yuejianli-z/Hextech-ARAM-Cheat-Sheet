"""Offline feed failures must not stop the watcher or mask the next draft."""
import ast
import io
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

import game_states as gs
import live_advisor as advisor


def detector():
    # Load only the request function. The module body starts a real screen capture.
    path = Path(gs.__file__).with_name('watch_slots.py')
    tree = ast.parse(path.read_text(encoding='utf-8'))
    body = [n for n in tree.body if (isinstance(n, ast.FunctionDef) and n.name == 'live')
            or (isinstance(n, ast.ImportFrom) and n.module == 'game_states')]
    scope = {}
    exec(compile(ast.Module(body=body, type_ignores=[]), str(path), 'exec'), scope)
    return scope['live']


class LiveFeedRecovery(unittest.TestCase):
    def setUp(self):
        self.player = dict(riotId='local', level=3, championName='Smolder', isDead=False, respawnTimer=0)
        self.raw = dict(activePlayer=dict(riotId='local'), allPlayers=[self.player],
                        gameData=dict(gameMode='KIWI', gameTime=10.3))

    def test_error_payload_reopens_draft_on_same_tick(self):
        draft = dict(state=gs.CHAMP_SELECT, source='fixture', heroId=1, hero='A')
        with tempfile.TemporaryDirectory() as folder, \
                patch.dict(gs._pt_cache, {'phase': None, 'log_phase': None}), \
                patch.object(gs, 'champ_select_payload', side_effect=[None, draft]), \
                patch.object(gs, 'fetch', side_effect=[self.raw, dict(errorCode='NOT_READY')]), \
                patch.object(gs, '_refresh_champions'):
            out = Path(folder) / 'state.jsonl'
            gs.run(str(out), interval=0, max_ticks=2)
            events = [json.loads(line)['state'] for line in out.read_text(encoding='utf-8').splitlines()]
            self.assertEqual(events, [gs.IN_GAME, gs.CHAMP_SELECT])

    def test_slow_discovery_still_allows_fast_log_polls_before_retry(self):
        for timed_out in (True, False):
            clock = [100.]

            def slow_discovery(*args, **kwargs):
                clock[0] += 5.
                if timed_out:
                    raise gs.subprocess.TimeoutExpired('fixture', 5)
                return Mock(stdout='')

            with self.subTest(timed_out=timed_out), \
                    patch.dict(gs._pt_cache, dict(pt=None, at=0., neg_at=0.), clear=True), \
                    patch.object(gs.time, 'time', side_effect=lambda: clock[0]), \
                    patch.object(gs, '_lcu_process_ids', return_value=(7,)), \
                    patch.object(gs.subprocess, 'run', side_effect=slow_discovery) as run:
                gs.lcu_port_token()
                for _ in range(4):
                    clock[0] += .4
                    gs.lcu_port_token()
                self.assertEqual(run.call_count, 1)
                clock[0] += .5
                gs.lcu_port_token()
                self.assertEqual(run.call_count, 2)

    def test_local_request_and_recovery(self):
        live = detector()
        for raw in ({'errorCode':'NOT_READY'}, dict(self.raw, activePlayer={}),
                    dict(self.raw, allPlayers=[None]), dict(self.raw, gameData={}),
                    dict(self.raw, allPlayers=[dict(self.player, level=None)]), self.raw):
            with self.subTest(raw=raw), \
                    patch.object(gs.urllib.request, 'urlopen', side_effect=AssertionError('system proxy')), \
                    patch.object(gs._OPENER, 'open', side_effect=lambda *a,**k: io.BytesIO(json.dumps(raw).encode())) as local:
                status = live()
                if raw is self.raw:
                    self.assertEqual((status['lv'],status['champion']), (3,'Smolder'))
                    self.assertEqual(advisor.fetch_live(), raw)
                else:
                    self.assertIsNone(status)
                    if raw.get('activePlayer') != self.raw['activePlayer']:
                        self.assertIsNone(advisor.fetch_live())
                self.assertEqual(local.call_args.args[0], gs.URL)

    def test_failed_worker_cannot_delay_the_next_live_offer_for_twenty_seconds(self):
        worker = Mock()
        worker.query.return_value = None
        req = dict(offerScope=('one','Smolder',1),gt=10,lv=3,slots=[['A'],['B'],[]])
        with patch.object(advisor,'open',return_value=io.StringIO('{"heroes":[{"id":901,"name":"Smolder"}]}')), \
                patch.object(advisor,'fetch_live',return_value=self.raw), \
                patch.object(advisor.subprocess,'run',return_value=Mock(returncode=0, stdout=b'{}')) as retry:
            self.assertEqual(advisor.make_advise_fn(worker)(req)['heroId'], 901)
            self.assertLessEqual(retry.call_args.kwargs['timeout'], 2.)
