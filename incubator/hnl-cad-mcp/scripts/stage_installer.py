"""Create only the explicit installer payload. Fail closed when any native DLL is absent."""
from pathlib import Path
import tempfile
import argparse, struct, shutil, xml.etree.ElementTree as ET, hashlib
ROOT=Path(__file__).resolve().parents[1]

def verify_pe(p, managed=False):
    b=p.read_bytes()
    if len(b)<1024 or b[:2]!=b'MZ': raise ValueError(f'Not a PE: {p}')
    offset=struct.unpack_from('<I',b,60)[0]
    if b[offset:offset+4]!=b'PE\0\0' or struct.unpack_from('<H',b,offset+4)[0]!=0x8664: raise ValueError(f'Not x64: {p}')
    if offset+24+240>len(b): raise ValueError(f'Truncated PE: {p}')
    characteristics=struct.unpack_from('<H',b,offset+22)[0]
    if bool(characteristics & 0x2000)!=managed: raise ValueError(f'Unexpected executable/DLL type: {p}')
    opt=offset+24
    if struct.unpack_from('<H',b,opt)[0]!=0x20b: raise ValueError(f'Not PE32+: {p}')
    if managed and not all(struct.unpack_from('<II',b,opt+112+14*8)): raise ValueError(f'Missing CLR header: {p}')

def stage(engine,dlls):
    # Validate inputs before replacing staging files; never package an incomplete build.
    verify_pe(engine)
    for p in dlls.values(): verify_pe(p,True)
    target=ROOT/'stage'
    if set(dlls)!={'2023','2024'}: raise ValueError('Both native targets required')
    if dlls['2023'].resolve()==dlls['2024'].resolve(): raise ValueError('Separate native artifacts required')
    final=target
    target=Path(tempfile.mkdtemp(prefix='stage-new-',dir=ROOT))
    try:
        shutil.copy2(engine,target/'HNL-CAD-MCP.exe')
        tree=ET.parse(ROOT/'PackageContents.xml'); package=tree.getroot()
        for year,series in [('2023','R24.2'),('2024','R24.3')]:
            rel=f'Contents/{year}/Hnl.CadMcp.Palette.dll'
            dest=target/rel; dest.parent.mkdir(parents=True)
            shutil.copy2(dlls[year],dest)
            comp=ET.SubElement(package,'Components',Description=f'Native AI Palette {year}')
            ET.SubElement(comp,'RuntimeRequirements',OS='Win64',Platform='AutoCAD*',SeriesMin=series,SeriesMax=series)
            entry=ET.SubElement(comp,'ComponentEntry',AppName=f'HNLCadMcpPalette{year}',Version=package.attrib['AppVersion'],ModuleName='./'+rel,LoadOnAutoCADStartup='False',LoadOnCommandInvocation='True')
            commands=ET.SubElement(entry,'Commands',GroupName='HNL_CAD_MCP')
            for command in ('HNLCADAI','HNLAI','HNLCADTEST','HNLCADAUDIT'): ET.SubElement(commands,'Command',Global=command,Local=command)
        for name in ['hnl.lsp','hnl-ai.dcl']: shutil.copy2(ROOT/name,target/'Contents'/name)
        shutil.copy2(ROOT/'assets/HNL-CAD-MCP.ico',target/'Contents/HNL-CAD-MCP.ico')
        ET.indent(tree,space='  ');tree.write(target/'PackageContents.xml',encoding='utf-8',xml_declaration=True)
        for entry in package.iter('ComponentEntry'):
            if not (target/entry.attrib['ModuleName']).is_file(): raise ValueError('Missing staged manifest module: '+entry.attrib['ModuleName'])
    except BaseException:
        shutil.rmtree(target,ignore_errors=True)
        raise
    previous = None
    try:
        if final.is_symlink() or (final.exists() and not final.is_dir()):
            raise ValueError('Unexpected staging destination type')
        if final.exists():
            previous = Path(tempfile.mkdtemp(prefix='stage-old-',dir=ROOT))
            previous.rmdir()
            final.rename(previous)
        target.rename(final)
    except BaseException:
        # Restore only if the old stage was actually moved. Never remove a
        # previous stage after a failed rollback; retain it for recovery.
        try:
            if previous is not None and previous.exists():
                previous.rename(final)
        finally:
            shutil.rmtree(target,ignore_errors=True)
        raise
    if previous is not None:
        shutil.rmtree(previous)
    target=final
    for p in sorted(target.rglob('*')):
        if p.is_file(): print(hashlib.sha256(p.read_bytes()).hexdigest(),p.relative_to(target))

if __name__=='__main__':
    ap=argparse.ArgumentParser();ap.add_argument('--engine',type=Path,required=True);ap.add_argument('--dll2023',type=Path,required=True);ap.add_argument('--dll2024',type=Path,required=True);a=ap.parse_args();stage(a.engine,{'2023':a.dll2023,'2024':a.dll2024})
