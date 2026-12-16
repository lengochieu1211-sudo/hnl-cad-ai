using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using A = Autodesk.AutoCAD.ApplicationServices.Application;
using Font = System.Drawing.Font;
using OpenFileDialog = System.Windows.Forms.OpenFileDialog;
using SaveFileDialog = System.Windows.Forms.SaveFileDialog;

[assembly: CommandClass(typeof(HnlLayout.Entry))]
[assembly: ExtensionApplication(typeof(HnlLayout.Entry))]
namespace HnlLayout {
    public sealed class Entry : IExtensionApplication {
        private static PaletteSet palette;
        private static PanelView view;
        public void Initialize() { A.DocumentManager.DocumentToBeDestroyed += Destroy; }
        public void Terminate() { A.DocumentManager.DocumentToBeDestroyed -= Destroy; if(view!=null) view.Shutdown(); }
        private static void Destroy(object sender, DocumentCollectionEventArgs e) { Cad.Forget(e.Document.Database); if(view!=null) view.DocumentClosing(e.Document); }
        // Internal dispatch only: no user-facing command or command history entry.
        [CommandMethod("HNL_LTO_PUBLISH_INTERNAL", CommandFlags.NoHistory | CommandFlags.NoActionRecording)]
        public void PublishInternal() { if(view!=null) view.RunPublish(); }
        [CommandMethod("LTO")] public void Show() {
            if(palette==null) {
                view=new PanelView();
                palette=new PaletteSet("HNL Tool – Layout & PDF Manager",new Guid("053f97c6-ff3c-4b19-99d3-11950ebae90e"));
                palette.Style=PaletteSetStyles.ShowAutoHideButton|PaletteSetStyles.ShowCloseButton|PaletteSetStyles.ShowPropertiesMenu;
                palette.DockEnabled=DockSides.Left|DockSides.Right;
                palette.MinimumSize=new Size(390,480); palette.Size=new Size(620,760);
                palette.Add("Quản lý hồ sơ",view);
            }
            palette.Visible=true; view.Start();
        }
    }
    internal sealed class PanelView : UserControl {
        private readonly DataGridView grid=new DataGridView();
        private readonly TextBox filter=new TextBox();
        private readonly Label status=new Label(), summary=new Label();
        private readonly CheckBox warning=new CheckBox {Text="Chỉ cảnh báo",AutoSize=true};
        private readonly List<Sheet> rows=new List<Sheet>();
        private readonly List<Button> buttons=new List<Button>();
        private bool rendering,busy,started,projectMode;
        private Document bound, queuedDoc;
        private Action pending, publishPending;
        private Document publishDoc;
        private string publishPath, queuedPath, publishTicket;
        private DateTime publishDeadline;
        private string contextPath="";
        private bool countViewports;
        internal PanelView() {
            Font=new Font("Segoe UI",9F); BackColor=Surface; ForeColor=Ink;
            var layout=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(10),BackColor=Surface};
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            for(int i=0;i<5;i++) layout.RowStyles.Add(i==2?new RowStyle(SizeType.Percent,100):i==3?new RowStyle(SizeType.Absolute,174):new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            var title=new Label {Text="HNL  /  LAYOUT MANAGER PRO",Font=new Font("Segoe UI",12F,FontStyle.Bold),ForeColor=Color.FromArgb(244,190,65),AutoSize=true,Margin=new Padding(0,6,0,8)};
            layout.Controls.Add(title,0,0);
            var search=Flow(); search.Controls.Add(new Label {Text="Tìm:",AutoSize=true,Margin=new Padding(3,7,0,0)}); filter.Width=180; filter.BackColor=Card; filter.ForeColor=Ink; filter.BorderStyle=BorderStyle.FixedSingle; search.Controls.Add(filter); search.Controls.Add(warning); layout.Controls.Add(search,0,1);
            grid.Dock=DockStyle.Fill; grid.BackgroundColor=Color.FromArgb(29,33,40); grid.BorderStyle=BorderStyle.FixedSingle;
            grid.AutoGenerateColumns=false; grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;grid.RowHeadersVisible=false;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
            grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(55,64,76);grid.ColumnHeadersDefaultCellStyle.ForeColor=Color.White;
            grid.DefaultCellStyle.BackColor=Color.FromArgb(39,45,54);grid.DefaultCellStyle.ForeColor=Color.WhiteSmoke;grid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(50,95,140);grid.DefaultCellStyle.SelectionForeColor=Color.White;
            grid.Columns.Add(new DataGridViewCheckBoxColumn {Name="pick",HeaderText="Chọn",Width=48,SortMode=DataGridViewColumnSortMode.NotSortable});
            Col("STT",46);Col("Layout",135);Col("DWG",125);Col("VP",43);Col("Khổ giấy",180);Col("Máy in",150);Col("CTB/STB",95);Col("Hướng",85);Col("Kiểm tra",150);
            layout.Controls.Add(grid,0,2);
            var tabs=new TabControl {Dock=DockStyle.Fill,Height=174,DrawMode=TabDrawMode.OwnerDrawFixed,SizeMode=TabSizeMode.Fixed,ItemSize=new Size(116,30),Padding=new Point(8,4)};
            tabs.DrawItem+=(sender,e)=>{var r=e.Bounds;bool sel=e.Index==tabs.SelectedIndex;using(var bg=new SolidBrush(sel?Card:Surface))e.Graphics.FillRectangle(bg,r);TextRenderer.DrawText(e.Graphics,tabs.TabPages[e.Index].Text,Font,r,sel?Accent:Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);if(sel)using(var pen=new Pen(Accent,2))e.Graphics.DrawLine(pen,r.Left+3,r.Bottom-2,r.Right-3,r.Bottom-2);};
            layout.Controls.Add(tabs,0,3);
            var manage=Flow(); Btn(manage,"DWG hiện tại",()=>Queue(()=>LoadCurrent(true)));Btn(manage,"Thêm DWG",AddFiles);Btn(manage,"Làm mới",()=>Queue(RefreshAll));Btn(manage,"Đếm VP",()=>Queue(()=>{countViewports=true;try{RefreshAll();}finally{countViewports=false;}}));Btn(manage,"Mở Layout",OpenSelected);Btn(manage,"Model",()=>Queue(()=>WithActive(d=>{Cad.EnsurePaperSafe();LayoutManager.Current.CurrentLayout="Model";})));
            Btn(manage,"Chọn tất cả",()=>{foreach(var s in rows)s.Checked=true;Render();});Btn(manage,"Chọn lọc",()=>SelectVisible(true));Btn(manage,"Bỏ chọn lọc",()=>SelectVisible(false));Btn(manage,"Bỏ tất cả",()=>{foreach(var s in rows)s.Checked=false;Render();});Btn(manage,"Lên",()=>Move(-1));Btn(manage,"Xuống",()=>Move(1));Btn(manage,"Theo tab",()=>{var sorted=rows.OrderBy(s=>s.Path,Core.Cmp).ThenBy(s=>s.Tab).ToList();rows.Clear();rows.AddRange(sorted);Render();});Btn(manage,"Loại sheet",RemoveSelected);AddGroup(tabs,"Hồ sơ",manage);
            var speed=Flow(); Btn(speed,"Cân bằng",()=>Optimize(1));Btn(speed,"Nhanh",()=>Optimize(2));Btn(speed,"Ít RAM",()=>Optimize(0));Btn(speed,"Tắt nét in màn hình",()=>Display(false));Btn(speed,"Khôi phục",()=>Queue(()=>{var message=Cad.RestoreProfile();WithActive(d=>message+=" | Nét in: "+Cad.SetDisplay(d,true));Say(message); }));Btn(speed,"Đo tốc độ",()=>{if(MessageBox.Show("Đo hai lượt chuyển tất cả Layout của DWG hiện tại; có thể lâu. Tiếp tục?","HNL Tool",MessageBoxButtons.YesNo)==DialogResult.Yes)Queue(()=>WithActive(d=>Say(Cad.Benchmark(d))));});Btn(speed,"Audit",()=>Queue(()=>{RefreshAll();Cad.CheckDevices(rows);Render();Say("Đã đối chiếu PC3/CTB và tên khổ giấy; chưa nghiệm thu bản in.");}));AddGroup(tabs,"Tăng tốc",speed);
            var pdf=Flow();Btn(pdf,"Gộp PDF",()=>Export(false));Btn(pdf,"Tách PDF",()=>Export(true));Btn(pdf,"Lưu hồ sơ",Save);Btn(pdf,"Mở hồ sơ",Load);Btn(pdf,"Lưu DSD",SaveDsd);Btn(pdf,"Publish gốc",()=>Queue(()=>Cad.Active.SendStringToExecute("_.PUBLISH\n",true,false,false)));AddGroup(tabs,"Xuất PDF",pdf);
            var info=new TableLayoutPanel {Dock=DockStyle.Fill,AutoSize=true,ColumnCount=1,RowCount=2}; summary.AutoSize=true;status.AutoSize=true;status.MaximumSize=new Size(540,0); status.UseMnemonic=false;status.ForeColor=Color.FromArgb(244,190,65);info.Controls.Add(summary);info.Controls.Add(status);layout.Controls.Add(info,0,4);
            filter.TextChanged+=(s,e)=>Render();warning.CheckedChanged+=(s,e)=>Render();grid.CurrentCellDirtyStateChanged+=(s,e)=>{if(grid.IsCurrentCellDirty&&grid.CurrentCell!=null&&grid.CurrentCell.ColumnIndex==0)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            grid.CellValueChanged+=(s,e)=>{if(!rendering&&e.RowIndex>=0&&e.ColumnIndex==0){var r=grid.Rows[e.RowIndex];var sh=r.Tag as Sheet;if(sh!=null){sh.Checked=Convert.ToBoolean(r.Cells[0].Value);UpdateSummary();}}};
            grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>0)OpenSelected();};
        }
        private static readonly Color Surface=Color.FromArgb(28,32,39), Card=Color.FromArgb(42,48,58), Ink=Color.FromArgb(231,235,240), Accent=Color.FromArgb(244,190,65);
        private void AddGroup(TabControl tabs,string title,FlowLayoutPanel actions){var page=new TabPage(title){BackColor=Surface,ForeColor=Ink,Padding=new Padding(6),UseVisualStyleBackColor=false};var scroll=new System.Windows.Forms.Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=Surface};actions.Dock=DockStyle.Top;scroll.Controls.Add(actions);scroll.SizeChanged+=(s,e)=>actions.MaximumSize=new Size(Math.Max(100,scroll.ClientSize.Width-SystemInformation.VerticalScrollBarWidth),0);page.Controls.Add(scroll);tabs.TabPages.Add(page);}
        private FlowLayoutPanel Flow()=>new FlowLayoutPanel {AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Fill,WrapContents=true,Margin=new Padding(0,3,0,3)};
        private void Col(string name,int w)=>grid.Columns.Add(new DataGridViewTextBoxColumn {HeaderText=name,Width=w,ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable});
        private void Btn(FlowLayoutPanel p,string text,Action action) {bool primary=text=="Gộp PDF"||text=="Mở Layout"||text=="Cân bằng";var b=new Button {Text=text,AutoSize=true,MinimumSize=new Size(0,30),FlatStyle=FlatStyle.Flat,BackColor=primary?Accent:Card,ForeColor=primary?Surface:Ink,Margin=new Padding(3),Padding=new Padding(6,2,6,2),UseVisualStyleBackColor=false};b.FlatAppearance.BorderSize=0;b.SizeChanged+=(s,e)=>RoundButton(b);RoundButton(b);b.Click+=(s,e)=>{if(busy)return;try{action();}catch(System.Exception ex){Say(ex.Message);}};buttons.Add(b);p.Controls.Add(b);}
        private void RoundButton(Button b){if(b.Width<12||b.Height<12)return;using(var path=new System.Drawing.Drawing2D.GraphicsPath()){int d=10,w=b.Width,h=b.Height;path.AddArc(0,0,d,d,180,90);path.AddArc(w-d,0,d,d,270,90);path.AddArc(w-d,h-d,d,d,0,90);path.AddArc(0,h-d,d,d,90,90);path.CloseFigure();var old=b.Region;b.Region=new System.Drawing.Region(path);if(old!=null)old.Dispose();}}
        internal void Start(){if(!started){started=true;A.Idle+=Idle;} if(!busy&&!projectMode&&bound!=Cad.Active)Queue(()=>LoadCurrent(true));}
        internal void Shutdown(){if(started)A.Idle-=Idle;pending=null;publishPending=null;publishDoc=null;started=false;}
        internal void DocumentClosing(Document d){if(bound==d)bound=null;if(queuedDoc==d){pending=null;queuedDoc=null;SetBusy(false);Say("DWG đã đóng; hủy thao tác chờ.");} if(publishDoc==d)CancelPublish("DWG đã đóng; hủy xuất PDF.");}
        private void SetBusy(bool value){busy=value;foreach(var b in buttons)b.Enabled=!value;grid.Enabled=!value;filter.Enabled=!value;warning.Enabled=!value;}
        private void Say(string message){status.Text=message;}
        private void Queue(Action action){if(busy)return;var d=Cad.Active;if(d==null){Say("Mở DWG trước.");return;}if(!d.Editor.IsQuiescent){Say("Kết thúc lệnh CAD đang chạy trước.");return;} queuedDoc=d;queuedPath=Cad.DocPath(d);pending=action;SetBusy(true);Say("Đang xử lý…");}
        private void Idle(object sender,EventArgs e){if(!started||IsDisposed)return; if(publishPending!=null){if(publishDoc!=Cad.Active||!Core.Cmp.Equals(publishPath,Cad.DocPath(publishDoc))||DateTime.UtcNow>publishDeadline)CancelPublish("DWG đã đổi hoặc lệnh xuất không khởi chạy; hãy thử lại.");return;} if(pending!=null){var action=pending;var doc=queuedDoc;pending=null;queuedDoc=null;try{if(doc!=Cad.Active||!Core.Cmp.Equals(queuedPath,Cad.DocPath(doc))||!doc.Editor.IsQuiescent)throw new InvalidOperationException("DWG hoặc trạng thái lệnh đã đổi; thao tác đã hủy.");action();}catch(System.Exception ex){Say(ex.Message);}finally{SetBusy(false);}return;} if(Visible&&!busy&&!projectMode&&Cad.Active!=null&&(bound!=Cad.Active||!Core.Cmp.Equals(contextPath,Cad.DocPath(Cad.Active)))&&Cad.Active.Editor.IsQuiescent)Queue(()=>LoadCurrent(true));}
        private void WithActive(Action<Document> a){var d=Cad.Active;if(d==null)throw new InvalidOperationException("Không có DWG.");using(d.LockDocument())a(d);}
        private void LoadCurrent(bool reset){WithActive(d=>{var fresh=Cad.Scan(d.Database,Cad.DocPath(d),countViewports);var next=reset||bound!=d?fresh:Core.Merge(rows,fresh);rows.Clear();rows.AddRange(next);bound=d;contextPath=Cad.DocPath(d);projectMode=false;});Render();Say("DWG hiện tại – "+contextPath);}
        private void AddFiles(){using(var f=new OpenFileDialog {Filter="AutoCAD DWG|*.dwg",Multiselect=true}){if(f.ShowDialog()!=DialogResult.OK)return;var paths=f.FileNames;Queue(()=>{var next=new List<Sheet>(rows);foreach(var p in paths){var fresh=ReadFile(p);var known=new HashSet<string>(next.Select(x=>x.Key),Core.Cmp);next.AddRange(fresh.Where(x=>known.Add(x.Key)));}rows.Clear();rows.AddRange(next);projectMode=true;Render();Say("Đã thêm DWG vào hồ sơ.");});}}
        private List<Sheet> ReadFile(string p){var d=Cad.FindOpen(p);if(d!=null){using(d.LockDocument())return Cad.Scan(d.Database,p,countViewports);}return Cad.ScanFile(p,countViewports);}
        private void RefreshAll(){if(!projectMode){LoadCurrent(false);return;} var fresh=new List<Sheet>();foreach(var p in rows.Select(x=>x.Path).Distinct(Core.Cmp))fresh.AddRange(ReadFile(p));var keys=new HashSet<string>(rows.Select(x=>x.Key),Core.Cmp);var next=Core.Merge(rows,fresh.Where(x=>keys.Contains(x.Key)).ToList());rows.Clear();rows.AddRange(next);Render();Say("Đã làm mới. Cảnh báo chỉ kiểm tra metadata, chưa xác nhận PC3/CTB tồn tại.");}
        private IEnumerable<Sheet> VisibleRows(){var q=filter.Text.Trim();return rows.Where(x=>(!warning.Checked||x.Warning!="Cần xác minh khi in")&&(q.Length==0||string.Join(" ",new[]{x.Name,x.Path,x.Media,x.Device,x.Style}).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0));}
        private Sheet Selected()=>grid.CurrentRow==null?null:grid.CurrentRow.Tag as Sheet;
        private void Render(){if(rendering)return;var selected=Selected();rendering=true;try{grid.Rows.Clear();var indices=new Dictionary<Sheet,int>();for(int i=0;i<rows.Count;i++)indices[rows[i]]=i+1;foreach(var s in VisibleRows()){int j=grid.Rows.Add(s.Checked,indices[s],s.Name,Path.GetFileName(s.Path),s.Vp<0?"?":s.Vp.ToString(),s.Media,s.Device,s.Style,s.Rotation,s.Warning);grid.Rows[j].Tag=s;grid.Rows[j].Cells[3].ToolTipText=s.Path;if(selected!=null&&Core.Cmp.Equals(s.Key,selected.Key))grid.CurrentCell=grid.Rows[j].Cells[1];}}finally{rendering=false;}UpdateSummary();}
        private void UpdateSummary(){summary.Text="Layout: "+rows.Count+" | Đã chọn: "+rows.Count(x=>x.Checked)+" | Đang hiện: "+grid.Rows.Count+" | DWG: "+rows.Select(x=>x.Path).Distinct(Core.Cmp).Count();}
        private void SelectVisible(bool value){foreach(var s in VisibleRows())s.Checked=value;Render();}
        private void Move(int delta){var s=Selected();if(s==null)return;int i=rows.IndexOf(s),j=i+delta;if(j<0||j>=rows.Count)return;rows.RemoveAt(i);rows.Insert(j,s);Render();}
        private void RemoveSelected(){var s=Selected();if(s!=null){rows.Remove(s);projectMode=true;Render();Say("Chỉ loại khỏi danh sách; không xóa Layout.");}}
        private void OpenSelected(){var s=Selected();if(s==null)return;Queue(()=>{var d=Cad.FindOpen(s.Path);if(d==null||d!=Cad.Active)throw new InvalidOperationException("Mở DWG và chuyển sang DWG đó trước: "+s.Path);WithActive(x=>{Cad.EnsurePaperSafe();Cad.OpenSheet(x,s);});Say("Đã mở "+s.Name);});}
        private void Optimize(int value)=>Queue(()=>Say(Cad.Optimize(value)));
        private void Display(bool restore){if(MessageBox.Show("Chỉ thay đổi hiển thị plot styles trong DWG đang mở; không đổi CTB. Khôi phục trước khi đóng CAD nếu cần.","HNL Tool",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;Queue(()=>WithActive(d=>Say("Layout đã cập nhật: "+Cad.SetDisplay(d,restore))));}
        private List<Sheet> Selection(){var selected=rows.Where(x=>x.Checked).ToList();if(selected.Count==0)throw new InvalidOperationException("Chọn ít nhất một Layout.");var visible=new HashSet<Sheet>(VisibleRows());int hidden=selected.Count(x=>!visible.Contains(x));if(hidden>0&&MessageBox.Show("Có "+hidden+" Layout đã chọn đang bị ẩn bởi bộ lọc. Tiếp tục với tất cả?","HNL Tool",MessageBoxButtons.YesNo)!=DialogResult.Yes)return null;return selected;}
        private void Export(bool split){var sel=Selection();if(sel==null)return;using(var f=new FolderBrowserDialog {Description="Chọn thư mục PDF; HNL tạo thư mục job mới"}){if(f.ShowDialog()!=DialogResult.OK)return;var dest=f.SelectedPath;if(MessageBox.Show("Xuất "+sel.Count+" Layout? Phải lưu DWG trước; kiểm tra PDF và log sau khi xuất.","HNL Tool",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;QueuePublish(()=>Say(Cad.Publish(sel,dest,split)));}}
        // PublishExecute is dispatched into a regular document command, not a palette Idle callback.
        private void QueuePublish(Action action){
            if(busy)return; var d=Cad.Active;
            if(d==null||!d.Editor.IsQuiescent){Say("Kết thúc lệnh CAD trước khi xuất.");return;}
            publishDoc=d; publishPath=Cad.DocPath(d); publishPending=action; publishDeadline=DateTime.UtcNow.AddSeconds(30);publishTicket=Guid.NewGuid().ToString("N");
            SetBusy(true); Say("Đang chuyển sang lệnh xuất PDF…");
            try{d.SendStringToExecute("HNL_LTO_PUBLISH_INTERNAL "+publishTicket+"\n",true,false,false);}
            catch{CancelPublish("Không khởi chạy được lệnh xuất PDF.");throw;}
        }
        private void CancelPublish(string message){publishPending=null;publishDoc=null;publishPath=null;publishTicket=null;SetBusy(false);Say(message);}
        internal void RunPublish(){
            var current=Cad.Active;if(current==null)return;
            var result=current.Editor.GetString(new Autodesk.AutoCAD.EditorInput.PromptStringOptions("\nHNL Tool - Mã tác vụ nội bộ: "){AllowSpaces=false});
            if(result.Status!=Autodesk.AutoCAD.EditorInput.PromptStatus.OK)return;
            if(publishPending==null||!string.Equals(result.StringResult,publishTicket,StringComparison.Ordinal))return;
            var action=publishPending; var doc=publishDoc; var path=publishPath;
            publishPending=null;publishDoc=null;publishPath=null;publishTicket=null;
            try{if(doc!=Cad.Active||!Core.Cmp.Equals(path,Cad.DocPath(doc))||DateTime.UtcNow>publishDeadline)throw new InvalidOperationException("Yêu cầu xuất PDF đã hết hạn hoặc DWG đã đổi."); action();}
            catch(System.Exception ex){Say(ex.Message);}finally{SetBusy(false);}
        }
        private void Save(){if(rows.Count==0)throw new InvalidOperationException("Hồ sơ trống.");if(rows.Any(x=>!Cad.IsSavedPath(x.Path)))throw new InvalidOperationException("Lưu DWG trước.");using(var f=new SaveFileDialog {Filter="HNL Project|*.hnlsheets",DefaultExt="hnlsheets",AddExtension=true}){if(f.ShowDialog()!=DialogResult.OK)return;Core.SaveProject(f.FileName,rows);Say("Đã lưu hồ sơ.");}}
        private void Load(){using(var f=new OpenFileDialog {Filter="HNL Project|*.hnlsheets"}){if(f.ShowDialog()!=DialogResult.OK)return;var saved=Core.ReadProject(f.FileName);Queue(()=>{var fresh=new Dictionary<string,Sheet>(Core.Cmp);foreach(var p in saved.Select(x=>x.Path).Distinct(Core.Cmp))foreach(var x in ReadFile(p))fresh.Add(x.Key,x);var next=new List<Sheet>();foreach(var x in saved){if(!fresh.TryGetValue(x.Key,out var n))throw new InvalidOperationException("Không tìm thấy sheet: "+x.Name);n.Checked=x.Checked;next.Add(n);}rows.Clear();rows.AddRange(next);projectMode=true;Render();Say("Đã mở hồ sơ.");});}}
        private void SaveDsd(){var sel=Selection();if(sel==null)return;using(var f=new SaveFileDialog {Filter="AutoCAD DSD|*.dsd",DefaultExt="dsd",AddExtension=true}){if(f.ShowDialog()!=DialogResult.OK)return;var file=f.FileName;Queue(()=>{var batch=Cad.Validate(sel);if(File.Exists(file))throw new IOException("DSD đã tồn tại; chọn tên khác.");var target=Path.ChangeExtension(file,".pdf");if(File.Exists(target))throw new IOException("PDF đích đã tồn tại; chọn tên khác.");Cad.WriteDsd(batch,target,file,Path.ChangeExtension(file,".log"));Say("Đã ghi DSD. Kiểm tra trong Publish gốc trước khi in.");});}}
    }
}
