using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace HNL.VXT.UI.Appearance
{
    // Lightweight vector materials. No DWM/acrylic/window transparency, blur shaders,
    // native CAD capture, GPU-dependent interop, or persistent drawing modifications.
    // The classic material retains the old solid brushes and corner radii exactly.
    internal static class VxtPaletteMaterials
    {
        internal sealed class Material
        {
            internal readonly string AppTop, AppBottom, CardTop, CardBottom, InputTop, InputBottom,
                Border, InputBorder, Hover, HeaderTop, HeaderBottom, ScrollThumb;
            internal readonly double CardRadius, ControlRadius, RailRadius;
            internal Material(string appTop, string appBottom, string cardTop, string cardBottom,
                string inputTop, string inputBottom, string border, string inputBorder, string hover,
                string headerTop, string headerBottom, string scrollThumb,
                double cardRadius = 7, double controlRadius = 5, double railRadius = 6)
            {
                AppTop = appTop; AppBottom = appBottom; CardTop = cardTop; CardBottom = cardBottom;
                InputTop = inputTop; InputBottom = inputBottom; Border = border; InputBorder = inputBorder;
                Hover = hover; HeaderTop = headerTop; HeaderBottom = headerBottom; ScrollThumb = scrollThumb;
                CardRadius = cardRadius; ControlRadius = controlRadius; RailRadius = railRadius;
            }
        }

        internal static Material Resolve(string kind, bool dark)
        {
            switch (kind)
            {
                case "Liquid Glass":
                    return dark
                        ? new Material("#193044", "#14212E", "#304A5C", "#21313F", "#293F50", "#1B2734", "#4B6679", "#496275", "#34495C", "#304557", "#1E3040", "#7895A7", 8, 6, 7)
                        : new Material("#DCECF7", "#C8DCEB", "#F3FAFF", "#DCEAF5", "#FFFFFF", "#E7F1F8", "#A7C5DA", "#97B4CA", "#D2E8F6", "#E9F5FD", "#D0E4F2", "#799CB7", 8, 6, 7);
                case "Liquid Glass Premium":
                    return dark
                        ? new Material("#1E2B39", "#171F29", "#2D3946", "#222B35", "#26323E", "#1B242E", "#405261", "#405160", "#35424F", "#273542", "#1A2631", "#657D8C")
                        : new Material("#E1EDF6", "#D1E1EE", "#F6FAFD", "#E3EDF5", "#FFFFFF", "#EAF2F7", "#B5CAD9", "#A7C0D1", "#DDECF7", "#EDF5FB", "#D6E6F1", "#829EAF");
                case "Titanium Graphite":
                    return dark
                        ? new Material("#252A31", "#1B1E24", "#353B44", "#272C33", "#2D323A", "#21252B", "#48505B", "#474E58", "#3B444E", "#313840", "#252930", "#758493", 7, 5, 6)
                        : new Material("#D8DFE7", "#C7D0DA", "#F1F4F7", "#DCE3EB", "#FAFCFE", "#E8EEF3", "#ABB9C6", "#A0AEBC", "#D5E1EC", "#E9EDF2", "#D4DDE6", "#8297A8", 7, 5, 6);
                case "Frosted Light":
                    return dark
                        ? new Material("#263646", "#1B2532", "#384858", "#293543", "#303D4A", "#222D38", "#506276", "#52667A", "#405369", "#38495A", "#273543", "#899EAF", 8, 6, 7)
                        : new Material("#DCE6EF", "#CCDCE9", "#F7FAFC", "#E0EAF2", "#FFFFFF", "#EEF4F8", "#B8CCDB", "#A6BFD0", "#D6EAF7", "#F0F6FA", "#D9E6EF", "#819BAF", 8, 6, 7);
                default:
                    return null;
            }
        }

        internal static void Apply(FrameworkElement view, string kind, bool dark, string accent)
        {
            var material = Resolve(kind, dark);
            view.Resources["SectionCornerRadius"] = new CornerRadius(material?.CardRadius ?? 6);
            view.Resources["FlattenedSectionCornerRadius"] = new CornerRadius(material?.CardRadius ?? 2);
            view.Resources["ControlCornerRadius"] = new CornerRadius(material?.ControlRadius ?? 4);
            view.Resources["RailCornerRadius"] = new CornerRadius(material?.RailRadius ?? 5);
            view.Resources["PrimaryActionBackground"] = Solid(accent);
            view.Resources["GlassMaterialActive"] = material != null;
            var stableScroll = kind == "Liquid Glass" || kind == "Liquid Glass Premium";
            view.Resources["LiquidGlassScrollStable"] = stableScroll;
            if (!stableScroll && HNL.VXT.UI.Views.VxtPaletteView.GetSuppressScrollHover(view))
                HNL.VXT.UI.Views.VxtPaletteView.SetSuppressScrollHover(view, false);
            view.Resources["GlassScrollTrack"] = Solid(dark ? "#202932" : "#D9E6EF");
            view.Resources["GlassScrollThumb"] = Solid(dark ? "#72889B" : "#819BAF");
            if (material == null)
            {
                var baseAccent=Parse(accent);
                var backgrounds=dark?new[]{Parse("#1B1F23"),Parse("#252A30"),Parse("#1E2328")}:
                    new[]{Parse("#F3F6F8"),Parse("#FFFFFF")};
                var readable=baseAccent;
                for(int i=0;i<=20;i++){
                    readable=Blend(baseAccent,dark?Colors.White:Colors.Black,i/20.0);
                    bool all=true;foreach(var background in backgrounds)if(Contrast(readable,background)<4.5){all=false;break;}
                    if(all)break;
                }
                var accentBrush=new SolidColorBrush(readable);accentBrush.Freeze();view.Resources["AccentStrong"]=accentBrush;
                return;
            }
            view.Resources["AppBackground"] = Gradient(material.AppTop, material.AppBottom);
            view.Resources["CardBackground"] = Gradient(material.CardTop, material.CardBottom);
            view.Resources["InputBackground"] = Gradient(material.InputTop, material.InputBottom);
            view.Resources["CardBorder"] = Solid(material.Border);
            view.Resources["InputBorder"] = Solid(material.InputBorder);
            view.Resources["HoverBackground"] = Solid(material.Hover);
            view.Resources["HeaderBackground"] = Gradient(material.HeaderTop, material.HeaderBottom);
            view.Resources["GlassScrollTrack"] = Solid(material.AppBottom);
            view.Resources["GlassScrollThumb"] = Solid(material.ScrollThumb);
            view.Resources["PrimaryHoverText"] = HNL.VXT.UI.Views.VxtPaletteEnhancer.ContrastingText(material.Hover);
            // Accent colors are still the user's configured HNL palette. For the primary
            // button, use a restrained highlight only when both stops preserve text contrast.
            var baseColor = Parse(accent);
            // Accent text and focus borders remain readable on every material.
            var accessible = baseColor;
            var surfaces = new[] { Parse(material.AppTop), Parse(material.AppBottom),
                Parse(material.CardTop), Parse(material.CardBottom), Parse(material.InputTop), Parse(material.InputBottom) };
            for (int i = 0; i <= 20; i++)
            {
                accessible = Blend(baseColor, dark ? Colors.White : Colors.Black, i / 20.0);
                bool all = true;
                foreach (var surface in surfaces)
                    if (Contrast(accessible, surface) < 4.5) { all = false; break; }
                if (all) break;
            }
            var readableAccent = new SolidColorBrush(accessible); readableAccent.Freeze();
            view.Resources["AccentStrong"] = readableAccent;
            var light = Blend(baseColor, Colors.White, .09);
            var shade = Blend(baseColor, Colors.Black, .06);
            var foreground = HNL.VXT.UI.Views.VxtPaletteEnhancer.ContrastingText(accent).Color;
            if (Contrast(foreground, light) >= 4.5 && Contrast(foreground, shade) >= 4.5)
                view.Resources["PrimaryActionBackground"] = Gradient(light, shade);
        }

        private static float Channel(byte value)
        {
            var s = value / 255f;
            return s <= .04045f ? s / 12.92f : (float)Math.Pow((s + .055f) / 1.055f, 2.4f);
        }
        private static double Luminance(Color c)
            => .2126 * Channel(c.R) + .7152 * Channel(c.G) + .0722 * Channel(c.B);
        private static double Contrast(Color a, Color b)
        {
            var x = Luminance(a); var y = Luminance(b);
            return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
        }
        private static Color Blend(Color a, Color b, double amount)
            => Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * amount),
                (byte)Math.Round(a.G + (b.G - a.G) * amount), (byte)Math.Round(a.B + (b.B - a.B) * amount));
        private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        private static SolidColorBrush Solid(string hex)
        {
            var b = new SolidColorBrush(Parse(hex)); b.Freeze(); return b;
        }
        private static LinearGradientBrush Gradient(string top, string bottom) => Gradient(Parse(top), Parse(bottom));
        private static LinearGradientBrush Gradient(Color top, Color bottom)
        {
            var b = new LinearGradientBrush(top, bottom, new Point(.0, .0), new Point(.0, 1.0));
            b.Freeze();
            return b;
        }

        internal static void RefreshScrollBar(ScrollBar bar)
        {
            if (bar == null || bar.Orientation != Orientation.Vertical) return;
            var glass = bar.TryFindResource("GlassMaterialActive") is bool enabled && enabled;
            var template = bar.TryFindResource("GlassVerticalScrollTemplate") as ControlTemplate;
            if (glass && template != null)
            {
                if (!ReferenceEquals(bar.Template, template)) bar.SetCurrentValue(Control.TemplateProperty, template);
            }
            else if (template != null && ReferenceEquals(bar.Template, template))
            {
                // Restore the host's default template for the classic material.
                bar.ClearValue(Control.TemplateProperty);
            }
        }

        internal static void RefreshScrollBars(DependencyObject root)
        {
            if (!(root is Visual)) return;
            if (root is ScrollBar bar) RefreshScrollBar(bar);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                RefreshScrollBars(VisualTreeHelper.GetChild(root, i));
        }
    }
}
