"""Exercise the game manual with simulated key states only."""
import unittest
from unittest.mock import patch
from types import SimpleNamespace
from playbook_interaction import BOOK_KEY, GuideInput
import playbook_overlay as hud


class ManualAccess(unittest.TestCase):
    def setUp(self):
        self.book = GuideInput()
        self.guide = SimpleNamespace(identity=(1, 10), progress=SimpleNamespace(routes=[{}]))
        self.assertFalse(self.poll())

    def poll(self, *keys, tab=False, active=True, entry=False):
        return self.book.poll(self.guide, active, lambda k: 0x8000 if k in keys else 0,
                              tab, entry, tab_switch=False)

    def test_held_during_scoreboard_opens_on_release(self):
        self.assertFalse(self.poll(BOOK_KEY, tab=True))
        self.assertTrue(self.poll(BOOK_KEY))
        self.assertTrue(self.poll(BOOK_KEY))
        self.assertEqual(self.book.visit, 1)
        self.assertFalse(self.poll())

    def test_tap_escape_modifier_and_focus_cancel_deferred_open(self):
        self.poll(BOOK_KEY, tab=True)
        self.assertFalse(self.poll())
        self.assertFalse(self.poll(BOOK_KEY, tab=True))
        self.assertFalse(self.poll(BOOK_KEY, 0x1B, tab=True))
        self.assertFalse(self.poll(BOOK_KEY))
        self.poll()
        self.poll(BOOK_KEY, tab=True)
        self.assertFalse(self.poll(BOOK_KEY, 0x11))
        self.assertFalse(self.poll(BOOK_KEY))
        self.poll()
        self.poll(BOOK_KEY, tab=True)
        self.assertFalse(self.poll(active=False))
        self.assertFalse(self.poll(BOOK_KEY))
        self.assertFalse(self.poll())
        self.assertTrue(self.poll(BOOK_KEY, 0x10))

    def test_hold_while_waiting_for_routes_or_focus(self):
        for missing in ("routes", "foreground"):
            with self.subTest(missing=missing):
                seen = self.book.visit
                if missing == "routes":
                    self.guide.progress.routes = []
                    self.assertFalse(self.poll(BOOK_KEY))
                    self.guide.progress.routes = [{}]
                else:
                    self.assertFalse(self.poll(BOOK_KEY, active=False))
                self.assertFalse(self.poll(BOOK_KEY))
                for _ in range(5):
                    self.assertTrue(self.poll(BOOK_KEY))
                self.assertEqual(self.book.visit, seen + 1)
                self.assertFalse(self.poll(BOOK_KEY, 0x1B))
                self.assertFalse(self.poll(BOOK_KEY))
                self.assertFalse(self.poll())
                self.assertTrue(self.poll(BOOK_KEY))
                self.assertFalse(self.poll())

    def test_first_sample_alone_or_chord_never_opens(self):
        for modifier in (0x11, 0x12, 0x5B, 0x5C, 0x1B):
            self.assertFalse(self.poll(active=False))
            self.assertFalse(self.poll(BOOK_KEY, modifier))
            self.assertFalse(self.poll(BOOK_KEY))
            self.assertFalse(self.poll(BOOK_KEY))
            self.assertFalse(self.poll())
        self.assertFalse(self.poll(active=False))
        self.assertFalse(self.poll(BOOK_KEY))
        self.assertFalse(self.poll())
        self.assertFalse(self.poll())
        self.assertEqual(self.book.visit, 0)

    def test_circle_even_when_key_state_is_always_zero(self):
        self.assertTrue(self.poll(entry=True))
        self.assertTrue(self.poll())
        self.assertFalse(self.poll(tab=True))
        self.assertTrue(self.poll())
        self.assertTrue(self.book.pinned)
        self.assertFalse(self.poll(active=False))
        self.guide.progress.routes=[]
        self.assertFalse(self.poll(entry=True))

    def test_escape_held_before_scoreboard_cancels_request(self):
        self.assertFalse(self.poll(0x1B))
        self.assertFalse(self.poll(BOOK_KEY, 0x1B, tab=True))
        self.assertFalse(self.poll(BOOK_KEY))
        self.assertFalse(self.poll(BOOK_KEY))
        self.assertFalse(self.poll())
        self.assertTrue(self.poll(BOOK_KEY))

    def test_no_auto_reopen_after_escape(self):
        self.assertTrue(self.poll(BOOK_KEY))
        self.assertFalse(self.poll(BOOK_KEY,0x1B))
        self.assertFalse(self.poll(BOOK_KEY))
        self.assertFalse(self.poll())
        self.assertTrue(self.poll(BOOK_KEY))

    def test_wake_on_press_and_release_even_when_tab_strip_off(self):
        for check_tab in (True, False):
            for before in (True, False):
                now=[0.]
                def state(k):
                    self.assertIn(k, (9, BOOK_KEY) if check_tab else (BOOK_KEY,))
                    if k==9:
                        return 0
                    return 0x8000 if before != (now[0] >= .024) else 1
                with patch.object(hud, 'time') as timer:
                    timer.monotonic.side_effect=lambda:now[0]
                    timer.sleep.side_effect=lambda t:now.__setitem__(0,now[0]+t)
                    hud.wait_tab_edge(.12, state, False, book_down=before, check_tab=check_tab)
                self.assertAlmostEqual(now[0],.03)

    def test_steady_state_waits_without_repainting(self):
        now=[0.]
        with patch.object(hud, 'time') as timer:
            timer.monotonic.side_effect=lambda:now[0]
            timer.sleep.side_effect=lambda t:now.__setitem__(0,now[0]+t)
            hud.wait_tab_edge(.12, lambda k:1, False, book_down=False)
        self.assertAlmostEqual(now[0],.12)
