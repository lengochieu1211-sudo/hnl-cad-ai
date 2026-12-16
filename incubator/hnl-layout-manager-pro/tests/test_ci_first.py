"""Static CI isolation checks; does not execute GitHub Actions or PowerShell."""
import pathlib, re, unittest
ROOT=pathlib.Path(__file__).resolve().parents[1]
def read(p): return (ROOT/p).read_text(encoding='utf-8')
class FirstTests(unittest.TestCase):
    def test_default_first(self):
        s=read('.github/workflows/cad2023.yml'); self.assertIn('branches: [dev]',s); self.assertIn('push:',s);self.assertNotIn('matrix:',s)
    def test_matrix_manual(self):
        s=read('.github/workflows/build.yml'); self.assertIn('workflow_dispatch:',s); self.assertNotIn('push:',s);self.assertNotIn('pull_request:',s)
    def test_core_gate(self):
        s=read('.github/workflows/cad2023.yml'); self.assertLess(s.index('dotnet run --project tests/CoreTests.csproj'),s.index('Build-First2023.ps1'))
    def test_package_after_tests(self):
        s=read('.github/workflows/cad2023.yml');self.assertLess(s.index('go test -tags offline'),s.index('Build-First2023.ps1'));self.assertLess(s.index('Build-First2023.ps1'),s.index('actions/upload-artifact'))
    def test_restore_framework(self):
        project=read('src/HnlLayout.csproj')
        self.assertIn('<TargetFramework Condition="\'$(CadTargetFramework)\' != \'\'">$(CadTargetFramework)</TargetFramework>',project)
        self.assertEqual((ROOT/'src/HnlLayout.csproj').read_bytes(),(ROOT/'installer/payload/HnlLayout.csproj').read_bytes())
        for path in ('scripts/Build-NuGet.ps1','scripts/Build.ps1','installer/setup_windows.go'):
            self.assertIn('-p:CadTargetFramework=',read(path)); self.assertNotIn('-p:TargetFramework=',read(path))
    def test_exact_version(self): self.assertIn('CadNugetVersion=[$($m.version)]',read('scripts/Build-NuGet.ps1'))
    def test_one_target(self):
        s=read('scripts/Build-First2023.ps1');self.assertIn('-Year 2023 -Variant base',s);self.assertIn('--artifacts $out --out $release',s);self.assertNotIn('--full',s)
    def test_fresh_directory(self): self.assertIn("'release-2023-'+[Guid]::NewGuid()",read('scripts/Build-First2023.ps1'))
    def test_same_local_and_ci(self): self.assertIn('Build-First2023.ps1',read('BUILD_OFFLINE_2023.cmd'))
    def test_stamp_checkout(self): self.assertIn('src/* -text',read('.gitattributes'))
    def test_label(self):
        self.assertIn('PARTIAL-TEST',read('.github/workflows/cad2023.yml'));self.assertIn('2_2_3_',read('scripts/Pack-Offline.py'))
if __name__=='__main__': unittest.main(verbosity=2)
