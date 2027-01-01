using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Security.Cryptography;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.PlottingServices;
using A = Autodesk.AutoCAD.ApplicationServices.Application;

namespace HnlLayout {
    internal static class Cad {
        internal static Document Active => A.DocumentManager.MdiActiveDocument;
        internal static string DocPath(Document d) => d == null ? "" : d.Name;
        internal static bool IsSavedPath(string p) => !string.IsNullOrWhiteSpace(p) && Path.IsPathRooted(p) && File.Exists(p) && Core.Cmp.Equals(Path.GetExtension(p),".dwg");
        internal static Document FindOpen(string p) => A.DocumentManager.Cast<Document>().FirstOrDefault(d=>Core.Cmp.Equals(DocPath(d),p));
        internal static List<Sheet> Scan(Database db,string path,bool count) {
            var rows = new List<Sheet>();
            using(var tr = db.TransactionManager.StartOpenCloseTransaction()) {
                var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
                foreach(DBDictionaryEntry e in dict) {
                    var l = (Layout)tr.GetObject(e.Value,OpenMode.ForRead); if(l.ModelType) continue;
                    var s = new Sheet { Path=path,Name=l.LayoutName,Handle=l.Handle.ToString(),Tab=l.TabOrder,Device=l.PlotConfigurationName,Media=l.CanonicalMediaName,Style=l.CurrentStyleSheet,Rotation=l.PlotRotation.ToString(),Display=l.ShowPlotStyles,Fingerprint=Convert.ToString(db.FingerprintGuid,CultureInfo.InvariantCulture),PlotSignature=SetupSignature(l) };
                    if(count) { s.Vp=0; var b=(BlockTableRecord)tr.GetObject(l.BlockTableRecordId,OpenMode.ForRead); foreach(ObjectId id in b) if(id.ObjectClass.DxfName=="VIEWPORT") { var v=(Viewport)tr.GetObject(id,OpenMode.ForRead); if(v.Number>1) s.Vp++; } }
                    rows.Add(s);
                }
                tr.Commit();
            }
            return rows.OrderBy(x=>x.Tab).ToList();
        }
        private static string SetupSignature(PlotSettings l) {
            // Reflect optional cross-version properties to retain the existing SDK matrix; fail reads rather than silently ignore.
            var names=new[]{"PlotType","PlotWindowArea","PlotViewName","PlotOrigin","PlotPaperUnits","UseStandardScale","StdScaleType","CustomPrintScale","PlotCentered","PlotPlotStyles","PlotWithLineweights","ScaleLineweights","PlotHidden","PlotTransparency","ShadePlot","ShadePlotResLevel","ShadePlotCustomDpi","PrintLineweights","PlotPaperSize","PlotPaperMargins","PlotViewportBorders"};
            return string.Join("|",names.Select(k=>{var p=l.GetType().GetProperty(k);if(p==null)return k+"=unsupported";try{return k+"="+SignatureValue(p.GetValue(l,null),0);}catch(System.Reflection.TargetInvocationException ex){return k+"=not-applicable:"+(ex.InnerException==null?ex.GetType().Name:ex.InnerException.GetType().Name);}}));
        }
        private static string SignatureValue(object value,int depth){
            if(value==null)return "null";var type=value.GetType();
            if(depth<3){var props=new[]{"Numerator","Denominator","X","Y","Z","MinPoint","MaxPoint"}.Select(n=>type.GetProperty(n)).Where(p=>p!=null).ToArray();if(props.Length>0)return string.Join(",",props.Select(p=>p.Name+":"+SignatureValue(p.GetValue(value,null),depth+1)));}
            return Convert.ToString(value,CultureInfo.InvariantCulture);
        }
        private static string SourceStamp(string p){using(var f=new FileStream(p,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(f));}
        internal static List<Sheet> ScanFile(string p,bool count,bool commandContext=false) {
            var open=FindOpen(p);
            if(open!=null) { if(open!=Active) throw new InvalidOperationException("Hãy chuyển sang hoặc đóng DWG đang mở: "+p); if(commandContext)return Scan(open.Database,p,count); using(open.LockDocument()) return Scan(open.Database,p,count); }
            if(!IsSavedPath(p)) throw new FileNotFoundException("Không tìm thấy DWG",p);
            using(var db=new Database(false,true)) { db.ReadDwgFile(p,FileOpenMode.OpenForReadAndAllShare,false,null); db.CloseInput(true); return Scan(db,p,count); }
        }
        private sealed class Backup { internal object Original, Last; }
        private static readonly Dictionary<string,Dictionary<string,Backup>> profiles = new Dictionary<string,Dictionary<string,Backup>>();
        private static Dictionary<string,Backup> Profile() { var k=Convert.ToString(A.GetSystemVariable("CPROFILE")); if(!profiles.TryGetValue(k,out var b)) profiles[k]=b=new Dictionary<string,Backup>(); return b; }
        private static bool Same(object a,object b) => Convert.ToString(a)==Convert.ToString(b);
        internal static string Optimize(int cache) {
            var b=Profile(); var notes=new List<string>();
            foreach(var p in new Dictionary<string,int>{{"LAYOUTREGENCTL",cache},{"FILETABPREVIEW",0},{"FILETABTHUMBHOVER",0}}) try {
                var old=A.GetSystemVariable(p.Key); b.TryGetValue(p.Key,out var rec);
                if(rec!=null && !Same(old,rec.Last)) { notes.Add(p.Key+": giữ thay đổi ngoài HNL"); continue; }
                if(Same(old,p.Value)) continue;
                A.SetSystemVariable(p.Key,Convert.ToInt16(p.Value)); b[p.Key]=new Backup{Original=rec==null?old:rec.Original,Last=p.Value}; notes.Add(p.Key+": "+old+" → "+p.Value);
            } catch(System.Exception ex){notes.Add(p.Key+": "+ex.Message);}
            return notes.Count==0?"Cấu hình đã phù hợp.":string.Join(" | ",notes);
        }
        internal static string RestoreProfile() {
            var b=Profile(); var notes=new List<string>();
            foreach(var p in b.ToArray()) try {
                var old=A.GetSystemVariable(p.Key);
                if(Same(old,p.Value.Original)) { b.Remove(p.Key); continue; }
                if(!Same(old,p.Value.Last)) { notes.Add(p.Key+": giữ thay đổi ngoài HNL"); continue; }
                A.SetSystemVariable(p.Key,p.Value.Original); b.Remove(p.Key);
            } catch(System.Exception ex){notes.Add(p.Key+": "+ex.Message);}
            return notes.Count==0?"Đã khôi phục cấu hình phiên CAD.":string.Join(" | ",notes);
        }
        private static readonly Dictionary<Database,HashSet<ObjectId>> display = new Dictionary<Database,HashSet<ObjectId>>();
        internal static void Forget(Database db) { display.Remove(db); }
        internal static int SetDisplay(Document d,bool restore) {
            if(!display.TryGetValue(d.Database,out var set)) set=new HashSet<ObjectId>();
            var next=new HashSet<ObjectId>(set); int n=0;
            using(var tr=d.Database.TransactionManager.StartTransaction()) {
                var dict=(DBDictionary)tr.GetObject(d.Database.LayoutDictionaryId,OpenMode.ForRead);
                foreach(DBDictionaryEntry e in dict) {
                    var l=(Layout)tr.GetObject(e.Value,OpenMode.ForRead); if(l.ModelType) continue;
                    if(restore && next.Contains(e.Value)) { if(!l.ShowPlotStyles) {l.UpgradeOpen();l.ShowPlotStyles=true;n++;} next.Remove(e.Value); }
                    if(!restore && l.ShowPlotStyles) {l.UpgradeOpen(); l.ShowPlotStyles=false;next.Add(e.Value);n++;}
                }
                tr.Commit();
            }
            if(next.Count==0) display.Remove(d.Database); else display[d.Database]=next;
            return n;
        }
        internal static void EnsurePaperSafe() { if(Convert.ToInt32(A.GetSystemVariable("TILEMODE"))==0 && Convert.ToInt32(A.GetSystemVariable("CVPORT"))>1) throw new InvalidOperationException("Thoát viewport về Paper Space trước."); }
        internal static void OpenSheet(Document doc,Sheet sheet) {
            using(var tr=doc.Database.TransactionManager.StartOpenCloseTransaction()) {
                var dict=(DBDictionary)tr.GetObject(doc.Database.LayoutDictionaryId,OpenMode.ForRead);
                if(!dict.Contains(sheet.Name))throw new InvalidOperationException("Layout không còn tồn tại; làm mới danh sách.");
                var l=(Layout)tr.GetObject(dict.GetAt(sheet.Name),OpenMode.ForRead);
                if(l.ModelType||!Core.Cmp.Equals(l.Handle.ToString(),sheet.Handle))throw new InvalidOperationException("Layout đã thay đổi; làm mới danh sách.");
                tr.Commit();
            }
            if(!Core.Cmp.Equals(LayoutManager.Current.CurrentLayout,sheet.Name))LayoutManager.Current.CurrentLayout=sheet.Name;
        }
        internal static string Benchmark(Document d) {
            EnsurePaperSafe(); var rows=Scan(d.Database,DocPath(d),false); var original=LayoutManager.Current.CurrentLayout; var result=new List<string>();
            try { for(int pass=1;pass<=2;pass++) {double sum=0;int n=0; foreach(var s in rows) { if(Core.Cmp.Equals(LayoutManager.Current.CurrentLayout,s.Name)) continue;var sw=Stopwatch.StartNew(); LayoutManager.Current.CurrentLayout=s.Name; sw.Stop();sum+=sw.Elapsed.TotalMilliseconds;n++; d.Editor.WriteMessage("\nHNL Tool | "+s.Name+" : "+sw.Elapsed.TotalMilliseconds.ToString("F0")+" ms");} result.Add("Lượt "+pass+": "+(n==0?"không có mẫu":(sum/n).ToString("F0")+" ms/tab"));} }
            finally { if(!Core.Cmp.Equals(LayoutManager.Current.CurrentLayout,original)) LayoutManager.Current.CurrentLayout=original; }
            return string.Join(" | ",result)+" (không đo thời gian GPU hoàn tất)";
        }
        internal static void CheckDevices(IEnumerable<Sheet> rows) {
            var p=PlotSettingsValidator.Current;
            using(var scratch=new PlotSettings(false))p.RefreshLists(scratch);
            var devices=new HashSet<string>(p.GetPlotDeviceList().Cast<string>(),Core.Cmp);
            var styles=new HashSet<string>(p.GetPlotStyleSheetList().Cast<string>(),Core.Cmp);
            var mediaByDevice=new Dictionary<string,HashSet<string>>(Core.Cmp);
            foreach(var s in rows) {
                s.Validation=null;
                if(!string.IsNullOrWhiteSpace(s.Device)&&!devices.Contains(s.Device)) s.Validation="Không tìm thấy máy in/PC3";
                else if(!string.IsNullOrWhiteSpace(s.Style)&&!styles.Contains(s.Style)&&!Core.Cmp.Equals(s.Style,"None")) s.Validation="Không tìm thấy CTB/STB";
                else if(!string.IsNullOrWhiteSpace(s.Device)&&devices.Contains(s.Device)&&!string.IsNullOrWhiteSpace(s.Media)) {
                    try {
                        if(!mediaByDevice.TryGetValue(s.Device,out var media)) {
                            using(var ps=new PlotSettings(false)) {
                                p.SetPlotConfigurationName(ps,s.Device,s.Media);
                                p.RefreshLists(ps);
                                media=new HashSet<string>(p.GetCanonicalMediaNameList(ps).Cast<string>(),Core.Cmp);
                            }
                            mediaByDevice.Add(s.Device,media);
                        }
                        if(!media.Contains(s.Media))s.Validation="Khổ giấy không có trên PC3";
                    } catch(System.Exception) {s.Validation="Không xác minh được khổ giấy";}
                }
            }
        }
        internal static List<Sheet> Validate(List<Sheet> rows,bool commandContext=false,bool verifyNativeSetup=true) {
            if(rows.Any(s=>s.Missing||s.Legacy))throw new InvalidOperationException("Có Layout mất hoặc chưa xác minh danh tính; đối chiếu trước khi xuất.");
            if(rows.Count==0) throw new InvalidOperationException("Chọn ít nhất một sheet.");
            if(rows.Any(s=>s.Path.IndexOfAny(new[]{'\r','\n'})>=0||s.Name.IndexOfAny(new[]{'\r','\n'})>=0)) throw new InvalidOperationException("Tên sheet không hợp lệ với DSD.");
            var fresh=new Dictionary<string,Sheet>(Core.Cmp);
            foreach(var path in rows.Select(s=>s.Path).Distinct(Core.Cmp)) {
                if(!IsSavedPath(path)) throw new InvalidOperationException("Lưu DWG trước: "+path);
                var open=FindOpen(path);
                if(open!=null && (open!=Active || Convert.ToInt32(A.GetSystemVariable("DBMOD"))!=0)) throw new InvalidOperationException("Lưu DWG hiện tại; đóng các DWG khác đang mở trước khi xuất: "+path);
                foreach(var s in ScanFile(path,false,commandContext)) fresh.Add(s.Key,s);
            }
            foreach(var s in rows) if(!fresh.TryGetValue(s.Key,out var n) || !Core.SameSetup(s,n)) throw new InvalidOperationException("Sheet đã đổi hoặc bị xóa; làm mới danh sách: "+s.Name);
            var selected=rows.Select(s=>fresh[s.Key]).ToList();
            if(!verifyNativeSetup)return selected;
            CheckDevices(selected);
            foreach(var n in selected) if(n.Warning!="Cần xác minh khi in") throw new InvalidOperationException(n.Name+": "+n.Warning);
            if(rows.Select(x=>x.Device).Distinct(Core.Cmp).Count()!=1) throw new InvalidOperationException("Chọn các sheet cùng PDF PC3 để tránh đổi khổ giấy. Có thể dùng Publish gốc cho cấu hình khác nhau.");
            return selected;
        }
        internal static void WriteDsd(List<Sheet> rows,string pdf,string dsd,string log,Dictionary<string,Tuple<string,string>> overrides=null) {
            using(var entries=new DsdEntryCollection()) {
                for(int i=0;i<rows.Count;i++) using(var e=new DsdEntry()) { var s=rows[i];e.DwgName=s.Path;e.Layout=s.Name;e.Title=Core.Title(s,i);e.Nps="";e.NpsSourceDwg="";if(overrides!=null){var setup=overrides[s.Key];e.Nps=setup.Item1;e.NpsSourceDwg=setup.Item2;}entries.Add(e); }
                using(var data=new DsdData()) {data.DestinationName=pdf;data.ProjectPath=Path.GetDirectoryName(pdf)+Path.DirectorySeparatorChar;data.SheetType=SheetType.MultiPdf;data.LogFilePath=log;data.SetDsdEntryCollection(entries);data.WriteDsd(dsd);}
            }
        }
        internal static string[] PdfDevices(){
            var v=PlotSettingsValidator.Current;using(var ps=new PlotSettings(false))v.RefreshLists(ps);
            return v.GetPlotDeviceList().Cast<string>().Where(x=>x.EndsWith(".pc3",StringComparison.OrdinalIgnoreCase)&&x.IndexOf("PDF",StringComparison.OrdinalIgnoreCase)>=0).OrderBy(x=>x,Core.Cmp).ToArray();
        }
        internal static string[] PdfStyles(){
            var v=PlotSettingsValidator.Current;using(var ps=new PlotSettings(false))v.RefreshLists(ps);
            return v.GetPlotStyleSheetList().Cast<string>().Where(x=>x.EndsWith(".ctb",StringComparison.OrdinalIgnoreCase)||x.EndsWith(".stb",StringComparison.OrdinalIgnoreCase)).OrderBy(x=>x,Core.Cmp).ToArray();
        }
        internal static string[] PdfMedia(string device){
            if(string.IsNullOrEmpty(device))return new string[0];
            var current=PlotConfigManager.CurrentConfig;string previous=current==null?null:current.DeviceName;
            if(string.IsNullOrEmpty(previous))throw new InvalidOperationException("Không xác minh được máy in hiện hành.");
            if(Core.Cmp.Equals(previous,device))return current.CanonicalMediaNames.Cast<string>().OrderBy(x=>x,Core.Cmp).ToArray();
            try{
                using(var cfg=PlotConfigManager.SetCurrentConfig(device)){if(cfg==null)throw new InvalidOperationException("Không nạp được PDF PC3.");return cfg.CanonicalMediaNames.Cast<string>().OrderBy(x=>x,Core.Cmp).ToArray();}
            }finally{
                using(var restored=PlotConfigManager.SetCurrentConfig(previous)){if(restored==null||!Core.Cmp.Equals(restored.DeviceName,previous))throw new InvalidOperationException("Không khôi phục được máy in hiện hành.");}
            }
        }
        private static string PreserveSignature(PlotSettings ps){
            // A device/media change may affect paper dimensions/margins, but never silently change the plot region or scale.
            return string.Join("|",new[]{"PlotType","PlotWindowArea","PlotViewName","UseStandardScale","StdScaleType","CustomPrintScale","PlotOrigin","PlotCentered"}
                .Select(n=>{var p=ps.GetType().GetProperty(n);if(p==null)return n+"=unsupported";try{return n+"="+SignatureValue(p.GetValue(ps,null),0);}catch(System.Reflection.TargetInvocationException ex){return n+"=not-applicable:"+ex.InnerException?.GetType().Name;}}));
        }
        private static Dictionary<string,Tuple<string,string>> CreatePdfOverrides(List<Sheet> rows,PdfOptions options,string temp,List<string> owned,Dictionary<string,string> stamps,Dictionary<string,Tuple<double,double>> expectedSizes){
            var result=new Dictionary<string,Tuple<string,string>>(Core.Cmp);
            var allDevices=PdfDevices();var allStyles=PdfStyles();int index=0;
            foreach(var group in rows.GroupBy(s=>s.Path,Core.Cmp)){
                if(SourceStamp(group.Key)!=stamps[group.Key])throw new IOException("DWG đổi trước khi tạo Page Setup: "+group.Key);
                string staged=Path.Combine(temp,"source-"+(++index)+".dwg"),named=Path.Combine(temp,"page-setup-"+index+".dwg");
                File.Copy(group.Key,staged,false);owned.Add(staged);
                if(SourceStamp(staged)!=stamps[group.Key]||SourceStamp(group.Key)!=stamps[group.Key])throw new IOException("Bản sao Page Setup không khớp nguồn.");
                var signatures=new Dictionary<string,string>();
                using(var db=new Database(false,true)){
                    db.ReadDwgFile(staged,FileOpenMode.OpenForReadAndAllShare,false,null);db.CloseInput(true);
                    // Stage only. Never save or modify the user's source DWG.
                    if(!Core.Cmp.Equals(db.FingerprintGuid,group.First().Fingerprint))throw new InvalidOperationException("DWG Page Setup không khớp danh tính.");
                    db.FingerprintGuid=Guid.NewGuid().ToString("D");
                    var prior=HostApplicationServices.WorkingDatabase;
                    try{
                        HostApplicationServices.WorkingDatabase=db;
                        using(var tr=db.TransactionManager.StartTransaction()){
                            var dict=(DBDictionary)tr.GetObject(db.LayoutDictionaryId,OpenMode.ForRead);
                            var setups=(DBDictionary)tr.GetObject(db.PlotSettingsDictionaryId,OpenMode.ForRead);
                            int n=0;
                            foreach(var row in group){
                                var l=(Layout)tr.GetObject(dict.GetAt(row.Name),OpenMode.ForRead);
                                if(!Core.Cmp.Equals(l.Handle.ToString(),row.Handle)||!string.Equals(SetupSignature(l),row.PlotSignature,StringComparison.Ordinal))throw new InvalidOperationException("Page Setup nguồn đổi: "+row.Name);
                                string device=string.IsNullOrEmpty(options.Device)?row.Device:options.Device;
                                string media=string.IsNullOrEmpty(options.Media)?row.Media:options.Media;
                                string style=string.IsNullOrEmpty(options.Style)?row.Style:options.Style;
                                if(!allDevices.Contains(device,Core.Cmp))throw new InvalidOperationException("PDF PC3 không tồn tại: "+device);
                                if(!string.IsNullOrEmpty(style)&&!Core.Cmp.Equals(style,"None")&&(!allStyles.Contains(style,Core.Cmp)||!style.EndsWith(db.PlotStyleMode?".ctb":".stb",StringComparison.OrdinalIgnoreCase)))
                                    throw new InvalidOperationException("CTB/STB không tương thích DWG: "+row.Name+" / "+style);
                                using(var ps=new PlotSettings(false)){
                                    ps.CopyFrom(l);string preserved=PreserveSignature(ps);
                                    var v=PlotSettingsValidator.Current;
                                    if(!Core.Cmp.Equals(device,row.Device)||!Core.Cmp.Equals(media,row.Media)){
                                        v.SetPlotConfigurationName(ps,device,media);v.RefreshLists(ps);
                                        if(!v.GetCanonicalMediaNameList(ps).Cast<string>().Contains(media,Core.Cmp))throw new InvalidOperationException("Khổ giấy không có trên PC3: "+media);
                                        v.SetCanonicalMediaName(ps,media);
                                    }
                                    if(!string.IsNullOrEmpty(options.Style)){v.RefreshLists(ps);v.SetCurrentStyleSheet(ps,style);ps.PlotPlotStyles=true;}
                                    if(options.ObjectColors)ps.PlotPlotStyles=false;
                                    if(!string.IsNullOrEmpty(options.Rotation)){
                                        bool landscape=options.Rotation=="Landscape";var paper=ps.PlotPaperSize;
                                        var rotation=(paper.X>=paper.Y)==landscape?PlotRotation.Degrees000:PlotRotation.Degrees090;
                                        v.SetPlotRotation(ps,rotation);if(ps.PlotRotation!=rotation)throw new InvalidOperationException("Không áp được hướng giấy.");
                                    }
                                    if((options.ObjectColors&&ps.PlotPlotStyles)||(!string.IsNullOrEmpty(options.Style)&&!ps.PlotPlotStyles))throw new InvalidOperationException("Không áp được chế độ bảng nét.");
                                    if(!Core.Cmp.Equals(ps.PlotConfigurationName,device)||!Core.Cmp.Equals(ps.CanonicalMediaName,media)||!Core.Cmp.Equals(ps.CurrentStyleSheet,style)||
                                         preserved!=PreserveSignature(ps))throw new InvalidOperationException("Thiết lập in bị thay đổi ngoài lựa chọn; hủy "+row.Name);
                                    // Validate native plot information without paper/media substitution before adding page setup.
                                    using(var info=new PlotInfo()){info.Layout=l.ObjectId;info.OverrideSettings=ps;using(var validator=new PlotInfoValidator()){validator.MediaMatchingPolicy=MatchingPolicy.MatchDisabled;validator.Validate(info);}}
                                    string name="HNL_PDF_"+Guid.NewGuid().ToString("N").Substring(0,16);
                                    if(setups.Contains(name))throw new InvalidOperationException("Trùng Page Setup.");
                                    ps.PlotSettingsName=name;ps.AddToPlotSettingsDictionary(db);tr.AddNewlyCreatedDBObject(ps,true);
                                    signatures.Add(name,SetupSignature(ps));result.Add(row.Key,Tuple.Create(name,named));expectedSizes.Add(row.Key,Core.ExpectedMediaPoints(ps.CanonicalMediaName,ps.PlotRotation.ToString()));
                                }
                            }
                            tr.Commit();
                        }
                        if(File.Exists(named))throw new IOException("File Page Setup tạm đã tồn tại.");
                        owned.Add(named);db.SaveAs(named,db.OriginalFileVersion);
                    }finally{HostApplicationServices.WorkingDatabase=prior;}
                }
                using(var check=new Database(false,true)){
                    check.ReadDwgFile(named,FileOpenMode.OpenForReadAndAllShare,false,null);check.CloseInput(true);
                    using(var tr=check.TransactionManager.StartOpenCloseTransaction()){
                        var dict=(DBDictionary)tr.GetObject(check.PlotSettingsDictionaryId,OpenMode.ForRead);
                        foreach(var item in signatures){if(!dict.Contains(item.Key)||SetupSignature((PlotSettings)tr.GetObject(dict.GetAt(item.Key),OpenMode.ForRead))!=item.Value)throw new InvalidOperationException("Page Setup tạm không khớp sau mở lại.");}
                        tr.Commit();
                    }
                }
                File.Delete(staged);owned.Remove(staged);
                if(SourceStamp(group.Key)!=stamps[group.Key])throw new IOException("DWG nguồn đổi trong lúc tạo Page Setup.");
            }
            return result;
        }
        internal static string Publish(List<Sheet> rows,string folder,bool split,PdfOptions options,out string[] completed) {
            completed=null;var verifiedFiles=new List<string>();
            options=options??new PdfOptions{Separate=split};split=options.Separate;rows=options.Order(rows);var live=Active;string livePath=DocPath(live);
            if(!Directory.Exists(folder))throw new DirectoryNotFoundException("Thư mục PDF không tồn tại.");
            foreach(var row in rows)options.Stem(row,0);
            var stamps=rows.Select(x=>x.Path).Distinct(Core.Cmp).ToDictionary(p=>p,SourceStamp,Core.Cmp);
            rows=Validate(rows,true,!options.Overrides);
            string device=string.IsNullOrEmpty(options.Device)?rows[0].Device:options.Device;
            if(string.IsNullOrEmpty(options.Device)&&rows.Select(x=>x.Device).Distinct(Core.Cmp).Count()!=1)throw new InvalidOperationException("Chọn cùng PDF PC3 hoặc chọn máy in PDF cho lần xuất này.");
            foreach(var pair in stamps)if(SourceStamp(pair.Key)!=pair.Value)throw new IOException("DWG đổi trong lúc kiểm tra: "+pair.Key);
            if(PlotFactory.ProcessPlotState!=ProcessPlotState.NotPlotting) throw new InvalidOperationException("AutoCAD đang in.");
            var previousConfig=PlotConfigManager.CurrentConfig;string oldDevice=previousConfig==null?null:previousConfig.DeviceName;if(string.IsNullOrEmpty(oldDevice))throw new InvalidOperationException("Không xác minh được máy in hiện hành để khôi phục.");
            string job=Path.Combine(folder,"HNL_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,8));
            if(Directory.Exists(job))throw new IOException("Thư mục job đã tồn tại.");Directory.CreateDirectory(job); var temp=Path.Combine(Path.GetTempPath(),"HNL-PDF-"+Guid.NewGuid().ToString("N"));var owned=new List<string>();Dictionary<string,Tuple<string,string>> overrides=null;var expectedSizes=new Dictionary<string,Tuple<double,double>>(Core.Cmp); var old=A.GetSystemVariable("BACKGROUNDPLOT"); int done=0,verifiedPaper=0,unknownPaper=0;
            try {
                A.SetSystemVariable("BACKGROUNDPLOT",0);
                if(options.Overrides){if(Directory.Exists(temp))throw new IOException("Thư mục Page Setup tạm đã tồn tại.");Directory.CreateDirectory(temp);overrides=CreatePdfOverrides(rows,options,temp,owned,stamps,expectedSizes);}
                using(var cfg=PlotConfigManager.SetCurrentConfig(device)) {
                if(cfg==null) throw new InvalidOperationException("Không nạp được PDF PC3: "+device);
                int count=split?rows.Count:1;
                for(int i=0;i<count;i++) {
                    if(i>0&&options.ConfirmEach&&System.Windows.Forms.MessageBox.Show("Đã kiểm tra "+done+" PDF. Xuất tiếp file "+(i+1)+"/"+count+"?","HNL Tool",System.Windows.Forms.MessageBoxButtons.YesNo,System.Windows.Forms.MessageBoxIcon.Question,System.Windows.Forms.MessageBoxDefaultButton.Button2)!=System.Windows.Forms.DialogResult.Yes)
                        return "Đã dừng theo yêu cầu sau "+done+"/"+count+" PDF đã xác minh số trang: "+job;
                    Active.Editor.WriteMessage("\nHNL Tool | Xuất PDF "+(i+1)+"/"+count);
                    var batch=split?new List<Sheet>{rows[i]}:rows;
                    foreach(var path in batch.Select(x=>x.Path).Distinct(Core.Cmp))if(SourceStamp(path)!=stamps[path])throw new IOException("DWG đã đổi trước khi in: "+path);
                    string stem=options.Stem(rows[i],i); string target=Path.Combine(job,stem+".pdf");
                    string dsd=Path.Combine(job,stem+".dsd"),log=Path.Combine(job,stem+".log");
                    if(target.Length>240||dsd.Length>240||log.Length>240)throw new IOException("Đường dẫn PDF quá dài; chọn thư mục ngắn hơn.");
                    if(File.Exists(target)||File.Exists(dsd)||File.Exists(log)) throw new IOException("File đầu ra đã tồn tại: "+target);
                    WriteDsd(batch,target,dsd,log,overrides);
                    File.WriteAllBytes(dsd,Core.DisableDsdPrompt(File.ReadAllBytes(dsd)));
                    using(var data=new DsdData()) {data.ReadDsd(dsd);A.Publisher.PublishExecute(data,cfg);}
                    var boxes=new List<Tuple<double,double>>();
                    if(!File.Exists(target)||Core.VerifiedPdfPages(target,boxes)!=batch.Count) throw new IOException("PDF không đủ số trang dự kiến: "+target);
                    for(int k=0;k<batch.Count;k++){
                        var row=batch[k];Tuple<double,double> expected;
                        if(!expectedSizes.TryGetValue(row.Key,out expected))expected=Core.ExpectedMediaPoints(row.Media,row.Rotation);
                        if(expected==null)unknownPaper++;
                        else if(!Core.SamePdfSize(boxes[k],expected))throw new IOException("PDF sai hoặc chưa xác minh khổ/hướng giấy trang "+(k+1)+": "+target);
                        else verifiedPaper++;
                    }
                    foreach(var path in batch.Select(x=>x.Path).Distinct(Core.Cmp))if(SourceStamp(path)!=stamps[path])throw new IOException("DWG đã đổi trong khi in: "+path);
                    if(!ReferenceEquals(Active,live)||!Core.Cmp.Equals(DocPath(live),livePath)||(stamps.ContainsKey(livePath)&&Convert.ToInt32(A.GetSystemVariable("DBMOD"))!=0))throw new InvalidOperationException("DWG đang mở đã thay đổi; không báo thành công.");
                    if(!File.Exists(log)||new FileInfo(log).Length==0)throw new IOException("PDF có đủ trang nhưng chưa có log Publish: "+log);
                    verifiedFiles.Add(target);done++;
                }
                }
                completed=verifiedFiles.ToArray();
                return "Đã xác minh cấu trúc xref/số trang "+done+" PDF; khổ/hướng giấy "+verifiedPaper+" trang, chưa xác minh "+unknownPaper+" trang; cần đối chiếu nội dung/log: "+job;
            } catch(System.Exception ex) {throw new InvalidOperationException("Đã có "+done+" PDF; job chưa hoàn tất: "+job+" | "+ex.Message,ex);}
            finally { try {foreach(var item in owned)try{if(File.Exists(item))File.Delete(item);}catch(IOException){}catch(UnauthorizedAccessException){}try{if(Directory.Exists(temp))Directory.Delete(temp,false);}catch(IOException){if(Active!=null)Active.Editor.WriteMessage("\nThư mục Page Setup tạm chưa dọn hết: "+temp);}catch(UnauthorizedAccessException){if(Active!=null)Active.Editor.WriteMessage("\nKhông dọn được Page Setup tạm: "+temp);} }finally{ try { if(!Core.Cmp.Equals(PlotConfigManager.CurrentConfig.DeviceName,oldDevice))using(var restored=PlotConfigManager.SetCurrentConfig(oldDevice)){if(restored==null||!Core.Cmp.Equals(restored.DeviceName,oldDevice))throw new InvalidOperationException("Không khôi phục được máy in hiện hành.");} }finally{ A.SetSystemVariable("BACKGROUNDPLOT",old); } } }
        }
    }
}
