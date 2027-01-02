using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
namespace HNL.HGP {
    internal sealed class TagSample {
        public readonly ObjectId Definition,Source;public readonly string Name;public readonly FormulaAttribute[] Attributes;
        public TagSample(ObjectId id,ObjectId source,string name,FormulaAttribute[] attrs){Source=source;Definition=id;Name=name;Attributes=attrs;}
    }
    internal static class NativeTagCad {
        internal static TagSample SelectSample(Document doc){
            var ed=doc.Editor;var db=doc.Database;var opt=new PromptEntityOptions(HgpText.T("\nChọn Block mẫu có Attribute: ","\nSelect sample block with attributes: "));opt.SetRejectMessage(HgpText.T("\nChỉ chọn Block.","\nSelect blocks only."));opt.AddAllowedClass(typeof(BlockReference),false);var r=ed.GetEntity(opt);if(r.Status!=PromptStatus.OK)return null;
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var br=tr.GetObject(r.ObjectId,OpenMode.ForRead,false) as BlockReference;if(br==null||br.OwnerId!=db.CurrentSpaceId)throw new InvalidOperationException(HgpText.T("Block mẫu phải ở không gian hiện tại.","Sample block must be in the current space."));
                var def=(BlockTableRecord)tr.GetObject(br.IsDynamicBlock?br.DynamicBlockTableRecord:br.BlockTableRecord,OpenMode.ForRead);if(def.IsFromExternalReference||def.IsLayout)throw new InvalidOperationException(HgpText.T("Không dùng Xref/layout làm Block mẫu.","Xrefs/layouts cannot be sample blocks."));
                var attrs=new List<FormulaAttribute>();foreach(ObjectId aid in br.AttributeCollection){var a=tr.GetObject(aid,OpenMode.ForRead,false) as AttributeReference;if(a!=null&&!a.IsConstant)attrs.Add(new FormulaAttribute(a.Tag,a.TextString,unchecked((ulong)aid.OldIdPtr.ToInt64())));}if(attrs.Count==0)throw new InvalidOperationException(HgpText.T("Block mẫu không có Attribute chỉnh sửa được.","Sample block has no editable attributes."));tr.Commit();return new TagSample(def.ObjectId,br.ObjectId,def.Name,attrs.ToArray());
            }
        }
        internal static TagSample SavedDefinition(Document doc,string name){
            // Read by exact stored name; preserve configured mapping and custom values.
            // No new instance is created and no substitute is inferred when missing.
            if(string.IsNullOrWhiteSpace(name))return null;
            var db=doc.Database;
            using(var tr=db.TransactionManager.StartOpenCloseTransaction()){
                var table=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
                if(!table.Has(name))return null;
                var def=tr.GetObject(table[name],OpenMode.ForRead,false) as BlockTableRecord;
                if(def==null||def.IsFromExternalReference||def.IsLayout||!string.Equals(def.Name,name,StringComparison.OrdinalIgnoreCase))return null;
                var attrs=new List<FormulaAttribute>();
                foreach(ObjectId id in def){var a=tr.GetObject(id,OpenMode.ForRead,false) as AttributeDefinition;if(a!=null&&!a.Constant)attrs.Add(new FormulaAttribute(a.Tag,a.TextString,unchecked((ulong)id.OldIdPtr.ToInt64())));}
                if(attrs.Count==0)return null;
                var result=new TagSample(def.ObjectId,ObjectId.Null,def.Name,attrs.ToArray());tr.Commit();return result;
            }
        }
        static void Line(BlockTableRecord def,Transaction tr,Point3d a,Point3d b){using(var l=new Line(a,b)){l.Layer="0";l.ColorIndex=0;def.AppendEntity(l);tr.AddNewlyCreatedDBObject(l,true);}}
        static ObjectId NewDefinition(Database db,Transaction tr,TktColumn[] columns,TktTablePlan plan,double h,ObjectId style,TktPerfTrace perf){
            var blockTable=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForWrite);using(var def=new BlockTableRecord()){
                def.Name=TktResourceNames.Next(TktResourceNames.BlockPrefix(columns.Select(c=>c.Id)),name=>blockTable.Has(name));def.Origin=Point3d.Origin;blockTable.Add(def);tr.AddNewlyCreatedDBObject(def,true);
                var tagColumns=columns.Where(c=>c.Id!="LAYER").ToArray();var measure=new TktTextMeasureCache(text=>NativeTktCad.TextWidth(db,text,h,style),(text,width)=>0);double left=h*5.5,right=h*8.5;
                foreach(var c in tagColumns){int idx=Array.FindIndex(plan.Columns,x=>x.Id==c.Id);left=Math.Max(left,measure.Width(c.Header)+h*1.6);foreach(var row in plan.Rows)right=Math.Max(right,measure.Width(row[idx].Text)+h*1.6);}
                perf.Measure(measure);double width=left+right,rowHeight=2*h,top=tagColumns.Length*rowHeight/2,x=-width/2,y=top;
                foreach(var c in tagColumns){Line(def,tr,new Point3d(x,y,0),new Point3d(x+width,y,0));
                    using(var text=new DBText()){text.SetDatabaseDefaults(db);text.Layer="0";text.ColorIndex=0;text.TextStyleId=style;text.Height=h;text.Position=new Point3d(x+0.8*h,y-1.5*h,0);text.TextString=c.Header;def.AppendEntity(text);tr.AddNewlyCreatedDBObject(text,true);}
                    using(var a=new AttributeDefinition()){a.SetDatabaseDefaults(db);a.Layer="0";a.ColorIndex=0;a.TextStyleId=style;a.Height=h;a.Position=new Point3d(x+left+0.8*h,y-1.5*h,0);a.Tag=c.Tag;a.Prompt=c.Header;a.TextString=c.Tag;def.AppendEntity(a);tr.AddNewlyCreatedDBObject(a,true);}
                    y-=rowHeight;}
                Line(def,tr,new Point3d(x,y,0),new Point3d(x+width,y,0));foreach(double xx in new[]{x,x+left,x+width})Line(def,tr,new Point3d(xx,top,0),new Point3d(xx,y,0));return def.ObjectId;}
        }
        static TagRect Extents(BlockReference br){var e=br.GeometricExtents;return new TagRect(e.MinPoint.X,e.MinPoint.Y,e.MaxPoint.X,e.MaxPoint.Y);}
        static void WriteAttribute(Database db,Transaction tr,AttributeReference a,TktCell cell){
            if(a.HasFields&&!a.GetField().IsNull){a.RemoveField();if(a.HasFields&&!a.GetField().IsNull)throw new InvalidOperationException(HgpText.T("Không thể bỏ Field mặc định trên ATT mới.","Unable to remove default field from new attribute."));}
            if(cell.Field==null){a.TextString=cell.Text;if(a.IsMTextAttribute)a.UpdateMTextAttribute();return;}
            using(var field=new Field(cell.Field)){field.Evaluate((int)FieldEvaluationContext.Preview,db);if(field.EvaluationStatus.Status!=FieldEvaluationStatus.Success)throw new InvalidOperationException(HgpText.T("Không xác minh được Field ký hiệu ","Unable to verify annotation field ")+a.Tag);ObjectId fid=a.SetField(field);if(fid.IsNull||a.GetField()!=fid)throw new InvalidOperationException(HgpText.T("Field ATT chưa gắn đúng.","Attribute field was not attached correctly."));tr.AddNewlyCreatedDBObject(field,true);if(a.IsMTextAttribute)a.UpdateMTextAttribute();}
        }
        internal static Dictionary<string,Dictionary<string,ObjectId>> Create(Database db,Transaction tr,BlockTableRecord space,TktSource[] source,TktColumn[] cols,TktTablePlan plan,TktTablePlan fieldPlan,TagSample sample,Point3d fallback,double h,ObjectId textStyle,TktPerfTrace perf){
            var result=new Dictionary<string,Dictionary<string,ObjectId>>(StringComparer.Ordinal);if(source.All(r=>r.IsText))return result;
            ObjectId defId=sample==null?NewDefinition(db,tr,cols,plan,h,textStyle,perf):sample.Definition;var def=(BlockTableRecord)tr.GetObject(defId,OpenMode.ForRead,false);if(def==null||def.IsFromExternalReference||def.IsLayout||sample!=null&&!string.Equals(def.Name,sample.Name,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException(HgpText.T("Block mẫu không còn phù hợp.","Sample block is no longer valid."));
            var defs=new List<AttributeDefinition>();foreach(ObjectId id in def){var a=tr.GetObject(id,OpenMode.ForRead,false) as AttributeDefinition;if(a!=null&&!a.Constant)defs.Add(a);}
            var required=cols.Where(c=>c.Id!="LAYER"&&!(c.Id=="STT"&&string.IsNullOrWhiteSpace(c.Tag))).ToArray();foreach(var c in required)if(defs.Count(a=>string.Equals(a.Tag,c.Tag,StringComparison.OrdinalIgnoreCase))!=1)throw new InvalidOperationException(HgpText.T("TAG định nghĩa thiếu hoặc trùng: ","Missing or duplicate TAG definition: ")+c.Tag);
            var byKey=source.ToDictionary(r=>r.Key,StringComparer.Ordinal);var occupy=new TagPlacementIndex(h);var layerTable=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);var layerIds=new Dictionary<string,ObjectId>(StringComparer.OrdinalIgnoreCase);var requiredByTag=required.ToDictionary(c=>c.Tag,c=>Tuple.Create(c,Array.FindIndex(plan.Columns,x=>x.Id==c.Id)),StringComparer.OrdinalIgnoreCase);
            for(int i=0;i<plan.RowKeys.Length;i++){var row=byKey[plan.RowKeys[i]];if(row.IsText)continue;
                ObjectId layerId;if(!layerIds.TryGetValue(row.Layer,out layerId)){if(!layerTable.Has(row.Layer)||((LayerTableRecord)tr.GetObject(layerTable[row.Layer],OpenMode.ForRead)).IsLocked)throw new InvalidOperationException(HgpText.T("Layer nguồn không ghi được ký hiệu: ","Cannot write annotation to source layer: ")+row.Layer);layerId=layerTable[row.Layer];layerIds[row.Layer]=layerId;}
                using(var br=new BlockReference(row.HasCenter?new Point3d(row.X,row.Y,0):fallback,defId)){
                    br.SetDatabaseDefaults(db);space.AppendEntity(br);tr.AddNewlyCreatedDBObject(br,true);br.LayerId=layerId;var references=new Dictionary<string,ObjectId>(StringComparer.Ordinal);
                    foreach(var ad in defs)using(var at=new AttributeReference()){at.SetAttributeFromBlock(ad,br.BlockTransform);br.AttributeCollection.AppendAttribute(at);tr.AddNewlyCreatedDBObject(at,true);perf.Attributes++;Tuple<TktColumn,int> binding;if(!requiredByTag.TryGetValue(at.Tag,out binding))continue;var col=binding.Item1;int ci=binding.Item2;bool q=col.Id=="DT"||col.Id=="CD"||col.Id=="TT";
                        // Geometry quantity ATT is linked even when the table itself is static. Missing quantities leave sample defaults intact.
                        try{if(!q||!string.IsNullOrWhiteSpace(fieldPlan.Rows[i][ci].Text)||sample==null){var value=q?fieldPlan.Rows[i][ci]:new TktCell(plan.Rows[i][ci].Text);WriteAttribute(db,tr,at,value);if(value.Field!=null)perf.AttributeFields++;}}catch(Autodesk.AutoCAD.Runtime.Exception ex){throw new InvalidOperationException(HgpText.T("Ký hiệu dòng ","Annotation row ")+(i+1)+" · TAG "+at.Tag+": "+ex.ErrorStatus,ex);}
                        references.Add(col.Id,at.ObjectId);}
                    br.RecordGraphicsModified(true);var rect=Extents(br);var pos=occupy.Place(rect);bool moved=pos.X!=0||pos.Y!=0;if(moved)br.TransformBy(Matrix3d.Displacement(new Vector3d(pos.X,pos.Y,0)));var actual=moved?Extents(br):rect;double gap=Math.Max(.85*h,.01);if(!occupy.Clear(actual,gap-1e-8*Math.Max(1,h)))throw new InvalidOperationException(HgpText.T("Không xác minh được khoảng cách ký hiệu; toàn bộ giao dịch hủy.","Unable to verify annotation spacing; entire transaction rolled back."));occupy.Add(actual);result.Add(row.Key,references);perf.Annotations++;
                }
            }perf.CollisionChecks+=occupy.Checks;return result;
        }
    }
}
