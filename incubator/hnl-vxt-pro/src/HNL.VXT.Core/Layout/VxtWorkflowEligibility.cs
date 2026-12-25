using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Models;

namespace HNL.VXT.Core.Layout
{
    /// <summary>
    /// Pure workflow gate shared by UI/tests. V6.7.2 allows one important no-boundary
    /// entry path: XC off + XP off + Ty on + Auto DIM off. Pressing Create then asks the
    /// user to select existing XC and lays Ty on those members.
    /// </summary>
    public static class VxtWorkflowEligibility
    {
        public static bool HasAnyTask(VxtSettings settings)
        {
            if (settings == null) return false;
            var hasDimensionTask = settings.AutoDimension &&
                                   (settings.DimMain || settings.DimFurring || settings.DimHanger);
            return settings.DrawMain || settings.DrawFurring || settings.DrawHangers || hasDimensionTask;
        }

        public static bool IsManualHangerOnlyStart(VxtSettings settings)
        {
            return settings != null &&
                   !settings.DrawMain &&
                   !settings.DrawFurring &&
                   settings.DrawHangers &&
                   !settings.AutoDimension;
        }

        public static bool IsManualDimensionOnlyStart(VxtSettings settings)
        {
            return settings != null && !settings.DrawMain && !settings.DrawFurring &&
                   !settings.DrawHangers && settings.AutoDimension &&
                   (settings.DimMain || settings.DimFurring || settings.DimHanger);
        }

        public static bool NeedsFurringStartSide(VxtSettings settings)
        {
            return settings != null && (settings.DrawFurring ||
                (settings.AutoDimension && settings.DimFurring) ||
                (settings.DrawMain && settings.DrawHangers &&
                 settings.HangerLayout == HangerLayoutMode.OneSideFollowFurring));
        }

        public static bool RequiresConfirmedManualDirection(MainDirectionMode mode) =>
            mode == MainDirectionMode.TwoPoints || mode == MainDirectionMode.PolylinePath ||
            mode == MainDirectionMode.RectangleRegions;

        // Live manual directions are a complete, boundary-owned decision. Never
        // reuse partial groups or polygon regions from a different direction mode.
        public static bool HasCompleteManualRegionGroups(MainDirectionMode mode, int boundaryCount,
            IReadOnlyList<List<VxtLayoutRegion>> groups)
        {
            if (mode != MainDirectionMode.RectangleRegions && mode != MainDirectionMode.PolylinePath)
                return true;
            if (boundaryCount <= 0 || groups == null || groups.Count != boundaryCount) return false;
            if (mode == MainDirectionMode.PolylinePath && boundaryCount != 1) return false;
            foreach (var group in groups)
                if (group == null || group.Count == 0 ||
                    group.Any(r => r == null ||
                        ((r.RegionBoundary != null) != (mode == MainDirectionMode.PolylinePath))))
                    return false;
            return true;
        }

        public static bool CanStartCreate(bool hasBoundary, VxtSettings settings)
        {
            if (settings == null || !HasAnyTask(settings)) return false;
            string error;
            if (!settings.IsValid(out error)) return false;
            return hasBoundary || IsManualHangerOnlyStart(settings) || IsManualDimensionOnlyStart(settings);
        }
    }
}
