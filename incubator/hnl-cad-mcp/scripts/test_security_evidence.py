import hashlib
import tempfile
import unittest
import zipfile
from pathlib import Path
from security_evidence import inspect_file, extract_exact_setup

class SecurityEvidenceTests(unittest.TestCase):
    def test_hash(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "test.exe"
            p.write_bytes(b"synthetic")
            result = inspect_file(p)
            self.assertEqual(result["sha256"], hashlib.sha256(b"synthetic").hexdigest())
            self.assertEqual(result["md5"], hashlib.md5(b"synthetic", usedforsecurity=False).hexdigest())
            self.assertFalse(result["executed"])
    def test_missing_and_directory(self):
        with tempfile.TemporaryDirectory() as d:
            with self.assertRaises(FileNotFoundError):
                inspect_file(Path(d) / "missing")
            with self.assertRaises(ValueError):
                inspect_file(Path(d))
    def test_exact_member_and_hash(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "ci.zip"
            data = b"fixture only"
            with zipfile.ZipFile(p, "w") as z:
                z.writestr("dist/HNL_CAD_MCP_Pro_Setup_0.4.6_R58_TEST.exe", data)
            dest = Path(d) / "test.exe"
            extract_exact_setup(p, dest, inspect_file(p)["sha256"], hashlib.sha256(data).hexdigest())
            self.assertEqual(dest.read_bytes(), data)
    def test_mismatch(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "ci.zip"
            p.write_bytes(b"bad")
            dest = Path(d) / "test.exe"
            with self.assertRaises(ValueError):
                extract_exact_setup(p, dest, "0"*64, "0"*64)
            self.assertFalse(dest.exists())

if __name__ == "__main__":
    unittest.main()
