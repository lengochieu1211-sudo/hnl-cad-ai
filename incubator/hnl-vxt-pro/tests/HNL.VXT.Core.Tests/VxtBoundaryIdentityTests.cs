using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class VxtBoundaryIdentityTests
    {
        private static Point2 P(double x,double y)=>new Point2(x,y);
        private static Boundary2 R(double x,double y,double w,double h)
            =>new Boundary2(new[]{P(x,y),P(x+w,y),P(x+w,y+h),P(x,y+h)});

        [TestMethod]
        public void EqualAreaAndBoundsWithOppositeNotches_AreNotSame()
        {
            var top=new Boundary2(new[]{P(0,0),P(100,0),P(100,100),P(70,100),P(70,30),P(30,30),P(30,100),P(0,100)});
            var bottom=new Boundary2(new[]{P(0,0),P(30,0),P(30,70),P(70,70),P(70,0),P(100,0),P(100,100),P(0,100)});
            Assert.IsFalse(VxtBoundaryIdentity.Equivalent(top,bottom));
            Assert.IsFalse(VxtBoundaryIdentity.ContainsDuplicate(new[]{top,bottom}));
        }

        [TestMethod]
        public void SameBoundary_ReversedAndCyclicStartWithExtraCollinearVertex()
        {
            var a=R(0,0,100,100);
            var b=new Boundary2(new[]{P(100,100),P(100,50),P(100,0),P(0,0),P(0,100),P(100,100)});
            Assert.IsTrue(VxtBoundaryIdentity.Equivalent(a,b));
            Assert.IsTrue(VxtBoundaryIdentity.ContainsDuplicate(new[]{a,b}));
            Assert.IsFalse(VxtBoundaryIdentity.Equivalent(a,R(0.02,0,100,100)));
        }

        [TestMethod]
        public void DuplicateDetectionDoesNotConfuseAdjacentRegions()
        {
            var a=R(0,0,100,100);var b=R(100,0,100,100);
            Assert.IsFalse(VxtBoundaryIdentity.ContainsDuplicate(new[]{a,b}));
            Assert.IsTrue(VxtBoundaryIdentity.ContainsDuplicate(new[]{a,b,a}));
        }

        [TestMethod]
        public void SameAreaMovedHole_IsNotSameSnapshot()
        {
            var a=R(10,10,20,20);var b=R(40,40,30,30);
            Assert.IsTrue(VxtBoundaryIdentity.SameSet(new[]{a,b},new[]{b,a}));
            Assert.IsFalse(VxtBoundaryIdentity.SameSet(new[]{a,b},new[]{R(11,10,20,20),b}));
            Assert.IsFalse(VxtBoundaryIdentity.SameSet(new[]{a,b},new[]{a,a}));
            Assert.IsFalse(VxtBoundaryIdentity.SameSet(new[]{a,b},new[]{b}));
        }

        [TestMethod]
        public void ShapeWithSameExtentAndAreaCannotMasqueradeAsCurrentLoop()
        {
            var l=new Boundary2(new[]{P(0,0),P(100,0),P(100,50),P(50,50),P(50,100),P(0,100)});
            var r=new Boundary2(new[]{P(0,0),P(100,0),P(100,100),P(50,100),P(50,50),P(0,50)});
            Assert.IsFalse(VxtBoundaryIdentity.Equivalent(l,r));
        }
    }
}
