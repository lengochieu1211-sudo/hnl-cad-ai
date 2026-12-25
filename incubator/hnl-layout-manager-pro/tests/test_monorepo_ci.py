import pathlib, unittest
ROOT=pathlib.Path(__file__).resolve().parents[3]
P='incubator/hnl-layout-manager-pro'
B='research/hnl-layout-manager-pro-legacy-test-20261225'
class IsolationTests(unittest.TestCase):
 def test_first(self):
  s=(ROOT/'.github/workflows/hnl-layout-cad2023.yml').read_text()
  self.assertIn('branches: ['+B+']',s); self.assertNotIn('pull_request:',s)
  self.assertIn('working-directory: '+P,s); self.assertIn('working-directory: '+P+'/installer',s)
  self.assertIn('path: '+P+'/out/',s); self.assertIn('path: '+P+'/release-',s)
  self.assertIn("if: github.ref == 'refs/heads/"+B+"'",s)
 def test_matrix(self):
  s=(ROOT/'.github/workflows/hnl-layout-matrix.yml').read_text()
  self.assertIn('workflow_dispatch:',s); self.assertNotIn('pull_request:',s)
  self.assertIn('  push:\n    branches: ['+B+']\n    paths:\n      - ".github/workflows/hnl-layout-matrix.yml"\n',s)
  self.assertEqual(s.count('branches:'),1); self.assertEqual(s.count('paths:'),1)
  self.assertIn('path: '+P+'/build-artifacts',s); self.assertIn('path: '+P+'/release/*',s)
  self.assertEqual(s.count("if: github.ref == 'refs/heads/"+B+"'"),3)
if __name__=='__main__': unittest.main(verbosity=2)
