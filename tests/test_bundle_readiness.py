"""Isolated launcher tests. No desktop, installed cache or actual runtimes needed."""
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import zipfile


ROOT = Path(__file__).resolve().parent
LAUNCHER = ROOT / 'StandaloneBundle.cs'
if not LAUNCHER.exists():
    LAUNCHER = ROOT.parent / 'desktop' / 'StandaloneBundle.cs'
CSC = Path(os.environ.get('SystemRoot', 'C:/Windows')) / 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
WORKER_FILES = ['runtime/node/node.exe', 'mvp/data/winrate.json',
                'mvp/advise.js', 'mvp/data/mvp-data.json'] + [
    'mvp/vision/' + name + '.py' for name in
    ('desktop_backend', 'start', 'watch_slots', 'live_advisor', 'overlay', 'game_states')]
HARNESS = r'''
using System;
using System.IO;
using System.Reflection;
using System.Text;
class Program {
    internal static void Log(string line) { }
    static int Main(string[] args) {
        Console.OutputEncoding = new UTF8Encoding(false);
        try {
            if (args.Length == 1 && args[0] == "--verify-install") {
                StandaloneBundle.VerifyForInstall();
                return 0;
            }
            Console.Write(StandaloneBundle.Prepare(Assembly.GetExecutingAssembly(), args));
            return 0;
        } catch (InvalidDataException ex) {
            Console.Write(ex.Message);
            return 2;
        } catch (IOException ex) {
            Console.Write(ex.Message);
            return 3;
        }
    }
}'''


@unittest.skipUnless(os.name == 'nt' and CSC.is_file(), 'needs .NET Framework on Windows')
class BundleReadiness(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(dir=ROOT)
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.cache = self.root / 'cache'
        self.exe = self.root / 'check.exe'
        self.decoder_marker = self.root / 'decoder-ran'

    def compile(self, output, source, *extra):
        path = output.with_suffix('.cs')
        path.write_text(source, encoding='utf-8')
        subprocess.run([str(CSC), '/nologo', '/codepage:65001', '/platform:x64',
                        '/out:' + str(output), str(path), *extra], check=True,
                       cwd=self.root, creationflags=subprocess.CREATE_NO_WINDOW)

    def fixture(self, bad_id=False, omit='', omit_from_zip='', *, with_manifest=True):
        # The tiny stand-in writes just the expected test files. Omission simulates
        # a resource disappearing between decoder exit and cache publication.
        worker = self.root / 'worker.exe'
        lines = ['using System.IO; class TestWorker { static void Main() {',
                 'File.WriteAllText(System.Environment.GetEnvironmentVariable("BUNDLE_TEST_DECODER"), "ran");']
        for name in WORKER_FILES:
            if name != omit:
                lines.append('Directory.CreateDirectory("../../' + name.rsplit('/', 1)[0] + '");')
                lines.append('File.WriteAllBytes("../../' + name + '", new byte[]{1,2,3});')
        self.compile(worker, '\n'.join(lines) + '}}')
        payload = self.root / 'payload.zip'
        with zipfile.ZipFile(payload, 'w', zipfile.ZIP_DEFLATED) as z:
            z.write(worker, 'runtime/python/python.exe')
            z.writestr('runtime/python/pythonw.exe', b'test')
            for name in WORKER_FILES:
                if name != omit_from_zip:
                    z.writestr(name, bytes([1, 2, 3]))
        self.digest = hashlib.sha256(payload.read_bytes()).hexdigest()
        (self.root / 'id.txt').write_text('0' * 64 if bad_id else self.digest, encoding='ascii')
        resources = []
        if with_manifest:
            with zipfile.ZipFile(payload) as z:
                checks = [hashlib.sha256(z.read(name)).hexdigest() + '  ' + name
                          for name in z.namelist() if name.endswith(('.exe', '.js', '.py', '.json'))]
            (self.root / 'checks.txt').write_text('\n'.join(checks) + '\n', encoding='ascii')
            resources.append('/resource:checks.txt,Rune.app.sha256')
        self.compile(self.exe, HARNESS, str(LAUNCHER), *resources,
                     '/reference:System.IO.Compression.dll',
                     '/resource:payload.zip,Rune.payload.zip', '/resource:id.txt,Rune.payload.id')

    def prepare(self, code=0, *, verify_install=False):
        arg = '--verify-install' if verify_install else str(self.cache)
        p = subprocess.run([str(self.exe), arg], cwd=self.root,
                           env=dict(os.environ, BUNDLE_TEST_DECODER=str(self.decoder_marker)),
                           capture_output=True, encoding='utf-8', timeout=10,
                           creationflags=subprocess.CREATE_NO_WINDOW)
        self.assertEqual(p.returncode, code, p.stderr + p.stdout)
        if verify_install:
            self.assertFalse(self.decoder_marker.exists())
            self.assertFalse(self.cache.exists())
        return p.stdout

    def test_verify_install_without_unpacking(self):
        self.fixture()
        self.prepare(verify_install=True)

    def test_verify_install_rejects_digest_mismatch(self):
        self.fixture(bad_id=True)
        self.assertIn('SHA-256', self.prepare(2, verify_install=True))

    def test_verify_install_rejects_incomplete_zip_with_valid_digest(self):
        self.fixture(omit_from_zip='mvp/vision/game_states.py')
        self.assertIn('game_states.py', self.prepare(2, verify_install=True))

    def test_verify_rejects_missing_runtime_manifest(self):
        self.fixture(with_manifest=False)
        self.assertIn('缺少程序校验清单', self.prepare(2, verify_install=True))

    def test_cache_repairs_same_size_corruption(self):
        self.fixture()
        folder = Path(self.prepare())
        for name in ('runtime/node/node.exe', 'runtime/python/pythonw.exe', 'mvp/vision/game_states.py',
                     'mvp/data/mvp-data.json', 'mvp/data/winrate.json'):
            with self.subTest(name=name):
                target = folder / name
                before = target.read_bytes()
                target.write_bytes(bytes(len(before)))
                self.assertEqual(Path(self.prepare()), folder)
                self.assertEqual(target.read_bytes(), before)

    def test_cache_hit_and_repair(self):
        self.fixture()
        folder = Path(self.prepare())
        self.assertTrue(self.decoder_marker.exists())
        marker = folder / '.complete'
        self.assertEqual(marker.read_text(), self.digest)
        sentinel = folder / 'only-in-original'
        sentinel.touch()
        self.assertEqual(Path(self.prepare()), folder)
        self.assertTrue(sentinel.exists())
        target = folder / 'runtime/node/node.exe'
        target.write_bytes(b'')
        self.assertEqual(Path(self.prepare()), folder)
        self.assertEqual(target.read_bytes(), bytes([1, 2, 3]))
        for name in ('mvp/vision/watch_slots.py', 'mvp/vision/game_states.py',
                     'mvp/advise.js', 'mvp/data/mvp-data.json'):
            with self.subTest(name=name):
                target = folder / name
                target.unlink()
                self.assertEqual(Path(self.prepare()), folder)
                self.assertTrue(target.is_file())
                self.assertEqual(target.read_bytes(), bytes([1, 2, 3]))
        marker.write_text('incomplete')
        self.assertEqual(Path(self.prepare()), folder)
        self.assertEqual(marker.read_text(), self.digest)

    def test_portable_rejects_empty_worker(self):
        self.compile(self.exe, HARNESS, str(LAUNCHER), '/reference:System.IO.Compression.dll')
        portable = self.root / '_internal'
        for name in WORKER_FILES + ['runtime/python/python.exe', 'runtime/python/pythonw.exe']:
            target = portable / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(b'test')
        self.assertEqual(Path(self.prepare()), portable)
        (portable / 'mvp/vision/overlay.py').write_bytes(b'')
        self.assertIn('运行资源不完整', self.prepare(3))

    def test_corrupt_archive_never_published(self):
        self.fixture(bad_id=True)
        self.assertIn('SHA-256', self.prepare(2))
        self.assertFalse(self.cache.exists())

    def test_post_extraction_loss_identifies_file(self):
        self.fixture(omit='runtime/node/node.exe')
        message = self.prepare(2)
        self.assertIn('node.exe', message)
        self.assertNotIn('重新下载', message)
        self.assertEqual(list(self.cache.iterdir()), [])
