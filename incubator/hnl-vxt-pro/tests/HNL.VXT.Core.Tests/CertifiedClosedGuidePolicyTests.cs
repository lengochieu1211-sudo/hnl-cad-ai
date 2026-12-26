using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class CertifiedClosedGuidePolicyTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 Rect(double a,double b,double c,double d)=>
            new Boundary2(new[]{P(a,b),P(c,b),P(c,d),P(a,d)});
        private static double Area(Boundary2 b)=>Math.Abs(b.Vertices.Select((p,i)=>
            p.X*b.Vertices[(i+1)%b.Vertices.Count].Y-p.Y*b.Vertices[(i+1)%b.Vertices.Count].X).Sum())*.5;
        // Relative dimensions from the reported 56.8m x 74.5m diagnostic.
        // Guide is a synthetic four-leg witness consistent with reported diagonal
        // partition, not the original guide coordinates (which were not exported).
        private static Boundary2 Outer=>Rect(0,0,56819.419904284,74505.239033592);
        private static Point2[] Guide=>new[]{
            P(8963.264596978,21606.221200568),P(28963.264596978,21606.221200568),
            P(28963.264596978,55652.734933567),P(8963.264596978,55652.734933567),
            P(8963.264596978,21606.221200568)};

        private static bool HasDiagonal(Boundary2 b)=>b.Vertices.Select((p,i)=>
            p-b.Vertices[(i+1)%b.Vertices.Count]).Any(v=>Math.Abs(v.X)>.001&&Math.Abs(v.Y)>.001);

        [TestMethod]
        public void RingGuideOnOuterOrInnerEdge_NoMidpointStrictInteriorRequired()
        {
            var outer=Rect(0,0,10000,6000);
            var hole=Rect(2000,1500,8000,4500);
            foreach(var guideBox in new[]{outer,hole,Rect(1000,750,9000,5250),Rect(300,300,1300,1300)})
            foreach(var reverse in new[]{false,true})
            for(int start=0;start<4;start++)
            {
                var ordered=(reverse ? guideBox.Vertices.Reverse() : guideBox.Vertices).ToList();
                var corners=ordered.Skip(start).Concat(ordered.Take(start)).ToList();
                corners.Add(corners[0]);
                var strips=VxtPolylineDirectionPartitioner.Partition(outer,corners,false,new[]{hole},true);
                Assert.AreEqual(4,strips.Count);
                Assert.IsFalse(strips.Any(r=>HasDiagonal(r.RegionBoundary)));
                Assert.AreEqual(Area(outer)-Area(hole),strips.Sum(r=>Area(r.RegionBoundary)),.01);
            }
        }
        [TestMethod]
        public void ReportedScale_SolidOuterLegacyReproducesDiagonal_CertifiedUiRefuses()
        {
            var old=VxtPolylineDirectionPartitioner.Partition(Outer,Guide);
            Assert.AreEqual(4,old.Count);
            Assert.IsTrue(old.Any(r=>HasDiagonal(r.RegionBoundary)));
            Assert.AreEqual(Area(Outer),old.Sum(r=>Area(r.RegionBoundary)),1);
            var err=Assert.ThrowsException<VxtClosedGuideRequiresRegionsException>(()=>
                VxtPolylineDirectionPartitioner.Partition(Outer,Guide,requireRectangularClosedGuide:true));
            StringAssert.Contains(err.Message,"Chưa nhận lỗ");
            StringAssert.Contains(err.Message,"Chia HCN");
            StringAssert.Contains(err.Message,"Không tự chia chéo");
        }

        [TestMethod]
        public void ReportedScale_WithCertifiedHole_StillPartitionsFourOrthogonalStrips()
        {
            var hole=Rect(12000,28000,25000,49000);
            var strips=VxtPolylineDirectionPartitioner.Partition(Outer,Guide,false,new[]{hole},
                requireRectangularClosedGuide:true);
            Assert.AreEqual(4,strips.Count);
            Assert.IsFalse(strips.Any(r=>HasDiagonal(r.RegionBoundary)));
            Assert.AreEqual(Area(Outer)-Area(hole),strips.Sum(r=>Area(r.RegionBoundary)),1);
            var skew=new Boundary2(new[]{P(12000,28000),P(25000,28001),P(25000,49000),P(12000,49000)});
            var err=Assert.ThrowsException<VxtClosedGuideRequiresRegionsException>(()=>
                VxtPolylineDirectionPartitioner.Partition(Outer,Guide,false,new[]{skew},
                    requireRectangularClosedGuide:true));
            StringAssert.Contains(err.Message,"Đã nhận 1 lỗ");
        }
    }
}
