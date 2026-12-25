using System.Collections.Generic;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DirectionSetupSafetyTests
    {
        private static VxtLayoutRegion Rectangle() => new VxtLayoutRegion(new Box2(0, 0, 1200, 800), 0);
        private static VxtLayoutRegion Polygon() => new VxtLayoutRegion(new Boundary2(
            new[] { new Point2(0,0), new Point2(1200,0), new Point2(1200,800), new Point2(0,800) }), 0);

        [TestMethod]
        public void PartialOrStaleManualRegionGroupsAreNotComplete()
        {
            var groups = new List<List<VxtLayoutRegion>> { new List<VxtLayoutRegion> { Rectangle() } };
            Assert.IsTrue(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.RectangleRegions, 1, groups));
            Assert.IsFalse(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.RectangleRegions, 2, groups));
            groups.Add(new List<VxtLayoutRegion>());
            Assert.IsFalse(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.RectangleRegions, 2, groups));
            groups[1].Add(Rectangle());
            Assert.IsTrue(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.RectangleRegions, 2, groups));
            Assert.IsFalse(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.PolylinePath, 2, groups));
            var pathGroups = new List<List<VxtLayoutRegion>> { new List<VxtLayoutRegion> { Polygon() } };
            Assert.IsTrue(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.PolylinePath, 1, pathGroups));
            Assert.IsFalse(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.RectangleRegions, 1, pathGroups));
            Assert.IsFalse(VxtWorkflowEligibility.HasCompleteManualRegionGroups(MainDirectionMode.RectangleRegions, 1, null));
            Assert.IsTrue(VxtWorkflowEligibility.RequiresConfirmedManualDirection(MainDirectionMode.TwoPoints));
            Assert.IsFalse(VxtWorkflowEligibility.RequiresConfirmedManualDirection(MainDirectionMode.Auto));
        }

        [TestMethod]
        public void OnlyRelevantTasksRequestFurringSide()
        {
            var s = new VxtSettings { DrawMain = true, DrawFurring = false, DrawHangers = false, AutoDimension = false };
            Assert.IsFalse(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            s.DrawFurring = true;
            Assert.IsTrue(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            s.DrawFurring = false;
            s.AutoDimension = true;
            s.DimFurring = true;
            Assert.IsTrue(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            s.DimFurring = false;
            s.DimMain = true;
            Assert.IsFalse(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            s.AutoDimension = false;
            s.DrawHangers = true;
            s.HangerLayout = HangerLayoutMode.BalancedTwoEnds;
            Assert.IsFalse(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            s.HangerLayout = HangerLayoutMode.OneSideFollowFurring;
            Assert.IsTrue(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            s.DrawMain = false; // existing XC uses the dedicated manual Ty prompt
            Assert.IsFalse(VxtWorkflowEligibility.NeedsFurringStartSide(s));
            Assert.IsTrue(VxtWorkflowEligibility.IsManualHangerOnlyStart(s));
        }
    }
}
