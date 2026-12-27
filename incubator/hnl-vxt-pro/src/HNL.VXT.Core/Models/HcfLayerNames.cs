using System;
using System.Globalization;

namespace HNL.VXT.Core.Models
{
    // Output defaults only. Existing drawing names and block-internal markers are not migrated.
    public static class HcfLayerNames
    {
        public const string TcMain = "HNL_TC_XC";
        public const string TcFurring = "HNL_TC_XP";
        public const string TcHanger = "HNL_TC_TY";
        public const string TcDim = "HNL_TC_DIM";
        public const string TcSheet = "HNL_TC_TAM";
        public const string TcSheetDim = "HNL_TC_TAM_DIM";
        public const string TnGrid = "HNL_TN_LUOI";
        public const string TnHanger = "HNL_TN_TY";
        public const string TnDim = "HNL_TN_DIM";
        public const string TnStart = "HNL_TN_DIEM_DAU";
        public const string WallStud = "HNL_VACH_C";
        public const string WallTrack = "HNL_VACH_U";
        public const string WallOpening = "HNL_VACH_GIA_CO";
        public const string WallOpeningSymbol = "HNL_VACH_LO_MO";
        public const string WallReturnSheet = "HNL_VACH_TAM_HOI";
        public const string WallSheetA = "HNL_VACH_TAM_A";
        public const string WallSheetB = "HNL_VACH_TAM_B";
        public const string WallDim = "HNL_VACH_DIM";

        // Custom names retain the historical -L1 suffix. Canonical names use _L01.
        public static string SheetLayer(string baseName, int zeroBasedLayer)
        {
            var canonical = string.Equals(baseName, TcSheet, StringComparison.OrdinalIgnoreCase)
                || string.Equals(baseName, WallSheetA, StringComparison.OrdinalIgnoreCase)
                || string.Equals(baseName, WallSheetB, StringComparison.OrdinalIgnoreCase);
            return baseName + (canonical ? "_L" : "-L") + (zeroBasedLayer + 1).ToString(canonical ? "D2" : "D", CultureInfo.InvariantCulture);
        }

        // Explicit old-output preset; does not rename or rewrite any drawing layer.
        public static void UseLegacyConcealed(VxtSettings s)
        {
            s.MainLayer = "AP_TC_THANH CHINH (KT)";
            s.FurringLayer = "AP_TC_THANH PHU (KT)";
            s.HangerLayer = "AP_TC_DIEM TY (KT)";
            s.DimensionLayer = "AP_TC_DIM (KT)";
        }
        public static void UseLegacyLayIn(LayInCeilingSettings s)
        {
            s.HatchLayer = "HNL-CF-LAYIN";
            s.HangerLayer = "HNL-CF-HANGER";
            s.DimensionLayer = "HNL-CF-DIM";
            s.StartMarkerLayer = "HNL-CF-START";
        }
    }
}
