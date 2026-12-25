using System;
using System.Collections.Generic;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Layout;
using HNL.VXT.Core.Preview;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class VxtRegionOverlapGuardTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 R(double x,double y,double w,double h)
            =>new Boundary2(new[]{P(x,y),P(x+w,y),P(x+w,y+h),P(x,y+h)});
        private static List<List<Boundary2>> Holes(params Boundary2[] holes)
            =>new List<List<Boundary2>>{new List<Boundary2>(holes),new List<Boundary2>()};
        [TestMethod]
        public void PartialOverlapAndEqualExtentRejectedBeforePlanning()
        {
            var a=R(0,0,4000,4000);var b=R(2000,0,4000,4000);
            Assert.ThrowsException<InvalidOperationException>(()=>VxtRegionOverlapGuard.Validate(new[]{a,b},null));
            Assert.ThrowsException<InvalidOperationException>(()=>VxtRegionOverlapGuard.Validate(new[]{a,a},null));
            Assert.ThrowsException<InvalidOperationException>(()=>VxtMultiBoundaryPlanBuilder.Build(new[]{a,b},new VxtSettings(),new VxtLayoutContext()));
        }
        [TestMethod]
        public void AdjacentAndCornerTouchAreAllowed()
        {
            VxtRegionOverlapGuard.Validate(new[]{R(0,0,100,100),R(100,0,100,100),R(200,100,100,100)},null);
        }
        [TestMethod]
        public void IslandInHoleAllowedButSpanningHoleRejected()
        {
            var a=R(0,0,100,100);var hole=R(20,20,60,60);
            VxtRegionOverlapGuard.Validate(new[]{a,R(30,30,40,40)},Holes(hole));
            Assert.ThrowsException<InvalidOperationException>(()=>VxtRegionOverlapGuard.Validate(new[]{a,R(10,30,50,20)},Holes(hole)));
        }
        [TestMethod]
        public void ConcaveNotchWithInsideDisjointRegionAllowed()
        {
            var u=new Boundary2(new[]{P(0,0),P(100,0),P(100,100),P(70,100),P(70,20),P(30,20),P(30,100),P(0,100)});
            VxtRegionOverlapGuard.Validate(new[]{u,R(35,25,30,70)},null);
            Assert.ThrowsException<InvalidOperationException>(()=>VxtRegionOverlapGuard.Validate(new[]{u,R(25,25,40,70)},null));
        }
        [TestMethod]
        public void CrossingTrianglesWithNoInteriorVertexDetected()
        {
            // Opposing triangles intersect inside edges, not just vertices.
            var a=new Boundary2(new[]{P(0,0),P(100,0),P(50,100)});
            var b=new Boundary2(new[]{P(0,70),P(100,70),P(50,-30)});
            Assert.ThrowsException<InvalidOperationException>(()=>VxtRegionOverlapGuard.Validate(new[]{a,b},null));
        }
        [TestMethod]
        public void DiagonalSharedEdgeDoesNotOverlap()
        {
            var a=new Boundary2(new[]{P(0,0),P(100,0),P(100,100)});
            var b=new Boundary2(new[]{P(0,0),P(100,100),P(0,100)});
            VxtRegionOverlapGuard.Validate(new[]{a,b},null);
        }
    }
}
