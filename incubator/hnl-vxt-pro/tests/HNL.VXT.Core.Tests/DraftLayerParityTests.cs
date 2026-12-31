using System;
using System.Linq;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftLayerParityTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        [TestMethod]
        public void CaseInsensitiveWallLayerCollisionFailsBeforePreview()
        {
            var settings=new DraftSettings{Mode=DraftMode.WallPlan,StudLayer="HNL-X",TrackLayer="hnl-x",
                DrawDimensions=false};
            var error=Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(
                new[]{P(0,0),P(6100,0)},settings));
            Assert.IsTrue(error.Message.Contains("dùng chung"));
            settings.TrackLayer="HNL-U";
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(6100,0)},settings);
            Assert.IsTrue(plan.Paths.Count(x=>x.Kind==DraftKind.Stud)>1);
            settings.ValidateOutputLayers(plan);
        }
        [TestMethod]
        public void WallPlanFacesCannotSilentlyShareSameLayerButInactiveFaceDoesNotBlock()
        {
            var settings=new DraftSettings{Mode=DraftMode.WallPlan,DrawStuds=false,DrawTracks=false,
                DrawSheets=true,DrawDimensions=false,SheetLayerA="HNL-TAM",SheetLayerB="hnl-tam"};
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},settings));
            settings.FaceB=Array.Empty<double>();
            var plan=WallDraftPlanner.BuildPlan(new[]{P(0,0),P(4800,0)},settings);
            Assert.AreEqual(1,plan.Paths.Count);
        }
        [TestMethod]
        public void DynamicElevationPathsIgnoreConfiguredLayerCollisionButPolylinesDoNot()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawDimensions=false,
                StudLayer="HNL_TEST",TrackLayer="hnl_test",UseDynamicStudBlock=true,UseDynamicTrackBlock=true};
            var plan=WallDraftPlanner.BuildElevation(4800,3000,Array.Empty<OpenRect>(),s);
            Assert.IsTrue(plan.Paths.Any(p=>s.DynamicRole(p)==DraftMemberRole.VerticalStud));
            Assert.IsTrue(plan.Paths.Any(p=>s.DynamicRole(p)==DraftMemberRole.HorizontalTrack));
            s.ValidateOutputLayers(plan);
            s.UseDynamicStudBlock=false;s.UseDynamicTrackBlock=false;
            Assert.ThrowsException<InvalidOperationException>(()=>s.ValidateOutputLayers(plan));
        }
        [TestMethod]
        public void ActualDimensionLayerCannotAliasBoardLayer()
        {
            var s=new DraftSettings{Mode=DraftMode.ConcealedSheets,SheetWidth=1220,SheetLength=2440,
                MaxXpGap=1220.0/3,AllowCrossSeamsWithoutContinuousBacking=true,
                CeilingSheetLayer="HNL-TAM",DimLayer="hnl-tam-L1"};
            var b=new Boundary2(new[]{P(0,0),P(1220,0),P(1220,1000),P(0,1000)});
            var xp=Enumerable.Range(0,4).Select(i=>new Segment2(P(i*1220.0/3,0),P(i*1220.0/3,1000))).ToArray();
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(b,null,xp,null,s));
            s.DrawDimensions=false;
            var plan=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.AreEqual(1,plan.OriginalSheets);
            Assert.AreEqual(0,plan.Dimensions.Count);
        }
    }
}
