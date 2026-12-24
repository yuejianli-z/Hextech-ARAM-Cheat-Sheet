"""Offline capture conversion checks. No game window or desktop capture needed."""
import unittest
from types import SimpleNamespace

from mss.screenshot import ScreenShot
from PIL import Image

from overlay import _capture_rgb


class OverlayCaptureTests(unittest.TestCase):
    def test_mss_pixels_match_rgb_including_odd_sizes_and_draft_strip(self):
        for width, height in ((1, 1), (63, 19), (1600, 90)):
            with self.subTest(size=(width, height)):
                data = bytearray(range(256)) * ((width * height + 63) // 64)
                del data[width * height * 4:]
                shot = ScreenShot.from_size(data, width, height)
                expected = Image.frombytes('RGB', shot.size, shot.rgb)
                result = _capture_rgb(shot)
                self.assertEqual((result.mode, result.size), ('RGB', (width, height)))
                self.assertEqual(result.tobytes(), expected.tobytes())

    def test_raw_path_does_not_request_rgb_and_ignores_alpha(self):
        raw = bytearray((3, 2, 1, 0, 6, 5, 4, 255))
        shot = SimpleNamespace(size=(2, 1), raw=raw)
        result = _capture_rgb(shot)
        raw[:] = bytes(len(raw))
        self.assertEqual(result.tobytes(), bytes((1, 2, 3, 4, 5, 6)))

    def test_rgb_only_replay(self):
        shot = SimpleNamespace(size=(2, 1), rgb=bytes((9, 8, 7, 6, 5, 4)))
        self.assertEqual(_capture_rgb(shot).tobytes(), shot.rgb)
