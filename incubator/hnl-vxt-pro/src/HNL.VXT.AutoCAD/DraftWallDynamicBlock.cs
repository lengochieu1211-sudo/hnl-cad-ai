using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using HNL.VXT.Core.Drafting;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.AutoCAD
{
    // Native dynamic C/U rendering: the source template is opened only for read.
    // Preview performs trial evaluation in an aborted nested transaction and retains
    // only detached primitive curves. Create must reproduce that exact evaluation.
    internal sealed class DraftWallBlockSample
    {
        public ObjectId SampleId, DefinitionId;
        public string Name;
        public Dictionary<string,object> Values;
    }
    internal sealed class DraftWallBlockMember
    {
        public DraftWallBlockSample Sample;
        public string Signature;
    }
    internal static class DraftWallDynamicBlock
    {
        private const double T=1e-6;
        internal static DraftWallBlockSample Select(Editor ed,Transaction tr,ObjectId space,DraftMemberRole role,ObjectId prior)
        {
            var text=role==DraftMemberRole.VerticalStud?
                VxtLanguage.Pick("Chọn Block động mẫu xương đứng C: ","Select a dynamic C stud sample block: "):
                VxtLanguage.Pick("Chọn Block động mẫu xương nằm U: ","Select a dynamic U track sample block: ");
            bool canReuse=!prior.IsNull&&prior.IsValid&&!prior.IsErased;
            if(canReuse)text+=VxtLanguage.Pick("[Enter = mẫu trước] ","[Enter = previous sample] ");
            var opt=new PromptEntityOptions("\nHNL Tool - "+text){AllowNone=canReuse};
            opt.SetRejectMessage(VxtLanguage.Pick("\nChỉ chọn Block mẫu.","\nSelect a sample block only."));
            opt.AddAllowedClass(typeof(BlockReference),true);
            var r=ed.GetEntity(opt);if(r.Status==PromptStatus.None&&canReuse)return Read(prior,tr,space);if(r.Status!=PromptStatus.OK)return null;
            return Read(r.ObjectId,tr,space);
        }
        private static DraftWallBlockSample Read(ObjectId id,Transaction tr,ObjectId space)
        {
            if(id.IsNull||!id.IsValid||id.IsErased)throw Error("Block mẫu không còn tồn tại.","The sample block no longer exists.");
            var br=tr.GetObject(id,OpenMode.ForRead,false) as BlockReference;
            if(br==null||br.GetType()!=typeof(BlockReference)||br.OwnerId!=space||!br.IsDynamicBlock||!br.Visible||
                br.AttributeCollection.Count!=0||Math.Abs(br.Normal.Z-1)>T||Math.Abs(br.Position.Z)>T||
                Math.Abs(br.ScaleFactors.X-1)>T||Math.Abs(br.ScaleFactors.Y-1)>T||Math.Abs(br.ScaleFactors.Z-1)>T)
                throw Error("Chọn Block động phẳng, không có thuộc tính, tỷ lệ 1:1 trong Model Space.","Select a planar dynamic block without attributes, at 1:1 scale in Model Space.");
            var def=tr.GetObject(br.DynamicBlockTableRecord,OpenMode.ForRead,false) as BlockTableRecord;
            if(def==null||def.IsDependent||def.IsFromExternalReference||def.IsLayout)
                throw Error("Block mẫu thuộc xref hoặc không phải định nghĩa cục bộ.","The sample block is an Xref or not a local definition.");
            return new DraftWallBlockSample{SampleId=id,DefinitionId=br.DynamicBlockTableRecord,Name=def.Name,Values=ReadValues(br)};
        }
        private static Dictionary<string,object> ReadValues(BlockReference br)
        {
            var result=new Dictionary<string,object>(StringComparer.Ordinal);
            foreach(DynamicBlockReferenceProperty p in br.DynamicBlockReferencePropertyCollection)
            {
                if(p.ReadOnly)continue;
                var value=p.Value;
                if(value==null||result.ContainsKey(p.PropertyName))
                    throw Error("Thuộc tính động không xác định duy nhất.","Dynamic properties are not uniquely identified.");
                result.Add(p.PropertyName,value);
            }
            return result;
        }
        internal static void RequireUnchanged(DraftWallBlockSample sample,Transaction tr,ObjectId space)
        {
            var now=Read(sample.SampleId,tr,space);
            if(now.DefinitionId!=sample.DefinitionId||now.Name!=sample.Name||now.Values.Count!=sample.Values.Count||
                sample.Values.Any(kv=>!now.Values.TryGetValue(kv.Key,out var value)||!Equals(kv.Value,value)))
                throw Error("Block mẫu đã đổi. Xem trước lại.","The sample block changed. Preview again.");
        }
        internal static BlockReference Append(DraftPath path,DraftWallBlockSample sample,BlockTableRecord ms,Transaction tr,
            Database db,ObjectId layer,ObjectId byLayerType)
        {
            if(!path.Closed||path.Points.Count!=4||path.MemberRole==DraftMemberRole.None)
                throw Error("Thiếu hình bao thanh vách hợp lệ.","Missing a valid wall member footprint.");
            var box=Bounds(path);
            var vertical=path.MemberRole==DraftMemberRole.VerticalStud;
            var start=vertical?new Point3d((box.x0+box.x1)/2,box.y0,0):new Point3d(box.x0,(box.y0+box.y1)/2,0);
            var end=vertical?new Point3d(start.X,box.y1,0):new Point3d(box.x1,start.Y,0);
            var axis=(end-start).GetNormal();
            var normal=new Vector3d(-axis.Y,axis.X,0);
            var block=new BlockReference(start,sample.DefinitionId){Rotation=vertical?Math.PI/2:0};
            try
            {
                block.SetDatabaseDefaults(db);
                if(!layer.IsNull)DraftCadRuntime.ApplyDraftStyle(block,layer,byLayerType,0);
                ms.AppendEntity(block);tr.AddNewlyCreatedDBObject(block,true);
                if(!block.IsDynamicBlock)throw Error("Định nghĩa không tạo được Block động.","The definition did not create a dynamic block.");
                var props=block.DynamicBlockReferencePropertyCollection.Cast<DynamicBlockReferenceProperty>()
                    .Where(x=>!x.ReadOnly).ToArray();
                if(props.Length!=sample.Values.Count)throw Error("Bộ thuộc tính Block mẫu không tương thích.","The sample block properties are incompatible.");
                foreach(var prop in props)
                {
                    if(!sample.Values.TryGetValue(prop.PropertyName,out var value))throw Error("Thiếu thuộc tính Block mẫu.","A sample block property is missing.");
                    if(!Equals(prop.Value,value))prop.Value=value;
                }
                var applied=ReadValues(block);
                if(sample.Values.Any(kv=>!applied.TryGetValue(kv.Key,out var value)||!Equals(kv.Value,value)))
                    throw Error("Không giữ được thuộc tính mẫu.","Cannot preserve the sample dynamic properties.");
                // No ordinary X scale, no silent downgrade to polylines.
                if(!VxtDynamicBlockAdapter.TryApplyWallDynamicLength(block,start.DistanceTo(end),out var lengthProperty)||
                    !VxtDynamicBlockAdapter.TryAlignEvaluatedMember(block,start,end,out _))
                    throw Error("Block mẫu không có thuộc tính chiều dài phù hợp. Chọn Block khác hoặc tắt chế độ Block động.","The sample block cannot match the member length. Select another block or turn off dynamic block mode.");
                var resized=ReadValues(block);
                if(sample.Values.Any(kv=>kv.Key!=lengthProperty&&(!resized.TryGetValue(kv.Key,out var value)||!Equals(kv.Value,value))))
                    throw Error("Kéo dài làm đổi thuộc tính khác của Block mẫu.","Resizing changed another dynamic block property.");
                if(!VxtDynamicBlockAdapter.TryGetAlignedBounds(block,out var aligned))
                    throw Error("Không xác minh được hình bao Block động.","Cannot verify the dynamic block footprint.");
                // The sample may be anchored at one transverse edge. Center its actual
                // footprint on the planned member after the longitudinal fit.
                var shift=(aligned.MinPoint.Y+aligned.MaxPoint.Y)/2-block.Position.Y;
                if(Math.Abs(shift)>T)block.Position=block.Position-normal*shift;
                CheckContained(block,box);
                return block;
            }
            catch {if(block.ObjectId.IsNull)block.Dispose();throw;}
        }
        private static (double x0,double y0,double x1,double y1) Bounds(DraftPath p)
            =>(p.Points.Min(q=>q.X),p.Points.Min(q=>q.Y),p.Points.Max(q=>q.X),p.Points.Max(q=>q.Y));
        private static void CheckContained(Entity e,(double x0,double y0,double x1,double y1) b)
        {
            var ex=e.GeometricExtents;var lo=ex.MinPoint;var hi=ex.MaxPoint;
            if(new[]{lo.X,lo.Y,lo.Z,hi.X,hi.Y,hi.Z}.Any(v=>double.IsNaN(v)||double.IsInfinity(v))||
                lo.X < b.x0-T||hi.X > b.x1+T||lo.Y < b.y0-T||hi.Y > b.y1+T||
                Math.Abs(lo.Z)>T||Math.Abs(hi.Z)>T)
                throw Error("Block động vượt hình bao thanh vách. Chọn Block đúng tiết diện.","The dynamic block exceeds its planned wall member footprint. Select the correct profile block.");
        }
        // Explode only the trial reference, never a user's sample or committed
        // drawing. Limit to independent planar primitives so aborted anonymous
        // block definitions are not referenced by transient graphics.
        internal static List<Entity> Describe(BlockReference block,DraftPath path,Transaction tr,out string signature)
        {
            var objects=new DBObjectCollection();var curves=new List<Entity>();var parts=new List<string>();
            try
            {
                block.Explode(objects);
                if(objects.Count<1||objects.Count>256)
                    throw Error("Block mẫu quá phức tạp hoặc không có hình học 2D.","The sample block is too complex or has no 2D geometry.");
                foreach(DBObject obj in objects)
                {
                    var e=obj as Entity;
                    if(e==null||!(e is Line||e is Polyline||e is Arc||e is Circle)||!e.Visible)
                        throw Error("Block mẫu cần LINE/Polyline/Arc/Circle 2D, không gồm Block lồng, hatch hoặc chữ.","The sample block must contain 2D lines, polylines, arcs or circles, not nested blocks, hatch or text.");
                    var sourceLayer=tr.GetObject(e.LayerId,OpenMode.ForRead,false) as LayerTableRecord;
                    if(sourceLayer==null||sourceLayer.IsOff||sourceLayer.IsFrozen||sourceLayer.IsDependent)
                        throw Error("Block mẫu có hình học ở layer tắt/đóng băng/xref.","The sample contains geometry on an off/frozen/Xref layer.");
                    CheckContained(e,Bounds(path));
                    parts.Add(Shape(e));curves.Add(e);
                }
                signature=string.Join(";",parts.OrderBy(x=>x,StringComparer.Ordinal));
                return curves;
            }
            catch
            {
                foreach(DBObject obj in objects)obj.Dispose();
                throw;
            }
        }
        private static string Shape(Entity e)
        {
            string N(double x)=>Math.Round(x,6).ToString("R",CultureInfo.InvariantCulture);
            string P(Point3d p)=>N(p.X)+","+N(p.Y)+","+N(p.Z);
            string V(Vector3d v)=>N(v.X)+","+N(v.Y)+","+N(v.Z);
            if(e is Line l)return "L:"+P(l.StartPoint)+":"+P(l.EndPoint);
            if(e is Polyline p)
            {
                var a=new List<string>();
                for(var i=0;i<p.NumberOfVertices;i++)
                    a.Add(P(p.GetPoint3dAt(i))+":"+N(p.GetBulgeAt(i))+":"+N(p.GetStartWidthAt(i))+":"+N(p.GetEndWidthAt(i)));
                return "P:"+p.Closed+":"+V(p.Normal)+":"+string.Join("/",a);
            }
            if(e is Arc arc)return "A:"+P(arc.Center)+":"+N(arc.Radius)+":"+N(arc.StartAngle)+":"+N(arc.EndAngle)+":"+V(arc.Normal);
            if(e is Circle c)return "C:"+P(c.Center)+":"+N(c.Radius)+":"+V(c.Normal);
            throw Error("Hình học Block chưa hỗ trợ.","Unsupported block geometry.");
        }
        private static InvalidOperationException Error(string vi,string en)=>new InvalidOperationException(VxtLanguage.Pick(vi,en));
    }
}
