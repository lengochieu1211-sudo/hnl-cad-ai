"""Build a Windows AMD64 COFF icon resource from the approved ICO; no external compiler."""
from pathlib import Path
import struct as s
root=Path(__file__).resolve().parent
ico=(root/'HNL-CAD-MCP.ico').read_bytes()
reserved,typ,n=s.unpack_from('<HHH',ico)
assert (reserved,typ)==(0,1) and n
items=[]; group=bytearray(ico[:6])
for i in range(n):
    row=ico[6+i*16:22+i*16]
    size,offset=s.unpack_from('<II',row,8)
    data=ico[offset:offset+size]; assert len(data)==size
    items.append((i+1,data)); group+=row[:12]+s.pack('<H',i+1)
# Resources: RT_ICON (3) and RT_GROUP_ICON (14), name IDs, language 1033.
b=bytearray(); reloc=[]
def alloc(n):
    off=len(b); b.extend(bytes(n)); return off
def directory(keys):
    off=alloc(16+8*len(keys)); s.pack_into('<HH',b,off+12,0,len(keys))
    for i,k in enumerate(keys): s.pack_into('<I',b,off+16+8*i,k)
    return off
def link(d,i,off,subdir): s.pack_into('<I',b,d+20+8*i,off|(0x80000000 if subdir else 0))
rt=directory([3,14]); assert rt==0
for ti,entries in enumerate([items,[(1,bytes(group))]]):
    names=directory([i for i,_ in entries]); link(rt,ti,names,True)
    for j,(_,payload) in enumerate(entries):
        lang=directory([1033]); link(names,j,lang,True)
        record=alloc(16); link(lang,0,record,False)
        while len(b)%4: b.append(0)
        offset=alloc(len(payload)); b[offset:offset+len(payload)]=payload
        s.pack_into('<IIII',b,record,offset,len(payload),0,0)
        reloc.append(record)
# Single section, relocations against the section symbol (.rsrc).
rawptr=60; relptr=rawptr+len(b); symptr=relptr+10*len(reloc)
header=s.pack('<HHIIIHH',0x8664,1,0,symptr,1,0,0)
section=s.pack('<8sIIIIIIHHI',b'.rsrc',0,0,len(b),rawptr,relptr,0,len(reloc),0,0x40300040)
rels=b''.join(s.pack('<IIH',r,0,3) for r in reloc)
symbol=s.pack('<8sIhHBB',b'.rsrc',0,1,0,3,0)
(root.parent/'logo_windows_amd64.syso').write_bytes(header+section+b+rels+symbol+s.pack('<I',4))
print(f'Generated {n} icon sizes; {len(reloc)} relocations')
