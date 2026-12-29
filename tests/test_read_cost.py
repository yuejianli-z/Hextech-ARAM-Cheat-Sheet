"""Loading clock fallbacks, pacing, and the real detector/advisor boundary."""
import unittest
from urllib.error import HTTPError
from unittest.mock import patch

import game_states as gs
import live_feed as live
from test_loading_requests import replay


class CostTest(unittest.TestCase):
    def test_frozen_only_and_no_tick_lost(self):
        old = replay(active=45., duration=53.)
        now = replay(loading_level=1, active=45., duration=53.)
        self.assertFalse(old.clocks)
        self.assertLess(len(now.calls), len(old.calls) - 24)
        self.assertEqual(sorted(set(now.calls + now.clocks)), old.calls)
        self.assertEqual([t for t in now.calls if t >= 45.], [t for t in old.calls if t >= 45.])
        self.assertEqual([(t,p['state']) for t,p in old.rows], [(t,p['state']) for t,p in now.rows])
        self.assertEqual(old.flows, now.flows)
        self.assertLessEqual(max(b-a for a,b in zip(now.calls,now.calls[1:])),5.21)

    def test_no_probe_on_reconnect_startup_no_player_or_other_mode(self):
        for opt in ({'no_player':True}, {'late':True}, {'reconnect':True}, {'mode':'ARAM'}):
            self.assertFalse(replay(loading_level=1, **opt).clocks)

    def test_missing_short_reply_or_changed_game_falls_back_immediately_once(self):
        for data in (None, False, [], {}, {'gameMode':'ARAM', 'gameTime':.027},
                     {'gameMode':'KIWI','gameTime':.027,'isSpectator':True},
                     {'gameMode':'KIWI','gameTime':True}, {'gameMode':'KIWI','gameTime':float('nan')},
                     {'gameMode':'KIWI','gameTime':.028}, {'gameMode':'KIWI','gameTime':0.}):
            with self.subTest(reply=data):
                run = replay(loading_level=1,clock_reply=lambda t,h:data)
                self.assertEqual(len(run.clocks),1)
                self.assertIn(run.clocks[0],run.calls)
                self.assertTrue(all(ok for t,ok in run.frames if t>=run.clocks[0]))

    def test_real_fetch_on_optional_http_failure(self):
        raw_fetch=gs.fetch
        baseline=replay(active=35.,duration=40.)
        for code in (404,429,503):
            with self.subTest(code=code):
                def respond(t,health):
                    err = HTTPError(gs.CLOCK_URL,code,'offline',{'Retry-After':'2'},None)
                    with patch.object(gs._OPENER,'open',side_effect=err):
                        return raw_fetch(url=gs.CLOCK_URL,timeout=.25,health=health)
                run = replay(loading_level=1,clock_reply=respond,active=35.,duration=40.)
                self.assertEqual(len(run.clocks),1)
                trigger = run.clocks[0]
                next_full = next(t for t in run.calls if t >= trigger)
                self.assertEqual(round(next_full-trigger,2),0 if code==404 else 2.)
                self.assertIn((trigger,code==404),run.frames)
                self.assertLessEqual(len([t for t in run.calls if trigger<t<35]),
                                     len([t for t in baseline.calls if trigger<t<35]))
                self.assertTrue(any(p['state']=='in_game' and t<36 for t,p in run.rows))

    def test_shared_frame_is_loading_only(self):
        # Exercise the same encoding as Windows shared memory without named handles.
        with patch.object(live,'_open',return_value=bytearray(live.SIZE)), \
             patch.object(live,'OfferSignal'), patch.object(live.time,'monotonic',return_value=5.):
            pub=live.Publisher()
            player=dict(level=1, isDead=False, respawnTimer=0, championName='Hero')
            sample=dict(gameMode='KIWI',t=.027)
            self.assertFalse(pub.refresh_loading(.027,5.))
            pub.update(sample,player,4.2)
            session=pub.session
            self.assertFalse(pub.refresh_loading(.028,5.))
            self.assertTrue(pub.refresh_loading(.027,5.))
            with patch.object(live,'read',side_effect=lambda:live._load(pub.page)):
                self.assertIsNone(live.advisor_state(session))
                frame=live.detector_state()
                self.assertEqual((frame['champion'],frame['lv'],frame['liveSession']),('Hero',1,session))
                self.assertFalse(pub.refresh_loading(.027,6.4))
                pub.update(dict(sample,t=1.3),dict(player,level=3),5.)
                self.assertFalse(pub.refresh_loading(.027,5.))
                self.assertIsNotNone(live.advisor_state(session))
            for changed in (dict(isDead=True),dict(respawnTimer=3),dict(level=2),dict(championName=None)):
                pub.update(sample,dict(player,**changed),5.)
                self.assertFalse(pub.refresh_loading(.027,5.))
            pub.update(sample,player,5.)
            pub.update(None,None,5.)
            self.assertFalse(pub.refresh_loading(.027,5.))
            pub.end()
            self.assertFalse(pub.refresh_loading(.027,5.))

    def test_lobby_only(self):
        for before,log,gap in [('Lobby',None,.75), ('Lobby','ReadyCheck',.35),
                               ('Matchmaking',None,.35),('ReadyCheck',None,.35),
                               ('ChampSelect',None,.35),(None,None,.35)]:
            with patch.dict(gs._pt_cache,dict(phase=before,log_phase=log)), \
                 patch.object(gs,'lcu_phase',side_effect=StopIteration) as phase:
                with self.assertRaises(StopIteration):
                    gs.champ_select_payload(100.)
                phase.assert_called_once_with(min_gap=gap)
