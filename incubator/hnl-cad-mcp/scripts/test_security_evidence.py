import hashlib
import subprocess
import sys
import struct
import tempfile
import unittest
import zipfile
from pathlib import Path
from security_evidence import (inspect_file, extract_exact_setup, inspect_archive,
                               pe_certificate_directory, R58_MEMBER, correlate_engine,
                               correlate_candidates)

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

class ArchiveEvidenceTests(unittest.TestCase):
    @staticmethod
    def fixture(pe64=False, cert=False):
        data = bytearray(1024)
        data[:2] = b"MZ"
        struct.pack_into("<I", data, 0x3c, 128)
        data[128:132] = b"PE\0\0"
        size = 240 if pe64 else 224
        struct.pack_into("<H", data, 148, size)
        struct.pack_into("<H", data, 152, 0x20b if pe64 else 0x10b)
        struct.pack_into("<I", data, 152 + (108 if pe64 else 92), 16)
        if cert:
            struct.pack_into("<II", data, 152 + (112 if pe64 else 96) + 32, 512, 16)
        return bytes(data)

    def test_pe32_absent(self):
        result = pe_certificate_directory(self.fixture())
        self.assertEqual(result["embedded_certificate_table"], "absent")
        self.assertFalse(result["signature_trust_verified"])

    def test_pe64_present_not_trusted(self):
        result = pe_certificate_directory(self.fixture(pe64=True, cert=True))
        self.assertEqual(result["embedded_certificate_table"], "present_unverified")
        self.assertFalse(result["signature_trust_verified"])

    def test_non_pe(self):
        with self.assertRaises(ValueError):
            pe_certificate_directory(b"fixture")

    def test_bad_certificate_bounds(self):
        data = bytearray(self.fixture())
        struct.pack_into("<II", data, 152 + 96 + 32, 1016, 32)
        with self.assertRaises(ValueError):
            pe_certificate_directory(data)

    def test_truncated_optional_header(self):
        data = bytearray(self.fixture())
        struct.pack_into("<H", data, 148, 96)
        with self.assertRaises(ValueError):
            pe_certificate_directory(data)

    def test_archive_identity_without_execution(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.zip"
            data = self.fixture()
            with zipfile.ZipFile(p, "w") as z:
                z.writestr(R58_MEMBER, data)
            archive_hash = inspect_file(p)["sha256"]
            setup_hash = hashlib.sha256(data).hexdigest()
            result = inspect_archive(p, archive_hash, setup_hash)
            self.assertEqual(result["setup"]["sha256"], setup_hash)
            self.assertFalse(result["engine"]["identity_correlated"])
            self.assertFalse(result["setup"]["executed"])
            self.assertEqual(result["release_hold"], "HOLD")
            self.assertEqual(list(Path(d).iterdir()), [p])
            with self.assertRaises(ValueError):
                inspect_archive(p, archive_hash, "0"*64)
            with self.assertRaises(ValueError):
                inspect_archive(p, "0"*64, setup_hash)

class CorrelationTests(unittest.TestCase):
    def test_correlates_both_only_on_same_file(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.bin"
            p.write_bytes(b"not an executable; synthetic evidence")
            info = inspect_file(p)
            result = correlate_engine(p, info["sha256"], info["md5"])
            self.assertEqual(result["status"], "both_indicators_match")
            self.assertTrue(result["identity_correlated"])
            self.assertFalse(result["file"]["executed"])
            self.assertEqual(result["release_hold"], "HOLD")
            self.assertEqual(result["vendor_verdict"], "pending")

    def test_partial_or_no_match_is_not_correlation(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.bin"
            p.write_bytes(b"synthetic")
            info = inspect_file(p)
            for sha, md5, expected in [
                (info["sha256"], "0"*32, "ci_only"),
                ("0"*64, info["md5"], "incident_only"),
                ("0"*64, "0"*32, "neither"),
            ]:
                result = correlate_engine(p, sha, md5)
                self.assertEqual(result["status"], expected)
                self.assertFalse(result["identity_correlated"])
                self.assertEqual(result["release_hold"], "HOLD")

    def test_wrong_inner_hash_never_writes_destination(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.zip"
            out = Path(d) / "setup.exe"
            with zipfile.ZipFile(p, "w") as z:
                z.writestr(R58_MEMBER, b"fixture only")
            with self.assertRaises(ValueError):
                extract_exact_setup(p, out, inspect_file(p)["sha256"], "0"*64)
            self.assertFalse(out.exists())

    def test_existing_destination_preserved(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.zip"
            out = Path(d) / "setup.exe"
            data = b"fixture only"
            with zipfile.ZipFile(p, "w") as z:
                z.writestr(R58_MEMBER, data)
            out.write_bytes(b"existing data")
            with self.assertRaises(FileExistsError):
                extract_exact_setup(p, out, inspect_file(p)["sha256"], hashlib.sha256(data).hexdigest())
            self.assertEqual(out.read_bytes(), b"existing data")

    def test_empty_setup_rejected_without_write(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.zip"
            out = Path(d) / "setup.exe"
            with zipfile.ZipFile(p, "w") as z:
                z.writestr(R58_MEMBER, b"")
            with self.assertRaises(ValueError):
                extract_exact_setup(p, out, inspect_file(p)["sha256"], hashlib.sha256(b"").hexdigest())
            self.assertFalse(out.exists())

class CandidateSetTests(unittest.TestCase):
    def test_empty_is_not_success(self):
        report = correlate_candidates([])
        self.assertEqual(report["status"], "no_candidates")
        self.assertFalse(report["all_candidates_correlated"])
        self.assertEqual(report["release_hold"], "HOLD")

    def test_identical_copies_correlate_without_release(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d) / "a.bin", Path(d) / "b.bin"
            a.write_bytes(b"synthetic same")
            b.write_bytes(a.read_bytes())
            info = inspect_file(a)
            report = correlate_candidates([a, b], info["sha256"], info["md5"])
            self.assertTrue(report["all_candidates_correlated"])
            self.assertEqual(report["candidate_count"], 2)
            self.assertEqual(report["vendor_verdict"], "pending")
            self.assertEqual(report["release_hold"], "HOLD")

    def test_conflicting_copy_fails_closed(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d) / "a.bin", Path(d) / "b.bin"
            a.write_bytes(b"synthetic expected")
            b.write_bytes(b"synthetic other")
            info = inspect_file(a)
            report = correlate_candidates([a, b], info["sha256"], info["md5"])
            self.assertFalse(report["all_candidates_correlated"])
            self.assertEqual(report["status"], "unresolved_or_conflicting")
            self.assertTrue(report["candidates"][0]["identity_correlated"])

    def test_cli_returns_nonzero_and_json_for_mismatch(self):
        import json
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "fixture.bin"
            p.write_bytes(b"synthetic only")
            script = Path(__file__).with_name("security_evidence.py")
            run = subprocess.run([sys.executable, str(script),
                                  "correlate-r58-engine", str(p)],
                                 capture_output=True, text=True, check=False)
            self.assertEqual(run.returncode, 2)
            report = json.loads(run.stdout)
            self.assertFalse(report["all_candidates_correlated"])
            self.assertEqual(report["release_hold"], "HOLD")

if __name__ == "__main__":
    unittest.main()
