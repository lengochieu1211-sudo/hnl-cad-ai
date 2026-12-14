"""Verify actual PE resources against the source ICO, including each image byte."""
import sys, struct as s
from pathlib import Path
b=Path(sys.argv[1]).read_bytes(); u16=lambda p:s.unpack_from('<H',b,p)[0]; u32=lambda p:s.unpack_from('<I',b,p)[0]
p=u32(60); assert b[p:p+4]==b'PE\0\0' and u16(p+4)==0x8664
opt=p+24; assert u16(opt)==0x20b
rva,size=s.unpack_from('<II',b,opt+112+2*8); assert rva and size
start=opt+u16(p+20); sec=[]
for i in range(u16(p+6)):
    o=start+40*i; sec.append(s.unpack_from('<8sIIII',b,o))
def fo(a):
    for name,vs,va,rs,ptr in sec:
        if va<=a<va+max(vs,rs): return ptr+a-va
    raise ValueError('RVA not mapped')
base=fo(rva)
def entries(o):
    o+=base; n=u16(o+12)+u16(o+14)
    return dict(s.unpack_from('<II',b,o+16+8*i) for i in range(n))
def payload(t,i):
    names=entries(entries(0)[t]&0x7fffffff); langs=entries(names[i]&0x7fffffff); o=base+langs[1033]; a,n=s.unpack_from('<II',b,o); f=fo(a); return b[f:f+n]
ico=(Path(__file__).parent/'HNL-CAD-MCP.ico').read_bytes(); _,typ,n=s.unpack_from('<HHH',ico); assert typ==1
expected=bytearray(ico[:6]); sizes=[]
for i in range(n):
    row=ico[6+16*i:22+16*i]; length,offset=s.unpack_from('<II',row,8); assert payload(3,i+1)==ico[offset:offset+length]; expected+=row[:12]+s.pack('<H',i+1); sizes.append(row[0] or 256)
assert payload(14,1)==expected
print('PE RT_ICON / RT_GROUP_ICON: PASS; exact source ICO images:',sizes)
