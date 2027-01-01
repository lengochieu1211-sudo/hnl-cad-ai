using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using Registry = Microsoft.Win32.Registry;
using FlowDirection = System.Windows.Forms.FlowDirection;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Panel = System.Windows.Forms.Panel;
#if !HNL_LAYOUT_UI_SMOKE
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
#endif
namespace HnlLayout {
#if !HNL_LAYOUT_UI_SMOKE
    public sealed class Entry : IExtensionApplication {
        private static PaletteSet palette;
        private static PanelView view;
        public void Initialize() { A.DocumentManager.DocumentToBeDestroyed += Destroy; }
        public void Terminate() { A.DocumentManager.DocumentToBeDestroyed -= Destroy; if(view!=null) view.Shutdown(); }
        private static void Destroy(object sender, DocumentCollectionEventArgs e) { Cad.Forget(e.Document.Database); if(view!=null) view.DocumentClosing(e.Document); }
        // Internal dispatch only: no user-facing command or command history entry.
        [CommandMethod("HNL_LTO_PUBLISH_INTERNAL", CommandFlags.NoHistory | CommandFlags.NoActionRecording)]
        public void PublishInternal() { if(view!=null) view.RunPublish(); }
        internal static bool BeginLegacy(Document d,string command,string token)=>view!=null&&view.BeginLegacy(d,command,token);
        internal static void EndLegacy(Document d,string command,string result){if(view!=null)view.EndLegacy(d,command,result);}
        internal static UiAppearance ActiveAppearance=>view==null?throw new InvalidOperationException("Mở LTO trước."):view.AppearanceForDialogs;
        [CommandMethod("LMP")] public void ShowAlias() { Show(); }
        [CommandMethod("LTO")] public void Show() {
            if(palette==null) {
                view=new PanelView();
                palette=new PaletteSet("HNL Tool – Layout & PDF Manager",new Guid("053f97c6-ff3c-4b19-99d3-11950ebae90e"));
                palette.Style=PaletteSetStyles.ShowAutoHideButton|PaletteSetStyles.ShowCloseButton|PaletteSetStyles.ShowPropertiesMenu;
                palette.DockEnabled=DockSides.Left|DockSides.Right;
                palette.MinimumSize=new Size(390,480); palette.Size=new Size(620,760);
                palette.Add("Quản lý hồ sơ",view);
            }
            try{view.SetHostDark(Convert.ToInt32(A.GetSystemVariable("COLORTHEME"))==0);}catch(System.Exception){}
            palette.Visible=true; view.Start();
        }
    }
    internal sealed class PanelView : LayoutSurface {
        private readonly List<Sheet> rows=new List<Sheet>();
        private readonly HashSet<string> excluded=new HashSet<string>(Core.Cmp);
        private bool rendering,busy,started,projectMode;
        private Document bound, queuedDoc;
        private Action pending, publishPending;
        private Document publishDoc;
        private string publishPath, queuedPath, publishTicket;
        private string[] lastPublished;
        private Document lastPublishedDoc;
        private string lastPublishedPath;
        private DateTime publishDeadline;
        private readonly LegacyCommandGate legacyGate=new LegacyCommandGate();
        private Document legacyRefreshDoc;
        private string legacyResult;
        private string contextPath="";
        private bool countViewports;
        internal PanelView() : base(true) {
            ActionRequested+=DispatchAction;
            filter.TextChanged+=(s,e)=>Render();warning.CheckedChanged+=(s,e)=>Render();grid.CurrentCellDirtyStateChanged+=(s,e)=>{if(grid.IsCurrentCellDirty&&grid.CurrentCell!=null&&grid.CurrentCell.ColumnIndex==0)grid.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            grid.CellValueChanged+=(s,e)=>{if(!rendering&&e.RowIndex>=0&&e.ColumnIndex==0){var r=grid.Rows[e.RowIndex];var sh=r.Tag as Sheet;if(sh!=null){sh.Checked=Convert.ToBoolean(r.Cells[0].Value);UpdateSummary();}}};
            grid.CellDoubleClick+=(s,e)=>{if(e.RowIndex>=0&&e.ColumnIndex>0&&!busy)OpenSelected();};
        }
        private void DispatchAction(string key) {
            if(busy)return;
            try {
                switch(key) {
                    case "current": Queue(()=>LoadCurrent(true)); break;
                    case "add": AddFiles(); break;
                    case "refresh": Queue(RefreshAll); break;
                    case "count": Queue(()=>{countViewports=true;try{RefreshAll();}finally{countViewports=false;}}); break;
                    case "open": OpenSelected(); break;
                    case "model": Queue(()=>WithActive(d=>{Cad.EnsurePaperSafe();LayoutManager.Current.CurrentLayout="Model";})); break;
                    case "all": foreach(var s in rows)s.Checked=true;Render();break;
                    case "visibleYes": SelectVisible(true);break;
                    case "visibleNo": SelectVisible(false);break;
                    case "none": foreach(var s in rows)s.Checked=false;Render();break;
                    case "up": Move(-1);break;
                    case "down": Move(1);break;
                    case "order": var sorted=rows.GroupBy(s=>s.Path,Core.Cmp).SelectMany(g=>g.OrderBy(s=>s.Tab)).ToList();rows.Clear();rows.AddRange(sorted);Render();break;
                    case "remove": RemoveSelected();break;
                    case "hideSheets": ChangeHidden(true);break;
                    case "restoreSheets": ChangeHidden(false);break;
                    case "balanced": Optimize(1);break;
                    case "fast": Optimize(2);break;
                    case "lowRam": Optimize(0);break;
                    case "display": Display(false);break;
                    case "restore": Queue(()=>{var message=Cad.RestoreProfile();WithActive(d=>message+=" | Nét in: "+Cad.SetDisplay(d,true));Say(message); });break;
                    case "benchmark": if(MessageBox.Show("Đo hai lượt chuyển tất cả Layout của DWG hiện tại; có thể lâu. Tiếp tục?","HNL Tool",MessageBoxButtons.YesNo)==DialogResult.Yes)Queue(()=>WithActive(d=>Say(Cad.Benchmark(d))));break;
                    case "audit": Queue(()=>{RefreshAll();Cad.CheckDevices(rows);Render();Say("Đã đối chiếu PC3/CTB và tên khổ giấy; chưa nghiệm thu bản in.");});break;
                    case "merge": Export(false);break;
                    case "split": Export(true);break;
                    case "save": Save();break;
                    case "load": Load();break;
                    case "dsd": SaveDsd();break;
                    case "publish": Queue(()=>Cad.Active.SendStringToExecute("_.PUBLISH\n",true,false,false));break;
                    case "pdfManager": OpenPdfManager();break;
                    case "legacyRnl": QueueLegacy("HNL_LMP_RNL\n");break;
                    case "legacyTkl": QueueLegacy("HNL_LMP_TKL\n");break;
                    case "legacyClm": QueueLegacy("HNL_LMP_CLM\n");break;
                    case "legacySap": QueueLegacy("HNL_LMP_SAP\n");break;
                    case "legacyPsl": QueueLegacy("HNL_LMP_PSL\n");break;
                    case "legacyApt": QueueLegacy("HNL_LMP_APT\n");break;
                    case "legacyCreateVp": QueueLegacy("HNL_LMP_TAOKHUNG\n");break;
                    case "legacyCaptureVp": QueueLegacy("HNL_LMP_CVP1\n");break;
                    case "legacyApplyVp": QueueLegacy("HNL_LMP_CVP2\n");break;
                    case "legacyMs2ps": QueueLegacy("HNL_LMP_MS2PS\n");break;
                    case "legacyDmbv": QueueLegacy("HNL_LMP_DMBV\n");break;
                    case "legacyDmbvCsv": QueueLegacy("HNL_LMP_DMBVCSV\n");break;
                    case "legacyClmCheck": QueueLegacy("HNL_LMP_CLMCHECK\n");break;
                    case "legacyTcdCheck": QueueLegacy("HNL_LMP_TCDCHECK\n");break;
                    case "splitDwg": QueueLegacy("HNL_LMP_SPLITDWG\n");break;
                    case "suspendVp": QueueLegacy("HNL_LMP_SUSPENDVP\n");break;
                    case "restoreVp": QueueLegacy("HNL_LMP_RESTOREVP\n");break;
                    case "layerCreate": QueueLegacy("HNL_LMP_TLE2\n");break;
                    case "layerColor": QueueLegacy("HNL_LMP_DM2\n");break;
                    case "layerByLayer": QueueLegacy("HNL_LMP_RDM2\n");break;
                    case "layerFind": QueueLegacy("HNL_LMP_FDM2\n");break;
                    case "fieldAudit": QueueLegacy("HNL_LMP_CFM2\n");break;
                    case "fieldSources": QueueLegacy("HNL_LMP_BAS2\n");break;
                    case "fieldMissing": QueueLegacy("HNL_LMP_CFL2\n");break;
                    case "fieldSum": QueueLegacy("HNL_LMP_AFLF2\n");break;
                    case "blockStats": QueueLegacy("HNL_LMP_ATK2\n");break;
                    case "blockMatch": QueueLegacy("HNL_LMP_BFM2\n");break;
                    case "blockCopy": QueueLegacy("HNL_LMP_APA2\n");break;
                    case "textFind": QueueLegacy("HNL_LMP_FRMFIND\n");break;
                    case "textReplace": QueueLegacy("HNL_LMP_FRM2\n");break;
                    case "textStyle": QueueLegacy("HNL_LMP_CTS2\n");break;
                    case "sheetSetPlan": OpenSheetSetPlan();break;
                    case "sheetSetProbe": MessageBox.Show(this,SheetSetNativeProbe.Inspect(),"Kiểm tra SSO cài đặt",MessageBoxButtons.OK,MessageBoxIcon.Information);break;
                    default: throw new InvalidOperationException("Công cụ không hợp lệ.");
                }
            }catch(System.Exception ex){Say(ex.Message);}
        }
        internal void Start(){if(!started){started=true;A.Idle+=Idle;} if(!busy&&!projectMode&&bound!=Cad.Active)Queue(()=>LoadCurrent(true));}
        internal void Shutdown(){if(started)A.Idle-=Idle;pending=null;publishPending=null;publishDoc=null;legacyGate.Clear();legacyRefreshDoc=null;started=false;}
        internal void DocumentClosing(Document d){if(lastPublishedDoc==d)ClearPdfHandoff();if(bound==d)bound=null;if(queuedDoc==d){pending=null;queuedDoc=null;SetBusy(false);Say("DWG đã đóng; hủy thao tác chờ.");} if(publishDoc==d)CancelPublish("DWG đã đóng; hủy xuất PDF.");if(legacyGate.IsFor(d))CancelLegacy("DWG đã đóng; hủy thao tác Layout.");if(legacyRefreshDoc==d)legacyRefreshDoc=null;}
        private void SetBusy(bool value){busy=value;foreach(var b in buttons)b.Enabled=!value;grid.Enabled=!value;filter.Enabled=!value;warning.Enabled=!value;}
        private void Say(string message){ShowStatus(message);}
        private void ClearPdfHandoff(){lastPublished=null;lastPublishedDoc=null;lastPublishedPath=null;}
        private void OpenPdfManager(){
            var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"HNL Tool","PDF Manager TEST","HNL-PDF-Manager.exe");
            if(!File.Exists(path)){Say("Chưa cài HNL PDF Manager TEST. Cài bộ companion riêng trước.");return;}
            string args="";
            if(lastPublished!=null&&ReferenceEquals(lastPublishedDoc,Cad.Active)&&Core.Cmp.Equals(lastPublishedPath,Cad.DocPath(lastPublishedDoc))){
                var choice=MessageBox.Show(this,"Nhập "+lastPublished.Length+" PDF đã xuất hoàn tất vào PDF Manager?\nChọn Không để mở phiên trống.","HNL Tool",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button1);
                if(choice==DialogResult.Cancel)return;
                if(choice==DialogResult.Yes)args=Core.PdfManagerArguments(lastPublished);
            }
            using(var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{FileName=path,Arguments=args,UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)})){
                if(process==null)throw new InvalidOperationException("Không mở được HNL PDF Manager.");
            }
            Say("Đã mở HNL PDF Manager.");
        }
        private void OpenSheetSetPlan(){
            using(var dst=new OpenFileDialog{Filter="Sheet Set (*.dst)|*.dst",CheckFileExists=true})
            using(var csv=new OpenFileDialog{Filter="Danh sách sheet UTF-8 (*.csv)|*.csv",CheckFileExists=true,Title="Chọn CSV: Id,Subset,Number,Title,DWG,Layout,Custom:tên"}){
                if(dst.ShowDialog(this)!=DialogResult.OK||csv.ShowDialog(this)!=DialogResult.OK)return;
                var plan=SheetSetPlan.Read(dst.FileName,csv.FileName);
                using(var form=new SheetSetPlanDialog(plan,AppearanceForDialogs))form.ShowDialog(this);
            }
        }
        private void Queue(Action action){if(busy)return;var d=Cad.Active;if(d==null){Say("Mở DWG trước.");return;}if(!d.Editor.IsQuiescent){Say("Kết thúc lệnh CAD đang chạy trước.");return;} queuedDoc=d;queuedPath=Cad.DocPath(d);pending=action;SetBusy(true);Say("Đang xử lý…");}
        private void Idle(object sender,EventArgs e){if(!started||IsDisposed)return; if(legacyGate.Pending){var d=Cad.Active;if(legacyGate.Expired(d,Cad.DocPath(d),DateTime.UtcNow))CancelLegacy("DWG đã đổi hoặc tác vụ không khởi chạy; hãy thử lại.");return;} if(legacyRefreshDoc!=null&&!busy){var d=legacyRefreshDoc;var result=legacyResult;if(d!=Cad.Active){legacyRefreshDoc=null;Say(result+" Hãy làm mới danh sách của DWG khi cần.");}else if(d.Editor.IsQuiescent){legacyRefreshDoc=null;Queue(()=>RefreshLegacy(d,result));return;}} if(publishPending!=null){if(publishDoc!=Cad.Active||!Core.Cmp.Equals(publishPath,Cad.DocPath(publishDoc))||DateTime.UtcNow>publishDeadline)CancelPublish("DWG đã đổi hoặc lệnh xuất không khởi chạy; hãy thử lại.");return;} if(pending!=null){var action=pending;var doc=queuedDoc;pending=null;queuedDoc=null;try{if(doc!=Cad.Active||!Core.Cmp.Equals(queuedPath,Cad.DocPath(doc))||!doc.Editor.IsQuiescent)throw new InvalidOperationException("DWG hoặc trạng thái lệnh đã đổi; thao tác đã hủy.");action();}catch(System.Exception ex){Say(ex.Message);}finally{if(!legacyGate.Pending)SetBusy(false);}return;} if(Visible&&!busy&&!projectMode&&Cad.Active!=null&&(bound!=Cad.Active||!Core.Cmp.Equals(contextPath,Cad.DocPath(Cad.Active)))&&Cad.Active.Editor.IsQuiescent)Queue(()=>LoadCurrent(true));}
        private void QueueLegacy(string commandLine){
            Queue(()=>{var d=Cad.Active;var command=commandLine.Trim();string token=legacyGate.Arm(d,Cad.DocPath(d),command,DateTime.UtcNow);
                try{d.SendStringToExecute(command+" "+token+"\n",true,false,false);Say("Đang chuyển sang thao tác Layout…");}
                catch{legacyGate.Clear();throw;}
            });
        }
        private void CancelLegacy(string result){legacyGate.Clear();SetBusy(false);Say(result);}
        internal bool BeginLegacy(Document d,string command,string token)=>legacyGate.TryStart(d,Cad.DocPath(d),command,token,DateTime.UtcNow);
        internal void EndLegacy(Document d,string command,string result){
            if(!legacyGate.Complete(d,command))return;
            legacyRefreshDoc=d;legacyResult=result;SetBusy(false);Say(result+" Đang chờ làm mới danh sách.");
        }
        private void RefreshLegacy(Document d,string result){
            if(!projectMode){LoadCurrent(false);Say(result+" Đã làm mới danh sách; "+rows.Count(x=>x.Missing)+" Layout cần đối chiếu.");return;}
            string path=Cad.DocPath(d);if(!rows.Any(s=>Core.Cmp.Equals(s.Path,path))){Say(result+" Hồ sơ không chứa DWG này.");return;}
            WithActive(active=>{if(active!=d)throw new InvalidOperationException("DWG đã đổi; làm mới thủ công.");
                var fresh=rows.Where(s=>!Core.Cmp.Equals(s.Path,path)).Concat(Cad.Scan(d.Database,path,countViewports).Where(s=>!excluded.Contains(s.Key))).ToList();
                var next=Core.Merge(rows,fresh);rows.Clear();rows.AddRange(next);
            });Render();Say(result+" Đã làm mới DWG hiện tại; "+rows.Count(x=>x.Missing)+" Layout cần đối chiếu.");
        }
        private void WithActive(Action<Document> a){var d=Cad.Active;if(d==null)throw new InvalidOperationException("Không có DWG.");using(d.LockDocument())a(d);}
        private void LoadCurrent(bool reset){WithActive(d=>{var fresh=Cad.Scan(d.Database,Cad.DocPath(d),countViewports);ApplyHiddenPrefs(fresh);if(reset||bound!=d)excluded.Clear(); var next=reset||bound!=d?fresh:Core.Merge(rows,fresh);rows.Clear();rows.AddRange(next);bound=d;contextPath=Cad.DocPath(d);projectMode=false;});Render();Say("DWG hiện tại – "+contextPath);}
        private void AddFiles(){using(var f=new OpenFileDialog {Filter="AutoCAD DWG|*.dwg",Multiselect=true}){if(f.ShowDialog()!=DialogResult.OK)return;var paths=f.FileNames;Queue(()=>{var next=new List<Sheet>(rows);foreach(var p in paths){var fresh=ReadFile(p);foreach(var s in fresh)excluded.Remove(s.Key);var known=new HashSet<string>(next.Select(x=>x.Key),Core.Cmp);next.AddRange(fresh.Where(x=>known.Add(x.Key)));}rows.Clear();rows.AddRange(next);projectMode=true;Render();Say("Đã thêm DWG vào hồ sơ.");});}}
        private List<Sheet> ReadFile(string p){var d=Cad.FindOpen(p);List<Sheet> result;if(d!=null){using(d.LockDocument())result=Cad.Scan(d.Database,p,countViewports);}else result=Cad.ScanFile(p,countViewports);ApplyHiddenPrefs(result);return result;}
        private void RefreshAll(){if(!projectMode){LoadCurrent(false);return;} var fresh=new List<Sheet>();foreach(var p in rows.Select(x=>x.Path).Distinct(Core.Cmp))fresh.AddRange(ReadFile(p));var next=Core.Merge(rows,fresh.Where(x=>!excluded.Contains(x.Key)).ToList());rows.Clear();rows.AddRange(next);Render();Say("Đã làm mới; "+rows.Count(x=>x.Missing)+" Layout cần đối chiếu. Layout mới chưa được chọn.");}
        private IEnumerable<Sheet> VisibleRows(){var q=filter.Text.Trim();return rows.Where(x=>!x.Hidden||x.Missing||x.Legacy).Where(x=>(!warning.Checked||x.Warning!="Cần xác minh khi in")&&(q.Length==0||string.Join(" ",new[]{x.Name,x.Path,x.Media,x.Device,x.Style}).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0));}
        private Sheet Selected()=>grid.CurrentRow==null?null:grid.CurrentRow.Tag as Sheet;
        private void Render(){if(rendering)return;var selected=Selected();rendering=true;try{grid.Rows.Clear();var indices=new Dictionary<Sheet,int>();for(int i=0;i<rows.Count;i++)indices[rows[i]]=i+1;foreach(var s in VisibleRows()){int j=grid.Rows.Add(s.Checked,indices[s],s.Name,Path.GetFileName(s.Path),s.Vp<0?"?":s.Vp.ToString(),s.Media,s.Device,s.Style,s.Rotation,s.Warning);grid.Rows[j].Tag=s;grid.Rows[j].Cells[3].ToolTipText=s.Path;if(selected!=null&&Core.Cmp.Equals(s.Key,selected.Key))grid.CurrentCell=grid.Rows[j].Cells[1];}}finally{rendering=false;}UpdateSummary();}
        private void UpdateSummary(){summary.Text="Layout: "+rows.Count+" | Ẩn: "+rows.Count(x=>x.Hidden)+" | Đã chọn: "+rows.Count(x=>x.Checked)+" | Đang hiện: "+grid.Rows.Count+" | DWG: "+rows.Select(x=>x.Path).Distinct(Core.Cmp).Count();}
        private void SelectVisible(bool value){foreach(var s in VisibleRows())s.Checked=value;Render();}
        private void Move(int delta){var s=Selected();if(s==null)return;var visible=VisibleRows().ToList();int i=visible.IndexOf(s),j=i+delta;if(i<0||j<0||j>=visible.Count)return;int from=rows.IndexOf(s),to=rows.IndexOf(visible[j]);rows.RemoveAt(from);rows.Insert(to,s);Render();}
        private void RemoveSelected(){var s=Selected();if(s!=null){rows.Remove(s);excluded.Add(s.Key);projectMode=true;Render();Say("Chỉ loại khỏi danh sách; không xóa Layout.");}}
        private void OpenSelected(){var s=Selected();if(s==null)return;if(s.Missing||s.Legacy){Say("Layout mất hoặc cần đối chiếu trước khi mở.");return;}Queue(()=>{var d=Cad.FindOpen(s.Path);if(d==null||d!=Cad.Active)throw new InvalidOperationException("Mở DWG và chuyển sang DWG đó trước: "+s.Path);WithActive(x=>{Cad.EnsurePaperSafe();Cad.OpenSheet(x,s);});Say("Đã mở "+s.Name);});}
        private void Optimize(int value)=>Queue(()=>Say(Cad.Optimize(value)));
        private void Display(bool restore){if(MessageBox.Show("Chỉ thay đổi hiển thị plot styles trong DWG đang mở; không đổi CTB. Khôi phục trước khi đóng CAD nếu cần.","HNL Tool",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;Queue(()=>WithActive(d=>Say("Layout đã cập nhật: "+Cad.SetDisplay(d,restore))));}
        private List<Sheet> Selection(){
            var selected=rows.Where(x=>x.Checked).ToList();if(selected.Count==0)throw new InvalidOperationException("Chọn ít nhất một Layout.");
            var visible=new HashSet<Sheet>(VisibleRows());int hidden=selected.Count(x=>x.Hidden),filtered=selected.Count(x=>!visible.Contains(x)&&!x.Hidden);
            if(hidden+filtered>0){
                var choice=MessageBox.Show("Có "+hidden+" Layout ẩn riêng và "+filtered+" Layout bị bộ lọc che trong nhóm đã chọn.\nCó: xuất tất cả đã chọn.\nKhông: chỉ xuất Layout đang hiện.\nHủy: quay lại.","Phạm vi xuất",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
                if(choice==DialogResult.Cancel)return null;
                if(choice==DialogResult.No)selected=selected.Where(x=>visible.Contains(x)).ToList();
            }
            if(selected.Count==0)throw new InvalidOperationException("Không có Layout đang hiện được chọn.");
            if(selected.Any(x=>x.Missing||x.Legacy))throw new InvalidOperationException("Có Layout đã chọn chưa xác minh. Bỏ chọn hoặc đối chiếu trước khi xuất.");return selected;
        }
        private static string HiddenRegistryPath(string group)=>@"Software\HNL Tool\LayoutManager\HiddenLayouts"+"\\"+group;
        private static HashSet<string> ReadHiddenPrefs(string group){
            using(var key=Registry.CurrentUser.OpenSubKey(HiddenRegistryPath(group)))return Core.HiddenHandles(key==null?null:key.GetValue("Handles")as string[]);
        }
        private static void ApplyHiddenPrefs(IEnumerable<Sheet> items){
            foreach(var g in items.Where(s=>Core.HiddenGroupKey(s)!=null).GroupBy(Core.HiddenGroupKey,Core.Cmp)){
                try{var saved=ReadHiddenPrefs(g.Key);foreach(var row in g)row.Hidden=saved.Contains(row.Handle);}catch(System.Exception ex){foreach(var row in g)row.Hidden=false;var doc=Cad.Active;if(doc!=null)doc.Editor.WriteMessage("\nKhông đọc được thiết lập ẩn Layout: "+ex.Message);}
            }
        }
        private void ChangeHidden(bool hide){
            var choices=(hide?VisibleRows().Where(s=>!s.Missing&&!s.Legacy):rows.Where(s=>s.Hidden&&!s.Missing&&!s.Legacy))
                .Where(s=>Core.HiddenGroupKey(s)!=null&&Cad.IsSavedPath(s.Path)).ToList();
            if(choices.Count==0){Say(hide?"Không có Layout đã lưu đang hiện.":"Không có Layout ẩn đã xác minh.");return;}
            var picked=new List<Sheet>();var current=Selected();
            using(var f=UiKit.HiddenLayoutForm(hide,choices.Select(row=>row.Name+" · "+Path.GetFileName(row.Path)).ToArray(),choices.Select(row=>hide&&ReferenceEquals(row,current)).ToArray(),AppearanceForDialogs)){
                var list=(CheckedListBox)f.Controls.Find("hiddenLayoutChecklist",true).Single();
                if(A.ShowModalDialog(f)!=DialogResult.OK)return;
                foreach(int i in list.CheckedIndices)picked.Add(choices[i]);
            }
            if(picked.Count==0)return;
            var failed=new List<string>();int changed=0;
            foreach(var g in picked.GroupBy(Core.HiddenGroupKey,Core.Cmp))try{
                var handles=ReadHiddenPrefs(g.Key);foreach(var row in g){if(hide)handles.Add(row.Handle);else handles.Remove(row.Handle);}
                if(handles.Count>10000)throw new InvalidOperationException("Danh sách ẩn vượt giới hạn.");
                using(var key=Registry.CurrentUser.CreateSubKey(HiddenRegistryPath(g.Key))){if(key==null)throw new IOException("Không mở được thiết lập ẩn.");key.SetValue("Handles",handles.OrderBy(h=>h,Core.Cmp).ToArray(),Microsoft.Win32.RegistryValueKind.MultiString);}
                foreach(var row in g){row.Hidden=hide;changed++;}
            }catch(System.Exception ex){failed.Add(Path.GetFileName(g.First().Path)+": "+ex.Message);}
            Render();Say((hide?"Đã ẩn ":"Đã hiện lại ")+changed+" Layout trong LMP."+((failed.Count==0)?"":" Chưa lưu: "+string.Join("; ",failed)));
        }
        private void Export(bool split){
            var sel=Selection();if(sel==null)return;
            QueuePublish(()=>{
                // The dialog and native device catalogue run in the one-shot document command context.
                using(var f=new PdfExportOptionsDialog(sel,split,Cad.PdfDevices(),Cad.PdfStyles(),Cad.PdfMedia,AppearanceForDialogs)){
                    if(A.ShowModalDialog(f)!=DialogResult.OK)return;
                    var options=f.Result;string dest=f.Destination;
                    if(options==null||string.IsNullOrWhiteSpace(dest))return;
                    ClearPdfHandoff();
                    var owner=Cad.Active;var ownerPath=Cad.DocPath(owner);string[] completed;
                    var message=Cad.Publish(sel,dest,options.Separate,options,out completed);
                    // Only a fully completed publish, including printer restoration,
                    // may be handed off. Canceled/failed batches leave no pending import.
                    if(completed!=null&&completed.Length>0){lastPublished=completed;lastPublishedDoc=owner;lastPublishedPath=ownerPath;}
                    Say(message);
                }
            });
        }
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
        private void Save(){if(rows.Count==0)throw new InvalidOperationException("Hồ sơ trống.");if(rows.Any(x=>!Cad.IsSavedPath(x.Path)))throw new InvalidOperationException("Lưu DWG trước.");using(var f=new SaveFileDialog {Filter="HNL Project|*.hnlsheets",DefaultExt="hnlsheets",AddExtension=true,OverwritePrompt=false,Title="Lưu hồ sơ thành bản mới"}){if(f.ShowDialog()!=DialogResult.OK)return;Core.SaveProject(f.FileName,rows);Say("Đã lưu hồ sơ.");}}
        private void Load(){using(var f=new OpenFileDialog {Filter="HNL Project|*.hnlsheets"}){if(f.ShowDialog()!=DialogResult.OK)return;var saved=Core.ReadProject(f.FileName);Queue(()=>{var fresh=new Dictionary<string,Sheet>(Core.Cmp);foreach(var p in saved.Select(x=>x.Path).Distinct(Core.Cmp))foreach(var x in ReadFile(p))fresh.Add(x.Key,x);var next=new List<Sheet>();foreach(var x in saved){if(!fresh.TryGetValue(x.Key,out var n)||(!x.Legacy&&!Core.SameIdentity(x,n))){x.Missing=true;next.Add(x);continue;}if(x.Legacy){n.Legacy=true;}n.Checked=x.Checked;n.Hidden=x.Hidden;next.Add(n);}if(next.Any(x=>x.Legacy)){if(MessageBox.Show("Hồ sơ cũ không lưu danh tính Layout. Xác nhận đã đối chiếu DWG và tên Layout hiện tại trước khi sử dụng danh sách?","HNL Tool",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;foreach(var n in next.Where(x=>!x.Missing))n.Legacy=false;}excluded.Clear();foreach(var n in fresh.Values)if(!next.Any(x=>Core.Cmp.Equals(x.Key,n.Key)))excluded.Add(n.Key);rows.Clear();rows.AddRange(next);projectMode=true;Render();Say("Đã mở hồ sơ; "+rows.Count(x=>x.Missing)+" Layout cần đối chiếu.");});}}
        private void SaveDsd(){var sel=Selection();if(sel==null)return;using(var f=new SaveFileDialog {Filter="AutoCAD DSD|*.dsd",DefaultExt="dsd",AddExtension=true}){if(f.ShowDialog()!=DialogResult.OK)return;var file=f.FileName;Queue(()=>{var batch=Cad.Validate(sel);if(File.Exists(file))throw new IOException("DSD đã tồn tại; chọn tên khác.");var target=Path.ChangeExtension(file,".pdf");if(File.Exists(target))throw new IOException("PDF đích đã tồn tại; chọn tên khác.");Cad.WriteDsd(batch,target,file,Path.ChangeExtension(file,".log"));Say("Đã ghi DSD. Kiểm tra trong Publish gốc trước khi in.");});}}
    }
#endif

    // Same native UI in fixture and AutoCAD. Only the caller supplies verified device/media catalogue.
    internal sealed class PdfExportOptionsDialog : UiDialogBase {
        private const string Keep="Theo Page Setup";
        private readonly List<Sheet> sheets;private readonly Func<string,string[]> mediaSource;
        private readonly UiOption device=new UiOption(),media=new UiOption(),style=new UiOption(),orientation=new UiOption(),order=new UiOption(),mode=new UiOption();
        private readonly TextBox name=new TextBox(),folder=new TextBox(),preview=new TextBox();
        private readonly CheckBox stop=new CheckBox();
        private readonly Label message=new Label();
        private readonly Button ok=new Button();
        private readonly UiTheme palette;private readonly UiAppearance look;private bool updating;private string mediaWarning="";
        private readonly HashSet<string> availableDevices,availableStyles;
        internal PdfOptions Result{get;private set;}internal string Destination{get;private set;}
        internal PdfExportOptionsDialog(List<Sheet> rows,bool split,string[] devices,string[] styles,Func<string,string[]> getMedia,UiAppearance appearance){
            sheets=rows.ToList();mediaSource=getMedia;look=appearance;palette=appearance.Theme;var theme=palette;
            availableDevices=new HashSet<string>(devices,Core.Cmp);availableStyles=new HashSet<string>(styles,Core.Cmp);
            Name="pdfExportOptions";Text="Xuất PDF nhanh · xem trước thiết lập";ClientSize=new Size(680,630);MinimumSize=new Size(420,480);StartPosition=FormStartPosition.CenterParent;MaximizeBox=false;MinimizeBox=false;
            Font=look.Font;BackColor=theme.Surface;ForeColor=theme.Ink;AutoScaleMode=AutoScaleMode.Dpi;
            var panel=new UiCardTable{Dock=DockStyle.Fill,Padding=new Padding(look.Pad),ColumnCount=2,RowCount=12,AutoScroll=true,BackColor=theme.Surface};
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,Math.Max(155,(int)(168*look.Scale))));panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute,look.HeaderHeight));
            for(int i=0;i<8;i++)panel.RowStyles.Add(new RowStyle(SizeType.Absolute,look.FieldHeight));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute,look.FieldHeight));panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,look.FooterHeight));
            var heading=UiKit.Heading(this,"Xuất PDF nhanh",look);panel.Controls.Add(heading,0,0);panel.SetColumnSpan(heading,2);
            AddRow(panel,1,"Chế độ",mode,"pdfMode",new[]{"Gộp tất cả Layout","Mỗi Layout một PDF"},split?1:0);
            AddRow(panel,2,"Máy in PDF / chất lượng",device,"pdfDevice",new[]{Keep}.Concat(devices).ToArray(),0);
            AddRow(panel,3,"Khổ giấy",media,"pdfMedia",new[]{Keep},0);
            AddRow(panel,4,"Bảng nét / màu",style,"pdfStyle",new[]{Keep,"Màu đối tượng (không dùng bảng nét)"}.Concat(styles).ToArray(),0);
            AddRow(panel,5,"Hướng giấy",orientation,"pdfOrientation",new[]{Keep,"Dọc","Ngang"},0);
            AddRow(panel,6,"Thứ tự",order,"pdfOrder",new[]{"Theo danh sách đã chọn","Theo thứ tự tab trong mỗi DWG","Đảo ngược danh sách"},0);
            Field(panel,7,"Tên PDF / tiền tố",name,"pdfName");name.Text="Bo_ho_so";
            var dest=new Panel{Dock=DockStyle.Fill};folder.Name="pdfFolder";folder.Dock=DockStyle.Fill;folder.ReadOnly=true;var browse=new UiButton{Text="Chọn…",Dock=DockStyle.Right,Width=88,Theme=theme};
            browse.Click+=(a,b)=>{using(var f=new FolderBrowserDialog{Description="Chọn thư mục xuất PDF; HNL tạo job mới"})if(f.ShowDialog(this)==DialogResult.OK)folder.Text=f.SelectedPath;};dest.Controls.Add(folder);dest.Controls.Add(browse);
            panel.Controls.Add(LabelFor("Thư mục xuất"),0,8);panel.Controls.Add(dest,1,8);
            stop.Name="pdfStopBetween";stop.Text="Hỏi tiếp tục giữa các PDF riêng";stop.Dock=DockStyle.Fill;panel.Controls.Add(stop,0,9);panel.SetColumnSpan(stop,2);
            preview.Name="pdfPreview";preview.Multiline=true;preview.ReadOnly=true;preview.ScrollBars=ScrollBars.Vertical;preview.WordWrap=true;preview.Dock=DockStyle.Fill;preview.BackColor=theme.Input;preview.ForeColor=theme.Ink;
            panel.Controls.Add(preview,0,10);panel.SetColumnSpan(preview,2);
            var footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1};footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,(int)(108*look.Scale)));footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,(int)(88*look.Scale)));
            message.Dock=DockStyle.Fill;message.TextAlign=ContentAlignment.MiddleLeft;message.ForeColor=theme.Muted;message.Tag="hint";message.AutoEllipsis=true;footer.Controls.Add(message,0,0);
            ok=new UiButton{Text="Xuất PDF",Dock=DockStyle.Fill,Primary=true,Theme=theme,Name="pdfConfirm"};var cancel=new UiButton{Text="Hủy",Dock=DockStyle.Fill,DialogResult=DialogResult.Cancel,Theme=theme};footer.Controls.Add(ok,1,0);footer.Controls.Add(cancel,2,0);
            panel.Controls.Add(footer,0,11);panel.SetColumnSpan(footer,2);Controls.Add(panel);AcceptButton=ok;CancelButton=cancel;UiKit.ApplyDialog(this,look);
            foreach(var field in new[]{name,folder}){field.BackColor=theme.Input;field.ForeColor=theme.Ink;field.TextChanged+=(a,b)=>RefreshPreview();}
            foreach(var cb in new[]{mode,media,style,orientation,order})cb.SelectedIndexChanged+=(a,b)=>RefreshPreview();
            device.SelectedIndexChanged+=(a,b)=>{RefreshMedia();RefreshPreview();};stop.CheckedChanged+=(a,b)=>RefreshPreview();
            ok.Click+=(a,b)=>{try{var result=Options();var ordered=result.Order(sheets);for(int i=0;i<ordered.Count;i++)result.Stem(ordered[i],i);
                var issues=KnownPlotIssues(result,ordered);if(issues.Count>0)throw new InvalidOperationException(issues[0]);
                if(!Directory.Exists(folder.Text))throw new InvalidOperationException("Chọn thư mục xuất PDF.");
                if(result.Overrides&&MessageBox.Show(this,"Chỉ áp dụng thiết lập lần xuất này thông qua Page Setup tạm. Có thể tốn thêm thời gian tạo bản sao. Bản vẽ và PC3 gốc không bị sửa. Kiểm tra PDF thực tế sau khi xuất.","Xác nhận tùy chỉnh PDF",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                Result=result;Destination=folder.Text;DialogResult=DialogResult.OK;Close();
            }catch(System.Exception ex){message.Text=ex.Message;}};
            RefreshMedia();RefreshPreview();
        }
        private Label LabelFor(string text)=>new Label{Text=text,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=palette.Ink};
        private void AddRow(TableLayoutPanel panel,int i,string label,ComboBox combo,string id,string[] values,int selection){
            combo.Name=id;if(combo is UiOption option)option.Theme=palette;combo.DropDownStyle=ComboBoxStyle.DropDownList;combo.Dock=DockStyle.Fill;combo.BackColor=palette.Input;combo.ForeColor=palette.Ink;combo.Items.AddRange(values);combo.SelectedIndex=selection;
            panel.Controls.Add(LabelFor(label),0,i);panel.Controls.Add(combo,1,i);
        }
        private void Field(TableLayoutPanel panel,int i,string label,TextBox input,string id){
            input.Name=id;input.Dock=DockStyle.Fill;panel.Controls.Add(LabelFor(label),0,i);panel.Controls.Add(input,1,i);
        }
        private string Chosen(ComboBox combo)=>combo.SelectedIndex<=0?"":Convert.ToString(combo.SelectedItem);
        private PdfOptions Options()=>new PdfOptions{Device=Chosen(device),Media=Chosen(media),Style=style.SelectedIndex<=1?"":Chosen(style),ObjectColors=style.SelectedIndex==1,Rotation=orientation.SelectedIndex==1?"Portrait":orientation.SelectedIndex==2?"Landscape":"",Ordering=order.SelectedIndex,Separate=mode.SelectedIndex==1,Name=name.Text.Trim(),ConfirmEach=stop.Checked};
        private void RefreshMedia(){
            updating=true;mediaWarning="";try{
                string chosen=Chosen(device);if(chosen.Length==0&&sheets.Select(x=>x.Device).Distinct(Core.Cmp).Count()==1)chosen=sheets[0].Device;
                media.Items.Clear();media.Items.Add(Keep);
                if(!string.IsNullOrEmpty(chosen)&&availableDevices.Contains(chosen))try{media.Items.AddRange(mediaSource(chosen));}catch(System.Exception ex){mediaWarning="Không đọc được khổ giấy PC3: "+ex.Message;}
                media.SelectedIndex=0;media.Enabled=media.Items.Count>1;
            }finally{updating=false;}
        }
        // Preview gates only defects established by the installed catalog and current snapshot.
        // Native Publish still revalidates DWG identity, PlotStyleMode, PC3, media and output.
        private List<string> KnownPlotIssues(PdfOptions options,List<Sheet> rows){
            var issues=new List<string>();
            if(rows.Count==0){issues.Add("Không có Layout.");return issues;}
            if(options.Device.Length==0&&rows.Select(x=>x.Device).Distinct(Core.Cmp).Count()>1)
                issues.Add("Chọn cùng máy in PDF trước khi xuất.");
            if(mediaWarning.Length>0)issues.Add(mediaWarning);
            foreach(var row in rows){
                string d=options.Device.Length==0?row.Device:options.Device;
                string m=options.Media.Length==0?row.Media:options.Media;
                string s=options.Style.Length==0?row.Style:options.Style;
                string label=row.Name+": ";
                if(string.IsNullOrWhiteSpace(d)||!availableDevices.Contains(d))issues.Add(label+"Không có máy in PDF PC3 phù hợp.");
                else if(string.IsNullOrWhiteSpace(m)||Core.Cmp.Equals(m,"None")||
                        (mediaWarning.Length==0&&media.Items.Count>1&&!media.Items.Cast<string>().Skip(1).Contains(m,Core.Cmp)))
                    issues.Add(label+"Chọn khổ giấy có trên PC3.");
                if(!string.IsNullOrWhiteSpace(s)&&!Core.Cmp.Equals(s,"None")&&!availableStyles.Contains(s))
                    issues.Add(label+"Không tìm thấy CTB/STB.");
                if(options.Style.Length>0&&row.Style!=null&&
                    ((row.Style.EndsWith(".ctb",StringComparison.OrdinalIgnoreCase)&&options.Style.EndsWith(".stb",StringComparison.OrdinalIgnoreCase))||
                     (row.Style.EndsWith(".stb",StringComparison.OrdinalIgnoreCase)&&options.Style.EndsWith(".ctb",StringComparison.OrdinalIgnoreCase))))
                    issues.Add(label+"CTB/STB khác loại với Page Setup gốc.");
            }
            return issues.Distinct(Core.Cmp).ToList();
        }
        private void RefreshPreview(){
            if(updating)return;
            try{
                var options=Options();var rows=options.Order(sheets);if(rows.Count==0)throw new InvalidOperationException("Không có Layout.");
                var lines=new List<string>{rows.Count+" Layout · "+rows.Select(x=>x.Path).Distinct(Core.Cmp).Count()+" DWG · "+(options.Separate?rows.Count:1)+" PDF",options.Overrides?"Tùy chỉnh chỉ lần xuất này; PC3 gốc không đổi.":"Giữ nguyên Page Setup từng Layout.","Chất lượng theo PC3 đã cài; màu theo bảng nét hoặc màu đối tượng.","Xem trước danh sách, chưa phải hình in thực tế.",""};
                for(int i=0;i<rows.Count;i++){var r=rows[i];lines.Add((i+1)+". "+r.Name+" | "+Path.GetFileName(r.Path)+" | "+(options.Device.Length==0?r.Device:options.Device)+" | "+(options.Media.Length==0?r.Media:options.Media)+" | "+(options.ObjectColors?"Màu đối tượng":options.Style.Length==0?r.Style:options.Style)+" | "+(options.Rotation.Length==0?r.Rotation:options.Rotation)+" | "+options.Stem(r,i)+".pdf");lines.Add("");}
                var issues=KnownPlotIssues(options,rows);
                foreach(var issue in issues)lines.Add("CẦN SỬA: "+issue);
                if(options.Overrides)lines.Add("DSD trong job dùng để chẩn đoán, Page Setup tạm được dọn sau xuất. Không dùng DSD đó để in lại.");
                preview.Lines=lines.ToArray();message.Text=issues.Count>0?"Còn "+issues.Count+" lỗi thiết lập; xem danh sách.":Directory.Exists(folder.Text)?"Kiểm tra thông số rồi xuất.":"Chọn thư mục xuất; không ghi đè file.";
                ok.Enabled=Directory.Exists(folder.Text)&&issues.Count==0;
            }catch(System.Exception ex){preview.Text="";message.Text=ex.Message;ok.Enabled=false;}
        }
    }

    // Native WinForms shell; HCF blue/rail/section conventions with a local preference store.
    // This class never calls AutoCAD; switching modules, themes or density cannot modify DWGs.
    internal class LayoutSurface : UserControl {
        protected readonly DataGridView grid=new DataGridView();
        protected readonly TextBox filter=new TextBox();
        protected readonly Label status=new Label(), summary=new Label();
        protected readonly CheckBox warning=new CheckBox {Text="Chỉ cảnh báo",AutoSize=true};
        protected readonly List<Button> buttons=new List<Button>();
        private readonly Panel content=new Panel(), rail=new Panel(), moduleStack=new Panel();
        private readonly TableLayoutPanel dashboard=new TableLayoutPanel(), settings=new TableLayoutPanel();
        private readonly TableLayoutPanel search=new TableLayoutPanel();private readonly UiCardTable actionCard=new UiCardTable(), settingsHeader=new UiCardTable(), settingsFields=new UiCardTable();
        private readonly Label title=new Label(), settingsTitle=new Label(), settingsSubtitle=new Label();
        private readonly UiButton header=new UiButton(), gear=new UiButton(), closeSettings=new UiButton(), resetUi=new UiButton();
        private readonly UiButton[] railButtons=new UiButton[11];
        private readonly Panel[] modules=new Panel[11];
        private readonly FlowLayoutPanel[] flows=new FlowLayoutPanel[11];
        private readonly UiOption skinList=new UiOption(), fontList=new UiOption(), densityList=new UiOption(), themeModeList=new UiOption(), accentList=new UiOption(), textColorList=new UiOption(), columnList=new UiOption(), cardGapList=new UiOption();
        private readonly ToolTip hints=new ToolTip();
        private readonly bool persist;
        private bool applying, collapsed, showingSettings;
        private int module, fontPct=100;
        private bool compact=true;
        private string skin="Cổ điển", themeMode="Theo AutoCAD", accent="Xanh HNL", textColor="Theo giao diện", rowSpacing="Gọn", columnSpacing="Tiêu chuẩn", cardSpacing="Gọn";
        private bool hostDark=true;
        private static readonly string[] ThemeModes={"Theo AutoCAD","Tối","Sáng"}, AccentColors={"Xanh HNL","Cyan","Xanh lá","Tím","Cam"}, TextColors={"Theo giao diện","Sáng","Tối","Xanh HNL"}, Spacings={"Gọn","Tiêu chuẩn","Thoáng"};
        internal void SetHostDark(bool dark){if(hostDark==dark)return;hostDark=dark;ApplyAppearance();}
        private UiTheme theme=UiTheme.Resolve("Cổ điển");
        protected UiTheme CurrentUiTheme=>theme;
        internal UiAppearance AppearanceForDialogs=>new UiAppearance(theme,ownedFont??Font,compact,rowSpacing,columnSpacing,cardSpacing);
        private Font ownedFont, titleFont;
        // WinForms can retain an equal old Font instance when assigning Font. Keep all four
        // size variants alive until the native control tree is disposed, then release them.
        private readonly Dictionary<int,Font> contentFonts=new Dictionary<int,Font>();
        private static readonly string[] Names={"Hồ sơ","Tăng tốc","Xuất PDF","Layout","Viewport","Danh mục","Sheet Set","Layer","Field","Block","Text/MText"};
        private static readonly string[] Skins={"Cổ điển","Liquid Glass","Liquid Glass Premium","Titanium Graphite","Frosted Light"};
        private const string SettingsKey=@"Software\HNL Tool\LayoutManager\Appearance";
        internal event Action<string> ActionRequested;
        internal LayoutSurface(bool savePreferences) {
            persist=savePreferences;
            LoadPreferences();
            AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96F,96F); Dock=DockStyle.Fill;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);
            // Right-hand vertical module rail and gear (same placement as HCF).
            rail.Dock=DockStyle.Right;rail.Width=66;rail.Padding=new Padding(3,5,3,5);
            var railStack=new FlowLayoutPanel {Dock=DockStyle.Top,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Margin=new Padding(0)};
            foreach(int i in new[]{0,3,4,5,6,7,8,9,10,2,1}){
                var b=new UiButton {Text=Names[i],Name="rail"+i,AccessibleName=Names[i],RailKind=i<3?i:i+1,Width=43,Height=83,Margin=new Padding(0,0,0,5),TabStop=true};
                int index=i;b.Click+=(sender,e)=>OpenModule(index);
                railButtons[i]=b;railStack.Controls.Add(b);hints.SetToolTip(b,Names[i]);
            }
            gear.Name="appearance";gear.AccessibleName="Cài đặt giao diện";gear.RailKind=3;gear.Dock=DockStyle.Bottom;gear.Height=40;gear.Click+=(s,e)=>ShowSettings(!showingSettings);hints.SetToolTip(gear,"Cài đặt giao diện");
            var railScroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=new Padding(0)};railScroll.Controls.Add(railStack);rail.Controls.Add(railScroll);rail.Controls.Add(gear);railScroll.BringToFront();
            content.Dock=DockStyle.Fill;Controls.Add(content);Controls.Add(rail);
            dashboard.Dock=DockStyle.Fill;dashboard.Padding=new Padding(8,6,7,5);dashboard.ColumnCount=1;dashboard.RowCount=6;dashboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute,30));dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute,34));dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute,30));dashboard.RowStyles.Add(new RowStyle(SizeType.Percent,100));dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute,168));dashboard.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
            title.Text="Layout Manager Pro";title.Dock=DockStyle.Fill;title.TextAlign=ContentAlignment.MiddleLeft;title.AutoEllipsis=true;title.Margin=new Padding(2,0,0,0);title.Name="productTitle";title.Tag="heading";
            dashboard.Controls.Add(title,0,0);
            search.Dock=DockStyle.Fill;search.ColumnCount=3;search.RowCount=1;search.Margin=new Padding(0,1,0,4);search.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,39));search.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));search.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));search.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var findLabel=new Label {Text="Tìm:",Tag="muted",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(2,0,0,0)};
            filter.Name="layoutFilter";filter.AccessibleName="Tìm kiếm layout";filter.Dock=DockStyle.Fill;filter.Margin=new Padding(0,2,7,0);filter.BorderStyle=BorderStyle.FixedSingle;
            warning.Name="warningFilter";warning.Anchor=AnchorStyles.Left;warning.Margin=new Padding(0);
            search.Controls.Add(findLabel,0,0);search.Controls.Add(filter,1,0);search.Controls.Add(warning,2,0);dashboard.Controls.Add(search,0,1);
            summary.Name="summary";summary.Text="Layout: 0 | Đã chọn: 0 | DWG: 0";summary.Dock=DockStyle.Fill;summary.TextAlign=ContentAlignment.MiddleLeft;summary.AutoEllipsis=true;summary.Margin=new Padding(3,0,0,3);
            dashboard.Controls.Add(summary,0,2);
            ConfigureGrid();dashboard.Controls.Add(grid,0,3);
            actionCard.Dock=DockStyle.Fill;actionCard.ColumnCount=1;actionCard.RowCount=2;actionCard.Margin=new Padding(0,5,0,0);actionCard.Padding=new Padding(7);
            actionCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));actionCard.RowStyles.Add(new RowStyle(SizeType.Absolute,31));actionCard.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            header.SectionHeader=true;header.Name="collapseActions";header.AccessibleName="Thu gọn hoặc mở rộng nhóm công cụ";header.Dock=DockStyle.Fill;header.TextAlign=ContentAlignment.MiddleLeft;header.Margin=new Padding(0);header.Click+=(s,e)=>SetCollapsed(!collapsed);
            actionCard.Controls.Add(header,0,0);
            moduleStack.Dock=DockStyle.Fill;moduleStack.Margin=new Padding(0);actionCard.Controls.Add(moduleStack,0,1);
            for(int i=0;i<modules.Length;i++){
                var host=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=new Padding(0),Visible=false,Padding=new Padding(1,3,1,1)};
                var flow=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top,WrapContents=true,Margin=new Padding(0),Padding=new Padding(2)};
                host.Controls.Add(flow);host.SizeChanged+=(s,e)=>flow.MaximumSize=new Size(Math.Max(92,host.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4),0);
                modules[i]=host;flows[i]=flow;moduleStack.Controls.Add(host);
            }
            PopulateActions();dashboard.Controls.Add(actionCard,0,4);
            status.Name="status";status.Dock=DockStyle.Fill;status.Text="Sẵn sàng";status.TextAlign=ContentAlignment.MiddleLeft;status.UseMnemonic=false;status.AutoEllipsis=true;status.Margin=new Padding(3,2,0,0);dashboard.Controls.Add(status,0,5);
            BuildSettings();content.Controls.Add(dashboard);content.Controls.Add(settings);
            settings.Visible=false;OpenModule(0);ApplyAppearance();
            SizeChanged+=(a,b)=>ResizeActionCard();
        }
        private void ConfigureGrid(){
            grid.Name="sheetGrid";grid.Dock=DockStyle.Fill;grid.Margin=new Padding(0);grid.BorderStyle=BorderStyle.FixedSingle;
            grid.AutoGenerateColumns=false;grid.AllowUserToAddRows=false;grid.AllowUserToDeleteRows=false;grid.AllowUserToResizeRows=false;grid.RowHeadersVisible=false;
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;grid.MultiSelect=false;grid.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;
            grid.EnableHeadersVisualStyles=false;grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.Single;
            grid.CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.None;
            grid.Columns.Add(new DataGridViewCheckBoxColumn {Name="pick",HeaderText="Chọn",Width=47,SortMode=DataGridViewColumnSortMode.NotSortable});
            Col("STT",48);Col("Layout",132);Col("DWG",125);Col("VP",44);Col("Khổ giấy",155);Col("Máy in",142);Col("CTB/STB",95);Col("Hướng",80);Col("Kiểm tra",155);
        }
        private void Col(string name,int w){grid.Columns.Add(new DataGridViewTextBoxColumn {HeaderText=name,Width=w,ReadOnly=true,SortMode=DataGridViewColumnSortMode.NotSortable});}
        private void PopulateActions(){
            AddAction(0,"current","DWG hiện tại");AddAction(0,"add","Thêm DWG",true);AddAction(0,"refresh","Làm mới");AddAction(0,"count","Đếm VP");AddAction(0,"open","Mở Layout");AddAction(0,"model","Model");
            AddAction(0,"all","Chọn tất cả");AddAction(0,"visibleYes","Chọn lọc");AddAction(0,"visibleNo","Bỏ chọn lọc");AddAction(0,"none","Bỏ tất cả");AddAction(0,"up","Lên");AddAction(0,"down","Xuống");AddAction(0,"order","Theo tab");AddAction(0,"hideSheets","Ẩn Layout");AddAction(0,"restoreSheets","Hiện lại Layout");AddAction(0,"remove","Loại khỏi danh sách xuất");
            AddAction(1,"balanced","Cân bằng",true);AddAction(1,"fast","Nhanh");AddAction(1,"lowRam","Ít RAM");AddAction(1,"display","Tắt nét in màn hình");AddAction(1,"suspendVp","Tạm tắt viewport");AddAction(1,"restoreVp","Khôi phục viewport");AddAction(1,"restore","Khôi phục");AddAction(1,"benchmark","Đo tốc độ");AddAction(1,"audit","Audit");
            AddAction(2,"merge","Gộp PDF",true);AddAction(2,"split","Tách PDF");AddAction(2,"save","Lưu hồ sơ");AddAction(2,"load","Mở hồ sơ");AddAction(2,"dsd","Lưu DSD");AddAction(2,"publish","Publish gốc");AddAction(2,"pdfManager","Quản lý PDF",true);
            AddAction(3,"legacyRnl","Đổi tên Layout");
            AddAction(3,"legacyTkl","Tạo Layout từ khung",true);
            AddAction(3,"splitDwg","Tách Layout sang DWG");
            AddAction(3,"legacyClmCheck","Kiểm tra DWG nhập");
            AddAction(3,"legacyClm","Nhập Model DWG");
            AddAction(3,"legacySap","Áp Page Setup");
            AddAction(3,"legacyPsl","Tỷ lệ nét đứt");
            AddAction(4,"legacyApt","Khóa / tỷ lệ VP");
            AddAction(4,"legacyCreateVp","Tạo viewport",true);
            AddAction(4,"legacyCaptureVp","Ghi VP Freeze");
            AddAction(4,"legacyApplyVp","Áp VP Freeze");
            AddAction(4,"legacyMs2ps","Chuyển hình học 2D");
            AddAction(4,"legacyTcdCheck","Kiểm tra chi tiết");
            AddAction(5,"legacyDmbv","Danh mục bản vẽ",true);
            AddAction(5,"legacyDmbvCsv","Xuất danh mục CSV");
            AddAction(6,"sheetSetPlan","Phương án từ CSV",true);
            AddAction(6,"sheetSetProbe","Kiểm tra SSO cài đặt");
            AddAction(7,"layerCreate","Tạo Layer từ Excel");
            AddAction(7,"layerColor","Đổi màu đối tượng");
            AddAction(7,"layerByLayer","Đưa màu về ByLayer");
            AddAction(7,"layerFind","Tìm màu ACI");
            AddAction(8,"fieldAudit","Kiểm tra Field / trùng");
            AddAction(8,"fieldSources","Chọn nguồn Field (BAS)");
            AddAction(8,"fieldMissing","Đối chiếu nguồn chưa thấy link");
            AddAction(8,"fieldSum","Tạo Field tổng KL");
            AddAction(9,"blockStats","Thống kê Block / ATT / Dynamic");
            AddAction(9,"blockMatch","Chọn Block cùng tên");
            AddAction(9,"blockCopy","Sao chép giá trị ATT");
            AddAction(10,"textFind","Tìm TEXT / MTEXT");
            AddAction(10,"textReplace","Thay chữ thuần");
            AddAction(10,"textStyle","Đổi TextStyle");
        }
        private void AddAction(int i,string key,string text,bool primary=false){
            var b=new UiButton{Name="action_"+key,AccessibleName=text,Text=text,Primary=primary,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,MinimumSize=new Size(0,29),Margin=new Padding(3),Padding=new Padding(7,3,7,3)};
            b.Click+=(sender,e)=>{var handler=ActionRequested;if(handler!=null)handler(key);};buttons.Add(b);flows[i].Controls.Add(b);
        }
        private void OpenModule(int index){
            if(index<0||index>=modules.Length)return;
            module=index;ShowSettings(false);
            for(int i=0;i<modules.Length;i++){modules[i].Visible=!collapsed&&i==module;railButtons[i].Selected=i==module;railButtons[i].Invalidate();}
            if(!collapsed)modules[module].BringToFront();
            UpdateHeader();if(ownedFont!=null)UpdateSizes();
        }
        private void SetCollapsed(bool value){
            collapsed=value;
            for(int i=0;i<modules.Length;i++)modules[i].Visible=!collapsed&&i==module;
            if(!collapsed)modules[module].BringToFront();
            UpdateHeader();UpdateSizes();
        }
        private void UpdateHeader(){header.Collapsed=collapsed;header.Text=(Array.IndexOf(new[]{0,3,4,5,6,7,8,9,10,2,1},module)+1)+".  "+Names[module]+"  ·  "+flows[module].Controls.Count+" công cụ";header.Invalidate();}
        private void ShowSettings(bool value){
            showingSettings=value;dashboard.Visible=!value;settings.Visible=value;
            if(value)settings.BringToFront();else dashboard.BringToFront();
            gear.Selected=value;gear.Invalidate();
        }
        private void BuildSettings(){
            // HCF layout: separate header card, X close, scrollable settings card.
            settings.Dock=DockStyle.Fill;settings.Padding=new Padding(8,5,8,5);settings.ColumnCount=1;settings.RowCount=2;
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));settings.RowStyles.Add(new RowStyle(SizeType.Absolute,54));settings.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            settingsHeader.Dock=DockStyle.Fill;settingsHeader.ColumnCount=2;settingsHeader.RowCount=2;settingsHeader.Margin=new Padding(0,0,0,5);settingsHeader.Padding=new Padding(8,3,5,4);
            settingsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));settingsHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,34));settingsHeader.RowStyles.Add(new RowStyle(SizeType.Percent,55));settingsHeader.RowStyles.Add(new RowStyle(SizeType.Percent,45));
            settingsTitle.Text="Cài đặt";settingsTitle.Name="settingsTitle";settingsTitle.Tag="heading";settingsTitle.Dock=DockStyle.Fill;settingsTitle.TextAlign=ContentAlignment.MiddleLeft;settingsTitle.Margin=new Padding(0);settingsHeader.Controls.Add(settingsTitle,0,0);
            settingsSubtitle.Text="Dùng chung mọi công cụ Layout";settingsSubtitle.Dock=DockStyle.Fill;settingsSubtitle.TextAlign=ContentAlignment.MiddleLeft;settingsSubtitle.Tag="hint";settingsSubtitle.Margin=new Padding(0);settingsHeader.Controls.Add(settingsSubtitle,0,1);
            closeSettings.Text="×";closeSettings.Name="closeAppearance";closeSettings.AccessibleName="Đóng cài đặt";closeSettings.Dock=DockStyle.Fill;closeSettings.Margin=new Padding(2,5,2,5);closeSettings.Click+=(s,e)=>ShowSettings(false);settingsHeader.Controls.Add(closeSettings,1,0);settingsHeader.SetRowSpan(closeSettings,2);settings.Controls.Add(settingsHeader,0,0);
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Margin=new Padding(0)};
            settingsFields.Dock=DockStyle.Top;settingsFields.Padding=new Padding(9,6,9,8);settingsFields.ColumnCount=2;settingsFields.RowCount=10;
            settingsFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,34));settingsFields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,66));
            for(int i=0;i<9;i++)settingsFields.RowStyles.Add(new RowStyle(SizeType.Absolute,32));settingsFields.RowStyles.Add(new RowStyle(SizeType.Absolute,60));
            scroll.Controls.Add(settingsFields);settings.Controls.Add(scroll,0,1);
            SettingRow(0,"Kiểu giao diện",skinList,Skins,"pref1");SettingRow(1,"Chế độ màu",themeModeList,ThemeModes,"pref4");
            SettingRow(2,"Màu nhấn HNL",accentList,AccentColors,"pref5");SettingRow(3,"Màu chữ",textColorList,TextColors,"pref6");
            SettingRow(4,"Cỡ chữ",fontList,new[]{"90%","100%","110%","120%"},"pref2");SettingRow(5,"Khoảng cách dòng",densityList,Spacings,"pref3");
            SettingRow(6,"Khoảng cách cột",columnList,Spacings,"pref7");SettingRow(7,"Khoảng cách các khối",cardGapList,Spacings,"pref8");
            resetUi.Name="resetAppearance";resetUi.Text="Khôi phục giao diện mặc định";resetUi.Primary=false;resetUi.Dock=DockStyle.Fill;resetUi.Margin=new Padding(0,4,0,0);resetUi.Click+=(s,e)=>{
                if(MessageBox.Show("Khôi phục riêng giao diện? Không đổi dữ liệu Layout hoặc thiết lập AutoCAD.","HNL Tool",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                skin="Cổ điển";themeMode="Theo AutoCAD";accent="Xanh HNL";textColor="Theo giao diện";fontPct=100;rowSpacing=cardSpacing="Gọn";columnSpacing="Tiêu chuẩn";compact=true;ApplyAppearance();StorePreferences();
            };settingsFields.Controls.Add(resetUi,0,8);settingsFields.SetColumnSpan(resetUi,2);
            var info=new Label{Text="Chỉ thay đổi giao diện LMP. Dữ liệu DWG, bộ lọc và thứ tự Layout được giữ nguyên. Ngôn ngữ hiện tại: Vi.",Dock=DockStyle.Fill,TextAlign=ContentAlignment.TopLeft,Padding=new Padding(2,6,2,0),Name="appearanceNote",Tag="hint"};
            settingsFields.Controls.Add(info,0,9);settingsFields.SetColumnSpan(info,2);
            skinList.SelectedIndexChanged+=(s,e)=>{if(applying||skinList.SelectedItem==null)return;skin=(string)skinList.SelectedItem;themeMode=skin=="Frosted Light"?"Sáng":skin=="Cổ điển"?"Theo AutoCAD":"Tối";accent="Xanh HNL";ApplyAppearance();StorePreferences();};
            fontList.SelectedIndexChanged+=(s,e)=>{if(applying||fontList.SelectedIndex<0)return;fontPct=90+10*fontList.SelectedIndex;ApplyAppearance();StorePreferences();};
            densityList.SelectedIndexChanged+=(s,e)=>{if(applying||densityList.SelectedIndex<0)return;rowSpacing=(string)densityList.SelectedItem;compact=rowSpacing=="Gọn";ApplyAppearance();StorePreferences();};
            Watch(themeModeList,v=>themeMode=v);Watch(accentList,v=>accent=v);Watch(textColorList,v=>textColor=v);Watch(columnList,v=>columnSpacing=v);Watch(cardGapList,v=>cardSpacing=v);
        }
        private void Watch(ComboBox box,Action<string> assign){box.SelectedIndexChanged+=(s,e)=>{if(applying||box.SelectedItem==null)return;assign((string)box.SelectedItem);ApplyAppearance();StorePreferences();};}
        private void SettingRow(int row,string label,ComboBox input,string[] values,string id){
            var l=new Label{Text=label,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,Margin=new Padding(0,0,3,0),Tag="muted"};hints.SetToolTip(l,label);
            input.Name=id;input.AccessibleName=label;input.Dock=DockStyle.Fill;input.DropDownStyle=ComboBoxStyle.DropDownList;input.FlatStyle=FlatStyle.Flat;input.Margin=new Padding(0,2,0,0);
            input.Items.AddRange(values);settingsFields.Controls.Add(l,0,row);settingsFields.Controls.Add(input,1,row);
        }
        private static string Choice(Microsoft.Win32.RegistryKey r,string key,string fallback,string[] choices){var v=r.GetValue(key) as string;return Array.IndexOf(choices,v)>=0?v:fallback;}
        private void LoadPreferences(){
            if(!persist)return;
            try{using(var r=Registry.CurrentUser.OpenSubKey(SettingsKey)){
                if(r==null)return;var kind=r.GetValue("Skin") as string;if(Array.IndexOf(Skins,kind)>=0)skin=kind;
                int size;if(int.TryParse(Convert.ToString(r.GetValue("FontPercent"),CultureInfo.InvariantCulture),out size)&&size>=90&&size<=120&&size%10==0)fontPct=size;
                rowSpacing=Choice(r,"RowSpacing",string.Equals(r.GetValue("Density") as string,"Comfort",StringComparison.Ordinal)?"Thoáng":"Gọn",Spacings);compact=rowSpacing=="Gọn";
                themeMode=Choice(r,"ThemeMode",skin=="Frosted Light"?"Sáng":skin=="Cổ điển"?"Theo AutoCAD":"Tối",ThemeModes);accent=Choice(r,"AccentColor","Xanh HNL",AccentColors);textColor=Choice(r,"TextColor","Theo giao diện",TextColors);
                columnSpacing=Choice(r,"ColumnSpacing","Tiêu chuẩn",Spacings);cardSpacing=Choice(r,"CardSpacing","Gọn",Spacings);
            }}catch(System.Exception){}
        }
        private void StorePreferences(){
            if(!persist)return;
            try{using(var r=Registry.CurrentUser.CreateSubKey(SettingsKey)){if(r==null)return;r.SetValue("Skin",skin);r.SetValue("FontPercent",fontPct);r.SetValue("Density",compact?"Compact":"Comfort");r.SetValue("ThemeMode",themeMode);r.SetValue("AccentColor",accent);r.SetValue("TextColor",textColor);r.SetValue("RowSpacing",rowSpacing);r.SetValue("ColumnSpacing",columnSpacing);r.SetValue("CardSpacing",cardSpacing);}}catch(System.Exception ex){ShowStatus("Không lưu được giao diện: "+ex.Message);}
        }
        private void ApplyAppearance(){
            if(applying)return;applying=true;SuspendLayout();
            try {
                theme=UiTheme.Resolve(skin,themeMode=="Tối"||(themeMode=="Theo AutoCAD"&&hostDark),accent,textColor);
                if(!contentFonts.TryGetValue(fontPct,out ownedFont)){ownedFont=new Font("Segoe UI",9F*fontPct/100F,FontStyle.Regular);contentFonts.Add(fontPct,ownedFont);}
                titleFont=UiTypography.Semibold(fontPct/100F);
                Font=ownedFont;title.Font=titleFont;settingsTitle.Font=titleFont;
                ApplyControl(this);
                title.ForeColor=theme.Ink;summary.ForeColor=theme.Muted;summary.Font=UiTypography.Hint(fontPct/100F);status.ForeColor=theme.Muted;status.Font=UiTypography.Hint(fontPct/100F);settingsTitle.ForeColor=theme.Ink;
                rail.BackColor=theme.CardBottom;actionCard.BackColor=theme.CardBottom;summary.BackColor=theme.Selection;header.Selected=false;
                ConfigureGridTheme();
                skinList.SelectedIndex=Array.IndexOf(Skins,skin);fontList.SelectedIndex=(fontPct-90)/10;densityList.SelectedIndex=Array.IndexOf(Spacings,rowSpacing);themeModeList.SelectedIndex=Array.IndexOf(ThemeModes,themeMode);accentList.SelectedIndex=Array.IndexOf(AccentColors,accent);textColorList.SelectedIndex=Array.IndexOf(TextColors,textColor);columnList.SelectedIndex=Array.IndexOf(Spacings,columnSpacing);cardGapList.SelectedIndex=Array.IndexOf(Spacings,cardSpacing);
                UpdateSizes();
            }finally{ResumeLayout(true);applying=false;}
            Invalidate(true);
        }
        protected override void OnPaintBackground(PaintEventArgs e){if(Width<1||Height<1)return;using(var brush=UiPaint.Fill(ClientRectangle,theme.SurfaceTop,theme.Surface))e.Graphics.FillRectangle(brush,ClientRectangle);}
        private void ApplyControl(Control c){
            UiKit.ApplyControl(c,AppearanceForDialogs,false);
        }
        private void ConfigureGridTheme(){
            grid.BackgroundColor=theme.Surface;grid.GridColor=theme.Border;
            grid.ColumnHeadersDefaultCellStyle.BackColor=theme.Header;grid.ColumnHeadersDefaultCellStyle.ForeColor=theme.Ink;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=theme.Header;grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=theme.Ink;
            grid.DefaultCellStyle.BackColor=theme.Input;grid.DefaultCellStyle.ForeColor=theme.Ink;
            grid.DefaultCellStyle.SelectionBackColor=theme.Selection;grid.DefaultCellStyle.SelectionForeColor=theme.Ink;
            grid.AlternatingRowsDefaultCellStyle.BackColor=theme.Card;
            grid.ColumnHeadersDefaultCellStyle.Font=ownedFont;grid.DefaultCellStyle.Font=ownedFont;
        }
        private void UpdateSizes(){
            float dpi=Math.Max(1F,CurrentAutoScaleDimensions.Width/96F);
            var scale=fontPct/100F*dpi;
            rail.Width=(int)(56*dpi);gear.Height=(int)(40*dpi);foreach(var b in railButtons){b.Width=(int)(40*dpi);b.Height=(int)(88*dpi);}
            search.ColumnStyles[0].Width=(int)(39*scale);
            int[] widths={47,48,132,125,44,155,142,95,80,155};
            float colFactor=columnSpacing=="Gọn"?.9F:columnSpacing=="Thoáng"?1.12F:1F;for(int i=0;i<grid.Columns.Count;i++)grid.Columns[i].Width=Math.Max(38,(int)(widths[i]*scale*colFactor));
            dashboard.RowStyles[0].Height=Math.Max(28,(int)(30*scale));
            dashboard.RowStyles[1].Height=Math.Max(33,(int)(34*scale));dashboard.RowStyles[2].Height=Math.Max(29,(int)(30*scale));
            
            dashboard.RowStyles[5].Height=Math.Max(30,(int)(34*scale));
            int rg=rowSpacing=="Gọn"?4:rowSpacing=="Tiêu chuẩn"?6:8;int cg=cardSpacing=="Gọn"?5:cardSpacing=="Tiêu chuẩn"?7:9;
            actionCard.Margin=new Padding(0,cg,0,0);dashboard.Padding=new Padding(cg+2,cg+1,cg+2,cg);
            actionCard.RowStyles[0].Height=Math.Max(29,(int)(29*scale));settings.RowStyles[0].Height=Math.Max(50,(int)(54*scale));settingsHeader.ColumnStyles[1].Width=(int)(34*scale);
            int row=Math.Max(31,(int)((27+rg)*scale)), reset=Math.Max(35,(int)(37*scale)), note=Math.Max(55,(int)(60*scale));
            for(int i=0;i<8;i++)settingsFields.RowStyles[i].Height=row;settingsFields.RowStyles[8].Height=reset;settingsFields.RowStyles[9].Height=note;settingsFields.Height=row*8+reset+note+settingsFields.Padding.Vertical;
            foreach(var option in new[]{skinList,fontList,densityList,themeModeList,accentList,textColorList,columnList,cardGapList})option.ApplyMetrics();
            foreach(var b in buttons){b.MinimumSize=new Size(0,(int)(27*scale));b.Margin=new Padding(Math.Max(2,rg/2));}
            int rh=Math.Max(24,(int)((24+rg)*scale));grid.RowTemplate.Height=rh;grid.ColumnHeadersHeight=Math.Max(30,(int)(31*scale));
            foreach(DataGridViewRow r in grid.Rows)r.Height=rh;
            ResizeActionCard();
        }
        private bool sizingCard;
        private void ResizeActionCard(){
            if(sizingCard||ownedFont==null||dashboard.ClientSize.Width<80||dashboard.ClientSize.Height<100)return;
            sizingCard=true;
            try{
                float scale=fontPct/100F*Math.Max(1F,CurrentAutoScaleDimensions.Width/96F);
                int headerHeight=Math.Max(34,(int)(35*scale));
                if(collapsed){dashboard.RowStyles[4].Height=headerHeight;return;}
                int available=Math.Max(100,dashboard.ClientSize.Width-dashboard.Padding.Horizontal-actionCard.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth-18);
                int line=0,lineHeight=0,total=0;
                foreach(Control c in flows[module].Controls){
                    var size=c.GetPreferredSize(Size.Empty);int width=Math.Min(available,size.Width+c.Margin.Horizontal);
                    if(line>0&&line+width>available){total+=lineHeight;line=0;lineHeight=0;}
                    line+=width;lineHeight=Math.Max(lineHeight,Math.Max(size.Height,c.MinimumSize.Height)+c.Margin.Vertical);
                }
                int needed=headerHeight+total+lineHeight+actionCard.Padding.Vertical+modules[module].Padding.Vertical+flows[module].Padding.Vertical+24;
                int cap=Math.Max(headerHeight+40,dashboard.ClientSize.Height-dashboard.Padding.Vertical-(int)(dashboard.RowStyles[0].Height+dashboard.RowStyles[1].Height+dashboard.RowStyles[2].Height+dashboard.RowStyles[5].Height)-Math.Max(90,(int)(150*scale)));
                dashboard.RowStyles[4].Height=Math.Min(Math.Max(headerHeight+42,needed),cap);
            }finally{sizingCard=false;}
        }
        protected void ShowStatus(string message){status.Text=message??"";hints.SetToolTip(status,status.Text);}
        protected override void Dispose(bool disposing){
            if(disposing)hints.Dispose();
            base.Dispose(disposing);
            if(disposing){foreach(var f in contentFonts.Values)f.Dispose();contentFonts.Clear();ownedFont=null;titleFont=null;}
        }
    }

    // One font/theme/density profile from the active LMP surface, no per-dialog registry reads.
    internal sealed class UiAppearance {
        internal readonly UiTheme Theme;internal readonly Font Font;internal readonly bool Compact;internal readonly string RowSpacing,ColumnSpacing,CardSpacing;
        internal float Scale=>Math.Max(.9F,Font.SizeInPoints/9F);
        internal int Pad=>Math.Max(8,(int)((CardSpacing=="Gọn"?8:CardSpacing=="Tiêu chuẩn"?10:12)*Scale));
        internal int ButtonHeight=>Math.Max(25,(int)(27*Scale));
        internal int FieldHeight=>Math.Max(29,(int)((27+(RowSpacing=="Gọn"?4:RowSpacing=="Tiêu chuẩn"?6:8))*Scale));
        internal int HeaderHeight=>Math.Max(32,(int)(35*Scale));
        internal int FooterHeight=>Math.Max(42,(int)((Compact?45:52)*Scale));
        internal int ItemHeight=>Math.Max(20,(int)Math.Round(26*Scale));
        internal UiAppearance(UiTheme theme,Font font,bool compact,string row=null,string column="Tiêu chuẩn",string card="Gọn"){Theme=theme;Font=font;Compact=compact;RowSpacing=row??(compact?"Gọn":"Thoáng");ColumnSpacing=column;CardSpacing=card;}
    }
    // HCF typography tokens: base 12 DIP (9pt), hints 11 DIP (8.25pt),
    // section titles 12 DIP Segoe UI Semibold; four user size choices only.
    internal static class UiTypography {
        private static readonly Dictionary<int,Font> roles=new Dictionary<int,Font>();
        private static Font Get(float scale,int role){
            int pct=Math.Min(120,Math.Max(90,(int)Math.Round(scale*100)));int key=pct*10+role;
            lock(roles){Font f;if(!roles.TryGetValue(key,out f)){
                f=new Font(role==0?"Segoe UI":"Segoe UI Semibold",(role==0||role==2?8.25F:9F)*pct/100F,FontStyle.Regular);
                roles.Add(key,f);
            }return f;}
        }
        internal static Font Hint(float scale)=>Get(scale,0);
        internal static Font Semibold(float scale)=>Get(scale,1);
        internal static Font Rail(float scale)=>Get(scale,2);
    }
    internal static class UiKit {
        internal static Label Heading(Form owner,string text,UiAppearance look){
            var font=UiTypography.Semibold(look.Scale);
            return new Label{Text=text,Dock=DockStyle.Fill,Font=font,ForeColor=look.Theme.Ink,TextAlign=ContentAlignment.MiddleLeft,Tag="heading",AutoEllipsis=true,Margin=new Padding(2,0,0,0)};
        }
        internal static void ApplyDialog(Form form,UiAppearance look){
            form.Font=look.Font;form.AutoScaleMode=AutoScaleMode.Dpi;if(form is UiDialogBase host)host.Theme=look.Theme;
            ApplyControl(form,look,true);
        }
        internal static void ApplyControl(Control c,UiAppearance look,bool dialog){
            var theme=look.Theme;string role=Convert.ToString(c.Tag);
            if(c is Label)c.Font=role=="heading"?UiTypography.Semibold(look.Scale):role=="hint"?UiTypography.Hint(look.Scale):look.Font;
            else if(c is UiButton button)c.Font=button.SectionHeader?UiTypography.Semibold(look.Scale):button.RailKind>=0&&button.RailKind!=3?UiTypography.Rail(look.Scale):look.Font;
            else if(c is UiOption||c is TextBox||c is ListBox||c is NumericUpDown||c is CheckBox||c is DataGridView||c is TabControl)c.Font=look.Font;
            if(c is UiCardTable card){card.Theme=theme;card.BackColor=theme.CardBottom;card.Invalidate();}
            else if(c is UiButton b){b.Theme=theme;b.ForeColor=theme.Ink;if(dialog){b.MinimumSize=new Size(b.MinimumSize.Width,Math.Max(b.MinimumSize.Height,look.ButtonHeight));b.Margin=new Padding(look.Compact?3:4);}b.Invalidate();}
            else if(c is UiOption option){option.Theme=theme;option.BackColor=theme.Input;option.ForeColor=theme.Ink;option.ApplyMetrics();option.Invalidate();}
            else if(c is TextBox tb){tb.BackColor=theme.Input;tb.ForeColor=theme.Ink;if(dialog)tb.BorderStyle=BorderStyle.FixedSingle;}
            else if(c is NumericUpDown num){num.BackColor=theme.Input;num.ForeColor=theme.Ink;if(dialog)num.BorderStyle=BorderStyle.FixedSingle;}
            else if(c is ListBox list){list.BackColor=theme.Input;list.ForeColor=theme.Ink;if(dialog)list.BorderStyle=BorderStyle.FixedSingle;}
            else if(c is ComboBox){c.BackColor=theme.Input;c.ForeColor=theme.Ink;}
            else if(c is UiReviewTabs tabs){tabs.Theme=theme;tabs.BackColor=theme.Surface;tabs.ForeColor=theme.Ink;tabs.Invalidate();}
            else if(c is TabPage){c.BackColor=theme.Surface;c.ForeColor=theme.Ink;}
            else if(c is DataGridView grid){
                if(dialog){grid.EnableHeadersVisualStyles=false;grid.BackgroundColor=theme.Surface;grid.GridColor=theme.Border;grid.BorderStyle=BorderStyle.FixedSingle;
                    grid.ColumnHeadersDefaultCellStyle.BackColor=theme.Header;grid.ColumnHeadersDefaultCellStyle.ForeColor=theme.Ink;grid.ColumnHeadersDefaultCellStyle.Font=look.Font;grid.DefaultCellStyle.Font=look.Font;
                    grid.ColumnHeadersDefaultCellStyle.SelectionBackColor=theme.Header;grid.ColumnHeadersDefaultCellStyle.SelectionForeColor=theme.Ink;
                    grid.DefaultCellStyle.BackColor=theme.Input;grid.DefaultCellStyle.ForeColor=theme.Ink;
                    grid.DefaultCellStyle.SelectionBackColor=theme.Selection;grid.DefaultCellStyle.SelectionForeColor=theme.Ink;
                    grid.AlternatingRowsDefaultCellStyle.BackColor=theme.Card;grid.RowTemplate.Height=Math.Max(24,(int)((look.Compact?28:33)*look.Scale));
                    foreach(DataGridViewRow r in grid.Rows)r.Height=grid.RowTemplate.Height;
                    grid.ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;grid.ColumnHeadersHeight=Math.Max(30,(int)(31*look.Scale));
                }return;
            }
            else{c.BackColor=(c is Panel||c is Label||c is CheckBox)&&!(c is Form)?Color.Transparent:theme.Surface;c.ForeColor=Convert.ToString(c.Tag)=="heading"?theme.Ink:Convert.ToString(c.Tag)=="accent"?theme.AccentText:c is Label?theme.Muted:theme.Ink;}
            foreach(Control child in c.Controls)ApplyControl(child,look,dialog);
        }
        internal static Form LegacyForm(string title,int width,int height)=>new UiDialogBase{
            Text=title,Width=width,Height=height,StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,
            MinimumSize=new Size(Math.Min(width,390),Math.Min(height,290)),AutoScaleMode=AutoScaleMode.Dpi};
        internal static CheckedListBox LayoutChecklist(Form form,IEnumerable<string> names,string current,UiAppearance look){
            var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,Name="layoutChecklist"};
            foreach(var n in names)list.Items.Add(n,Core.Cmp.Equals(n,current));
            var all=new CheckBox{Text="Chọn tất cả Layout",Dock=DockStyle.Top,Height=look.FieldHeight,Name="layoutChecklistAll"};
            all.CheckedChanged+=(o,e)=>{for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,all.Checked);};
            form.Controls.Add(list);form.Controls.Add(all);return list;
        }
        internal static Form HiddenLayoutForm(bool hide,string[] names,bool[] marked,UiAppearance look){
            var f=LegacyForm(hide?"Ẩn Layout trong LMP":"Hiện lại Layout trong LMP",540,440);
            var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,Name="hiddenLayoutChecklist"};
            for(int i=0;i<names.Length;i++)list.Items.Add(names[i],marked[i]);
            var all=new CheckBox{Text="Chọn tất cả",Dock=DockStyle.Top,Height=look.FieldHeight,Name="hiddenLayoutAll"};
            all.CheckedChanged+=(o,e)=>{for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,all.Checked);};
            var note=new Label{Text="Chỉ ẩn/hiện danh sách LMP. Không xóa Layout, không đổi tab CAD, không giảm dung lượng DWG.",Dock=DockStyle.Top,Height=(int)(45*look.Scale),Tag="hint"};
            f.Controls.Add(list);f.Controls.Add(all);f.Controls.Add(note);
            LegacyFooter(f,false,look,hide?"Ẩn":"Hiện lại");return f;
        }
        internal static Form ResourceGrid(string title,string notice,string[] columns,IEnumerable<string[]> rows,UiAppearance look,bool selectable,string confirm,out DataGridView grid){
            var f=LegacyForm(title,730,535);f.MinimumSize=new Size(390,360);
            grid=new DataGridView{Dock=DockStyle.Fill,Name="resourceGrid",ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,MultiSelect=selectable,SelectionMode=DataGridViewSelectionMode.FullRowSelect,AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill};
            foreach(string col in columns)grid.Columns.Add("col"+grid.Columns.Count,col);
            foreach(var row in rows)grid.Rows.Add(row.Cast<object>().ToArray());
            var note=new Label{Text=notice,Dock=DockStyle.Top,Height=(int)(68*look.Scale),Name="resourceNotice",Tag="hint"};
            f.Controls.Add(grid);f.Controls.Add(note);LegacyFooter(f,!selectable,look,confirm);return f;
        }
        internal static Form ResourceInput(string title,string notice,string[] labels,string[] values,bool multiline,UiAppearance look,out TextBox[] inputs){
            var f=LegacyForm(title,560,multiline?450:300);f.MinimumSize=new Size(390,290);
            var host=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,AutoScroll=true,Padding=new Padding(look.Pad),RowCount=labels.Length*2+1};
            host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));host.RowStyles.Add(new RowStyle(SizeType.Absolute,(int)(72*look.Scale)));
            host.Controls.Add(new Label{Text=notice,Tag="hint",Dock=DockStyle.Fill},0,0);inputs=new TextBox[labels.Length];
            for(int i=0;i<labels.Length;i++){host.RowStyles.Add(new RowStyle(SizeType.Absolute,look.FieldHeight));host.RowStyles.Add(new RowStyle(multiline?SizeType.Percent:SizeType.Absolute,multiline?100:look.FieldHeight+7));
                host.Controls.Add(new Label{Text=labels[i],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,1+i*2);
                inputs[i]=new TextBox{Name="resourceInput"+i,AccessibleName=labels[i],Text=values[i],Dock=DockStyle.Fill,Multiline=multiline,ScrollBars=multiline?ScrollBars.Both:ScrollBars.None,WordWrap=false,MaxLength=262144};
                host.Controls.Add(inputs[i],0,2+i*2);
            }
            f.Controls.Add(host);LegacyFooter(f,false,look,"Xem tiếp");return f;
        }
        internal static void LegacyFooter(Form form,bool readOnly,UiAppearance look,string confirmText=null){
            var footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=look.FooterHeight,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(look.Pad/2,3,look.Pad/2,3)};
            var cancel=new UiButton{Text="Hủy",DialogResult=DialogResult.Cancel,AutoSize=true,MinimumSize=new Size((int)(76*look.Scale),look.ButtonHeight)};
            var ok=new UiButton{Text=readOnly?"Đóng":confirmText??"Áp dụng",DialogResult=DialogResult.OK,AutoSize=true,Primary=true,MinimumSize=new Size((int)(90*look.Scale),look.ButtonHeight)};
            if(!readOnly)footer.Controls.Add(cancel);else cancel.Dispose();footer.Controls.Add(ok);form.Controls.Add(footer);footer.SendToBack();
            var header=Heading(form,form.Text,look);header.Dock=DockStyle.Top;header.Height=look.HeaderHeight;header.Padding=new Padding(look.Pad/2,0,0,0);form.Controls.Add(header);header.SendToBack();
            form.AcceptButton=ok;form.CancelButton=readOnly?ok:cancel;ApplyDialog(form,look);
        }
    }

    // Port of HCF ba8687d VxtPaletteMaterials + VxtPaletteEnhancer.ApplyTheme/Accent.
    // All exact gradient stops, borders, radii and accent choices, no acrylic or window transparency.
    internal sealed class UiTheme {
        internal Color Surface,SurfaceTop,Card,CardBottom,Input,InputTop,Border,InputBorder,Header,HeaderBottom,Ink,Muted,Accent,AccentText,AccentBorder,Selection,Hover,ScrollThumb,PrimaryTop,PrimaryBottom,PrimaryInk;
        internal bool Light,Glass;internal float CardRadius,ControlRadius,RailRadius;
        private static UiTheme Material(string appTop,string appBottom,string cardTop,string cardBottom,string inputTop,string inputBottom,string border,string inputBorder,string hover,string headerTop,string headerBottom,string scrollThumb,float cardRadius=7,float controlRadius=5,float railRadius=6)=>new UiTheme{
            SurfaceTop=C(appTop),Surface=C(appBottom),Card=C(cardTop),CardBottom=C(cardBottom),InputTop=C(inputTop),Input=C(inputBottom),Border=C(border),InputBorder=C(inputBorder),Hover=C(hover),Header=C(headerTop),HeaderBottom=C(headerBottom),ScrollThumb=C(scrollThumb),CardRadius=cardRadius,ControlRadius=controlRadius,RailRadius=railRadius,Glass=true};
        internal static UiTheme Resolve(string skin)=>Resolve(skin,skin!="Frosted Light","Xanh HNL","Theo giao diện");
        private static UiTheme ResolveMaterial(string skin,bool dark){
            switch(skin){
                case "Liquid Glass": return dark?Material("#193044", "#14212E", "#304A5C", "#21313F", "#293F50", "#1B2734", "#4B6679", "#496275", "#34495C", "#304557", "#1E3040", "#7895A7", 8, 6, 7):Material("#DCECF7", "#C8DCEB", "#F3FAFF", "#DCEAF5", "#FFFFFF", "#E7F1F8", "#A7C5DA", "#97B4CA", "#D2E8F6", "#E9F5FD", "#D0E4F2", "#799CB7", 8, 6, 7);
                case "Liquid Glass Premium": return dark?Material("#1E2B39", "#171F29", "#2D3946", "#222B35", "#26323E", "#1B242E", "#405261", "#405160", "#35424F", "#273542", "#1A2631", "#657D8C"):Material("#E1EDF6", "#D1E1EE", "#F6FAFD", "#E3EDF5", "#FFFFFF", "#EAF2F7", "#B5CAD9", "#A7C0D1", "#DDECF7", "#EDF5FB", "#D6E6F1", "#829EAF");
                case "Titanium Graphite": return dark?Material("#252A31", "#1B1E24", "#353B44", "#272C33", "#2D323A", "#21252B", "#48505B", "#474E58", "#3B444E", "#313840", "#252930", "#758493", 7, 5, 6):Material("#D8DFE7", "#C7D0DA", "#F1F4F7", "#DCE3EB", "#FAFCFE", "#E8EEF3", "#ABB9C6", "#A0AEBC", "#D5E1EC", "#E9EDF2", "#D4DDE6", "#8297A8", 7, 5, 6);
                case "Frosted Light": return dark?Material("#263646", "#1B2532", "#384858", "#293543", "#303D4A", "#222D38", "#506276", "#52667A", "#405369", "#38495A", "#273543", "#899EAF", 8, 6, 7):Material("#DCE6EF", "#CCDCE9", "#F7FAFC", "#E0EAF2", "#FFFFFF", "#EEF4F8", "#B8CCDB", "#A6BFD0", "#D6EAF7", "#F0F6FA", "#D9E6EF", "#819BAF", 8, 6, 7);

                default:
                    var t=Material(dark?"#1B1F23":"#F3F6F8",dark?"#1B1F23":"#F3F6F8",dark?"#252A30":"#FFFFFF",dark?"#252A30":"#FFFFFF",dark?"#1E2328":"#FFFFFF",dark?"#1E2328":"#FFFFFF",dark?"#3B424A":"#D7E0E7",dark?"#4A535D":"#C7D2DC",dark?"#323941":"#EEF4F8",dark?"#0B1118":"#0F172A",dark?"#0B1118":"#0F172A",dark?"#72889B":"#819BAF",6,4,5);t.Glass=false;return t;
            }
        }
        internal static UiTheme Resolve(string skin,bool dark,string accent,string text){
            var t=ResolveMaterial(skin,dark);t.Light=!dark;
            t.Ink=C(dark?"#F1F5F9":"#172033");t.Muted=C(dark?"#AEB8C4":skin=="Cổ điển"?"#64748B":"#43576B");
            if(text=="Sáng"&&dark){t.Ink=C("#F8FAFC");t.Muted=C("#CBD5E1");}
            if(text=="Tối"&&!dark){t.Ink=C("#172033");t.Muted=C("#475569");}
            if(text=="Xanh HNL"){t.Ink=C(dark?"#93C5FD":"#1D4ED8");t.Muted=C(skin=="Cổ điển"?(dark?"#60A5FA":"#3B82F6"):(dark?"#93C5FD":"#24548A"));}
            string strong,soft,border;
            switch(accent){
                case "Cyan":strong="#22D3EE";soft=dark?"#12343B":"#ECFEFF";border=dark?"#155E75":"#A5F3FC";break;
                case "Xanh lá":strong="#22C55E";soft=dark?"#153622":"#F0FDF4";border=dark?"#166534":"#BBF7D0";break;
                case "Tím":strong="#A855F7";soft=dark?"#2D1B3D":"#FAF5FF";border=dark?"#6B21A8":"#E9D5FF";break;
                case "Cam":strong="#F97316";soft=dark?"#3B2415":"#FFF7ED";border=dark?"#9A3412":"#FED7AA";break;
                default:strong=dark?"#38BDF8":"#0284C7";soft=dark?"#102F3E":"#EAF8FE";border=dark?"#155E75":"#BAE6FD";break;
            }
            t.Accent=C(strong);t.AccentText=t.Accent;t.Selection=C(soft);t.AccentBorder=C(border);
            // Same HCF contrast correction, including light variants of all five materials.
            if(t.Glass){var surfaces=new[]{t.SurfaceTop,t.Surface,t.Card,t.CardBottom,t.InputTop,t.Input};for(int i=0;i<=20;i++){t.AccentText=Blend(t.Accent,dark?Color.White:Color.Black,i/20.0);if(surfaces.All(x=>Contrast(t.AccentText,x)>=4.5))break;}}
            t.PrimaryInk=Contrast(Color.Black,t.Accent)>=Contrast(Color.White,t.Accent)?Color.Black:Color.White;
            t.PrimaryTop=t.PrimaryBottom=t.Accent;if(t.Glass){var a=Blend(t.Accent,Color.White,.09);var b=Blend(t.Accent,Color.Black,.06);if(Contrast(t.PrimaryInk,a)>=4.5&&Contrast(t.PrimaryInk,b)>=4.5){t.PrimaryTop=a;t.PrimaryBottom=b;}}
            return t;
        }
        internal static Color Blend(Color a,Color b,double n)=>Color.FromArgb((int)Math.Round(a.R+(b.R-a.R)*n),(int)Math.Round(a.G+(b.G-a.G)*n),(int)Math.Round(a.B+(b.B-a.B)*n));
        private static double Channel(byte v){var s=v/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}
        private static double Luminance(Color c)=>.2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);
        private static double Contrast(Color a,Color b){double x=Luminance(a),y=Luminance(b);return(Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
        private static Color C(string hex)=>ColorTranslator.FromHtml(hex);
    }

    internal static class UiPaint {
        internal static Brush Fill(RectangleF r,Color top,Color bottom)=>top==bottom||r.Width<1||r.Height<1?(Brush)new SolidBrush(top):new LinearGradientBrush(r,top,bottom,LinearGradientMode.Vertical);
        internal static GraphicsPath Rounded(RectangleF r,float radius){var p=new GraphicsPath();radius=Math.Max(.5F,Math.Min(radius,Math.Min(r.Width,r.Height)/2));float d=2*radius;p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
        internal static void Card(Graphics g,Rectangle r,UiTheme t,bool accented=false){
            if(r.Width<4||r.Height<4)return;
            g.SmoothingMode=SmoothingMode.AntiAlias;var rr=new RectangleF(r.X+.5F,r.Y+.5F,r.Width-1,r.Height-1);
            using(var path=Rounded(rr,t.CardRadius))using(var brush=Fill(rr,accented?t.Selection:t.Card,accented?t.Selection:t.CardBottom))using(var pen=new Pen(accented?t.AccentBorder:t.Border,1)){g.FillPath(brush,path);g.DrawPath(pen,path);}
        }
    }
    internal sealed class UiCardTable:TableLayoutPanel {
        internal UiTheme Theme=UiTheme.Resolve("Cổ điển");
        internal bool Accented;
        internal UiCardTable(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);}
        protected override void OnPaintBackground(PaintEventArgs e){if(Width<1||Height<1)return;using(var brush=UiPaint.Fill(ClientRectangle,Theme.SurfaceTop,Theme.Surface))e.Graphics.FillRectangle(brush,ClientRectangle);UiPaint.Card(e.Graphics,ClientRectangle,Theme,Accented);}
    }
    internal class UiDialogBase:Form {
        internal UiTheme Theme=UiTheme.Resolve("Cổ điển");
        protected override void OnPaintBackground(PaintEventArgs e){if(Width<1||Height<1)return;using(var brush=UiPaint.Fill(ClientRectangle,Theme.SurfaceTop,Theme.Surface))e.Graphics.FillRectangle(brush,ClientRectangle);}
    }
    internal sealed class UiReviewTabs:TabControl {
        internal UiTheme Theme=UiTheme.Resolve("Cổ điển");
        internal UiReviewTabs(){DrawMode=TabDrawMode.OwnerDrawFixed;Padding=new Point(10,4);}
        // Native owner-draw covers only each tab, not the exposed strip/frame.
        // Paint only outside page content and tab rectangles; never overlay overflow arrows.
        protected override void WndProc(ref System.Windows.Forms.Message m){
            base.WndProc(ref m);
            if(Theme==null||!IsHandleCreated||TabCount==0||Width<10||Height<10)return;
            if(m.Msg==0x000F){using(var g=Graphics.FromHwnd(Handle))PaintFrame(g);}
            else if(m.Msg==0x0318&&m.WParam!=IntPtr.Zero){using(var g=Graphics.FromHdc(m.WParam))PaintFrame(g);}
        }
        private void PaintFrame(Graphics g){
            var content=DisplayRectangle;
            using(var outside=new System.Drawing.Region(ClientRectangle)){
                outside.Exclude(content);
                for(int i=0;i<TabCount;i++){
                    var t=GetTabRect(i);
                    if(!ClientRectangle.Contains(t))return;
                    t.Inflate(1,1);outside.Exclude(t);
                }
                var state=g.Save();try{
                    g.SetClip(outside,CombineMode.Intersect);
                    using(var fill=new SolidBrush(Theme.Surface))g.FillRectangle(fill,ClientRectangle);
                    var frame=Rectangle.Inflate(content,1,1);using(var pen=new Pen(Theme.InputBorder))g.DrawRectangle(pen,frame);
                }finally{g.Restore(state);}
            }
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Index<0||e.Index>=TabPages.Count)return;
            var r=e.Bounds;bool selected=e.Index==SelectedIndex;
            using(var fill=new SolidBrush(selected?Theme.Selection:Theme.CardBottom))e.Graphics.FillRectangle(fill,r);
            using(var pen=new Pen(selected?Theme.AccentBorder:Theme.InputBorder))e.Graphics.DrawRectangle(pen,r.X,r.Y,Math.Max(1,r.Width-1),Math.Max(1,r.Height-1));
            TextRenderer.DrawText(e.Graphics,TabPages[e.Index].Text,Font,Rectangle.Inflate(r,-5,-1),selected?Theme.Ink:Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            if(Focused&&(e.State&System.Windows.Forms.DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(r,-3,-3),Theme.Ink,Theme.CardBottom);
        }
    }
    // Owner-drawn native dropdown. Windows defaults would paint white fields on dark
    // themes; keep the OS combo arrow/menu and keyboard behavior, theme its actual content.
    internal sealed class UiOption : ComboBox {
        internal UiTheme Theme=UiTheme.Resolve("Cổ điển");
        internal UiOption(){DrawMode=System.Windows.Forms.DrawMode.OwnerDrawFixed;DropDownStyle=ComboBoxStyle.DropDownList;FlatStyle=FlatStyle.Flat;}
        [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam);
        internal void ApplyMetrics(){
            if(!IsHandleCreated||IsDisposed)return;
            using(var g=CreateGraphics()){
                float scale=Math.Max(.9F,Font.SizeInPoints/9F)*g.DpiY/96F;
                int popup=Math.Max(20,(int)Math.Round(26*scale));
                int closed=Math.Max(18,(int)Math.Round(21*scale));
                if(ItemHeight!=popup)ItemHeight=popup;
                SendMessage(Handle,0x0153,new IntPtr(-1),new IntPtr(closed)); // CB_SETITEMHEIGHT, closed display
            }
        }
        protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);ApplyMetrics();}
        protected override void OnFontChanged(EventArgs e){base.OnFontChanged(e);ApplyMetrics();}
        protected override void WndProc(ref System.Windows.Forms.Message m){
            base.WndProc(ref m);
            if(Theme==null||!IsHandleCreated||Width<5||Height<5||DropDownStyle!=ComboBoxStyle.DropDownList)return;
            if(m.Msg==0x000F){using(var g=Graphics.FromHwnd(Handle))PaintChrome(g);}
            else if(m.Msg==0x0318&&m.WParam!=IntPtr.Zero){using(var g=Graphics.FromHdc(m.WParam))PaintChrome(g);}
        }
        private void PaintChrome(Graphics g){
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var background=new SolidBrush(Parent==null||Parent.BackColor==Color.Transparent?Theme.CardBottom:Parent.BackColor))g.FillRectangle(background,ClientRectangle);
            var r=new RectangleF(.5F,.5F,Width-1,Height-1);int arrow=Math.Max(24,(int)Math.Round(28*g.DpiX/96F*Math.Max(.9F,Font.SizeInPoints/9F)));
            using(var path=UiPaint.Rounded(r,Theme.ControlRadius))using(var fill=UiPaint.Fill(r,Theme.InputTop,Theme.Input))using(var pen=new Pen(Focused||DroppedDown?Theme.AccentText:Theme.InputBorder,1)){
                g.FillPath(fill,path);g.DrawPath(pen,path);g.DrawLine(pen,Width-arrow,2,Width-arrow,Height-3);
            }
            var fg=Enabled?Theme.Ink:Theme.Muted;float x=Width-arrow/2F,y=Height/2F;
            using(var brush=new SolidBrush(fg))g.FillPolygon(brush,new[]{new PointF(x-4,y-2),new PointF(x+4,y-2),new PointF(x,y+3)});
            if(SelectedIndex>=0){
                int left=Math.Max(6,(int)Math.Round(8*g.DpiX/96F));if(Name=="pref1"){var sample=UiTheme.Resolve(GetItemText(SelectedItem));var swatch=new RectangleF(left,(Height-14)/2F,14,14);using(var path=UiPaint.Rounded(swatch,3))using(var brush=UiPaint.Fill(swatch,sample.Card,sample.CardBottom))using(var pen=new Pen(Theme.AccentText,1)){g.FillPath(brush,path);g.DrawPath(pen,path);}left+=20;}
                TextRenderer.DrawText(g,GetItemText(SelectedItem),Font,new Rectangle(left,1,Math.Max(1,Width-arrow-left-4),Height-2),fg,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
        }
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Bounds.Width<1||e.Bounds.Height<1)return;
            bool edit=(e.State&System.Windows.Forms.DrawItemState.ComboBoxEdit)!=0;
            bool selected=!edit&&(e.State&System.Windows.Forms.DrawItemState.Selected)!=0;
            var bg=selected?Theme.Selection:Theme.Input;
            using(var brush=new SolidBrush(bg))e.Graphics.FillRectangle(brush,e.Bounds);
            int index=e.Index>=0?e.Index:SelectedIndex;
            if(index>=0&&index<Items.Count){
                int pad=Math.Max(6,(int)Math.Round(8*e.Graphics.DpiX/96F*Math.Max(.9F,Font.SizeInPoints/9F)));var bounds=new Rectangle(e.Bounds.X+pad,e.Bounds.Y,Math.Max(1,e.Bounds.Width-2*pad),e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics,GetItemText(Items[index]),Font,bounds,Theme.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
            if(!edit&&(e.State&System.Windows.Forms.DrawItemState.Focus)!=0)ControlPaint.DrawFocusRectangle(e.Graphics,e.Bounds,Theme.Ink,bg);
        }
    }

    // One anti-aliased vector template. No clipped Region, no image/DPI raster resampling.
    internal sealed class UiButton : Button {
        internal UiTheme Theme=UiTheme.Resolve("Cổ điển");
        internal bool Primary,Selected,SectionHeader,Collapsed;
        internal int RailKind=-1;
        private bool hover,pressed;
        internal UiButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);}
        protected override void OnMouseEnter(EventArgs e){hover=true;base.OnMouseEnter(e);Invalidate();}
        protected override void OnMouseLeave(EventArgs e){hover=false;pressed=false;base.OnMouseLeave(e);Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){pressed=e.Button==MouseButtons.Left;base.OnMouseDown(e);Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){pressed=false;base.OnMouseUp(e);Invalidate();}
        protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
        public override Size GetPreferredSize(Size proposedSize){
            if(!AutoSize||RailKind>=0)return base.GetPreferredSize(proposedSize);
            var text=TextRenderer.MeasureText(Text,Font,new Size(int.MaxValue,int.MaxValue),TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            return new Size(Math.Max(MinimumSize.Width,text.Width+Padding.Horizontal+10),Math.Max(MinimumSize.Height,text.Height+Padding.Vertical+4));
        }
        protected override void OnPaint(PaintEventArgs e){
            if(Width<4||Height<4)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(Parent==null||Parent.BackColor==Color.Transparent?Theme.CardBottom:Parent.BackColor);
            var r=new RectangleF(.5F,.5F,Width-1,Height-1);float radius=RailKind>=0?Theme.RailRadius:Theme.ControlRadius;
            if(SectionHeader){using(var b=UiPaint.Fill(r,Theme.Card,Theme.CardBottom))g.FillRectangle(b,r);TextRenderer.DrawText(g,Text,Font,new Rectangle(6,0,Math.Max(1,Width-26),Height),Theme.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);float x=Width-13,y=Height/2F;using(var pen=new Pen(Theme.AccentText,1.7F)){if(Collapsed)g.DrawLines(pen,new[]{new PointF(x-2,y-4),new PointF(x+2,y),new PointF(x-2,y+4)});else g.DrawLines(pen,new[]{new PointF(x-4,y-2),new PointF(x,y+2),new PointF(x+4,y-2)});}return;}
            bool rail=RailKind>=0&&RailKind!=3,active=Selected||Focused;
            Color top=Primary&&Enabled?Theme.PrimaryTop:Selected?Theme.Selection:Theme.InputTop;
            Color bottom=Primary&&Enabled?Theme.PrimaryBottom:Selected?Theme.Selection:Theme.Input;
            Color stroke=Primary||active?Theme.AccentText:Theme.InputBorder;
            if(rail&&!Selected&&!hover){top=bottom=Theme.CardBottom;stroke=Color.Transparent;}
            if(hover&&Enabled){top=bottom=rail?Theme.Selection:Theme.Hover;stroke=Theme.AccentText;}
            if(pressed&&Enabled){top=UiTheme.Blend(top,Color.Black,.12);bottom=UiTheme.Blend(bottom,Color.Black,.12);}
            if(!Enabled){top=bottom=Theme.CardBottom;stroke=Theme.Border;}
            Color fg=!Enabled?Theme.Muted:Primary&&!hover?Theme.PrimaryInk:Selected?Theme.AccentText:rail?Theme.Muted:Theme.Ink;
            using(var path=UiPaint.Rounded(r,radius)){
                using(var brush=UiPaint.Fill(r,top,bottom))g.FillPath(brush,path);
                if(stroke.A!=0)using(var pen=new Pen(stroke,1))g.DrawPath(pen,path);
            }
            Color fill=bottom;
            if(RailKind>=0)DrawRail(g,fg);
            else{
                var tr=new Rectangle(Padding.Left+4,1,Math.Max(1,Width-Padding.Horizontal-8),Height-2);
                var align=TextAlign==ContentAlignment.MiddleLeft?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter;
                TextRenderer.DrawText(g,Text,Font,tr,fg,align|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            }
            if(Focused&&ShowFocusCues){var focus=Rectangle.Inflate(ClientRectangle,-4,-4);if(focus.Width>0&&focus.Height>0)ControlPaint.DrawFocusRectangle(g,focus,fg,fill);}
        }
        private static GraphicsPath Rounded(RectangleF r,float radius){var p=new GraphicsPath();float d=2*radius;p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
        private void DrawRail(Graphics g,Color fg){
            float x=Width/2F,y=RailKind==3?Height/2F:16F;
            using(var pen=new Pen(fg,1.8F)){pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
                if(RailKind==0){g.DrawRectangle(pen,x-7,y-7,14,14);g.DrawLine(pen,x-4,y-2,x+4,y-2);g.DrawLine(pen,x-4,y+2,x+4,y+2);}
                else if(RailKind==1){g.DrawArc(pen,x-8,y-8,16,16,175,190);g.DrawLine(pen,x,y,x+4,y-4);g.DrawLine(pen,x-7,y+5,x+7,y+5);}
                else if(RailKind==2){g.DrawRectangle(pen,x-6,y-8,12,16);g.DrawLine(pen,x-3,y-1,x+3,y-1);g.DrawLine(pen,x-3,y+3,x+3,y+3);}
                else if(RailKind==4){g.DrawRectangle(pen,x-8,y-6,16,12);g.DrawLine(pen,x-4,y-3,x+4,y-3);g.DrawLine(pen,x-4,y+2,x+4,y+2);}
                else if(RailKind==5){g.DrawRectangle(pen,x-7,y-6,14,12);g.DrawRectangle(pen,x-4,y-3,8,6);}
                else if(RailKind==7){g.DrawRectangle(pen,x-8,y-7,13,14);g.DrawLine(pen,x+5,y-4,x+8,y-4);g.DrawLine(pen,x+5,y,x+8,y);g.DrawLine(pen,x+5,y+4,x+8,y+4);g.DrawLine(pen,x-5,y-2,x+2,y-2);g.DrawLine(pen,x-5,y+2,x+2,y+2);}
                else if(RailKind==6){g.DrawRectangle(pen,x-6,y-8,12,16);for(int t=-4;t<=4;t+=4)g.DrawLine(pen,x-3,y+t,x+3,y+t);}
                else if(RailKind==8){for(int t=-5;t<=5;t+=5){g.DrawLine(pen,x-8,y+t,x,y+t-3);g.DrawLine(pen,x,y+t-3,x+8,y+t);}}
                else if(RailKind==9){g.DrawEllipse(pen,x-8,y-5,9,10);g.DrawEllipse(pen,x-1,y-5,9,10);}
                else if(RailKind==10){g.DrawRectangle(pen,x-7,y-7,14,14);g.DrawRectangle(pen,x-3,y-3,6,6);}
                else if(RailKind==11){g.DrawLine(pen,x-6,y-6,x+6,y-6);g.DrawLine(pen,x,y-6,x,y+7);g.DrawLine(pen,x-3,y+7,x+3,y+7);}
                else {g.DrawEllipse(pen,x-6,y-6,12,12);g.DrawEllipse(pen,x-2,y-2,4,4);for(int a=0;a<8;a++){double t=a*Math.PI/4;g.DrawLine(pen,x+6*(float)Math.Cos(t),y+6*(float)Math.Sin(t),x+9*(float)Math.Cos(t),y+9*(float)Math.Sin(t));}}
            }
            if(RailKind==3)return;
            var state=g.Save();try{g.TranslateTransform(x,Height/2F+11);g.RotateTransform(-90);using(var brush=new SolidBrush(fg))using(var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter})g.DrawString(Text,Font,brush,new RectangleF(-(Height-29)/2F,-Width/2F,Height-29,Width),sf);}finally{g.Restore(state);}
        }
    }
    internal sealed class SheetSetPlanDialog:UiDialogBase {
        private readonly SheetSetPlan plan;private readonly DataGridView table=new DataGridView();private readonly Label status=new Label();
        private readonly UiOption subset=new UiOption();
        private readonly TextBox prefix=new TextBox(),suffix=new TextBox(),find=new TextBox(),repl=new TextBox(),titlePrefix=new TextBox(),titleSuffix=new TextBox();
        private readonly NumericUpDown start=new NumericUpDown{Minimum=0,Maximum=1000000000,Value=1},step=new NumericUpDown{Minimum=1,Maximum=1000000000,Value=1},pad=new NumericUpDown{Minimum=1,Maximum=12,Value=2};
        private readonly CheckBox num=new CheckBox{Text="Đánh lại Number",AutoSize=true,Name="sheetSetNumber"},title=new CheckBox{Text="Sửa Title",AutoSize=true,Name="sheetSetTitle"};
        private readonly UiTheme theme;private readonly UiAppearance look;private readonly string[] properties;
        internal SheetSetPlanDialog(SheetSetPlan p,UiAppearance appearance){
            plan=p;look=appearance;theme=appearance.Theme;var t=theme;properties=p.After[0].Custom.Keys.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).ToArray();
            Text="Sheet Set · Bản xem trước (không ghi DST)";Width=1050;Height=690;MinimumSize=new Size(630,480);StartPosition=FormStartPosition.CenterScreen;
            Font=look.Font;AutoScaleMode=AutoScaleMode.Dpi;BackColor=t.Surface;ForeColor=t.Ink;
            var host=new UiCardTable{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(look.Pad)};
            host.RowStyles.Add(new RowStyle(SizeType.Absolute,look.HeaderHeight));host.RowStyles.Add(new RowStyle(SizeType.Absolute,Math.Max(42,(int)(42*look.Scale))));
            host.RowStyles.Add(new RowStyle(SizeType.Absolute,look.FieldHeight+8));host.RowStyles.Add(new RowStyle(SizeType.Percent,100));host.RowStyles.Add(new RowStyle(SizeType.Absolute,Math.Max(130,(int)(130*look.Scale))));host.RowStyles.Add(new RowStyle(SizeType.Absolute,look.FooterHeight));
            host.Controls.Add(UiKit.Heading(this,"Sheet Set · phương án CSV",look),0,0);
            var notice=new Label{Text="Dữ liệu từ CSV do người dùng cung cấp, chưa xác minh trực tiếp Sheet Set Manager. Sửa Number, Title, thuộc tính riêng chỉ lập phương án; DST và DWG không bị thay đổi.",Dock=DockStyle.Fill,Tag="hint"};host.Controls.Add(notice,0,1);
            var selection=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true};subset.Name="sheetSetSubset";subset.Theme=t;subset.DropDownStyle=ComboBoxStyle.DropDownList;subset.Width=220;subset.Items.Add("(Tất cả subset)");
            foreach(var s in p.After.Select(x=>x.Subset).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x))subset.Items.Add(s.Length==0?"(Sheet gốc)":s);
            subset.SelectedIndex=0;selection.Controls.Add(new Label{Text="Subset:",AutoSize=true,Margin=new Padding(2,8,2,2)});selection.Controls.Add(subset);
            AddButton(selection,"Chọn theo subset",()=>SetSelection(true));AddButton(selection,"Bỏ chọn tất cả",()=>SetSelection(false));
            host.Controls.Add(selection,0,2);
            table.Name="sheetSetGrid";table.Dock=DockStyle.Fill;table.AllowUserToAddRows=false;table.AllowUserToDeleteRows=false;table.RowHeadersVisible=false;table.AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.None;table.BackgroundColor=t.Card;
            table.EnableHeadersVisualStyles=false;table.ColumnHeadersDefaultCellStyle.BackColor=t.Header;table.ColumnHeadersDefaultCellStyle.ForeColor=t.Ink;table.DefaultCellStyle.BackColor=t.Input;table.DefaultCellStyle.ForeColor=t.Ink;table.DefaultCellStyle.SelectionBackColor=t.Selection;table.DefaultCellStyle.SelectionForeColor=t.Ink;
            table.Columns.Add(new DataGridViewCheckBoxColumn{HeaderText="Chọn",Width=52,SortMode=DataGridViewColumnSortMode.NotSortable});
            Column("Subset",135,true);Column("Number cũ",94,true);Column("Number mới",105,false);Column("Title cũ",180,true);Column("Title mới",200,false);Column("DWG",160,true);Column("Layout",102,true);
            foreach(var property in properties)Column(property,125,false);
            for(int i=0;i<p.After.Count;i++){
                var a=p.After[i];var b=p.Before[i];var values=new List<object>{false,a.Subset,b.Number,a.Number,b.Title,a.Title,a.Dwg,a.Layout};foreach(var property in properties)values.Add(a.Custom[property]);
                int r=table.Rows.Add(values.ToArray());table.Rows[r].Tag=i;
            }
            host.Controls.Add(table,0,3);
            var edits=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,AutoScroll=true,Padding=new Padding(0,6,0,0)};
            edits.Controls.Add(num);Field(edits,"Tiền tố",prefix,105);Field(edits,"Bắt đầu",start,85);Field(edits,"Bước",step,78);Field(edits,"Số chữ số",pad,68);Field(edits,"Hậu tố",suffix,90);
            edits.SetFlowBreak(suffix,true);edits.Controls.Add(title);Field(edits,"Tìm",find,100);Field(edits,"Thay",repl,100);Field(edits,"Tiền tố",titlePrefix,100);Field(edits,"Hậu tố",titleSuffix,100);
            edits.SetFlowBreak(titleSuffix,true);AddButton(edits,"Áp phương án vào các dòng chọn",Batch);AddButton(edits,"Kiểm tra trùng / liên kết",Validate);host.Controls.Add(edits,0,4);
            var footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2};footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status.Dock=DockStyle.Fill;status.TextAlign=ContentAlignment.MiddleLeft;status.AutoEllipsis=true;status.Text=p.After.Count+" sheet · Không ghi DST";footer.Controls.Add(status,0,0);
            var actions=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,WrapContents=false};AddButton(actions,"Xuất phương án XML",Export,true);AddButton(actions,"Đóng",Close);footer.Controls.Add(actions,1,0);host.Controls.Add(footer,0,5);
            Controls.Add(host);UiKit.ApplyDialog(this,look);
        }
        private void Column(string text,int width,bool readOnly){table.Columns.Add(new DataGridViewTextBoxColumn{HeaderText=text,Width=width,ReadOnly=readOnly,SortMode=DataGridViewColumnSortMode.NotSortable});}
        private void Field(FlowLayoutPanel f,string name,Control box,int width){f.Controls.Add(new Label{Text=name,AutoSize=true,Margin=new Padding(2,7,0,2)});box.Width=width;box.BackColor=theme.Input;box.ForeColor=theme.Ink;f.Controls.Add(box);}
        private void AddButton(FlowLayoutPanel flow,string text,Action a,bool primary=false){var btn=new UiButton{Text=text,AutoSize=true,MinimumSize=new Size(0,29),Primary=primary,Theme=theme};btn.Click+=(s,e)=>{try{a();}catch(System.Exception ex){MessageBox.Show(this,ex.Message,"Sheet Set",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};flow.Controls.Add(btn);}
        private void Sync(){table.EndEdit();foreach(DataGridViewRow r in table.Rows){int i=(int)r.Tag;var a=plan.After[i];a.Number=Convert.ToString(r.Cells[3].Value)??"";a.Title=Convert.ToString(r.Cells[5].Value)??"";for(int k=0;k<properties.Length;k++)a.Custom[properties[k]]=Convert.ToString(r.Cells[k+8].Value)??"";}}
        private void SetSelection(bool yes){table.EndEdit();string scope=Convert.ToString(subset.SelectedItem);foreach(DataGridViewRow r in table.Rows){string current=plan.After[(int)r.Tag].Subset;r.Cells[0].Value=yes&&(subset.SelectedIndex==0||(scope=="(Sheet gốc)"&&current=="")||string.Equals(scope,current,StringComparison.OrdinalIgnoreCase)||current.StartsWith(scope+" / ",StringComparison.OrdinalIgnoreCase));}}
        private void Batch(){Sync();if(!num.Checked&&!title.Checked)throw new InvalidOperationException("Chọn Number hoặc Title trước.");var ids=table.Rows.Cast<DataGridViewRow>().Where(r=>Convert.ToBoolean(r.Cells[0].Value)).Select(r=>plan.After[(int)r.Tag].Id).ToArray();
            plan.Batch(ids,num.Checked,prefix.Text,(int)start.Value,(int)step.Value,(int)pad.Value,suffix.Text,title.Checked,find.Text,repl.Text,titlePrefix.Text,titleSuffix.Text);
            foreach(DataGridViewRow r in table.Rows){var a=plan.After[(int)r.Tag];r.Cells[3].Value=a.Number;r.Cells[5].Value=a.Title;}
            status.Text="Đã lập phương án · "+ids.Length+" sheet được chọn; chưa lưu DST"; }
        private void Validate(){Sync();var errors=plan.Issues();status.Text=errors.Count==0?"Không thấy lỗi trong CSV · liên kết Layout và DST native chưa kiểm tra":errors.Count+" vấn đề · xem báo cáo";
            MessageBox.Show(this,errors.Count==0?status.Text:string.Join("\n",errors.Take(60).ToArray())+(errors.Count>60?"\n… còn "+(errors.Count-60)+" vấn đề":""),"Kiểm tra phương án",MessageBoxButtons.OK,errors.Count==0?MessageBoxIcon.Information:MessageBoxIcon.Warning);}
        private void Export(){Sync();using(var dialog=new SaveFileDialog{Filter="Phương án Sheet Set (*.xml)|*.xml",DefaultExt="xml",AddExtension=true,OverwritePrompt=false}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;plan.Export(dialog.FileName);status.Text="Đã xuất phương án XML · DST không thay đổi";}}
    }
#if !HNL_LAYOUT_UI_SMOKE
    // Exact installed-host SSO metadata probe. REGKIND_NONE; no COM server activation, no registration,
    // no interop generation, no file/DST write and no fallback to another AutoCAD version.
    internal static class SheetSetNativeProbe {
        [System.Runtime.InteropServices.DllImport("oleaut32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        private static extern int LoadTypeLibEx(string path,int regKind,out System.Runtime.InteropServices.ComTypes.ITypeLib lib);
        internal static string Inspect(){
            string exe;using(var process=System.Diagnostics.Process.GetCurrentProcess())exe=process.MainModule.FileName;
            if(!string.Equals(Path.GetFileName(exe),"acad.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Cần chạy trong AutoCAD chính thức để kiểm tra SSO.");
            int major=System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileMajorPart;
            if(major<20||major>40)throw new InvalidOperationException("Không nhận diện phiên bản SSO của AutoCAD.");
            string name="AcSmComponents"+major.ToString(CultureInfo.InvariantCulture)+".tlb";
            string shared=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Common Files","Autodesk Shared",name);
            string installed=Path.Combine(Path.GetDirectoryName(exe),name);
            var exact=new[]{shared,installed}.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).ToArray();
            if(exact.Length==0)throw new InvalidOperationException("Không tìm thấy "+name+" đúng phiên bản; không chọn TLB khác.");
            string digest=SheetSetPlan.FileHash(exact[0]);
            if(exact.Any(x=>SheetSetPlan.FileHash(x)!=digest))throw new InvalidOperationException("Có hai TLB cùng phiên bản nhưng khác nội dung; cần xác minh cài đặt AutoCAD.");
            System.Runtime.InteropServices.ComTypes.ITypeLib lib=null;IntPtr attr=IntPtr.Zero;
            try{
                int hr=LoadTypeLibEx(exact[0],2,out lib);if(hr<0||lib==null)System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(hr<0?hr:unchecked((int)0x80004005));
                lib.GetLibAttr(out attr);
                var meta=(System.Runtime.InteropServices.ComTypes.TYPELIBATTR)System.Runtime.InteropServices.Marshal.PtrToStructure(attr,typeof(System.Runtime.InteropServices.ComTypes.TYPELIBATTR));
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int count=lib.GetTypeInfoCount();if(count<1||count>4096)throw new InvalidDataException("Số kiểu trong TLB không hợp lệ.");
                for(int i=0;i<count;i++){string type,doc,help;int ctx;lib.GetDocumentation(i,out type,out doc,out ctx,out help);names.Add(type);}
                string[] required={"AcSmSheetSetMgr","IAcSmSheetSetMgr","IAcSmDatabase","IAcSmSheet","IAcSmSubset","IAcSmObjectId","IAcSmCustomPropertyBag","IAcSmEnumComponent"};
                var absent=required.Where(x=>!names.Contains(x)).ToArray();
                if(SheetSetPlan.FileHash(exact[0])!=digest)throw new InvalidOperationException("TLB thay đổi trong lúc kiểm tra.");
                return "AutoCAD major: "+major+"\nTLB: "+exact[0]+"\nSHA-256: "+digest+"\nLIBID: "+meta.guid+" · "+meta.wMajorVerNum+"."+meta.wMinorVerNum+"\nKiểu: "+count+
                    "\n"+(absent.Length==0?"Có đủ tên kiểu SSO cần thiết.":"Thiếu tên kiểu: "+string.Join(", ",absent))+
                    "\n\nĐây chỉ là bằng chứng metadata, chưa thử COM đọc/ghi DST. Sheet Set Manager for Web không được hỗ trợ. Không cập nhật registry hoặc tạo DLL.";
            }finally{if(lib!=null){if(attr!=IntPtr.Zero)lib.ReleaseTLibAttr(attr);System.Runtime.InteropServices.Marshal.ReleaseComObject(lib);}}
        }
    }
#endif
}
