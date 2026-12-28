"""The match feed stays alive even when its calculator can go idle."""
import sys
from pathlib import Path
import unittest
from unittest.mock import Mock, patch

if not any(Path(entry).name == 'vision' for entry in sys.path if entry):
    sys.path.insert(0, str(Path(__file__).parent / 'src'))
import live_advisor as advisor


class CalculatorLifetime(unittest.TestCase):
    def setUp(self):
        self.budget = Mock(trim_idle=False)
        self.budget.allow.return_value = True
        self.rev = 'table1'
        for name, obj in [('HEAVY_WORK', self.budget), ('_metrics', Mock()),
                          ('stats_revision', lambda: self.rev)]:
            patcher = patch.object(advisor, name, obj)
            patcher.start()
            self.addCleanup(patcher.stop)
        self.worker = Mock(process=None)
        def prepare(key):
            self.worker.process = key
        self.worker.prepare.side_effect = prepare
        self.worker.close.side_effect = lambda: setattr(self.worker, 'process', None)
        def calculate(req):
            prepare(req['offerScope'][1:])
            return {'heroId':119}
        self.calculate = Mock(side_effect=calculate)
        self.match = advisor.MatchAdvisor(self.worker, self.calculate)

    def beat(self, t, lv, replay=False, **kw):
        row = dict(t=t, gt=t, lv=lv, gameMode='KIWI', page_visible=False, champion='Draven')
        return self.match.observe(dict(row, **kw), t, replay=replay)

    def hand(self, t, lv, state='OPEN', **kw):
        row = dict(event='choice_observation', offerId='one', state=state,
                   visible_slots=[['A'], ['B'], ['C'], ['D']])
        return self.beat(t, lv, **dict(row, **kw))

    def test_heartbeats_do_not_keep_closed_hand_alive(self):
        self.hand(0, 3)
        self.hand(1, 3, 'NONE')
        for t in (2, 7, 11):
            self.beat(t, 3)
            self.match.idle(t)
            self.assertIsNotNone(self.worker.process)
        self.match.idle(12)
        self.assertIsNone(self.worker.process)
        for t in range(13, 120, 5):
            self.beat(t, 4)
        self.assertIsNone(self.worker.process)

    def test_next_level_and_pressure_recovery(self):
        for lv in (6, 10, 14):
            self.match.end()
            self.budget.trim_idle = True
            self.beat(1, lv)
            self.assertIsNone(self.worker.process)
            self.budget.trim_idle = False
            self.beat(2, lv)
            self.assertEqual(self.worker.process, ('Draven', self.rev))
            self.budget.allow.return_value = False
            self.match.idle(3)
            self.assertIsNone(self.worker.process)
            self.budget.allow.return_value = True
            self.beat(4, lv)
            self.assertIsNone(self.worker.process)
            self.beat(10, lv)
            self.assertIsNotNone(self.worker.process)
        self.calculate.assert_not_called()

    def test_hand_reopens_within_grace_and_rerolls(self):
        self.hand(0, 7)
        self.hand(1, 7, 'NONE')
        self.beat(2, 7)
        self.hand(11, 7)
        self.match.idle(13)
        self.assertIsNotNone(self.worker.process)
        self.hand(14, 7, visible_slots=[['A'], [], ['C'], ['D']])
        self.assertEqual(self.calculate.call_count, 2)
        self.hand(15, 7, visible_slots=[['A'], ['E'], ['C'], ['D']])
        self.assertEqual(self.calculate.call_count, 3)
        self.worker.close.assert_not_called()

    def test_post15_shard_and_unexpected_real_hand(self):
        self.hand(0, 15)
        self.hand(1, 15, 'NONE')
        self.beat(2, 15)
        self.match.idle(12)
        self.beat(22, 15)
        self.hand(30, 18, visible_slots=[[], [], []])
        self.hand(31, 18, choiceKind='stat_shard')
        self.assertIsNone(self.worker.process)
        self.assertEqual(self.hand(32, 18, visible_slots=[['A'],['B'],['C']])['heroId'], 119)
        self.assertEqual(self.calculate.call_count, 2)

    def test_no_speculation_on_replay_bad_level_or_wrong_mode(self):
        self.beat(1, 6, replay=True)
        self.beat(2, 6, page_visible=True)
        self.beat(3, '6')
        self.beat(4, None)
        self.beat(5, 6, gameMode='OTHER')
        self.beat(6, 6, event='headliner')
        self.worker.prepare.assert_not_called()

    def test_eligibility_cancels_timer_and_query_rechecks_revision(self):
        self.hand(0, 3)
        self.hand(1, 3, 'NONE')
        self.beat(2, 5)
        self.beat(7, 6)
        self.match.idle(14)
        self.assertIsNotNone(self.worker.process)
        self.rev = 'table2'
        self.hand(19, 7)
        self.assertEqual(self.worker.process, ('Draven','table2'))
        self.match.end()
        self.assertIsNone(self.match.served_level)
        self.assertIsNone(self.worker.process)

    def test_preload_error_never_blocks_a_real_hand(self):
        self.worker.prepare.side_effect = OSError()
        self.beat(1, 10)
        self.beat(3, 10)
        self.worker.prepare.assert_called_once()
        self.assertEqual(self.hand(4, 11)['heroId'],119)

    def test_unknown_closed_or_open_observations_do_not_infer_a_pick(self):
        self.hand(0, 11)
        self.beat(1, 12)
        self.match.idle(18)
        self.assertIsNotNone(self.worker.process)
        self.hand(19, 11, 'NONE')
        self.beat(20, 12, page_visible=None)
        self.match.idle(31)
        self.assertIsNotNone(self.worker.process)
        self.match.idle(96)
        self.assertIsNone(self.worker.process)
