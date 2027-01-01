import hashlib, tempfile, unittest
from unittest.mock import patch
from pypdf.generic import DecodedStreamObject, NameObject, NumberObject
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
    def test_delete_releases_only_last_owned_snapshot(self):
        self.s.add([self.a,self.b]); initial=self.s.size
        snapshot=self.s.pages[0].snapshot; amount=snapshot.stat().st_size
        self.s.delete(0);self.assertTrue(snapshot.exists());self.assertEqual(self.s.size,initial)
        with patch.object(Path,"unlink",side_effect=PermissionError("locked")):
            with self.assertRaises(PermissionError):self.s.delete(0)
        self.assertEqual(self.s.size,initial);self.assertEqual(len(self.s.pages),2)
        self.s.delete(0);self.assertFalse(snapshot.exists());self.assertEqual(self.s.size,initial-amount)
        self.s.delete(0);self.assertEqual(self.s.size,0);self.assertEqual(list(Path(self.s.temp.name).iterdir()),[])
        self.assertEqual(self.s.add([self.a]),2)

    def test_shared_resources_and_real_color_preview(self):
        source=self.root/"shared.pdf";w=PdfWriter()
        # 16 sheets share the same large vector content stream. A reset of
        # translation for each page multiplies this resource 16 times.
        stream=DecodedStreamObject();stream.set_data(b"q 1 0 0 rg 12 20 60 30 re f Q\n"+b"% shared vector resource\n"*10000)
        ref=w._add_object(stream)
        for i in range(16):
            page=w.add_blank_page(200,100)
            page[NameObject("/Contents")]=ref
        with source.open("wb") as f:w.write(f)
        w.close()
        self.s.add([source]);self.s.rotate(2,90)
        image=preview(self.s.pages[0],200,100).convert("RGB")
        self.assertTrue(any(r>180 and g<80 and b<80 for r,g,b in image.get_flattened_data()))
        target=merge(self.s.pages,self.root/"assembly.pdf")
        self.assertLess(target.stat().st_size,source.stat().st_size*2)
        with target.open("rb") as f:
            result=PdfReader(f,strict=True)
            self.assertEqual(len(result.pages),16)
            self.assertEqual(len({p.raw_get("/Contents").idnum for p in result.pages}),1)
            self.assertEqual([p.rotation for p in result.pages][2],90)
        # Re-render a page from the actual exported document, not just input.
        out_page=Page(target,target,2,"",0)
        im=preview(out_page,200,200).convert("RGB")
        self.assertLess(im.width,im.height)
        self.assertTrue(any(r>180 and g<80 and b<80 for r,g,b in im.get_flattened_data()))

    def test_rotated_source_cropbox_and_bookmark_destination(self):
        source=self.root/"crop.pdf";w=PdfWriter()
        page=w.add_blank_page(600,450);page.cropbox.lower_left=(10,20);page.cropbox.upper_right=(500,400)
        page.rotate(90);page[NameObject("/UserUnit")]=NumberObject(2)
        with source.open("wb") as f:w.write(f)
        w.close()
        self.s.add([source]);self.s.rotate(0,-90);self.s.title(0,"Tầng 1 – Trần")
        out=merge(self.s.pages,self.root/"crop-result.pdf")
        with out.open("rb") as f:
            r=PdfReader(f,strict=True);page=r.pages[0]
            self.assertEqual(page.rotation,0);self.assertEqual(tuple(page.cropbox),(10,20,500,400))
            self.assertEqual(page.user_unit,2)
            self.assertEqual(r.outline[0].title,"Tầng 1 – Trần")
            self.assertEqual(r.get_destination_page_number(r.outline[0]),0)

    def test_invalid_geometry_never_publishes(self):
        source=self.root/"bad-box.pdf";w=PdfWriter()
        page=w.add_blank_page(10,10);page.cropbox.upper_right=(0,0)
        with source.open("wb") as f:w.write(f)
        w.close()
        self.s.add([source]);target=self.root/"invalid-output.pdf"
        with self.assertRaises(ValueError):merge(self.s.pages,target)
        self.assertFalse(target.exists())
        with self.assertRaises(ValueError):split(self.s.pages,self.root)
        self.assertEqual(list(self.root.glob("HNL_PDF_*")),[])

    def test_empty_and_invalid_title(self):
        with self.assertRaises(ValueError):merge([],self.root/"empty.pdf")
        self.assertFalse((self.root/"empty.pdf").exists())
        self.s.add([self.a])
        with self.assertRaises(ValueError):self.s.title(0," ")
        with self.assertRaises(ValueError):self.s.rotate(0,45)

if __name__=="__main__":unittest.main(verbosity=2)
