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
        sealed class LeafPlan {public ObjectId Id;public string Code;public ulong[] Tokens;public bool TextParent;public ObjectId[] Children;}sealed class Plan {public ObjectId Id;public string Code;public ulong[] Tokens;public bool Text;public LeafPlan[] Leaves;public ObjectId[] Children;}
        static ulong Token(ObjectId id){return unchecked((ulong)id.OldIdPtr.ToInt64());}
        static ObjectId Handle(Database db,string h){ulong n;if(!ulong.TryParse(h,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out n)||n==0||n>long.MaxValue)throw new InvalidOperationException("DXF handle không hợp lệ.");var id=db.GetObjectId(false,new Handle((long)n),0);if(id.IsNull||!id.IsValid||id.IsErased||!string.Equals(id.Handle.ToString(),h,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Không xác minh được handle "+h);return id;}
        static string Code(Field field){return field.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);}
        static HashSet<ObjectId> ChildIds(Field value){var ids=new HashSet<ObjectId>();foreach(var child in value.GetChildren()??new Field[0])using(child){ids.Add(child.ObjectId);}return ids;}
        static bool SameSet(IEnumerable<ulong> a,IEnumerable<ulong> b){return new HashSet<ulong>(a).SetEquals(b);}
        static List<Plan> Prepare(Database db,DxfFieldGraph graph,ObjectId original){
            var list=new List<Plan>();ulong token=Token(original);var direct=graph.TopRootsForReference(original.Handle.ToString());
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var e=tr.GetObject(original,OpenMode.ForRead,false) as Curve;if(e==null||e.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Chỉ offset Curve trong không gian hiện tại.");
                if(!e.ExtensionDictionary.IsNull)ValidateDictionary(tr,e.ExtensionDictionary,new HashSet<ObjectId>());
                foreach(ObjectId r in e.GetPersistentReactorIds()){var rec=graph.Get(r.Handle.ToString());if(rec==null||!rec.IsField)throw new InvalidOperationException("Nguồn có liên kết phụ thuộc khác Field; không xóa.");}
                foreach(var r in direct){
                    var evidence=graph.Walk(r.Handle);if(evidence.Missing!=0||!evidence.Native||evidence.Fields.Any(h=>{var n=graph.Get(h);return n==null||n.DeclaredChildren.GetValueOrDefault()!=n.Children.Count||n.DeclaredReferences.GetValueOrDefault()!=n.References.Count;}))throw new InvalidOperationException("Field thiếu con trỏ hoặc cấu trúc con không đầy đủ.");
                    ObjectId id=Handle(db,r.Handle);var field=tr.GetObject(id,OpenMode.ForRead,false) as Field;if(field==null)throw new InvalidOperationException("Đích không phải Field.");
                    string code=Code(field);var tokens=NativeFields.ObjectTokens(code);var actual=evidence.References.Select(h=>Token(Handle(db,h))).Distinct().ToArray();
                    if(!tokens.Contains(token)||!SameSet(tokens,actual))throw new InvalidOperationException("Không đối chiếu được mã Field với con trỏ DXF.");
                    var affected=evidence.Fields.Select(graph.Get).Where(n=>n.References.Contains(original.Handle.ToString(),StringComparer.OrdinalIgnoreCase)).OrderBy(n=>graph.Walk(n.Handle).Fields.Length).ToArray();LeafPlan[] leaves=null;
                    if(r.Children.Count>0){var partial=new List<LeafPlan>();bool all=true;foreach(var node in affected){var nodeId=Handle(db,node.Handle);var value=(Field)tr.GetObject(nodeId,OpenMode.ForRead);bool textParent=node.Children.Count>0&&value.IsTextField;string directCode;if(node.Children.Count==0)directCode=Code(value);else if(textParent){using(var with=value.GetFieldCodeWithChildren(FieldCodeFlags.ObjectReference|FieldCodeFlags.AddMarkers)){directCode=with.FieldCode;}}else{all=false;break;}
                        var directTokens=NativeFields.ObjectTokens(directCode);if(!directTokens.Contains(token)||!SameSet(directTokens,node.References.Select(h=>Token(Handle(db,h))))){all=false;break;}
                        partial.Add(new LeafPlan{Id=nodeId,Code=directCode,Tokens=directTokens,TextParent=textParent,Children=node.Children.Select(h=>Handle(db,h)).ToArray()});}
                        if(all&&partial.Count==affected.Length)leaves=partial.ToArray();else if(!NativeFields.IsSingleExpression(code))throw new InvalidOperationException("Không đối chiếu được cấu trúc Field văn bản ghép có con trỏ trực tiếp ở nút cha; giữ nguyên nguồn.");
                    }
                    list.Add(new Plan{Id=id,Code=code,Tokens=tokens,Text=field.IsTextField,Leaves=leaves,Children=r.Children.Select(h=>Handle(db,h)).ToArray()});
                }tr.Commit();
            }return list;
        }
        static void ValidateDictionary(Transaction tr,ObjectId id,HashSet<ObjectId> seen){if(!seen.Add(id)||seen.Count>1000)throw new InvalidOperationException("Dictionary nguồn có chu trình/quá lớn.");var d=tr.GetObject(id,OpenMode.ForRead,false) as DBDictionary;if(d==null)throw new InvalidOperationException("Dữ liệu mở rộng không phải Dictionary.");foreach(DBDictionaryEntry pair in d){var obj=tr.GetObject(pair.Value,OpenMode.ForRead,false);var nested=obj as DBDictionary;if(nested!=null){ValidateDictionary(tr,pair.Value,seen);continue;}var xr=obj as Xrecord;if(xr==null)throw new InvalidOperationException("Không tự sao chép dữ liệu phụ thuộc "+pair.Key);using(var data=xr.Data)if(data!=null)foreach(TypedValue v in data){if(v.Value is ObjectId||v.TypeCode>=320&&v.TypeCode<=369||v.TypeCode>=390&&v.TypeCode<=399||v.TypeCode==1005)throw new InvalidOperationException("Xrecord chứa con trỏ không thể bảo toàn an toàn: "+pair.Key);}}}
        static void CopyDictionary(Transaction tr,ObjectId sourceId,ObjectId targetId){var source=(DBDictionary)tr.GetObject(sourceId,OpenMode.ForRead);var target=(DBDictionary)tr.GetObject(targetId,OpenMode.ForWrite);foreach(DBDictionaryEntry item in source){var obj=tr.GetObject(item.Value,OpenMode.ForRead);if(obj is DBDictionary){using(var nested=new DBDictionary()){target.SetAt(item.Key,nested);tr.AddNewlyCreatedDBObject(nested,true);CopyDictionary(tr,item.Value,nested.ObjectId);}}else{using(var copy=new Xrecord()){var xr=(Xrecord)obj;using(var data=xr.Data)if(data!=null)using(var clone=new ResultBuffer(data.AsArray()))copy.Data=clone;target.SetAt(item.Key,copy);tr.AddNewlyCreatedDBObject(copy,true);}}}}
        static bool SameDictionary(Transaction tr,ObjectId sourceId,ObjectId targetId){var a=(DBDictionary)tr.GetObject(sourceId,OpenMode.ForRead);var b=(DBDictionary)tr.GetObject(targetId,OpenMode.ForRead);if(a.Count!=b.Count)return false;foreach(DBDictionaryEntry i in a){if(!b.Contains(i.Key))return false;var x=tr.GetObject(i.Value,OpenMode.ForRead);var y=tr.GetObject(b.GetAt(i.Key),OpenMode.ForRead);if(x is DBDictionary){if(!(y is DBDictionary)||!SameDictionary(tr,x.ObjectId,y.ObjectId))return false;}else{var xx=x as Xrecord;var yy=y as Xrecord;if(xx==null||yy==null)return false;using(var p=xx.Data)using(var q=yy.Data){if((p==null)!=(q==null)||p!=null&&!SameData(p.AsArray(),q.AsArray()))return false;}}}return true;}
        static bool SameData(TypedValue[] a,TypedValue[] b){return a.Length==b.Length&&a.Zip(b,(x,y)=>x.TypeCode==y.TypeCode&&(x.Value is byte[]&&y.Value is byte[]?((byte[])x.Value).SequenceEqual((byte[])y.Value):object.Equals(x.Value,y.Value))).All(x=>x);}
        static void CopyMetadata(Curve source,Curve target,Transaction tr){using(var data=source.XData){if(data!=null){var expected=data.AsArray().Select(v=>v.TypeCode==1005&&string.Equals(Convert.ToString(v.Value,CultureInfo.InvariantCulture),source.Handle.ToString(),StringComparison.OrdinalIgnoreCase)?new TypedValue(1005,target.Handle.ToString()):v).ToArray();using(var copy=new ResultBuffer(expected))target.XData=copy;using(var actual=target.XData)if(actual==null||!SameData(expected,actual.AsArray()))throw new InvalidOperationException("Không xác minh được XData của offset.");}}
            if(!source.ExtensionDictionary.IsNull){if(target.ExtensionDictionary.IsNull)target.CreateExtensionDictionary();var existing=(DBDictionary)tr.GetObject(target.ExtensionDictionary,OpenMode.ForRead);if(existing.Count==0)CopyDictionary(tr,source.ExtensionDictionary,target.ExtensionDictionary);ValidateDictionary(tr,target.ExtensionDictionary,new HashSet<ObjectId>());if(!SameDictionary(tr,source.ExtensionDictionary,target.ExtensionDictionary))throw new InvalidOperationException("Không xác minh được dữ liệu mở rộng.");}}
        static Curve Offset(Document doc,Curve source,double distance,Point3d side,bool through){
            var candidates=new List<Tuple<Curve,int>>();try{
                foreach(double d in new[]{distance,-distance}){
                    DBObjectCollection result=null;
                    try{result=source.GetOffsetCurves(d);}catch(Autodesk.AutoCAD.Runtime.Exception){continue;}
                    if(result==null)continue;
                    if(result.Cast<DBObject>().Any(x=>!(x is Curve))){foreach(DBObject ob in result)ob.Dispose();throw new InvalidOperationException("Kết quả offset không phải Curve.");}foreach(DBObject ob in result)candidates.Add(Tuple.Create((Curve)ob,d>0?1:-1));
                }
                if(candidates.Count==0)throw new InvalidOperationException("Offset không tạo được hình học.");
                var ordered=candidates.Select(c=>Tuple.Create(c,c.Item1.GetClosestPointTo(side,false).DistanceTo(side))).OrderBy(x=>x.Item2).ToArray();
                double tol=Math.Max(1e-7,distance*1e-7);if(through)ordered=ordered.Where(x=>x.Item2<=tol).ToArray();if(ordered.Length==0)throw new InvalidOperationException("Không chứng minh được offset đi qua điểm chọn.");
                bool ambiguous=ordered.Length>1&&(Math.Abs(ordered[0].Item2-ordered[1].Item2)<=tol||ordered.Count(x=>x.Item1.Item2==ordered[0].Item1.Item2)>1);int index=0;
                if(ambiguous){var ed=doc.Editor;ed.WriteMessage("\nOffset có nhiều nhánh; phải chọn đúng nhánh thay thế, các nhánh khác không được tạo.");for(int i=0;i<ordered.Length;i++){var c=ordered[i].Item1.Item1;string length="?";try{length=c.GetDistanceAtParameter(c.EndParam).ToString("G8",CultureInfo.InvariantCulture);}catch{}ed.WriteMessage("\n  "+(i+1)+". khoảng cách đến điểm chọn "+ordered[i].Item2.ToString("G8",CultureInfo.InvariantCulture)+" · chiều dài "+length);}var p=new PromptIntegerOptions("\nChọn nhánh thay thế (Enter hủy): "){AllowNone=true,AllowNegative=false,AllowZero=false,LowerLimit=1,UpperLimit=ordered.Length};var chosenIndex=ed.GetInteger(p);if(chosenIndex.Status!=PromptStatus.OK)throw new OperationCanceledException("Hủy chọn nhánh offset.");index=chosenIndex.Value-1;}
                var chosen=ordered[index].Item1;candidates.Remove(chosen);return chosen.Item1;
            }finally{foreach(var c in candidates)c.Item1.Dispose();}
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
            var fresh=Prepare(db,NativeDxfSnapshot.Read(doc),sourceId);if(plan.Count!=fresh.Count||!plan.OrderBy(p=>p.Id.Handle.ToString()).Zip(fresh.OrderBy(p=>p.Id.Handle.ToString()),(a,b)=>a.Id==b.Id&&a.Code==b.Code&&a.Text==b.Text&&new HashSet<ObjectId>(a.Children).SetEquals(b.Children)&&SameSet(a.Tokens,b.Tokens)&&(a.Leaves==null)==(b.Leaves==null)&&(a.Leaves==null||a.Leaves.OrderBy(x=>x.Id.Handle.ToString()).Zip(b.Leaves.OrderBy(x=>x.Id.Handle.ToString()),(m,n)=>m.Id==n.Id&&m.Code==n.Code&&m.TextParent==n.TextParent&&new HashSet<ObjectId>(m.Children).SetEquals(n.Children)&&SameSet(m.Tokens,n.Tokens)).All(x=>x)&&a.Leaves.Length==b.Leaves.Length)).All(x=>x))throw new InvalidOperationException("Nguồn Field đã đổi; chạy lại.");
            ulong oldToken=Token(sourceId);
            using(var tr=db.TransactionManager.StartTransaction()){
                var source=(Curve)tr.GetObject(sourceId,OpenMode.ForWrite);if(through)distance=source.GetClosestPointTo(side,false).DistanceTo(side);if(distance<=0||double.IsNaN(distance)||double.IsInfinity(distance))throw new InvalidOperationException("Khoảng cách không hợp lệ.");
                using(var candidate=Offset(doc,source,distance,side,through)){
                    var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);candidate.SetPropertiesFrom(source);space.AppendEntity(candidate);tr.AddNewlyCreatedDBObject(candidate,true);CopyMetadata(source,candidate,tr);ulong newToken=Token(candidate.ObjectId);
                    foreach(var item in plan){
                        string replacement=NativeFields.ReplaceObjectToken(item.Code,oldToken,newToken);if(replacement==item.Code)throw new InvalidOperationException("Không có tham chiếu cần sửa.");
                        if(item.Leaves!=null){foreach(var leaf in item.Leaves){var child=(Field)tr.GetObject(leaf.Id,OpenMode.ForWrite);string next=NativeFields.ReplaceObjectToken(leaf.Code,oldToken,newToken);
                            if(leaf.TextParent){if(!ChildIds(child).SetEquals(leaf.Children))throw new InvalidOperationException("Cấu trúc Field cha đã đổi.");using(var with=child.GetFieldCodeWithChildren(FieldCodeFlags.ObjectReference|FieldCodeFlags.AddMarkers)){if(with.FieldCode!=leaf.Code)throw new InvalidOperationException("Field cha đã đổi.");with.FieldCode=next;child.SetFieldCodeWithChildren(FieldCodeFlags.TextField,with);}
                                using(var readback=child.GetFieldCodeWithChildren(FieldCodeFlags.ObjectReference|FieldCodeFlags.AddMarkers)){if(readback.FieldCode!=next)throw new InvalidOperationException("Không chứng minh được mã Field cha sau sửa.");}if(!ChildIds(child).SetEquals(leaf.Children))throw new InvalidOperationException("Không chứng minh được con trỏ Field con sau sửa.");}
                            else{if(Code(child)!=leaf.Code)throw new InvalidOperationException("Field con đã đổi.");child.SetFieldCode(next);if(Code(child)!=next)throw new InvalidOperationException("Không xác minh được mã Field con.");}
                            child.Evaluate((int)FieldEvaluationContext.Preview,db);if(child.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException("Không xác minh được Field con.");
                        }}var field=(Field)tr.GetObject(item.Id,OpenMode.ForWrite);if(item.Leaves!=null){if(!ChildIds(field).SetEquals(item.Children))throw new InvalidOperationException("Cấu trúc Field con thay đổi ngoài phương án.");}else{if(Code(field)!=item.Code)throw new InvalidOperationException("Field đã thay đổi từ lúc kiểm tra.");field.SetFieldCode(replacement);}field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.IsTextField!=item.Text||field.EvaluationStatus.Status!=FieldEvaluationStatus.Success||!SameSet(NativeFields.ObjectTokens(Code(field)),item.Tokens.Select(x=>x==oldToken?newToken:x))||Code(field)!=replacement)throw new InvalidOperationException("Không chứng minh Field mới tương đương; đã hủy toàn bộ.");
                    }
                    source.Erase();tr.Commit();
                }
            }
            CadApp.SetSystemVariable("OFFSETDIST",through?-1.0:distance);ed.Regen();ed.WriteMessage("\nOFT C# TEST: thay Curve và "+plan.Count+" Field đã xác minh; UNDO theo giao dịch CAD.");
        }
    }
}
