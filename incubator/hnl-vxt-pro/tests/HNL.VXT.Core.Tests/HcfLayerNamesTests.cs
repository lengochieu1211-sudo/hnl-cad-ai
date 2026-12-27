using HNL.VXT.Core.Models;
using HNL.VXT.Core.Drafting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace HNL.VXT.Core.Tests
{
    [TestClass]
    public sealed class HcfLayerNamesTests
    {
        [TestMethod]
        public void ConcealedDefaultsAndExplicitLegacyNamesPreserveBlockDefinitions()
        {
            var s = new VxtSettings();
            Assert.AreEqual("HNL_TC_XC",s.MainLayer);
            Assert.AreEqual("HNL_TC_XP",s.FurringLayer);
            Assert.AreEqual("HNL_TC_TY",s.HangerLayer);
            Assert.AreEqual("HNL_TC_DIM",s.DimensionLayer);
            s.MainBlockName="Custom dynamic";
            HcfLayerNames.UseLegacyConcealed(s);
            Assert.AreEqual("AP_TC_THANH CHINH (KT)",s.MainLayer);
            Assert.AreEqual("AP_TC_THANH PHU (KT)",s.FurringLayer);
            Assert.AreEqual("Custom dynamic",s.MainBlockName);
            s.MainLayer="Custom-XC";
            Assert.AreEqual("Custom-XC",s.Clone().MainLayer);
            Assert.AreEqual("HNL_TC_XC",new VxtSettings().MainLayer);
        }
        [TestMethod]
        public void LayInDefaultsAndLegacyNamesRetainUserGeometry()
        {
            var s=new LayInCeilingSettings();
            Assert.AreEqual("HNL_TN_LUOI",s.HatchLayer);
            Assert.AreEqual("HNL_TN_TY",s.HangerLayer);
            Assert.AreEqual("HNL_TN_DIM",s.DimensionLayer);
            Assert.AreEqual("HNL_TN_DIEM_DAU",s.StartMarkerLayer);
            s.DrawHatch=false;s.GridSystem=LayInGridSystem.Module610x610;
            HcfLayerNames.UseLegacyLayIn(s);
            Assert.AreEqual("HNL-CF-LAYIN",s.HatchLayer);
            Assert.IsFalse(s.DrawHatch);
            Assert.AreEqual(LayInGridSystem.Module610x610,s.GridSystem);
            s.HatchLayer="Custom-grid";
            Assert.AreEqual("Custom-grid",s.Clone().HatchLayer);
        }
        [TestMethod]
        public void DraftRoleAndLayerIndexDefaultsAreSeparateAndCustomNamesSurvive()
        {
            var wall=new DraftSettings();
            Assert.AreEqual("HNL_VACH_C",wall.Layer(DraftKind.Stud));
            Assert.AreEqual("HNL_VACH_U",wall.Layer(DraftKind.Track));
            // User confirmed opening reinforcement shares primary C/U layers.
            var jamb=new DraftPath(new HNL.VXT.Core.Geometry.Point2[0],false,DraftKind.Opening,memberRole:DraftMemberRole.VerticalStud);
            var header=new DraftPath(new HNL.VXT.Core.Geometry.Point2[0],false,DraftKind.Opening,memberRole:DraftMemberRole.HorizontalTrack);
            Assert.AreEqual("HNL_VACH_C",wall.Layer(jamb.OutputKind));
            Assert.AreEqual("HNL_VACH_U",wall.Layer(header.OutputKind));
            var planJamb=new DraftPath(new HNL.VXT.Core.Geometry.Point2[0],false,DraftKind.Opening);
            Assert.AreEqual("HNL_VACH_C",wall.Layer(planJamb.OutputKind));
            wall.StudLayer="CUSTOM-C";wall.TrackLayer="CUSTOM-U";
            Assert.AreEqual("CUSTOM-C",wall.Clone().Layer(jamb.OutputKind));
            Assert.AreEqual("CUSTOM-U",wall.Clone().Layer(header.OutputKind));
            Assert.AreEqual("HNL_VACH_TAM_A_L01",wall.Layer(DraftKind.SheetA));
            Assert.AreEqual("HNL_VACH_TAM_B_L04",wall.Layer(DraftKind.SheetB,3));
            Assert.AreEqual("HNL_VACH_DIM",wall.Layer(DraftKind.Dimension));
            Assert.AreEqual("HNL_VACH_LO_MO",wall.Layer(DraftKind.OpeningSymbol));
            Assert.AreNotEqual(wall.Layer(DraftKind.SheetA),wall.Layer(DraftKind.SheetB));
            Assert.AreEqual((short)5,DraftColorPalette.DefaultAci(DraftKind.SheetA));
            Assert.AreEqual(DraftColorPalette.DefaultAci(DraftKind.SheetA),DraftColorPalette.DefaultAci(DraftKind.SheetB));
            Assert.AreEqual((short)7,DraftColorPalette.DefaultAci(DraftKind.OpeningSymbol));
            Assert.AreEqual((short)5,DraftColorPalette.DefaultAci(DraftKind.SheetCeiling));
            var tc=new DraftSettings{Mode=DraftMode.ConcealedSheets};
            Assert.AreEqual("HNL_TC_TAM_L01",tc.Layer(DraftKind.SheetCeiling));
            Assert.AreEqual("HNL_TC_TAM_DIM",tc.Layer(DraftKind.Dimension));
            tc.CeilingSheetLayer="HNL-TRAN-CHIM-TAM";tc.DimLayer="HNL-TAM-DIM";
            Assert.AreEqual("HNL-TRAN-CHIM-TAM-L1",tc.Clone().Layer(DraftKind.SheetCeiling));
            Assert.AreEqual("HNL-TAM-DIM",tc.Clone().Layer(DraftKind.Dimension));
        }
    }
}
