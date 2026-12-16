"""Embed and verify the original HCF brand icon, no third-party build tools."""
import argparse, hashlib, pathlib, struct
ROOT = pathlib.Path(__file__).resolve().parents[1]
ASSETS = ROOT / 'installer' / 'assets'
ICO = ASSETS / 'HNL-Layout.ico'
# Git blob ID of the original HCF asset, pinned to its exact source commit.
HCF_BLOB = 'e1ac66d7f1c5b3721605713d3663f9fdab6aeaa5'
ICO_SHA = '8b811a8d249f42fa80b1351275924d37eae8cf71a7c0f8df026be2862b7c5706'
def u16(b, o): return struct.unpack_from('<H', b, o)[0]
def u32(b, o): return struct.unpack_from('<I', b, o)[0]
def icon_resources(raw):
    if len(raw)<6 or struct.unpack_from('<HH',raw)!=(0,1): raise ValueError('Invalid ICO')
    count=u16(raw,4)
    if not 1<=count<=32 or len(raw)<6+16*count: raise ValueError('Invalid ICO count')
    images={}; group=bytearray(raw[:6]); sizes=set()
    for i in range(count):
        e=raw[6+i*16:22+i*16]; length,offset=struct.unpack_from('<II',e,8)
        w,h=e[0] or 256,e[1] or 256
        if w!=h or w in sizes or not length or offset<6+16*count or offset+length>len(raw): raise ValueError('Invalid ICO frame')
        sizes.add(w); images[i+1]=raw[offset:offset+length]; group+=e[:12]+struct.pack('<H',i+1)
    if sizes!={16,24,32,48,64,128,256}: raise ValueError('Missing icon sizes')
    return {3:{i:{1033:b} for i,b in images.items()},14:{1:{1033:bytes(group)}}}
def verify_assets():
    original=(ASSETS/'HNL-HCF-original.png').read_bytes()
    if hashlib.sha1(b'blob '+str(len(original)).encode()+b'\0'+original).hexdigest()!=HCF_BLOB: raise ValueError('HCF source logo mismatch')
    raw=ICO.read_bytes()
    if hashlib.sha256(raw).hexdigest()!=ICO_SHA: raise ValueError('Prepared ICO checksum mismatch')
    return icon_resources(raw)
def make_coff(tree):
    data=bytearray(); rel=[]
    def reserve(n):
        off=len(data); data.extend(b'\0'*n); return off
    def directory(node):
        off=reserve(16+8*len(node)); struct.pack_into('<H',data,off+14,len(node))
        for i,(key,child) in enumerate(sorted(node.items())):
            if isinstance(child,dict): dest=directory(child)|0x80000000
            else:
                dest=reserve(16); payload=reserve(len(child)); data[payload:payload+len(child)]=child
                data.extend(b'\0'*(-len(data)%4)); struct.pack_into('<IIII',data,dest,payload,len(child),0,0); rel.append(dest)
            struct.pack_into('<II',data,off+16+8*i,key,dest)
        return off
    directory(tree)
    # One AMD64 .rsrc COFF section. ADDR32NB relocations convert data offsets to RVAs.
    rawptr=60; relocptr=rawptr+len(data); symptr=relocptr+10*len(rel)
    header=struct.pack('<HHIIIHH',0x8664,1,0,symptr,1,0,0)
    sec=struct.pack('<8sIIIIIIHHI',b'.rsrc',0,0,len(data),rawptr,relocptr,0,len(rel),0,0x40300040)
    relocations=b''.join(struct.pack('<IIH',off,0,3) for off in rel)
    symbol=struct.pack('<8sIhHBB',b'.rsrc',0,1,0,3,0)
    return header+sec+data+relocations+symbol+struct.pack('<I',4)
def verify_exe(path,expected):
    b=path.read_bytes(); p=u32(b,60); opt=p+24
    if b[:2]!=b'MZ' or b[p:p+4]!=b'PE\0\0' or u16(b,p+4)!=0x8664 or u16(b,opt)!=0x20b: raise ValueError('Expected x64 PE')
    rva,length=struct.unpack_from('<II',b,opt+112+16)
    if not rva or not length: raise ValueError('EXE missing resource directory')
    sec=opt+u16(b,p+20)
    sections=[struct.unpack_from('<8sIIII',b,sec+40*i) for i in range(u16(b,p+6))]
    def read_rva(addr,n):
        for _,vs,va,rs,ptr in sections:
            if va<=addr and addr+n<=va+rs and ptr+addr-va+n<=len(b): return b[ptr+addr-va:ptr+addr-va+n]
        raise ValueError('Invalid resource RVA')
    res=read_rva(rva,length)
    def walk(off,depth):
        if depth>2 or off+16>len(res) or u16(res,off+12): raise ValueError('Unexpected directory')
        count=u16(res,off+14); out={}
        if off+16+count*8>len(res): raise ValueError('Truncated directory')
        for i in range(count):
            key,dest=struct.unpack_from('<II',res,off+16+i*8)
            if key in out or key&0x80000000: raise ValueError('Invalid resource ID')
            if dest&0x80000000: out[key]=walk(dest&0x7fffffff,depth+1)
            else:
                if depth!=2 or dest+16>len(res): raise ValueError('Invalid leaf')
                addr,n=struct.unpack_from('<II',res,dest); out[key]=read_rva(addr,n)
        return out
    found=walk(0,0)
    if any(found.get(k)!=v for k,v in expected.items()): raise ValueError('Embedded HNL icon mismatch')
    return len(expected[3])
def main():
    p=argparse.ArgumentParser(); p.add_argument('--write',type=pathlib.Path); p.add_argument('--verify',type=pathlib.Path); a=p.parse_args(); tree=verify_assets()
    if a.write: a.write.write_bytes(make_coff(tree))
    if a.verify: print('HNL icon PE verification PASS:',verify_exe(a.verify,tree),'frames')
if __name__=='__main__': main()
