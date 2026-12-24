import unittest
from unittest.mock import Mock
from pathlib import Path
import overlay_hotkey
from overlay_hotkey import PageHotkey
from overlay_policy import DisplayPolicy


class HotkeyLivePath(unittest.TestCase):
    def test_only_draft_page_keys_can_be_registered(self):
        register, unregister = Mock(return_value=True), Mock()
        for delta, command, letter in ((-1, 0x4859, "J"), (1, 0x485A, "L")):
            key = PageHotkey(delta, register, unregister)
            self.assertFalse(key.sync(False, 47))
            register.assert_not_called()
            self.assertTrue(key.sync(True, 47))
            self.assertTrue(key.sync(True, 47))
            register.assert_called_once_with(47, command, 0x4003, ord(letter))
            key.sync(False)
            key.close()
            unregister.assert_called_once_with(47, command)
            register.reset_mock()
            unregister.reset_mock()
        with self.assertRaises(ValueError):
            PageHotkey("Alt+B", register, unregister)

    def test_retired_settings_cannot_register_a_live_shortcut(self):
        root = Path(overlay_hotkey.__file__).parent
        for module in ("overlay.py", "win_overlay.py", "overlay_hotkey.py", "panel_tactical.py", "panel_phase_views.py"):
            text = (root / module).read_text("utf8")
            for name in ("toggleStrategy", "0x4858", "hotkeyLabel", "Alt+B", "Ctrl+Alt+K", "take_hotkey"):
                self.assertNotIn(name, text, module)

    def test_closed_manual_stays_hidden_during_death_heartbeats(self):
        p=DisplayPolicy();p.update_state({'state':'death','heroId':82},0)
        p.manual=True;self.assertEqual(p.choose(1),'strategy')
        p.manual=False;p.suppressed=True
        for t in range(2,21):
            p.update_state({'state':'death','heroId':82,'respawn':20-t},t)
            self.assertIsNone(p.choose(t))
        p.update_state({'state':'in_game','heroId':82},22)
        p.update_state({'state':'death','heroId':82},23)
        self.assertIsNone(p.choose(23))
