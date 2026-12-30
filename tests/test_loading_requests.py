"""Offline state loop with a virtual clock and deterministic client/Live Client replies."""
import os
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, MagicMock, patch
import game_states as gs

def replay(*, module=gs, ready=10., active=20., duration=25., absent=3.,
           no_player=False, no_roster=False, missing=False, swap=False,
           reconnect=False, late=False, lost=False, deny=False, no_disk=False,
           lag=0., mode='KIWI', loading_level=3, clock_reply=None,
           hide_local_name=False, empty_first=False):
    clock=SimpleNamespace(t=0.)
    clock.time=clock.monotonic=lambda:clock.t
    def sleep(dt): clock.t=round(clock.t+dt,5)
    clock.sleep=sleep
    calls=[];flows=[];outputs=[];frames=[];polls=[];clocks=[]
    draft=dict(selfChampionId=1,kiwiConfirmed=True,team=[dict(championId=i) for i in range(1,6)])
    draft['team'][0]['isSelf'] = True
    def client(now):
        polls.append(now)
        phase='InProgress'
        if not late and now<.4:phase='ChampSelect'
        if swap and now>=4:draft['team'][4]['championId']=11
        if deny and now>=4:module._draft['launch_veto']=True
        if reconnect and now>=2:phase='Reconnect'
        module._pt_cache.update(phase=phase,phase_at=now,game_process=now>=absent,
                                process_probe_ids=(2,),process_probe_at=now)
        if phase=='ChampSelect':
            return dict(state=module.CHAMP_SELECT,gameMode=mode,source='lcu-champ-select',
                        heroId=1,hero='C1',draft=draft)
    def flow():
        flows.append(clock.t)
        if no_roster or (missing and len(flows)==1):return None
        return dict(phase='InProgress',gameData=dict(gameMode=mode,
                    teamOne=[dict(championId=p['championId']) for p in draft['team']],
                    teamTwo=[dict(championId=i) for i in range(6,11)]))
    def fetch(**kw):
        t=clock.t
        if kw.get('url') == module.CLOCK_URL:
            clocks.append(t)
            if clock_reply is not None:
                return clock_reply(t, kw['health'])
            return dict(gameMode=mode, gameTime=.027 if t<active else t-active+1.1)
        calls.append(t)
        if t<ready or (lost and 22<=t<22.4):
            sleep(lag)
            return None
        players=[dict(riotId=str(i),level=loading_level if t<active else 3,isDead=False,respawnTimer=0,
                    rawChampionName='game_character_displayname_C'+str(i),
                    team='ORDER' if i<6 else 'CHAOS') for i in (1,3,2,5,4,10,9,8,7,6)]
        if hide_local_name:
            players[0].pop('rawChampionName')
        if empty_first and t==next(v for v in calls if v>=ready):players.clear()
        if missing and t==next(v for v in calls if v>=ready):players.pop()
        return dict(gameData=dict(gameMode=mode,gameTime=0 if no_player else
                                      (.027 if t<active else t-active+1.1)),
                    activePlayer=dict(riotId='1'),allPlayers=[] if no_player else players)
    def write(row):
        outputs.append((clock.t,dict(row)))
        journal.failures=int(no_disk and clock.t<12)
        return not journal.failures
    journal=SimpleNamespace(failures=0,write=write)
    feed=Mock(interrupted=False)
    feed.refresh_loading.return_value=True
    feed.update=lambda sample,player,received:frames.append((clock.t, sample is not None))
    with patch.dict(module._pt_cache,dict(pt=(123,'fake')),clear=True), \
         patch.dict(module._draft,dict(data=draft),clear=True), \
         patch.dict(module._champ,dict(id=1,name='C1'),clear=True), \
         patch.multiple(module,os=SimpleNamespace(path=os.path,makedirs=Mock()),time=clock,
            Metrics=MagicMock(),progress=Mock(),loop_progress=Mock(),fetch=fetch,
            _client_log=SimpleNamespace(launch_at=None),champ_select_payload=client,
            _gameflow_session=flow,_refresh_champions=Mock(),
            CHAMPS={'C'+str(i):dict(id=i,zh='C'+str(i)) for i in range(1,12)},
            EventJournal=Mock(return_value=journal)):
        module._run_state('mock',.4,5.,int((duration+.39999)/.4),feed)
    return SimpleNamespace(calls=calls,flows=flows,rows=outputs,frames=frames,polls=polls,clocks=clocks)

class LoadingRequests(unittest.TestCase):
    def test_local_id_survives_empty_first_frame_then_clock_only_loading(self):
        for empty in (False, True):
            with self.subTest(empty=empty):
                control = replay(loading_level=1, empty_first=empty)
                run = replay(loading_level=1, empty_first=empty, hide_local_name=True)
                self.assertEqual((run.calls,run.flows,run.clocks), (control.calls,control.flows,control.clocks))
                self.assertTrue(run.clocks)
                live = [row for t,row in run.rows if row.get('t') is not None]
                self.assertEqual(live[-1]['state'], 'in_game')
                if empty:
                    self.assertIsNone(live[0].get('heroId'))
                self.assertTrue(all(row['heroId']==1 for row in live[int(empty):]))
                roster = next(row['loadingRoster'] for row in live if (row.get('loadingRoster') or {}).get('cardRows'))
                self.assertEqual(roster['cardRows'][0], [1,3,2,5,4])

    def test_no_launch_id_for_unconfirmed_or_vetoed_hand_off(self):
        run = replay(deny=True, hide_local_name=True)
        self.assertEqual(run.rows[-1][1]['state'], 'in_game')
        self.assertIsNone(run.rows[-1][1]['heroId'])

    def test_one_membership_and_real_columns(self):
        r=replay()
        self.assertEqual(r.flows,[.4])
        cards=[(t,d['loadingRoster']) for t,d in r.rows if (d.get('loadingRoster') or {}).get('cardRows')]
        self.assertTrue(cards)
        self.assertEqual(cards[0][1]['cardRows'],[[1,3,2,5,4],[10,9,8,7,6]])
        self.assertLessEqual(cards[0][0],10.4)
        self.assertEqual(r.rows[-1][1]['state'],'in_game')
        self.assertLessEqual(len([x for x in r.calls if x<10]),9)
        self.assertFalse(any(t<3 for t in r.calls))
        self.assertEqual([t for t,b in r.frames],r.calls)
        self.assertTrue(all(b for t,b in r.frames if t>=10))
        tt=[t for t in r.calls if t>=10]
        self.assertLessEqual(max(round(y-x,3) for x,y in zip(tt,tt[1:])),.8)
        self.assertEqual([x for x in r.calls if x>=21],[round(21.2+.4*i,2) for i in range(10)])
    def test_incomplete_roster_and_missing_column(self):
        r=replay(missing=True)
        self.assertEqual(r.flows,[.4,2.4])
        a=[t for t in r.calls if t>=10]
        self.assertAlmostEqual(a[1]-a[0],.4)
        self.assertTrue(any(gs._full_teams((d.get('loadingRoster') or {}).get('cardRows')) for t,d in r.rows))
    def test_recheck_after_change_not_disk_failure(self):
        self.assertEqual(len(replay(swap=True).flows),2)
        self.assertEqual(replay(no_disk=True).flows,[.4])
        self.assertEqual(len(replay(no_roster=True).flows),5)
        r=replay(deny=True)
        self.assertFalse(any(d.get('loadingRoster') for t,d in r.rows if 4<=t<10))
    def test_no_player_does_not_cause_busy_loop_or_end(self):
        r=replay(no_player=True,duration=60.)
        self.assertLess(len(r.calls),44)
        self.assertEqual(r.flows,[.4])
        self.assertEqual({d['state'] for t,d in r.rows if t>.4},{'waiting'})
        self.assertTrue(all(y[0]-x[0]<5.6 for x,y in zip(r.rows,r.rows[1:])))

    def test_long_startup_wait_and_slow_read(self):
        stalled=replay(ready=40.,active=44.,duration=50.)
        pending=[t for t in stalled.calls if 16<=t<40]
        self.assertLessEqual(len(pending),13)
        self.assertEqual(stalled.flows,[.4])
        self.assertTrue(any(p['state']=='in_game' and t<=44.4 for t,p in stalled.rows))
        slow=replay(ready=10.,absent=0.,lag=1.2)
        self.assertAlmostEqual(slow.calls[1]-slow.calls[0],1.6)

    def test_publication_does_not_skip_a_heartbeat_or_simulate_an_outage(self):
        r=replay(active=180.,duration=185.)
        pending=[(t,p) for t,p in r.rows if 10.4<=t<180]
        self.assertGreater(len(pending),30)
        self.assertTrue(all(b[0]-a[0]<5.6 for a,b in zip(pending,pending[1:])))
        self.assertEqual({p['state'] for t,p in pending},{'waiting'})
        self.assertTrue(all(p['loadingRoster']==pending[0][1]['loadingRoster'] for t,p in pending))
        self.assertEqual([t for t,b in r.frames],r.calls)
        self.assertFalse(any(not ok for t,ok in r.frames if t>=10.4))
        self.assertTrue(all(round(b-a,3)<=.8 for a,b in zip(r.calls,r.calls[1:]) if a>=10.4))
    def test_unconfirmed_and_reentry_use_normal_cadence(self):
        self.assertEqual(replay(late=True,ready=0,active=0,duration=2).calls,[0.,.4,.8,1.2,1.6])
        # Existing fallback probes immediately on reconnect and again once
        # the process is present. Recheck every tick if already running.
        self.assertEqual(replay(reconnect=True,duration=4).calls,[2.,3.2,3.6])
        self.assertEqual([x for x in replay(reconnect=True,absent=0,duration=4).calls
                          if x>=2],[2.,2.4,2.8,3.2,3.6])
        self.assertEqual(replay(mode='CLASSIC',duration=2).calls,[.4,.8,1.2,1.6])
        self.assertEqual([x for x in replay(lost=True).calls if 21.6<=x<=22.8],[21.6,22.,22.4,22.8])
    def test_bounds_and_explicit_reset(self):
        with patch.dict(gs._pt_cache,{},clear=True),patch.dict(gs._draft,{},clear=True):
            c=gs._LoadingReads()
            self.assertFalse(c.wait_before_first(gs.CHAMP_SELECT,'KIWI','GameStart',.1))
            c.observed(None,False,.1,.1)
            self.assertTrue(c.wait_before_first(gs.LOADING,'KIWI','InProgress',.5))
            self.assertFalse(c.wait_before_first(gs.LOADING,'KIWI','Reconnect',.6))
            self.assertIsNone(c.begin)
            self.assertFalse(gs._full_teams([[1]*5,[1,2,3,4,False]]))
            self.assertFalse(gs._full_teams([[1]*4,[1]*5]))
