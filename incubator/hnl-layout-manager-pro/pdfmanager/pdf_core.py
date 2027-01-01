"""Independent offline, copy-only PDF assembly engine. No CAD or printer APIs."""
from dataclasses import dataclass, replace
from pathlib import Path
from tempfile import TemporaryDirectory
from contextlib import ExitStack
import os, uuid
from pypdf import PdfReader, PdfWriter

MAX_FILE = 128 * 1024 * 1024
MAX_TOTAL = 512 * 1024 * 1024
MAX_PAGES = 2000

@dataclass(frozen=True)
class Page:
    snapshot: Path
    source: Path
    index: int
    title: str
    rotation: int = 0

class Session:
    def __init__(self):
        self.temp = TemporaryDirectory(prefix="HNL-PDF-")
        self.pages = []
        self.size = 0
        self.closed = False
    def close(self):
        if not self.closed:
            self.temp.cleanup()
            self.closed = True
    def __enter__(self): return self
    def __exit__(self, *args): self.close()
    def add(self, paths):
        if self.closed: raise ValueError("Phiên đã đóng.")
        staged, entries, size = [], [], 0
        try:
            for value in paths:
                src = Path(value).resolve(strict=True)
                if not src.is_file() or src.suffix.lower() != ".pdf":
                    raise ValueError("Chỉ nhận file PDF thông thường.")
                st = src.stat()
                if not 0 < st.st_size <= MAX_FILE or self.size + size + st.st_size > MAX_TOTAL:
                    raise ValueError("PDF quá giới hạn (128 MiB/file, 512 MiB/phiên).")
                dest = Path(self.temp.name) / (uuid.uuid4().hex + ".pdf")
                staged.append(dest)
                with src.open("rb") as inp, dest.open("xb") as out:
                    copied = 0
                    while True:
                        data = inp.read(1024 * 1024)
                        if not data: break
                        copied += len(data)
                        if copied > st.st_size: raise ValueError("PDF thay đổi khi đọc.")
                        out.write(data)
                end = src.stat()
                if copied != st.st_size or (end.st_size, end.st_mtime_ns) != (st.st_size, st.st_mtime_ns):
                    raise ValueError("PDF thay đổi khi đọc; vui lòng nhập lại.")
                with dest.open("rb") as inp:
                    reader = PdfReader(inp, strict=True)
                    if reader.is_encrypted: raise ValueError("PDF mã hóa/chứa mật khẩu chưa hỗ trợ.")
                    count = len(reader.pages)
                    if not count or len(self.pages) + len(entries) + count > MAX_PAGES:
                        raise ValueError("PDF không có trang hoặc vượt 2.000 trang.")
                    entries.extend(Page(dest, src, i, f"{src.stem} – Trang {i+1}") for i in range(count))
                size += copied
            self.pages.extend(entries); self.size += size
        except Exception:
            for path in staged: path.unlink(missing_ok=True)
            raise
        return len(entries)
    def move(self, index, delta):
        dest = index + delta
        if not(0 <= index < len(self.pages) and 0 <= dest < len(self.pages)): return index
        value = self.pages.pop(index); self.pages.insert(dest, value); return dest
    def rotate(self, index, delta):
        if delta not in (-90,90,180): raise ValueError("Góc xoay không hợp lệ.")
        page = self.pages[index]; self.pages[index] = replace(page, rotation=(page.rotation+delta)%360)
    def title(self, index, title):
        title = title.strip()
        if not title or len(title)>250: raise ValueError("Tiêu đề phải từ 1 đến 250 ký tự.")
        self.pages[index] = replace(self.pages[index], title=title)
    def delete(self,index): self.pages.pop(index)

def _write_pdf(pages, path):
    if not pages: raise ValueError("Chưa có trang PDF.")
    with ExitStack() as stack:
        sources, writer = {}, PdfWriter()
        for i, entry in enumerate(pages):
            if entry.rotation not in (0,90,180,270): raise ValueError("Góc xoay sai.")
            if entry.snapshot not in sources:
                stream = stack.enter_context(entry.snapshot.open("rb"))
                r = PdfReader(stream, strict=True)
                if r.is_encrypted: raise ValueError("PDF mã hóa không hỗ trợ.")
                sources[entry.snapshot] = r
            r = sources[entry.snapshot]
            if not 0 <= entry.index < len(r.pages): raise ValueError("Trang nguồn không hợp lệ.")
            # Independent copy; don't mutate original pages. Reset translation so repeated
            # pages can have distinct rotations/metadata.
            writer.reset_translation(r)
            page = writer.add_page(r.pages[entry.index])
            if entry.rotation: page.rotate(entry.rotation)
            writer.add_outline_item(entry.title, i)
        writer.add_metadata({"/Title":"HNL PDF Manager","/Creator":"HNL Tool"})
        with path.open("xb") as out:
            writer.write(out); out.flush(); os.fsync(out.fileno())
        writer.close()
    with path.open("rb") as inp:
        result = PdfReader(inp, strict=True)
        if len(result.pages) != len(pages) or len(result.outline) != len(pages):
            raise ValueError("Kiểm chứng số trang/bookmark đầu ra không đạt.")

def _publish(staged, target):
    # Windows rename does not replace existing destination; POSIX link is also create-only.
    if os.name == "nt": os.rename(staged, target)
    else: os.link(staged, target); staged.unlink()

def merge(pages, target):
    target = Path(target)
    if target.suffix.lower() != ".pdf": raise ValueError("Đường dẫn đích phải có đuôi .pdf.")
    if target.exists(): raise FileExistsError("Tệp đích đã tồn tại. Chọn tên khác.")
    with TemporaryDirectory(prefix=".hnl-pdf-", dir=str(target.parent)) as folder:
        tmp = Path(folder)/"verified.pdf"
        _write_pdf(tuple(pages), tmp)
        _publish(tmp, target)
    return target

def split(pages, parent):
    pages = tuple(pages)
    if not pages: raise ValueError("Chưa có trang PDF.")
    parent = Path(parent)
    # Generate a unique directory; no pre-existing directory or file is overwritten.
    folder = parent / ("HNL_PDF_" + uuid.uuid4().hex[:12])
    folder.mkdir()
    outputs = []
    try:
        for i,p in enumerate(pages,1):
            target = folder / f"Trang_{i:04d}.pdf"
            # Stage within our own unique directory, then publish create-only.
            with TemporaryDirectory(prefix=".page-", dir=folder) as temp:
                staged = Path(temp) / "verified.pdf"
                _write_pdf([p], staged)
                _publish(staged, target)
            outputs.append(target)
        return folder
    except Exception:
        for target in outputs:
            target.unlink(missing_ok=True)
        try: folder.rmdir()
        except OSError: pass
        raise

def preview(page, width=900, height=900, zoom=1.0):
    import pypdfium2 as pdfium
    doc = pdfium.PdfDocument(str(page.snapshot))
    try:
        native = doc[page.index]
        try:
            w,h = native.get_size()
            if w<=0 or h<=0: raise ValueError("Kích thước trang không hợp lệ.")
            if page.rotation in (90,270): w,h=h,w
            scale = max(0.05, min(width/w,height/h)*zoom)
            scale = min(scale, 3, 3000/max(w,h))
            bitmap = native.render(scale=scale, rotation=page.rotation)
            try: return bitmap.to_pil().copy()
            finally: bitmap.close()
        finally: native.close()
    finally: doc.close()
