"""Static evidence only. Never start or import code from the target executable."""
import argparse
import hashlib
import json
import stat
import struct
import zipfile
from pathlib import Path

R58_ARCHIVE_SHA256 = "cfe73375a38b9fc23c4cb18286f272f6f6a5644f85c340d42b72aba416bb99fa"
R58_SETUP_SHA256 = "943f5a5e1bffec95e5821b3591c7b0fc1e477a0dabaada29beec5e466805d0a5"
R58_EXPECTED_ENGINE_SHA256 = "c645bef854f1649a346feb7888b786716607c7b592b242adc9a956e1b2f5119a"
R58_REPORTED_ENGINE_MD5 = "9ec74f561585c3a6ceb516459d8b71fd"
R58_MEMBER = "dist/HNL_CAD_MCP_Pro_Setup_0.4.6_R58_TEST.exe"
MAX_SETUP_BYTES = 100 * 1024 * 1024

def inspect_file(path):
    path = Path(path)
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or path.is_symlink():
        raise ValueError("Expected a regular file")
    sha = hashlib.sha256()
    md5 = hashlib.md5(usedforsecurity=False)  # legacy incident indicator only
    total = 0
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            sha.update(block)
            md5.update(block)
            total += len(block)
    if total != info.st_size:
        raise ValueError("File size changed during inspection")
    return {"name": path.name, "size": total, "sha256": sha.hexdigest(),
            "md5": md5.hexdigest(), "executed": False}

def read_exact_setup(archive, expected_archive, expected_setup):
    """Check both identities before any extracted Setup is written."""
    archive_info = inspect_file(archive)
    if archive_info["sha256"] != expected_archive:
        raise ValueError("Archive SHA256 mismatch")
    with zipfile.ZipFile(archive) as z:
        entries = [i for i in z.infolist() if i.filename == R58_MEMBER]
        if len(entries) != 1 or not 0 < entries[0].file_size <= MAX_SETUP_BYTES:
            raise ValueError("Missing, duplicate or oversize installer member")
        with z.open(entries[0]) as stream:
            data = stream.read(MAX_SETUP_BYTES + 1)
        if len(data) != entries[0].file_size:
            raise ValueError("Installer member size mismatch")
    if hashlib.sha256(data).hexdigest() != expected_setup:
        raise ValueError("Installer SHA256 mismatch")
    return archive_info, data

def extract_exact_setup(archive, dest, expected_archive, expected_setup):
    _, data = read_exact_setup(archive, expected_archive, expected_setup)
    dest = Path(dest)
    # Never overwrite any existing file. Only remove a partial output we created.
    owned = False
    try:
        with dest.open("xb") as output:
            owned = True
            output.write(data)
        if inspect_file(dest)["sha256"] != expected_setup:
            raise ValueError("Written installer SHA256 mismatch")
    except BaseException:
        if owned:
            dest.unlink(missing_ok=True)
        raise

def correlate_engine(path, expected_sha256=R58_EXPECTED_ENGINE_SHA256,
                     reported_md5=R58_REPORTED_ENGINE_MD5):
    """Compare two legacy incident indicators against one existing file.
    Identity correlation is never a malware verdict or permission to run it.
    """
    info = inspect_file(path)
    ci_match = info["sha256"] == expected_sha256
    incident_match = info["md5"] == reported_md5
    if ci_match and incident_match:
        status = "both_indicators_match"
    elif ci_match:
        status = "ci_only"
    elif incident_match:
        status = "incident_only"
    else:
        status = "neither"
    return {"file": info, "expected_ci_sha256": expected_sha256,
            "reported_incident_md5": reported_md5, "ci_sha256_match": ci_match,
            "reported_md5_match": incident_match, "identity_correlated": ci_match and incident_match,
            "status": status, "vendor_verdict": "pending", "release_hold": "HOLD"}

def correlate_candidates(paths, expected_sha256=R58_EXPECTED_ENGINE_SHA256,
                         reported_md5=R58_REPORTED_ENGINE_MD5):
    """Fail closed for absent or conflicting extracted candidate identities."""
    candidates = [correlate_engine(p, expected_sha256, reported_md5) for p in paths]
    complete = bool(candidates) and all(c["identity_correlated"] for c in candidates)
    return {
        "scope": "Existing file identity only, NOT malware clearance",
        "candidate_count": len(candidates),
        "all_candidates_correlated": complete,
        "status": "correlated" if complete else (
            "no_candidates" if not candidates else "unresolved_or_conflicting"),
        "candidates": candidates,
        "vendor_verdict": "pending",
        "release_hold": "HOLD",
    }

def pe_certificate_directory(data):
    """Inspect PE headers only; never claim that a present certificate is trusted."""
    if len(data) < 64 or data[:2] != b"MZ":
        raise ValueError("Not a PE file")
    pe = struct.unpack_from("<I", data, 0x3c)[0]
    if pe < 64 or pe + 24 > len(data) or data[pe:pe+4] != b"PE\0\0":
        raise ValueError("Invalid PE header")
    optional = pe + 24
    size = struct.unpack_from("<H", data, pe + 20)[0]
    if size < 2 or optional + size > len(data):
        raise ValueError("Invalid optional header")
    magic = struct.unpack_from("<H", data, optional)[0]
    if magic == 0x10b:
        count_offset, directory_offset = 92, 96
    elif magic == 0x20b:
        count_offset, directory_offset = 108, 112
    else:
        raise ValueError("Unsupported PE optional header")
    if size < count_offset + 4:
        raise ValueError("Truncated PE directory count")
    count = struct.unpack_from("<I", data, optional + count_offset)[0]
    if count < 5:
        return {"embedded_certificate_table": "absent", "signature_trust_verified": False}
    entry = directory_offset + 4 * 8
    if size < entry + 8:
        raise ValueError("Truncated certificate directory")
    offset, length = struct.unpack_from("<II", data, optional + entry)
    if offset == 0 and length == 0:
        return {"embedded_certificate_table": "absent", "signature_trust_verified": False}
    if offset == 0 or length < 8 or offset % 8 or offset + length > len(data):
        raise ValueError("Invalid certificate table bounds")
    return {"embedded_certificate_table": "present_unverified", "file_offset": offset,
            "size": length, "signature_trust_verified": False}

def inspect_archive(archive, expected_archive=R58_ARCHIVE_SHA256,
                    expected_setup=R58_SETUP_SHA256):
    """Read the pinned Setup member in memory, no extraction or execution."""
    archive_info, data = read_exact_setup(archive, expected_archive, expected_setup)
    digest = hashlib.sha256(data).hexdigest()
    return {
        "scope": "Pinned historical Setup identity and PE metadata only; NOT malware clearance",
        "archive": archive_info,
        "setup": {"name": R58_MEMBER.rsplit("/", 1)[-1], "size": len(data),
                  "sha256": digest, "md5": hashlib.md5(data, usedforsecurity=False).hexdigest(),
                  "executed": False, **pe_certificate_directory(data)},
        "engine": {"expected_ci_sha256": R58_EXPECTED_ENGINE_SHA256,
                   "reported_incident_md5": R58_REPORTED_ENGINE_MD5,
                   "exact_payload_extracted": False, "identity_correlated": False,
                   "vendor_verdict": "pending"},
        "release_hold": "HOLD",
    }

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="mode", required=True)
    digest = sub.add_parser("hash")
    digest.add_argument("files", nargs="+", type=Path)
    audit = sub.add_parser("inspect-r58-archive")
    audit.add_argument("archive", type=Path)
    correlation = sub.add_parser("correlate-r58-engine")
    correlation.add_argument("files", nargs="+", type=Path)
    setup = sub.add_parser("extract-r58")
    setup.add_argument("archive", type=Path)
    setup.add_argument("dest", type=Path)
    args = parser.parse_args()
    if args.mode == "hash":
        print(json.dumps({"files": [inspect_file(p) for p in args.files],
                          "scope": "Static file identity, NOT a malware verdict"}, indent=2))
    elif args.mode == "inspect-r58-archive":
        print(json.dumps(inspect_archive(args.archive), indent=2))
    elif args.mode == "correlate-r58-engine":
        report = correlate_candidates(args.files)
        print(json.dumps(report, indent=2))
        return 0 if report["all_candidates_correlated"] else 2
    else:
        extract_exact_setup(args.archive, args.dest, R58_ARCHIVE_SHA256, R58_SETUP_SHA256)
        print(json.dumps(inspect_file(args.dest), indent=2))

if __name__ == "__main__":
    raise SystemExit(main())
