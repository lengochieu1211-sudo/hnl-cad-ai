"""Build a PRIVATE single Windows EXE using an already verified core setup.
Never add customer DXF or generated payload to the public Git repository.
Run from any directory: python scripts/build-private-bundle.py CORE_EXE PRIVATE_DIR OUT_EXE
PRIVATE_DIR contains catalog.json, extraction.json, blm.dxf, blm2.dxf.
"""
from pathlib import Path
if (Path(__file__).resolve().parent.parent / "SECURITY_RELEASE_HOLD.json").exists():
    raise SystemExit("P0 security release hold: private FULL packaging prohibited pending independent investigation.")
import argparse, hashlib, os, shutil, subprocess, tempfile, zipfile
ap=argparse.ArgumentParser()
ap.add_argument("core",type=Path);ap.add_argument("private",type=Path);ap.add_argument("out",type=Path)
a=ap.parse_args();root=Path(__file__).resolve().parent
names=["catalog.json","extraction.json","blm.dxf","blm2.dxf"]
out=a.out.resolve();out.parent.mkdir(parents=True,exist_ok=True)
if out.exists():raise SystemExit("Refuse overwrite output")
with tempfile.TemporaryDirectory(prefix="hnl-private-bundle-") as td:
 w=Path(td)
 for src,dst in [("private_bundle_files.go.txt","files.go"),("private_bundle_files_test.go.txt","files_test.go")]:
  shutil.copyfile(root/src,w/dst)
 (w/"go.mod").write_text("module hnl-private-bundle\n\ngo 1.23\n")
 subprocess.run(["go","test","-v","./..."],cwd=w,check=True)
 shutil.copyfile(root/"private_bundle_main.go.txt",w/"main.go")
 with zipfile.ZipFile(w/"payload.zip","w",compression=zipfile.ZIP_DEFLATED,compresslevel=9) as z:
  for src,name in [(a.core.resolve(),"core.exe")]+[(a.private.resolve()/n,n) for n in names]:
   print(name,hashlib.sha256(src.read_bytes()).hexdigest())
   z.write(src,name)
 with zipfile.ZipFile(w/"payload.zip") as z:
  assert z.testzip() is None
  assert set(z.namelist())==set(names+["core.exe"])
 # Reuse HNL branding resource if supplied by core source.
 resource=root.parent/"logo_windows_amd64.syso"
 if resource.is_file():shutil.copyfile(resource,w/resource.name)
 env=dict(os.environ,GOOS="windows",GOARCH="amd64",CGO_ENABLED="0")
 subprocess.run(["go","build","-trimpath","-ldflags=-H=windowsgui -s -w","-o",str(out),"."],cwd=w,env=env,check=True)
 payload=(w/"payload.zip").read_bytes()
 assert payload in out.read_bytes(),"embedded payload not found intact"
 print("Private EXE SHA256",hashlib.sha256(out.read_bytes()).hexdigest())
