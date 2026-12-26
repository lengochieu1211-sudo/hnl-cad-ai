using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class CertifiedEdgeGuideTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        // Regression from reported 1m-wide three-leg skew corridor: relative
        // coordinates only. No original drawing location or project metadata.
        private static Point2[] Points=>new[]{
            P(0.000000000,0.000000000),
            P(-267.708191362,1379.586081336),
            P(-13782.501313739,-18371.584194682),
            P(-30593.582030472,2696.330222975),
            P(-42130.600950880,-5862.509958252),
            P(-41534.793696430,-6665.637417342),
            P(-30773.104706481,1318.017353485),
            P(-13720.786795837,-20052.219362263)};
        private static double Area(Boundary2 b)=>Math.Abs(b.Vertices.Select((p,i)=>
            p.X*b.Vertices[(i+1)%b.Vertices.Count].Y-p.Y*b.Vertices[(i+1)%b.Vertices.Count].X).Sum())*.5;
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
        private static bool OnEdge(Boundary2 b,Point2 p)=>Enumerable.Range(0,b.Vertices.Count)
            .Any(i=>Dist(p,b.Vertices[i],b.Vertices[(i+1)%b.Vertices.Count])<.001);

        [TestMethod]
        public void ReportedSkewCorridor_EdgeGuideAndReverse_ExactPartition()
        {
            foreach(bool reverseGuide in new[]{false,true})
            foreach(bool reverseBoundary in new[]{false,true})
            {
                var p=Points;
                var guide=new[]{p[4],p[3],p[2],p[1]};
                if(reverseGuide)Array.Reverse(guide);
                var b=new Boundary2(reverseBoundary?Enumerable.Reverse(p):p.AsEnumerable());
                var r=VxtPolylineDirectionPartitioner.Partition(b,guide,true,requireCertifiedOpenGuide:true);
                Assert.AreEqual(3,r.Count);
                Assert.AreEqual(65143666.06785488,Area(b),.05);
                Assert.AreEqual(Area(b),r.Sum(q=>Area(q.RegionBoundary)),.05);
                for(int i=0;i<3;i++)
                {
                    var d=guide[i+1]-guide[i];
                    var expected=(Math.Atan2(d.Y,d.X)*180/Math.PI%180+180)%180;
                    Assert.AreEqual(expected,r[i].MainAngleDegrees,1e-7);
                    Assert.IsTrue(r[i].FurringFromFarEdge);
                }
                var bounds=b.GetBounds();
                for(double x=bounds.Min.X+101;x<bounds.Max.X;x+=257)
                for(double y=bounds.Min.Y+103;y<bounds.Max.Y;y+=263)
                {
                    var q=P(x,y);
                    if(OnEdge(b,q)||r.Any(reg=>OnEdge(reg.RegionBoundary,q)))continue;
                    Assert.AreEqual(Inside(b,q)?1:0,r.Count(reg=>Inside(reg.RegionBoundary,q)));
                }
            }
        }

        [TestMethod]
        public void OnlyActualContinuousCollinearEdge_Certifies()
        {
            var p=Points; var b=new Boundary2(p);
            // Excluded middle elbow: first leg cuts across the outside of
            // the corridor. A guide with this isolated boundary contact must
            // not be offset into a different strip.
            var invalid=new[]{p[4],p[2],p[1]};
            Assert.ThrowsException<VxtGuideRequiresRegionsException>(()=>
                VxtPolylineDirectionPartitioner.Partition(b,invalid,requireCertifiedOpenGuide:true));

            // Split one source edge with a forward-collinear redundant vertex.
            // The complete guide lies on that chain, so its direction is kept.
            var chain=p.Take(4).Concat(new[]{(p[3]+p[4])*.5}).Concat(p.Skip(4));
            var r=VxtPolylineDirectionPartitioner.Partition(new Boundary2(chain),
                new[]{p[4],p[3],p[2],p[1]},requireCertifiedOpenGuide:true);
            Assert.AreEqual(3,r.Count);
            Assert.AreEqual(Area(b),r.Sum(q=>Area(q.RegionBoundary)),.05);
        }
    }
}
