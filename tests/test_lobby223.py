"""Only anonymous, fresh, current-client lobby metadata goes to the desktop."""
from concurrent.futures import Future
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import Mock, patch
from urllib.error import HTTPError
import json, unittest
import game_states as g


def fixture():
    return {'members': [{'displayName': 'anonymous-test', 'summonerId': 'sensitive'}]*3,
            'gameConfig': {'gameMode': 'KIWI', 'queueId': 2400, 'maxLobbySize': 5}}


class HomeLobby(unittest.TestCase):
    def setUp(self):
        self.t = 1000.
        self.pool = Mock()
        self.pool.submit.side_effect = lambda fn, cred: Future()
        self.cache = g._pt_cache
        self.enterContext(patch.dict(self.cache, dict(
            client_pair=(1,2), process_probe_ids=(2,), process_probe_at=self.t, game_process=False,
            pt=('50001','fake'), endpoint_owner=(2,), at=self.t, lookup_pool=self.pool,
            phase_at=self.t, phase='Lobby'), clear=True))
        self.enterContext(patch.object(g.time, 'time', side_effect=lambda:self.t))
        self.enterContext(patch.object(g.time, 'monotonic', side_effect=lambda:self.t))
        self.http=self.enterContext(patch.object(g,'_read_local_json',return_value=fixture()))
        self.enterContext(patch.object(g, '_client_log', g._LiveDraftLog(g._parse_draft)))
        self.display=g._LobbyDisplay()

    def tick(self, dt=0., phase='Lobby'):
        self.t+=dt
        self.cache.update(process_probe_at=self.t,phase_at=self.t,phase=phase)
        return self.display.poll(True,phase)

    def test_private_fields_do_not_survive_worker(self):
        result=g._read_party(self.cache['pt'])
        self.assertEqual(result[:2], ((3,'海克斯大乱斗'),'ok'))
        self.assertNotIn('anonymous-test',str(result))
        request=self.http.call_args.args[0]
        self.assertEqual(request.full_url,'https://127.0.0.1:50001/lol-lobby/v2/lobby')
        self.assertEqual(request.get_method(),'GET')
        self.assertLessEqual(self.http.call_args.kwargs['timeout'],.25)

    def test_empty_inconsistent_or_unsupported(self):
        for change in [dict(members=[]),dict(members=[None]),dict(gameConfig=None),
                       dict(gameConfig={'queueId':2400}),dict(gameMode='ARAM'),
                       dict(queueId=450),dict(isCustom=True),
                       dict(gameConfig={'gameMode':'KIWI','queueId':450}),
                       dict(gameConfig={'gameMode':'ARAM','queueId':2400}),
                       dict(gameConfig={'gameMode':'ARAM','maxLobbySize':2}),
                       dict(gameConfig={'gameMode':'unknown'})]:
            self.assertIsNone(g._lobby_summary(fixture()|change),change)
        for mode,queue,label in [('KIWI',3270,'海克斯大乱斗'),('ARAM',450,'极地大乱斗'),
                                 ('CLASSIC',430,'召唤师峡谷')]:
            data=fixture()|dict(gameConfig=dict(gameMode=mode,queueId=queue))
            self.assertEqual(g._lobby_summary(data),(3,label))

    def test_stop_at_phase_edges_and_never_block(self):
        self.assertEqual(self.tick(),dict(lobbyPhase='Lobby'))
        job=self.display.job
        job.set_running_or_notify_cancel()
        self.assertEqual(self.tick(.4),dict(lobbyPhase='Lobby'))
        self.assertEqual(self.tick(.4,'Matchmaking'),dict(lobbyPhase='Matchmaking'))
        job.set_result(((3,'海克斯大乱斗'),'ok',0.,.15))
        self.assertEqual(self.tick(.4,'Matchmaking'),dict(lobbyPhase='Matchmaking'))
        self.assertEqual(self.tick(.4,'ReadyCheck'),dict(lobbyPhase='ReadyCheck'))
        for phase in ['ChampSelect','GameStart','InProgress','EndOfGame','None',None]:
            self.assertEqual(self.tick(.4,phase),{})
        self.assertEqual(self.pool.submit.call_count,1)

    def test_snapshot_or_credentials_must_be_current(self):
        for changes in [dict(game_process=True),dict(game_process=None),dict(client_pair=None),
                        dict(process_probe_at=self.t-2),dict(phase_at=self.t-3),
                        dict(process_probe_ids=(2,3)),dict(process_probe_ids=(4,))]:
            with patch.dict(self.cache,changes):
                self.assertFalse(self.display.poll(True,'Lobby'))
        for changes in [dict(at=self.t-590),dict(endpoint_owner=(7,)),dict(discovery=object()),
                        dict(pt=None),dict(lookup_pool=None)]:
            with patch.dict(self.cache,changes):
                self.assertEqual(self.display.poll(True,'Lobby'),dict(lobbyPhase='Lobby'))
        self.assertFalse(self.display.poll(False,'Lobby'))
        self.pool.submit.assert_not_called()

    def test_matchmaking_log_never_initiates_member_lookup(self):
        g._client_log.path='fixture'
        g._client_log.phase=self.cache['log_phase']='Matchmaking'
        g._client_log.owner=(1,2)
        self.assertEqual(self.tick(0,None),dict(lobbyPhase='Matchmaking'))
        self.assertFalse(g._restart_idle(self.t))
        g._client_log.owner=(3,2)
        self.assertFalse(self.tick(0,None))
        self.pool.submit.assert_not_called()

    def test_throttle_expiry_and_late_response(self):
        self.tick()
        self.display.job.set_result(g._read_party(self.cache['pt']))
        self.assertEqual(self.tick(.4),dict(lobbyPhase='Lobby',partySize=3,lobbyMode='海克斯大乱斗'))
        self.tick(9.)
        self.assertEqual(self.pool.submit.call_count,1)
        self.tick(1.)
        self.assertEqual(self.pool.submit.call_count,2)
        self.assertEqual(self.tick(2.),dict(lobbyPhase='Lobby'))
        self.display.job.set_result(g._read_party(self.cache['pt']))
        self.assertEqual(self.tick(.4),dict(lobbyPhase='Lobby'))

    def test_http_backoff_without_touching_game_routes(self):
        self.http.side_effect=HTTPError('fixture',429,'',{'Retry-After':'60'},None)
        self.tick()
        self.display.job.set_result(g._read_party(self.cache['pt']))
        self.assertEqual(self.tick(.4),dict(lobbyPhase='Lobby'))
        self.tick(59.)
        self.assertEqual(self.pool.submit.call_count,1)
        self.tick(2.)
        self.assertEqual(self.pool.submit.call_count,2)
        self.assertNotIn('phase_retry',self.cache)
        self.assertNotIn('route_pauses',self.cache)

    def _observe_room(self, *, phase='Lobby', snapshot=(2,), game=False, delay=0.):
        # Exercise the real independent phase and process caches, unlike tick().
        def process():
            self.cache.update(client_pair=(1,2),game_process=game)
            return snapshot
        def read(*_):
            self.t+=delay
            return phase
        def submit(fn,pt):
            f=Future()
            f.set_result(fn(pt))
            return f
        self.pool.submit.side_effect=submit
        self.enterContext(patch.dict(g._draft))
        self.enterContext(patch.dict(g._champ))
        self.enterContext(patch.object(g,'_poll_draft_log'))
        self.probe=self.enterContext(patch.object(g,'_lcu_process_ids',side_effect=process))
        self.phase_read=self.enterContext(patch.object(g,'_lcu_json',side_effect=read))

    def test_quiet_room_keeps_phase_and_party_between_normal_reads(self):
        self._observe_room()
        self.cache.update(phase_at=0.,process_probe_at=0.)
        start=self.t
        for tick in range(25):
            self.t=start+.4*tick
            self.assertIsNone(g.champ_select_payload(self.t))
            row=self.display.poll(True,self.cache['phase'])
            self.assertEqual(row.get('lobbyPhase'),'Lobby',tick)
            self.assertTrue(g._restart_idle(self.t),tick)
            if tick:
                self.assertEqual((row.get('partySize'),row.get('lobbyMode')),(3,'海克斯大乱斗'))
        self.assertEqual(self.phase_read.call_count,13)
        self.assertEqual(self.probe.call_count,9)
        self.assertEqual(self.pool.submit.call_count,1)

    def test_cached_room_does_not_survive_replaced_client_or_failed_snapshot(self):
        self._observe_room()
        for ids in ((9,),(),None,(2,9)):
            with self.subTest(ids=ids),patch.dict(self.cache),patch.object(g,'_lcu_process_ids',return_value=ids):
                self.cache.update(process_probe_at=self.t-1.2,phase_at=self.t-.4)
                g.champ_select_payload(self.t)
                self.assertEqual(self.display.poll(True,self.cache['phase']),{})
                self.assertFalse(g._restart_idle(self.t))
        self.phase_read.assert_not_called()
        self.pool.submit.assert_not_called()

    def test_cached_room_stops_when_game_appears(self):
        self._observe_room(game=True)
        self.cache.update(process_probe_at=self.t-1.,phase_at=self.t-.4)
        g.champ_select_payload(self.t)
        self.assertFalse(g._restart_idle(self.t))
        self.assertEqual(self.display.poll(True,self.cache['phase']),{})
        self.phase_read.assert_not_called()
        self.pool.submit.assert_not_called()

    def test_slow_reply_crossing_snapshot_deadline_preserves_queue(self):
        self._observe_room(phase='Matchmaking',delay=.23)
        self.cache.update(process_probe_at=self.t-.8,phase_at=self.t-.8)
        g.champ_select_payload(self.t)
        self.assertEqual(self.display.poll(True,self.cache['phase']),dict(lobbyPhase='Matchmaking'))
        self.assertFalse(g._restart_idle(self.t))
        self.phase_read.assert_called_once()
        self.probe.assert_called_once()

    def test_state_log_edges_independent_of_heartbeat_and_game_mode(self):
        def phase(**_):
            return self.cache['phase']
        phases=iter(['Lobby','Matchmaking','ReadyCheck','None','None'])
        def advance(dt):
            self.t+=dt
            self.cache.update(phase=next(phases),phase_at=self.t,process_probe_at=self.t)
        def submit(fn,pt):
            f=Future()
            f.set_result(fn(pt))
            return f
        self.pool.submit.side_effect=submit
        with TemporaryDirectory() as folder, patch.object(g,'lcu_phase',side_effect=phase), \
                patch.object(g,'_poll_draft_log'),patch.object(g,'progress'),patch.object(g,'Metrics'), \
                patch.object(g.time,'sleep',side_effect=advance),patch.object(g,'fetch',return_value=None):
            path=Path(folder)/'states.jsonl'
            g._run_state(str(path),.4,30.,5,None)
            text=path.read_text('utf8')
            records=[json.loads(line) for line in text.splitlines()]
        self.assertEqual([r.get('lobbyPhase') for r in records],
                         ['Lobby','Lobby','Matchmaking','ReadyCheck',None])
        self.assertEqual([r.get('partySize') for r in records],[None,3,None,None,None])
        self.assertTrue(all(r['state']=='offline' and 'gameMode' not in r for r in records))
        self.assertNotIn('sensitive',text)
        self.assertNotIn('anonymous-test',text)
        self.assertNotIn('fake',text)
        self.assertEqual(self.pool.submit.call_count,1)


if __name__=='__main__':
    unittest.main()
