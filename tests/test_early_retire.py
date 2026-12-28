"""Idle prewarm retirement. No game, window, network, or audio."""
from concurrent.futures import ThreadPoolExecutor
import unittest
from threading import Event
from unittest.mock import patch,Mock
import choice_glow_hud as hud
import choice_square_light as fx


class EarlyRetire(unittest.TestCase):
    def setUp(self):
        fx.release_entry_cache(anchors=True)
        self.addCleanup(fx.release_entry_cache, anchors=True)
        self.enterContext(patch.object(hud, 'QueuedChoiceAudio'))
        self.enterContext(patch.object(hud,'Panel',side_effect=AssertionError('unexpected UI')))
        self.g = hud.ChoiceLights(self.fail)
        self.g.decoder_requested = True
        self.addCleanup(self.g.close)
        self.a = [(0,10,'gold','route')]
        self.b = [(1,20,'silver','route'),(2,21,'silver','route')]

    def fill(self):
        self.g.prewarm(self.a)
        self.wait()

    def wait(self):
        self.g.warmer.submit(bool).result(5)
        if self.g._idle_retire:self.g._idle_retire.result(5)

    def test_idle_worker_releases_while_warmer_cannot_progress(self):
        self.g.slots[0]._ensure_worker().submit(bool).result(3)
        self.fill()
        self.assertEqual(fx._film.cache_info().currsize,1)
        gate=Event()
        self.addCleanup(gate.set)
        self.g.warmer.submit(gate.wait,5)
        self.g.prewarm(self.b)
        self.g._idle_retire.result(3)
        self.assertEqual(fx._film.cache_info().currsize,0)
        gate.set()
        self.wait()
        self.assertEqual(fx._film.cache_info().currsize,1)

    def test_never_waits_for_busy_stream(self):
        self.fill()
        reader=fx._film(*fx.CLIPS['win'],'gold')
        with ThreadPoolExecutor(1) as idle:
            with fx._film_lock('win','gold'):
                idle.submit(fx.retire_idle,set(),Event()).result(2)
                self.assertIs(reader,fx._film(*fx.CLIPS['win'],'gold'))
        fx.retire_replaced(set(),Event())
        self.assertEqual(fx._film.cache_info().currsize,0)

    def test_active_and_cancelled_survive(self):
        self.fill()
        reader=fx._film(*fx.CLIPS['win'],'gold')
        stop=Event()
        fx.retire_idle({('win','gold')},stop)
        self.assertIs(reader,fx._film(*fx.CLIPS['win'],'gold'))
        stop.set()
        fx.retire_idle(set(),stop)
        self.assertIs(reader,fx._film(*fx.CLIPS['win'],'gold'))

    def test_nonshared_offer_keeps_standard_schedule(self):
        self.g.slots[0]._ensure_worker().submit(bool).result(3)
        self.fill()
        with patch.object(fx,'retire_idle') as idle:
            self.g.prewarm([(1,20,'gold','both')])
            self.wait()
            idle.assert_not_called()

    def test_no_new_worker_and_no_occupied_worker(self):
        self.fill()
        self.g.slots[1]._ensure_worker().submit(bool).result(3)
        with patch.object(fx,'retire_idle') as idle:
            self.g.prewarm(self.b)
            self.wait()
            idle.assert_not_called()
        self.assertIsNone(self.g.slots[0].worker)
        self.assertIsNone(self.g.slots[2].worker)

    def test_cancelled_job_does_not_build_a_queue_or_retire_reselected_clip(self):
        self.fill()
        gate=Event()
        self.addCleanup(gate.set)
        self.g.slots[0]._ensure_worker().submit(gate.wait,6)
        self.g.warmer.submit(gate.wait,6)
        with patch.object(fx,'retire_idle',wraps=fx.retire_idle) as idle:
            for _ in range(20):
                self.g.prewarm(self.b)
                self.g.prewarm(self.a)
            gate.set()
            self.wait()
            self.assertEqual(idle.call_count,1)
            self.assertTrue(idle.call_args.args[1].is_set())
            self.assertEqual(fx._film.cache_info().currsize,1)

    def test_stopped_executor_falls_back_to_regular_cleanup(self):
        self.fill()
        self.g.slots[0]._ensure_worker().shutdown()
        self.g.prewarm(self.b)
        self.wait()
        self.assertEqual(fx._film.cache_info().currsize,1)
        self.assertIn(('acquire',304,'silver'),fx._film.items)
