using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using HNL.VXT.UI.Appearance;
using HNL.VXT.UI.Controls;

namespace HNL.VXT.UI.Views
{
    /// <summary>
    /// Final user-facing typography pass for the AutoCAD palette.
    ///
    /// Rules:
    /// - Sentence/title case for section names; keep technical acronyms such as Dim/HNL/ACI/Cad.
    /// - One deterministic type scale for XAML and dynamically-created panels.
    /// - Section titles use the dynamic HNL accent so theme/accent changes stay synchronized.
    /// - Preserve the existing user TextScale preference (90/100/110/120%).
    ///
    /// This class changes presentation only. It never reads or mutates VxtSettings.
    /// </summary>
    public static class VxtPaletteTypography
    {
        private const double ProductTitleSize = 13.0;
        private const double SectionTitleSize = 12.0;
        private const double BodySize = 12.0;
        private const double PrimaryActionSize = SectionTitleSize;
        private const double HintSize = 11.0;
        private const double VersionSize = 10.5;

        // At 120% the original 27-DIP editor clips the bottom of Segoe UI
        // glyphs in the real WPF TextBox. Keep 100% compact, reserve extra
        // space for the font line, template padding and DPI rounding above it.
        internal static double EditorHeightForFont(double fontSize)
            => Math.Ceiling(27.0 + Math.Max(0.0, fontSize - BodySize) * 3.0);

        private static readonly Dictionary<string, string> SectionText =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                { "CẤU HÌNH", "Cấu hình" },
                { "PHẠM VI BỐ TRÍ", "Phạm vi bố trí" },
                { "XƯƠNG CHÍNH", "Xương chính" },
                { "XƯƠNG PHỤ", "Xương phụ" },
                { "TY TREO", "Ty treo" },
                { "NÉ THIẾT BỊ", "Né thiết bị" },
                { "NÉ THIẾT BỊ MEP", "Né MEP" },
                { "NÉ MEP", "Né MEP" },
                { "KÍCH THƯỚC Dim", "Kích thước" },
                { "KÍCH THƯỚC", "Kích thước" },
                { "CÀI ĐẶT LAYER & Dim", "Cài đặt Layer & Dim" },
                { "LAYER & Dim", "Layer & Dim" },
                { "LAYER & HIỂN THỊ", "Lớp và hiển thị" },
                { "LAYER & KIỂU NÉT", "Layer & kiểu nét" },
                { "XEM TRƯỚC TRÊN BẢN VẼ", "Xem trước" },
                { "XEM TRƯỚC", "Xem trước" },
                { "PHÂN TÍCH & KIỂM TRA LỖI", "Phân tích & kiểm tra lỗi" },
                { "KIỂM TRA BỐ TRÍ", "Kiểm tra bố trí" },
                { "GIAO DIỆN", "Giao diện" },
                { "CHẾ ĐỘ TỐI ƯU", "Chế độ tối ưu" },
                { "CHẨN ĐOÁN", "Chẩn đoán" }
            };

        public static void Apply(VxtPaletteView view)
        {
            if (view == null) return;

            // Normalize base metrics before Loaded. VxtPaletteEnhancer captures these metrics
            // and therefore keeps the user's live TextScale feature deterministic. Do not
            // rename section text yet because older runtime layout passes still locate cards by
            // their original captions during Loaded.
            ApplyNow(view, 1.0, normalizeSectionText: false);

            // Run after all layout/runtime polish passes. At this point it is safe to apply the
            // final user-facing captions and re-assert the common typography scale.
            view.Loaded += (sender, args) =>
            {
                view.Dispatcher.BeginInvoke(
                    new Action(() => ApplyNow(view, LoadTextScale(), normalizeSectionText: true)),
                    DispatcherPriority.ApplicationIdle);
            };
        }

        internal static void ReapplyPreferences(VxtPaletteView view)
        {
            ApplyNow(view, LoadTextScale(), normalizeSectionText: false);
        }

        private static void ApplyNow(VxtPaletteView view, double scale, bool normalizeSectionText)
        {
            // Match the AutoCAD Properties palette baseline: Segoe UI, 12 DIP at 100% text scale.
            // Keep the explicit HNL product-title hierarchy, but make all property labels/values
            // share one readable technical UI size.
            view.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            view.FontSize = BodySize * scale;
            var editorHeight = EditorHeightForFont(BodySize * scale);

            var sectionStyle = view.TryFindResource("SectionTitle") as Style;
            var sectionNumberStyle = view.TryFindResource("SectionNumber") as Style;
            var fieldStyle = view.TryFindResource("FieldLabel") as Style;
            var hintStyle = view.TryFindResource("HintText") as Style;
            var badgeStyle = view.TryFindResource("DomainBadgeText") as Style;
            var cardStyle = view.TryFindResource("SectionCard") as Style;
            var preferences = VxtUiPreferences.Load();
            // Keep the user's spacing choice while making both tabs deterministic.
            var rowGap = preferences.RowSpacing == "Thoáng" ? 8.0 :
                preferences.RowSpacing == "Tiêu chuẩn" ? 6.0 : 4.0;
            var cardGap = preferences.CardSpacing == "Thoáng" ? 9.0 :
                preferences.CardSpacing == "Tiêu chuẩn" ? 7.0 : 5.0;
            var primaryButtonStyle = view.TryFindResource("PrimaryButton") as Style;

            foreach (var node in Walk(view))
            {
                var text = node as TextBlock;
                if (text != null)
                {
                    if (normalizeSectionText)
                        NormalizeSectionText(text);

                    if (sectionStyle != null && ReferenceEquals(text.Style, sectionStyle))
                    {
                        text.FontSize = SectionTitleSize * scale;
                        text.FontWeight = FontWeights.SemiBold;
                        // Preserve the SectionTitle resource color (PrimaryText) and intentional
                        // AccentStrong overrides on highlighted headings. Do not paint all titles
                        // with an accent: both ceiling modes must follow identical style rules.
                    }
                    else if (sectionNumberStyle != null && ReferenceEquals(text.Style, sectionNumberStyle))
                    {
                        text.FontSize = 11.0 * scale;
                        text.FontWeight = FontWeights.SemiBold;
                    }
                    else if (badgeStyle != null && ReferenceEquals(text.Style, badgeStyle))
                    {
                        // XC/XP/Ty/DIM badges use smaller tokens; 12-DIP text can clip them.
                        text.FontSize = 10.0 * scale;
                    }
                    else if (fieldStyle != null && ReferenceEquals(text.Style, fieldStyle))
                    {
                        text.FontSize = BodySize * scale;
                    }
                    else if (hintStyle != null && ReferenceEquals(text.Style, hintStyle))
                    {
                        text.FontSize = HintSize * scale;
                    }
                    else if (string.Equals(text.Text, "Trần chìm", StringComparison.Ordinal) ||
                             string.Equals(text.Text, "Trần nổi", StringComparison.Ordinal))
                    {
                        // Navigation rail labels are rotated and cannot fit body-size text.
                        text.FontSize = 10.5 * scale;
                    }
                    else if (string.Equals(text.Text, "Ceiling Framing Pro", StringComparison.OrdinalIgnoreCase))
                    {
                        // Product/brand title uses natural sentence case; technical acronyms remain uppercase.
                        text.FontSize = ProductTitleSize * scale;
                        text.FontWeight = FontWeights.SemiBold;
                    }
                    else if (!string.IsNullOrWhiteSpace(text.Text) &&
                             text.Text.StartsWith("v7.", StringComparison.OrdinalIgnoreCase))
                    {
                        text.FontSize = VersionSize * scale;
                    }
                    else if (!string.IsNullOrWhiteSpace(text.Text) &&
                             !string.Equals(text.Text, "HNL Tool", StringComparison.Ordinal) &&
                             !string.Equals(text.Text, "Live", StringComparison.OrdinalIgnoreCase))
                    {
                        // Dynamic panels created in code-behind/runtime polish must not fall back
                        // to smaller ad-hoc font sizes. They follow the same Properties body size.
                        text.FontSize = BodySize * scale;
                    }

                    // Wrapped helper/status text follows the same line-height on both tabs.
                    if (text.TextWrapping != TextWrapping.NoWrap)
                    {
                        text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                        text.LineHeight = Math.Max(13.0, text.FontSize + 2.0);
                    }
                }

                var combo = node as ComboBox;
                if (combo != null)
                {
                    combo.FontSize = BodySize * scale;
                    combo.Height = editorHeight;
                    continue;
                }

                var textBox = node as TextBox;
                if (textBox != null)
                {
                    textBox.FontSize = BodySize * scale;
                    textBox.Height = editorHeight;
                    continue;
                }

                var numeric = node as HnlNumericBox;
                if (numeric != null)
                {
                    numeric.FontSize = BodySize * scale;
                    numeric.MinHeight = 27.0;
                    numeric.Height = editorHeight;
                    continue;
                }

                var check = node as CheckBox;
                if (check != null)
                {
                    check.FontSize = BodySize * scale;
                    continue;
                }

                var button = node as Button;
                if (button != null)
                {
                    // Only regular text buttons; do not grow the icon rail,
                    // compact switches or the settings close icon.
                    if (button.Content is string && button.Height >= 27.0 &&
                        button.Height <= EditorHeightForFont(BodySize * 1.3))
                    {
                        button.MinHeight = Math.Min(button.MinHeight, 27.0);
                        button.Height = editorHeight;
                    }
                    if (primaryButtonStyle != null && ReferenceEquals(button.Style, primaryButtonStyle))
                    {
                        button.FontSize = PrimaryActionSize * scale;
                        button.FontWeight = FontWeights.SemiBold;
                    }
                    else
                    {
                        button.FontSize = BodySize * scale;
                    }
                }
            }

            // One vertical rhythm across all three logical tabs and settings, including
            // star-width Draft rows, paired Min/Max rows and leading Dim checkboxes.
            // Do not rewrite columns, bindings, group headers, action grids or the rail.
            var secondarySwitchStyle = view.TryFindResource("SecondaryToggleSwitch") as Style;
            foreach (var node in Walk(view))
            {
                if (node is Border card && cardStyle != null && ReferenceEquals(card.Style, cardStyle))
                    card.Margin = new Thickness(card.Margin.Left, card.Margin.Top, card.Margin.Right, cardGap);

                if (!(node is Grid grid) || !(grid.Parent is StackPanel stack) ||
                    stack.Orientation != Orientation.Vertical || grid.RowDefinitions.Count > 1 ||
                    grid.ColumnDefinitions.Count < 2) continue;

                // A genuine property row contains a direct property label followed by one
                // or more real value editors. Headers (including header switches), full-width
                // action rows, rail and preview/status grids are intentionally excluded.
                TextBlock label = null;
                int labelColumn = -1;
                foreach (UIElement child in grid.Children)
                {
                    if (child is TextBlock text && (ReferenceEquals(text.Style, fieldStyle) ||
                        (text.Style != sectionStyle && text.Style != sectionNumberStyle &&
                         !string.Equals(text.Text, "Min", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(text.Text, "Max", StringComparison.OrdinalIgnoreCase))))
                    {
                        int column = Grid.GetColumn(text);
                        if (label == null || column < labelColumn) { label=text; labelColumn=column; }
                    }
                }
                if (label == null || labelColumn > 1) continue;
                bool valueEditor = false;
                CheckBox secondarySwitch = null;
                foreach (UIElement child in grid.Children)
                {
                    if (Grid.GetColumn(child) <= labelColumn) continue;
                    if (child is ComboBox || child is TextBox || child is HnlNumericBox)
                    {
                        valueEditor = true;
                        var editor=(FrameworkElement)child;
                        editor.VerticalAlignment=VerticalAlignment.Center;
                        editor.Margin=new Thickness(editor.Margin.Left,0,editor.Margin.Right,0);
                    }
                    else if (child is CheckBox check && secondarySwitchStyle != null &&
                             ReferenceEquals(check.Style, secondarySwitchStyle))
                        secondarySwitch = check;
                }
                if (valueEditor)
                {
                    grid.MinHeight = editorHeight + 2.0;
                    grid.Margin = new Thickness(grid.Margin.Left, 0, grid.Margin.Right, rowGap);
                    label.VerticalAlignment=VerticalAlignment.Center;
                    label.Margin=new Thickness(label.Margin.Left,0,label.Margin.Right,0);
                    label.TextWrapping=TextWrapping.Wrap;
                }
                else if (secondarySwitch != null && ReferenceEquals(label.Style, fieldStyle))
                {
                    // Compact secondary toggles keep their own comfortable six-DIP rhythm.
                    // A wrapping label can grow the row; the rail/primary switches are unchanged.
                    grid.MinHeight=18.0;
                    grid.Margin=new Thickness(grid.Margin.Left, 3, grid.Margin.Right, 3);
                    label.VerticalAlignment=VerticalAlignment.Center;
                    secondarySwitch.VerticalAlignment=VerticalAlignment.Center;
                }
            }
        }

        private static void NormalizeSectionText(TextBlock text)
        {
            if (text == null || string.IsNullOrEmpty(text.Text)) return;
            string replacement;
            if (SectionText.TryGetValue(text.Text, out replacement))
                text.Text = replacement;
        }

        private static double LoadTextScale()
        {
            var raw = VxtUiPreferences.Load().TextScale;
            if (string.IsNullOrWhiteSpace(raw)) return 1.0;

            raw = raw.Trim().TrimEnd('%');
            double percent;
            if (!double.TryParse(raw, out percent)) return 1.0;
            return Math.Max(0.8, Math.Min(1.3, percent / 100.0));
        }

        internal static IEnumerable<DependencyObject> Walk(DependencyObject root)
        {
            if (root == null) yield break;

            var seen = new HashSet<DependencyObject>();
            var queue = new Queue<DependencyObject>();
            queue.Enqueue(root);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (current == null || !seen.Add(current)) continue;
                yield return current;

                var panel = current as Panel;
                if (panel != null)
                {
                    foreach (UIElement child in panel.Children)
                        if (child != null) queue.Enqueue(child);
                }

                var decorator = current as Decorator;
                if (decorator != null && decorator.Child != null)
                    queue.Enqueue(decorator.Child);

                // TabControl does not inherit ContentControl; without visiting its Items,
                // typography reached neither concealed nor lay-in form consistently.
                // Visit logical TabItems even while one tab has no visual tree yet.
                var tabs = current as TabControl;
                if (tabs != null)
                {
                    foreach (var item in tabs.Items)
                    {
                        var tab = item as DependencyObject;
                        if (tab != null) queue.Enqueue(tab);
                    }
                }

                var headered = current as HeaderedContentControl;
                if (headered != null)
                {
                    var header = headered.Header as DependencyObject;
                    var content = headered.Content as DependencyObject;
                    if (header != null) queue.Enqueue(header);
                    if (content != null) queue.Enqueue(content);
                    continue;
                }

                var contentControl = current as ContentControl;
                if (contentControl != null)
                {
                    var content = contentControl.Content as DependencyObject;
                    if (content != null) queue.Enqueue(content);
                }
            }
        }
    }
}
