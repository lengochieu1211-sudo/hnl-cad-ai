using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class RectangularRingDirectionTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 R(double x,double y,double X,double Y)=>new Boundary2(new[]{
            P(x,y),P(X,y),P(X,Y),P(x,Y)});
        private static double Area(Boundary2 b)=>Math.Abs(b.Vertices.Select((p,i)=>
            p.X*b.Vertices[(i+1)%b.Vertices.Count].Y-p.Y*b.Vertices[(i+1)%b.Vertices.Count].X).Sum())/2;
        [TestMethod]
        public void Ring_FirstDirectionOwnsFullRun_NoDiagonalOrHole()
        {
            var outer=R(0,0,10000,8000); var hole=R(2000,1000,7000,6000);
            var guide=new[]{P(1000,500),P(8500,500),P(8500,7000),P(1000,7000),P(1000,500)};
            var result=VxtPolylineDirectionPartitioner.Partition(outer,guide,false,new[]{hole});
            Assert.AreEqual(4,result.Count);
            Assert.AreEqual(55e6,result.Sum(r=>Area(r.RegionBoundary)),.01);
            double[] expected={10e6,15e6,20e6,10e6};
            for(int i=0;i<4;i++) {
                Assert.AreEqual(expected[i],Area(result[i].RegionBoundary),.01);
                Assert.AreEqual(i%2==0?0:90,result[i].MainAngleDegrees,.001);
                var p=result[i].RegionBoundary.Vertices;
                Assert.AreEqual(4,p.Count);
                for(int j=0;j<4;j++)Assert.IsTrue(Math.Abs(p[j].X-p[(j+1)%4].X)<1e-6 ||
                    Math.Abs(p[j].Y-p[(j+1)%4].Y)<1e-6);
            }
            for(double x=500;x<10000;x+=1000)for(double y=500;y<8000;y+=1000){
                int count=result.Count(r=>{var bounds=r.RegionBoundary.GetBounds();return x>bounds.Min.X&&x<bounds.Max.X&&y>bounds.Min.Y&&y<bounds.Max.Y;});
                Assert.AreEqual(x>2000&&x<7000&&y>1000&&y<6000?0:1,count);
            }
        }

        [TestMethod]
        public void Ring_RotatedAndReversedFirstLeg_PreservesArea()
        {
            var angle=.37; Point2 T(Point2 p)=>P(32000+Math.Cos(angle)*p.X-Math.Sin(angle)*p.Y,
                57000+Math.Sin(angle)*p.X+Math.Cos(angle)*p.Y);
            var outer=new Boundary2(R(0,0,10000,8000).Vertices.Select(T));
            var hole=new Boundary2(R(2000,1000,7000,6000).Vertices.Reverse().Select(T));
            var guide=new[]{P(1000,7000),P(1000,500),P(8500,500),P(8500,7000),P(1000,7000)}.Select(T).ToArray();
            var result=VxtPolylineDirectionPartitioner.Partition(outer,guide,true,new[]{hole});
            Assert.AreEqual(4,result.Count);
            Assert.AreEqual(55e6,result.Sum(r=>Area(r.RegionBoundary)),.01);
            Assert.AreEqual(16e6,Area(result[0].RegionBoundary),.01);
            Assert.AreEqual(5e6,Area(result[1].RegionBoundary),.01);
            Assert.AreEqual(24e6,Area(result[2].RegionBoundary),.01);
            Assert.AreEqual(10e6,Area(result[3].RegionBoundary),.01);
            Assert.IsTrue(result.All(r=>r.FurringFromFarEdge));
        }

        [TestMethod]
        public void ClosedSolidRoomAndNonRectangularHole_KeepLegacyPartition()
        {
            var outer=R(0,0,10000,8000);
            var guide=new[]{P(1000,500),P(8500,500),P(8500,7000),P(1000,7000),P(1000,500)};
            var skew=new Boundary2(new[]{P(2000,1000),P(7000,1100),P(7000,6000),P(2000,6000)});
            var normal=VxtPolylineDirectionPartitioner.Partition(outer,guide);
            var same=VxtPolylineDirectionPartitioner.Partition(outer,guide,false,new[]{skew});
            Assert.AreEqual(80e6,normal.Sum(r=>Area(r.RegionBoundary)),.01);
            CollectionAssert.AreEqual(normal.Select(r=>Area(r.RegionBoundary)).ToArray(),same.Select(r=>Area(r.RegionBoundary)).ToArray());
        }
    }
}
