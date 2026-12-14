"""Pin the approved HCF master logo without relying on network access."""
from pathlib import Path
import hashlib,struct
root=Path(__file__).resolve().parents[1]
png=(root/'assets/HNL-VXT-EXE-Logo.png').read_bytes()
blob=hashlib.sha1(f'blob {len(png)}\0'.encode()+png).hexdigest()
if blob!='e1ac66d7f1c5b3721605713d3663f9fdab6aeaa5': raise SystemExit('HCF master logo has changed')
ico=(root/'assets/HNL-CAD-MCP.ico').read_bytes()
reserved,kind,count=struct.unpack_from('<HHH',ico)
if (reserved,kind)!=(0,1): raise SystemExit('Invalid ICO')
sizes={ico[6+i*16] or 256 for i in range(count)}
if not {16,24,32,48,64,128,256}<=sizes: raise SystemExit('Missing icon sizes')
print('HCF source logo blob verified; ICO sizes:',sorted(sizes))

for name, expected in {"HNL-CAD-MCP.ico":"ff286716ed6cef17bc7566fa468c88b491c7271b5b48a89e9a1ac8b0f2d7cef4", "HNL-Setup-Small.bmp":"4c99c173d7f4a77bb5b7694f8cc7298d0f41868934db789a944e6bbe8c8f5d15"}.items():
    if hashlib.sha256((root/'assets'/name).read_bytes()).hexdigest()!=expected: raise SystemExit('Changed approved branding derivative: '+name)
print('Installer ICO and wizard bitmap SHA256 verified')
