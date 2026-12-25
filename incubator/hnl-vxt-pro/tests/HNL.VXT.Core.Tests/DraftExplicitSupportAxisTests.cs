using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Drafting;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftExplicitSupportAxisTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Segment2 S(double ax,double ay,double bx,double by)=>new Segment2(P(ax,ay),P(bx,by));
        [TestMethod]
        public void ReflectedRotatedStretchedEvaluatedMarkerPreservesActualEndpoints()
        {
            // Evaluated axis is 3000 (not the 600 authoring length). Mirrored
            // insertion and 37-degree rotation are fixture inputs, not guessed bbox.
            var angle=37*Math.PI/180;var c=Math.Cos(angle);var s=Math.Sin(angle);
            Point2 World(Point2 p)=>P(300-p.X*c-p.Y*s,700-p.X*s+p.Y*c);
            var raw=new[]{new Segment2(World(P(25,40)),World(P(3025,40))),
                new Segment2(World(P(3025,40)),World(P(25,40)))};
            var axes=ExplicitSupportAxisSet.Validate(raw);
            Assert.AreEqual(1,axes.Count);
            Assert.AreEqual(3000,axes[0].Length,.0001);
            Assert.IsTrue(axes[0].A.DistanceTo(raw[0].A)<.001||axes[0].A.DistanceTo(raw[0].B)<.001);
            Assert.IsTrue(axes[0].B.DistanceTo(raw[0].A)<.001||axes[0].B.DistanceTo(raw[0].B)<.001);
        }
        [TestMethod]
        public void RepeatedVisibleXpAndDisjointCollinearSegmentsRemainAccurate()
        {
            var raw=new List<Segment2>();
            for(var i=0;i<20;i++)
            {
                var x=i*1220.0/3;
                for(var n=0;n<6;n++)raw.Add(S(x,500,x,2900));
                raw.Add(S(x,3500,x,4200));
            }
            var axes=ExplicitSupportAxisSet.Validate(raw);
            Assert.AreEqual(40,axes.Count);
            Assert.AreEqual(20*3100,axes.Sum(x=>x.Length),.01);
            Assert.IsFalse(axes.Any(x=>x.A.Y<2900&&x.B.Y>3500));
        }
        [TestMethod]
        public void AmbiguousOverlapsNonparallelAndEmptySourcesAreRejected()
        {
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(Array.Empty<Segment2>()));
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(new[]{S(0,0,0,1000),S(0,500,0,1500)}));
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(new[]{S(0,0,0,1000),S(0,0,1000,0)}));
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(new[]{S(0,0,double.NaN,0)}));
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(new[]{S(0,0,0,0)}));
        }
        [TestMethod]
        public void PhysicalSourceGeometryFingerprintChangesOnStretchOrOffset()
        {
            string F(params Segment2[] a)=>ExplicitSupportAxisSet.Fingerprint(ExplicitSupportAxisSet.Validate(a));
            var before=F(S(0,0,0,1000),S(400,0,400,1000));
            Assert.AreEqual(before,F(S(400,1000,400,0),S(0,1000,0,0)));
            Assert.AreNotEqual(before,F(S(0,0,0,1001),S(400,0,400,1000)));
            Assert.AreNotEqual(before,F(S(0,0,0,1000),S(401,0,401,1000)));
        }
        [TestMethod]
        public void EvaluatedMarkersFeedCeilingStockPlanWithoutChangingCoverage()
        {
            var b=new Boundary2(new[]{P(0,0),P(4880,0),P(4880,2440),P(0,2440)});
            var s=new DraftSettings{Mode=DraftMode.ConcealedSheets,SheetWidth=1220,SheetLength=2440,
                MaxXpGap=1220.0/3,AllowCrossSeamsWithoutContinuousBacking=true};
            var raw=Enumerable.Range(0,13).SelectMany(i=>new[]{
                S(i*1220.0/3,0,i*1220.0/3,2440),
                S(i*1220.0/3,2440,i*1220.0/3,0)}).ToArray();
            var axes=ExplicitSupportAxisSet.Validate(raw);
            Assert.AreEqual(13,axes.Count);
            var plan=SheetDraftPlanner.BuildCeiling(b,null,axes,null,s);
            Assert.AreEqual(4,plan.OriginalSheets);
            Assert.AreEqual(4880*2440.0,plan.CoveredArea,.1);
        }
    }
}
