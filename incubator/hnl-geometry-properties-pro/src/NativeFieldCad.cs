using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using CadApp=Autodesk.AutoCAD.ApplicationServices.Application;
namespace HNL.HGP
{
    internal static class NativeFieldCad {
        sealed class Memory { public ObjectId[] Previous=new ObjectId[0]; }
        static readonly ConditionalWeakTable<Database,Memory> memories=new ConditionalWeakTable<Database,Memory>();
        static bool Valid(ObjectId id,Database db){return !id.IsNull&&id.IsValid&&!id.IsErased&&id.Database==db;}
        static string Filter(FieldMeasure m){return m==FieldMeasure.BlockCount?"INSERT":m==FieldMeasure.AreaRaw||m==FieldMeasure.AreaConverted?"ARC,CIRCLE,ELLIPSE,HATCH,*POLYLINE,REGION,SPLINE":"ARC,CIRCLE,LINE,*POLYLINE";}
        static string Property(Entity e,FieldMeasure mode){
            if(mode==FieldMeasure.BlockCount){if(e is BlockReference)return "XScaleFactor";}
            else if(mode==FieldMeasure.AreaRaw||mode==FieldMeasure.AreaConverted){if(e is Curve||e is Hatch||e is Region)return "Area";}
            else{if(e is Arc)return "ArcLength";if(e is Circle)return "Circumference";if(e is Line||e is Polyline||e is Polyline2d||e is Polyline3d)return "Length";}
            throw new InvalidOperationException("Đối tượng không hỗ trợ Field theo chế độ này.");
        }
        static ObjectId[] Select(Document doc,FieldMeasure mode,bool optional,Memory mem){
            var ed=doc.Editor;var db=doc.Database;var choose=new PromptKeywordOptions(optional?"\nChọn đối tượng trừ [Select/Previous/Skip] <Skip>: ":"\nChọn đối tượng nguồn [Select/Previous] <Select>: ");
            choose.Keywords.Add("Select");choose.Keywords.Add("Previous");if(optional)choose.Keywords.Add("Skip");choose.Keywords.Default=optional?"Skip":"Select";choose.AllowNone=true;
            var choice=ed.GetKeywords(choose);if(choice.Status==PromptStatus.Cancel)return null;if(choice.Status==PromptStatus.Error)return null;
            string action=choice.Status==PromptStatus.None?(optional?"Skip":"Select"):choice.StringResult;
            if(action=="Skip")return new ObjectId[0];
            ObjectId[] ids;
            if(action=="Previous"){ids=mem.Previous;if(ids.Length==0){ed.WriteMessage("\nHGP: Không có tập nguồn trước trong bản vẽ này.");return null;}}
            else{
                var o=new PromptSelectionOptions{MessageForAdding=optional?"\nChọn đối tượng trừ: ":"\nChọn đối tượng nguồn: "};
                var sel=ed.GetSelection(o,new SelectionFilter(new[]{new TypedValue((int)DxfCode.Start,Filter(mode))}));
                if(sel.Status!=PromptStatus.OK||sel.Value==null)return null;ids=sel.Value.GetObjectIds();
            }
            if(ids.Any(id=>!Valid(id,db)))throw new InvalidOperationException("Tập nguồn không còn hợp lệ. Chọn lại.");
            return ids.Distinct().ToArray();
        }
        static FieldTerm[] Terms(Database db,IEnumerable<ObjectId> ids,FieldMeasure mode){
            var terms=new List<FieldTerm>();using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                foreach(var id in ids){var e=tr.GetObject(id,OpenMode.ForRead) as Entity;if(e==null)throw new InvalidOperationException("Nguồn không phải Entity.");
                    if(e.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Nguồn khác không gian hiện tại.");
                    string prop=Property(e,mode);ulong old=unchecked((ulong)id.OldIdPtr.ToInt64());terms.Add(new FieldTerm(old,prop));
                }tr.Commit();}
            return terms.ToArray();
        }
        static Field Evaluated(string code,Database db){
            var field=new Field(code);try{field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException("CAD không xác minh được giá trị Field: "+field.EvaluationStatus.Status);return field;}catch{field.Dispose();throw;}
        }
        static string Code(Field f){return f.GetFieldCode(FieldCodeFlags.FieldCode|FieldCodeFlags.AddMarkers);}
        static void ReplaceExisting(ObjectId existing,string code,Database db,Transaction tr){
            var f=tr.GetObject(existing,OpenMode.ForWrite,false) as Field;if(f==null)throw new InvalidOperationException("Field đích không hợp lệ.");
            // Existing plain Field retains its ObjectId and owner. Never rewrite a compound text field or unproven child graph.
            string old=Code(f);if(!NativeFields.IsSingleExpression(old))throw new InvalidOperationException("Field văn bản ghép; cần xử lý bằng lệnh gốc đến khi hoàn tất native.");
            f.SetFieldCode(code);f.Evaluate((int)FieldEvaluationContext.Preview,db);
            if(f.EvaluationStatus.Status!=FieldEvaluationStatus.Success||!NativeFields.ObjectTokens(Code(f)).SequenceEqual(NativeFields.ObjectTokens(code)))throw new InvalidOperationException("Không xác minh được Field thay thế.");
        }
        static void Attach(Entity e,string code,Database db,Transaction tr){
            using(var field=Evaluated(code,db)){
                if(!e.GetField().IsNull){ReplaceExisting(e.GetField(),code,db,tr);return;}
                ObjectId fid=e.SetField(field);if(fid.IsNull)throw new InvalidOperationException("Tạo Field không thành công.");
                tr.AddNewlyCreatedDBObject(field,true);
                if(e.GetField()!=fid)throw new InvalidOperationException("Không xác minh được Field trên đối tượng đích.");
            }
        }
        static bool HitTable(Document doc,Transaction tr,Point3d point,string code){
            var db=doc.Database;var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForRead);Vector3d view;
            using(var v=doc.Editor.GetCurrentView())view=v.ViewDirection;
            var hits=new List<Tuple<ObjectId,int,int>>();
            foreach(ObjectId id in space){if(id.ObjectClass.DxfName!="ACAD_TABLE")continue;var t=(Table)tr.GetObject(id,OpenMode.ForRead);var hit=t.HitTest(point,view);if(hit.Type==TableHitTestType.Cell&&hit.Row>=0&&hit.Column>=0&&hit.Row<t.Rows.Count&&hit.Column<t.Columns.Count)hits.Add(Tuple.Create(id,hit.Row,hit.Column));}
            if(hits.Count==0)return false;if(hits.Count!=1)throw new InvalidOperationException("Nhiều bảng chồng nhau; chọn ô riêng.");
            var h=hits[0];var table=(Table)tr.GetObject(h.Item1,OpenMode.ForWrite);
            if(table.Cells[h.Item2,h.Item3].Contents.Count>1)throw new InvalidOperationException("Ô nhiều nội dung; chọn lệnh gốc để tránh sửa nhầm.");
            if(!table.FieldId(h.Item2,h.Item3).IsNull){ReplaceExisting(table.FieldId(h.Item2,h.Item3),code,db,tr);table.GenerateLayout();return true;}
            using(var field=Evaluated(code,db)){db.AddDBObject(field);tr.AddNewlyCreatedDBObject(field,true);table.SetFieldId(h.Item2,h.Item3,field.ObjectId);if(table.FieldId(h.Item2,h.Item3)!=field.ObjectId)throw new InvalidOperationException("Không xác minh được Field ô bảng.");table.GenerateLayout();}
            return true;
        }
        static void PointOutput(Document doc,Point3d point,string code){
            var db=doc.Database;using(var tr=db.TransactionManager.StartTransaction()){
                if(!HitTable(doc,tr,point,code)){var space=(BlockTableRecord)tr.GetObject(db.CurrentSpaceId,OpenMode.ForWrite);
                    using(var text=new MText()){text.SetDatabaseDefaults(db);text.Location=point;text.Width=0;text.TextHeight=db.Textsize;text.TextStyleId=db.Textstyle;space.AppendEntity(text);tr.AddNewlyCreatedDBObject(text,true);Attach(text,code,db,tr);}
                }tr.Commit();
            }
        }
        static ObjectId ChooseInstanceAttribute(Document doc,Transaction tr,BlockReference br){
            var db=doc.Database;var ed=doc.Editor;if(br.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Block phải nằm trong không gian hiện tại.");
            var attrs=new List<Tuple<ObjectId,string>>();foreach(ObjectId id in br.AttributeCollection){var a=tr.GetObject(id,OpenMode.ForRead,false) as AttributeReference;if(a!=null&&!a.IsConstant&&a.OwnerId==br.ObjectId)attrs.Add(Tuple.Create(id,a.Tag??""));}
            if(attrs.Count==0)throw new InvalidOperationException("Block không có thuộc tính chỉnh sửa được.");
            if(attrs.Count==1)return attrs[0].Item1;
            for(int i=0;i<attrs.Count;i++)ed.WriteMessage("\n  "+(i+1).ToString(CultureInfo.InvariantCulture)+". "+attrs[i].Item2);
            var p=new PromptIntegerOptions("\nChọn số thuộc tính TAG cần ghi (Enter để hủy): "){AllowNone=true,AllowNegative=false,AllowZero=false,LowerLimit=1,UpperLimit=attrs.Count};var r=ed.GetInteger(p);return r.Status==PromptStatus.OK?attrs[r.Value-1].Item1:ObjectId.Null;
        }
        static bool ExistingOutput(Document doc,PromptNestedEntityResult pick,string code){
            var db=doc.Database;using(var tr=db.TransactionManager.StartTransaction()){
                if(HitTable(doc,tr,pick.PickedPoint,code)){tr.Commit();return true;}
                var selected=tr.GetObject(pick.ObjectId,OpenMode.ForRead) as Entity;
                if(selected==null)throw new InvalidOperationException("Đích không hợp lệ.");
                ObjectId target=selected.ObjectId;
                // A nested entity may be part of a shared block definition. Resolve only a unique top-level instance.
                if(selected is BlockReference||(!(selected is AttributeReference)&&pick.GetContainers().Length>0)){
                    var candidates=new[]{pick.ObjectId}.Concat(pick.GetContainers()).Distinct().Select(id=>tr.GetObject(id,OpenMode.ForRead,false) as BlockReference).Where(b=>b!=null&&b.OwnerId==db.CurrentSpaceId).ToArray();
                    if(candidates.Length!=1)throw new InvalidOperationException("Không xác định được duy nhất block ngoài cùng; không ghi block dùng chung.");
                    target=ChooseInstanceAttribute(doc,tr,candidates[0]);if(target.IsNull)return false;
                }
                var e=tr.GetObject(target,OpenMode.ForWrite) as Entity;
                if(e==null)throw new InvalidOperationException("Đích không hợp lệ.");
                if(e is AttributeReference){var parent=tr.GetObject(e.OwnerId,OpenMode.ForRead) as BlockReference;if(((AttributeReference)e).IsConstant||parent==null||parent.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Không sửa ATT của block dùng chung hoặc layout khác.");}
                else if(!(e is DBText||e is MText)||e.OwnerId!=db.CurrentSpaceId||pick.GetContainers().Length!=0)throw new InvalidOperationException("Đích C# TEST hỗ trợ Text/MText/ATT, block ngoài cùng và ô bảng; MLeader vẫn dùng lệnh gốc.");
                Attach(e,code,db,tr);tr.Commit();return true;
            }
        }
        internal static void Run(Document doc,FieldMeasure mode){
            var db=doc.Database;var ed=doc.Editor;
            int ctl=Convert.ToInt32(CadApp.GetSystemVariable("UNDOCTL"),CultureInfo.InvariantCulture);if((ctl&1)==0||(ctl&2)!=0||(ctl&8)!=0)throw new InvalidOperationException("Cần UNDO đầy đủ, không đang có nhóm UNDO.");
            // No coordinate guessing in this initial native test. Rotated UCS and nested destination are later parity cases.
            if(ed.CurrentUserCoordinateSystem!=Matrix3d.Identity)throw new InvalidOperationException("C# TEST hiện cần UCS World; dùng lệnh gốc nếu UCS khác.");
            Memory mem=memories.GetOrCreateValue(db);
            var add=Select(doc,mode,false,mem);if(add==null||add.Length==0)return;var plus=Terms(db,add,mode);
            var sub=new ObjectId[0];if(NativeFields.AllowsSubtract(mode)){sub=Select(doc,mode,true,mem);if(sub==null)return;}
            string code=NativeFields.Build(mode,plus,Terms(db,sub,mode));mem.Previous=add;
            using(var test=Evaluated(code,db)){}
            ed.WriteMessage("\nHGP C# TEST: "+add.Length+" nguồn cộng, "+sub.Length+" nguồn trừ. Chỉ ghi sau khi đặt đích.");
            bool objectMode=false;
            while(true){
                if(!objectMode){var p=new PromptPointOptions("\nChọn điểm hoặc ô bảng [Object/Exit] <Exit>: "){AllowNone=true};p.Keywords.Add("Object");p.Keywords.Add("Exit");var r=ed.GetPoint(p);
                    if(r.Status==PromptStatus.Keyword&&r.StringResult=="Object"){objectMode=true;continue;}if(r.Status!=PromptStatus.OK)return;PointOutput(doc,r.Value,code);ed.Regen();return;
                }else{var o=new PromptNestedEntityOptions("\nChọn Text/MText/Block/ATT/ô bảng [Point/Exit] <Exit>: "){AllowNone=true};o.Keywords.Add("Point");o.Keywords.Add("Exit");var r=ed.GetNestedEntity(o);
                    if(r.Status==PromptStatus.Keyword&&r.StringResult=="Point"){objectMode=false;continue;}if(r.Status!=PromptStatus.OK)return;if(ExistingOutput(doc,r,code)){ed.Regen();return;}
                }
            }
        }
    }
}
