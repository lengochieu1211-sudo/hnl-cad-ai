using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class VxtMemberFootprintSafetyTests
    {
        private static Point2 P(double x, double y) => new Point2(x, y);
        private static Boundary2 Rect(double x1,double y1,double x2,double y2) =>
            new Boundary2(new[]{P(x1,y1),P(x2,y1),P(x2,y2),P(x1,y2)});

        [TestMethod]
        public void GenuineLineLikeMemberOnBoundaryToRegionSeam_IsContained()
        {
            // Synthetic normalized witness using reported measured length and
            // outer clearance to region seam, not original drawing coordinates.
            const double length=3860.3607492261;
            var outer=Rect(-1000,0,1000,length+890.806518);
            Assert.IsTrue(VxtMemberFootprintSafety.IsSegmentContained(P(0,0),P(0,length),outer,null));
            Assert.IsTrue(VxtMemberFootprintSafety.IsSegmentContained(P(0,length),P(0,0),outer,null));
            Assert.IsFalse(VxtMemberFootprintSafety.IsSegmentContained(P(0,0),P(0,length),outer,
                new[]{Rect(-20,1000,20,1050)}));
            Assert.IsFalse(VxtMemberFootprintSafety.IsSegmentContained(P(0,0),P(0,length),outer,
                new[]{Rect(0,1000,20,1050)}),"line touching hole still rejected");
            Assert.IsFalse(VxtMemberFootprintSafety.IsSegmentContained(P(double.NaN,0),P(0,length),outer,null));
            Assert.IsFalse(VxtMemberFootprintSafety.IsSegmentContained(P(0,0),P(0,0),outer,null));
        }

        [TestMethod]
        public void GenuineLineLikeMemberRejectsConcaveGapDespiteInsideEndpoints()
        {
            var u = new Boundary2(new[]{P(0,0),P(100,0),P(100,100),P(70,100),P(70,30),P(30,30),P(30,100),P(0,100)});
            Assert.IsFalse(VxtMemberFootprintSafety.IsSegmentContained(P(10,50),P(90,50),u,null));
            Assert.IsTrue(VxtMemberFootprintSafety.IsSegmentContained(P(10,30),P(90,30),u,null));
        }

        [TestMethod]
        public void USlotRejectsMemberWhenCenterlineAndFourCornersAreInside()
        {
            var u = new Boundary2(new[]{P(0,0),P(100,0),P(100,100),P(70,100),P(70,30),P(30,30),P(30,100),P(0,100)});
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(Rect(10,24,90,32),u,null));
            Assert.IsTrue(VxtMemberFootprintSafety.IsContained(Rect(10,24,90,30),u,null),
                "Touching, without spilling, is allowed.");
        }

        [TestMethod]
        public void Xp35WidthNeedsClearanceBeyondCenterline()
        {
            var outer = new Boundary2(new[]{P(0,0),P(160,0),P(160,100),P(100,100),P(100,60),P(60,60),P(60,100),P(0,100)});
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(Rect(10,27.5,150,62.5),outer,null));
            Assert.IsTrue(VxtMemberFootprintSafety.IsContained(Rect(10,22.5,150,57.5),outer,null));
        }

        [TestMethod]
        public void ThinNotchRejectsEvenWithoutOutsideCornersOrEdgeMidpoints()
        {
            var u = new Boundary2(new[]{P(0,0),P(10,0),P(10,10),P(3.2,10),P(3.2,6),P(3,6),P(3,10),P(0,10)});
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(Rect(1,7,9,7.5),u,null));
        }

        [TestMethod]
        public void RotatedSlenderFootprintFitsWhereWorldAxisBoxDoesNot()
        {
            var outer = new Boundary2(new[]{P(0,0),P(60,0),P(60,60),P(20,60),P(20,40),P(0,40)});
            double c = Math.Sqrt(0.5);
            Func<double,double,Point2> q = (x,y) => P(30+c*(x-y),30+c*(x+y));
            var p = new Boundary2(new[]{q(-38,-1),q(38,-1),q(38,1),q(-38,1)});
            Assert.IsTrue(VxtMemberFootprintSafety.IsContained(p,outer,null));
            var b=p.GetBounds();
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(Rect(b.Min.X,b.Min.Y,b.Max.X,b.Max.Y),outer,null));
        }

        [TestMethod]
        public void HolesRejectCrossingContainedAndCoincidentButRemoteHoleIsSafe()
        {
            var outer=Rect(0,0,100,100);var member=Rect(10,10,90,15);
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(member,outer,new[]{Rect(40,8,50,18)}));
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(member,outer,new[]{Rect(40,11,50,13)}));
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(member,outer,new[]{Rect(40,15,50,18)}));
            Assert.IsTrue(VxtMemberFootprintSafety.IsContained(member,outer,new[]{Rect(40,25,50,28)}));
        }
    }
}
