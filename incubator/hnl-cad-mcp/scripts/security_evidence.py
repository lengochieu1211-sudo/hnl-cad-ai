"""Static evidence only. Never start or import code from the target executable."""
import argparse
import hashlib
import json
import stat
from pathlib import Path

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

def extract_exact_setup(archive, dest, expected_archive, expected_setup):
    import zipfile
    if inspect_file(archive)["sha256"] != expected_archive:
        raise ValueError("Archive SHA256 mismatch")
    member = "dist/HNL_CAD_MCP_Pro_Setup_0.4.6_R58_TEST.exe"
    with zipfile.ZipFile(archive) as z:
        entries = [i for i in z.infolist() if i.filename == member]
        if len(entries) != 1 or entries[0].file_size > 100 * 1024 * 1024:
            raise ValueError("Missing, duplicate or oversize installer member")
        with z.open(entries[0]) as source, Path(dest).open("xb") as output:
            import shutil
            shutil.copyfileobj(source, output)
    if inspect_file(dest)["sha256"] != expected_setup:
        raise ValueError("Installer SHA256 mismatch")

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="mode", required=True)
    digest = sub.add_parser("hash")
    digest.add_argument("files", nargs="+", type=Path)
    setup = sub.add_parser("extract-r58")
    setup.add_argument("archive", type=Path)
    setup.add_argument("dest", type=Path)
    args = parser.parse_args()
    if args.mode == "hash":
        print(json.dumps({"files": [inspect_file(p) for p in args.files],
                          "scope": "Static file identity, NOT a malware verdict"}, indent=2))
    else:
        extract_exact_setup(args.archive, args.dest,
            "cfe73375a38b9fc23c4cb18286f272f6f6a5644f85c340d42b72aba416bb99fa",
            "943f5a5e1bffec95e5821b3591c7b0fc1e477a0dabaada29beec5e466805d0a5")
        print(json.dumps(inspect_file(args.dest), indent=2))

if __name__ == "__main__":
    main()
