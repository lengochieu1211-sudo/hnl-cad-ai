using System;
using HNL.VXT.Core.Geometry;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class PointPickIdentityTests
    {
        [TestMethod]
        public void FreshManagedWrapperOfSameDocumentAndNativeDatabase_Matches()
        {
            var doc=new object();
            var wrapperA=new object(); var wrapperB=new object();
            Assert.IsFalse(ReferenceEquals(wrapperA,wrapperB));
            var native=new IntPtr(1234);
            Assert.IsTrue(VxtPointPickIdentity.Matches(doc,doc,native,native,true));
        }

        [TestMethod]
        public void DifferentDocumentOrNativeDatabaseOrTable_Rejects()
        {
            var doc=new object(); var otherDoc=new object();
            var native=new IntPtr(1234); var otherNative=new IntPtr(5678);
            Assert.IsFalse(VxtPointPickIdentity.Matches(doc,otherDoc,native,native,true));
            Assert.IsFalse(VxtPointPickIdentity.Matches(doc,doc,native,otherNative,true));
            Assert.IsFalse(VxtPointPickIdentity.Matches(doc,doc,native,native,false));
            Assert.IsFalse(VxtPointPickIdentity.Matches(doc,doc,IntPtr.Zero,IntPtr.Zero,true));
            Assert.IsFalse(VxtPointPickIdentity.Matches(null,null,native,native,true));
            Assert.IsFalse(VxtPointPickIdentity.Matches(doc,null,native,native,true));
        }
    }
}
