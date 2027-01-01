"""Offline tests for the route layer. No client capture or window is opened."""
import unittest
from unittest.mock import patch

import numpy as np
from PIL import Image, ImageDraw

import route_badge as rb


def match(number=1, title='伊泽瑞尔术师低音大招', core=1048):
    return dict(id=f'r{number}', title=title,
                core=dict(id=core, name='珠光护手', tier='prismatic'))


def fixture(scale=1):
    def px(x):
        return round(x*scale)
    left, top = 182, 101
    w, h = px(644), px(1058)
    box = left, top+px(820), left+w, top+px(990)
    layout = dict(frames=[(left, top, w, h)], bands=[box])
    footer = Image.new('RGBA', (w, box[3]-box[1]))
    pen = ImageDraw.Draw(footer)
    pen.rectangle((px(260), 0, px(355), px(150)), fill=(10, 20, 30, 153))
    pen.rectangle((px(440), 0, px(510), px(110)), fill=(20, 40, 60, 255))
    footer.info['rate_anchors'] = {0: (300, 90)}
    return layout, [dict(id=1048)], footer, box[:2]


class RouteBadges(unittest.TestCase):
    def test_cleanup_and_skipped_bands(self):
        layout, rows, footer, anchor = fixture()
        layout['routeBadgeCenters'] = {1: (4, 8, 12)}
        self.assertIs(rb.render_badges(layout, rows, {}, footer, anchor)[0], footer)
        self.assertEqual(layout['routeBadgeCenters'], {})
        layout['bands'] = [None]
        self.assertIs(rb.render_badges(layout, rows, {0: [match()]}, footer, anchor)[0], footer)
        self.assertEqual(layout['routeBadgeCenters'], {})

    def test_preserve_pixels_and_centers(self):
        for scale, size in ((1, 18), (2/3, 12), (.5, 10)):
            with self.subTest(scale=scale):
                layout, rows, footer, anchor = fixture(scale)
                original = np.asarray(footer).copy()
                with patch.object(rb, '_lettering', wraps=rb._lettering) as letters:
                    image, (x, y) = rb.render_badges(layout, rows, {0: [match()]}, footer, anchor)
                self.assertEqual(letters.call_args.args, (('伊泽瑞尔术', '师低音大招'), size))
                self.assertEqual(image.info['rate_anchors'], footer.info['rate_anchors'])
                np.testing.assert_array_equal(np.asarray(footer), original)
                dx, dy = anchor[0]-x, anchor[1]-y
                main = np.asarray(image)[dy:dy+footer.height, dx:dx+footer.width]
                ink = original[:, :, 3] > 0
                np.testing.assert_array_equal(main[ink], original[ink])
                cx, cy, diameter = layout['routeBadgeCenters'][0]
                self.assertEqual(diameter, round(108*scale))
                self.assertAlmostEqual(cx, 182+576*scale, delta=1)
                self.assertAlmostEqual(cy, 101+991*scale, delta=1)
                self.assertEqual(image.getpixel((cx-x, cy-y))[3], 255)
                self.assertGreater(image.height, footer.height)

    def test_single_and_balanced_lines(self):
        self.assertEqual(rb._split(' 灼 烧 ·  转治疗 '), ('灼烧转', '治疗'))
        for room, size in ((144, 24), (123, 22)):
            with patch.object(rb, '_lettering', wraps=rb._lettering) as letters:
                x, y, plate = rb._label('超负荷飞刀', 1, 518, lambda *args: room)
            self.assertEqual(letters.call_args.args, (('超负荷飞刀',), size))
            self.assertEqual(plate.height, 36)
            self.assertEqual(plate.getpixel((0, 0))[3], 0)
            self.assertLessEqual(plate.width, room)
            self.assertGreaterEqual(x, 360)
            self.assertLessEqual(y+plate.height, 998)

    def test_multiple_deduplicate_rings_and_count_routes(self):
        routes = [match(), match(), match(2), match(3, core=1058)]
        text, cores = rb._titles(routes)
        self.assertEqual(text, '另有3套')
        self.assertEqual([r['id'] for r in cores], [1048, 1058])
        layout, rows, footer, anchor = fixture()
        with patch.object(rb.sheet, '_ring', wraps=rb.sheet._ring) as ring:
            rb.render_badges(layout, rows, {0: routes}, footer, anchor)
        self.assertEqual(ring.call_count, 2)

    def test_1080p_long_description_with_antialiasing_below_pt(self):
        layout, rows, footer, anchor = fixture(.5)
        pen = ImageDraw.Draw(footer)
        pen.rectangle((180, 0, 259, 66), fill=(220, 230, 240, 255))
        pen.rectangle((180, 67, 259, 68), fill=(220, 230, 240, 4))
        with patch.object(rb, '_tag', wraps=rb._tag) as tag:
            image, origin = rb.render_badges(layout, rows, {0: [match()]}, footer, anchor)
        tag.assert_called_once()
        self.assertEqual(image.getpixel((240, 68)), footer.getpixel((240, 68)))
        self.assertEqual(origin, anchor)
        self.assertEqual(len(tag.call_args.args[0]), 2)

    def test_obstructed_label_or_whole_corner(self):
        layout, rows, footer, anchor = fixture()
        native = Image.new('RGB', (1100, 1300))
        ImageDraw.Draw(native).rectangle((182+360, 101+922, 182+520, 101+999), fill='white')
        with patch.object(rb, '_tag', wraps=rb._tag) as tag:
            rb.render_badges(layout, rows, {0: [match()]}, footer, anchor, frame=native)
        tag.assert_not_called()
        self.assertIn(0, layout['routeBadgeCenters'])
        footer = Image.new('RGBA', (644, 235), (255, 255, 255, 5))
        image, _ = rb.render_badges(layout, rows, {0: [match()]}, footer, anchor)
        self.assertIs(image, footer)
        self.assertFalse(layout['routeBadgeCenters'])

    def test_expand_left_without_changing_client_coordinates(self):
        layout, rows, footer, anchor = fixture()
        cropped = footer.crop((0, 0, 180, 100))
        _, origin = rb.render_badges(layout, rows, {0: [match()]}, cropped, (1000, 930))
        self.assertLess(origin[0], 1000)
        self.assertEqual(layout['routeBadgeCenters'][0], (758, 1092, 108))


if __name__ == '__main__':
    unittest.main()
