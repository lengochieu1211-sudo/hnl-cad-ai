using System;
using System.Collections.Generic;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class MultiOrthogonalStripDirectionTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static double Area(Boundary2 b)=>Math.Abs(b.Vertices.Select((p,i)=>
            p.X*b.Vertices[(i+1)%b.Vertices.Count].Y-p.Y*b.Vertices[(i+1)%b.Vertices.Count].X).Sum())/2;
        // Independent grid union: alternating staircase runs, variable widths;
        // derive only the outside edge of included cells, not pre-partitioned regions.
        private static (Boundary2 outer, Point2[] path, HashSet<(int x,int y)> cells) Fixture(int legs,bool varied)
        {
            var v=new List<(int x,int y)>{(3,3)};
            for(int i=0;i<legs;i++){
                var a=v.Last(); v.Add(i%2==0?(a.x+8,a.y):(a.x,a.y+8));
            }
            var w=Enumerable.Range(0,legs).Select(i=>varied && i%3==1?2:1).ToArray();
            var cells=new HashSet<(int x,int y)>();
            for(int i=0;i<legs;i++){
                var a=v[i];var b=v[i+1];
                int before=i==0?w[i]:w[i-1], after=i==legs-1?w[i]:w[i+1];
                int x0=i%2==0?a.x-before:a.x-w[i],x1=i%2==0?b.x+after:b.x+w[i];
                int y0=i%2==0?a.y-w[i]:a.y-before,y1=i%2==0?b.y+w[i]:b.y+after;
                for(int x=x0;x<x1;x++)for(int y=y0;y<y1;y++)cells.Add((x,y));
            }
            var edges=new Dictionary<(int x,int y),(int x,int y)>();
            foreach(var c in cells){
                int x=c.x,y=c.y;
                if(!cells.Contains((x,y-1)))edges.Add((x,y),(x+1,y));
                if(!cells.Contains((x+1,y)))edges.Add((x+1,y),(x+1,y+1));
                if(!cells.Contains((x,y+1)))edges.Add((x+1,y+1),(x,y+1));
                if(!cells.Contains((x-1,y)))edges.Add((x,y+1),(x,y));
            }
            var start=edges.Keys.First();var cur=start;var raw=new List<(int x,int y)>();
            do{raw.Add(cur);cur=edges[cur];Assert.IsTrue(raw.Count<=edges.Count);}while(cur!=start);
            Assert.AreEqual(edges.Count,raw.Count);
            var corners=raw.Where((p,i)=>{
                var a=raw[(i+raw.Count-1)%raw.Count];var b=raw[(i+1)%raw.Count];
                return (p.x-a.x)*(b.y-p.y)-(p.y-a.y)*(b.x-p.x)!=0;
            }).Select(p=>P(p.x*1000,p.y*1000));
            return (new Boundary2(corners),v.Select(p=>P(p.x*1000,p.y*1000)).ToArray(),cells);
        }

        [TestMethod]
        public void FourFiveSixLegs_ReverseAndRotate_ExactCoverage()
        {
            foreach(int legs in new[]{4,5,6})
            foreach(bool reverse in new[]{false,true})
            foreach(bool varied in new[]{false,true})
            foreach(double angle in new[]{0.0,.37})
            {
                var f=Fixture(legs,varied);
                Point2 T(Point2 p)=>P(20000+Math.Cos(angle)*p.X-Math.Sin(angle)*p.Y,
                    30000+Math.Sin(angle)*p.X+Math.Cos(angle)*p.Y);
                Point2 I(Point2 p)=>P(Math.Cos(angle)*(p.X-20000)+Math.Sin(angle)*(p.Y-30000),
                    -Math.Sin(angle)*(p.X-20000)+Math.Cos(angle)*(p.Y-30000));
                var outer=new Boundary2(f.outer.Vertices.Select(T));
                var path=(reverse?Enumerable.Reverse(f.path):f.path.AsEnumerable()).Select(T).ToArray();
                var regions=VxtPolylineDirectionPartitioner.Partition(outer,path,true);
                Assert.AreEqual(legs,regions.Count);
                Assert.AreEqual(f.cells.Count*1e6,regions.Sum(r=>Area(r.RegionBoundary)),.05);
                Assert.IsTrue(regions.All(r=>r.FurringFromFarEdge));
                var bounds=regions.Select(r=>new Boundary2(r.RegionBoundary.Vertices.Select(I)).GetBounds()).ToArray();
                for(int i=0;i<legs;i++){
                    var b=bounds[i]; Assert.AreEqual(Area(regions[i].RegionBoundary),
                        (b.Max.X-b.Min.X)*(b.Max.Y-b.Min.Y),.05);
                    var mid=I((path[i]+path[i+1])*.5);
                    Assert.IsTrue(mid.X>b.Min.X&&mid.X<b.Max.X&&mid.Y>b.Min.Y&&mid.Y<b.Max.Y);
                }
                for(int x=0;x<50;x++)for(int y=0;y<50;y++){
                    double X=(x+.5)*1000,Y=(y+.5)*1000;
                    Assert.AreEqual(f.cells.Contains((x,y))?1:0,
                        bounds.Count(b=>X>b.Min.X&&X<b.Max.X&&Y>b.Min.Y&&Y<b.Max.Y));
                }
                // Selected first-axis family owns the whole corner. Every perpendicular
                // family run is trimmed between the adjacent first-axis runs.
                for(int i=1;i<legs;i+=2){
                    var b=bounds[i];
                    bool vertical=Math.Abs(I(path[i+1]).X-I(path[i]).X)<.001;
                    if(i+1<legs){
                        var next=bounds[i+1]; var prev=bounds[i-1];
                        var lo=vertical?b.Min.Y:b.Min.X;var hi=vertical?b.Max.Y:b.Max.X;
                        var pLo=vertical?prev.Min.Y:prev.Min.X;var pHi=vertical?prev.Max.Y:prev.Max.X;
                        var nLo=vertical?next.Min.Y:next.Min.X;var nHi=vertical?next.Max.Y:next.Max.X;
                        Assert.IsTrue((Math.Abs(lo-pHi)<.001&&Math.Abs(hi-nLo)<.001)||
                                      (Math.Abs(lo-nHi)<.001&&Math.Abs(hi-pLo)<.001));
                    }
                }
            }
        }

        [TestMethod]
        public void SolidRoomAndExtraHole_AreNotSilentlyDiagonalized()
        {
            var f=Fixture(4,false);
            var room=new Boundary2(new[]{P(0,0),P(40000,0),P(40000,40000),P(0,40000)});
            var hole=new Boundary2(new[]{P(4000,2200),P(5000,2200),P(5000,2600),P(4000,2600)});
            StringAssert.Contains(Assert.ThrowsException<InvalidOperationException>(()=>
                VxtPolylineDirectionPartitioner.Partition(room,f.path)).Message,"chia vùng thủ công");
            StringAssert.Contains(Assert.ThrowsException<InvalidOperationException>(()=>
                VxtPolylineDirectionPartitioner.Partition(f.outer,f.path,false,new[]{hole})).Message,"chia vùng thủ công");
        }
    }
}
