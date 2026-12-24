"""The HUD imports advisor paths but must never report its memory as the advisor."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SRC = next(Path(p) for p in sys.path if Path(p).name == "vision")


class AdvisorMetricsTests(unittest.TestCase):
    def run_isolated(self, *args, enabled=True):
        with tempfile.TemporaryDirectory() as folder:
            out = Path(folder) / "out"
            out.mkdir()
            (out / "slot-log.jsonl").touch()
            env = dict(os.environ, LOL_PROBE=folder, LOL_PERF="1" if enabled else "0")
            paths = [SRC, *(Path(p).resolve() for p in sys.path if p and Path(p).name == "vision"),
                     SRC.parent / "standalone-build" / "payload" / "mvp" / "vision"]
            # The embedded runtime's ._pth ignores PYTHONPATH and otherwise imports
            # the last packaged version instead of the source under test.
            folders = [str(path) for path in paths if path.is_dir()]
            bootstrap = f"import sys,runpy; sys.path[:0]={folders!r}; "
            if args[0] == "-c":
                bootstrap += args[1]
                args = args[2:]
            else:
                bootstrap += "sys.argv=sys.argv[1:]; runpy.run_path(sys.argv[0],run_name='__main__')"
            with subprocess.Popen([sys.executable, "-B", "-c", bootstrap, *args], env=env, cwd=SRC) as child:
                self.assertEqual(child.wait(timeout=20), 0)
            log = out / "performance-advisor.jsonl"
            rows = log.read_text(encoding="utf-8").splitlines() if log.exists() else []
            return child.pid, [json.loads(line) for line in rows]

    def test_importing_hud_paths_does_not_write_advisor_metrics_at_exit(self):
        _, rows = self.run_isolated("-c", "from live_advisor import ADVICE, STOP")
        self.assertEqual(rows, [])

    def test_real_advisor_flushes_its_own_pid_once_on_exit(self):
        pid, rows = self.run_isolated("live_advisor.py", "--replay")
        self.assertEqual([row["pid"] for row in rows], [pid])

    def test_disabled_advisor_does_not_write_metrics(self):
        _, rows = self.run_isolated("live_advisor.py", "--replay", enabled=False)
        self.assertEqual(rows, [])
