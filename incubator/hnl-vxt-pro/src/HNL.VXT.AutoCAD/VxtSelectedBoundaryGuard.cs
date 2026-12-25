using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Geometry;

namespace HNL.VXT.AutoCAD
{
    internal sealed class VxtBoundarySourceSnapshot
    {
        public ObjectId Id { get; set; }
        public Boundary2 Geometry { get; set; }
        public string Layer { get; set; }
    }

    /// <summary>Validate explicitly selected CAD boundaries (including voids)
    /// against their current DWG geometry before planning/creation.
    /// Point-picked detached loops have no persistent source ID and are not guessed.</summary>
    internal static class VxtSelectedBoundaryGuard
    {
        internal static void Remember(VxtSession session,IList<ObjectId> ids,
            IList<Boundary2> geometry,IList<string> layers)
        {
            if(ids.Count!=geometry.Count || ids.Count!=layers.Count)
                throw new InvalidOperationException("Dữ liệu biên không đồng bộ.");
            session.ClearPointPickSnapshot();
            session.SelectedBoundarySources.Clear();
            for(var i=0;i<ids.Count;i++)
                session.SelectedBoundarySources.Add(new VxtBoundarySourceSnapshot
                { Id=ids[i], Geometry=geometry[i], Layer=layers[i] });
        }

        internal static ObjectId RequireModelSpace(Database db,Transaction tr)
        {
            var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);
            var model=bt[BlockTableRecord.ModelSpace];
            if(db.CurrentSpaceId!=model)
                throw new InvalidOperationException("HCF: Hãy chuyển sang Model Space trước khi Tạo.");
            return model;
        }

        internal static void Validate(VxtSession session,Transaction tr)
        {
            if(session.PointPickSnapshot != null && session.PointPickSnapshot.IsStale)
                throw new InvalidOperationException("HCF: Bản vẽ đã thay đổi sau khi Chọn điểm. Chọn lại điểm trước khi Preview/Tạo.");
            if(session.SelectedBoundarySources.Count==0) return;
            foreach(var source in session.SelectedBoundarySources)
            {
                if(source.Id.IsNull || !source.Id.IsValid || source.Id.IsErased)
                    throw Changed();
                Entity entity;
                try { entity=tr.GetObject(source.Id,OpenMode.ForRead,false) as Entity; }
                catch { throw Changed(); }
                if(entity==null || !string.Equals(entity.Layer,source.Layer,StringComparison.OrdinalIgnoreCase))
                    throw Changed();
                // Geometry created in Model Space must never be based on selected Paper Space loops.
                var bt=(BlockTable)tr.GetObject(entity.Database.BlockTableId,OpenMode.ForRead);
                if(entity.OwnerId!=bt[BlockTableRecord.ModelSpace])
                    throw new InvalidOperationException("HCF: Biên phải được chọn trong Model Space.");
                Boundary2 now;BoundarySampleInfo info;
                try {
                    if(!BoundarySampler.TryFromEntity(entity,tr,out now,out info) ||
                        !VxtBoundaryIdentity.Equivalent(source.Geometry,now)) throw Changed();
                } catch { throw Changed(); }
            }
        }

        private static InvalidOperationException Changed()
            => new InvalidOperationException("HCF: Biên hoặc lỗ đã thay đổi sau khi chọn. Chọn lại biên trước khi Preview/Tạo.");
    }
}
