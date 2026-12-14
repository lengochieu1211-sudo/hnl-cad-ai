"""Check the compiled PE setup icon, including PE32 Inno stubs and named resource groups.
Compare the largest PNG image payload against the approved ICO (like HCF gate).
"""
from pathlib import Path
import struct,sys,hashlib

def largest_ico(ico):
    reserved,typ,n=struct.unpack_from('<HHH',ico)
    if (reserved,typ)!=(0,1) or not n: raise ValueError('Invalid ICO')
    entries=[]
    for i in range(n):
        p=6+16*i; size,offset=struct.unpack_from('<II',ico,p+8)
        data=ico[offset:offset+size]
        if len(data)!=size: raise ValueError('Invalid ICO length')
        entries.append((ico[p] or 256,data))
    return max(entries,key=lambda row:row[0])

def pe_icon_frames(b):
    def u16(p):return struct.unpack_from('<H',b,p)[0]
    def u32(p):return struct.unpack_from('<I',b,p)[0]
    if b[:2]!=b'MZ': raise ValueError('Not MZ')
    p=u32(60)
    if b[p:p+4]!=b'PE\0\0': raise ValueError('Not PE')
    opt=p+24; magic=u16(opt)
    if magic not in (0x10b,0x20b): raise ValueError('Unsupported PE')
    rva,size=struct.unpack_from('<II',b,opt+(96 if magic==0x10b else 112)+16)
    if not rva or not size: raise ValueError('No PE resources')
    sec=[struct.unpack_from('<8sIIII',b,opt+u16(p+20)+40*i) for i in range(u16(p+6))]
    def fileoff(a,n=1):
        for _,_,va,rs,ptr in sec:
            if va<=a and a+n<=va+rs and ptr+a-va+n<=len(b): return ptr+a-va
        raise ValueError('Resource outside PE file')
    base=fileoff(rva)
    def directory(off):
        if off+16>size: raise ValueError('Invalid resource directory')
        d=base+off; count=u16(d+12)+u16(d+14)
        if off+16+count*8>size: raise ValueError('Invalid resource entries')
        return dict(struct.unpack_from('<II',b,d+16+8*i) for i in range(count))
    def sub(value):
        if not value&0x80000000: raise ValueError('Resource directory expected')
        return directory(value&0x7fffffff)
    def data(value):
        if value&0x80000000 or value+16>size: raise ValueError('Resource data expected')
        a,n=struct.unpack_from('<II',b,base+value); o=fileoff(a,n); return b[o:o+n]
    top=directory(0); icons=sub(top[3]); groups=sub(top[14])
    for group in groups.values():
        for lang,entry in sub(group).items():
            g=data(entry)
            if len(g)<6: raise ValueError('Invalid GROUP_ICON')
            n=struct.unpack_from('<H',g,4)[0]
            if not n or len(g)<6+14*n: raise ValueError('Invalid GROUP_ICON entries')
            rows=[(g[6+i*14] or 256,struct.unpack_from('<H',g,18+i*14)[0]) for i in range(n)]
            w,ident=max(rows,key=lambda row:row[0]); langs=sub(icons[ident])
            yield w,data(langs.get(lang,next(iter(langs.values()))))

def verify(exe,ico):
    expected=largest_ico(ico)
    if expected[0]!=256 or expected[1][:8]!=b'\x89PNG\r\n\x1a\n':raise ValueError('Expected 256px PNG icon')
    if expected not in list(pe_icon_frames(exe)):raise ValueError('Compiled EXE does not contain matching 256px icon')
    return hashlib.sha256(expected[1]).hexdigest()

if __name__=='__main__':
    ico=Path(__file__).resolve().parents[1]/'assets/HNL-CAD-MCP.ico'
    print('Compiled PE icon gate PASS:',verify(Path(sys.argv[1]).read_bytes(),ico.read_bytes()))
