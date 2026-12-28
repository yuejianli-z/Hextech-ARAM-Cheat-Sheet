"""Pin BGRX ownership and Windows GDI resource lifetime without reading the desktop."""
import ctypes as C
from types import SimpleNamespace
from unittest import TestCase
from unittest.mock import Mock, patch
import weakref

import numpy as np
import win_overlay as wo


class CardCaptureTest(TestCase):
    def setUp(self):
        src = self.src = SimpleNamespace(_memdc=None, _hbmp=None)
        wo.Panel._ensure_bitmap(src, 80, 50)
        self.addCleanup(self.release)
        self.raw = np.frombuffer(
            (C.c_ubyte * (80*50*4)).from_address(src._bits.value), np.uint8).reshape(50, 80, 4)
        self.raw[:] = np.arange(self.raw.size, dtype=np.uint8).reshape(self.raw.shape)
        self.raw[:, :, 3] = 0
        self.box = dict(left=7, top=9, width=38, height=27)
        self.fallback = Mock()
        self.cap = wo.CardLayoutCapture(self.fallback)
        self.dc = self.enterContext(patch.object(wo.u32, 'GetWindowDC', return_value=src._memdc))
        self.end = self.enterContext(patch.object(wo.u32, 'ReleaseDC', return_value=1))

    def release(self):
        wo.g32.SelectObject(self.src._memdc, self.src._stock_bitmap)
        wo.g32.DeleteDC(self.src._memdc)
        wo.g32.DeleteObject(self.src._hbmp)

    def test_offset_read_and_lifetime_through_numpy(self):
        expected = self.raw[9:36, 7:45].copy()
        shot = self.cap.grab(self.box)
        self.assertEqual(shot.size, (38, 27))
        self.assertEqual(bytes(shot.raw), expected.tobytes())
        ref = weakref.ref(shot.raw.obj)
        arr = np.frombuffer(shot.raw, np.uint8).reshape(expected.shape)
        del shot
        self.assertIsNotNone(ref())
        self.raw.fill(0)
        second = self.cap.grab(self.box)
        self.assertEqual(bytes(second.raw), bytes(expected.size))
        np.testing.assert_array_equal(arr, expected)
        del arr
        self.assertIsNone(ref())
        self.fallback.grab.assert_not_called()

    def test_failed_reads_keep_original_fallback_and_release_source(self):
        for op in ('BitBlt', 'GdiFlush', 'CreateCompatibleDC', 'CreateDIBSection'):
            with self.subTest(op=op), patch.object(wo.g32, op, return_value=0):
                self.assertIs(self.cap.grab(self.box), self.fallback.grab.return_value)
                self.fallback.grab.assert_called_once_with(self.box)
                self.fallback.grab.reset_mock()
                self.end.assert_called_once_with(None, self.src._memdc)
                self.end.reset_mock()

    def test_repeated_reads_release_native_handles(self):
        resources = C.WinDLL('user32').GetGuiResources
        resources.argtypes = [C.c_void_p, C.c_uint]
        resources.restype = C.c_uint
        initial = resources(-1, 0)
        self.assertGreater(initial, 0)
        for _ in range(50):
            self.cap.grab(self.box)
        self.fallback.grab.assert_not_called()
        self.assertEqual(resources(-1, 0), initial)
