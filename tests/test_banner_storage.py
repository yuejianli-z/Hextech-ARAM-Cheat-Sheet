"""In-memory comparisons for pick-banner storage, without desktop capture."""
import unittest
from unittest.mock import patch

from PIL import Image
import pick_banner as banner


class BannerStorage(unittest.TestCase):
    def setUp(self):
        for cached in (banner._ground, banner._veil_layers):
            cached.cache_clear()
            self.addCleanup(cached.cache_clear)

    def test_border_matches_cached_ground_without_retaining_its_source(self):
        for count in (3, 4):
            width, _ = banner.deal_span(count)
            for paint in ('neutral', 'gold', 'silver', 'prismatic'):
                with self.subTest(count=count, paint=paint):
                    # The previous path kept this intermediate 2x image alive.
                    expected = banner._ground(width, paint, banner.PICK_BODY).resize(
                        (width, banner.PICK_BODY), Image.Resampling.BOX)
                    banner._ground.cache_clear()
                    with patch.object(banner, '_make_ground', wraps=banner._make_ground) as draw:
                        layers = banner._veil_layers(count, paint)
                        self.assertIs(layers, banner._veil_layers(count, paint))
                        draw.assert_called_once_with(width, paint, banner.PICK_BODY)
                    self.assertEqual(banner._ground.cache_info().currsize, 0)
                    border = banner._restore_border(layers[-1], expected.size)
                    stored = sum(im.width*im.height for im in layers[-1])
                    self.assertLess(stored, expected.width*expected.height/4)
                    self.assertEqual((border.mode, border.size), (expected.mode, expected.size))
                    self.assertTrue(border.tobytes() == expected.tobytes())
                    banner._veil_layers.cache_clear()

    def test_full_size_banner_still_reuses_its_ground(self):
        width, _ = banner.deal_span(3)
        surface = banner._ground(width, 'gold')
        self.assertIs(surface, banner._ground(width, 'gold'))
        banner._veil_layers(3, 'gold')
        self.assertEqual(banner._ground.cache_info().currsize, 1)
        self.assertIs(surface, banner._ground(width, 'gold'))
