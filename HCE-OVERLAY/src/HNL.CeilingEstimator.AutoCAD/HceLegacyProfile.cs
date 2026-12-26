#nullable enable
using System;
using System.Globalization;
using HNL.CeilingEstimator.Core.Models;
namespace HNL.CeilingEstimator.AutoCAD
{
    // Per-DWG option storage: a closed Database does not retain palette state.
    // This is an AutoCAD adapter/view model only; protected DemtcEngine is unchanged.
    internal sealed class HceLegacyProfile
    {
        public int Family = 610;
        public string Module = "M";
        public string Priority = "S";
        public string Direction = "X";
        public string GridMode = "3";
        public bool SnapEnabled = true;
        public double Tolerance = 3.0;
        // 0-height and empty style preserve RC5.3.3 Table formatting unchanged.
        // These are presentation settings, not core tile/packing options.
        public string TableTextStyle = string.Empty;
        // Independent ACAD_TABLESTYLE selection; blank follows DWG CTABLESTYLE.
        public string CadTableStyle = string.Empty;
        // Blank preserves original current-layer behavior. These only govern new HCE output.
        public string LabelLayer = string.Empty;
        public string TableLayer = string.Empty;
        public double TableTextHeight = 0.0;
        // Legacy separate height for N/G/L labels placed in the CAD drawing.
        public double LabelTextHeight = 100.0;
        // Presentation-only, matching the original LISP cut list toggle/modes.
        public bool CutListEnabled = false;
        public string CutListMode = "S"; // S=summary; D=per-piece details

        public HceLegacyProfile Clone()
        {
            return (HceLegacyProfile)MemberwiseClone();
        }

        public DemtcOptions ToOptions()
        {
            var n = Family;
            if (n != 600 && n != 610) throw new InvalidOperationException("Invalid ceiling family");
            if (Module != "S" && Module != "D" && Module != "M")
                throw new InvalidOperationException("Invalid module");
            if (GridMode != "1" && GridMode != "2" && GridMode != "3")
                throw new InvalidOperationException("Invalid grid mode");
            if (Tolerance < 0 || Tolerance > 10 || double.IsNaN(Tolerance) || double.IsInfinity(Tolerance))
                throw new InvalidOperationException("Grid tolerance must be within 0..10mm");
            var isLongY = Direction == "Y";
            var longW = isLongY ? n : n * 2;
            var longH = isLongY ? n * 2 : n;
            var small = new StockSpec("S", n, n, n == 600 ? "595x595" : "605x605");
            var large = new StockSpec("D", longW, longH, n == 600 ? "595x1195" : "605x1210");
            var isMixed = Module == "M";
            var largeMain = Module == "D" || (isMixed && Priority == "D");
            return new DemtcOptions
            {
                GridWidth = largeMain ? longW : n,
                GridHeight = largeMain ? longH : n,
                SnapEnabled = SnapEnabled,
                SnapTolerance = Tolerance,
                AllowRotate90 = true,
                MixedMode = isMixed,
                MixedPrimary = largeMain ? MixedPrimaryMode.LargeMain : MixedPrimaryMode.SmallMain,
                // PackSingleStock always uses SmallStock; for a D-only mode it
                // must be the long board, not the default short board.
                SmallStock = Module == "D" ? large : small,
                LargeStock = large
            };
        }

        public string Summary()
        {
            var options = ToOptions();
            return "Lưới " + options.GridWidth.ToString("0", CultureInfo.InvariantCulture) +
                " × " + options.GridHeight.ToString("0", CultureInfo.InvariantCulture) +
                " mm | " + (Module == "M" ? "Kết hợp • " + (Priority == "D" ? "dài chính" : "ngắn chính") :
                 Module == "D" ? "Chỉ tấm dài" : "Chỉ tấm ngắn") +
                " | " + (GridMode == "3" ? "Theo Hatch" : GridMode == "2" ? "Chọn gốc/hướng" : "WCS 0,0");
        }
    }


    internal static class HceResourceNames
    {
        internal const string LabelLayer = "HNL_HCE_LABEL";
        internal const string TableLayer = "HNL_HCE_TABLE";
        internal const string TextStyle = "HNL_TEXT";
        internal const string TableStyle = "HNL_TABLE";
        // No dimension entity currently emitted by HCE: no unused DimStyle creation.
    }

    // Per-native-DWG session state. Managed Database wrappers are not suitable
    // as ConditionalWeakTable keys across Palette and command contexts.
    internal static class HceProfileSessionStore
    {
        private sealed class State
        {
            internal HceLegacyProfile Profile = new HceLegacyProfile();
            internal HceLegacyProfile? Queued;
        }
        private static readonly object Gate = new object();
        private static readonly System.Collections.Generic.Dictionary<IntPtr, State> ByNativeDb =
            new System.Collections.Generic.Dictionary<IntPtr, State>();
        private static State StateFor(IntPtr key)
        {
            if (key == IntPtr.Zero) throw new InvalidOperationException("Invalid HCE database key.");
            if (!ByNativeDb.TryGetValue(key, out var state))
            {
                state = new State();
                ByNativeDb.Add(key, state);
            }
            return state;
        }
        internal static HceLegacyProfile For(IntPtr key)
        {
            lock (Gate) return StateFor(key).Profile;
        }
        internal static void Queue(IntPtr key, HceLegacyProfile selected)
        {
            lock (Gate) StateFor(key).Queued = selected.Clone();
        }
        internal static bool IsQueued(IntPtr key)
        {
            lock (Gate) return StateFor(key).Queued != null;
        }
        internal static HceLegacyProfile Consume(IntPtr key, out bool fromPalette)
        {
            lock (Gate)
            {
                var state = StateFor(key);
                if (state.Queued != null)
                {
                    var result = state.Queued.Clone();
                    state.Queued = null;
                    fromPalette = true;
                    return result;
                }
                foreach (var other in ByNativeDb)
                    if (other.Key != key && other.Value.Queued != null)
                        throw new InvalidOperationException("HCECALC pending in another DWG.");
                fromPalette = false;
                return state.Profile.Clone();
            }
        }
        internal static void ClearQueued(IntPtr key)
        {
            lock (Gate)
                if (ByNativeDb.TryGetValue(key, out var state)) state.Queued = null;
        }
        internal static void Remove(IntPtr key)
        {
            lock (Gate) ByNativeDb.Remove(key);
        }
    }

}
