using System.Linq;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class VxtPointPickTopologyTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 Rect(double x,double y,double r,double t)=>new Boundary2(new[]{P(x,y),P(r,y),P(r,t),P(x,t)});
        [TestMethod]
        public void UnrelatedDrawingChangeDoesNotInvalidateIdenticalRetracedTopology()
        {
            var outer=Rect(0,0,10000,8000);
            var a=Rect(1000,1000,2000,2000);var b=Rect(5000,3000,6000,4000);
            Boundary2 Reverse(Boundary2 x)=>new Boundary2(x.Vertices.Reverse().Skip(1).Concat(x.Vertices.Reverse().Take(1)));
            Assert.IsTrue(VxtPointPickTopology.Equivalent(outer,new[]{a,b},Reverse(outer),new[]{Reverse(b),Reverse(a)}));
        }
        [TestMethod]
        public void ChangedOuterHoleOrMissingGeometryCannotRearm()
        {
            var outer=Rect(0,0,10000,8000);var hole=Rect(1000,1000,2000,2000);
            Assert.IsFalse(VxtPointPickTopology.Equivalent(outer,new[]{hole},Rect(0,0,10001,8000),new[]{hole}));
            Assert.IsFalse(VxtPointPickTopology.Equivalent(outer,new[]{hole},outer,new[]{Rect(1000,1000,2001,2000)}));
            Assert.IsFalse(VxtPointPickTopology.Equivalent(outer,new[]{hole},outer,new Boundary2[0]));
            Assert.IsFalse(VxtPointPickTopology.Equivalent(outer,new[]{hole},null,null));
            Assert.IsFalse(VxtPointPickTopology.Equivalent(outer,new[]{hole,hole},outer,new[]{hole,hole}));
        }
        [TestMethod]
        public void FallbackCannotHideContradictoryTraceButMayRecoverMissingIsland()
        {
            var outer=Rect(0,0,10000,8000);var a=Rect(1000,1000,2000,2000);var b=Rect(5000,3000,6000,4000);
            Assert.IsTrue(VxtPointPickTopology.TraceConsistent(outer,new[]{a},outer,new[]{a,b}));
            Assert.IsFalse(VxtPointPickTopology.TraceConsistent(outer,new[]{b},outer,new[]{a}));
            Assert.IsFalse(VxtPointPickTopology.TraceConsistent(null,new Boundary2[0],outer,new[]{a,b}));
            Assert.IsFalse(VxtPointPickTopology.TraceConsistent(Rect(0,0,9999,8000),new[]{a},outer,new[]{a,b}));
        }
    }
}
