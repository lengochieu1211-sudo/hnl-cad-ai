using System;
using System.Windows;
using System.Windows.Media;
namespace HNL.CeilingEstimator.AutoCAD
{
    // Exact HCF f9969f9 theme and contrast policy; HCE-only preferences.
    internal static class HcePaletteAppearance
    {
        internal static void ApplyTheme(FrameworkElement view, HceUiPreferences preferences, bool hostDark)
        {
            var dark = preferences.ThemeMode == "Tối" ||
                       (preferences.ThemeMode == "Theo AutoCAD" && hostDark);

            view.Resources["AppBackground"] = Brush(dark ? "#1B1F23" : "#F3F6F8");
            view.Resources["CardBackground"] = Brush(dark ? "#252A30" : "#FFFFFF");
            view.Resources["CardBorder"] = Brush(dark ? "#3B424A" : "#D7E0E7");
            view.Resources["InputBackground"] = Brush(dark ? "#1E2328" : "#FFFFFF");
            view.Resources["InputBorder"] = Brush(dark ? "#4A535D" : "#C7D2DC");
            view.Resources["HoverBackground"] = Brush(dark ? "#323941" : "#EEF4F8");
            view.Resources["HeaderBackground"] = Brush(dark ? "#0B1118" : "#0F172A");
            view.Resources["Success"] = Brush("#22C55E");
            view.Resources["HceWarningText"] = Brush(dark?"#F1BE6A":"#7C4705");
            view.Resources["HceErrorText"] = Brush(dark?"#F87171":"#B91C1C");

            var primary = dark ? "#F1F5F9" : "#172033";
            var secondary = dark ? "#AEB8C4" : preferences.AppearanceKind == "Cổ điển" ? "#64748B" : "#43576B";
            switch (preferences.TextColor)
            {
                case "Sáng":
                    // A bright font on a light input is unreadable: keep theme contrast.
                    if (dark) { primary = "#F8FAFC"; secondary = "#CBD5E1"; }
                    break;
                case "Tối":
                    // A dark font on a dark input is unreadable: keep theme contrast.
                    if (!dark) { primary = "#172033"; secondary = "#475569"; }
                    break;
                case "Xanh HNL": primary = dark ? "#93C5FD" : "#1D4ED8"; secondary = preferences.AppearanceKind == "Cổ điển" ? (dark ? "#60A5FA" : "#3B82F6") : (dark ? "#93C5FD" : "#24548A"); break;
            }
            if (!dark && preferences.AppearanceKind != "Cổ điển" && preferences.TextColor != "Xanh HNL")
                secondary = "#43576B";
            view.Resources["PrimaryText"] = Brush(primary);
            view.Resources["SecondaryText"] = Brush(secondary);

            var accent = Accent(preferences.AccentColor, dark);
            view.Resources["Accent"] = Brush(accent.Strong);
            view.Resources["AccentStrong"] = Brush(accent.Strong);
            view.Resources["PrimaryActionText"] = ContrastingText(accent.Strong);
            view.Resources["PrimaryHoverText"] = ContrastingText(dark ? "#323941" : "#EEF4F8");
            view.Resources["AccentSoft"] = Brush(accent.Soft);
            view.Resources["AccentBorder"] = Brush(accent.Border);
            HcePaletteMaterials.Apply(view, preferences.AppearanceKind, dark, accent.Strong);
        }

        internal static SolidColorBrush ContrastingText(string background)
        {
            var color = (Color)ColorConverter.ConvertFromString(background);
            var luminance = .2126 * LinearChannel(color.R) + .7152 * LinearChannel(color.G)
                + .0722 * LinearChannel(color.B);
            // Choose the larger contrast ratio against white or black.
            return Brush((luminance + .05) / .05 >= 1.05 / (luminance + .05) ? "#000000" : "#FFFFFF");
        }

        private static double LinearChannel(byte channel)
        {
            var s = channel / 255.0;
            return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4);
        }

        private static TupleColor Accent(string name, bool dark)
        {
            switch (name)
            {
                case "Cyan": return new TupleColor("#22D3EE", dark ? "#12343B" : "#ECFEFF", dark ? "#155E75" : "#A5F3FC");
                case "Xanh lá": return new TupleColor("#22C55E", dark ? "#153622" : "#F0FDF4", dark ? "#166534" : "#BBF7D0");
                case "Tím": return new TupleColor("#A855F7", dark ? "#2D1B3D" : "#FAF5FF", dark ? "#6B21A8" : "#E9D5FF");
                case "Cam": return new TupleColor("#F97316", dark ? "#3B2415" : "#FFF7ED", dark ? "#9A3412" : "#FED7AA");
                default: return new TupleColor(dark ? "#38BDF8" : "#0284C7", dark ? "#102F3E" : "#EAF8FE", dark ? "#155E75" : "#BAE6FD");
            }
        }

        private sealed class TupleColor
        {
            public TupleColor(string strong, string soft, string border) { Strong = strong; Soft = soft; Border = border; }
            public string Strong { get; }
            public string Soft { get; }
            public string Border { get; }
        }
        private static SolidColorBrush Brush(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
}
