"""Synthetic PE fixtures exercise staging contract only, never shipped as DLLs."""
import tempfile, shutil, struct, unittest, xml.etree.ElementTree as ET
from pathlib import Path
from unittest.mock import patch
import stage_installer as s

def fixture(p,managed):
    b=bytearray(1024);b[:2]=b'MZ';struct.pack_into('<I',b,60,128);b[128:132]=b'PE\0\0';struct.pack_into('<H',b,132,0x8664);struct.pack_into('<H',b,150,0x2000 if managed else 0x0002);struct.pack_into('<H',b,152,0x20b)
    if managed:struct.pack_into('<II',b,152+112+14*8,0x1000,72)
    p.write_bytes(b);return p

class Staging(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory();self.addCleanup(self.temp.cleanup);self.root=Path(self.temp.name);old=s.ROOT;self.addCleanup(setattr,s,'ROOT',old);s.ROOT=self.root
        for n in ['PackageContents.xml','hnl.lsp','hnl-ai.dcl']:shutil.copy2(old/n,self.root/n)
        (self.root/'assets').mkdir();shutil.copy2(old/'assets/HNL-CAD-MCP.ico',self.root/'assets/HNL-CAD-MCP.ico')
        self.engine=fixture(self.root/'engine.exe',False);self.a=fixture(self.root/'2023.dll',True);self.b=fixture(self.root/'2024.dll',True)
    def test_lazy_manifest(self):
        s.stage(self.engine,{'2023':self.a,'2024':self.b});root=ET.parse(self.root/'stage/PackageContents.xml').getroot()
        for comp in root.findall('Components')[1:]:
            entry=comp.find('ComponentEntry');self.assertEqual(entry.get('LoadOnAutoCADStartup'),'False');self.assertEqual(entry.get('LoadOnCommandInvocation'),'True');self.assertEqual({c.get('Global') for c in entry.findall('Commands/Command')},{'HNLCADAI','HNLAI','HNLCADTEST','HNLCADAUDIT'})
        self.assertEqual(len(list(root.iter('ComponentEntry'))),3)
    def test_exact_native_series_r98(self):
        s.stage(self.engine,{'2023':self.a,'2024':self.b})
        root=ET.parse(self.root/'stage/PackageContents.xml').getroot()
        components=root.findall('Components')
        self.assertEqual(len(components),3)
        fallback=components[0]
        self.assertEqual(fallback.find('ComponentEntry').get('ModuleName'),'./Contents/hnl.lsp')
        self.assertEqual(fallback.find('RuntimeRequirements').get('SeriesMin'),'R19.0')
        for comp,year,series in zip(components[1:],('2023','2024'),('R24.2','R24.3')):
            req=comp.find('RuntimeRequirements')
            self.assertEqual((req.get('OS'),req.get('SeriesMin'),req.get('SeriesMax')),('Win64',series,series))
            self.assertEqual(comp.find('ComponentEntry').get('ModuleName'),f'./Contents/{year}/Hnl.CadMcp.Palette.dll')
    def test_missing_native_keeps_previous_stage(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        with self.assertRaises(FileNotFoundError):s.stage(self.engine,{'2023':self.a,'2024':self.root/'missing.dll'})
        self.assertEqual((target/'keep').read_text(),'old')
    def test_engine_as_dll_rejected(self):
        with self.assertRaises(ValueError):s.stage(self.engine,{'2023':self.engine,'2024':self.b})
    def test_same_artifact_rejected(self):
        with self.assertRaises(ValueError):s.stage(self.engine,{'2023':self.a,'2024':self.a})
    def test_promotion_failure_restores_previous_stage(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        rename=Path.rename
        def fail_new(src,dst):
            if src.name.startswith('stage-new-'): raise OSError('simulated promotion failure')
            return rename(src,dst)
        with patch.object(Path,'rename',fail_new):
            with self.assertRaises(OSError):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertEqual((target/'keep').read_text(),'old')
    def test_promotion_success_replaces_previous_stage(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertTrue((target/'PackageContents.xml').is_file())
        self.assertFalse((target/'keep').exists())
        self.assertEqual(list(self.root.glob('stage-old-*')),[])
    def test_copy_failure_cleans_temporary_stage_r110(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        copy=shutil.copy2
        def fail_copy(src,dst,*a,**kw):
            if Path(src)==self.b:raise OSError('synthetic copy failure')
            return copy(src,dst,*a,**kw)
        with patch.object(shutil,'copy2',fail_copy):
            with self.assertRaises(OSError):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertEqual((target/'keep').read_text(),'old')
        self.assertEqual(list(self.root.glob('stage-new-*')),[])
    def test_manifest_failure_cleans_temporary_stage_r110(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        (self.root/'PackageContents.xml').write_text('<bad')
        with self.assertRaises(ET.ParseError):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertEqual((target/'keep').read_text(),'old')
        self.assertEqual(list(self.root.glob('stage-new-*')),[])
    def test_missing_manifest_module_cleans_stage_r110(self):
        manifest=self.root/'PackageContents.xml';tree=ET.parse(manifest)
        tree.getroot().find('Components/ComponentEntry').set('ModuleName','./Contents/missing.lsp')
        tree.write(manifest)
        with self.assertRaisesRegex(ValueError,'Missing staged manifest module'):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertFalse((self.root/'stage').exists())
        self.assertEqual(list(self.root.glob('stage-new-*')),[])
    def test_previous_move_failure_cleans_temporary_stage_r110(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        rename=Path.rename
        def fail_old(src,dst):
            if src==target:raise OSError('synthetic old stage move failure')
            return rename(src,dst)
        with patch.object(Path,'rename',fail_old):
            with self.assertRaises(OSError):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertEqual((target/'keep').read_text(),'old')
        self.assertEqual(list(self.root.glob('stage-new-*')),[])
        self.assertEqual(list(self.root.glob('stage-old-*')),[])
    def test_rollback_failure_retains_previous_stage_r110(self):
        target=self.root/'stage';target.mkdir();(target/'keep').write_text('old')
        rename=Path.rename
        def fail_new_and_restore(src,dst):
            if src.name.startswith(('stage-new-','stage-old-')):raise OSError('synthetic promotion or rollback failure')
            return rename(src,dst)
        with patch.object(Path,'rename',fail_new_and_restore):
            with self.assertRaises(OSError):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        previous=list(self.root.glob('stage-old-*'))
        self.assertEqual(len(previous),1)
        self.assertEqual((previous[0]/'keep').read_text(),'old')
        self.assertEqual(list(self.root.glob('stage-new-*')),[])
    def test_stage_file_not_replaced_r110(self):
        target=self.root/'stage';target.write_text('not a directory')
        with self.assertRaisesRegex(ValueError,'Unexpected staging destination type'):s.stage(self.engine,{'2023':self.a,'2024':self.b})
        self.assertEqual(target.read_text(),'not a directory')
        self.assertEqual(list(self.root.glob('stage-new-*')),[])
if __name__=='__main__':unittest.main(verbosity=2)
