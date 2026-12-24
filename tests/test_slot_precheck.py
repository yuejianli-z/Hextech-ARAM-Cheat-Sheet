"""One offline title scan. Never import the live screen-capture entry point."""
import ast
from contextlib import nullcontext
from pathlib import Path
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

from PIL import Image

SRC = Path(__file__).resolve().parent / 'src'
sys.path.insert(0, str(SRC))
import scan_flow
from scan_flow import ChoiceObservation, NameSchedule


def scan_code():
    source = Path(scan_flow.__file__).with_name('watch_slots.py')
    tree = ast.parse(source.read_text(encoding='utf-8'))
    funcs = [n for n in tree.body if isinstance(n, ast.FunctionDef)
             and n.name in ('merge_title_precheck', 'publish_names', 'publish_unreadable')]
    scan = next(n for n in ast.walk(tree) if isinstance(n, ast.If)
                and ast.unparse(n.test) == 'now >= next_capture')
    # Keep the actual decision, recognition, focus check and publication path.
    stop = next(i for i, n in enumerate(scan.body)
                if ast.unparse(n) == 'publish_names(captured_at, names_schedule.visible_names, choice_kind)')
    loop = ast.parse('for _ in range(1): pass').body[0]
    loop.body = scan.body[:stop + 1]
    return compile(ast.Module(body=funcs + [loop], type_ignores=[]), str(source), 'exec')


SCAN = scan_code()
OLD = ('A', 'B', 'C')


class TitleScan(unittest.TestCase):
    def run_scan(self, *, change=.12, result=OLD, focus=True, occluded=False,
                 ink=True, due=True, page_changed=False, retake_same=True, gap=True):
        obs, schedule = ChoiceObservation(), NameSchedule()
        obs.emit(27.067, OLD)
        if gap:
            obs.temporarily_unreadable(27.133)
        if not page_changed:
            schedule.complete = True
            schedule.visible_names = list(OLD)
            schedule.known_names = dict(enumerate(OLD))
            schedule.verified_titles = dict(enumerate(OLD))
        schedule.due = Mock(return_value=due)
        schedule.still_current = Mock(return_value=retake_same)
        events = []
        self.events = events

        def read(*args):
            events.append('ocr')
            if result is None:
                raise RuntimeError('OCR unavailable')
            return [dict(id=i, name=name, x=i, score=1) for i, name in enumerate(result) if name], [], []

        def log(row):
            if 'visible_slots' in row:
                events.append(tuple(slot[0] if slot else None for slot in row['visible_slots']))
            elif 'reroll_slots' in row:
                events.append('reroll')

        env = dict(names_schedule=schedule, observation=obs, log=log, reader=Mock(read=read, shard_slots=()),
                   frames=[(i*100, 0, 100, 140) for i in range(3)], nbox={'left': 0},
                   view_left=0, F=1, W=300, title_band=lambda: Image.new('L', (300, 32)),
                   title_covers=set, covered_title_slots=lambda *_: {1} if occluded else set(),
                   now=27.387, time=SimpleNamespace(time=lambda: 27.387, sleep=Mock(), perf_counter=lambda: 0),
                   target=1, front=1, foreground_target=lambda: int(focus), scan_window=Mock(),
                   gate=Mock(), match=Mock(), mode='burst', METRICS=Mock(span=lambda _: nullcontext()),
                   ordinary_ids=set(), st={'lv': 7, 'gt': 273}, sim=.99, choice_reason=None,
                   last_miss=27, stats={'ocr': 0}, slot_of=lambda x, *_: x+1, refresh_catalog=Mock())
        with patch('scan_flow._title_ink', side_effect=[None if not ink else 'A', 'B', 'C']*2), \
             patch('scan_flow._title_difference', side_effect=lambda old, new: change if old == 'A' else 0):
            exec(SCAN, env)
        return events

    def test_first_hand_after_short_button_gap(self):
        self.assertEqual(self.run_scan(), ['ocr', OLD])

    def test_visible_hand_clears_on_failure_and_lost_focus(self):
        self.assertEqual(self.run_scan(gap=False), ['ocr', OLD])
        missing = self.run_scan(gap=False, result=(None, 'B', 'C'))
        self.assertEqual(missing, ['ocr', (None, 'B', 'C')])
        self.assertEqual(self.run_scan(gap=False, focus=False), ['ocr', (None, None, None)])
        with self.assertRaises(RuntimeError):
            self.run_scan(gap=False, result=None)
        self.assertEqual(self.events, ['ocr', (None, None, None)])

    def test_ambiguous_change_retains_reroll_gap(self):
        self.assertEqual(self.run_scan(result=('D', 'B', 'C')),
                         ['ocr', (None, 'B', 'C'), ('D', 'B', 'C')])

    def test_reroll_or_missing_evidence_never_waits(self):
        self.assertEqual(self.run_scan(change=.3)[:3], [(None, 'B', 'C'), 'reroll', 'ocr'])
        for options in ({'occluded': True}, {'ink': False}, {'due': False}):
            with self.subTest(options=options):
                self.assertEqual(self.run_scan(**options)[0], (None, 'B', 'C'))
        self.assertEqual(self.run_scan(due=False), [(None, 'B', 'C')])

    def test_failure_and_ownership_change_do_not_restore_old_cards(self):
        self.assertNotIn(OLD, self.run_scan(result=(None, 'B', 'C')))
        self.assertNotIn(OLD, self.run_scan(focus=False))
        self.assertNotIn(OLD, self.run_scan(retake_same=False))
        self.assertNotIn(OLD, self.run_scan(page_changed=True, result=('X','Y','Z')))
        with self.assertRaises(RuntimeError):
            self.run_scan(result=None)
        self.assertNotIn(OLD, self.events)


if __name__ == '__main__':
    unittest.main()
