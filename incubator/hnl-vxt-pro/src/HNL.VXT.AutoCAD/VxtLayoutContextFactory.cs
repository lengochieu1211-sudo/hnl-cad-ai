using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;

namespace HNL.VXT.AutoCAD
{
    internal static class VxtLayoutContextFactory
    {
        public static VxtLayoutContext Build(VxtSession session, Transaction tr, VxtSettings settings)
        {
            VxtSelectedBoundaryGuard.Validate(session,tr);
            VxtRegionOverlapGuard.Validate(session.Boundaries, session.BoundaryHoleGroups);
            if (settings != null && session.HasBoundary &&
                VxtWorkflowEligibility.RequiresConfirmedManualDirection(settings.MainDirection) &&
                (session.ConfirmedManualDirectionMode != settings.MainDirection ||
                 !VxtWorkflowEligibility.HasCompleteManualRegionGroups(
                    settings.MainDirection, session.Boundaries.Count, session.BoundaryRegionGroups)))
                throw new InvalidOperationException("Chưa thiết lập đủ vùng hướng cho các mảng trần. Hãy Thiết lập hướng lại trước khi tạo.");
            var context = new VxtLayoutContext
            {
                GlobalFurringFromFarEdge = session.GlobalFurringFromFarEdge
            };
            // Disabled MEP must remain completely inert; enabled input must
            // not silently omit selected equipment after deletion or failed extents.
            if(settings != null && settings.UseAvoidance)
            {
                if(settings.DrawMain || settings.DrawFurring || settings.DrawHangers)
                    AddExtents(context.GeneralObstacles, session.GeneralEquipmentIds, tr, "chung");
                if(settings.DrawMain || settings.DrawHangers)
                    AddExtents(context.MainObstacles, session.MainEquipmentIds, tr, "XC/Ty");
                if(settings.DrawFurring)
                    AddExtents(context.FurringObstacles, session.FurringEquipmentIds, tr, "XP");
            }

            foreach (var far in session.BoundaryFurringFromFarEdges)
                context.BoundaryFurringFromFarEdges.Add(far);

            foreach (var region in session.Regions)
                context.Regions.Add(region);

            foreach (var group in session.BoundaryRegionGroups)
            {
                var copy = new List<VxtLayoutRegion>();
                if (group != null) copy.AddRange(group);
                context.BoundaryRegionGroups.Add(copy);
            }

            foreach (var group in session.BoundaryHoleGroups)
            {
                var copy = new List<Boundary2>();
                if (group != null) copy.AddRange(group);
                context.BoundaryHoleGroups.Add(copy);
            }
            return context;
        }

        internal static void AddExtents(ICollection<Box2> target, IEnumerable<ObjectId> ids, Transaction tr,string group)
        {
            if (ids == null) return;
            var invalid = 0;
            foreach (var id in ids)
            {
                if (id.IsNull || id.IsErased || !id.IsValid) { invalid++; continue; }
                try
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                    if (entity == null) { invalid++; continue; }
                    var model = ((BlockTable)tr.GetObject(entity.Database.BlockTableId, OpenMode.ForRead))[BlockTableRecord.ModelSpace];
                    if(entity.OwnerId != model) { invalid++; continue; }
                    var ext = entity.GeometricExtents;
                    if (!VxtGridWorkloadGuard.Finite(ext.MinPoint.X) || !VxtGridWorkloadGuard.Finite(ext.MinPoint.Y) ||
                        !VxtGridWorkloadGuard.Finite(ext.MaxPoint.X) || !VxtGridWorkloadGuard.Finite(ext.MaxPoint.Y))
                    { invalid++; continue; }
                    target.Add(new Box2(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y));
                }
                catch { invalid++; }
            }
            if (invalid>0)
                throw new InvalidOperationException("HCF: " + invalid + " thiết bị né MEP (" + group +
                    ") đã mất hoặc không có kích thước hợp lệ; hãy chọn lại nhóm thiết bị, hoặc tắt Né MEP nếu không dùng.");
        }
    }
}
