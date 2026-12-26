using HNL.VXT.Core.Utilities;
using Microsoft.VisualStudio.TestTools.UnitTesting;
namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class HcfDecimalFormatTests
    {
        [TestMethod]
        public void CadSeparatorControlsDisplayOnly()
        {
            Assert.AreEqual("12,5",HcfDecimalFormat.Format(12.5,","));
            Assert.AreEqual("12.5",HcfDecimalFormat.Format(12.5,"."));
            Assert.AreEqual("406,67",HcfDecimalFormat.Format(1220.0/3,","));
            Assert.AreEqual("406.67",HcfDecimalFormat.Format(1220.0/3,"."));
        }
        [TestMethod]
        public void DraftFormulaAndLayersPreserveExactSyntaxApartFromSeparator()
        {
            Assert.AreEqual("1220/3",HcfDecimalFormat.ReformatExpression("1220/3",","));
            Assert.AreEqual("12,7;9,5",HcfDecimalFormat.ReformatExpression("12.7;9.5",",",true));
            Assert.AreEqual("12.7;9.5",HcfDecimalFormat.ReformatExpression("12,7;9,5",".",true));
            Assert.AreEqual("1,234.5",HcfDecimalFormat.ReformatExpression("1,234.5",","));
            Assert.AreEqual(".",HcfDecimalFormat.Normalize(null));
        }
    }
}
