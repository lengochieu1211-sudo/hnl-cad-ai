using Microsoft.VisualStudio.TestTools.UnitTesting;
using HNL.VXT.Core.Compatibility;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public class LegacyArrayContractTests
    {
        [TestMethod]
        public void LegacyEmptyArray_MatchesFrameworkCacheSemantics()
        {
            var first = LegacyArray.Empty<double>();
            Assert.AreEqual(0, first.Length);
            Assert.AreSame(first, LegacyArray.Empty<double>());
            Assert.AreEqual(0, LegacyArray.Empty<string>().Length);
            Assert.AreSame(LegacyArray.Empty<string>(), LegacyArray.Empty<string>());
        }
    }
}
