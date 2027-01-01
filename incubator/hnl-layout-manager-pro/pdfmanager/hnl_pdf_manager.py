"""HNL Tool PDF Manager — independent companion; no printer driver or CAD write."""
import tkinter as tk
import sys
from threading import Thread
from queue import Queue, Empty
from tkinter import ttk, filedialog, messagebox, simpledialog
from pathlib import Path
from PIL import ImageTk
from pdf_core import Session, merge, split, preview

BG="#171e29"; CARD="#232e3e"; TEXT="#e8eef7"; MUTED="#acb8c9"; BLUE="#2563eb"; LINE="#3a4658"; GOLD="#f5c251"

class App:
    def __init__(self, root):
        self.root=root; self.session=Session(); self.image=None; self.zoom=1.0
        self.busy=False; self.controls=[]; self.resize_job=None; self.task_result=Queue()
        root.title("HNL Tool – PDF Manager | TEST"); root.geometry("1120x740"); root.minsize(780,540)
        root.configure(bg=BG); root.protocol("WM_DELETE_WINDOW", self.close)
        root.option_add("*Font", ("Segoe UI",10))
        style=ttk.Style(root); style.theme_use("clam")
        style.configure(".", background=BG, foreground=TEXT, fieldbackground=CARD, bordercolor=LINE, font=("Segoe UI",10))
        style.configure("TButton",background=CARD,foreground=TEXT,padding=(9,6),borderwidth=1)
        style.map("TButton",background=[("active",LINE),("pressed",BLUE)],foreground=[("disabled",MUTED)])
        style.configure("Accent.TButton", background=BLUE,foreground="white")
        style.map("Accent.TButton",background=[("active","#1d4ed8"),("pressed","#1e40af")])
        style.configure("Treeview",background=CARD,fieldbackground=CARD,foreground=TEXT,rowheight=29)
        style.configure("Treeview.Heading",background="#303d50",foreground=TEXT,padding=5)
        style.map("Treeview",background=[("selected",BLUE)],foreground=[("selected","white")])
        title=tk.Frame(root,bg=BG); title.pack(fill="x",padx=15,pady=(13,5))
        tk.Label(title,text="HNL",font=("Segoe UI",18,"bold"),fg=GOLD,bg=BG).pack(side="left")
        tk.Label(title,text="PDF Manager",font=("Segoe UI",18,"bold"),fg=TEXT,bg=BG).pack(side="left",padx=10)
        tk.Label(title,text="Offline · TEST",fg=MUTED,bg=BG).pack(side="right")
        tools=tk.Frame(root,bg=BG); tools.pack(fill="x",padx=15,pady=6)
        for label,fn,accent in [("Thêm PDF",self.add,True),("Lên",lambda:self.move(-1),False),("Xuống",lambda:self.move(1),False),("Xoay trái",lambda:self.rotate(-90),False),("Xoay phải",lambda:self.rotate(90),False),("Đổi tên",self.rename,False),("Xóa trang",self.delete,False)]:
            button=ttk.Button(tools,text=label,command=fn,style="Accent.TButton" if accent else "TButton")
            button.pack(side="left",padx=(0,5));self.controls.append(button)
        pane=ttk.Panedwindow(root,orient="horizontal"); pane.pack(fill="both",expand=True,padx=15,pady=7)
        left=tk.Frame(pane,bg=CARD); right=tk.Frame(pane,bg=CARD); pane.add(left,weight=2); pane.add(right,weight=3)
        self.tree=ttk.Treeview(left,columns=("page","source","title","rot"),show="headings",selectmode="browse")
        for key,label,w in [("page","STT",45),("source","PDF nguồn",130),("title","Tên / bookmark",190),("rot","Xoay",55)]:
            self.tree.heading(key,text=label); self.tree.column(key,width=w,minwidth=35,stretch=key in ("source","title"))
        vs=ttk.Scrollbar(left,orient="vertical",command=self.tree.yview)
        hs=ttk.Scrollbar(left,orient="horizontal",command=self.tree.xview)
        self.tree.configure(yscrollcommand=vs.set,xscrollcommand=hs.set)
        vs.pack(side="right",fill="y");hs.pack(side="bottom",fill="x"); self.tree.pack(fill="both",expand=True)
        self.tree.bind("<<TreeviewSelect>>",lambda _:self.show()); self.tree.bind("<Double-1>",lambda _:self.rename())
        nav=tk.Frame(right,bg=CARD); nav.pack(fill="x",padx=7,pady=7)
        ttk.Button(nav,text="Vừa trang",command=lambda:self.setzoom(1)).pack(side="left",padx=2)
        ttk.Button(nav,text="−",command=lambda:self.setzoom(self.zoom/1.25)).pack(side="left",padx=2)
        ttk.Button(nav,text="+",command=lambda:self.setzoom(self.zoom*1.25)).pack(side="left",padx=2)
        self.page_label=tk.Label(nav,text="Chọn trang để xem",bg=CARD,fg=TEXT);self.page_label.pack(side="left",padx=10)
        canvas_frame=tk.Frame(right,bg=BG);canvas_frame.pack(fill="both",expand=True,padx=7,pady=(0,7))
        self.canvas=tk.Canvas(canvas_frame,bg="#0e1520",highlightthickness=0)
        sy=ttk.Scrollbar(canvas_frame,orient="vertical",command=self.canvas.yview);sx=ttk.Scrollbar(canvas_frame,orient="horizontal",command=self.canvas.xview)
        self.canvas.configure(yscrollcommand=sy.set,xscrollcommand=sx.set)
        sy.pack(side="right",fill="y");sx.pack(side="bottom",fill="x");self.canvas.pack(fill="both",expand=True)
        self.canvas.bind("<MouseWheel>",lambda e:self.canvas.yview_scroll(-int(e.delta/120),"units"))
        self.canvas.bind("<Configure>",self.schedule_preview)
        footer=tk.Frame(root,bg=BG);footer.pack(fill="x",padx=15,pady=(5,14))
        self.status=tk.StringVar(value="Thêm PDF từ AutoCAD hoặc tệp ngoài. Không sửa file gốc.")
        self.status_label=tk.Label(footer,textvariable=self.status,bg=BG,fg=MUTED,anchor="w",wraplength=470,justify="left")
        # Pack action buttons first so status text cannot hide them on narrow windows.
        for label,fn,primary in [("Lưu PDF gộp",self.export_merge,True),("Tách từng trang",self.export_split,False)]:
            button=ttk.Button(footer,text=label,command=fn,style="Accent.TButton" if primary else "TButton")
            button.pack(side="right",padx=3);self.controls.append(button)
        self.status_label.pack(side="left",fill="x",expand=True)
        self.status_label.bind("<Configure>",lambda e:self.status_label.configure(wraplength=max(100,e.width-8)))
    def selected(self):
        s=self.tree.selection(); return int(s[0]) if s else None
    def refresh(self, select=None):
        self.tree.delete(*self.tree.get_children())
        for i,p in enumerate(self.session.pages):
            self.tree.insert("","end",iid=str(i),values=(i+1,p.source.name,p.title,f"{p.rotation}°"))
        if self.session.pages:
            select=min(len(self.session.pages)-1,max(0,select or 0))
            self.tree.selection_set(str(select)); self.tree.see(str(select))
        else: self.show()
        self.status.set(f"{len(self.session.pages)} trang trong phiên · File gốc không thay đổi.")
    def run(self,fn):
        try:return fn()
        except Exception as e:messagebox.showerror("HNL Tool",str(e),parent=self.root)
    def start_task(self, message, work, done):
        """One I/O operation at a time. Only the UI thread touches Tk."""
        if self.busy:return
        self.busy=True;self.status.set(message)
        for control in self.controls:control.state(["disabled"])
        self.tree.state(["disabled"])
        def worker():
            try:self.task_result.put((True,work()))
            except Exception as e:self.task_result.put((False,e))
        Thread(target=worker,daemon=False,name="HNL-PDF-IO").start()
        def poll():
            try:ok,value=self.task_result.get_nowait()
            except Empty:self.root.after(60,poll);return
            self.busy=False
            self.tree.state(["!disabled"])
            for control in self.controls:control.state(["!disabled"])
            if ok:done(value)
            else:
                self.status.set("Thao tác chưa hoàn tất; không ghi đè file gốc.")
                messagebox.showerror("HNL Tool",str(value),parent=self.root)
        self.root.after(60,poll)
    def import_paths(self,files):
        if self.busy or not files:return
        start=len(self.session.pages)
        self.start_task("Đang đọc PDF…",lambda:self.session.add(files),lambda _:self.refresh(start))
    def add(self):
        if self.busy:return
        files=filedialog.askopenfilenames(title="Thêm PDF vào hồ sơ",filetypes=[("PDF","*.pdf")],parent=self.root)
        if files:self.import_paths(files)
    def move(self,d):
        if self.busy:return
        i=self.selected()
        if i is not None:self.refresh(self.session.move(i,d))
    def rotate(self,r):
        if self.busy:return
        i=self.selected()
        if i is not None:self.run(lambda:(self.session.rotate(i,r),self.refresh(i)))
    def rename(self):
        if self.busy:return
        i=self.selected()
        if i is None:return
        v=simpledialog.askstring("HNL Tool – Bookmark","Tên trang:",initialvalue=self.session.pages[i].title,parent=self.root)
        if v is not None:self.run(lambda:(self.session.title(i,v),self.refresh(i)))
    def delete(self):
        if self.busy:return
        i=self.selected()
        if i is not None and messagebox.askyesno("HNL Tool","Loại trang khỏi phiên? PDF gốc giữ nguyên.",parent=self.root):
            self.run(lambda:(self.session.delete(i),self.refresh(i)))
    def setzoom(self,z):
        self.zoom=max(.5,min(3,z));self.show()
    def schedule_preview(self,event=None):
        if self.resize_job is not None:self.root.after_cancel(self.resize_job)
        self.resize_job=self.root.after(150,self.redraw_preview)
    def redraw_preview(self):
        self.resize_job=None
        self.show()
    def show(self):
        if self.busy:return
        self.canvas.delete("all");i=self.selected()
        if i is None or i>=len(self.session.pages):
            self.page_label.config(text="Chọn trang để xem");self.image=None;return
        try:
            p=self.session.pages[i]
            w=max(230,self.canvas.winfo_width()-20);h=max(260,self.canvas.winfo_height()-20)
            im=preview(p,w,h,self.zoom);self.image=ImageTk.PhotoImage(im)
            x=max(8,(self.canvas.winfo_width()-im.width)//2)
            self.canvas.create_image(x,10,image=self.image,anchor="nw")
            self.canvas.configure(scrollregion=(0,0,max(x*2+im.width,w),max(im.height+20,h)))
            self.canvas.xview_moveto(0); self.canvas.yview_moveto(0)
            self.page_label.config(text=f"{i+1}/{len(self.session.pages)} · {round(self.zoom*100)}%")
        except Exception as e:
            self.image=None;self.page_label.config(text="Không xem được trang");self.status.set(str(e))
    def export_merge(self):
        if self.busy or not self.session.pages:return
        target=filedialog.asksaveasfilename(title="Xuất PDF gộp – không ghi đè",defaultextension=".pdf",filetypes=[("PDF","*.pdf")],confirmoverwrite=False,parent=self.root)
        if target:
            pages=tuple(self.session.pages)
            self.start_task("Đang gộp và xác minh PDF…",lambda:merge(pages,target),lambda result:self.status.set("Đã xuất: "+str(result)))
    def export_split(self):
        if self.busy or not self.session.pages:return
        dest=filedialog.askdirectory(title="Chọn thư mục – HNL tạo thư mục mới",parent=self.root)
        if dest:
            pages=tuple(self.session.pages)
            self.start_task("Đang tách và xác minh PDF…",lambda:split(pages,dest),lambda result:self.status.set("Đã tách: "+str(result)))
    def close(self):
        if self.busy:
            self.status.set("Đang xử lý PDF; vui lòng chờ trước khi đóng.")
            return
        if self.session.pages and not messagebox.askyesno("HNL Tool","Đóng phiên PDF? Các file đã xuất và file gốc vẫn giữ nguyên.",parent=self.root):return
        if self.resize_job is not None:self.root.after_cancel(self.resize_job);self.resize_job=None
        self.session.close();self.root.destroy()

def self_test(log):
    """Exercise the frozen application, GUI, actual preview and PDF output."""
    from tempfile import TemporaryDirectory
    from pypdf import PdfWriter, PdfReader
    import json
    with TemporaryDirectory(prefix="HNL-PDF-selftest-") as folder:
        folder=Path(folder); fixture=folder/"Hồ sơ mẫu.pdf"
        writer=PdfWriter()
        writer.add_blank_page(width=200,height=100)
        writer.add_blank_page(width=300,height=400)
        with fixture.open("xb") as stream: writer.write(stream)
        writer.close()
        root=tk.Tk()
        app=App(root)
        try:
            root.update()
            import time
            def await_task():
                until=time.monotonic()+15
                while app.busy and time.monotonic()<until:root.update();time.sleep(.02)
                assert not app.busy
            app.import_paths([fixture])
            assert app.busy and all(b.instate(["disabled"]) for b in app.controls)
            await_task()
            assert len(app.session.pages)==2
            assert all(b.instate(["!disabled"]) for b in app.controls)
            root.update();app.show()
            assert app.image and app.image.width()>app.image.height()
            app.rotate(90);root.update();app.show()
            assert app.image and app.image.height()>app.image.width()
            app.move(1);root.update()
            assert app.session.pages[1].rotation==90
            app.session.title(1,"Bản vẽ – Tầng 1")
            target=folder/"gộp.pdf"
            results=[]
            app.start_task("Đang gộp…",lambda:merge(tuple(app.session.pages),target),results.append)
            await_task();assert results==[target]
            with target.open("rb") as stream:
                result=PdfReader(stream,strict=True)
                assert len(result.pages)==2 and result.pages[1].rotation==90
                assert result.outline[1].title=="Bản vẽ – Tầng 1"
            app.start_task("Đang tách…",lambda:split(tuple(app.session.pages),folder),results.append)
            await_task()
            assert len(list(results[1].glob("*.pdf")))==2
            root.geometry("800x560");root.update();time.sleep(.2);root.update()
            assert app.image and all(b.winfo_ismapped() for b in app.controls)
            assert app.controls[-1].winfo_width()>40 and app.controls[-2].winfo_width()>40
            with Path(log).open("x",encoding="utf-8") as stream:
                json.dump({"status":"PASS","frozen":bool(getattr(sys,"frozen",False)),"tk":root.tk.call("info","patchlevel"),"pages":2,"preview":"PDFium","rotation":90,"merge":True,"split":True,"background_import":True,"background_export":True,"narrow_ui":True},stream,ensure_ascii=False)
        finally:
            app.session.close();root.destroy()
def main():
    if len(sys.argv)==3 and sys.argv[1]=="--self-test":
        self_test(sys.argv[2]);return
    root=tk.Tk();app=App(root)
    if len(sys.argv)>1:
        if sys.argv[1]=="--import" and len(sys.argv)>2:
            root.after(0,lambda:app.import_paths(tuple(sys.argv[2:])))
        else:root.after(0,lambda:messagebox.showerror("HNL Tool","Tham số mở PDF không hợp lệ.",parent=root))
    root.mainloop()
if __name__=="__main__":main()
