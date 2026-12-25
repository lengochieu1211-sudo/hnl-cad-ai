using System;
using System.Linq;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftScaleAndLedgerAuditTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Segment2 S(double x,double a,double b)=>new Segment2(P(x,a),P(x,b));
        private static Boundary2 Rect(double w,double h)=>new Boundary2(new[]{P(0,0),P(w,0),P(w,h),P(0,h)});
        private static DraftSettings Ceil()=>new DraftSettings{Mode=DraftMode.ConcealedSheets,
            SheetWidth=1220,SheetLength=2440,MaxXpGap=1220.0/3,AllowCrossSeamsWithoutContinuousBacking=true};

        [TestMethod]
        public void TenThousandMeasuredAxesDeduplicateDeterministically()
        {
            var measured=Enumerable.Range(0,5000).SelectMany(i=>new[]{S(i*400,0,3000),S(i*400,3000,0)}).ToArray();
            var a=ExplicitSupportAxisSet.Validate(measured);
            var b=ExplicitSupportAxisSet.Validate(Enumerable.Reverse(measured));
            Assert.AreEqual(5000,a.Count);
            Assert.AreEqual(ExplicitSupportAxisSet.Fingerprint(a),ExplicitSupportAxisSet.Fingerprint(b));
        }

        [TestMethod]
        public void NearDuplicateMarkerPermutationAndCrossBucketOverlap()
        {
            var duplicates=Enumerable.Range(0,10000).Select(i=>S(400+(i%5)*.001,0,3000)).ToArray();
            var a=ExplicitSupportAxisSet.Validate(duplicates);
            var b=ExplicitSupportAxisSet.Validate(Enumerable.Reverse(duplicates));
            Assert.AreEqual(1,a.Count);
            Assert.AreEqual(ExplicitSupportAxisSet.Fingerprint(a),ExplicitSupportAxisSet.Fingerprint(b));
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(new[]{
                S(.009,0,1000),S(.011,500,1500)}));
        }

        [TestMethod]
        public void ExcessiveUniqueXpRejectedBeforeCoverageSearch()
        {
            var xp=Enumerable.Range(0,10000).Select(i=>S(i*10,0,2400)).ToArray();
            var error=Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(100000,2400),null,xp,null,Ceil()));
            Assert.IsTrue(error.Message.Contains("Quá nhiều tim XP"));
        }

        [TestMethod]
        public void IrrelevantAxesOutsideRegionDoNotPolluteSearchRowsOrColumns()
        {
            var real=Enumerable.Range(0,13).Select(i=>S(i*1220.0/3,0,2440));
            var outsideX=Enumerable.Range(0,2000).Select(i=>S(10000+i,i,i+1));
            var outsideY=Enumerable.Range(0,600).Select(i=>S(5+i*8,3000,3002));
            var plan=SheetDraftPlanner.BuildCeiling(Rect(4880,2440),null,
                real.Concat(outsideX).Concat(outsideY),null,Ceil());
            Assert.AreEqual(4,plan.OriginalSheets);
            Assert.AreEqual(4880*2440.0,plan.CoveredArea,.1);
            Assert.ThrowsException<InvalidOperationException>(()=>SheetDraftPlanner.BuildCeiling(Rect(4880,2440),
                null,outsideX.Concat(outsideY),null,Ceil()));
        }

        [TestMethod]
        public void ConcaveSheetKerfLedgerPreservesAreaAndPhysicalStock()
        {
            var b=new Boundary2(new[]{P(0,0),P(4880,0),P(4880,2440),P(3660,2440),P(3660,3660),P(0,3660)});
            var xp=Enumerable.Range(0,13).Select(i=>S(i*1220.0/3,0,i>9?2440:3660)).ToArray();
            var settings=Ceil();var exact=SheetDraftPlanner.BuildCeiling(b,null,xp,null,settings);
            settings.Kerf=3;var cut=SheetDraftPlanner.BuildCeiling(b,null,xp,null,settings);
            Assert.AreEqual(exact.CoveredArea,cut.CoveredArea,.1);
            Assert.AreEqual(4880*3660.0-1220*1220.0,cut.CoveredArea,.1);
            Assert.IsTrue(cut.PurchasedArea>=cut.CoveredArea+cut.ReusableRemainder-.1);
            Assert.AreEqual(cut.PurchasedArea,cut.CoveredArea+cut.ReusableRemainder+cut.ScrapArea,.1);
        }
    }
}
