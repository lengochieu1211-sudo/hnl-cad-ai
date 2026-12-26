using System.Linq;
using HNL.VXT.Core.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class HcfDimStyleChoiceTests
    {
        [TestMethod]
        public void CurrentNamedAndCreateChoicesAreDistinct()
        {
            var options=HcfDimStyleChoice.Options(new[]{"Standard","Custom50"});
            Assert.IsTrue(options.Contains("Hiện hành"));
            Assert.IsTrue(options.Contains("Tạo HNL_DIM từ Hiện hành"));
            Assert.IsTrue(options.Contains("Tạo HNL_DIM từ Custom50"));
            Assert.AreEqual("",HcfDimStyleChoice.BaseName("Tạo HNL_DIM từ Hiện hành"));
            Assert.AreEqual("Custom50",HcfDimStyleChoice.BaseName("Tạo HNL_DIM từ Custom50"));
            Assert.IsFalse(HcfDimStyleChoice.IsCreate("Custom50"));
        }
        [TestMethod]
        public void ExistingHnlDimIsSelectableButCannotBeOverwrittenViaCreationChoice()
        {
            var options=HcfDimStyleChoice.Options(new[]{"Standard","hnl_dim","HNL_DIM"});
            Assert.AreEqual(1,options.Count(x=>string.Equals(x,"HNL_DIM",System.StringComparison.OrdinalIgnoreCase)));
            Assert.IsFalse(options.Any(HcfDimStyleChoice.IsCreate));
        }
    }
}
