using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Preview;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class OrthogonalStripDirectionTests
    {
        static Point2 P(double x,double y) => new Point2(x,y);
        static double Area(Boundary2 b) => Math.Abs(b.Vertices.Select((p,i) =>
            p.X*b.Vertices[(i+1)%b.Vertices.Count].Y-p.Y*b.Vertices[(i+1)%b.Vertices.Count].X).Sum()/2);
        static Boundary2 U(bool skew=false) => new Boundary2(new[] {P(0,0),P(1200,0),
            P(1200,3600),P(4800,3600),P(4800,0),P(6000,0),
            P(skew?6040:6000,4800),P(skew?-20:0,4800)});
        static Point2[] UPath => new[]{P(600,300),P(600,4200),P(5400,4200),P(5400,300)};

        [TestMethod]
        public void UAndSkewUKeepHorizontalCornerOwnership()
        {
            foreach (bool skew in new[]{false,true})
            foreach (bool reverse in new[]{false,true})
            {
                var b=U(skew);
                var path=reverse ? Enumerable.Reverse(UPath).ToArray() : UPath;
                var r=VxtPolylineDirectionPartitioner.Partition(b,path);
                Assert.AreEqual(3,r.Count);
                Assert.AreEqual(0,r[1].MainAngleDegrees,1e-6);
                Assert.AreEqual(3600,r[1].WorldBounds.MinY,1e-5);
                Assert.AreEqual(3600,r[0].WorldBounds.MaxY,1e-5);
                Assert.AreEqual(3600,r[2].WorldBounds.MaxY,1e-5);
                Assert.AreEqual(Area(b),r.Sum(x=>Area(x.RegionBoundary)),0.01);
                Assert.AreEqual(4800,r[1].WorldBounds.MaxY,1e-5);
            }
        }

        [TestMethod]
        public void LAndZCutAtReflexBoundaryRatherThanGuideBend()
        {
            var l=new Boundary2(new[]{P(0,0),P(1200,0),P(1200,3600),P(6000,3600),P(6000,4800),P(0,4800)});
            var lr=VxtPolylineDirectionPartitioner.Partition(l,new[]{P(600,300),P(600,4200),P(5700,4200)});
            Assert.AreEqual(3600,lr[0].WorldBounds.MaxY,1e-5);
            Assert.AreEqual(3600,lr[1].WorldBounds.MinY,1e-5);
            Assert.AreEqual(Area(l),lr.Sum(x=>Area(x.RegionBoundary)),0.01);
            var z=new Boundary2(new[]{P(0,3600),P(2400,3600),P(2400,0),P(6000,0),
                P(6000,1200),P(3600,1200),P(3600,4800),P(0,4800)});
            var zr=VxtPolylineDirectionPartitioner.Partition(z,new[]{P(300,4200),P(3000,4200),P(3000,600),P(5700,600)});
            Assert.AreEqual(3600,zr[0].WorldBounds.MinY,1e-5);
            Assert.AreEqual(3600,zr[1].WorldBounds.MaxY,1e-5);
            Assert.AreEqual(1200,zr[1].WorldBounds.MinY,1e-5);
            Assert.AreEqual(1200,zr[2].WorldBounds.MaxY,1e-5);
            Assert.AreEqual(Area(z),zr.Sum(x=>Area(x.RegionBoundary)),0.01);
        }

        [TestMethod]
        public void BuildURegionsRespectsIndependentMemberToggles()
        {
            var b=U();
            foreach (int mask in Enumerable.Range(1,15))
            {
                var c=new VxtLayoutContext();
                c.Regions.AddRange(VxtPolylineDirectionPartitioner.Partition(b,UPath));
                var s=new VxtSettings{MainDirection=MainDirectionMode.PolylinePath,
                    OptimizationMode=VxtOptimizationMode.Legacy, DrawMain=(mask&1)!=0,
                    DrawFurring=(mask&2)!=0, DrawHangers=(mask&4)!=0, AutoDimension=(mask&8)!=0,
                    DimMain=true,DimFurring=true,DimHanger=true,UseAvoidance=false,
                    MainMinSpacing=400,MainMaxSpacing=600,MainMinEdgeOffset=200,MainMaxEdgeOffset=300};
                var plan=new VxtPreviewPlanBuilder().Build(b,s,c);
                Assert.AreEqual(s.DrawMain,plan.MainSegmentCount>0);
                Assert.AreEqual(s.DrawFurring,plan.FurringSegmentCount>0);
                // Standalone Ty/DIM of existing CAD members is handled by native selection,
                // not synthesized in this Core planner.
                if (!s.DrawHangers || !s.DrawMain) Assert.AreEqual(0,plan.HangerCount);
                if (!s.AutoDimension) Assert.AreEqual(0,plan.DimensionSegmentCount);
                foreach(var line in plan.Lines.Where(x=>x.Kind==PreviewLineKind.Main||x.Kind==PreviewLineKind.Furring))
                for(int i=1;i<20;i++)
                {
                    var p=line.A+(line.B-line.A)*(i/20.0);
                    Assert.IsFalse(p.Y<3599.99 && p.X>1200.01 && p.X<4799.99);
                }
            }
        }
    }
}
