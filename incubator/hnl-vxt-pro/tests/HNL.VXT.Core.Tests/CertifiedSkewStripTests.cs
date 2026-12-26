using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class CertifiedSkewStripTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static double Cross(Point2 a,Point2 b)=>a.X*b.Y-a.Y*b.X;
        private static double Area(Boundary2 b)=>Math.Abs(b.Vertices.Select((p,i)=>
            Cross(p,b.Vertices[(i+1)%b.Vertices.Count])).Sum())*.5;
        private static Point2 Unit(Point2 p)=>p*(1/Math.Sqrt(p.X*p.X+p.Y*p.Y));
        private static Point2[] Guide=>new[]{P(0,0),P(2000,5000),P(5000,1000),P(8000,5000),
            P(12000,0),P(16000,3000),P(18000,5000),P(22000,2500),P(19500,-9000),
            P(12000,-11000),P(6000,-8000),P(2500,-10000)};
        // Independent miter-offset fixture from a centreline and per-leg widths.
        private static Boundary2 Corridor(Point2[] path,double[] halfWidth)
        {
            var dirs=path.Skip(1).Select((p,i)=>Unit(p-path[i])).ToArray();
            var n=dirs.Select(d=>P(-d.Y,d.X)).ToArray();
            Point2[] Side(int sign)
            {
                return path.Select((p,i)=>{
                    if(i==0)return p+n[0]*(halfWidth[0]*sign);
                    if(i==path.Length-1)return p+n[i-1]*(halfWidth[i-1]*sign);
                    var a=p+n[i-1]*(halfWidth[i-1]*sign); var b=p+n[i]*(halfWidth[i]*sign);
                    var t=Cross(b-a,dirs[i])/Cross(dirs[i-1],dirs[i]);
                    return a+dirs[i-1]*t;
                }).ToArray();
            }
            return new Boundary2(Side(1).Concat(Enumerable.Reverse(Side(-1))));
        }
        private static bool Inside(Boundary2 b,Point2 p)
        {
            bool inside=false;
            for(int i=0,j=b.Vertices.Count-1;i<b.Vertices.Count;j=i++){
                var a=b.Vertices[i];var c=b.Vertices[j];
                if((a.Y>p.Y)!=(c.Y>p.Y)&&p.X<(c.X-a.X)*(p.Y-a.Y)/(c.Y-a.Y)+a.X)
                    inside=!inside;
            }
            return inside;
        }
        private static double Dist(Point2 p,Point2 a,Point2 b)
        {
            var d=b-a; double t=((p.X-a.X)*d.X+(p.Y-a.Y)*d.Y)/(d.X*d.X+d.Y*d.Y);
            return p.DistanceTo(a+d*Math.Max(0,Math.Min(1,t)));
        }
        private static bool OnEdge(Boundary2 b,Point2 p)=>Enumerable.Range(0,b.Vertices.Count).Any(i=>Dist(p,b.Vertices[i],b.Vertices[(i+1)%b.Vertices.Count])<.001);
        [TestMethod]
        public void ObliqueCorridors_ConserveAreaAndUniqueOwnership()
        {
            foreach(int count in new[]{2,3,6,11})
            foreach(bool reverse in new[]{false,true})
            foreach(bool varying in new[]{false,true})
            {
                var path=Guide.Take(count+1).ToArray();
                var w=Enumerable.Range(0,count).Select(i=>varying?(i%3==1?420.0:350.0):350.0).ToArray();
                var boundary=Corridor(path,w);
                if(reverse)Array.Reverse(path);
                var regions=VxtPolylineDirectionPartitioner.Partition(boundary,path,true,
                    requireCertifiedOpenGuide:true);
                Assert.AreEqual(count,regions.Count);
                Assert.AreEqual(Area(boundary),regions.Sum(r=>Area(r.RegionBoundary)),.1);
                for(int i=0;i<count;i++)
                {
                    var d=path[i+1]-path[i]; var angle=Math.Atan2(d.Y,d.X)*180/Math.PI;
                    angle=(angle%180+180)%180;
                    Assert.AreEqual(angle,regions[i].MainAngleDegrees,1e-7);
                    Assert.IsTrue(Inside(regions[i].RegionBoundary,path[i]+d*.5));
                    Assert.IsTrue(regions[i].FurringFromFarEdge);
                }
                var bounds=boundary.GetBounds();
                for(double x=bounds.Min.X+43;x<bounds.Max.X;x+=137)
                for(double y=bounds.Min.Y+57;y<bounds.Max.Y;y+=131)
                {
                    var p=P(x,y);
                    if(OnEdge(boundary,p)||regions.Any(r=>OnEdge(r.RegionBoundary,p)))continue;
                    Assert.AreEqual(Inside(boundary,p)?1:0,regions.Count(r=>Inside(r.RegionBoundary,p)));
                }
            }
        }

        [TestMethod]
        public void LongLegacyCorridor_Overlaps_ButCertifiedRejectsUnknownHole()
        {
            var p=Guide; var b=Corridor(p,Enumerable.Repeat(350.0,p.Length-1).ToArray());
            var old=VxtPolylineDirectionPartitioner.Partition(b,p);
            Assert.IsTrue(old.Sum(r=>Area(r.RegionBoundary))>Area(b)*1.2);
            var h=new Boundary2(new[]{P(10,100),P(20,100),P(20,110),P(10,110)});
            StringAssert.Contains(Assert.ThrowsException<VxtGuideRequiresRegionsException>(()=>
                VxtPolylineDirectionPartitioner.Partition(b,p,false,new[]{h},requireCertifiedOpenGuide:true)).Message,
                "không tự tạo vùng chồng nhau");
        }

        [TestMethod]
        public void RectangularRing_WithRedundantForwardVertices_CertifiesWithoutSquaring()
        {
            var outer=new Boundary2(new[]{P(0,0),P(2000,0),P(10000,0),P(10000,8000),P(0,8000)});
            var hole=new Boundary2(new[]{P(2000,1000),P(4000,1000),P(7000,1000),P(7000,6000),P(2000,6000)});
            var guide=new[]{P(1000,500),P(8500,500),P(8500,7000),P(1000,7000),P(1000,500)};
            var result=VxtPolylineDirectionPartitioner.Partition(outer,guide,false,new[]{hole},requireRectangularClosedGuide:true);
            Assert.AreEqual(4,result.Count);
            Assert.AreEqual(55e6,result.Sum(r=>Area(r.RegionBoundary)),.01);
            var notch=new Boundary2(new[]{P(2000,1000),P(4000,1001),P(7000,1000),P(7000,6000),P(2000,6000)});
            StringAssert.Contains(Assert.ThrowsException<VxtClosedGuideRequiresRegionsException>(()=>
                VxtPolylineDirectionPartitioner.Partition(outer,guide,false,new[]{notch},requireRectangularClosedGuide:true)).Message,
                "Biên lỗ");
        }
    }
}