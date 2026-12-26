using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Geometry;
using Autodesk.AutoCAD.ApplicationServices.Core;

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
            var pointPick=session.PointPickSnapshot;
            if(pointPick!=null&&pointPick.Created)
                throw new InvalidOperationException("HCF: Vùng Chọn điểm đã tạo. Chọn lại vùng trước khi tạo tiếp để tránh trùng.");
            if(pointPick!=null)
            {
                var doc=Application.DocumentManager.MdiActiveDocument;
                if(doc==null)
                    throw new InvalidOperationException("HCF: Chưa có bản vẽ CAD đang hoạt động. Bấm Xem trước hoặc Tạo khi bản vẽ đã mở.");
                if(!pointPick.MatchesDocument(doc))
                    throw new InvalidOperationException("HCF: Bản vẽ đã thay đổi sau khi Chọn điểm. Chọn lại điểm trước khi Preview/Tạo.");
                RequireModelSpace(doc.Database,tr);
                if(pointPick.Seeds.Count==0||pointPick.Seeds.Count!=session.Boundaries.Count||
                   !System.Linq.Enumerable.All(pointPick.Seeds, seed=>seed.SameContext(doc.Editor)))
                    throw new InvalidOperationException("HCF: UCS/hướng nhìn đã thay đổi. Chọn lại điểm trước khi Preview/Tạo.");
                if(pointPick.IsStale)
                {
                if(Application.DocumentManager.IsApplicationContext)
                    throw new InvalidOperationException("HCF: Cần xác minh lại vùng Chọn điểm trong lệnh CAD. Bấm Xem trước hoặc Tạo.");
                bool equivalent;
                try
                {
                    equivalent=VxtCommands.VerifyPointPick(doc,session,pointPick);
                }
                catch { equivalent=false; }
                if(!equivalent)
                    throw new InvalidOperationException("HCF: Không xác minh lại được biên/lỗ Chọn điểm ("+pointPick.FirstDirtyReason+"). Chọn lại điểm trước khi Preview/Tạo.");
                var reason=pointPick.FirstDirtyReason;
                session.RememberPointPick(doc,pointPick.Seeds);
                doc.Editor.WriteMessage("\nHNL Tool - HCF: Đã đối chiếu lại biên và lỗ không đổi ("+reason+"). Giữ hướng đã chọn.");
                }
            }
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
