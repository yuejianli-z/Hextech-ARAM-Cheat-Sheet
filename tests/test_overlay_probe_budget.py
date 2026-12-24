"""Desktop-read budgets without touching any game, window or real input."""
import unittest
from unittest.mock import Mock, patch
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

import choice_layout as layout
import playbook_overlay as hud
import scan_flow
import win_overlay as native
from shop_probe import locate_shop, shop_lane_box


class Capture:
    def __init__(self):
        self.boxes = []

    def grab(self, box):
        self.boxes.append(box)
        x, y, w, h = (box[k] for k in ('left','top','width','height'))
        out = np.zeros((h,w,4), np.uint8)
        out[:,:,0] = np.arange(x, x+w) % 256
        out[:,:,1] = (np.arange(y, y+h) % 256)[:,None]
        return out


class ProbeBudget(unittest.TestCase):
    def test_true_scoreboard_on_joint_tick_still_checks_both_rails(self):
        # The public suite needs a positive sample even without private captures.
        header = np.full((36,120,3), (46,32,10), dtype=np.uint8)
        header[14:18] = (40,135,197)
        header[24:33,55:65] = (40,135,197)
        self.assert_scoreboard_and_broken_rail(header)
        fixture = Path(__file__).resolve().parent / 'verification/release-replay/alistar-score-header.png'
        if fixture.is_file():
            with Image.open(fixture) as im:
                self.assert_scoreboard_and_broken_rail(np.array(im)[:,:,::-1].copy())

    def assert_scoreboard_and_broken_rail(self, header):
        for w,h in ((1280,720), (1920,1080), (2560,1440), (3840,2160)):
            rect = (-w,37,0,37+h)
            box = hud.scoreboard_box(rect)
            marker = cv2.resize(header,(box['width'],box['height']))
            def grab(region):
                x, y = box['left']-region['left'], box['top']-region['top']
                pixels = np.zeros((region['height'],region['width'],3),np.uint8)
                pixels[y:y+box['height']] = marker[:,-x:region['width']-x]
                return pixels
            source = Mock(grab=Mock(side_effect=grab))
            board = hud.ScoreboardProbe()
            get = board.joint_capture(lambda: source,rect)
            self.assertTrue(hud.scoreboard_visible(get,rect))
            self.assertEqual(source.grab.call_count,2)
            marker[:,:box['width']//4] = 0
            self.assertFalse(hud.scoreboard_visible(get,rect))

    def test_joint_views_match_native_crops_without_reusing_a_stale_frame(self):
        for w,h in ((1280,720), (1920,1080), (2560,1440), (3840,2160)):
            rect = (-w,-83,0,h-83)
            target = (123,rect,'game')
            capture = Capture()
            board = hud.ScoreboardProbe()
            for tick in (1., 2.):
                get = board.joint_capture(lambda: capture, rect)
                self.assertFalse(board.poll(target,True,False,get,tick))
                self.assertIsNone(locate_shop(get(),rect))
                box = shop_lane_box(rect)
                np.testing.assert_array_equal(get().grab(box),Capture().grab(box))
            self.assertEqual(len(capture.boxes),2)
            self.assertEqual(capture.boxes[0],shop_lane_box(rect))
            self.assertTrue(board.poll(target,True,True,board.joint_capture(self.fail,rect),3.))

    def test_reroll_read_once_and_fallback_outside_the_strip(self):
        rect = (-3840,40,0,2200)
        frames = [f for count in (3,4) for f in layout.viewport_frames(3840,2160,count)]
        boxes = [layout.reroll_box(rect,f) for f in frames]
        capture = Capture()
        strip = layout.ProbeStrip(capture,boxes)
        for box in boxes:
            np.testing.assert_array_equal(strip.grab(box),Capture().grab(box))
        self.assertEqual(len(capture.boxes),1)
        self.assertLess(capture.boxes[0]['height'],60)
        outside = hud.scoreboard_box(rect)
        np.testing.assert_array_equal(strip.grab(outside),Capture().grab(outside))
        self.assertEqual(len(capture.boxes),2)

    def test_checking_both_layouts_reads_all_seven_buttons_in_one_strip(self):
        capture = Capture()
        rect = (0,0,3840,2160)
        with patch.object(layout,'still_visible',return_value=True):
            found = scan_flow.page_frames(capture,rect,active_count=3,
                                          tail_occlusions=[(500,0,950,1450)],button_visible=True)
        self.assertEqual(len(found),3)
        self.assertEqual(len(capture.boxes),1)
        self.assertLess(capture.boxes[0]['height'],60)

    def test_static_badge_keeps_z_order_but_repairs_a_lost_topmost_flag(self):
        panel = Mock(desired=True, disabled=False, over_game=True, game=42, hwnd=41,
                     visible=True, hidden_by_focus=False, backgrounded=False, last_top=0.,
                     shown_at=0., preserve_game_cursor=False,view_kind='status')
        with (patch.object(native,'u32') as win,patch.object(native,'foreground',return_value=42),
              patch.object(native,'_topmost') as topmost, patch.object(native,'time') as clock):
            win.PeekMessageW.return_value = win.IsIconic.return_value = False
            win.IsWindowVisible.return_value = panel._above_game.return_value = True
            topmost.return_value = True
            for i in range(1,121):
                clock.time.return_value = i*.5
                native.Panel.tick(panel)
            panel._present_foreground.assert_not_called()
            topmost.return_value = False
            clock.time.return_value = 61.
            native.Panel.tick(panel)
            panel._present_foreground.assert_called_once_with()
