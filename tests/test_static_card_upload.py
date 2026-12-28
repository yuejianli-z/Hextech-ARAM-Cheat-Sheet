"""Real GDI memory DC. No HWND, screen grab, or assistant process."""
import ctypes
import unittest
from unittest.mock import patch

from PIL import Image, ImageDraw

import win_overlay as win
from layer_pixels import premultiplied_bgra


class Sink(win.Panel):
    def __init__(self, kind):
        self.view_kind = kind
        self._memdc = self._hbmp = self._bits = self._stock_bitmap = None
        self._bitmap_size = self._glow_surface = self._sct = None
        self.hwnd = self._pressed = None
        self._controls, self._actions = {}, []
        self.visible = self.desired = False
        self.snapshot = None

    def _commit_bitmap(self, w, h):
        assert self._bitmap_size == (w, h)
        self.snapshot = ctypes.string_at(self._bits, w*h*4)


def make_image(size):
    im = Image.new('RGBA', size, (129, 238, 15, 0))
    draw = ImageDraw.Draw(im)
    for i in range(256):
        draw.line((i, 0, size[0]-1-i, size[1]-1), (90, 255-i, 219, i))
    return im


class StaticCardUpload(unittest.TestCase):
    def panel(self, kind):
        result = Sink(kind)
        self.addCleanup(result.close)
        return result

    def test_commit_then_release_and_repaint(self):
        for kind in ('inline', 'choice-ranks'):
            panel = self.panel(kind)
            dc = None
            for size in ((1954,180), (1954,180), (512,256), (1940,90)):
                im = make_image(size)
                panel._upload(im)
                self.assertEqual(panel.snapshot, premultiplied_bgra(im))
                self.assertIsNotNone(panel._memdc)
                if dc is not None:
                    self.assertEqual(panel._memdc, dc)
                dc = panel._memdc
                self.assertIsNone(panel._hbmp)
                self.assertIsNone(panel._bits)
                self.assertIsNone(panel._bitmap_size)
                self.assertIsNone(panel._stock_bitmap)
            panel.hide()

    def test_other_kinds_small_and_decorative_unchanged(self):
        for kind in ('playbook','strategy','draft', 'loading-reading', None):
            panel = self.panel(kind)
            panel._upload(make_image((512,256)))
            self.assertIsNotNone(panel._hbmp)
        panel = self.panel('inline')
        panel._upload(make_image((511,256)))
        self.assertIsNotNone(panel._hbmp)
        panel.decorative_alpha = 200
        panel._upload(make_image((512,256)))
        self.assertIsNotNone(panel._hbmp)

    def test_recovery_after_failed_commit(self):
        panel = self.panel('inline')
        im = make_image((512,256))
        with patch.object(panel, '_commit_bitmap', side_effect=OSError('fake')):
            with self.assertRaises(OSError):
                panel._upload(im)
        self.assertIsNotNone(panel._hbmp)
        panel._upload(im)
        self.assertIsNone(panel._hbmp)
        self.assertEqual(panel.snapshot, premultiplied_bgra(im))


if __name__ == '__main__':
    unittest.main()
