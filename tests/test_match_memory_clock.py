"""Opening calculator lifetime, isolated test. No desktop access or game queries."""
import ast
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch
import unittest
import live_advisor as api


def coordinator():
    src=Path(api.__file__).with_name('watch_slots.py')
    tree=ast.parse(src.read_text('utf-8'))
    cls=next(x for x in tree.body if isinstance(x,ast.ClassDef) and x.name=='DetectionWarmup')
    scope=dict(time=SimpleNamespace(monotonic=lambda:2.),warm_up=Mock())
    exec(compile(ast.Module(body=[cls],type_ignores=[]),str(src),'exec'),scope)
    return scope['DetectionWarmup'],scope['warm_up']


class Opening(unittest.TestCase):
    def setUp(self):
        self.row=dict(gt=0,lv=1,gameMode='KIWI',champion='Test',liveSession='sessionA')
        self.gate=SimpleNamespace(open=False,nodes=[3,7,11,15])
        self.worker=Mock(process=None)
        self.adv=api.MatchAdvisor(self.worker,Mock())
        self.log=Mock(return_value=True)
        cls,self.warm=coordinator()
        self.det=cls(Mock(),self.log)
        self.det.metrics.span=Mock(return_value=__import__('contextlib').nullcontext())
        self.enterContext(patch.object(api,'stats_revision',return_value='pack'))
        self.ok=self.enterContext(patch.object(api.HEAVY_WORK,'allow',return_value=True))
        self.enterContext(patch.object(api,'fetch_live',side_effect=AssertionError('no extra reads')))
        self.enterContext(patch.object(api,'_metrics',return_value=Mock()))

    def arm(self):
        self.det.observe(1.,self.row,self.gate)
        msg=self.log.call_args.args[0]
        self.assertEqual(msg['event'],'game_ready')
        self.assertTrue(api._valid_observation(msg))
        self.adv.observe(msg,1.)
        self.worker.prepare.assert_not_called()
        self.warm.assert_called_once()

    def play(self,**kw):
        self.det.before_cards(4.,dict(self.row,**kw))
        signal=self.log.call_args.args[0]
        self.assertEqual(signal['event'],'warm_request')
        self.assertTrue(api._valid_observation(signal))
        return signal

    def test_starting_clock_does_not_replay_the_match_reset(self):
        self.arm()
        for t in range(500):self.det.before_cards(1.+.005*t,self.row)
        self.det.before_cards(3.9,dict(self.row,gt=.034))
        self.log.assert_called_once()
        signal=self.play(gt=1)
        self.det.before_cards(5.,dict(self.row,gt=1))
        self.assertEqual(self.log.call_count,2)
        for i in range(2):self.assertIsNone(self.adv.observe(signal,4.+i))
        self.worker.prepare.assert_called_once_with(('Test','pack'))
        self.worker.close.assert_called_once()
        self.warm.assert_called_once()

    def test_early_level_change_while_clock_is_zero(self):
        self.arm()
        self.adv.observe(self.play(lv=2),4.)
        self.worker.prepare.assert_called_once()

    def test_changed_session_and_previous_signal(self):
        self.arm()
        self.det.before_cards(2.,dict(self.row,gt=2,liveSession='sessionB'))
        self.log.assert_called_once()
        self.assertIsNone(self.det.pending_warm)
        self.adv.observe(dict(self.row,event='warm_request',t=4.,liveSession='sessionB'),4.)
        self.worker.prepare.assert_not_called()

    def test_withdraw_before_warm_and_already_in_play(self):
        self.arm()
        signal=self.play(gt=2)
        self.adv.end()
        self.adv.observe(signal,5.)
        self.worker.prepare.assert_not_called()
        for ch in [dict(gt=7),dict(lv=3),dict(liveSession=None),dict(liveSession='')]:
            self.det.reset_match()
            self.det.observe(6.,dict(self.row,**ch),self.gate)
            self.assertNotIn('warmOnClock',self.log.call_args.args[0])
            self.adv.observe(self.log.call_args.args[0],6.)
        self.assertEqual(self.worker.prepare.call_count,4)

    def test_empty_offer_bypasses_delay_and_stale_warmup(self):
        self.arm()
        self.adv.observe(dict(self.row,t=3.,event='choice_observation',state='OPEN',
                             offerId='A',visible_slots=[[],[],[]]),3.)
        self.worker.prepare.assert_called_once()
        self.adv.observe(self.play(gt=2),4.)
        self.worker.prepare.assert_called_once()

    def test_populated_offer_wins_even_without_warmup(self):
        self.arm()
        self.adv.offers.feed=Mock(return_value='result')
        self.assertEqual(self.adv.observe(dict(self.row,event='choice_observation',state='OPEN',
             offerId='A',visible_slots=[['test'],[],[]]),3.),'result')
        self.adv.observe(self.play(gt=2),4.)
        self.worker.prepare.assert_not_called()
        self.adv.offers.feed.assert_called_once()

    def test_pressure_replay_and_invalid_timestamp(self):
        self.arm()
        signal=self.play(gt=1)
        self.assertFalse(api._valid_observation(dict(signal,t='bad')))
        self.adv.observe(signal,3.,replay=True)
        self.ok.return_value=False
        self.adv.observe(signal,4.)
        self.worker.prepare.assert_not_called()

    def test_failed_signal_never_retries_on_captures(self):
        self.arm()
        self.log.side_effect=OSError('unavailable')
        self.det.before_cards(3.,dict(self.row,gt=3))
        self.det.before_cards(4.,dict(self.row,gt=4))
        self.assertEqual(self.log.call_count,2)
        self.det.metrics.count.assert_called_with('warm_request_log_failed')

    def test_advisor_restarted_after_clock_signal(self):
        import tempfile, json, time
        self.arm()
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'log'
            rows=[dict(self.log.call_args.args[0], t=time.time()-11),dict(self.play(gt=1),t=time.time())]
            path.write_bytes(b''.join(json.dumps(x).encode()+b'\n' for x in rows))
            for session,gt,pending in [('sessionA',1,True),('sessionA',0,False),('sessionB',2,None)]:
                with patch.object(api.live_feed,'detector_state',return_value=dict(self.row,gt=gt,liveSession=session)):
                    row=api._startup_observation(api.JsonTail(str(path),from_start=False))
                if pending is None:
                    self.assertIsNone(row)
                else:
                    self.assertEqual(row['event'],'warm_request')
                    with patch.object(api.live_feed,'managed',return_value=True),patch.object(api.live_feed,'detector_state',return_value=dict(self.row,gt=gt)):
                        w=Mock(process=None)
                        api.MatchAdvisor(w,Mock()).observe(row,4.)
                        self.assertEqual(w.prepare.called,pending)

    def test_restart_between_ready_and_request(self):
        self.arm()
        signal=self.play(gt=2)
        old=api.MatchAdvisor(self.worker,Mock())
        with patch.object(api.live_feed,'managed',return_value=True),patch.object(api.live_feed,'detector_state',return_value=dict(self.row,gt=2)):
            old.observe(dict(signal,liveSession='other'),4.)
            old.observe(dict(signal,champion='other'),4.)
            self.worker.prepare.assert_not_called()
            old.observe(signal,4.)
            old.observe(signal,4.1)
            self.worker.prepare.assert_called_once()
            old.end()
            old.observe(signal,4.2)
            self.worker.prepare.assert_called_once()

    def test_suspension_marker_does_not_start_a_worker_and_resumes_on_real_input(self):
        self.arm()
        marker=dict(self.row,event='choice_observation',state='OPEN',offerId='a',t=2.,
                    sourceUnavailable=True,sourceUnavailableReason='low-commit',visible_slots=[[],[],[]])
        self.ok.return_value=False
        self.adv.observe(marker,2.)
        self.ok.return_value=True
        self.adv.observe(marker,2.3)
        self.worker.prepare.assert_not_called()
        self.adv.offers.feed=Mock(return_value='fresh')
        fresh=dict(self.row,event='choice_observation',state='OPEN',offerId='a',t=2.5,visible_slots=[['current'],[],[]])
        self.assertEqual(self.adv.observe(fresh,2.5),'fresh')

    def test_suspension_masks_slots_without_discarding_a_valid_matching_result(self):
        from overlay_policy import DisplayPolicy
        from choice_results import current_offer
        d=DisplayPolicy()
        slots=[['one'],['two'],['three']]
        hand=dict(self.row,event='choice_observation',state='OPEN',offerId='a',t=2.,visible_slots=slots)
        d.observe_choice(hand)
        d.advice(dict(offerId='a',liveSession='sessionA',capturedAt=2.,slots=slots,candidates=[]),2.1)
        self.assertIsNotNone(d.pick)
        blank=dict(hand,t=2.2,visible_slots=[[],[],[]])
        with patch.object(d.recommendation_visit,'agrees_with_observation',return_value=True):
            d.observe_choice(blank)
            self.assertEqual(d.window_slots,slots)
            d.observe_choice(dict(blank,t=2.21,sourceUnavailable=True,sourceUnavailableReason='low-commit'))
            self.assertEqual(current_offer(d.pick,d.window_slots)['slots'],[[],[],[]])
        d.observe_choice(dict(hand,t=2.5,visible_slots=[['other'],['two'],['three']]))
        self.assertEqual(current_offer(d.pick,d.window_slots)['slots'],[[],['two'],['three']])
        d.observe_choice(dict(hand,t=2.6,liveSession='other'))
        self.assertIsNone(d.pick)

    def test_budget_recovers_without_sleeping_the_full_half_second(self):
        from perf_runtime import CommitBudget
        for remaining,wake,ok in [([113,384],1,True),([113,300,340,384],3,True),
                                   ([113,112,100,115,360,383],5,False)]:
            clock=[0.]
            def sleep(seconds):
                self.assertEqual(seconds,.1)
                clock[0]+=seconds
            sensor=Mock(side_effect=remaining)
            guard=CommitBudget(sensor,lambda:clock[0])
            self.assertFalse(guard.allow())
            guard.recover_scan(sleep)
            self.assertEqual(sensor.call_count,wake+1)
            self.assertAlmostEqual(clock[0],.1*wake)
            self.assertEqual(guard.allow(),ok)

    def test_reset_cancels_late_clock(self):
        self.arm()
        self.det.reset_match()
        self.det.before_cards(5.,dict(self.row,gt=2))
        self.log.assert_called_once()


if __name__=='__main__':unittest.main()
