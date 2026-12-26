using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class VxtMemberWarningPolicyTests
    {
        [TestMethod]
        public void ObliqueEdge_Requires15mmNotContactTolerance()
        {
            var boundary=new Boundary2(new[]{new Point2(0,0),new Point2(1000,0),
                new Point2(1100,100),new Point2(0,100)});
            Boundary2 Member(double end)=>new Boundary2(new[]{ new Point2(.05,35),
                new Point2(end,35),new Point2(end,65),new Point2(.05,65) });
            // Preview ends at (1050,50), finite profile +/−15mm.
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(Member(1050-.05),boundary,null));
            Assert.IsTrue(VxtMemberFootprintSafety.IsContained(Member(1035),boundary,null));
            Assert.IsTrue(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(1050,1050,-15,15,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(1050,1035,-15,15,0,0));
        }

        [TestMethod]
        public void ReportedMemberLengthAndSlope_FiniteProfileBeyondContactFit()
        {
            // Reconstructed local trapezoid from the reported segment's measured
            // length and intersecting end-edge slope, not original drawing coordinates.
            const double length=7962.992585202362;
            const double slope=.7968162;
            var boundary=new Boundary2(new[]{new Point2(0,-30), new Point2(length+30*slope,-30),
                new Point2(length-30*slope,30),new Point2(0,30)});
            Boundary2 Member(double inset)=>new Boundary2(new[]{new Point2(.05,-15),
                new Point2(length-inset,-15),new Point2(length-inset,15),new Point2(.05,15)});
            Assert.IsFalse(VxtMemberFootprintSafety.IsContained(Member(.05),boundary,null));
            Assert.IsTrue(VxtMemberFootprintSafety.IsContained(Member(15*slope+.001),boundary,null));
            Assert.IsTrue(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(length,length,-15,15,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(length,length-15*slope,-15,15,0,0));
        }

        [TestMethod]
        public void WarningDoesNotCertifyInvalidNativeGeometry()
        {
            Assert.IsTrue(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(7962.993,7962.993,0,0,0,0),
                "Finite zero transverse span may be retained only as an unverified footprint warning.");
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(7962.993,7963.2,-15,15,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(7962.993,double.NaN,-15,15,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(7962.993,7962.993,-15,double.PositiveInfinity,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(7962.993,7962.993,50000,50015,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsBoundedAlignedGeometry(7962.993,7962.993,15,-15,0,0));
            Assert.IsFalse(VxtMemberWarningPolicy.IsFiniteOrdered(0,double.NaN));
            Assert.IsFalse(VxtMemberWarningPolicy.IsFiniteOrdered(0,double.PositiveInfinity));
        }
    }
}
