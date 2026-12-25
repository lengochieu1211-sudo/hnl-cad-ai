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
        private static WF.Form Form(string title,int width=440,int height=440)=>new WF.Form{
            Text=title,Width=width,Height=height,StartPosition=WF.FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false,MinimumSize=new SD.Size(width,height)};
        private static UiOption Combo(IEnumerable<string> items){
            var v=new UiOption{Dock=WF.DockStyle.Top,DropDownStyle=WF.ComboBoxStyle.DropDownList};
            v.Items.AddRange(items.Cast<object>().ToArray());if(v.Items.Count>0)v.SelectedIndex=0;return v;
        }
        private static void Style(WF.Control c,UiTheme theme){
            c.BackColor=c is WF.ListBox||c is WF.ComboBox||c is WF.TextBox||c is WF.NumericUpDown?theme.Input:theme.Card;c.ForeColor=theme.Ink;
            var b=c as UiButton;if(b!=null)b.Theme=theme;
            var opt=c as UiOption;if(opt!=null){opt.Theme=theme;opt.ItemHeight=Math.Max(22,opt.Font.Height+7);}
            var grid=c as WF.DataGridView;if(grid!=null){
                grid.EnableHeadersVisualStyles=false;grid.BackgroundColor=theme.Surface;grid.GridColor=theme.Border;
                grid.ColumnHeadersDefaultCellStyle.BackColor=theme.Header;grid.ColumnHeadersDefaultCellStyle.ForeColor=theme.Ink;
                grid.DefaultCellStyle.BackColor=theme.Input;grid.DefaultCellStyle.ForeColor=theme.Ink;
                grid.DefaultCellStyle.SelectionBackColor=theme.Selection;grid.DefaultCellStyle.SelectionForeColor=theme.Ink;
            }
            foreach(WF.Control ch in c.Controls)Style(ch,theme);
        }
        private static bool Show(WF.Form f){
            var footer=new WF.FlowLayoutPanel{Dock=WF.DockStyle.Bottom,Height=48,FlowDirection=WF.FlowDirection.RightToLeft,Padding=new WF.Padding(8,4,8,4)};
            var cancel=new UiButton{Text="Hủy",DialogResult=WF.DialogResult.Cancel,AutoSize=true,MinimumSize=new SD.Size(76,30)};
            var ok=new UiButton{Text="Áp dụng",DialogResult=WF.DialogResult.OK,AutoSize=true,Primary=true,MinimumSize=new SD.Size(90,30)};
            footer.Controls.Add(cancel);footer.Controls.Add(ok);f.Controls.Add(footer);footer.SendToBack();f.AcceptButton=ok;f.CancelButton=cancel;
            string skin="Cổ điển";int pct=100;
            try{using(var r=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\HNL Tool\LayoutManager\Appearance")){
                if(r!=null){skin=r.GetValue("Skin")as string??skin;int n;if(int.TryParse(Convert.ToString(r.GetValue("FontPercent")),out n)&&n>=90&&n<=120)pct=n;}
            }}catch(System.Exception){}
            var font=new SD.Font("Segoe UI",9F*pct/100F);f.Font=font;f.Disposed+=(o,e)=>font.Dispose();Style(f,UiTheme.Resolve(skin));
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
        private static WF.CheckedListBox Checklist(WF.Form f,IEnumerable<string> names){
            var list=new WF.CheckedListBox{Dock=WF.DockStyle.Fill,CheckOnClick=true};
            foreach(var n in names)list.Items.Add(n,Core.Cmp.Equals(n,LayoutManager.Current.CurrentLayout));
            var all=new WF.CheckBox{Text="Chọn tất cả Layout",Dock=WF.DockStyle.Top,Height=28};
            all.CheckedChanged+=(o,e)=>{for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,all.Checked);};
            f.Controls.Add(list);f.Controls.Add(all);return list;
        }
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
        [CommandMethod("HNL_LMP_DMBV")]
        public void Dmbv()=>Run("HNL_LMP_DMBV",d=>{
            Cad.EnsurePaperSafe();if(d.Database.TileMode)throw new InvalidOperationException("Mở một Layout để đặt bảng.");
            var p=new PromptEntityOptions("\nChọn TEXT/MTEXT mẫu trên layer tiêu đề: ");p.SetRejectMessage("\nChỉ chọn TEXT hoặc MTEXT.");p.AddAllowedClass(typeof(DBText),true);p.AddAllowedClass(typeof(MText),true);
            var r=d.Editor.GetEntity(p);if(r.Status!=PromptStatus.OK)return;var names=PickLayouts(d,"Chọn các Layout lập danh mục");if(names==null||names.Length==0)return;
            var at=d.Editor.GetPoint("\nĐiểm đặt bảng danh mục: ");if(at.Status!=PromptStatus.OK)return;
            if(names.Length>1000)throw new InvalidOperationException("Tối đa 1.000 Layout mỗi bảng.");
            using(var tr=d.Database.TransactionManager.StartTransaction()){
                var sample=(Entity)tr.GetObject(r.ObjectId,OpenMode.ForRead);if(sample.OwnerId!=d.Database.CurrentSpaceId)throw new InvalidOperationException("Mẫu phải thuộc Paper Space hiện tại.");
                var rows=new List<string[]>();foreach(var l in Layouts(d.Database,tr).Where(x=>names.Contains(x.LayoutName,Core.Cmp))){
                    var b=(BlockTableRecord)tr.GetObject(l.BlockTableRecordId,OpenMode.ForRead);var titles=new List<string>();
                    foreach(ObjectId id in b){if(id.ObjectClass.DxfName!="TEXT"&&id.ObjectClass.DxfName!="MTEXT")continue;var e=(Entity)tr.GetObject(id,OpenMode.ForRead);
                        if(e.LayerId!=sample.LayerId)continue;string title=e is DBText?((DBText)e).TextString:((MText)e).Text;if(!string.IsNullOrWhiteSpace(title))titles.Add(title.Trim());}
                    rows.Add(new[]{l.LayoutName,string.Join(" / ",titles.Distinct(Core.Cmp))});
                }
                if(rows.Count!=names.Length)throw new InvalidOperationException("Layout đã thay đổi.");
                var table=new Table{TableStyle=d.Database.Tablestyle,Position=at.Value.TransformBy(d.Editor.CurrentUserCoordinateSystem)};
                table.SetSize(rows.Count+2,3);table.SetRowHeight(8);table.SetColumnWidth(42);table.Cells[0,0].TextString="DANH MỤC BẢN VẼ";
                table.Cells[1,0].TextString="STT";table.Cells[1,1].TextString="Layout";table.Cells[1,2].TextString="Tên bản vẽ";
                for(int i=0;i<rows.Count;i++){table.Cells[i+2,0].TextString=(i+1).ToString();table.Cells[i+2,1].TextString=rows[i][0];table.Cells[i+2,2].TextString=rows[i][1];}
                table.GenerateLayout();var space=(BlockTableRecord)tr.GetObject(d.Database.CurrentSpaceId,OpenMode.ForWrite);space.AppendEntity(table);tr.AddNewlyCreatedDBObject(table,true);tr.Commit();
            }
        });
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
    }
}
