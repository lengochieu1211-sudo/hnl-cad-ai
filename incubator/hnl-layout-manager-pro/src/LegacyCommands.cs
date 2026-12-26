using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using WF=System.Windows.Forms;
using SD=System.Drawing;
using A=Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(HnlLayout.LegacyCommands))]
namespace HnlLayout {
    public sealed class LegacyCommands {
        private static string[] savedFreeze;
        private static void Run(string command,Action<Document> work){
            var d=A.DocumentManager.MdiActiveDocument;if(d==null)return;
            var supplied=d.Editor.GetString(new PromptStringOptions("\nHNL Tool - Mã tác vụ nội bộ: "){AllowSpaces=false});
            if(supplied.Status!=PromptStatus.OK)return;
            if(!Entry.BeginLegacy(d,command,supplied.StringResult)){d.Editor.WriteMessage("\nHNL Layout | Tác vụ đã hết hạn hoặc DWG đã đổi. Mở LTO và chọn lại công cụ.");return;}
            string result="Kết thúc thao tác.";
            try{work(d);}catch(System.Exception ex){result="Lỗi: "+ex.Message;d.Editor.WriteMessage("\nHNL Layout | "+ex.Message);}
            finally{Entry.EndLegacy(d,command,result);}
        }
        private static bool Confirm(string message)=>WF.MessageBox.Show(message,"HNL Layout",WF.MessageBoxButtons.YesNo,WF.MessageBoxIcon.Question,WF.MessageBoxDefaultButton.Button2)==WF.DialogResult.Yes;
        private static WF.Form Form(string title,int width=440,int height=440)=>UiKit.LegacyForm(title,width,height);
        private static UiOption Combo(IEnumerable<string> items){
            var v=new UiOption{Dock=WF.DockStyle.Top,DropDownStyle=WF.ComboBoxStyle.DropDownList};
            v.Items.AddRange(items.Cast<object>().ToArray());if(v.Items.Count>0)v.SelectedIndex=0;return v;
        }
        private static bool Show(WF.Form f,bool readOnly=false){
            UiKit.LegacyFooter(f,readOnly,Entry.ActiveAppearance);
            return A.ShowModalDialog(f)==WF.DialogResult.OK;
        }
        private static string Pick(string title,params string[] items){
            using(var f=Form(title,400,180)){var c=Combo(items);f.Controls.Add(c);return Show(f)?(string)c.SelectedItem:null;}
        }
        private static double? Scale(bool allowFit=false){
            using(var f=Form(allowFit?"Mẫu số 1:n; 0 = vừa khung":"Mẫu số tỷ lệ 1:n",400,180)){
                var n=new WF.NumericUpDown{Dock=WF.DockStyle.Top,Minimum=allowFit?0:1,Maximum=1000000,Value=allowFit?0:100,DecimalPlaces=2};
                f.Controls.Add(n);if(!Show(f))return null;if(n.Value>0&&n.Value<1)throw new InvalidOperationException("Mẫu số phải từ 1 trở lên hoặc 0 để vừa khung.");return n.Value==0?0:1/(double)n.Value;
            }
        }
        private static List<Layout> Layouts(Database db,Transaction tr){
            var dict=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);var result=new List<Layout>();
            foreach(DBDictionaryEntry e in dict){var l=(Layout)tr.GetObject(e.Value,OpenMode.ForRead);if(!l.ModelType)result.Add(l);}
            return result.OrderBy(x=>x.TabOrder).ToList();
        }
        // LayoutExists is unavailable in older SDKs. Check the actual layout dictionary without mutation.
        private static bool HasLayout(Document d,string name){
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                var dict=(DBDictionary)tr.GetObject(d.Database.LayoutDictionaryId,OpenMode.ForRead);
                return dict.Contains(name);
            }
        }
        private static string[] Names(Document d){
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var names=Layouts(d.Database,tr).Select(l=>l.LayoutName).ToArray();tr.Commit();return names;
            }
        }
        private static WF.CheckedListBox Checklist(WF.Form f,IEnumerable<string> names)=>UiKit.LayoutChecklist(f,names,LayoutManager.Current.CurrentLayout,Entry.ActiveAppearance);
        private static string[] PickLayouts(Document d,string title){
            using(var f=Form(title)){var list=Checklist(f,Names(d));return Show(f)?list.CheckedItems.Cast<string>().ToArray():null;}
        }
        private static ObjectId[] SelectVps(Document d){
            Cad.EnsurePaperSafe();if(d.Database.TileMode)throw new InvalidOperationException("Mở Layout trước.");
            var r=d.Editor.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn viewport: "});
            return r.Status==PromptStatus.OK?r.Value.GetObjectIds():null;
        }
        private static Viewport Vp(Transaction tr,ObjectId id,ObjectId owner,bool requireOn){
            var vp=tr.GetObject(id,OpenMode.ForRead)as Viewport;
            if(vp==null||vp.Number==1||vp.OwnerId!=owner||(requireOn&&!vp.On))
                throw new InvalidOperationException("Chỉ chọn viewport nổi hợp lệ; hủy toàn bộ nếu có đối tượng khác.");
            return vp;
        }
        [CommandMethod("HNL_LMP_APT")]
        public void Apt()=>Run("HNL_LMP_APT",d=>{
            Cad.EnsurePaperSafe();var mode=Pick("Phạm vi viewport","Chọn trực tiếp","Chọn các Layout");if(mode==null)return;
            var targets=new Dictionary<ObjectId,ObjectId>();
            if(mode=="Chọn trực tiếp"){var ids=SelectVps(d);if(ids==null)return;foreach(var id in ids)targets[id]=d.Database.CurrentSpaceId;}
            else{var names=PickLayouts(d,"Chọn Layout chứa viewport");if(names==null)return;
                using(var tr=d.Database.TransactionManager.StartTransaction()){
                    var layouts=Layouts(d.Database,tr).Where(x=>names.Contains(x.LayoutName,Core.Cmp)).ToList();if(layouts.Count!=names.Length)throw new InvalidOperationException("Layout đã thay đổi.");
                    foreach(var l in layouts){
                        var ids=l.GetViewports();if(ids.Count==0)throw new InvalidOperationException("Mở Layout "+l.LayoutName+" rồi thử lại.");
                        foreach(ObjectId id in ids.Cast<ObjectId>().Skip(1))targets[id]=l.BlockTableRecordId;
                    }tr.Commit();
                }
            }
            if(targets.Count==0)return;var action=Pick("Thao tác viewport","Khóa","Mở khóa","Bật","Tắt","Tỷ lệ");if(action==null)return;
            double? scale=null;if(action=="Tỷ lệ"){scale=Scale();if(!scale.HasValue)return;}
            if(!Confirm(action+" "+targets.Count+" viewport?"))return;
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var vps=targets.Select(x=>Vp(tr,x.Key,x.Value,false)).ToList();
                foreach(var v in vps){v.UpgradeOpen();switch(action){
                    case "Khóa":v.Locked=true;break;case "Mở khóa":v.Locked=false;break;case "Bật":v.On=true;break;case "Tắt":v.On=false;break;
                    default:bool locked=v.Locked,wasOn=v.On;v.Locked=false;v.On=false;v.CustomScale=scale.Value;v.On=wasOn;v.Locked=locked;break;
                }}tr.Commit();
            }d.Editor.Regen();
        });
        [CommandMethod("HNL_LMP_CVP1")]
        public void Capture()=>Run("HNL_LMP_CVP1",d=>{
            var ids=SelectVps(d);if(ids==null)return;if(ids.Length!=1)throw new InvalidOperationException("Chọn đúng một viewport nguồn.");
            string[] next;using(var tr=d.Database.TransactionManager.StartTransaction()){
                var v=Vp(tr,ids[0],d.Database.CurrentSpaceId,true);
                next=v.GetFrozenLayers().Cast<ObjectId>().Select(id=>((LayerTableRecord)tr.GetObject(id,OpenMode.ForRead)).Name).Distinct(Core.Cmp).ToArray();tr.Commit();
            }savedFreeze=next;d.Editor.WriteMessage("\nĐã ghi nhớ "+next.Length+" layer VP Freeze trong phiên CAD.");
        });
        [CommandMethod("HNL_LMP_CVP2")]
        public void ApplyFreeze()=>Run("HNL_LMP_CVP2",d=>{
            if(savedFreeze==null)throw new InvalidOperationException("Chưa ghi nhớ VP Freeze.");var ids=SelectVps(d);if(ids==null||ids.Length==0)return;
            if(!Confirm("Thay VP Freeze của "+ids.Length+" viewport bằng danh sách "+savedFreeze.Length+" layer đã ghi nhớ?"))return;
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var layers=(LayerTable)tr.GetObject(d.Database.LayerTableId,OpenMode.ForRead);
                var missing=savedFreeze.Where(x=>!layers.Has(x)).ToArray();if(missing.Length>0)throw new InvalidOperationException("Thiếu layer: "+string.Join(", ",missing)+". Không thay đổi.");
                var freeze=savedFreeze.Select(x=>layers[x]).ToArray();var vps=ids.Select(id=>Vp(tr,id,d.Database.CurrentSpaceId,true)).ToList();
                foreach(var v in vps){v.UpgradeOpen();var old=v.GetFrozenLayers();if(old.Count>0)v.ThawLayersInViewport(old.GetEnumerator());if(freeze.Length>0)v.FreezeLayersInViewport(freeze.GetEnumerator());}
                tr.Commit();
            }d.Editor.Regen();
        });
        private static void CheckSetup(PlotSettings setup){
            var probe=new Sheet{Device=setup.PlotConfigurationName,Media=setup.CanonicalMediaName,Style=setup.CurrentStyleSheet};
            Cad.CheckDevices(new[]{probe});
            if(!string.IsNullOrWhiteSpace(probe.Validation)||string.IsNullOrWhiteSpace(probe.Device)||string.IsNullOrWhiteSpace(probe.Media)||Core.Cmp.Equals(probe.Device,"None")||Core.Cmp.Equals(probe.Media,"None"))
                throw new InvalidOperationException("Cấu hình in không hợp lệ: "+probe.Validation);
        }
        [CommandMethod("HNL_LMP_SAP")]
        public void Sap()=>Run("HNL_LMP_SAP",d=>{
            Cad.EnsurePaperSafe();var settings=new List<string>();
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var dict=(DBDictionary)tr.GetObject(d.Database.PlotSettingsDictionaryId,OpenMode.ForRead);
                foreach(DBDictionaryEntry e in dict)if(!((PlotSettings)tr.GetObject(e.Value,OpenMode.ForRead)).ModelType)settings.Add(e.Key);tr.Commit();
            }if(settings.Count==0)throw new InvalidOperationException("Chưa có Page Setup dành cho Layout.");
            string setupName;string[] names;
            using(var f=Form("Áp Page Setup")){var list=Checklist(f,Names(d));var combo=Combo(settings);f.Controls.Add(combo);if(!Show(f))return;setupName=(string)combo.SelectedItem;names=list.CheckedItems.Cast<string>().ToArray();}
            if(names.Length==0||!Confirm("Áp Page Setup cho "+names.Length+" Layout?"))return;
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var dict=(DBDictionary)tr.GetObject(d.Database.PlotSettingsDictionaryId,OpenMode.ForRead);
                if(!dict.Contains(setupName))throw new InvalidOperationException("Page Setup đã thay đổi.");
                var setup=(PlotSettings)tr.GetObject(dict.GetAt(setupName),OpenMode.ForRead);if(setup.ModelType)throw new InvalidOperationException("Không dùng Page Setup Model.");
                CheckSetup(setup);var list=Layouts(d.Database,tr).Where(x=>names.Contains(x.LayoutName,Core.Cmp)).ToList();
                if(list.Count!=names.Length)throw new InvalidOperationException("Layout đã thay đổi.");
                foreach(var l in list){l.UpgradeOpen();l.CopyFrom(setup);}tr.Commit();
            }
        });
        private static bool ValidName(string name)=>name.Length>0&&name.Length<=255&&!Core.Cmp.Equals(name,"Model")&&!name.Any(char.IsControl)&&name.IndexOfAny(new[]{'<','>','/','\\','"',':',';','?','*','|',',','='})<0;
        [CommandMethod("HNL_LMP_RNL")]
        public void Rename()=>Run("HNL_LMP_RNL",d=>{
            Cad.EnsurePaperSafe();var names=Names(d);var changes=new List<KeyValuePair<string,string>>();
            using(var f=Form("Đổi tên Layout",550,450)){
                var grid=new WF.DataGridView{Dock=WF.DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,AutoSizeColumnsMode=WF.DataGridViewAutoSizeColumnsMode.Fill};
                grid.Columns.Add("old","Tên hiện tại");grid.Columns[0].ReadOnly=true;grid.Columns.Add("new","Tên mới");
                foreach(var n in names)grid.Rows.Add(n,n);f.Controls.Add(grid);if(!Show(f))return;if(!grid.EndEdit())throw new InvalidOperationException("Không đọc được ô tên Layout.");
                foreach(WF.DataGridViewRow r in grid.Rows){string from=Convert.ToString(r.Cells[0].Value),to=(Convert.ToString(r.Cells[1].Value)??"").Trim();
                    if(from==to)continue;if(!ValidName(to))throw new InvalidOperationException("Tên Layout không hợp lệ: "+to);changes.Add(new KeyValuePair<string,string>(from,to));}
            }
            var used=new HashSet<string>(Core.Cmp);foreach(var x in changes)
                if(!used.Add(x.Value)||names.Contains(x.Value,Core.Cmp))throw new InvalidOperationException("Tên đích trùng hoặc đang tồn tại: "+x.Value);
            if(changes.Count==0||!Confirm("Đổi tên "+changes.Count+" Layout?"))return;
            var done=new List<KeyValuePair<string,string>>();
            try{using(var tr=d.Database.TransactionManager.StartTransaction()){
                foreach(var x in changes){LayoutManager.Current.RenameLayout(x.Key,x.Value);done.Add(x);}tr.Commit();
            }}catch(System.Exception ex){var failed=new List<string>();foreach(var x in done.AsEnumerable().Reverse())try{if(HasLayout(d,x.Value)&&!HasLayout(d,x.Key))LayoutManager.Current.RenameLayout(x.Value,x.Key);}catch(System.Exception){failed.Add(x.Value);}if(failed.Count>0)throw new InvalidOperationException("Đổi tên lỗi; cần kiểm tra khôi phục: "+string.Join(", ",failed)+" | "+ex.Message,ex);throw;}
        });
        [CommandMethod("HNL_LMP_PSL")]
        public void Psl()=>Run("HNL_LMP_PSL",d=>{
            Cad.EnsurePaperSafe();string[] names;short value;
            using(var f=Form("Tỷ lệ nét đứt theo Layout")){var list=Checklist(f,Names(d));var combo=Combo(new[]{"1 - Đồng nhất nét đứt trong viewport","0 - Theo Model"});f.Controls.Add(combo);if(!Show(f))return;names=list.CheckedItems.Cast<string>().ToArray();value=(short)(combo.SelectedIndex==0?1:0);}
            if(names.Length==0||!Confirm("Áp PSLTSCALE = "+value+" cho "+names.Length+" Layout?"))return;
            var original=LayoutManager.Current.CurrentLayout;var old=new Dictionary<string,short>(Core.Cmp);var changed=new List<string>();
            try{foreach(var n in names){LayoutManager.Current.CurrentLayout=n;old[n]=Convert.ToInt16(A.GetSystemVariable("PSLTSCALE"));}
                foreach(var n in names){if(old[n]==value)continue;LayoutManager.Current.CurrentLayout=n;A.SetSystemVariable("PSLTSCALE",value);changed.Add(n);
                    if(Convert.ToInt16(A.GetSystemVariable("PSLTSCALE"))!=value)throw new InvalidOperationException("Không áp dụng được: "+n);}
            }catch{foreach(var n in changed.AsEnumerable().Reverse()){LayoutManager.Current.CurrentLayout=n;A.SetSystemVariable("PSLTSCALE",old[n]);}throw;}
            finally{LayoutManager.Current.CurrentLayout=original;}d.Editor.Regen();
        });
        private static List<string[]> ReadIndexRows(Document d,ObjectId sampleId,string[] names) {
            if(names.Length==0||names.Length>1000)throw new InvalidOperationException("Chọn từ 1 đến 1.000 Layout.");
            var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var sample=tr.GetObject(sampleId,OpenMode.ForRead)as Entity;
                if(!(sample is DBText||sample is MText)||sample.OwnerId!=d.Database.CurrentSpaceId)throw new InvalidOperationException("Mẫu phải là TEXT/MTEXT thuộc Paper Space hiện tại.");
                foreach(var l in Layouts(d.Database,tr).Where(x=>names.Contains(x.LayoutName,Core.Cmp))){
                    var b=(BlockTableRecord)tr.GetObject(l.BlockTableRecordId,OpenMode.ForRead);var titles=new List<string>();
                    foreach(ObjectId id in b){if(id.ObjectClass.DxfName!="TEXT"&&id.ObjectClass.DxfName!="MTEXT")continue;var e=(Entity)tr.GetObject(id,OpenMode.ForRead);
                        if(e.LayerId!=sample.LayerId)continue;string title=e is DBText?((DBText)e).TextString:((MText)e).Text;if(!string.IsNullOrWhiteSpace(title))titles.Add(title.Trim());}
                    rows.Add(new[]{l.LayoutName,string.Join(" / ",titles.Distinct(Core.Cmp))});
                }
                if(rows.Count!=names.Length)throw new InvalidOperationException("Layout đã thay đổi.");
                tr.Commit();
            }
            return rows;
        }
        private static ObjectId? PickIndexSample(Document d){
            Cad.EnsurePaperSafe();if(d.Database.TileMode)throw new InvalidOperationException("Mở Layout và chọn TEXT/MTEXT mẫu.");
            var p=new PromptEntityOptions("\nChọn TEXT/MTEXT mẫu trên layer tiêu đề: ");p.SetRejectMessage("\nChỉ chọn TEXT hoặc MTEXT.");p.AddAllowedClass(typeof(DBText),true);p.AddAllowedClass(typeof(MText),true);
            var r=d.Editor.GetEntity(p);return r.Status==PromptStatus.OK?(ObjectId?)r.ObjectId:null;
        }
        [CommandMethod("HNL_LMP_DMBV")]
        public void Dmbv()=>Run("HNL_LMP_DMBV",d=>{
            var sample=PickIndexSample(d);if(!sample.HasValue)return;
            var names=PickLayouts(d,"Chọn các Layout lập danh mục");if(names==null||names.Length==0)return;
            var rows=ReadIndexRows(d,sample.Value,names);var owner=d.Database.CurrentSpaceId;
            var at=d.Editor.GetPoint("\nĐiểm đặt bảng danh mục: ");if(at.Status!=PromptStatus.OK)return;
            Cad.EnsurePaperSafe();if(d.Database.CurrentSpaceId!=owner)throw new InvalidOperationException("Layout đã thay đổi; không tạo bảng.");
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var table=new Table{TableStyle=d.Database.Tablestyle,Position=at.Value.TransformBy(d.Editor.CurrentUserCoordinateSystem)};
                table.SetSize(rows.Count+2,3);table.SetRowHeight(8);table.SetColumnWidth(42);table.Cells[0,0].TextString="DANH MỤC BẢN VẼ";
                table.Cells[1,0].TextString="STT";table.Cells[1,1].TextString="Layout";table.Cells[1,2].TextString="Tên bản vẽ";
                for(int i=0;i<rows.Count;i++){table.Cells[i+2,0].TextString=(i+1).ToString();table.Cells[i+2,1].TextString=rows[i][0];table.Cells[i+2,2].TextString=rows[i][1];}
                table.GenerateLayout();var space=(BlockTableRecord)tr.GetObject(d.Database.CurrentSpaceId,OpenMode.ForWrite);space.AppendEntity(table);tr.AddNewlyCreatedDBObject(table,true);tr.Commit();
            }
        });
        [CommandMethod("HNL_LMP_DMBVCSV")]
        public void DmbvCsv()=>Run("HNL_LMP_DMBVCSV",d=>{
            var sample=PickIndexSample(d);if(!sample.HasValue)return;
            var names=PickLayouts(d,"Chọn Layout xuất danh mục CSV");if(names==null||names.Length==0)return;
            var source=ReadIndexRows(d,sample.Value,names);
            if(source.Any(row=>row.Any(cell=>cell!=null&&cell.Length>32760)))throw new InvalidOperationException("Có ô vượt giới hạn độ dài Excel; không xuất dữ liệu bị cắt.");
            var rows=source.Select((r,i)=>new[]{(i+1).ToString(System.Globalization.CultureInfo.InvariantCulture),r[0],r[1]}).ToList();
            char separator;
            using(var f=Form("Danh mục bản vẽ - CSV",640,470)){
                var grid=ReviewGrid(new[]{"STT","Layout","Tên bản vẽ"},rows);
                var delimiter=Combo(new[]{"Dấu phẩy (CSV chuẩn)","Dấu chấm phẩy (Excel dùng dấu ;)"});
                var info=new WF.Label{Text="Xuất UTF-8 BOM; không ghi đè tập tin, không sửa bản vẽ. Kiểm tra danh mục dưới đây.",Dock=WF.DockStyle.Top,Height=42,Tag="hint"};
                f.Controls.Add(grid);f.Controls.Add(delimiter);f.Controls.Add(info);if(!Show(f))return;separator=delimiter.SelectedIndex==0?',':';';
            }
            using(var save=new WF.SaveFileDialog{Filter="Danh mục CSV (*.csv)|*.csv",DefaultExt="csv",AddExtension=true,OverwritePrompt=false,CheckPathExists=true,FileName="Danh-muc-ban-ve.csv"}){
                if(save.ShowDialog()!=WF.DialogResult.OK)return;
                Core.SaveCsvNew(save.FileName,new[]{new[]{"STT","Layout","Tên bản vẽ"}}.Concat(rows),separator);
                d.Editor.WriteMessage("\nĐã xuất "+rows.Count+" dòng danh mục: "+save.FileName);
            }
        });
        private static WF.DataGridView ReviewGrid(string[] columns,IEnumerable<string[]> rows){
            var grid=new WF.DataGridView{Dock=WF.DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
                RowHeadersVisible=false,AutoSizeColumnsMode=WF.DataGridViewAutoSizeColumnsMode.Fill,SelectionMode=WF.DataGridViewSelectionMode.FullRowSelect};
            for(int i=0;i<columns.Length;i++){grid.Columns.Add("c"+i,columns[i]);grid.Columns[i].SortMode=WF.DataGridViewColumnSortMode.NotSortable;}
            foreach(var row in rows)grid.Rows.Add(row.Cast<object>().ToArray());
            return grid;
        }
        private sealed class Frame {internal Point3d Center;internal double W,H;}
        private static Frame Rect(Polyline p){
            if(p==null||!p.Closed||p.NumberOfVertices!=4||Math.Abs(p.Thickness)>1e-9||!p.Normal.IsEqualTo(Vector3d.ZAxis))throw new InvalidOperationException("Khung phải là Polyline chữ nhật kín trong mặt phẳng XY.");
            var ex=p.GeometricExtents;double w=ex.MaxPoint.X-ex.MinPoint.X,h=ex.MaxPoint.Y-ex.MinPoint.Y;
            if(w<=1e-9||h<=1e-9)throw new InvalidOperationException("Khung không hợp lệ.");
            for(int i=0;i<4;i++){var a=p.GetPoint3dAt(i);var b=p.GetPoint3dAt((i+1)%4);
                if(Math.Abs(p.GetStartWidthAt(i))>1e-9||Math.Abs(p.GetEndWidthAt(i))>1e-9||Math.Abs(p.GetBulgeAt(i))>1e-9||((Math.Abs(a.X-b.X)>1e-8)==(Math.Abs(a.Y-b.Y)>1e-8)))throw new InvalidOperationException("Khung phải có bốn cạnh ngang/dọc.");}
            return new Frame{Center=new Point3d((ex.MinPoint.X+ex.MaxPoint.X)/2,(ex.MinPoint.Y+ex.MaxPoint.Y)/2,ex.MinPoint.Z),W=w,H=h};
        }
        private static double Fit(Frame model,double w,double h)=>Math.Min(w/model.W,h/model.H);
        private static void SetView(Viewport vp,Frame model,double scale){
            vp.Locked=false;vp.On=false;vp.ViewDirection=Vector3d.ZAxis;vp.ViewTarget=model.Center;vp.ViewCenter=Point2d.Origin;vp.TwistAngle=0;
            vp.CustomScale=scale>0?scale:Fit(model,vp.Width,vp.Height);vp.On=true;vp.Locked=true;
        }
        [CommandMethod("HNL_LMP_TAOKHUNG")]
        public void TaoKhung()=>Run("HNL_LMP_TAOKHUNG",d=>{
            Cad.EnsurePaperSafe();if(d.Database.TileMode)throw new InvalidOperationException("Mở Layout trước.");
            var layout=LayoutManager.Current.CurrentLayout;var owner=d.Database.CurrentSpaceId;var r=d.Editor.GetEntity("\nChọn Polyline chữ nhật Paper Space: ");if(r.Status!=PromptStatus.OK)return;
            Frame paper;using(var tr=d.Database.TransactionManager.StartTransaction()){
                var p=tr.GetObject(r.ObjectId,OpenMode.ForRead)as Polyline;if(p==null||p.OwnerId!=owner)throw new InvalidOperationException("Không phải khung Paper Space.");paper=Rect(p);tr.Commit();}
            var scale=Scale(true);if(!scale.HasValue)return;Frame model;
            try{LayoutManager.Current.CurrentLayout="Model";var a=d.Editor.GetPoint("\nChọn góc vùng Model thứ nhất: ");if(a.Status!=PromptStatus.OK)return;var b=d.Editor.GetCorner("\nChọn góc đối diện: ",a.Value);if(b.Status!=PromptStatus.OK)return;
                var u=d.Editor.CurrentUserCoordinateSystem;if(!Vector3d.XAxis.TransformBy(u).IsEqualTo(Vector3d.XAxis)||!Vector3d.ZAxis.TransformBy(u).IsEqualTo(Vector3d.ZAxis))throw new InvalidOperationException("Chuyển UCS World trước.");
                var x=a.Value.TransformBy(u);var y=b.Value.TransformBy(u);model=new Frame{Center=new Point3d((x.X+y.X)/2,(x.Y+y.Y)/2,0),W=Math.Abs(x.X-y.X),H=Math.Abs(x.Y-y.Y)};
            }finally{LayoutManager.Current.CurrentLayout=layout;}
            if(model.W<=1e-9||model.H<=1e-9||scale.Value>Fit(model,paper.W,paper.H)*(1+1e-9))throw new InvalidOperationException("Vùng Model không vừa khung.");
            if(!Confirm("Tạo viewport mới và khóa tỷ lệ?"))return;
            using(var tr=d.Database.TransactionManager.StartTransaction()){var space=(BlockTableRecord)tr.GetObject(owner,OpenMode.ForWrite);var vp=new Viewport();space.AppendEntity(vp);tr.AddNewlyCreatedDBObject(vp,true);
                vp.CenterPoint=paper.Center;vp.Width=paper.W;vp.Height=paper.H;SetView(vp,model,scale.Value);tr.Commit();}d.Editor.Regen();
        });
        [CommandMethod("HNL_LMP_MS2PS")]
        public void Ms2ps()=>Run("HNL_LMP_MS2PS",d=>{
            if(d.Database.TileMode||Convert.ToInt32(A.GetSystemVariable("CVPORT"))<=1)throw new InvalidOperationException("Bấm vào viewport trước.");
            var vpId=d.Editor.CurrentViewportObjectId;var layoutName=LayoutManager.Current.CurrentLayout;
            var sel=d.Editor.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn toàn bộ hình học 2D cần chuyển: "});if(sel.Status!=PromptStatus.OK||sel.Value.Count==0)return;
            var mode=Pick("Chuyển hình học Model sang Layout","Sao chép (giữ nguồn)","Di chuyển (xóa nguồn)");if(mode==null)return;bool move=mode.StartsWith("Di chuyển",StringComparison.Ordinal);
            if(!Confirm((move?"Di chuyển và xóa nguồn ":"Sao chép, giữ nguồn ")+sel.Value.Count+" đối tượng?"))return;
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var l=(Layout)tr.GetObject(LayoutManager.Current.GetLayoutId(layoutName),OpenMode.ForRead);var vp=Vp(tr,vpId,l.BlockTableRecordId,true);
                if(vp.NonRectClipOn||vp.PerspectiveOn||Math.Abs(vp.TwistAngle)>1e-9||!vp.ViewDirection.IsEqualTo(Vector3d.ZAxis))throw new InvalidOperationException("Chỉ hỗ trợ viewport chữ nhật nhìn thẳng, không cắt/xoay/phối cảnh.");
                double s=vp.CustomScale;if(s<=0||double.IsNaN(s)||double.IsInfinity(s))throw new InvalidOperationException("Tỷ lệ VP lỗi.");
                var sources=sel.Value.GetObjectIds().Select(id=>tr.GetObject(id,OpenMode.ForRead)as Entity).ToList();var model=SymbolUtilityServices.GetBlockModelSpaceId(d.Database);
                foreach(var e in sources){if(!(e is Line||e is Circle||e is Arc||e is Polyline||e is DBPoint))throw new InvalidOperationException("Có đối tượng chưa hỗ trợ; không chuyển một phần.");
                    var reactors=e.GetPersistentReactorIds();if(e.OwnerId!=model||!e.ExtensionDictionary.IsNull||(reactors!=null&&reactors.Count!=0))throw new InvalidOperationException("Đối tượng có liên kết/không thuộc Model.");
                    using(var data=e.XData){if(data!=null)throw new InvalidOperationException("Có XData; không chuyển liên kết.");}
                    var bounds=e.GeometricExtents;if(Math.Abs(bounds.MinPoint.Z)>1e-8||Math.Abs(bounds.MaxPoint.Z)>1e-8)throw new InvalidOperationException("Chỉ cho phép 2D Z=0.");
                    if(move&&((LayerTableRecord)tr.GetObject(e.LayerId,OpenMode.ForRead)).IsLocked)throw new InvalidOperationException("Layer khóa; không di chuyển.");
                }
                var map=Matrix3d.Displacement(new Vector3d(vp.CenterPoint.X-s*(vp.ViewTarget.X+vp.ViewCenter.X),vp.CenterPoint.Y-s*(vp.ViewTarget.Y+vp.ViewCenter.Y),0))*Matrix3d.Scaling(s,Point3d.Origin);
                var paper=(BlockTableRecord)tr.GetObject(l.BlockTableRecordId,OpenMode.ForWrite);
                foreach(var e in sources){var clone=e.GetTransformedCopy(map);paper.AppendEntity(clone);tr.AddNewlyCreatedDBObject(clone,true);}
                if(move)foreach(var e in sources){e.UpgradeOpen();e.Erase();}tr.Commit();
            }d.Editor.SwitchToPaperSpace();d.Editor.Regen();
        });
        [CommandMethod("HNL_LMP_TKL")]
        public void Tkl()=>Run("HNL_LMP_TKL",d=>{
            if(!d.Database.TileMode)throw new InvalidOperationException("Mở Model để chọn khung.");var sel=d.Editor.GetSelection(new PromptSelectionOptions{MessageForAdding="\nChọn các khung chữ nhật Model: "});if(sel.Status!=PromptStatus.OK)return;
            if(sel.Value.Count==0||sel.Value.Count>200)throw new InvalidOperationException("Chọn 1-200 khung.");
            var frames=new List<Frame>();using(var tr=d.Database.TransactionManager.StartTransaction()){
                foreach(var id in sel.Value.GetObjectIds()){var p=tr.GetObject(id,OpenMode.ForRead)as Polyline;if(p==null||p.OwnerId!=SymbolUtilityServices.GetBlockModelSpaceId(d.Database))throw new InvalidOperationException("Có đối tượng không phải khung Model.");frames.Add(Rect(p));}tr.Commit();
            }
            var names=Names(d);if(names.Length==0)throw new InvalidOperationException("Cần Layout mẫu.");
            string template,prefix;double scale;int direction;
            using(var f=Form("Tạo Layout từ khung Model",500,320)){
                var combo=Combo(names);var input=new WF.TextBox{Text="Sheet-",Dock=WF.DockStyle.Top};var sort=Combo(new[]{"Trên xuống, trái sang phải","Trái sang phải, trên xuống"});var rate=new WF.NumericUpDown{Minimum=0,Maximum=1000000,Value=0,DecimalPlaces=2,Dock=WF.DockStyle.Top};
                foreach(var item in new[]{new KeyValuePair<string,WF.Control>("Mẫu số 1:n (0 = vừa khung)",rate),new KeyValuePair<string,WF.Control>("Thứ tự khung",sort),new KeyValuePair<string,WF.Control>("Tiền tố tên mới",input),new KeyValuePair<string,WF.Control>("Layout mẫu có khung tên, PC3, CTB, khổ giấy",combo)}){
                    f.Controls.Add(item.Value);f.Controls.Add(new WF.Label{Text=item.Key,Height=22,Dock=WF.DockStyle.Top});
                }if(!Show(f))return;template=(string)combo.SelectedItem;prefix=input.Text.Trim();if(rate.Value>0&&rate.Value<1)throw new InvalidOperationException("Mẫu số phải từ 1 trở lên hoặc 0 để vừa khung.");scale=rate.Value==0?0:1/(double)rate.Value;direction=sort.SelectedIndex;
            }
            if(!ValidName(prefix)||prefix.Length>240)throw new InvalidOperationException("Tiền tố tên Layout không hợp lệ.");
            frames=(direction==0?frames.OrderByDescending(x=>x.Center.Y).ThenBy(x=>x.Center.X):frames.OrderBy(x=>x.Center.X).ThenByDescending(x=>x.Center.Y)).ToList();
            var newNames=frames.Select((f,i)=>prefix+(i+1).ToString("D3")).ToArray();if(newNames.Any(n=>names.Contains(n,Core.Cmp)))throw new InvalidOperationException("Tên mới trùng; không ghi đè.");
            double w,h;
            try{LayoutManager.Current.CurrentLayout=template;using(var tr=d.Database.TransactionManager.StartTransaction()){
                var lay=(Layout)tr.GetObject(LayoutManager.Current.GetLayoutId(template),OpenMode.ForRead);var ids=lay.GetViewports();if(ids.Count!=2)throw new InvalidOperationException("Mẫu phải có đúng một viewport nổi.");
                var v=Vp(tr,ids[1],lay.BlockTableRecordId,true);if(v.NonRectClipOn||v.PerspectiveOn)throw new InvalidOperationException("Viewport mẫu bị cắt hoặc phối cảnh.");CheckSetup(lay);w=v.Width;h=v.Height;tr.Commit();
            }}finally{LayoutManager.Current.CurrentLayout="Model";}
            if(w<=0||h<=0||scale>0&&frames.Any(f=>scale>Fit(f,w,h)*(1+1e-9)))throw new InvalidOperationException("Có khung không vừa viewport mẫu.");
            if(!Confirm("Tạo "+frames.Count+" Layout mới từ mẫu "+template+"?"))return;var made=new List<string>();
            try{for(int i=0;i<frames.Count;i++){var name=newNames[i];if(HasLayout(d,name))throw new InvalidOperationException("Tên Layout đang tồn tại: "+name);made.Add(name);LayoutManager.Current.CloneLayout(template,name,names.Length+i+1);LayoutManager.Current.CurrentLayout=name;
                using(var tr=d.Database.TransactionManager.StartTransaction()){var lay=(Layout)tr.GetObject(LayoutManager.Current.GetLayoutId(name),OpenMode.ForRead);var ids=lay.GetViewports();if(ids.Count!=2)throw new InvalidOperationException("Sao Layout không bảo toàn VP.");var v=Vp(tr,ids[1],lay.BlockTableRecordId,true);
                    if(v.NonRectClipOn||Math.Abs(v.Width-w)>1e-7||Math.Abs(v.Height-h)>1e-7)throw new InvalidOperationException("Viewport không khớp mẫu.");v.UpgradeOpen();SetView(v,frames[i],scale);tr.Commit();}
            }}catch(System.Exception ex){var failed=new List<string>();try{LayoutManager.Current.CurrentLayout="Model";}catch(System.Exception){failed.Add("Model");}foreach(var n in made.AsEnumerable().Reverse())try{if(HasLayout(d,n))LayoutManager.Current.DeleteLayout(n);}catch(System.Exception){failed.Add(n);}if(failed.Count>0)throw new InvalidOperationException("Tạo Layout lỗi; cần kiểm tra khôi phục: "+string.Join(", ",failed)+" | "+ex.Message,ex);throw;}finally{LayoutManager.Current.CurrentLayout="Model";}
        });
        [CommandMethod("HNL_LMP_CLM")]
        public void Clm()=>Run("HNL_LMP_CLM",d=>{
            if(!d.Database.TileMode)throw new InvalidOperationException("Mở Model để nhập DWG.");string path;
            using(var f=new WF.OpenFileDialog{Filter="AutoCAD DWG|*.dwg",Multiselect=false,CheckFileExists=true}){if(f.ShowDialog()!=WF.DialogResult.OK)return;path=System.IO.Path.GetFullPath(f.FileName);}
            if(!Cad.IsSavedPath(path)||Cad.FindOpen(path)!=null)throw new InvalidOperationException("Chọn DWG nguồn khác đã lưu và đóng.");
            var pos=d.Editor.GetPoint("\nĐiểm chèn Model: ");if(pos.Status!=PromptStatus.OK)return;
            if(!Confirm("Nhập Model dưới dạng một Block mới, không bung? Chưa nhập Layout nguồn. Bản ghi cùng tên (Layer/Block...) theo quy tắc INSERT của AutoCAD; kiểm tra trên bản sao DWG trước."))return;
            using(var source=new Database(false,true)){
                source.ReadDwgFile(path,FileOpenMode.OpenForReadAndAllShare,false,null);source.CloseInput(true);
                if(source.Insunits!=d.Database.Insunits)throw new InvalidOperationException("Khác đơn vị INSUNITS.");
                using(var read=source.TransactionManager.StartTransaction()){
                    var bt=(BlockTable)read.GetObject(source.BlockTableId,OpenMode.ForRead);
                    foreach(ObjectId id in bt){var b=(BlockTableRecord)read.GetObject(id,OpenMode.ForRead);if(b.IsFromExternalReference||b.IsFromOverlayReference)throw new InvalidOperationException("DWG có Xref; chưa hỗ trợ an toàn.");}read.Commit();
                }
                using(var tr=d.Database.TransactionManager.StartTransaction()){
                    string name="HNL-Model-"+Guid.NewGuid().ToString("N").Substring(0,12);
                    var id=d.Database.Insert(name,source,true);var dest=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(d.Database),OpenMode.ForWrite);
                    var b=new BlockReference(pos.Value.TransformBy(d.Editor.CurrentUserCoordinateSystem),id);dest.AppendEntity(b);tr.AddNewlyCreatedDBObject(b,true);tr.Commit();
                }
            }d.Editor.Regen();
        });
        // Read-only inspection of external DWG before the user decides whether it can be imported.
        private static string FileHash(string path) {
            using(var stream=new System.IO.FileStream(path,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.Read))
            using(var sha=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        private static Dictionary<string,HashSet<string>> ReadSymbols(Database db) {
            var result=new Dictionary<string,HashSet<string>>(Core.Cmp);
            var ids=new[]{new KeyValuePair<string,ObjectId>("Block",db.BlockTableId),
                new KeyValuePair<string,ObjectId>("Layer",db.LayerTableId),new KeyValuePair<string,ObjectId>("Kiểu nét",db.LinetypeTableId),
                new KeyValuePair<string,ObjectId>("Kiểu chữ",db.TextStyleTableId),new KeyValuePair<string,ObjectId>("Kiểu DIM",db.DimStyleTableId),
                new KeyValuePair<string,ObjectId>("RegApp",db.RegAppTableId)};
            using(var tr=db.TransactionManager.StartTransaction()){
                foreach(var pair in ids){
                    var names=new HashSet<string>(Core.Cmp);var table=(SymbolTable)tr.GetObject(pair.Value,OpenMode.ForRead);
                    foreach(ObjectId id in table){
                        var record=(SymbolTableRecord)tr.GetObject(id,OpenMode.ForRead);
                        if(pair.Key=="Block"&&(record.Name.StartsWith("*",StringComparison.Ordinal)||((BlockTableRecord)record).IsLayout))continue;
                        names.Add(record.Name);
                    }result[pair.Key]=names;
                }tr.Commit();
            }return result;
        }
        [CommandMethod("HNL_LMP_CLMCHECK")]
        public void ClmCheck()=>Run("HNL_LMP_CLMCHECK",d=>{
            Cad.EnsurePaperSafe();string path;
            using(var f=new WF.OpenFileDialog{Filter="AutoCAD DWG|*.dwg",Multiselect=false,CheckFileExists=true}){
                if(f.ShowDialog()!=WF.DialogResult.OK)return;path=System.IO.Path.GetFullPath(f.FileName);
            }
            if(!Cad.IsSavedPath(path)||Cad.FindOpen(path)!=null)throw new InvalidOperationException("Chọn DWG nguồn khác đã lưu và đóng.");
            string fingerprint=FileHash(path);
            var collisions=new List<string[]>();var sheets=new List<string[]>();int modelCount=0,xrefs=0;bool sameUnits;
            using(var source=new Database(false,true)){
                source.ReadDwgFile(path,FileOpenMode.OpenForReadAndAllShare,false,null);source.CloseInput(true);
                sameUnits=source.Insunits==d.Database.Insunits;
                var own=new HashSet<string>(Names(d),Core.Cmp);
                var rows=Cad.Scan(source,path,false);Cad.CheckDevices(rows);
                using(var tr=source.TransactionManager.StartTransaction()){
                    var bt=(BlockTable)tr.GetObject(source.BlockTableId,OpenMode.ForRead);
                    foreach(ObjectId id in bt){var b=(BlockTableRecord)tr.GetObject(id,OpenMode.ForRead);if(b.IsFromExternalReference||b.IsFromOverlayReference)xrefs++;}
                    var model=(BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(source),OpenMode.ForRead);modelCount=model.Cast<ObjectId>().Count();
                    var layoutIndex=Layouts(source,tr).ToDictionary(l=>l.LayoutName,Core.Cmp);
                    foreach(var row in rows){
                        var l=layoutIndex[row.Name];var ids=l.GetViewports();string count;
                        if(ids.Count>0)count=(ids.Count-1).ToString();
                        else{var b=(BlockTableRecord)tr.GetObject(l.BlockTableRecordId,OpenMode.ForRead);count=b.Cast<ObjectId>().Any(id=>id.ObjectClass.DxfName=="VIEWPORT")?"Chưa rõ":"0";}
                        sheets.Add(new[]{row.Name,count,row.Device??"",row.Media??"",row.Style??"",own.Contains(row.Name)?"Trùng tên Layout":row.Validation??"Chưa nghiệm thu in"});
                    }tr.Commit();
                }
                var from=ReadSymbols(source);var to=ReadSymbols(d.Database);
                foreach(var group in from.OrderBy(x=>x.Key,Core.Cmp))
                    foreach(var name in group.Value.Where(n=>to[group.Key].Contains(n)).OrderBy(n=>n,Core.Cmp))
                        collisions.Add(new[]{group.Key,name,"Trùng tên; chưa xác minh định nghĩa giống nhau"});
            }
            if(!Core.Cmp.Equals(fingerprint,FileHash(path)))throw new InvalidOperationException("DWG nguồn đã đổi trong khi đọc; hãy thử lại.");
            using(var f=Form("Đối chiếu DWG nguồn - chỉ đọc",780,620)){
                var tabs=new UiReviewTabs{Dock=WF.DockStyle.Fill};
                var layouts=new WF.TabPage("Layout ("+sheets.Count+")");layouts.Controls.Add(ReviewGrid(new[]{"Layout","VP","PC3","Khổ giấy","CTB/STB","Kiểm tra"},sheets.Take(2000)));tabs.TabPages.Add(layouts);
                var symbols=new WF.TabPage("Tên trùng ("+collisions.Count+")");symbols.Controls.Add(ReviewGrid(new[]{"Loại","Tên","Cảnh báo"},collisions.Take(2000)));tabs.TabPages.Add(symbols);
                var summary=new WF.Label{Dock=WF.DockStyle.Top,Height=92,Tag="hint",
                    Text=System.IO.Path.GetFileName(path)+" · "+modelCount+" đối tượng Model · "+(sameUnits?"Cùng":"KHÁC")+" INSUNITS · "+xrefs+" Xref/overlay\n"+
                    "SHA-256: "+fingerprint.Substring(0,16)+"…\n"+
                    "Trùng tên có thể dùng định nghĩa của bản vẽ đích; chưa xác nhận nội dung như nhau. Không nhập, không sửa DWG. "+(sheets.Count>2000||collisions.Count>2000?"Danh sách xem trước tối đa 2.000 dòng mỗi tab.":"")};
                f.Controls.Add(tabs);f.Controls.Add(summary);Show(f,true);
            }
        });
        [CommandMethod("HNL_LMP_TCDCHECK")]
        public void TcdCheck()=>Run("HNL_LMP_TCDCHECK",d=>{
            Cad.EnsurePaperSafe();if(d.Database.TileMode)throw new InvalidOperationException("Mở Layout chứa viewport nguồn.");
            var p=new PromptEntityOptions("\nChọn viewport nguồn: ");p.SetRejectMessage("\nChỉ chọn viewport.");p.AddAllowedClass(typeof(Viewport),true);
            var vr=d.Editor.GetEntity(p);if(vr.Status!=PromptStatus.OK)return;
            var q=new PromptEntityOptions("\nChọn Polyline chữ nhật khoanh vùng chi tiết: ");q.SetRejectMessage("\nChỉ chọn Polyline chữ nhật.");q.AddAllowedClass(typeof(Polyline),true);
            var rr=d.Editor.GetEntity(q);if(rr.Status!=PromptStatus.OK)return;
            double multiplier;
            using(var f=Form("Hệ số phóng chi tiết (chỉ kiểm tra)",440,200)){
                var input=new WF.NumericUpDown{Minimum=0.1M,Maximum=100M,Value=2M,DecimalPlaces=2,Increment=0.1M,Dock=WF.DockStyle.Top};
                var info=new WF.Label{Dock=WF.DockStyle.Top,Height=35,Tag="hint",Text="Ví dụ: 2 = chi tiết lớn gấp đôi viewport nguồn."};
                f.Controls.Add(input);f.Controls.Add(info);if(!Show(f))return;multiplier=(double)input.Value;
            }
            var result=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var vp=Vp(tr,vr.ObjectId,d.Database.CurrentSpaceId,true);
                var poly=tr.GetObject(rr.ObjectId,OpenMode.ForRead)as Polyline;
                if(poly==null||poly.OwnerId!=d.Database.CurrentSpaceId)throw new InvalidOperationException("Khung phải thuộc Layout hiện tại.");
                if(vp.NonRectClipOn||vp.PerspectiveOn||Math.Abs(vp.TwistAngle)>1e-9||!vp.ViewDirection.IsEqualTo(Vector3d.ZAxis))
                    throw new InvalidOperationException("Chưa hỗ trợ viewport bị cắt, xoay, phối cảnh hoặc không nhìn thẳng từ trên.");
                var region=Rect(poly);double scale=vp.CustomScale;
                if(double.IsNaN(scale)||double.IsInfinity(scale)||scale<=0)throw new InvalidOperationException("Tỷ lệ viewport không hợp lệ.");
                var center=vp.CenterPoint;var dx=region.Center.X-center.X;var dy=region.Center.Y-center.Y;
                if(Math.Abs(dx)+region.W/2>vp.Width/2+1e-8||Math.Abs(dy)+region.H/2>vp.Height/2+1e-8||Math.Abs(region.Center.Z-center.Z)>1e-8)
                    throw new InvalidOperationException("Vùng chi tiết nằm ngoài mặt phẳng/biên viewport.");
                double x=vp.ViewTarget.X+vp.ViewCenter.X+dx/scale,y=vp.ViewTarget.Y+vp.ViewCenter.Y+dy/scale;
                double targetScale=scale*multiplier,mw=region.W/scale,mh=region.H/scale;
                if(targetScale<=0||mw<=0||mh<=0||new[]{x,y,targetScale,mw,mh,region.W*multiplier,region.H*multiplier}.Any(v=>double.IsInfinity(v)||double.IsNaN(v)))throw new InvalidOperationException("Kết quả vượt miền số.");
                var fmt=new Func<double,string>(v=>v.ToString("0.######",System.Globalization.CultureInfo.InvariantCulture));
                result.Add(new[]{"Tỷ lệ viewport nguồn (paper/model)",fmt(scale)});
                result.Add(new[]{"Hệ số phóng",fmt(multiplier)});
                result.Add(new[]{"Tỷ lệ chi tiết dự kiến (paper/model)",fmt(targetScale)});
                result.Add(new[]{"Khung chi tiết dự kiến",fmt(region.W*multiplier)+" × "+fmt(region.H*multiplier)});
                result.Add(new[]{"Tâm Model dự kiến (X, Y)",fmt(x)+", "+fmt(y)});
                result.Add(new[]{"Kích thước vùng Model",fmt(mw)+" × "+fmt(mh)});
                result.Add(new[]{"Layer VP Freeze cần giữ",vp.GetFrozenLayers().Count.ToString()});
                result.Add(new[]{"Trạng thái khóa VP nguồn",vp.Locked?"Đang khóa":"Chưa khóa"});
                tr.Commit();
            }
            using(var f=Form("Kiểm tra trích chi tiết - chưa vẽ",600,450)){
                f.Controls.Add(ReviewGrid(new[]{"Thông số","Kết quả dự kiến"},result));
                var header=new WF.Label{Dock=WF.DockStyle.Top,Height=42,Tag="hint",Text="Phân tích hình học 2D trực tiếp; không tạo viewport/Block, không sửa hay xóa nguồn."};f.Controls.Add(header);Show(f,true);
            }
        });
        [CommandMethod("HNL_LMP_SPLITDWG")]
        public void SplitDwg()=>Run("HNL_LMP_SPLITDWG",d=>{
            Cad.EnsurePaperSafe();
            if(ReadSuspended(d).Count>0)throw new InvalidOperationException("Khôi phục viewport đã tạm tắt trước khi tách Layout.");
            if(!Cad.IsSavedPath(Cad.DocPath(d))||Convert.ToInt32(A.GetSystemVariable("DBMOD"))!=0)throw new InvalidOperationException("Lưu DWG nguồn trước khi tách. HNL không tự lưu.");
            var names=PickLayouts(d,"Chọn Layout tách sang DWG");if(names==null||names.Length==0)return;
            var mode=Pick("Kiểu bản sao","DWG độc lập (giữ Model)","Xref Model nguồn (TEST)");if(mode==null)return;
            var group=Pick("Số file DWG","Một DWG gồm các Layout","Mỗi Layout một DWG");if(group==null)return;
            using(var folder=new WF.FolderBrowserDialog{Description="Chọn thư mục để tạo job tách Layout mới"}){
                if(folder.ShowDialog()!=WF.DialogResult.OK)return;
                bool linked=mode.StartsWith("Xref",StringComparison.Ordinal),separate=group.StartsWith("Mỗi",StringComparison.Ordinal);
                var result=SplitDrawing.Create(d,names,folder.SelectedPath,separate,linked);if(result!=null)d.Editor.WriteMessage("\nĐã tạo và mở lại kiểm tra: "+result);
            }
        });
        // Local recovery records are written before VP mutation, keyed by saved DWG GUID+path.
        private sealed class Suspended {
            internal string Layout,Viewport,Token;
            internal string Encode()=>Layout+"|"+Viewport+"|"+Token;
        }
        private static string SuspendKey(Document d) {
            if(!Cad.IsSavedPath(Cad.DocPath(d)))throw new InvalidOperationException("Lưu DWG trước khi tạm tắt viewport.");
            var sheet=Cad.Scan(d.Database,Cad.DocPath(d),false).FirstOrDefault();
            var group=Core.HiddenGroupKey(sheet);if(group==null)throw new InvalidOperationException("Không xác minh được danh tính DWG.");
            return @"Software\HNL Tool\LayoutManager\SuspendedViewports"+"\\"+group;
        }
        private static List<Suspended> ReadSuspended(Document d){
            string key=SuspendKey(d);string[] data;
            using(var r=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(key))data=r==null?null:r.GetValue("Records")as string[];
            var rows=new List<Suspended>();var seen=new HashSet<string>(Core.Cmp);
            foreach(var line in data??new string[0]){
                var q=line.Split('|');if(q.Length!=3||!System.Text.RegularExpressions.Regex.IsMatch(q[0],@"^[0-9A-Fa-f]{1,16}$")||
                   !System.Text.RegularExpressions.Regex.IsMatch(q[1],@"^[0-9A-Fa-f]{1,16}$")||!System.Text.RegularExpressions.Regex.IsMatch(q[2],@"^[0-9a-f]{64}$")||!seen.Add(q[1])||rows.Count>=10000)
                   throw new InvalidOperationException("Dữ liệu khôi phục viewport lỗi. Không thay đổi DWG.");
                rows.Add(new Suspended{Layout=q[0],Viewport=q[1],Token=q[2]});
            }return rows;
        }
        private static void SaveSuspended(Document d,List<Suspended> records){
            if(records.Count>10000)throw new InvalidOperationException("Quá nhiều viewport tạm tắt.");
            using(var r=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(SuspendKey(d))){
                if(r==null)throw new InvalidOperationException("Không lưu được dữ liệu khôi phục viewport.");
                r.SetValue("Records",records.Select(x=>x.Encode()).ToArray(),Microsoft.Win32.RegistryValueKind.MultiString);
            }
        }
        private static string VpToken(Transaction tr,Database db,Viewport v)=>SplitDrawing.ViewStateToken(tr,db,v);
        [CommandMethod("HNL_LMP_SUSPENDVP")]
        public void SuspendVp()=>Run("HNL_LMP_SUSPENDVP",d=>{
            Cad.EnsurePaperSafe();var saved=ReadSuspended(d);var names=PickLayouts(d,"Tạm tắt viewport trên các Layout");if(names==null||names.Length==0)return;
            var added=new List<Suspended>();var ids=new List<ObjectId>();
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                foreach(var l in Layouts(d.Database,tr).Where(l=>names.Contains(l.LayoutName,Core.Cmp))){
                    var views=l.GetViewports();if(views.Count==0)throw new InvalidOperationException("Hãy mở Layout "+l.LayoutName+" trước.");
                    foreach(var id in views.Cast<ObjectId>().Skip(1)){
                        var vp=Vp(tr,id,l.BlockTableRecordId,false);if(!vp.On)continue;string handle=vp.Handle.ToString();
                        var row=new Suspended{Layout=l.Handle.ToString(),Viewport=handle,Token=VpToken(tr,d.Database,vp)};
                        if(saved.Any(x=>Core.Cmp.Equals(x.Viewport,handle)))throw new InvalidOperationException("Viewport có bản ghi khôi phục cũ; hiện lại trước khi tạm tắt.");
                        added.Add(row);ids.Add(id);
                    }
                }tr.Commit();
            }
            if(added.Count==0)return;
            if(!Confirm("Tạm tắt hiển thị "+added.Count+" viewport đang bật? Chỉ đổi trạng thái On. Dữ liệu khôi phục lưu máy này; nên khôi phục trước khi đổi đường dẫn DWG."))return;
            SaveSuspended(d,saved.Concat(added).ToList());
            try{using(var tr=d.Database.TransactionManager.StartTransaction()){
                for(int i=0;i<ids.Count;i++){
                    var v=(Viewport)tr.GetObject(ids[i],OpenMode.ForWrite);if(!v.On||VpToken(tr,d.Database,v)!=added[i].Token)throw new InvalidOperationException("Viewport đã thay đổi; hủy.");
                    v.On=false;if(v.On)throw new InvalidOperationException("Không tắt được viewport.");
                }tr.Commit();
            }}catch(System.Exception ex){try{SaveSuspended(d,saved);}catch(System.Exception cleanup){throw new InvalidOperationException("Thao tác bị hủy; bản ghi khôi phục có thể còn: "+cleanup.Message+" | "+ex.Message,ex);}throw;}
            d.Editor.WriteMessage("\nĐã tạm tắt "+added.Count+" viewport; khôi phục từ nhóm Tăng tốc.");
        });
        [CommandMethod("HNL_LMP_RESTOREVP")]
        public void RestoreVp()=>Run("HNL_LMP_RESTOREVP",d=>{
            Cad.EnsurePaperSafe();var all=ReadSuspended(d);if(all.Count==0){d.Editor.WriteMessage("\nKhông có viewport tạm tắt.");return;}
            var names=PickLayouts(d,"Khôi phục viewport trên các Layout");if(names==null||names.Length==0)return;
            var valid=new List<KeyValuePair<ObjectId,Suspended>>();var conflicts=new List<string>();
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                foreach(var l in Layouts(d.Database,tr).Where(l=>names.Contains(l.LayoutName,Core.Cmp))){
                    var ids=l.GetViewports().Cast<ObjectId>().Skip(1).ToList();
                    foreach(var row in all.Where(x=>Core.Cmp.Equals(x.Layout,l.Handle.ToString()))){
                        var id=ids.FirstOrDefault(x=>Core.Cmp.Equals(x.Handle.ToString(),row.Viewport));
                        if(id.IsNull){conflicts.Add(row.Viewport);continue;}
                        var v=Vp(tr,id,l.BlockTableRecordId,false);if(VpToken(tr,d.Database,v)!=row.Token){conflicts.Add(row.Viewport);continue;}
                        valid.Add(new KeyValuePair<ObjectId,Suspended>(id,row));
                    }
                }tr.Commit();
            }
            if(valid.Count==0)throw new InvalidOperationException("Không có viewport khớp bản ghi. Không tự khôi phục: "+string.Join(", ",conflicts));
            if(!Confirm("Khôi phục "+valid.Count+" viewport có danh tính/trạng thái khớp? Bỏ qua "+conflicts.Count+" bản ghi thay đổi."))return;
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                foreach(var pair in valid){
                    var v=(Viewport)tr.GetObject(pair.Key,OpenMode.ForWrite);
                    if(VpToken(tr,d.Database,v)!=pair.Value.Token)throw new InvalidOperationException("Viewport đã thay đổi khi đang xác nhận.");
                    if(!v.On)v.On=true;if(!v.On)throw new InvalidOperationException("Không bật được viewport.");
                }tr.Commit();
            }
            var done=new HashSet<string>(valid.Select(x=>x.Value.Viewport),Core.Cmp);
            SaveSuspended(d,all.Where(x=>!done.Contains(x.Viewport)).ToList());
            d.Editor.WriteMessage("\nĐã khôi phục "+valid.Count+" viewport, còn "+(all.Count-valid.Count)+" bản ghi chưa xử lý.");
        });
        // Layer / Field / Block / Text native subset. Never LOAD Lisp, edit definitions or auto-save a DWG.
        private static ObjectId[] ResourceSelection(Document d,string prompt,int limit=10000) {
            Cad.EnsurePaperSafe();
            var r=d.Editor.GetSelection(new PromptSelectionOptions{MessageForAdding="\n"+prompt+": "});
            if(r.Status!=PromptStatus.OK)return null;
            var ids=r.Value.GetObjectIds().Distinct().ToArray();
            if(ids.Length==0||ids.Length>limit)throw new InvalidOperationException("Phạm vi lựa chọn không hợp lệ hoặc quá "+limit+" đối tượng.");
            return ids;
        }
        private static void ResourceContext(Document d,ObjectId owner) {
            if(d!=A.DocumentManager.MdiActiveDocument||d.Database.CurrentSpaceId!=owner)throw new InvalidOperationException("DWG hoặc không gian đã đổi; hủy thao tác.");
            Cad.EnsurePaperSafe();
        }
        private static Entity ResourceEntity(Transaction tr,ObjectId id,ObjectId owner,bool editable=false) {
            var entity=tr.GetObject(id,OpenMode.ForRead) as Entity;
            if(entity==null||entity.OwnerId!=owner||entity.IsErased)throw new InvalidOperationException("Chỉ hỗ trợ đối tượng trực tiếp trong không gian hiện tại.");
            var layer=(LayerTableRecord)tr.GetObject(entity.LayerId,OpenMode.ForRead);
            if(editable&&(layer.IsLocked||layer.IsFrozen||layer.IsOff||layer.IsDependent||entity is Viewport||entity is ProxyEntity))
                throw new InvalidOperationException("Đối tượng hoặc Layer không thể sửa an toàn: "+entity.Handle);
            return entity;
        }
        private static ObjectId[] CurrentEntities(Document d,Transaction tr,int limit=100000) {
            var space=(BlockTableRecord)tr.GetObject(d.Database.CurrentSpaceId,OpenMode.ForRead);
            var list=new List<ObjectId>();foreach(ObjectId id in space){if(list.Count>=limit)throw new InvalidOperationException("Không gian vượt quá "+limit+" đối tượng, chọn phạm vi nhỏ hơn.");list.Add(id);}
            return list.ToArray();
        }
        private static string[] ResourceInputs(string title,string notice,string[] labels,string[] values,bool multi=false) {
            WF.TextBox[] inputs;using(var f=UiKit.ResourceInput(title,notice,labels,values,multi,Entry.ActiveAppearance,out inputs))
                return A.ShowModalDialog(f)==WF.DialogResult.OK?inputs.Select(x=>x.Text).ToArray():null;
        }
        // Returns underlying data row indexes rather than displayed/sorted row number.
        private static int[] ResourceReview(string title,string notice,string[] columns,List<string[]> rows,bool selectable=false,string confirm="Chọn") {
            if(rows.Count>10000)throw new InvalidOperationException("Kết quả vượt quá 10.000 dòng; giảm phạm vi.");
            WF.DataGridView grid;
            using(var f=UiKit.ResourceGrid(title,notice,columns,rows,Entry.ActiveAppearance,selectable,confirm,out grid)) {
                for(int i=0;i<grid.Rows.Count;i++)grid.Rows[i].Tag=i;
                if(A.ShowModalDialog(f)!=WF.DialogResult.OK)return null;
                return selectable?grid.SelectedRows.Cast<WF.DataGridViewRow>().Select(r=>(int)r.Tag).Distinct().ToArray():Enumerable.Range(0,rows.Count).ToArray();
            }
        }
        private static void ResourcePick(Document d,ObjectId owner,IEnumerable<ObjectId> values) {
            ResourceContext(d,owner);var ids=values.Distinct().ToArray();
            // Don't clear old PICKFIRST for empty hits or cancelled dialogs.
            if(ids.Length==0){d.Editor.WriteMessage("\nKhông tìm thấy đối tượng chọn được trong không gian hiện tại.");return;}
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){var e=ResourceEntity(tr,id,owner);var layer=(LayerTableRecord)tr.GetObject(e.LayerId,OpenMode.ForRead);
                    if(layer.IsOff||layer.IsFrozen||!e.Visible)throw new InvalidOperationException("Kết quả có đối tượng ẩn hoặc Layer tắt/đóng băng.");}
                tr.Commit();
            }
            d.Editor.SetImpliedSelection(ids);d.Editor.WriteMessage("\nĐã chọn "+ids.Length+" đối tượng trực tiếp.");
        }
        private static void CheckLayerDraft(Database db,Transaction tr,IEnumerable<LayerDraft> rows) {
            var layers=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);var lines=(LinetypeTable)tr.GetObject(db.LinetypeTableId,OpenMode.ForRead);
            foreach(var row in rows){if(layers.Has(row.Name))throw new InvalidOperationException("Layer đã tồn tại, không ghi đè: "+row.Name);
                if(!lines.Has(row.Linetype)||((LinetypeTableRecord)tr.GetObject(lines[row.Linetype],OpenMode.ForRead)).IsDependent)throw new InvalidOperationException("Kiểu nét chưa có hoặc phụ thuộc Xref: "+row.Linetype);}
        }
        [CommandMethod("HNL_LMP_TLE2")]
        public void CreateLayers()=>Run("HNL_LMP_TLE2",d=>{
            Cad.EnsurePaperSafe();var owner=d.Database.CurrentSpaceId;
            var input=ResourceInputs("Tạo Layer từ Excel","Dán các cột TAB: Name / ACI / Linetype (tùy chọn). Chỉ tạo Layer mới; không tải kiểu nét hoặc đổi Layer cũ.",new[]{"Danh sách Layer"},new[]{"HNL_NEW\t7\tContinuous"},true);
            if(input==null)return;var plan=ResourceTools.Layers(input[0]);
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){CheckLayerDraft(d.Database,tr,plan);tr.Commit();}
            var preview=ResourceReview("Xem trước Layer mới","Chọn các dòng cần tạo. Nếu tên đã tồn tại hoặc thiếu kiểu nét, toàn bộ đợt tạo sẽ hủy.",new[]{"Tên Layer","Màu ACI","Kiểu nét"},plan.Select(x=>new[]{x.Name,x.Color.ToString(),x.Linetype}).ToList(),true,"Tạo đã chọn");
            if(preview==null||preview.Length==0||!Confirm("Tạo "+preview.Length+" Layer mới? Không ghi đè Layer cũ."))return;
            var selected=preview.Select(i=>plan[i]).ToArray();ResourceContext(d,owner);
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                CheckLayerDraft(d.Database,tr,selected);
                var layers=(LayerTable)tr.GetObject(d.Database.LayerTableId,OpenMode.ForWrite);var lt=(LinetypeTable)tr.GetObject(d.Database.LinetypeTableId,OpenMode.ForRead);
                foreach(var row in selected){var n=new LayerTableRecord{Name=row.Name,Color=Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci,row.Color),LinetypeObjectId=lt[row.Linetype]};layers.Add(n);tr.AddNewlyCreatedDBObject(n,true);}
                tr.Commit();
            }d.Editor.WriteMessage("\nĐã tạo "+selected.Length+" Layer mới. Có thể Undo trong CAD.");
        });
        private static short? ResourceAci(string title) {
            var result=ResourceInputs(title,"Nhập số màu ACI 1–255. True Color và ByLayer không được coi là cùng màu ACI.",new[]{"Màu ACI"},new[]{"7"});
            if(result==null)return null;short index;
            if(!short.TryParse(result[0],out index)||index<1||index>255)throw new InvalidOperationException("Màu ACI phải từ 1 đến 255.");
            return index;
        }
        private static string ColorKey(Entity e)=>e.Color.ColorMethod.ToString()+":"+e.Color.ToString();
        private static void ChangeResourcesColor(Document d,short color){
            var ids=ResourceSelection(d,"Chọn đối tượng trực tiếp cần đổi màu");if(ids==null)return;var owner=d.Database.CurrentSpaceId;
            var old=new string[ids.Length];var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                for(int i=0;i<ids.Length;i++){var e=ResourceEntity(tr,ids[i],owner,true);old[i]=ColorKey(e);rows.Add(new[]{e.Handle.ToString(),e.ObjectId.ObjectClass.DxfName,e.Layer,old[i],color==256?"ByLayer":"ACI "+color});}tr.Commit();
            }
            var selected=ResourceReview("Xem trước màu","Chỉ chỉnh màu trực tiếp của đối tượng đã chọn. Không mở/đổi các định nghĩa Block, DIM override hoặc màu Layer.",new[]{"Handle","Loại","Layer","Màu cũ","Màu mới"},rows,true,"Áp dụng");
            if(selected==null||selected.Length==0||!Confirm("Đổi màu "+selected.Length+" đối tượng?"))return;ResourceContext(d,owner);
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var work=selected.Select(i=>new{E=ResourceEntity(tr,ids[i],owner,true),Old=old[i]}).ToList();
                if(work.Any(x=>ColorKey(x.E)!=x.Old))throw new InvalidOperationException("Màu đã thay đổi, hủy toàn bộ.");
                foreach(var x in work){x.E.UpgradeOpen();x.E.ColorIndex=color;}tr.Commit();
            }d.Editor.Regen();
        }
        [CommandMethod("HNL_LMP_DM2")]
        public void ChangeColor()=>Run("HNL_LMP_DM2",d=>{var color=ResourceAci("Đổi màu ACI");if(color.HasValue)ChangeResourcesColor(d,color.Value);});
        [CommandMethod("HNL_LMP_RDM2")]
        public void RestoreByLayer()=>Run("HNL_LMP_RDM2",d=>{ChangeResourcesColor(d,256);});
        [CommandMethod("HNL_LMP_FDM2")]
        public void FindColor()=>Run("HNL_LMP_FDM2",d=>{
            Cad.EnsurePaperSafe();var color=ResourceAci("Tìm màu ACI");if(!color.HasValue)return;var owner=d.Database.CurrentSpaceId;
            var hits=new List<ObjectId>();var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in CurrentEntities(d,tr)){var e=ResourceEntity(tr,id,owner);var lr=(LayerTableRecord)tr.GetObject(e.LayerId,OpenMode.ForRead);
                    if(e.Visible&&!lr.IsOff&&!lr.IsFrozen&&e.Color.ColorMethod==Autodesk.AutoCAD.Colors.ColorMethod.ByAci&&e.ColorIndex==color.Value){hits.Add(id);rows.Add(new[]{e.Handle.ToString(),id.ObjectClass.DxfName,e.Layer});}}tr.Commit();
            }
            var selected=ResourceReview("Đối tượng có ACI "+color,"Tìm màu ACI đặt trực tiếp trong không gian hiện tại, không tính màu kế thừa hay Block lồng.",new[]{"Handle","Loại","Layer"},rows,true);
            if(selected!=null)ResourcePick(d,owner,selected.Select(i=>hits[i]));
        });
        private sealed class FieldRow {
            internal ObjectId Owner,Field;
            internal string Location,Code,Status;
            internal string[] Refs;
        }
        private static void AddReadField(Transaction tr,ObjectId container,ObjectId field,string location,List<FieldRow> rows) {
            if(field.IsNull)return;if(rows.Count>=10000)throw new InvalidOperationException("Quá 10.000 Field, giảm phạm vi.");
            var f=tr.GetObject(field,OpenMode.ForRead) as Field;
            if(f==null)throw new InvalidOperationException("Không đọc được Field: "+location);
            string code=f.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);
            string status=f.EvaluationStatus.Status.ToString();var refs=ResourceTools.FieldRefs(code);
            // No evaluation, repair or mutation: cached status may be stale.
            rows.Add(new FieldRow{Owner=container,Field=field,Location=location,Code=code,Status=status,Refs=refs});
        }
        private static List<FieldRow> ReadFields(Document d,Transaction tr,IEnumerable<ObjectId> ids,ObjectId owner){
            var rows=new List<FieldRow>();int cells=0;
            foreach(var id in ids){
                var e=ResourceEntity(tr,id,owner);
                if((e is DBText||e is MText)&&e.HasFields)AddReadField(tr,id,e.GetField(),e.Handle.ToString()+" · "+id.ObjectClass.DxfName,rows);
                var block=e as BlockReference;if(block!=null){
                    foreach(ObjectId aid in block.AttributeCollection){
                        var a=tr.GetObject(aid,OpenMode.ForRead) as AttributeReference;
                        if(a==null)throw new InvalidOperationException("Không đọc được ATT.");
                        if(a.HasFields)AddReadField(tr,id,a.GetField(),e.Handle+" · ATT "+a.Tag,rows);
                    }
                }
                var table=e as Table;if(table!=null){
                    if((long)table.Rows.Count*table.Columns.Count>10000)throw new InvalidOperationException("Table quá 10.000 ô; chưa hỗ trợ kiểm tra.");
                    for(int r=0;r<table.Rows.Count;r++)for(int c=0;c<table.Columns.Count;c++){
                        int n=table.Cells[r,c].Contents.Count;cells+=Math.Max(1,n);if(cells>30000)throw new InvalidOperationException("Quá 30.000 ô/nội dung cần kiểm tra.");
                        for(int k=0;k<n;k++){var fid=table.GetFieldId(r,c,k);AddReadField(tr,id,fid,e.Handle+" · R"+(r+1)+" C"+(c+1)+" ("+(k+1)+")",rows);}
                    }
                }
            }return rows;
        }
        private static Dictionary<string,ObjectId> ResourceIdMap(IEnumerable<ObjectId> ids){
            var map=new Dictionary<string,ObjectId>(StringComparer.Ordinal);
            foreach(var id in ids){string key=id.OldIdPtr.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);if(map.ContainsKey(key))throw new InvalidOperationException("ObjectId không duy nhất.");map.Add(key,id);}return map;
        }
        private static void FieldReview(Document d,bool sources){
            var ids=ResourceSelection(d,"Chọn TEXT, MTEXT, Block có ATT hoặc Table cần kiểm tra");if(ids==null)return;
            var owner=d.Database.CurrentSpaceId;List<FieldRow> fields;Dictionary<string,ObjectId> map;
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                fields=ReadFields(d,tr,ids,owner);map=ResourceIdMap(CurrentEntities(d,tr));tr.Commit();
            }
            var counts=fields.SelectMany(x=>x.Refs).GroupBy(x=>x,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.Count(),StringComparer.Ordinal);
            var rows=fields.Select(x=>new[]{x.Location,x.Status,x.Refs.Length.ToString(),x.Refs.Count(map.ContainsKey).ToString(),
                x.Refs.Count(refId=>counts[refId]>1).ToString(),x.Code.Length>500?x.Code.Substring(0,500)+"…":x.Code}).ToList();
            var chosen=ResourceReview(sources?"Chọn nguồn Field (BAS)":"Kiểm tra Field",
                sources?"Chọn dòng ATT / TEXT / ô Table để chọn nguồn _ObjId hiện có trong không gian này. Không chọn Table cha, không chọn nguồn lồng/Xref.":"Trạng thái đánh giá đã lưu (không ép cập nhật); tham chiếu lặp không nhất thiết lỗi. Liên kết chưa thấy có thể nằm ngoài phạm vi, không tự sửa hoặc xóa Field.",
                new[]{"Vị trí","Trạng thái lưu","Số ref","Ref ở không gian","Ref lặp","Code (tối đa 500 ký tự)"},rows,true,sources?"Chọn nguồn":"Chọn đối tượng Field");
            if(chosen==null)return;
            if(sources)ResourcePick(d,owner,chosen.SelectMany(i=>fields[i].Refs).Where(map.ContainsKey).Select(x=>map[x]).Where(id=>!chosen.Any(i=>fields[i].Owner==id)));
            else ResourcePick(d,owner,chosen.Select(i=>fields[i].Owner));
        }
        [CommandMethod("HNL_LMP_CFM2")]
        public void AuditFields()=>Run("HNL_LMP_CFM2",d=>{FieldReview(d,false);});
        [CommandMethod("HNL_LMP_BAS2")]
        public void FieldSources()=>Run("HNL_LMP_BAS2",d=>{FieldReview(d,true);});
        [CommandMethod("HNL_LMP_CFL2")]
        public void MissingLinks()=>Run("HNL_LMP_CFL2",d=>{
            var candidate=ResourceSelection(d,"Chọn hình học / Block muốn đối chiếu");if(candidate==null)return;var owner=d.Database.CurrentSpaceId;
            var hits=new List<ObjectId>();var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                var all=ReadFields(d,tr,CurrentEntities(d,tr),owner);var linked=new HashSet<string>(all.SelectMany(x=>x.Refs),StringComparer.Ordinal);
                foreach(var id in candidate){var e=ResourceEntity(tr,id,owner);string key=id.OldIdPtr.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if(!linked.Contains(key)){hits.Add(id);rows.Add(new[]{e.Handle.ToString(),id.ObjectClass.DxfName,e.Layer});}}tr.Commit();
            }
            var selected=ResourceReview("Nguồn chưa thấy tham chiếu _ObjId","Chỉ đối chiếu Field đọc được trong không gian này. Có thể có liên kết khác ở Layout/Block/Xref hoặc evaluator khác. KHÔNG khẳng định đối tượng mồ côi.",new[]{"Handle","Loại","Layer"},rows,true);
            if(selected!=null)ResourcePick(d,owner,selected.Select(i=>hits[i]));
        });
        private static double GeometryValue(Entity e,string property) {
            var p=e as Polyline;if(p!=null){if(property=="Area"&&!p.Closed)throw new InvalidOperationException("Diện tích chỉ hỗ trợ Polyline kín.");return property=="Area"?p.Area:p.Length;}
            var l=e as Line;if(l!=null&&property=="Length")return l.Length;
            throw new InvalidOperationException("Chỉ hỗ trợ LINE (chiều dài) và LWPOLYLINE (kín nếu diện tích).");
        }
        [CommandMethod("HNL_LMP_AFLF2")]
        public void MakeQuantityField()=>Run("HNL_LMP_AFLF2",d=>{
            string mode=Pick("Field tổng khối lượng","Tổng chiều dài (đơn vị DWG)","Tổng diện tích (đơn vị DWG²)");if(mode==null)return;
            string property=mode.StartsWith("Tổng diện")?"Area":"Length";var ids=ResourceSelection(d,"Chọn hình học tạo Field tổng",100);if(ids==null)return;var owner=d.Database.CurrentSpaceId;
            var refs=new string[ids.Length];var values=new double[ids.Length];var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                for(int i=0;i<ids.Length;i++){var e=ResourceEntity(tr,ids[i],owner);double v=GeometryValue(e,property);if(double.IsNaN(v)||double.IsInfinity(v)||v<0)throw new InvalidOperationException("Khối lượng không hợp lệ.");
                    values[i]=v;refs[i]=ids[i].OldIdPtr.ToInt64().ToString(System.Globalization.CultureInfo.InvariantCulture);rows.Add(new[]{e.Handle.ToString(),ids[i].ObjectClass.DxfName,v.ToString("G17",System.Globalization.CultureInfo.InvariantCulture)});}tr.Commit();
            }
            string code=ResourceTools.FieldSum(refs,property);rows.Add(new[]{"TỔNG",mode,values.Sum().ToString("G17",System.Globalization.CultureInfo.InvariantCulture)});
            if(ResourceReview("Xem trước Field tổng","Tạo MText mới có Field, không đổi hình học hoặc Field có sẵn; giữ nguyên đơn vị DWG.",new[]{"Handle","Loại","Giá trị"},rows)==null||!Confirm("Tạo một MText Field mới từ "+ids.Length+" đối tượng?"))return;
            var point=d.Editor.GetPoint("\nChọn vị trí MText Field mới: ");if(point.Status!=PromptStatus.OK)return;ResourceContext(d,owner);
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                for(int i=0;i<ids.Length;i++){var e=ResourceEntity(tr,ids[i],owner);if(GeometryValue(e,property)!=values[i])throw new InvalidOperationException("Hình học đã thay đổi; hủy tạo Field.");}
                var layer=(LayerTableRecord)tr.GetObject(d.Database.Clayer,OpenMode.ForRead);if(layer.IsLocked||layer.IsFrozen||layer.IsOff||layer.IsDependent)throw new InvalidOperationException("Layer hiện hành không cho phép tạo chữ.");
                var space=(BlockTableRecord)tr.GetObject(owner,OpenMode.ForWrite);
                var m=new MText();m.SetDatabaseDefaults(d.Database);m.Location=point.Value.TransformBy(d.Editor.CurrentUserCoordinateSystem);
                if(d.Database.Textsize<=0)throw new InvalidOperationException("Chiều cao chữ hiện hành không hợp lệ.");
                m.TextHeight=d.Database.Textsize;space.AppendEntity(m);tr.AddNewlyCreatedDBObject(m,true);
                var f=new Field(code);var fid=m.SetField("Text",f);tr.AddNewlyCreatedDBObject(f,true);
                if(fid.IsNull||!ResourceTools.FieldRefs(f.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers)).OrderBy(x=>x).SequenceEqual(refs.OrderBy(x=>x)))throw new InvalidOperationException("Không xác minh được liên kết Field vừa tạo; hủy.");
                tr.Commit();
            }d.Editor.Regen();d.Editor.WriteMessage("\nĐã tạo Field mới; dùng UPDATEFIELD để cập nhật khi cần.");
        });
        private static BlockReference ResourceBlock(Transaction tr,ObjectId id,ObjectId owner,bool editable=false){
            var b=ResourceEntity(tr,id,owner,editable) as BlockReference;
            if(b==null||b is MInsertBlock)throw new InvalidOperationException("Chọn Block reference đơn, không MINSERT.");
            var def=(BlockTableRecord)tr.GetObject(b.IsDynamicBlock?b.DynamicBlockTableRecord:b.BlockTableRecord,OpenMode.ForRead);
            if(def.IsFromExternalReference||def.IsFromOverlayReference||def.IsDependent)throw new InvalidOperationException("Không thao tác Block Xref/phụ thuộc.");
            return b;
        }
        private static string BlockName(Transaction tr,BlockReference b)=>((BlockTableRecord)tr.GetObject(b.IsDynamicBlock?b.DynamicBlockTableRecord:b.BlockTableRecord,OpenMode.ForRead)).Name;
        private static string SafeValue(object x) {string value=Convert.ToString(x,System.Globalization.CultureInfo.InvariantCulture)??"";return value.Length>500?value.Substring(0,500)+"…":value;}
        [CommandMethod("HNL_LMP_ATK2")]
        public void BlockStats()=>Run("HNL_LMP_ATK2",d=>{
            var ids=ResourceSelection(d,"Chọn Block để thống kê");if(ids==null)return;var owner=d.Database.CurrentSpaceId;
            var rows=new List<string[]>();var names=new Dictionary<string,int>(Core.Cmp);
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){var b=ResourceBlock(tr,id,owner);string name=BlockName(tr,b);int count;names.TryGetValue(name,out count);names[name]=count+1;
                    rows.Add(new[]{name,b.Handle.ToString(),"INSERT",b.IsDynamicBlock?"Dynamic":"Static"});
                    foreach(ObjectId aid in b.AttributeCollection){var a=(AttributeReference)tr.GetObject(aid,OpenMode.ForRead);if(rows.Count>=10000)throw new InvalidOperationException("Quá 10.000 dòng.");rows.Add(new[]{name,b.Handle.ToString(),"ATT "+a.Tag,SafeValue(a.TextString)});}
                    if(b.IsDynamicBlock)foreach(DynamicBlockReferenceProperty p in b.DynamicBlockReferencePropertyCollection){if(rows.Count>=10000)throw new InvalidOperationException("Quá 10.000 dòng.");rows.Add(new[]{name,b.Handle.ToString(),"DYN "+p.PropertyName,SafeValue(p.Value)});}
                }tr.Commit();
            }
            rows.InsertRange(0,names.OrderBy(x=>x.Key).Select(x=>new[]{x.Key,"","Số Block đã chọn",x.Value.ToString()}));
            ResourceReview("Thống kê Block/ATT/Dynamic","Thống kê dạng đọc, mỗi INSERT là một Block. Không đếm lồng hoặc lấy dữ liệu Xref, không ghi cấu hình Dynamic.",new[]{"Tên hiệu lực","Handle","Thuộc tính","Giá trị"},rows);
        });
        [CommandMethod("HNL_LMP_BFM2")]
        public void FindBlocks()=>Run("HNL_LMP_BFM2",d=>{
            var selected=ResourceSelection(d,"Chọn đúng một Block mẫu",1);if(selected==null)return;var owner=d.Database.CurrentSpaceId;
            var hits=new List<ObjectId>();var rows=new List<string[]>();string name;
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                name=BlockName(tr,ResourceBlock(tr,selected[0],owner));
                foreach(var id in CurrentEntities(d,tr)){var e=ResourceEntity(tr,id,owner);var b=e as BlockReference;if(b==null||b is MInsertBlock)continue;var def=(BlockTableRecord)tr.GetObject(b.IsDynamicBlock?b.DynamicBlockTableRecord:b.BlockTableRecord,OpenMode.ForRead);
                    var layer=(LayerTableRecord)tr.GetObject(b.LayerId,OpenMode.ForRead);
                    if(!def.IsFromExternalReference&&!def.IsFromOverlayReference&&!def.IsDependent&&Core.Cmp.Equals(def.Name,name)&&b.Visible&&!layer.IsOff&&!layer.IsFrozen){hits.Add(id);rows.Add(new[]{name,b.Handle.ToString(),b.Layer});}}
                tr.Commit();
            }
            var chosen=ResourceReview("Chọn Block cùng tên hiệu lực","Chỉ trong không gian hiện tại. Block dynamic cùng tên gốc có thể khác Visibility; không lọc hình học theo ranh giới.",new[]{"Tên","Handle","Layer"},rows,true);
            if(chosen!=null)ResourcePick(d,owner,chosen.Select(i=>hits[i]));
        });
        private static bool PlainAtt(AttributeReference a)=>!a.IsMTextAttribute&&!a.IsConstant&&!a.HasFields&&ResourceTools.PlainText(a.TextString);
        private static Dictionary<string,AttributeReference> Attributes(Transaction tr,BlockReference b) {
            var map=new Dictionary<string,AttributeReference>(Core.Cmp);
            foreach(ObjectId id in b.AttributeCollection){var a=(AttributeReference)tr.GetObject(id,OpenMode.ForRead);if(map.ContainsKey(a.Tag))throw new InvalidOperationException("TAG trùng: "+a.Tag);map.Add(a.Tag,a);}
            return map;
        }
        [CommandMethod("HNL_LMP_APA2")]
        public void CopyAtt()=>Run("HNL_LMP_APA2",d=>{
            var sample=ResourceSelection(d,"Chọn đúng một Block mẫu",1);if(sample==null)return;var owner=d.Database.CurrentSpaceId;string name;
            var values=new Dictionary<string,string>(Core.Cmp);
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                var b=ResourceBlock(tr,sample[0],owner);name=BlockName(tr,b);
                foreach(var x in Attributes(tr,b))if(PlainAtt(x.Value))values.Add(x.Key,x.Value.TextString);tr.Commit();
            }
            if(values.Count==0)throw new InvalidOperationException("Block mẫu không có ATT chữ thuần.");
            string tag=Pick("Chọn TAG sao chép",values.Keys.OrderBy(x=>x).ToArray());if(tag==null)return;
            var target=ResourceSelection(d,"Chọn Block đích cùng tên",500);if(target==null)return;if(target.Contains(sample[0]))throw new InvalidOperationException("Không chọn lại Block mẫu.");
            var rows=new List<string[]>();var old=new List<string>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in target){var b=ResourceBlock(tr,id,owner,true);if(!Core.Cmp.Equals(BlockName(tr,b),name))throw new InvalidOperationException("Block khác tên hiệu lực.");
                    AttributeReference a;if(!Attributes(tr,b).TryGetValue(tag,out a)||!PlainAtt(a)||((LayerTableRecord)tr.GetObject(a.LayerId,OpenMode.ForRead)).IsLocked)throw new InvalidOperationException("ATT bị khóa, thiếu TAG, Field hoặc MText; hủy toàn bộ.");
                    old.Add(a.TextString);rows.Add(new[]{b.Handle.ToString(),tag,a.TextString,values[tag]});}tr.Commit();
            }
            var chosen=ResourceReview("Xem trước sao chép ATT","Chỉ thay giá trị chữ thuần của một TAG trên Block cùng tên; không đổi block definition, ATT có Field/MTEXT/Constant.",new[]{"Handle","TAG","Cũ","Mới"},rows,true,"Áp dụng");
            if(chosen==null||chosen.Length==0||!Confirm("Sao chép TAG "+tag+" sang "+chosen.Length+" Block?"))return;ResourceContext(d,owner);
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var b=ResourceBlock(tr,sample[0],owner);AttributeReference sa;if(!Attributes(tr,b).TryGetValue(tag,out sa)||!PlainAtt(sa)||sa.TextString!=values[tag])throw new InvalidOperationException("ATT nguồn đã thay đổi.");
                var work=new List<AttributeReference>();
                foreach(int i in chosen){var dest=ResourceBlock(tr,target[i],owner,true);AttributeReference a;if(!Core.Cmp.Equals(BlockName(tr,dest),name)||!Attributes(tr,dest).TryGetValue(tag,out a)||!PlainAtt(a)||a.TextString!=old[i]||((LayerTableRecord)tr.GetObject(a.LayerId,OpenMode.ForRead)).IsLocked)throw new InvalidOperationException("ATT đích đã thay đổi hoặc bị khóa.");work.Add(a);}
                foreach(var a in work){a.UpgradeOpen();a.TextString=values[tag];a.AdjustAlignment(d.Database);}tr.Commit();
            }d.Editor.Regen();
        });
        private static string ReadText(Entity e){var t=e as DBText;if(t!=null&&!(t is AttributeReference)&&!(t is AttributeDefinition))return t.TextString;var mt=e as MText;return mt==null?null:mt.Contents;}
        private static bool SafeText(Entity e) {var text=ReadText(e);var mt=e as MText;return text!=null&&!e.HasFields&&ResourceTools.PlainText(text)&&(mt==null||mt.Text==text);}
        [CommandMethod("HNL_LMP_FRMFIND")]
        public void FindText()=>Run("HNL_LMP_FRMFIND",d=>{
            Cad.EnsurePaperSafe();var input=ResourceInputs("Tìm TEXT / MTEXT","Tìm chuỗi chữ hiện có, không sửa đối tượng, chỉ trong không gian hiện tại.",new[]{"Chuỗi tìm"},new[]{""});if(input==null)return;if(string.IsNullOrEmpty(input[0]))throw new InvalidOperationException("Nhập nội dung tìm.");
            var owner=d.Database.CurrentSpaceId;var hits=new List<ObjectId>();var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in CurrentEntities(d,tr)){var e=ResourceEntity(tr,id,owner);string text=ReadText(e);var layer=(LayerTableRecord)tr.GetObject(e.LayerId,OpenMode.ForRead);if(text!=null&&e.Visible&&!layer.IsOff&&!layer.IsFrozen&&text.IndexOf(input[0],StringComparison.OrdinalIgnoreCase)>=0){hits.Add(id);rows.Add(new[]{e.Handle.ToString(),id.ObjectClass.DxfName,SafeValue(text)});}}tr.Commit();
            }
            var chosen=ResourceReview("Kết quả tìm chữ","Kết quả TEXT/MTEXT trực tiếp, không quét ATT bên trong Block hoặc ô Table.",new[]{"Handle","Loại","Nội dung"},rows,true);
            if(chosen!=null)ResourcePick(d,owner,chosen.Select(i=>hits[i]));
        });
        [CommandMethod("HNL_LMP_FRM2")]
        public void ReplaceText()=>Run("HNL_LMP_FRM2",d=>{
            var input=ResourceInputs("Tìm và thay chữ","Phân biệt chữ hoa/thường, thay literal. Không sửa Field, ký hiệu, chữ đa dòng có định dạng hoặc nội dung lồng.",new[]{"Tìm","Đổi thành"},new[]{"",""});if(input==null)return;
            if(input[0].Length==0||!ResourceTools.PlainText(input[0])||!ResourceTools.PlainText(input[1]))throw new InvalidOperationException("Giá trị tìm/thay phải là chữ thuần.");
            var ids=ResourceSelection(d,"Chọn TEXT / MTEXT cần thay");if(ids==null)return;var owner=d.Database.CurrentSpaceId;
            var hits=new List<ObjectId>();var before=new List<string>();var after=new List<string>();var rows=new List<string[]>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){var e=ResourceEntity(tr,id,owner,true);if(!SafeText(e))throw new InvalidOperationException("Có chữ không thuần, Field hoặc đối tượng khác: "+e.Handle);
                    string old=ReadText(e),next=ResourceTools.ReplacePlain(old,input[0],input[1]);if(old==next)continue;
                    hits.Add(id);before.Add(old);after.Add(next);rows.Add(new[]{e.Handle.ToString(),id.ObjectClass.DxfName,SafeValue(old),SafeValue(next)});}tr.Commit();
            }
            var chosen=ResourceReview("Xem trước thay chữ","Chỉ áp dụng các dòng chọn; giữ nguyên hình học chữ và tránh nội dung có Field hoặc định dạng.",new[]{"Handle","Loại","Cũ","Mới"},rows,true,"Thay chữ");
            if(chosen==null||chosen.Length==0||!Confirm("Thay chữ "+chosen.Length+" đối tượng?"))return;ResourceContext(d,owner);
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var work=chosen.Select(i=>new{E=ResourceEntity(tr,hits[i],owner,true),Old=before[i],Next=after[i]}).ToList();
                if(work.Any(x=>!SafeText(x.E)||ReadText(x.E)!=x.Old))throw new InvalidOperationException("Dữ liệu đã thay đổi.");
                foreach(var x in work){x.E.UpgradeOpen();if(x.E is DBText t){t.TextString=x.Next;t.AdjustAlignment(d.Database);}else ((MText)x.E).Contents=x.Next;}tr.Commit();
            }d.Editor.Regen();
        });
        private static ObjectId TextStyle(Entity e)=>e is DBText?((DBText)e).TextStyleId:((MText)e).TextStyleId;
        [CommandMethod("HNL_LMP_CTS2")]
        public void ChangeTextStyle()=>Run("HNL_LMP_CTS2",d=>{
            var ids=ResourceSelection(d,"Chọn TEXT / MTEXT cần đổi kiểu chữ");if(ids==null)return;var owner=d.Database.CurrentSpaceId;var names=new List<string>();
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                var styles=(TextStyleTable)tr.GetObject(d.Database.TextStyleTableId,OpenMode.ForRead);
                foreach(ObjectId sid in styles){var st=(TextStyleTableRecord)tr.GetObject(sid,OpenMode.ForRead);if(!st.IsDependent&&!st.IsShapeFile)names.Add(st.Name);}tr.Commit();
            }
            if(names.Count==0)return;string target=Pick("Chọn TextStyle có sẵn",names.OrderBy(x=>x).ToArray());if(target==null)return;
            var rows=new List<string[]>();var before=new List<ObjectId>();var values=new List<string>();ObjectId dest;
            using(var tr=d.Database.TransactionManager.StartOpenCloseTransaction()){
                var styles=(TextStyleTable)tr.GetObject(d.Database.TextStyleTableId,OpenMode.ForRead);if(!styles.Has(target))throw new InvalidOperationException("Kiểu chữ không tồn tại.");dest=styles[target];
                foreach(var id in ids){var e=ResourceEntity(tr,id,owner,true);if(!SafeText(e))throw new InvalidOperationException("Chỉ đổi kiểu chữ của TEXT/MTEXT thuần, không sửa Field/inline format.");
                    var prev=TextStyle(e);before.Add(prev);values.Add(ReadText(e));rows.Add(new[]{e.Handle.ToString(),((TextStyleTableRecord)tr.GetObject(prev,OpenMode.ForRead)).Name,target,SafeValue(ReadText(e))});}tr.Commit();
            }
            var chosen=ResourceReview("Xem trước TextStyle","Chỉ gán kiểu chữ có sẵn. Không sửa định nghĩa style, không đổi nội dung hoặc tự thay font style.",new[]{"Handle","Cũ","Mới","Nội dung"},rows,true,"Đổi kiểu");
            if(chosen==null||chosen.Length==0||!Confirm("Gán TextStyle "+target+" cho "+chosen.Length+" đối tượng?"))return;ResourceContext(d,owner);
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var styles=(TextStyleTable)tr.GetObject(d.Database.TextStyleTableId,OpenMode.ForRead);if(!styles.Has(target)||styles[target]!=dest)throw new InvalidOperationException("Kiểu chữ đã thay đổi.");
                var work=chosen.Select(i=>new{E=ResourceEntity(tr,ids[i],owner,true),Before=before[i],Value=values[i]}).ToList();
                if(work.Any(x=>!SafeText(x.E)||TextStyle(x.E)!=x.Before||ReadText(x.E)!=x.Value))throw new InvalidOperationException("Dữ liệu chữ đã thay đổi.");
                foreach(var x in work){x.E.UpgradeOpen();if(x.E is DBText t){t.TextStyleId=dest;t.AdjustAlignment(d.Database);}else ((MText)x.E).TextStyleId=dest;}tr.Commit();
            }d.Editor.Regen();
        });

    }
}
