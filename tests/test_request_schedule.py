"""Offline state-worker request cadence, cold-start and stale client checks."""
from collections import Counter
from concurrent.futures import Future
from contextlib import redirect_stdout
import io
import json
from pathlib import Path
import subprocess
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch
from urllib.error import HTTPError, URLError

import game_states as gs


def session(qid=2400, pending=False):
    return dict(queueId=qid, localPlayerCellId=1, myTeam=[dict(cellId=1,championId=11)],
                allowSubsetChampionPicks=pending, actions=[])


def compare(module, phase, ticks=25, *, hint=None, choices=None, qid=2400, pending=False):
    """Identical clock and server for two snapshots. Never run a real process."""
    calls = Counter()
    state = dict(tick=0)
    def now():
        return 1700000000. + state['tick'] * .4
    def advance(_):
        state['tick'] += 1
    def get(req, timeout):
        assert req.get_method() == 'GET'
        path = req.full_url.rsplit('/',1)[1]
        if '/lol-gameflow/' in req.full_url and path == 'session':
            path = 'roster'
        calls[path] += 1
        if path == 'gameflow-phase':
            data = phase
        elif path == 'session':
            if phase == 'GameStart':
                raise HTTPError('local', 404, '', {}, None)
            data = session(qid, pending)
        elif path == 'roster':
            data = dict(phase=phase, gameData=dict(queue=dict(id=qid,gameMode='ARAM' if qid==450 else 'KIWI')))
        elif path == 'subset-champion-list':
            if isinstance(choices, Exception):
                raise choices
            data = choices
        else:
            raise AssertionError(path)
        return io.BytesIO(json.dumps(data).encode())
    def live(**_):
        calls['2999'] += 1
        if phase == 'InProgress':
            return dict(gameData=dict(gameMode='KIWI',gameTime=5.+state['tick']))
    cache = dict(pt=('12345','fixture') if phase is not None else None, phase=None, phase_at=0.,
                 at=now(),neg_at=0., log_phase=None)
    def fallback():
        log.phase=hint
        module._pt_cache.update(game_process=False,process_probe_at=now())
    log = module._LiveDraftLog(module._parse_draft)
    with tempfile.TemporaryDirectory() as tmp, patch.dict(module._pt_cache,cache,clear=True), \
            patch.dict(module._draft,dict(at=0.,phase=None,data=None),clear=True), \
            patch.dict(module._champ,dict(at=0.,id=11,name='A'),clear=True), \
            patch.object(module,'_poll_draft_log',side_effect=fallback), \
            patch.object(module,'_client_log',log), patch.object(module,'Metrics'), \
            patch.object(module,'lcu_port_token',side_effect=lambda:module._pt_cache.get('pt')), \
            patch.object(module,'_refresh_champions'), patch.object(module,'fetch',side_effect=live), \
            patch.object(module._OPENER,'open',side_effect=get), patch.object(module.time,'time',side_effect=now), \
            patch.object(module.time,'sleep',side_effect=advance), redirect_stdout(io.StringIO()):
        path = Path(tmp)/'states.jsonl'
        module._run_state(str(path),.4,5.,ticks,None)
        rows = [json.loads(line) for line in path.read_text('utf8').splitlines()]
    return dict(calls), rows


class RequestSchedule(unittest.TestCase):
    def setUp(self):
        self.cache = dict(pt=None,at=0.,phase=None,phase_at=0.,neg_at=0.)
        self.enterContext(patch.dict(gs._pt_cache,self.cache, clear=True))
        self.enterContext(patch.dict(gs._champ))
        self.enterContext(patch.dict(gs._draft,dict(at=0.,phase=None,data=None),clear=True))

    def test_no_game_api_in_direct_lobby_queue_readycheck(self):
        for phase in gs._PREGAME:
            calls,_ = compare(gs,phase)
            self.assertEqual(calls,{'gameflow-phase':13 if phase == 'Lobby' else 25})

    def test_same_queue_may_change_mode_on_next_tick(self):
        def flow(mode):
            return dict(phase='ChampSelect',gameData=dict(queue=dict(id=8101,gameMode=mode)))
        def response(*a,**kw):
            return io.BytesIO(json.dumps(session(8101)).encode())
        with patch.object(gs,'lcu_phase',return_value='ChampSelect'), \
                patch.object(gs,'lcu_port_token',return_value=('12345','fixture')), \
                patch.object(gs,'_gameflow_session',side_effect=[flow('ARAM'),flow('KIWI'),flow('ARAM')]), \
                patch.object(gs._OPENER,'open',side_effect=response):
            self.assertEqual([gs.lcu_draft(0, require_kiwi=True)['kiwiConfirmed'] for _ in range(3)],
                             [False, True, False])

    def test_first_live_loss_invalidates_cached_phase(self):
        gs._pt_cache.update(phase='InProgress',phase_at=100.)
        seen=[]
        def draft(*_):
            seen.append(gs._pt_cache['phase_at'])
        with tempfile.TemporaryDirectory() as folder, patch.object(gs,'Metrics'), \
                patch.object(gs,'champ_select_payload',side_effect=draft), \
                patch.object(gs,'fetch',side_effect=[dict(gameData=dict(gameTime=8.,gameMode='KIWI')),None]), \
                patch.object(gs.time,'time',return_value=100.4), redirect_stdout(io.StringIO()):
            gs._run_state(str(Path(folder)/'state.jsonl'),0,5.,2,None)
            self.assertEqual(seen,[100.,0.])

    def test_idle_rescue_and_active_sampling_are_distinct(self):
        for args in (dict(phase=None,hint='Lobby'),dict(phase=None)):
            calls,_ = compare(gs,**args)
            self.assertNotIn('2999',calls)
        for args in (dict(phase='None'),dict(phase='EndOfGame')):
            calls,_ = compare(gs,**args)
            self.assertEqual(calls['2999'],5)
        calls,_ = compare(gs,'InProgress')
        self.assertEqual(calls,{'gameflow-phase':1,'2999':25})

    def test_new_evidence_bypasses_idle_delay(self):
        poll = gs._IdleLiveProbe()
        gs._pt_cache.update(log_phase='Lobby',process_probe_at=100.,game_process=False)
        self.assertFalse(poll.due(None,True,100.))
        self.assertFalse(poll.due(None,True,100.4))
        gs._pt_cache['game_process']=True
        self.assertTrue(poll.due(None,True,100.8))
        self.assertTrue(poll.due('Lobby',True,100.8))
        self.assertTrue(poll.due('GameStart',True,100.8))
        self.assertTrue(poll.due('InProgress',False,100.9))
        gs._pt_cache.update(log_phase=None,game_process=False)
        self.assertTrue(poll.due(None,True,102.)) # stale process snapshot

    def test_unavailable_snapshot_preserves_midgame_rescue(self):
        poll = gs._IdleLiveProbe()
        gs._pt_cache.update(log_phase='Lobby',process_probe_at=100.)
        self.assertTrue(poll.due(None,True,100.))
        self.assertFalse(poll.due(None,True,100.4))
        self.assertTrue(poll.due(None,True,102.))

    def test_closed_draft_after_launch_does_not_trigger_more_session_gets(self):
        calls,_ = compare(gs,'GameStart')
        self.assertEqual(calls['session'],1)
        self.assertEqual(calls['2999'],25)

    def test_ordinary_draft_skips_optional_endpoint_and_kiwi_keeps_fast_switches(self):
        calls,rows = compare(gs,'ChampSelect',pending=True,qid=450,choices=[11,55])
        self.assertNotIn('subset-champion-list',calls)
        self.assertFalse(any(r.get('gameMode') for r in rows))
        calls,rows = compare(gs,'ChampSelect',pending=True,choices=[11,55])
        self.assertEqual(calls,{'gameflow-phase':25,'session':25,'subset-champion-list':25})
        self.assertTrue(all(r['draft']['initialChoices']==[11,55] and r['gameMode']=='KIWI' for r in rows))

    def test_subset_failures_never_invalidate_the_healthy_client(self):
        for err in (TimeoutError(),HTTPError('local',403,'',{},None),URLError(ConnectionRefusedError())):
            calls,rows = compare(gs,'ChampSelect',pending=True,choices=err)
            self.assertEqual(calls['session'],25)
            self.assertTrue(all(r['draft']['readInitialTitles'] and r['gameMode']=='KIWI' for r in rows))

    def test_cim_timeout_pending_does_not_block_or_submit_twice(self):
        pool = Mock()
        pool.submit.return_value = Future()
        gs._pt_cache['lookup_pool'] = pool
        with patch.object(gs,'_lcu_client_presence',return_value=(7,)) as ids:
            for _ in range(10):
                self.assertIsNone(gs.lcu_port_token())
            pool.submit.assert_called_once()
            pool.submit.return_value.set_result((('12231','fixture'),'discovery_ready'))
            ids.return_value=(8,)
            self.assertIsNone(gs.lcu_port_token())
            self.assertIsNone(gs._pt_cache['pt'])
            pool.submit.return_value = Future()
            self.assertIsNone(gs.lcu_port_token())
            pool.submit.return_value.set_result((('12239','new'),'discovery_ready'))
            self.assertEqual(gs.lcu_port_token(),('12239','new'))

    def test_no_cim_when_no_client_or_ambiguous_arguments(self):
        pool=Mock()
        gs._pt_cache['lookup_pool']=pool
        with patch.object(gs,'_lcu_client_presence',return_value=()):
            self.assertIsNone(gs.lcu_port_token())
            pool.submit.assert_not_called()
        for out in ('--app-port=1234\n--remoting-auth-token=foo',
                    '--app-port=1234 --app-port=2345 --remoting-auth-token=foo',
                    '--app-port=1234 --remoting-auth-token=foo --remoting-auth-token=bar',
                    '--app-port=65536 --remoting-auth-token=foo',
                    '--app-port=0 --remoting-auth-token=foo'):
            with patch.object(gs.subprocess,'run',return_value=SimpleNamespace(stdout=out)):
                self.assertIsNone(gs._discover_endpoint()[0])

    def test_renewal_keeps_valid_endpoint_then_invalidates_changed_or_multiple_ux(self):
        pool=Mock()
        pool.submit.return_value=Future()
        endpoint=('12345','fixture')
        gs._pt_cache.update(lookup_pool=pool,pt=endpoint,at=1000.,endpoint_owner=(8,))
        with patch.object(gs.time,'time',return_value=1591.) as clock, \
                patch.object(gs,'_lcu_process_ids',return_value=(8,)) as procs:
            self.assertEqual(gs.lcu_port_token(),endpoint)
            self.assertEqual(gs.lcu_port_token(),endpoint)
            pool.submit.assert_called_once()
            procs.return_value=(8,9)
            clock.return_value+=2.
            self.assertIsNone(gs.lcu_port_token())
            self.assertIsNone(gs._pt_cache['pt'])
            procs.return_value=(9,)
            pool.submit.return_value.set_result((endpoint,'discovery_ready'))
            clock.return_value+=2.
            self.assertIsNone(gs.lcu_port_token())

    def test_unknown_endpoint_owner_requires_revalidation_after_snapshot_recovers(self):
        endpoint = ('12221','fixture')
        for ids in ((8,), (8,9), ()):
            with self.subTest(ids=ids), patch.dict(gs._pt_cache,self.cache,clear=True), \
                    patch.object(gs.time,'time',return_value=1000.) as clock, \
                    patch.object(gs,'_lcu_process_ids',return_value=None) as processes, \
                    patch.object(gs,'_discover_endpoint',return_value=(endpoint,'discovery_ready')):
                self.assertEqual(gs.lcu_port_token(), endpoint)
                self.assertIsNone(gs._pt_cache['endpoint_owner'])
                gs._pt_cache['lookup_pool']=Mock()
                processes.return_value=ids
                clock.return_value+=2.
                self.assertIsNone(gs.lcu_port_token())
                self.assertIsNone(gs._pt_cache['pt'])

    def launch(self, final, pending=False):
        replies = [io.BytesIO(json.dumps(session(pending=pending)).encode())]
        if pending:
            replies.append(io.BytesIO(b'[11,13]'))
        replies.append(final if isinstance(final, Exception) else io.BytesIO(json.dumps(final).encode()))
        gs._forget_draft()
        with patch.object(gs,'lcu_phase',return_value='ChampSelect') as phase, \
                patch.object(gs,'lcu_port_token',return_value=('12345','fixture')), \
                patch.object(gs,'_refresh_champions'), patch.object(gs.time,'time',return_value=1000.) as clock, \
                patch.object(gs._OPENER,'open',side_effect=replies):
            self.assertEqual(gs.champ_select_payload()['heroId'],None if pending else 11)
            phase.return_value='GameStart'
            clock.return_value+=.4
            return gs.lcu_champion()[0], gs.lcu_draft()

    def test_final_swap_updates_both_hero_and_allies_without_a_pending_draft(self):
        final = session()
        final['myTeam'][0]['championId']=13
        allies, enemies = [13,30,31,32,33], [11,40,41,42,43]
        flow = dict(phase='GameStart',gameData=dict(teamOne=[dict(championId=n) for n in allies],
                                                   teamTwo=[dict(championId=n) for n in enemies]))
        for pending in (False,True):
            hero, draft = self.launch(final, pending)
            self.assertEqual(hero,13)
            self.assertEqual(draft['selfChampionId'],hero)
            self.assertFalse(draft.get('initialSelectionPending'))
            self.assertEqual(gs.gameflow_roster(flow,draft),dict(allies=allies,enemies=enemies))

    def test_final_conflicting_identity_or_mode_retracts_the_draft(self):
        for fields in (dict(isSpectating=True), dict(isCoopVsAI=True), dict(gameMode='ARAM'),
                       dict(queueId=3270),dict(localPlayerCellId=2,myTeam=[dict(cellId=2,championId=13)])):
            with self.subTest(fields=fields):
                self.assertEqual(self.launch(dict(session(),**fields)),(None,None))
                self.assertTrue(gs._draft.get('launch_veto'))
        duplicate = session()
        duplicate['myTeam'].append(dict(cellId=1,championId=13))
        self.assertEqual(self.launch(duplicate),(None,None))
        self.assertEqual(self.launch(HTTPError('local',404,'',{},None),pending=True),(None,None))
        self.assertEqual(self.launch(HTTPError('local',404,'',{},None))[0],11)

    def test_late_hero_change_reaches_loading_consumer_before_heartbeat(self):
        tick = [0]
        def advance(_):
            tick[0]+=1
            gs._pt_cache['phase']='GameStart'
        final = session()
        final['myTeam'][0]['championId']=13
        replies = [io.BytesIO(json.dumps(session()).encode()), TimeoutError(),
                   io.BytesIO(json.dumps(final).encode())]
        flow = dict(phase='GameStart',gameData=dict(queue=dict(id=2400,gameMode='KIWI')))
        gs._pt_cache.update(phase='ChampSelect',pt=('12345','fixture'))
        with tempfile.TemporaryDirectory() as tmp, patch.object(gs,'Metrics'), \
                patch.object(gs,'lcu_phase',side_effect=lambda **_:gs._pt_cache['phase']), \
                patch.object(gs,'lcu_port_token',return_value=gs._pt_cache['pt']), \
                patch.object(gs,'_client_log',gs._LiveDraftLog(gs._parse_draft)), \
                patch.object(gs,'_refresh_champions'),patch.object(gs,'fetch',return_value=None), \
                patch.object(gs,'_gameflow_session',return_value=flow), \
                patch.object(gs._OPENER,'open',side_effect=replies),redirect_stdout(io.StringIO()), \
                patch.object(gs.time,'time',side_effect=lambda:1000.+.4*tick[0]), \
                patch.object(gs.time,'sleep',side_effect=advance):
            path = Path(tmp)/'states.jsonl'
            gs._run_state(str(path),.4,5.,6,None)
            rows = [json.loads(line) for line in path.read_text('utf8').splitlines()]
        loading = [r for r in rows if r['state']==gs.LOADING]
        self.assertEqual([r['heroId'] for r in loading],[11,13])
        self.assertEqual([r['draft']['selfChampionId'] for r in loading],[11,13])
        self.assertTrue(all(r['gameMode']=='KIWI' for r in loading))

    def test_launch_check_does_not_cross_in_progress_boundary(self):
        def payload(n):
            row=session()
            row['myTeam'][0]['championId']=n
            return io.BytesIO(json.dumps(row).encode())
        with patch.object(gs,'lcu_phase',return_value='GameStart') as phase, \
                patch.object(gs,'lcu_port_token',return_value=('12345','fixture')), \
                patch.object(gs,'_refresh_champions'), patch.object(gs.time,'time',return_value=100.) as clock, \
                patch.object(gs._OPENER,'open',side_effect=[payload(11),payload(13)]) as op:
            self.assertEqual(gs.lcu_champion()[0],11)
            phase.return_value='InProgress'
            gs.lcu_champion()
            phase.return_value='GameStart'
            clock.return_value+=2.
            self.assertEqual(gs.lcu_champion()[0],13)
            self.assertEqual(op.call_count,2)

    def test_discovery_distinguishes_timeout_access_denied_and_missing_arguments(self):
        for outcome,reason in ((PermissionError(),'denied'),(subprocess.TimeoutExpired('fixture',5),'timeout'),
                               (SimpleNamespace(returncode=42),'no_arguments'),(SimpleNamespace(returncode=41),'multiple')):
            with patch.object(gs.subprocess,'run',side_effect=[outcome]):
                self.assertEqual(gs._discover_endpoint(),(None,'discovery_'+reason))

    def test_repeated_rejection_always_revokes_endpoint(self):
        for code in (401,403):
            gs._pt_cache.update(pt=('12345','fixture'))
            gs._endpoint_failure('12345',HTTPError('local',code,'',{},None),100.,'phase')
            self.assertIsNone(gs._pt_cache['pt'])
        with patch.object(gs.time,'time',return_value=101.), patch.object(gs,'_lcu_client_presence',return_value=(7,)), \
                patch.object(gs.subprocess,'run',side_effect=AssertionError('throttle')):
            self.assertIsNone(gs.lcu_port_token())

    def test_corrupt_phase_and_duplicate_local_identity_are_rejected(self):
        with patch.object(gs,'lcu_port_token',return_value=('1234','fixture')), \
                patch.object(gs._OPENER,'open',return_value=io.BytesIO(b'["ChampSelect"]')):
            self.assertIsNone(gs.lcu_phase())
        body=session()
        body['myTeam'].append(dict(cellId=1,championId=17))
        with self.assertRaises(ValueError):
            gs._parse_draft(body)

    def test_sparse_bench_does_not_shift_next_hero_or_clear_the_local_team(self):
        base = session()
        for value in (None, {}, '22', False, 0, -23, 11.5, 1, 2**32):
            row = dict(base, benchChampions=[dict(championId=1), dict(championId=value), dict(championId=3)])
            parsed=gs._parse_draft(row)
            self.assertEqual(parsed['bench'],[])
            self.assertEqual(parsed['selfChampionId'],11)
        row['benchChampions'][1]={'championId':2}
        self.assertEqual(gs._parse_draft(row)['bench'], [1,2,3])

    def test_discovery_failures_back_off_and_restart_on_changed_ux(self):
        clock=[100.]
        with patch.object(gs.time,'time',side_effect=lambda: clock[0]), \
                patch.object(gs,'_lcu_process_ids',return_value=(7,)) as processes, \
                patch.object(gs,'_discover_endpoint',return_value=(None,'discovery_denied')) as lookup:
            for duration in (2.,4.,8.,16.,20.,20.):
                previous=lookup.call_count
                self.assertIsNone(gs.lcu_port_token())
                clock[0] += duration-.1
                self.assertIsNone(gs.lcu_port_token())
                self.assertEqual(lookup.call_count,previous+1)
                clock[0] += .1
            processes.return_value=(8,)
            lookup.return_value=(('12111','fixture'),'discovery_ready')
            gs._pt_cache['neg_at']=clock[0]
            clock[0]+=1.1
            self.assertEqual(gs.lcu_port_token(),('12111','fixture'))

    def test_live_identity_uses_one_authority_for_both_consumers(self):
        active = dict(riotId='A#2', summonerName='A')
        mine = dict(riotIdGameName='A', riotIdTagLine='2', summonerName='A', championName='Beta')
        other = dict(riotId='A#1', summonerName='A', championName='Alpha')
        packet = dict(activePlayer=active, allPlayers=[other, mine], gameData=dict(gameTime=1., gameMode='KIWI'))
        champs = dict(Alpha=dict(id=11,zh='A'), Beta=dict(id=13,zh='B'))
        with patch.object(gs, 'CHAMPS', champs), patch.object(gs, '_refresh_champions'):
            def check(player):
                self.assertIs(gs._player_packet(packet)[1], player)
                self.assertEqual(gs.sample_of(packet)['heroId'], 13 if player else None)
            check(mine)
            packet['allPlayers'] = [other]
            check(None)
            packet['allPlayers'] = [mine, dict(other, riotId='A#2')]
            check(None)
            packet['activePlayer'] = dict(summonerName='A')
            check(None)
            packet['allPlayers'] = [mine]
            check(mine)
            packet['activePlayer'] = dict(active, riotIdGameName='A', riotIdTagLine='1')
            check(None)

    def test_stale_draft_can_only_be_replaced_by_a_real_packet(self):
        for process, mode in ((False, 'KIWI'), (True, 'KIWI'), (True, 'ARAM'), (True, None), (None, 'KIWI')):
            tick = [0]
            requests = []
            def now():
                return 1700000000. + tick[0] * .4
            def advance(delay):
                tick[0] += 1
            def draft(now):
                gs._pt_cache.update(game_process=process, process_probe_at=now,
                                    process_probe_ids=None if process is None else (7,))
                return dict(state=gs.CHAMP_SELECT, source='fixture', heroId=11, hero='A', gameMode='KIWI')
            def live(**kwargs):
                requests.append(tick[0])
                if tick[0] >= 5:
                    return dict(gameData=dict(gameTime=5., gameMode=mode))
            with tempfile.TemporaryDirectory() as tmp, patch.object(gs, 'Metrics'), \
                    patch.object(gs.time, 'time', side_effect=now), patch.object(gs.time, 'monotonic', side_effect=now), \
                    patch.object(gs.time, 'sleep', side_effect=advance), patch.object(gs, '_refresh_champions'), \
                    patch.object(gs, 'champ_select_payload', side_effect=draft), patch.object(gs,'fetch',side_effect=live), \
                    redirect_stdout(io.StringIO()):
                path = Path(tmp)/'states.jsonl'
                gs._run_state(str(path), .4, 5., 14, None)
                rows = [json.loads(line) for line in path.read_text('utf8').splitlines()]
            self.assertEqual(rows[0]['state'], gs.CHAMP_SELECT)
            if process is False:
                self.assertEqual(requests, [])
                self.assertEqual(rows[-1]['state'], gs.CHAMP_SELECT)
            else:
                self.assertEqual(requests, [0, 3, *range(6, 14)] if process else [0, *range(5, 14)])
                self.assertEqual(rows[-1]['state'], gs.IN_GAME)
                self.assertEqual(rows[-1].get('gameMode'), mode)
                self.assertNotIn('draft', rows[-1])

    def test_missing_phase_backoff_ends_with_success_or_new_draft(self):
        clock = [100.]
        pt = ('12345','fixture')
        gs._pt_cache.update(pt=pt)
        failures = [HTTPError('local', code,'',{},None) for code in (404, 500, 404)]
        with patch.object(gs, 'lcu_port_token', return_value=pt), \
                patch.object(gs.time, 'time', side_effect=lambda: clock[0]), \
                patch.object(gs._OPENER, 'open', side_effect=[
                    failures[0], failures[1], io.BytesIO(b'"Lobby"'), failures[2], io.BytesIO(b'"ReadyCheck"')
                ]) as op:
            self.assertIsNone(gs.lcu_phase(0))
            clock[0] += .4
            self.assertIsNone(gs.lcu_phase(0))
            clock[0] += .4
            self.assertIsNone(gs.lcu_phase(0))
            self.assertEqual(op.call_count, 2)
            gs._pt_cache['retry_on_draft'] = True
            self.assertEqual(gs.lcu_phase(0), 'Lobby')
            self.assertIsNone(gs.lcu_phase(0))
            self.assertEqual(gs.lcu_phase(0), 'ReadyCheck')
            self.assertEqual(op.call_count, 5)

    def test_endpoint_rejections_throttle_until_success_or_ux_restart(self):
        port = '12345'
        gs._pt_cache.update(process_last_ids=(7,))
        for now, delay in ((100.,0.), (101.,5.), (107.,10.), (118.,20.), (139.,20.)):
            gs._endpoint_failure(port, ConnectionRefusedError(), now, 'session')
            self.assertEqual(gs._pt_cache['rediscover_after'], now + delay)
            gs._clear_endpoint_errors('phase')
            self.assertIsNone(gs._pt_cache['pt'])
        gs._clear_endpoint_errors('session')
        gs._endpoint_failure(port, ConnectionRefusedError(), 140., 'session')
        self.assertEqual(gs._pt_cache['rediscover_after'], 140.)
        gs._endpoint_failure(port, ConnectionRefusedError(), 141., 'session')
        with patch.object(gs,'_lcu_process_ids',return_value=(8,)):
            gs._lcu_client_presence(141.1)
        self.assertNotIn('rediscover_after', gs._pt_cache)

    def test_post_game_uses_existing_snapshot_and_unknown_clients_keep_rescue(self):
        poll = gs._IdleLiveProbe()
        gs._pt_cache.update(lookup_pool=Mock(), game_process=False, process_probe_at=100.,process_probe_ids=(7,))
        self.assertFalse(poll.due('EndOfGame',True,101.6))
        self.assertTrue(poll.due('EndOfGame',True,102.0))
        gs._pt_cache.update(game_process=None, process_probe_at=102.,process_probe_ids=None)
        self.assertTrue(poll.due(None,True,102.))
        self.assertFalse(poll.due(None,True,102.4))
        self.assertTrue(poll.due(None,True,104.))
        self.assertTrue(poll.due('InProgress',True,104.4))
