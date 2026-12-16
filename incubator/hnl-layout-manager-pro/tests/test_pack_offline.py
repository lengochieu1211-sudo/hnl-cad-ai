import importlib.util, pathlib, tempfile, unittest, hashlib
root=pathlib.Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('pack',root/'scripts/Pack-Offline.py');pack=importlib.util.module_from_spec(spec);spec.loader.exec_module(pack)
class PackTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.d=pathlib.Path(self.tmp.name)
    def tearDown(self): self.tmp.cleanup()
    def info(self, **kw):
        fields=dict(Year='2023',Framework='net48',Build='PASS',Runtime='PENDING',SourceSHA256=pack.source_stamp(),SHA256='0'*64)
        fields.update(kw);(self.d/'BUILD_INFO.txt').write_text('\n'.join(f'{k}={v}' for k,v in fields.items()))
    def reject(self, pattern, full=False):
        with self.assertRaisesRegex(ValueError,pattern): pack.inspect(root,self.d,full)
    def test_matrix(self): self.assertEqual(len(pack.matrix()),17)
    def test_empty(self): self.reject('No verified DLL')
    def test_source_mismatch(self): self.info(SourceSHA256='0'*64);self.reject('Source mismatch')
    def test_build_failure(self): self.info(Build='FAIL');self.reject('Invalid build status')
    def test_no_dll(self): self.info();self.reject('Missing/ambiguous')
    def test_fake_dll(self): self.info();(self.d/'HnlLayout.dll').write_bytes(b'fake');self.reject('Not a PE')
    def test_dependency(self): self.info();(self.d/'HnlLayout.dll').write_bytes(b'fake');(self.d/'AcMgd.dll').write_bytes(b'fake');self.reject('Unexpected dependency')
    def test_invalid_target(self): self.info(Framework='net10.0');self.reject('Unexpected/duplicate target')
    def test_duplicate_metadata(self): self.info();p=self.d/'BUILD_INFO.txt';p.write_text(p.read_text()+'\nYear=2023');self.reject('Duplicate metadata')
    def test_no_certification_override(self): self.info(Runtime='GOLDEN');self.reject('Invalid build status')
if __name__=='__main__':unittest.main(verbosity=2)
