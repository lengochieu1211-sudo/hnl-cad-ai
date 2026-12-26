using System;
using System.Linq;
using HNL.VXT.Core.Geometry;
using HNL.VXT.Core.Drafting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class DraftSourceSelectionTests
    {
        [TestMethod]
        public void WindowWithTwentyXpBoundaryAndDuplicateCountsOnlyTwentyAxes()
        {
            var filter=new DraftSourceSelection<int>(new[]{100});
            var selection=new[]{1}.Concat(Enumerable.Range(1,20)).Concat(new[]{100}).ToArray();
            CollectionAssert.AreEqual(Enumerable.Range(1,20).ToArray(),selection.Where(filter.Accept).ToArray());
            Assert.AreEqual(1,filter.AlreadyCaptured);
            Assert.AreEqual(1,filter.DuplicateInPick);
        }
        [TestMethod]
        public void HoleAndXpCannotBecomeBackingAndNewBackingIsUnique()
        {
            var prior=new[]{100,101,102,1,2};
            var filter=new DraftSourceSelection<int>(prior);
            var selection=new[]{100,101,102,1,2,31,31,32};
            CollectionAssert.AreEqual(new[]{31,32},selection.Where(filter.Accept).ToArray());
            Assert.AreEqual(5,filter.AlreadyCaptured);
            Assert.AreEqual(1,filter.DuplicateInPick);
        }
        [TestMethod]
        public void DistinctIdentityRemainsForShapeAndGeometryValidation()
        {
            var filter=new DraftSourceSelection<int>(new[]{10});
            CollectionAssert.AreEqual(new[]{11,12},new[]{10,11,12,11}.Where(filter.Accept).ToArray());
            // A distinct invalid block/axis is not swallowed by identity filtering.
            Assert.IsTrue(filter.Accept(99));
            var another=new DraftSourceSelection<int>(new[]{10});
            var ids=new[]{10,11,12,11}.Where(another.Accept).ToArray();
            // Distinct objects whose measured centerlines overlap with different endpoints
            // still fail the existing block-axis validator, exactly as before.
            var measured=ids.Select(id=>id==11
                ?new Segment2(new Point2(0,0),new Point2(0,1000))
                :new Segment2(new Point2(0,500),new Point2(0,1500)));
            Assert.ThrowsException<InvalidOperationException>(()=>ExplicitSupportAxisSet.Validate(measured));
        }
    }
}
