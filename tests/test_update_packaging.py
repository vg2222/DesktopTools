"""Exercise the manifest generator offline without touching real manifests."""
import hashlib
import io
import json
from pathlib import Path
import runpy
import shutil
import tempfile
import unittest
from unittest.mock import patch


class PackagingTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        root = Path(directory.name)
        self.script = root / "scripts" / "update-packaging.py"
        self.script.parent.mkdir()
        shutil.copyfile(Path(__file__).resolve().parents[1] / "scripts" / self.script.name, self.script)
        self.output = root / "packaging"
        self.name = "DesktopTools-2.0.0-win-x64-portable.zip"
        self.payload = b"fixture" * 200000
        self.sha = hashlib.sha256(self.payload).hexdigest()
        self.sums = f"{self.sha}  {self.name}\n"
        self.release = dict(tag_name="v2.0.0", draft=False, prerelease=False,
                            published_at="2026-01-01T12:00:00Z",
                            assets=[dict(name=name, state="uploaded") for name in
                                    (self.name, "SHA256SUMS.txt", "DesktopTools-2.0.0-win-x64-setup.exe")])

    def generate(self):
        def response(url, timeout):
            return io.BytesIO({"v2.0.0": json.dumps(self.release).encode(),
                               "SHA256SUMS.txt": self.sums.encode(),
                               self.name: self.payload}[url.rsplit("/", 1)[1]])

        with patch("urllib.request.urlopen", response), patch("sys.argv", [str(self.script), "2.0.0"]):
            runpy.run_path(str(self.script))

    def test_hash_reaches_every_catalog(self):
        self.generate()
        for pattern in ("*.installer.yaml", "desktoptools.json", "chocolateyinstall.ps1"):
            self.assertIn(self.sha, next(self.output.rglob(pattern)).read_text().lower())

    def test_incomplete_or_wrong_release(self):
        for change in (dict(draft=True), dict(prerelease=True), dict(tag_name="v1.3.0"),
                       dict(published_at=None), dict(assets=[])):
            with self.subTest(change=change), patch.dict(self.release, change), self.assertRaises(SystemExit):
                self.generate()
            self.assertFalse(self.output.exists())

    def test_bad_checksums_leave_catalogs_untouched(self):
        for sums in ("", self.sums * 2, self.sums.replace(self.sha, "bad"), self.sums.replace(self.sha, "0" * 64)):
            self.sums = sums
            with self.subTest(sums=sums), self.assertRaises(SystemExit):
                self.generate()
            self.assertFalse(self.output.exists())


if __name__ == "__main__":
    unittest.main()
