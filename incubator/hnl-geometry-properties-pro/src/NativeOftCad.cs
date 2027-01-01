using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP {
    internal static class NativeOftCad {
        sealed class Plan {public ObjectId Id;public string Code;public ulong[] Tokens;}
        static ulong Token(ObjectId id){return unchecked((ulong)id.OldIdPtr.ToInt64());}
        static ObjectId Handle(Database db,string h){ulong n;if(!ulong.TryParse(h,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n)||n==0||n>long.MaxValue)throw new InvalidOperationException("DXF handle không hợp lệ.");var id=db.GetObjectId(false,new Handle((long)n),0);if(id.IsNull||!id.IsValid||id.IsErased||!string.Equals(id.Handle.ToString(),h,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Không xác minh được handle "+h);return id;}
        static string Code(Field field){return field.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);}
        static bool SameSet(IEnumerable<ulong> a,IEnumerable<ulong> b){return new HashSet<ulong>(a).SetEquals(b);}
        static List<Plan> Prepare(Database db,DxfFieldGraph graph,ObjectId original){
            var list=new List<Plan>();ulong token=Token(original);var direct=graph.TopRootsForReference(original.Handle.ToString());
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var e=tr.GetObject(original,OpenMode.ForRead,false) as Curve;if(e==null||e.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Chỉ offset Curve trong không gian hiện tại.");
                if(!e.ExtensionDictionary.IsNull)throw new InvalidOperationException("Nguồn có dữ liệu mở rộng; C# TEST chưa xác minh bảo toàn.");
                using(var x=e.XData){if(x!=null)throw new InvalidOperationException("Nguồn có XData; chưa xác minh bảo toàn.");}
                foreach(ObjectId r in e.GetPersistentReactorIds()){var rec=graph.Get(r.Handle.ToString());if(rec==null||!rec.IsField)throw new InvalidOperationException("Nguồn có liên kết phụ thuộc khác Field; không xóa.");}
                foreach(var r in direct){
                    var evidence=graph.Walk(r.Handle);if(evidence.Missing!=0||!evidence.Native||evidence.Fields.Any(h=>{var n=graph.Get(h);return n==null||n.DeclaredChildren.GetValueOrDefault()!=n.Children.Count||n.DeclaredReferences.GetValueOrDefault()!=n.References.Count;}))throw new InvalidOperationException("Field thiếu con trỏ hoặc cấu trúc con không đầy đủ.");
                    ObjectId id=Handle(db,r.Handle);var field=tr.GetObject(id,OpenMode.ForRead,false) as Field;if(field==null)throw new InvalidOperationException("Đích không phải Field.");
                    string code=Code(field);var tokens=NativeFields.ObjectTokens(code);var actual=evidence.References.Select(h=>Token(Handle(db,h))).Distinct().ToArray();
                    if(r.Children.Count>0&&!NativeFields.IsSingleExpression(code))throw new InvalidOperationException("Field văn bản ghép chưa xác minh tái lập native.");if(!tokens.Contains(token)||!SameSet(tokens,actual))throw new InvalidOperationException("Không đối chiếu được mã Field với con trỏ DXF.");
                    list.Add(new Plan{Id=id,Code=code,Tokens=tokens});
                }tr.Commit();
            }return list;
        }
        static Curve Offset(Curve source,double distance,Point3d side,bool through){
            var candidates=new List<Curve>();try{
                foreach(double d in new[]{distance,-distance}){
                    DBObjectCollection result=null;
                    try{result=source.GetOffsetCurves(d);}catch(Autodesk.AutoCAD.Runtime.Exception){continue;}
                    if(result==null)continue;
                    if(result.Count>1){foreach(DBObject ob in result)ob.Dispose();throw new InvalidOperationException("Offset tạo nhiều nhánh; không thể chọn tự động an toàn.");}
                    foreach(DBObject ob in result){var curve=ob as Curve;if(curve==null){ob.Dispose();throw new InvalidOperationException("Kết quả offset không phải Curve.");}candidates.Add(curve);}
                }
                if(candidates.Count==0)throw new InvalidOperationException("Offset không tạo được hình học.");
                var ordered=candidates.Select(c=>Tuple.Create(c,c.GetClosestPointTo(side,false).DistanceTo(side))).OrderBy(x=>x.Item2).ToArray();
                double tol=Math.Max(1e-7,distance*1e-7);
                if(ordered.Length>1&&Math.Abs(ordered[0].Item2-ordered[1].Item2)<=tol)throw new InvalidOperationException("Hướng offset mơ hồ.");
                if(through&&ordered[0].Item2>tol)throw new InvalidOperationException("Không đi qua điểm đã chọn; dùng lệnh gốc.");
                var chosen=ordered[0].Item1;candidates.Remove(chosen);return chosen;
            }finally{foreach(var c in candidates)c.Dispose();}
        }
        internal static void Run(Document doc){
            var db=doc.Database;var ed=doc.Editor;int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException("Cần UNDO đầy đủ.");
            double previous=Convert.ToDouble(CadApp.GetSystemVariable("OFFSETDIST"),CultureInfo.InvariantCulture);var d=new PromptDistanceOptions("\nKhoảng cách offset [Through] <"+(previous<0?"Through":previous.ToString(CultureInfo.InvariantCulture))+">: "){AllowNone=true,AllowNegative=false,AllowZero=false};d.Keywords.Add("Through");var dr=ed.GetDistance(d);
            if(dr.Status!=PromptStatus.OK&&dr.Status!=PromptStatus.None&&dr.Status!=PromptStatus.Keyword)return;bool through=dr.Status==PromptStatus.Keyword||dr.Status==PromptStatus.None&&previous<0;double distance=dr.Status==PromptStatus.OK?dr.Value:previous;
            while(true){var opt=new PromptEntityOptions("\nChọn Curve cần offset <Enter thoát>: "){AllowNone=true};var pick=ed.GetEntity(opt);if(pick.Status!=PromptStatus.OK)return;var side=ed.GetPoint(through?"\nChọn điểm đi qua: ":"\nChọn phía offset: ");if(side.Status!=PromptStatus.OK)continue;Point3d sideWcs=side.Value.TransformBy(ed.CurrentUserCoordinateSystem);try{OffsetOne(doc,pick.ObjectId,sideWcs,through,distance);}catch(System.Exception ex){ed.WriteMessage("\nOFT: "+ex.Message);}}
        }
        static void OffsetOne(Document doc,ObjectId sourceId,Point3d side,bool through,double distance){var db=doc.Database;var ed=doc.Editor;
            if(System.Windows.MessageBox.Show("OFT C# TEST cần kiểm tra bản sao DXF tạm tại máy, không gửi mạng và xóa sau khi đọc. Tiếp tục kiểm tra?","HGP",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            var graph=NativeDxfSnapshot.Read(doc);var sourceRecord=graph.Get(sourceId.Handle.ToString());if(sourceRecord==null)throw new InvalidOperationException("Nguồn không hiện diện trong DXF tạm.");
            var plan=Prepare(db,graph,sourceId);
            if(System.Windows.MessageBox.Show("Thay Curve gốc bằng offset và cập nhật "+plan.Count+" Field đã đối chiếu. Thao tác C# TEST, nên dùng bản sao DWG. Tiếp tục?","OFT C# TEST",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Warning,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
            var fresh=Prepare(db,NativeDxfSnapshot.Read(doc),sourceId);if(plan.Count!=fresh.Count||!plan.OrderBy(p=>p.Id.Handle.ToString()).Zip(fresh.OrderBy(p=>p.Id.Handle.ToString()),(a,b)=>a.Id==b.Id&&a.Code==b.Code&&SameSet(a.Tokens,b.Tokens)).All(x=>x))throw new InvalidOperationException("Nguồn Field đã đổi; chạy lại.");
            ulong oldToken=Token(sourceId);
            using(var tr=db.TransactionManager.StartTransaction()){
                var source=(Curve)tr.GetObject(sourceId,OpenMode.ForWrite);if(through)distance=source.GetClosestPointTo(side,false).DistanceTo(side);if(distance<=0||double.IsNaN(distance)||double.IsInfinity(distance))throw new InvalidOperationException("Khoảng cách không hợp lệ.");
                using(var candidate=Offset(source,distance,side,through)){
                    var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);candidate.SetPropertiesFrom(source);space.AppendEntity(candidate);tr.AddNewlyCreatedDBObject(candidate,true);ulong newToken=Token(candidate.ObjectId);
                    foreach(var item in plan){var field=(Field)tr.GetObject(item.Id,OpenMode.ForWrite);if(Code(field)!=item.Code)throw new InvalidOperationException("Field đã thay đổi từ lúc kiểm tra.");
                        string replacement=NativeFields.ReplaceObjectToken(item.Code,oldToken,newToken);if(replacement==item.Code)throw new InvalidOperationException("Không có tham chiếu cần sửa.");
                        field.SetFieldCode(replacement);field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success||!SameSet(NativeFields.ObjectTokens(Code(field)),item.Tokens.Select(x=>x==oldToken?newToken:x))||Code(field)!=replacement)throw new InvalidOperationException("Không chứng minh Field mới tương đương; đã hủy toàn bộ.");
                    }
                    source.Erase();tr.Commit();
                }
            }
            CadApp.SetSystemVariable("OFFSETDIST",through?-1.0:distance);ed.Regen();ed.WriteMessage("\nOFT C# TEST: thay Curve và "+plan.Count+" Field đã xác minh; UNDO theo giao dịch CAD.");
        }
    }
}
