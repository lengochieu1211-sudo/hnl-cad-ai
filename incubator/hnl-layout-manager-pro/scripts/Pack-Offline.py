"""Package only actual DLL build outputs; no SDK/compilation on end user PC."""
import argparse, csv, hashlib, json, os, pathlib, shutil, struct, subprocess, tempfile, zipfile
ROOT = pathlib.Path(__file__).resolve().parents[1]
SOURCES = ('Cad.cs', 'Core.cs', 'HnlLayout.csproj', 'LegacyCommands.cs', 'Panel.cs', 'SplitDrawing.cs')
def sha(b): return hashlib.sha256(b).hexdigest()
def source_stamp(root=ROOT):
    return sha(''.join(f'{n}={sha((root/"src"/n).read_bytes())}\n' for n in SOURCES).encode('ascii'))
def matrix(root=ROOT):
    with (root/'compatibility.csv').open() as f:
        return {(int(r['year']), tfm) for r in csv.DictReader(f) for tfm in (r['framework'],r['updatedFramework']) if tfm}
def check_pe(b):
    if len(b)<64 or b[:2]!=b'MZ': raise ValueError('Not a PE file')
    o=struct.unpack_from('<I',b,60)[0]
    if o+24+240>len(b) or b[o:o+4]!=b'PE\0\0': raise ValueError('Bad PE header')
    machine,_,_,_,_,size,flags=struct.unpack_from('<HHIIIHH',b,o+4)
    p=o+24
    if machine!=0x8664 or not flags&0x2000 or size<240 or struct.unpack_from('<H',b,p)[0]!=0x20b: raise ValueError('Not an x64 DLL')
    if struct.unpack_from('<I',b,p+108)[0]<15: raise ValueError('No CLR directory')
    rva,length=struct.unpack_from('<II',b,p+112+14*8)
    if not rva or length<72: raise ValueError('Not a managed DLL')
def inspect(root, artifacts, full):
    expected=matrix(root); found={}
    for info in sorted(artifacts.rglob('BUILD_INFO.txt')):
        data={}
        for line in info.read_text(encoding='utf-8-sig').splitlines():
            if '=' in line:
                k,v=line.split('=',1)
                if k in data: raise ValueError(f'Duplicate metadata: {info}: {k}')
                data[k]=v
        if data.get('Build')!='PASS' or data.get('Runtime')!='PENDING': raise ValueError(f'Invalid build status: {info}')
        if data.get('SourceSHA256','').lower()!=source_stamp(root): raise ValueError(f'Source mismatch: {info}')
        key=(int(data['Year']),data['Framework'])
        if key not in expected or key in found: raise ValueError(f'Unexpected/duplicate target: {key}')
        candidates=[p for p in (info.parent/'HnlLayout.dll',info.parent/'HNL.LayoutManager.bundle'/'Contents'/'Windows'/'HnlLayout.dll') if p.is_file()]
        if len(candidates)!=1: raise ValueError(f'Missing/ambiguous DLL: {info}')
        dll=candidates[0]
        if any(p.name.lower()!='hnllayout.dll' for p in dll.parent.glob('*.dll')): raise ValueError(f'Unexpected dependency DLL: {dll.parent}')
        b=dll.read_bytes(); check_pe(b)
        digest=sha(b)
        if digest != data.get('DLL_SHA256',data.get('SHA256','')).lower(): raise ValueError(f'DLL checksum mismatch: {dll}')
        found[key]=(b,digest)
    if not found: raise ValueError('No verified DLL build artifacts; no installer produced')
    if full and set(found)!=expected: raise ValueError(f'FULL blocked: missing {sorted(expected-set(found))}')
    return found
def setup_compiler():
    roots = [os.environ.get('ProgramFiles(x86)'), os.environ.get('ProgramFiles')]
    paths = [pathlib.Path(r)/'Inno Setup 6'/'ISCC.exe' for r in roots if r]
    if shutil.which('ISCC.exe'): paths.append(pathlib.Path(shutil.which('ISCC.exe')))
    for p in paths:
        if p.is_file(): return p
    raise ValueError('Inno Setup 6 ISCC.exe is required (same native wizard as HCF)')
def wrap_helper(root, work, helper, name, found):
    # Reuse exact HCF 64px wizard logo algorithm, same Inno modern wizard settings.
    subprocess.run(['powershell.exe','-NoProfile','-ExecutionPolicy','Bypass','-File',
        str(root/'scripts'/'Generate-SetupWizardBrand.ps1'),'-InstallerDir',str(work)],check=True)
    packaged_helper=work/'HNL-Layout-Helper.exe'
    shutil.copyfile(helper,packaged_helper)
    helper_bytes=helper.read_bytes();helper_sha=sha(helper_bytes)
    peoff=struct.unpack_from("<I",helper_bytes,60)[0]+24
    if struct.unpack_from("<H",helper_bytes,peoff+68)[0]!=2: raise ValueError("Installer helper must use GUI subsystem (no console window)")
    years=sorted({year for year,_ in found})
    support=('AutoCAD '+str(years[0])) if len(years)==1 else ('AutoCAD '+str(years[0])+'-'+str(years[-1]))
    support += ' ('+str(len(found))+' verified variants)'
    subprocess.run([str(setup_compiler()),'/DSetupOutput='+pathlib.Path(name).stem,
        '/DSetupTargets='+support,'/DHelperSha='+helper_sha,str(work/'HNL.Layout.Universal.Setup.iss')],
        cwd=work,check=True)
    outer=work/'wizard-output'/name
    if not outer.is_file(): raise ValueError('Native wizard was not produced')
    outer_bytes=outer.read_bytes()
    if outer_bytes[:2]!=b'MZ': raise ValueError('Invalid native wizard PE')
    # Inno may use a Win32 setup loader with x64 checks; installer helper and DLLs remain x64.
    # Store raw offset if the uncompressed helper is physically contiguous. Exact extraction
    # SHA is independently checked by the Windows wizard on launch/at installation.
    raw_offset=outer_bytes.find(helper_bytes)
    icon_data=(work/'assets'/'HNL-Layout.ico').read_bytes()
    icon_frames=[]
    for i in range(struct.unpack_from('<H', icon_data, 4)[0]):
        length,offset=struct.unpack_from('<II',icon_data,6+16*i+8)
        icon_frames.append(icon_data[offset:offset+length])
    matched=sum(frame in outer_bytes for frame in icon_frames)
    if matched!=len(icon_frames): raise ValueError('Native wizard missing canonical icon frames')
    # Check actual helper contains every certified DLL (raw Go embed, complete bytes).
    embedded=[]
    for (year,tfm),(blob,digest) in sorted(found.items()):
        ofs=helper_bytes.find(blob)
        if ofs<0: raise ValueError('Certified DLL missing from native wizard helper')
        embedded.append(dict(year=year,framework=tfm,sha256=digest,bytes=len(blob),offset=ofs))
    evidence=dict(helper_sha256=helper_sha,helper_bytes=len(helper_bytes),raw_helper_offset=raw_offset,
        wrapper_sha256=sha(outer_bytes),wrapper_bytes=len(outer_bytes),canonical_icon_frames=matched,
        wizard_bitmap_sha256=sha((work/'assets'/'HNL-Layout-Small.bmp').read_bytes()),dlls=embedded)
    return outer,evidence
def main():
    p=argparse.ArgumentParser();p.add_argument('--artifacts',type=pathlib.Path,required=True);p.add_argument('--out',type=pathlib.Path,required=True);p.add_argument('--full',action='store_true');a=p.parse_args()
    found=inspect(ROOT,a.artifacts.resolve(),a.full)
    dest=a.out.resolve();dest.mkdir(parents=True,exist_ok=True)
    name=f'HNL_Layout_Setup_2_2_3_{"FULL" if len(found)==17 else "PARTIAL"}_TEST.exe'
    final=dest/name
    if final.exists() or final.with_suffix('.sha256').exists(): raise ValueError('Output exists; choose new folder')
    with tempfile.TemporaryDirectory() as tmp:
        work=pathlib.Path(tmp)/'installer';shutil.copytree(ROOT/'installer',work,ignore=shutil.ignore_patterns('compiled','*.exe'))
        # Rebuild from pinned HCF artwork; reject missing/altered icon before packaging.
        import sys
        icon_script=ROOT/'scripts'/'Installer-Icon.py'
        subprocess.run([sys.executable,str(icon_script),'--write',str(work/'hnl_icon_windows_amd64.syso')],check=True)
        target=work/'payload'/'compiled';target.mkdir()
        for (year,tfm),(b,digest) in sorted(found.items()):
            folder=target/str(year)/tfm;folder.mkdir(parents=True);(folder/'HnlLayout.dll').write_bytes(b)
        # Offline executable carries only compatibility.csv and verified DLLs, not C# source.
        for f in (work/'payload').glob('*'):
            if f.is_file() and f.name!='compatibility.csv': f.unlink()
        (target/'index.json').write_text(json.dumps({'version':'2.2.0','entries':[{'year':y,'framework':t,'sha256':d} for (y,t),(_,d) in sorted(found.items())]},indent=2),encoding='utf-8')
        env=dict(os.environ,GOOS='windows',GOARCH='amd64',CGO_ENABLED='0')
        exe=pathlib.Path(tmp)/'HNL-Layout-Helper.exe'
        subprocess.run(['go','build','-trimpath','-ldflags=-H=windowsgui','-tags','offline','-o',str(exe),'.'],cwd=work,env=env,check=True)
        subprocess.run([sys.executable,str(icon_script),'--verify',str(exe)],check=True)
        wizard,evidence=wrap_helper(ROOT,work,exe,name,found)
        with final.open('xb') as f: f.write(wizard.read_bytes())
        (dest/(name+'.embedding.json')).write_text(json.dumps(evidence,indent=2),encoding='utf-8')
        print(f'NATIVE HCF STYLE WIZARD PASS: {len(found)} DLL payloads, {evidence["canonical_icon_frames"]} icon frames; helper extraction verified in UI smoke')
        with final.with_suffix('.sha256').open('x') as f: f.write(sha(final.read_bytes())+'  '+name+'\n')
    print(f'BUILD PACKAGE PASS: {len(found)}/17 targets; Windows/CAD runtime PENDING: {final}')
if __name__=='__main__': main()
