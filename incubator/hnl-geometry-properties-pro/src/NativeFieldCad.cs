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
        static void Attach(Entity e,string code,Database db,Transaction tr){
            using(var field=Evaluated(code,db)){
                // Existing text fields intentionally not replaced in this first native test path.
                if(!e.GetField().IsNull)throw new InvalidOperationException("Đích đã có Field; dùng lệnh gốc để thay thế trong bản TEST này.");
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
            if(!table.FieldId(h.Item2,h.Item3).IsNull)throw new InvalidOperationException("Ô đã có Field; thay thế bằng lệnh gốc trong TEST này.");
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
        static void ExistingOutput(Document doc,PromptNestedEntityResult pick,string code){
            var db=doc.Database;using(var tr=db.TransactionManager.StartTransaction()){
                if(HitTable(doc,tr,pick.PickedPoint,code)){tr.Commit();return;}
                var e=tr.GetObject(pick.ObjectId,OpenMode.ForWrite) as Entity;
                if(e==null)throw new InvalidOperationException("Đích không hợp lệ.");
                if(e is AttributeReference){var parent=tr.GetObject(e.OwnerId,OpenMode.ForRead) as BlockReference;if(parent==null||parent.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException("Không sửa ATT của block dùng chung hoặc layout khác.");}
                else if(!(e is DBText||e is MText)||e.OwnerId!=db.CurrentSpaceId||pick.GetContainers().Length!=0)throw new InvalidOperationException("Đích C# TEST hiện chỉ hỗ trợ Text/MText/ATT trực tiếp và bảng; dùng lệnh gốc cho Block/TAG nhiều thuộc tính hoặc MLeader.");
                Attach(e,code,db,tr);tr.Commit();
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
                }else{var o=new PromptNestedEntityOptions("\nChọn Text/MText/ATT/ô bảng [Point/Exit] <Exit>: "){AllowNone=true};o.Keywords.Add("Point");o.Keywords.Add("Exit");var r=ed.GetNestedEntity(o);
                    if(r.Status==PromptStatus.Keyword&&r.StringResult=="Point"){objectMode=false;continue;}if(r.Status!=PromptStatus.OK)return;ExistingOutput(doc,r,code);ed.Regen();return;
                }
            }
        }
    }
}
