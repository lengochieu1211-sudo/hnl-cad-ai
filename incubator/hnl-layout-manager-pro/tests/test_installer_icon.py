import importlib.util,pathlib,unittest,os
ROOT=pathlib.Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('icon',ROOT/'scripts/Installer-Icon.py');icon=importlib.util.module_from_spec(spec);spec.loader.exec_module(icon)
class IconTests(unittest.TestCase):
    def test_pinned_assets(self): self.assertEqual(len(icon.verify_assets()[3]),7)
    def test_reproducible_coff(self): self.assertEqual(icon.make_coff(icon.verify_assets()),(ROOT/'installer/hnl_icon_windows_amd64.syso').read_bytes())
    def test_malformed_ico(self):
        with self.assertRaises(ValueError): icon.icon_resources(b'not an ico')
    def test_truncated_ico(self):
        with self.assertRaises(ValueError): icon.icon_resources(icon.ICO.read_bytes()[:-1])
    def test_release_icon_gate(self):
        src=(ROOT/'scripts/Pack-Offline.py').read_text();self.assertLess(src.index("'--write'"),src.index("['go','build'"));self.assertLess(src.index("'--verify'"),src.index("final.open('xb')"))
    def test_ci_invokes_gate(self):
        self.assertIn('Pack-Offline.py',(ROOT/'.github/workflows/build.yml').read_text());self.assertIn('Pack-Offline.py',(ROOT/'scripts/Build-First2023.ps1').read_text())
if __name__=='__main__': unittest.main(verbosity=2)
