"""Offline regressions. No real screen capture, game process or network."""
import os
from pathlib import Path
import random
import sys
import tempfile
import unittest
from unittest.mock import patch

import mss
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent / 'src'))
from button import ButtonDetector
from card_reader import CardReader
import match_headliner
from ocr_runtime import _bitmap
from perf_runtime import Metrics


class DetectorMemory(unittest.TestCase):
    @unittest.skipUnless(os.name == 'nt', 'WinRT bitmap')
    def test_ocr_copy_is_pixel_identical(self):
        image = Image.frombytes('RGBA', (17, 43), random.Random(4).randbytes(17*43*4))
        for mode in ('RGB', 'RGBA', 'L', 'P'):
            with self.subTest(mode=mode):
                source = image.convert(mode)
                expected = source.convert('RGBA').tobytes()
                bitmap = _bitmap(source)
                try:
                    result = bytearray(len(expected))
                    bitmap.copy_to_buffer(result)
                    self.assertEqual(expected, result)
                finally:
                    bitmap.close()

    def test_native_mss_matches_rgb_including_arbitrary_x_bytes(self):
        rnd = random.Random(29)
        with tempfile.TemporaryDirectory() as tmp:
            template = Path(tmp)/'button.png'
            ref = Image.frombytes('RGB', (415, 135), rnd.randbytes(415*135*3))
            ref.save(template)
            detector = ButtonDetector(template)
            for w,h in ((207,67), (276,90), (415,135), (553,180)):
                for image in (ref.resize((w,h)), Image.frombytes('RGB', (w,h), rnd.randbytes(w*h*3))):
                    pixels = bytearray(image.tobytes('raw','BGRX'))
                    pixels[3::4] = rnd.randbytes(w*h)
                    shot = mss.screenshot.ScreenShot(pixels,dict(width=w,height=h,left=0,top=0))
                    self.assertEqual(detector.similarity(image), detector.similarity_bgra(shot))

    def test_unverified_titles_do_not_allocate_a_full_cache_copy(self):
        reader = CardReader(Metrics('test',enabled=False))
        band = Image.new('RGB', (2126,97))
        with patch('card_reader.ocr_lines',return_value=[]), patch('card_reader.find_augments',return_value=[]), \
             patch.object(band, 'tobytes',side_effect=AssertionError('unnecessary full-band copy')):
            reader.read(band,1,'probe',857,0,3840)
        self.assertIsNone(reader._pixels)

    @unittest.skipUnless(os.name == 'nt', 'Win32 helper imports')
    def test_release_overlay_draw_after_masking_does_not_change_ocr_input(self):
        target = (22,(10,20,3850,2180),'game')
        masks = [(300,200,880,1050), (1300,1210,1730,1680)]
        reference = []
        class Fake:
            def __enter__(self): return self
            def __exit__(self,*exc): pass
            def grab(self,box):
                from PIL import ImageDraw
                w,h = box['width'],box['height']
                image = Image.new('RGB',(w,h),(55,127,203))
                shot = mss.screenshot.ScreenShot(bytearray(image.tobytes('raw','BGRX')),box)
                canvas = ImageDraw.Draw(image)
                for l,t,r,b in masks:
                    canvas.rectangle((l-box['left'],t-box['top'],r-box['left'],b-box['top']),fill='black')
                if w>1600: image = image.resize((1600,round(h*1600/w)),Image.Resampling.LANCZOS)
                reference.append(image)
                return shot
        def verify(image):
            self.assertEqual(image,reference.pop(0))
            return [{'text':'title'}]
        with patch('mss.MSS',Fake),patch('win_overlay.foreground_target',return_value=target), \
             patch('win_overlay.visible_panel_rects',return_value=masks),patch('ocr_cards.ocr_lines',side_effect=verify):
            self.assertEqual(match_headliner.read_announcements(target), ['title']*3)


if __name__ == '__main__':
    unittest.main()
