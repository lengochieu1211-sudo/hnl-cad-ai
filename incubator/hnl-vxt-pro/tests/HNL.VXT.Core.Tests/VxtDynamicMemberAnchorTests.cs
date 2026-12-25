using System;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class VxtDynamicMemberAnchorTests
    {
        [TestMethod]
        public void CardinalShortcutDoesNotAcceptNearCardinal()
        {
            foreach (var angle in new[]{0.0, Math.PI/2, Math.PI, Math.PI*1.5, -Math.PI/2})
            {
                Assert.IsTrue(VxtDynamicMemberAnchor.IsExactCardinalAngle(angle));
                Assert.IsFalse(VxtDynamicMemberAnchor.IsExactCardinalAngle(angle+1e-10));
            }
            Assert.IsFalse(VxtDynamicMemberAnchor.IsExactCardinalAngle(Math.PI/4));
            Assert.IsFalse(VxtDynamicMemberAnchor.IsExactCardinalAngle(double.NaN));
        }

        [TestMethod]
        public void CenteredAndEndBasedMemberUseTranslationOnly()
        {
            Assert.IsTrue(VxtDynamicMemberAnchor.TryShift(-600,600,1200,out var shift));
            Assert.AreEqual(600,shift,1e-8);
            Assert.IsTrue(VxtDynamicMemberAnchor.VerifyEndpoints(-600,600,shift,1200));
            Assert.IsTrue(VxtDynamicMemberAnchor.TryShift(-1200,0,1200,out shift));
            Assert.AreEqual(1200,shift,1e-8);
            Assert.IsTrue(VxtDynamicMemberAnchor.VerifyEndpoints(-1200,0,shift,1200));
        }

        [TestMethod]
        public void PositiveOffsetAndConventionalZeroAnchorAreSupported()
        {
            Assert.IsTrue(VxtDynamicMemberAnchor.TryShift(40,1240,1200,out var shift));
            Assert.AreEqual(-40,shift,1e-8);
            Assert.IsTrue(VxtDynamicMemberAnchor.VerifyEndpoints(40,1240,shift,1200));
            Assert.IsTrue(VxtDynamicMemberAnchor.TryShift(0,1200,1200,out shift));
            Assert.AreEqual(0,shift,1e-8);
        }

        [TestMethod]
        public void WrongLengthOrUnverifiedEvaluationFailsClosed()
        {
            Assert.IsFalse(VxtDynamicMemberAnchor.TryShift(-600,605,1200,out _));
            Assert.IsFalse(VxtDynamicMemberAnchor.TryShift(double.NaN,600,1200,out _));
            Assert.IsFalse(VxtDynamicMemberAnchor.TryShift(1,0,1200,out _));
            Assert.IsFalse(VxtDynamicMemberAnchor.VerifyEndpoints(-600,600,599,1200));
            Assert.IsFalse(VxtDynamicMemberAnchor.VerifyEndpoints(-600,605,600,1200));
        }
    }
}
