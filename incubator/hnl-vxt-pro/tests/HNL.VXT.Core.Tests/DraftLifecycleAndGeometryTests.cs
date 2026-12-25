using System;
using System.Linq;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftLifecycleAndGeometryTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 R(double x,double y,double w,double h)=>new Boundary2(new[]{
            P(x,y),P(x+w,y),P(x+w,y+h),P(x,y+h)});
        private static DraftSettings Ceil()=>new DraftSettings{Mode=DraftMode.ConcealedSheets,
            SheetWidth=1220,SheetLength=2440,MaxXpGap=1220.0/3,AllowCrossSeamsWithoutContinuousBacking=true};
        private static Segment2[] Xp(double x,double y,int n,double h,double spacing=1220.0/3)=>
            Enumerable.Range(0,n+1).Select(i=>new Segment2(P(x+i*spacing,y),P(x+i*spacing,y+h))).ToArray();

        [TestMethod]
        public void QueuedPreviewCannotBeConsumedByCreateOrOverwritten()
        {
            var gate=new DraftRequestGate<string>();
            var ticket=gate.Queue("preview",false);
            Assert.ThrowsException<InvalidOperationException>(()=>gate.Queue("second",true));
            Assert.IsFalse(gate.TryTake(true,out _,out _));
            Assert.IsTrue(gate.HasPending);
            Assert.IsTrue(gate.TryTake(false,out var request,out var acquired));
            Assert.AreEqual("preview",request);Assert.AreEqual(ticket,acquired);
            Assert.IsTrue(gate.IsCurrent(acquired));
            Assert.IsFalse(gate.TryTake(false,out _,out _));
            gate.Finish(acquired);
            Assert.IsFalse(gate.HasActiveRequest);
        }
        [TestMethod]
        public void HideCancellationInvalidatesLateResultWithoutTouchingSuccessor()
        {
            var gate=new DraftRequestGate<string>();
            var first=gate.Queue("old",false);
            Assert.IsTrue(gate.TryTake(false,out _,out _));
            gate.Cancel();
            Assert.IsFalse(gate.IsCurrent(first));
            var second=gate.Queue("new create",true);
            gate.Finish(first);
            Assert.IsTrue(gate.Owns(second));
            Assert.IsFalse(gate.TryTake(false,out _,out _));
            Assert.IsTrue(gate.TryTake(true,out var value,out var actual));
            Assert.AreEqual("new create",value);Assert.AreEqual(second,actual);
            gate.Cancel();Assert.IsFalse(gate.IsCurrent(second));
        }
        [TestMethod]
        public void TouchingOverlappingOrOverstackedOpeningsRejectBeforeAnyPlan()
        {
            var s=new DraftSettings{Mode=DraftMode.WallElevation,DrawDimensions=false};
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(6100,2800,
                new[]{new OpenRect(1000,0,1800,2100),new OpenRect(1800,900,2400,2100)},s));
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildElevation(6100,2800,
                new[]{new OpenRect(1000,0,1800,900),new OpenRect(1200,1200,1700,2100)},s));
            s.Mode=DraftMode.WallPlan;
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(6100,0)},s,
                new[]{new PlanOpening(0,1000,1800),new PlanOpening(0,1800,2400)}));
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(new[]{P(0,0),P(6100,0)},s,
                Enumerable.Range(0,33).Select(i=>new PlanOpening(0,100+i*150,200+i*150)).ToArray()));
        }
        [TestMethod]
        public void OpenUPlanHasContinuousLayerEdgesAndNarrowReturnRejected()
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,DrawSheets=true,DrawDimensions=false};
            var good=new[]{P(0,0),P(0,2000),P(4000,2000),P(4000,0)};
            var plan=WallDraftPlanner.BuildPlan(good,s);
            Assert.AreEqual(1,plan.Paths.Count(v=>v.Kind==DraftKind.SheetA&&!v.Closed&&v.Points.Count==4));
            Assert.AreEqual(1,plan.Paths.Count(v=>v.Kind==DraftKind.SheetB&&!v.Closed&&v.Points.Count==4));
            Assert.ThrowsException<InvalidOperationException>(()=>WallDraftPlanner.BuildPlan(
                new[]{P(0,0),P(0,2000),P(80,2000),P(80,0)},s));
        }
        [TestMethod]
        public void StockKerfStopsImpossibleTwoHalfBoardsFromOneStock()
        {
            var s=Ceil();s.MinimumPiece=1220;s.MinimumStagger=0;
            var b=R(0,0,2440,1220);var xp=Xp(0,0,6,1220);
            var exact=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.AreEqual(1,exact.OriginalSheets);
            s.Kerf=3;var cut=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.AreEqual(2,cut.OriginalSheets);
            Assert.AreEqual(exact.CoveredArea,cut.CoveredArea,.01);
            Assert.AreEqual(cut.PurchasedArea,cut.CoveredArea+cut.ReusableRemainder+cut.ScrapArea,.01);
        }
        [TestMethod]
        public void OffcutsSharedOnlyAcrossIdenticalLayerThickness()
        {
            var s=Ceil();s.CeilingLayers=new[]{9.0,9.0};
            var b=R(0,0,1220,1000);var xp=Xp(0,0,3,1000);
            var common=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.AreEqual(1,common.OriginalSheets);
            Assert.AreEqual(2,common.Candidates.Count(v=>v.Selected));
            Assert.IsTrue(common.Notes.Any(v=>v.Contains("không cộng trực tiếp")));
            s.CeilingLayers=new[]{9.0,12.7};
            var separate=SheetDraftPlanner.BuildCeiling(b,null,xp,null,s);
            Assert.AreEqual(2,separate.OriginalSheets);
            Assert.AreEqual(common.CoveredArea,separate.CoveredArea,.1);
        }
        [TestMethod]
        public void FarSurveyCoordinateRetainsExactAreaAndCollapsedRingRejects()
        {
            var s=Ceil();double o=1e10;
            var p=SheetDraftPlanner.BuildCeiling(R(o,o,4880,2440),null,Xp(o,o,12,2440),null,s);
            Assert.AreEqual(4880*2440.0,p.CoveredArea,.1);
            var collapsed=new Boundary2(new[]{P(0,0),P(.08,.08),P(4880,.08),P(4880,2440),P(0,2440)});
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(collapsed,null,Xp(0,0,12,2440),null,s));
        }
    }
}
