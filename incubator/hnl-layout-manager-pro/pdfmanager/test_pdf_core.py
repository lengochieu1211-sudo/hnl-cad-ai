import hashlib, tempfile, unittest
from pathlib import Path
from pypdf import PdfReader, PdfWriter
from pdf_core import Session, merge, split, preview, Page

class PdfTests(unittest.TestCase):
    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory();self.root=Path(self.tmp.name)
        self.a=self.root/"Mặt bằng trần.pdf";self.b=self.root/"Chi tiết vách.pdf"
        for path,widths in [(self.a,[600,700]),(self.b,[800])]:
            w=PdfWriter()
            for width in widths: w.add_blank_page(width=width,height=450)
            with path.open("wb") as f:w.write(f)
            w.close()
        self.s=Session()
    def tearDown(self):self.s.close();self.tmp.cleanup()
    def test_merge_order_rotation_bookmark_preserve_sources(self):
        original={p:hashlib.sha256(p.read_bytes()).hexdigest() for p in (self.a,self.b)}
        self.assertEqual(self.s.add([self.a,self.b]),3)
        self.assertEqual(self.s.move(2,-1),1);self.s.rotate(1,90);self.s.title(1,"Vách tầng 2")
        out=merge(self.s.pages,self.root/"Hồ sơ gộp.pdf");r=PdfReader(out,strict=True)
        self.assertEqual([int(x.mediabox.width) for x in r.pages],[600,800,700])
        self.assertEqual([x.rotation for x in r.pages],[0,90,0])
        self.assertEqual([x.title for x in r.outline],[self.s.pages[0].title,"Vách tầng 2",self.s.pages[2].title])
        self.assertEqual(original,{p:hashlib.sha256(p.read_bytes()).hexdigest() for p in original})
    def test_split_delete_and_existing_destination(self):
        self.s.add([self.a,self.b]);self.s.delete(1);self.s.rotate(0,-90)
        folder=split(self.s.pages,self.root);files=sorted(folder.glob("*.pdf"));self.assertEqual(len(files),2)
        self.assertEqual(PdfReader(files[0]).pages[0].rotation,270)
        original=self.a.read_bytes()
        with self.assertRaises(FileExistsError):merge(self.s.pages,self.a)
        self.assertEqual(original,self.a.read_bytes())
    def test_bad_batch_transaction_and_encrypted(self):
        bad=self.root/"bad.pdf";bad.write_bytes(b"%PDF-1.4\n")
        with self.assertRaises(Exception):self.s.add([self.a,bad])
        self.assertEqual(self.s.pages,[]);self.assertEqual(list(Path(self.s.temp.name).iterdir()),[])
        locked=self.root/"locked.pdf";w=PdfWriter();w.add_blank_page(200,200);w.encrypt("password")
        with locked.open("wb") as f:w.write(f)
        w.close()
        with self.assertRaises(ValueError):self.s.add([locked])
        self.assertEqual(len(self.s.pages),0)
    def test_open_snapshot_independent_of_source(self):
        self.s.add([self.a]);self.a.unlink()
        out=merge(self.s.pages,self.root/"copied.pdf");self.assertEqual(len(PdfReader(out).pages),2)
    def test_preview_and_rotation(self):
        self.s.add([self.a]);im=preview(self.s.pages[0],400,400)
        self.assertGreater(im.width,im.height)
        self.s.rotate(0,90);im=preview(self.s.pages[0],400,400)
        self.assertLess(im.width,im.height)
    def test_empty_and_invalid_title(self):
        with self.assertRaises(ValueError):merge([],self.root/"empty.pdf")
        self.assertFalse((self.root/"empty.pdf").exists())
        self.s.add([self.a])
        with self.assertRaises(ValueError):self.s.title(0," ")
        with self.assertRaises(ValueError):self.s.rotate(0,45)

if __name__=="__main__":unittest.main(verbosity=2)
