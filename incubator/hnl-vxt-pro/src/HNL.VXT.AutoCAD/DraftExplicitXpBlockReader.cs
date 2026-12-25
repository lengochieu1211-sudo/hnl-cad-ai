using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.AutoCAD
{
    /// <summary>Read authored AP_TC_TRUC centerlines in the evaluated anonymous block
    /// record. Effective name must match the user's HCF FurringBlockName. No explode,
    /// extents, nominal length, dynamic-property write or temporary entity creation.</summary>
    internal static class DraftExplicitXpBlockReader
    {
        private const string AxisLayer="AP_TC_TRUC";
        private const int MaxDepth=8;
        private const int MaxEntities=20000;
        private const double T=.01;

        internal sealed class Axes
        {
            internal string EffectiveName;
            internal string RecordHandle;
            internal IReadOnlyList<Segment2> Segments;
            internal string Fingerprint=>EffectiveName+"|"+RecordHandle+"|"+ExplicitSupportAxisSet.Fingerprint(Segments);
        }

        internal static Axes Read(BlockReference reference,Transaction tr,string expected)
        {
            if(reference==null||tr==null||string.IsNullOrWhiteSpace(expected))
                throw Invalid("Chọn Block XP mẫu trong phần Xương phụ (HCF) trước.");
            if(!reference.Visible||HiddenInsertLayer(reference,tr,false))throw Invalid("Block XP đã ẩn/tắt layer/đóng băng.");
            var effectiveId=reference.IsDynamicBlock?reference.DynamicBlockTableRecord:reference.BlockTableRecord;
            var effective=tr.GetObject(effectiveId,OpenMode.ForRead,false) as BlockTableRecord;
            if(effective==null||!string.Equals(effective.Name,expected.Trim(),StringComparison.OrdinalIgnoreCase))
                throw Invalid("Block không đúng mẫu Xương phụ HCF đã chọn: "+(effective?.Name??"?")+".");
            var record=ReadRecord(reference,tr);
            var measured=new List<Segment2>();
            var stack=new HashSet<ObjectId>();int visited=0;
            Collect(reference,tr,p=>p,0,stack,ref visited,measured);
            if(measured.Count==0)
                throw Invalid("Block "+effective.Name+" không có tim AP_TC_TRUC hợp lệ ở trạng thái hiện hành. Chọn LINE/Polyline tim thật.");
            return new Axes{EffectiveName=effective.Name,RecordHandle=record.Handle.ToString(),Segments=ExplicitSupportAxisSet.Validate(measured)};
        }

        private static BlockTableRecord ReadRecord(BlockReference br,Transaction tr)
        {
            if(br.GetType()!=typeof(BlockReference))throw Invalid("Block nhiều vị trí/kiểu proxy chưa hỗ trợ.");
            // Reject XCLIP rather than reading axes from the un-clipped definition.
            if(!br.ExtensionDictionary.IsNull)
            {
                var dict=tr.GetObject(br.ExtensionDictionary,OpenMode.ForRead,false) as DBDictionary;
                if(dict==null||dict.Contains("ACAD_FILTER"))
                    throw Invalid("Block dùng XCLIP/bộ lọc; chọn tim LINE/Polyline nhìn thấy.");
            }
            var record=tr.GetObject(br.BlockTableRecord,OpenMode.ForRead,false) as BlockTableRecord;
            if(record==null||record.IsFromExternalReference||record.IsFromOverlayReference||record.IsLayout)
                throw Invalid("Block xref/layout hoặc không đọc được hình học.");
            return record;
        }

        private static void Collect(BlockReference br,Transaction tr,Func<Point3d,Point3d> parent,int depth,
            HashSet<ObjectId> stack,ref int visited,List<Segment2> measured)
        {
            if(depth>MaxDepth)throw Invalid("Block lồng quá sâu.");
            if(!br.Visible||HiddenInsertLayer(br,tr,depth>0))return;
            // Read CURRENT evaluated record; never traverse the original dynamic authoring
            // record to collect alternative visibility states. Use parent-after-child
            // transformation, preserving negative/mirrored scales and rotated inserts.
            var record=ReadRecord(br,tr);
            if(!stack.Add(record.ObjectId))throw Invalid("Block lồng vòng.");
            try
            {
                var transform=br.BlockTransform;
                Point3d World(Point3d p)=>parent(p.TransformBy(transform));
                foreach(ObjectId id in record)
                {
                    if(++visited>MaxEntities)throw Invalid("Block XP quá phức tạp; chia nguồn.");
                    var entity=tr.GetObject(id,OpenMode.ForRead,false) as Entity;
                    if(entity==null||!entity.Visible)continue;
                    // DXF 60 invisible variants are NOT installed axes. An authored
                    // AP_TC_TRUC marker may be on a nonplot/off construction layer;
                    // the marker itself is metadata and is not inferred from profile edges.
                    if(entity is BlockReference nested)
                    {
                        Collect(nested,tr,World,depth+1,stack,ref visited,measured);
                        continue;
                    }
                    if(!string.Equals(entity.Layer,AxisLayer,StringComparison.OrdinalIgnoreCase))continue;
                    Segment2 axis;
                    if(entity is Line line)
                        axis=new Segment2(P2(World(line.StartPoint)),P2(World(line.EndPoint)));
                    else if(entity is Polyline polyline)
                    {
                        if(polyline.Closed||polyline.NumberOfVertices<2||polyline.NumberOfVertices>256)
                            throw Invalid("Tim AP_TC_TRUC không phải đường thẳng mở.");
                        var a=P2(World(polyline.GetPoint3dAt(0)));var b=P2(World(polyline.GetPoint3dAt(polyline.NumberOfVertices-1)));
                        var d=b-a;var len=a.DistanceTo(b);
                        if(len<=T)throw Invalid("Tim AP_TC_TRUC không có chiều dài.");
                        double prior=-T;
                        for(int i=0;i<polyline.NumberOfVertices;i++)
                        {
                            if(Math.Abs(polyline.GetBulgeAt(i))>1e-9)
                                throw Invalid("Tim AP_TC_TRUC có đoạn cong.");
                            var v=P2(World(polyline.GetPoint3dAt(i)))-a;
                            var along=(v.X*d.X+v.Y*d.Y)/len;
                            var offset=Math.Abs(v.X*d.Y-v.Y*d.X)/len;
                            if(offset>T||along<prior-T||along>len+T)
                                throw Invalid("Tim AP_TC_TRUC gãy, đổi chiều hoặc vượt đầu mút.");
                            prior=along;
                        }
                        axis=new Segment2(a,b);
                    }
                    else
                        throw Invalid("AP_TC_TRUC có đối tượng không phải LINE/Polyline thẳng. Không tự suy ra tim.");
                    if(measured.Count>=10000)throw Invalid("Quá nhiều tim trong Block.");
                    measured.Add(axis);
                }
            }
            finally{stack.Remove(record.ObjectId);}
        }

        private static bool HiddenInsertLayer(BlockReference br,Transaction tr,bool nested)
        {
            // Nested layer 0 inherits its visible insertion context. A nested
            // reference on any other hidden layer is not a physical visible XP.
            if(nested&&string.Equals(br.Layer,"0",StringComparison.Ordinal))return false;
            var layer=tr.GetObject(br.LayerId,OpenMode.ForRead,false) as LayerTableRecord;
            return layer==null||layer.IsOff||layer.IsFrozen;
        }
        private static Point2 P2(Point3d p)
        {
            if(new[]{p.X,p.Y,p.Z}.Any(v=>double.IsNaN(v)||double.IsInfinity(v))||Math.Abs(p.Z)>1e-6)
                throw Invalid("Tim XP không nằm ở WCS XY Z=0.");
            return new Point2(p.X,p.Y);
        }
        private static InvalidOperationException Invalid(string message)=>new InvalidOperationException("Block XP: "+message);
    }
}
