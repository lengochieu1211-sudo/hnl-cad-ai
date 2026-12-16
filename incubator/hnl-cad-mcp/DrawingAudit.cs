using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Drawing;
using Font = System.Drawing.Font;
using FlowDirection = System.Windows.Forms.FlowDirection;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
namespace Hnl.CadMcp {
 // Inventory active database only. No file opens, writes, network calls or modifications.
 internal static class DrawingAudit {
  const int ReportLimit=2000000;
  sealed class Report {
   readonly StringBuilder text=new StringBuilder();
   public int Omitted;
   public void Add(string s){if(text.Length+s.Length+2<=ReportLimit)text.AppendLine(s);else Omitted++;}
   public void Merge(Report other){foreach(string line in other.text.ToString().Split(new[]{"\r\n","\n"},StringSplitOptions.None))Add(line);Omitted+=other.Omitted;}
   public override string ToString(){return text.ToString()+(Omitted>0?"\r\nCẢNH BÁO: Báo cáo vượt giới hạn, bỏ "+Omitted+" dòng. Không phải danh sách đầy đủ.\r\n":"");}
  }
  static string F(double x){return x.ToString("G10",CultureInfo.InvariantCulture);}
  static string Clean(string s){return (s??"").Replace("\r"," ").Replace("\n"," ");}
  // Advisory rule only; standard, anonymous and xref names are exempt.
  static bool NameReview(string name){return !String.IsNullOrEmpty(name)&&!name.StartsWith("*")&&!name.Contains("|")&&!Regex.IsMatch(name,@"^[\p{L}\p{N}_-]+$");}
  static string NameNote(string name){return NameReview(name)?" [Rà tên: ký tự ngoài chữ/số/_/-]":"";}
  static bool Unit(double x){return Math.Abs(x-1)<=1e-8;}
  static void Increment(Dictionary<string,int> counts,string key){int n;counts.TryGetValue(key,out n);counts[key]=n+1;}
  static int Count(Dictionary<string,int> counts,string key){int n;return counts.TryGetValue(key,out n)?n:0;}
  // Direct internal ModelSpace INSERT records grouped by effective name.
  internal static string CountModelBlocks(Document doc,bool selected,BlockNameQuery filter=null){
   const int scanLimit=250000,groupLimit=2000,displayLimit=10000;
   var counts=new SortedDictionary<string,int>(StringComparer.OrdinalIgnoreCase);
   int scanned=0,total=0,dynamicCount=0,xrefCount=0,arrays=0,skipped=0,failed=0;
   using(doc.LockDocument())
   using(var tr=doc.Database.TransactionManager.StartOpenCloseTransaction()){
    var bt=(BlockTable)tr.GetObject(doc.Database.BlockTableId,OpenMode.ForRead);
    var modelId=bt[BlockTableRecord.ModelSpace];
    var ms=(BlockTableRecord)tr.GetObject(modelId,OpenMode.ForRead);
    System.Collections.IEnumerable ids=ms;
    if(selected){
     if(!doc.Database.TileMode)throw new System.Exception("Chuyển sang Model để thống kê vùng chọn.");
     var picked=doc.Editor.SelectImplied();
     if(picked.Status!=Autodesk.AutoCAD.EditorInput.PromptStatus.OK||picked.Value==null||picked.Value.Count==0)throw new System.Exception("Chọn đối tượng trước trong Model (PICKFIRST=1), rồi nhập lại lệnh.");
     ids=picked.Value.GetObjectIds();
    }
    foreach(ObjectId id in ids){
     if(++scanned>scanLimit)throw new System.Exception("Vượt giới hạn 250.000 đối tượng. Chọn vùng nhỏ hơn; chưa có kết quả đầy đủ.");
     try{
      var ent=tr.GetObject(id,OpenMode.ForRead) as Entity;
      if(ent==null||ent.OwnerId!=modelId){skipped++;continue;}
      var br=ent as BlockReference;if(br==null)continue;
      var def=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);
      if(def.IsFromExternalReference||def.IsFromOverlayReference||def.IsDependent){xrefCount++;continue;}
      string actual=def.Name;total++;if(filter!=null&&!filter.Matches(actual))continue;string name=Clean(actual);int count;counts.TryGetValue(name,out count);counts[name]=count+1;
      if(br.IsDynamicBlock)dynamicCount++;
      if(br is MInsertBlock)arrays++;
     }catch(System.Exception){failed++;}
     if(counts.Count>groupLimit)throw new System.Exception("Vượt 2.000 tên block. Chọn vùng nhỏ hơn; chưa có kết quả đầy đủ.");
    }
   }
   var sb=new StringBuilder();
   sb.AppendLine("THỐNG KÊ BLOCK • CỤC BỘ, CHỈ ĐỌC");
   sb.AppendLine("Phạm vi: "+(selected?"vùng chọn Model":"toàn bộ Model")+" | đã duyệt: "+scanned);
   int matched=0;foreach(var row in counts)matched+=row.Value;
   sb.AppendLine("INSERT nội bộ trực tiếp đã đọc: "+total);
   if(filter!=null){
    sb.AppendLine("Bộ lọc: "+Clean(filter.Term)+(filter.Candidates?" (ứng viên theo tên, không nhận dạng hình học)":" (tên block)"));
    sb.AppendLine("Tổng khớp tên: "+matched+" | tên khớp: "+counts.Count+" | Dynamic khớp: "+dynamicCount);
    if(matched==0)sb.AppendLine("Không có tên block khớp bộ lọc. Không có nghĩa là không có nắp/cửa thăm trần. Thử thống kê tất cả block hoặc nhập tên chính xác.");
    if(filter.Candidates)sb.AppendLine("Đối chiếu các tên bên dưới; block đặt tên khác, tên mã hóa hoặc hình vẽ rời có thể không được nhận diện.");
   }else sb.AppendLine("Tên block: "+counts.Count+" | Dynamic: "+dynamicCount);
   sb.AppendLine("Xref bỏ qua: "+xrefCount+" | ngoài phạm vi: "+skipped+" | lỗi đọc: "+failed+" | MINSERT"+(filter!=null?" khớp":"")+": "+arrays);
   if(failed>0)sb.AppendLine("CẢNH BÁO: kết quả không đầy đủ do lỗi đọc.");
   sb.AppendLine("Tên Dynamic Block dùng tên gốc. Không nhân block lồng hoặc số hàng/cột MINSERT; không đọc Layout, ATT hay Xref.");
   int shown=0;
   foreach(var row in counts){
    string line=row.Key+" : "+row.Value;
    if(sb.Length+line.Length+2>displayLimit)break;
    sb.AppendLine(line);shown++;
   }
   if(shown<counts.Count)sb.AppendLine("Chỉ hiển thị "+shown+"/"+counts.Count+" tên do giới hạn chat. Dùng Audit DWG để xem báo cáo rộng hơn.");
   sb.AppendLine("Không sửa DWG; không gửi dữ liệu tới AI.");
   return sb.ToString();
  }
  // R35 read tools operate on direct ModelSpace only. Scope 3/4=type,
  // 5/6=layer, 7=closed area, 8=finite curve length. No cloud or DWG write.
  // Common metric contract with bridge.ps1; zero means unknown/unsupported.
  internal static double MetricLengthScale(int units){
   switch(units){case 1:return 0.0254;case 2:return 0.3048;case 4:return 0.001;case 5:return 0.01;case 6:return 1.0;case 7:return 1000.0;default:return 0;}
  }
  internal static string ReadModelSummary(Document doc,int scope,bool selected,string exactLayer=null,bool hatchOnly=false){
   if(scope<3||scope>8)throw new System.ArgumentOutOfRangeException("scope");
   bool area=scope==7,length=scope==8,byLayer=scope==5||scope==6;
   if(exactLayer!=null&&(scope!=7&&scope!=8||hatchOnly&&scope!=7))throw new System.ArgumentException("Phạm vi đo layer không hợp lệ.");
   selected=exactLayer==null&&(selected||LocalBlockQuery.IsSelected(scope));
   var watch=System.Diagnostics.Stopwatch.StartNew();
   var stats=new LocalReadStats();int scanned=0,failed=0,unsupported=0,excluded=0,matched=0,otherType=0;
   var db=doc.Database;
   using(doc.LockDocument())
   using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
    var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
    var modelId=bt[BlockTableRecord.ModelSpace];
    var ms=(BlockTableRecord)tr.GetObject(modelId,OpenMode.ForRead);
    if(exactLayer!=null){var lt=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);if(!lt.Has(exactLayer))throw new System.Exception("Không tìm thấy layer chính xác: "+Clean(exactLayer)+". Kiểm tra tên layer trong bản vẽ.");}
    System.Collections.IEnumerable ids=ms;
    if(selected){
     if(!db.TileMode)throw new System.Exception("Chuyển sang Model để đọc vùng chọn.");
     var picked=doc.Editor.SelectImplied();
     if(picked.Status!=Autodesk.AutoCAD.EditorInput.PromptStatus.OK||picked.Value==null||picked.Value.Count==0)throw new System.Exception("Chọn đối tượng trong Model trước (PICKFIRST=1).");
     ids=picked.Value.GetObjectIds();
    }
    foreach(ObjectId id in ids){
     if(++scanned>250000)throw new System.Exception("Vượt 250.000 đối tượng; chọn vùng nhỏ hơn. Chưa có kết quả đầy đủ.");
     string name;double value=0;
     try{
      var ent=tr.GetObject(id,OpenMode.ForRead) as Entity;
      if(ent==null||ent.OwnerId!=modelId){excluded++;continue;}
      if(exactLayer!=null&&!LayerMeasureQuery.Matches(ent.Layer,exactLayer))continue;
      matched++;
      if(hatchOnly&&!(ent is Hatch)){otherType++;continue;}
      name=byLayer?Clean(ent.Layer):ent.GetType().Name;
      if(area){
       var hatch=ent as Hatch;var region=ent as Autodesk.AutoCAD.DatabaseServices.Region;var curve=ent as Curve;
       if(hatch!=null)value=hatch.Area;
       else if(region!=null)value=region.Area;
       else if(curve!=null&&(ent is Circle||ent is Polyline||ent is Polyline2d||ent is Ellipse||ent is Spline)&&curve.Closed)value=curve.Area;
       else{unsupported++;continue;}
      }else if(length){
       var curve=ent as Curve;
       if(curve==null||!(ent is Line||ent is Arc||ent is Circle||ent is Polyline||ent is Polyline2d||ent is Polyline3d||ent is Ellipse||ent is Spline)){unsupported++;continue;}
       value=Math.Abs(curve.GetDistanceAtParameter(curve.EndParam)-curve.GetDistanceAtParameter(curve.StartParam));
      }
     }catch(System.Exception){failed++;continue;}
     // A group-budget failure is not swallowed as a read error.
     if(!stats.Add(name,value))failed++;
    }
   }
   watch.Stop();
   var sb=new StringBuilder();sb.AppendLine("HNL • "+(area?(exactLayer==null?"DIỆN TÍCH VÙNG CHỌN":"DIỆN TÍCH THEO LAYER"):length?(exactLayer==null?"CHIỀU DÀI VÙNG CHỌN":"CHIỀU DÀI THEO LAYER"):byLayer?"THỐNG KÊ THEO LAYER":"THỐNG KÊ LOẠI ĐỐI TƯỢNG")+" • CỤC BỘ");
   sb.AppendLine("Phạm vi: "+(selected?"vùng chọn Model":"toàn bộ Model")+" | INSUNITS: "+db.Insunits);
   if(area||length)sb.AppendLine("Quy đổi theo INSUNITS khai báo, chưa xác nhận tỷ lệ kích thước vật lý.");
   if(exactLayer!=null)sb.AppendLine("Layer: "+Clean(exactLayer)+" | đối tượng khớp: "+matched+(hatchOnly?" | chỉ Hatch; bỏ loại khác: "+otherType:""));
   sb.AppendLine("Đã duyệt: "+scanned+" | tính được: "+stats.Count+" | không hỗ trợ: "+unsupported+" | ngoài phạm vi: "+excluded+" | lỗi đọc: "+failed);
   sb.AppendLine("Thời gian đọc: "+watch.ElapsedMilliseconds+" ms | không gọi AI (0 token).");
   if(failed>0||unsupported>0||excluded>0)sb.AppendLine("CẢNH BÁO: kết quả chỉ bao gồm đối tượng đọc/tính được.");
   if(area)sb.AppendLine("Cộng diện tích CAD báo theo từng loại; không phải diện tích hợp nhất/net. Hatch và biên, hoặc các hình chồng nhau, có thể đếm trùng. Không kiểm định biên tự cắt.");
   else if(length)sb.AppendLine("Chiều dài thực của đường cong hữu hạn; cộng từng đối tượng, không loại đường trùng. Không đo qua block.");
   else sb.AppendLine("Đếm entity trực tiếp, gồm cả INSERT/Xref reference nếu có; không mở block lồng, Layout hoặc file Xref. Layer được thống kê theo entity thực có.");
   double scale=MetricLengthScale((int)db.Insunits);if(area)scale*=scale;
   if(exactLayer!=null){double total=0;foreach(var kv in stats.Rows)total+=kv.Value.Sum;if(Double.IsInfinity(total)||Double.IsNaN(total))throw new System.Exception("Tổng đo vượt giới hạn.");
    sb.AppendLine("TỔNG "+(area?"DIỆN TÍCH":"CHIỀU DÀI")+": "+F(total)+(area?" đv²":" đv")+(scale>0?" ("+F(total*scale)+(area?" m²)":" m)"):" | chưa quy đổi: INSUNITS không thuộc hệ được hỗ trợ"));
    if(stats.Count==0)sb.AppendLine("Không có đối tượng phù hợp tính được; không suy diễn diện tích thực tế.");}
   int shown=0;
   foreach(var kv in stats.Rows){
    string line=kv.Key+" : "+kv.Value.Count;
    if(area||length){
     line+=" | "+F(kv.Value.Sum)+(area?" đv²":" đv");
     if(scale>0)line+=" ("+F(kv.Value.Sum*scale)+(area?" m²)":" m)");
    }
    if(sb.Length+line.Length+2>10000)break;
    sb.AppendLine(line);shown++;
   }
   if(shown<stats.Groups)sb.AppendLine("Chỉ hiển thị "+shown+"/"+stats.Groups+" nhóm; chọn phạm vi nhỏ hơn.");
   sb.AppendLine("Không sửa DWG; không gửi dữ liệu tới AI.");
   return sb.ToString();
  }
  // BEGIN HNL_AUDIT_SCAN_BUDGET
  internal sealed class AuditScanBudget {
   internal const int EntityLimit=250000,RecordLimit=20000;
   readonly int entityLimit,recordLimit;
   internal int EntityVisits {get;private set;}
   internal int RecordVisits {get;private set;}
   internal AuditScanBudget(int entities=EntityLimit,int records=RecordLimit){
    if(entities<=0||entities>EntityLimit||records<=0||records>RecordLimit)throw new ArgumentOutOfRangeException("Audit scan limits");
    entityLimit=entities;recordLimit=records;
   }
   internal void VisitEntity(){
    if(EntityVisits>=entityLimit)throw new InvalidOperationException("Audit DWG vượt giới hạn duyệt entity. Chưa có báo cáo đầy đủ; dùng thống kê vùng chọn hoặc bản vẽ nhỏ hơn.");
    EntityVisits++;
   }
   internal void VisitRecord(){
    if(RecordVisits>=recordLimit)throw new InvalidOperationException("Audit DWG vượt giới hạn duyệt bảng/định nghĩa. Chưa có báo cáo đầy đủ.");
    RecordVisits++;
   }
   internal static bool ValidArea(double value){return !Double.IsNaN(value)&&!Double.IsInfinity(value)&&value>=0;}
   internal static string Coverage(int failed,int hatchAreaFailed){
    if(failed<0||hatchAreaFailed<0)throw new ArgumentOutOfRangeException("Audit coverage");
    return failed==0&&hatchAreaFailed==0?"Không ghi nhận lỗi đọc trong các mục đã duyệt.":"CẢNH BÁO: dữ liệu đọc chưa đầy đủ; lỗi đối tượng: "+failed+" | Hatch không đọc được diện tích: "+hatchAreaFailed+". Không dùng số liệu thiếu làm khối lượng nghiệm thu.";
   }
  }
  // END HNL_AUDIT_SCAN_BUDGET
  internal static string Inspect(Document doc){
   var db=doc.Database;var report=new Report();var warnings=new Report();var hatches=new Report();var inserts=new Report();var views=new Report();
   var modelCounts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);var otherCounts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);var blockCounts=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
   int objects=0,modelObjects=0,hatchCount=0,refCount=0,viewportCount=0,skippedXrefs=0,failed=0,hatchAreaFailed=0;
   var budget=new AuditScanBudget();
   report.Add("HNL • AUDIT BẢN VẼ (CHỈ ĐỌC)");report.Add("DWG: "+Clean(Path.GetFileName(doc.Name))+" | INSUNITS: "+db.Insunits+" | LTSCALE: "+F(db.Ltscale));
   report.Add("Phạm vi: Model, Layout và định nghĩa block nội bộ; không mở file Xref. Không tự sửa hoặc gửi dữ liệu lên AI.");
   report.Add("Tiêu chí tên tham khảo: chữ/số/_/-; tên có ký tự khác cần rà soát. Không áp đặt quy tắc dự án khi chưa có mẫu chuẩn.");
   report.Add("Tỷ lệ 1:1: không thể kết luận kích thước thực chỉ từ tọa độ. Block scale khác 1, DIMLFAC khác 1 và viewport được liệt kê để đối chiếu, không mặc định là lỗi.");
   report.Add("Giới hạn duyệt: "+AuditScanBudget.EntityLimit+" lượt entity và "+AuditScanBudget.RecordLimit+" lượt bản ghi bảng/định nghĩa. Vượt giới hạn sẽ dừng, không xuất báo cáo thiếu.");
   using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
    var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);ObjectId modelId=bt[BlockTableRecord.ModelSpace];
    foreach(ObjectId bid in bt){
     budget.VisitRecord();
     var b=(BlockTableRecord)tr.GetObject(bid,OpenMode.ForRead);if(b.IsFromExternalReference||b.IsFromOverlayReference||b.IsDependent){skippedXrefs++;continue;}
     bool isModel=bid==modelId;string scope=isModel?"Model":b.IsLayout?"Layout "+Clean(b.Name):"Định nghĩa "+Clean(b.Name);
     foreach(ObjectId eid in b){
      budget.VisitEntity();
      try{
       var e=tr.GetObject(eid,OpenMode.ForRead) as Entity;if(e==null)continue;
       objects++;if(isModel)modelObjects++;Increment(isModel?modelCounts:otherCounts,e.Layer);
       string at=scope+" | H="+e.Handle+" | "+Clean(e.Layer);
       if(!Unit(e.LinetypeScale))warnings.Add("LTSCALE riêng "+F(e.LinetypeScale)+" | "+at);
       var br=e as BlockReference;if(br!=null){
        refCount++;var definition=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);
        string name=Clean(definition.Name);Increment(blockCounts,name);var s=br.ScaleFactors;
        inserts.Add(name+" | "+at+" | XYZ="+F(s.X)+","+F(s.Y)+","+F(s.Z)+" | ATT="+br.AttributeCollection.Count+(br.IsDynamicBlock?" | Dynamic":""));
        if(!Unit(s.X)||!Unit(s.Y)||!Unit(s.Z))warnings.Add("Block scale khác 1: "+name+" | "+at+" | XYZ="+F(s.X)+","+F(s.Y)+","+F(s.Z));
        if(Math.Abs(Math.Abs(s.X)-Math.Abs(s.Y))>1e-8||Math.Abs(Math.Abs(s.Y)-Math.Abs(s.Z))>1e-8)warnings.Add("Block scale không đều: "+name+" | "+at);
       }
       var hatch=e as Hatch;if(hatch!=null){hatchCount++;string area;try{double value=hatch.Area;if(!AuditScanBudget.ValidArea(value))throw new InvalidOperationException("Invalid Hatch area");area=F(value);}catch(System.Exception){hatchAreaFailed++;area="không đọc được";}hatches.Add(Clean(hatch.PatternName)+" | "+at+" | scale="+F(hatch.PatternScale)+" | góc (độ)="+F(hatch.PatternAngle*180/Math.PI)+" | diện tích="+area);}
       var dim=e as Dimension;if(dim!=null&& !Unit(dim.Dimlfac))warnings.Add("DIMLFAC="+F(dim.Dimlfac)+" | "+at);
       var vp=e as Viewport;if(vp!=null&&vp.Number!=1){viewportCount++;views.Add(at+" | CustomScale="+F(vp.CustomScale)+" | khóa="+vp.Locked);}
      }catch(System.Exception){failed++;warnings.Add("Không đọc được đối tượng handle "+eid.Handle+" | "+scope);}
     }
    }
    report.Add("\r\nĐối tượng trực tiếp Model: "+modelObjects+" | tổng bản ghi entity nội bộ: "+objects+" | BTR ngoài/phụ thuộc bỏ qua: "+skippedXrefs+" | lỗi đọc: "+failed);
    report.Add(AuditScanBudget.Coverage(failed,hatchAreaFailed));
    report.Add("Số lượng trong định nghĩa block không nhân với số lần chèn; Model là đối tượng cấp trực tiếp.");
    report.Add("\r\nLAYER | ACI | LINETYPE | LINEWEIGHT | MODEL | KHÁC");
    var layers=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
    foreach(ObjectId id in layers){budget.VisitRecord();var l=(LayerTableRecord)tr.GetObject(id,OpenMode.ForRead);var lt=(LinetypeTableRecord)tr.GetObject(l.LinetypeObjectId,OpenMode.ForRead);report.Add(Clean(l.Name)+" | "+l.Color.ColorMethod+":"+l.Color.ColorIndex+" | "+Clean(lt.Name)+" | "+l.LineWeight+" | "+Count(modelCounts,l.Name)+" | "+Count(otherCounts,l.Name)+(l.IsLocked?" | khóa":"")+(l.IsOff?" | tắt":"")+(l.IsFrozen?" | đóng băng":"")+NameNote(l.Name));}
    report.Add("\r\nBLOCK DEFINITIONS | INSERT (trực tiếp trong phạm vi)");
    foreach(ObjectId id in bt){budget.VisitRecord();var b=(BlockTableRecord)tr.GetObject(id,OpenMode.ForRead);if(b.IsLayout)continue;report.Add(Clean(b.Name)+" | "+Count(blockCounts,b.Name)+(b.IsDynamicBlock?" | Dynamic":"")+(b.IsAnonymous?" | Ẩn danh":"")+(b.IsFromExternalReference||b.IsFromOverlayReference||b.IsDependent?" | Xref/phụ thuộc":"")+NameNote(b.Name));}
    report.Add("\r\nDIM STYLE | DIMTXT | DIMASZ | DIMSCALE | DIMLFAC");var dims=(DimStyleTable)tr.GetObject(db.DimStyleTableId,OpenMode.ForRead);
    foreach(ObjectId id in dims){budget.VisitRecord();var d=(DimStyleTableRecord)tr.GetObject(id,OpenMode.ForRead);report.Add(Clean(d.Name)+" | "+F(d.Dimtxt)+" | "+F(d.Dimasz)+" | "+F(d.Dimscale)+" | "+F(d.Dimlfac)+NameNote(d.Name));if(!Unit(d.Dimlfac))warnings.Add("DIM Style "+Clean(d.Name)+" | DIMLFAC="+F(d.Dimlfac));}
    report.Add("\r\nTEXT STYLE | FONT | HEIGHT | WIDTH");var texts=(TextStyleTable)tr.GetObject(db.TextStyleTableId,OpenMode.ForRead);
    foreach(ObjectId id in texts){budget.VisitRecord();var t=(TextStyleTableRecord)tr.GetObject(id,OpenMode.ForRead);report.Add(Clean(t.Name)+" | "+Clean(t.FileName)+" | "+F(t.TextSize)+" | "+F(t.XScale)+NameNote(t.Name));}
    report.Add("\r\nLINETYPE");var types=(LinetypeTable)tr.GetObject(db.LinetypeTableId,OpenMode.ForRead);
    foreach(ObjectId id in types){budget.VisitRecord();var l=(LinetypeTableRecord)tr.GetObject(id,OpenMode.ForRead);report.Add(Clean(l.Name)+" | độ dài pattern="+F(l.PatternLength)+NameNote(l.Name));}
   }
   report.Add("Lượt duyệt entity: "+budget.EntityVisits+" | lượt duyệt bảng/định nghĩa: "+budget.RecordVisits);
   report.Add("\r\nBLOCK INSERT ("+refCount+")");report.Merge(inserts);report.Add("\r\nHATCH ("+hatchCount+")");report.Merge(hatches);report.Add("\r\nVIEWPORT ("+viewportCount+")");report.Merge(views);report.Add("\r\nCẢNH BÁO / RÀ SOÁT");report.Merge(warnings);return report.ToString();
  }
  internal static void Show(Document doc){
   string result=Inspect(doc);
   using(var form=new Form{Text="Audit DWG • HNL",ClientSize=new Size(820,600),MinimumSize=new Size(420,300),BackColor=Color.FromArgb(27,31,35),ForeColor=Color.Gainsboro,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false}){
    var box=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,BackColor=Color.FromArgb(30,35,40),ForeColor=Color.Gainsboro,Font=new Font("Consolas",10),Text=result};
    var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=40,FlowDirection=FlowDirection.RightToLeft};var close=new ContrastButton(true){Text="Đóng",Width=100,Height=32};var save=new ContrastButton(false){Text="Lưu TXT",Width=100,Height=32};
    close.Click+=(s,e)=>form.Close();save.Click+=(s,e)=>{using(var picker=new SaveFileDialog{Filter="Báo cáo TXT (*.txt)|*.txt",FileName="HNL-DWG-Audit.txt",OverwritePrompt=true}){if(picker.ShowDialog(form)==DialogResult.OK){try{File.WriteAllText(picker.FileName,result,new UTF8Encoding(true));}catch(System.Exception){MessageBox.Show(form,"Không lưu được báo cáo.");}}}};
    bottom.Controls.Add(close);bottom.Controls.Add(save);form.Controls.Add(box);form.Controls.Add(bottom);AcApp.ShowModalDialog(form);
   }
  }
 }
}
