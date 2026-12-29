"""A detector legitimately waiting in the lobby must still report its own progress."""
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import patch

import live_feed as lf
import perf_runtime as perf


class LobbyHeartbeat(TestCase):
    def exercise(self, stop=False):
        now = 0.
        clock = lambda: now
        page = bytearray(4)
        tick = perf.LoopProgress('private-test', clock)
        tick.page = page
        reader = perf.ProgressReader('private-test', lambda *_: page, clock)
        workers = [dict(pid=9, name='检测', alive=True)]
        snapshots = {}
        waits = []

        def wait(seconds):
            nonlocal now
            waits.append(seconds)
            now += seconds
            if now % 2 == 0:
                snapshots[now] = reader.read(workers)
            return now >= 45.

        signal = SimpleNamespace(handle=1, wait=wait, close=lambda: None)
        system = SimpleNamespace(name='nt', path=SimpleNamespace(exists=lambda _: stop and now >= 45.))
        reader.read(workers)
        with patch.object(lf, 'os', system), patch.object(lf, 'managed', return_value=True), \
                patch.object(lf, '_game_absent', return_value=True), \
                patch.object(lf, 'read', return_value=lf._LOBBY), \
                patch.object(lf, 'OfferSignal', return_value=signal), \
                patch.object(perf, 'loop_progress', tick):
            self.assertEqual(lf.wait_for_detector('test-stop'), not stop)
        self.assertEqual(waits, [.5] * 90)
        self.assertEqual(set(snapshots.values()), {0}, snapshots)
        self.assertEqual(tick.serial, 45)
        self.assertEqual(reader.read(workers), 0)  # observe the last tick before the stall
        now += 16.
        self.assertEqual(reader.read(workers), 1)
        tick.tick()
        self.assertEqual(reader.read(workers), 0)

    def test_lobby_wait_then_wake(self):
        self.exercise()

    def test_stop_wins_during_lobby_wait(self):
        self.exercise(stop=True)

    def test_worker_that_never_ticks_still_triggers_j05(self):
        now = 0.
        reader = perf.ProgressReader('private-test', lambda *_: bytearray(4), lambda: now)
        workers = [dict(pid=9, name='检测', alive=True)]
        self.assertEqual(reader.read(workers), 0)
        now = 25.
        self.assertEqual(reader.read(workers), 5)
