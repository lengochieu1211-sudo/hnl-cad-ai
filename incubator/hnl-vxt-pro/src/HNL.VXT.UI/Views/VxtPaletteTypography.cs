using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Data;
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

            // One common standard-line rhythm, whether a line has an input, a
            // checkbox/switch, read-only value or ordinary action. Header/title,
            // separators, and multiline explanatory/diagnostic content stay flexible.
            // The switch glyph itself stays compact; its line matches an editor line.
            var rowHeight = editorHeight + 2.0;
            var labelWidth = preferences.ColumnSpacing == "Thoáng" ? 142.0 : preferences.ColumnSpacing == "Gọn" ? 118.0 : 130.0;
            var valueInset = preferences.ColumnSpacing == "Thoáng" ? 2.0 : preferences.ColumnSpacing == "Gọn" ? 0.0 : 1.0;
            var primaryCreateStyle = view.TryFindResource("PrimaryCreateButton") as Style;
            var primaryToggleStyle = view.TryFindResource("ToggleSwitch") as Style;
            foreach (var node in Walk(view))
            {
                if (node is Border card && cardStyle != null && ReferenceEquals(card.Style, cardStyle))
                    card.Margin = new Thickness(card.Margin.Left, card.Margin.Top, card.Margin.Right, cardGap);

                if(node is FrameworkElement marked && IsStandardFormRow(marked))marked.ClearValue(StandardFormRowProperty);
                if (!(node is FrameworkElement element) || !(element.Parent is StackPanel stack) ||
                    stack.Orientation != Orientation.Vertical) continue;

                if (element is Grid grid && grid.RowDefinitions.Count <= 1 &&
                    grid.ColumnDefinitions.Count >= 2)
                {
                    // A numbered title can itself own a real editor (e.g. Cấu hình
                    // preset above Chế độ tối ưu). It must use exactly the same value
                    // column and inset as the ordinary sibling, not its old XAML width.
                    bool hasHeading = grid.Children.OfType<FrameworkElement>().Any(child=>HasSectionHeading(child,sectionStyle,sectionNumberStyle));
                    if (hasHeading)
                    {
                        var headerEditor=grid.Children.OfType<FrameworkElement>().FirstOrDefault(child=>
                            Grid.GetColumn(child)>0&&(child is ComboBox||child is TextBox||child is HnlNumericBox));
                        if(headerEditor!=null && grid.Children.OfType<FrameworkElement>()
                            .Any(child=>Grid.GetColumn(child)==0&&HasSectionHeading(child,sectionStyle,sectionNumberStyle)))
                        {
                            grid.MinHeight=rowHeight;
                            grid.Margin=new Thickness(grid.Margin.Left,0,grid.Margin.Right,rowGap);
                            AlignPropertyColumns(grid,0,labelWidth);
                            foreach(var editor in grid.Children.OfType<FrameworkElement>()
                                .Where(child=>child is ComboBox||child is TextBox||child is HnlNumericBox))
                                AlignValueEditor(editor,valueInset);
                            MarkStandardFormRow(grid);
                        }
                        continue;
                    }

                    TextBlock label = null;
                    int labelColumn = -1;
                    foreach (UIElement child in grid.Children)
                    {
                        if (child is TextBlock text && (ReferenceEquals(text.Style, fieldStyle) ||
                            (!ReferenceEquals(text.Style, hintStyle) && !ReferenceEquals(text.Style, badgeStyle) &&
                             !string.Equals(text.Text, "Min", StringComparison.OrdinalIgnoreCase) &&
                             !string.Equals(text.Text, "Max", StringComparison.OrdinalIgnoreCase))))
                        {
                            int column = Grid.GetColumn(text);
                            if (label == null || column < labelColumn) { label=text; labelColumn=column; }
                        }
                    }
                    bool valueEditor = false, hasCheck = false, hasReadOnlyValue = false, hasAction = false;
                    bool actionOnly = grid.Children.Count > 0;
                    foreach (UIElement child in grid.Children)
                    {
                        if (child is ComboBox || child is TextBox || child is HnlNumericBox)
                        {
                            if (label != null && labelColumn <= 1 && Grid.GetColumn(child) > labelColumn)
                                valueEditor = true;
                        }
                        if (child is CheckBox check && !ReferenceEquals(check.Style,primaryToggleStyle))
                            hasCheck=true; // leading checkbox is also valid, e.g. DIM rows
                        if (child is TextBlock value && label!=null && value!=label &&
                            Grid.GetColumn(value)>labelColumn && ReferenceEquals(label.Style,fieldStyle) &&
                            !ReferenceEquals(value.Style,hintStyle))
                            hasReadOnlyValue=true;
                        if (child is Button button && button.Content is string &&
                            !ReferenceEquals(button.Style,primaryButtonStyle) &&
                            !ReferenceEquals(button.Style,primaryCreateStyle)) hasAction=true;
                        else actionOnly=false;
                    }

                    bool propertyLine=label!=null && labelColumn<=1 &&
                        (valueEditor || (ReferenceEquals(label.Style,fieldStyle) && (hasCheck||hasReadOnlyValue||hasAction||
                         (grid.Children.Count==1&&label.FontWeight!=FontWeights.SemiBold))));
                    if (!propertyLine && !(actionOnly && hasAction)) continue;
                    grid.MinHeight = rowHeight;
                    grid.Margin = new Thickness(grid.Margin.Left,0,grid.Margin.Right,rowGap);
                    MarkStandardFormRow(grid);
                    if (label != null)
                    {
                        label.VerticalAlignment=VerticalAlignment.Center;
                        label.Margin=new Thickness(1,0,5,0);
                        label.TextAlignment=TextAlignment.Left;
                        label.TextWrapping=TextWrapping.Wrap;
                        if(valueEditor) AlignPropertyColumns(grid,labelColumn,labelWidth);
                    }
                    foreach (UIElement child in grid.Children)
                    {
                        if (child is ComboBox || child is TextBox || child is HnlNumericBox ||
                            child is CheckBox || child is Button || child is TextBlock && child!=label)
                        {
                            var cell=(FrameworkElement)child;
                            cell.VerticalAlignment=VerticalAlignment.Center;
                            cell.Margin=new Thickness(cell.Margin.Left,0,cell.Margin.Right,0);
                            if(child is ComboBox||child is TextBox||child is HnlNumericBox) AlignValueEditor(cell,valueInset);
                            if(child is CheckBox trailing && Grid.GetColumn(trailing)==grid.ColumnDefinitions.Count-1 &&
                                (trailing.Content==null||string.IsNullOrEmpty(trailing.Content as string)) && trailing.Width<=34)
                            {
                                trailing.HorizontalAlignment=HorizontalAlignment.Right;
                                trailing.Margin=new Thickness(trailing.Margin.Left,0,0,0);
                            }
                            if(child is Button icon && Grid.GetColumn(icon)==grid.ColumnDefinitions.Count-1 && icon.Width<=34)
                            { icon.HorizontalAlignment=HorizontalAlignment.Right;icon.Margin=new Thickness(icon.Margin.Left,0,0,0); }
                        }
                    }
                    continue;
                }

                // Actual standalone checkbox/action lines use the same row-height token.
                // Compact section header toggles and the primary Create footer are not standard lines.
                if (element is CheckBox standaloneCheck && standaloneCheck.Content is string &&
                    !string.IsNullOrWhiteSpace((string)standaloneCheck.Content) &&
                    !ReferenceEquals(standaloneCheck.Style,primaryToggleStyle))
                {
                    standaloneCheck.MinHeight=rowHeight;
                    standaloneCheck.Height=double.NaN;
                    standaloneCheck.VerticalContentAlignment=VerticalAlignment.Center;
                    standaloneCheck.Margin=new Thickness(standaloneCheck.Margin.Left,0,standaloneCheck.Margin.Right,rowGap);
                    MarkStandardFormRow(standaloneCheck);
                }
                else if (element is Button standaloneButton && standaloneButton.Content is string &&
                    !string.IsNullOrWhiteSpace((string)standaloneButton.Content) && !ReferenceEquals(standaloneButton.Style,primaryButtonStyle) &&
                    !ReferenceEquals(standaloneButton.Style,primaryCreateStyle))
                {
                    standaloneButton.MinHeight=rowHeight;
                    standaloneButton.Height=rowHeight;
                    standaloneButton.VerticalContentAlignment=VerticalAlignment.Center;
                    standaloneButton.Margin=new Thickness(standaloneButton.Margin.Left,0,standaloneButton.Margin.Right,rowGap);
                    MarkStandardFormRow(standaloneButton);
                }
                else if (element is TextBlock standaloneLabel && ReferenceEquals(standaloneLabel.Style,fieldStyle) &&
                    standaloneLabel.FontWeight!=FontWeights.SemiBold && !string.IsNullOrWhiteSpace(standaloneLabel.Text))
                {
                    // Single line sits at the same center; a wrapped label expands naturally.
                    standaloneLabel.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                    standaloneLabel.LineHeight=Math.Max(13.0,standaloneLabel.FontSize+2.0);
                    var innerPad=Math.Max(0,(rowHeight-standaloneLabel.LineHeight)/2.0);
                    standaloneLabel.Padding=new Thickness(standaloneLabel.Padding.Left,innerPad,standaloneLabel.Padding.Right,innerPad);
                    standaloneLabel.MinHeight=rowHeight;
                    standaloneLabel.TextWrapping=TextWrapping.Wrap;
                    standaloneLabel.Margin=new Thickness(standaloneLabel.Margin.Left,0,standaloneLabel.Margin.Right,rowGap);
                    MarkStandardFormRow(standaloneLabel);
                }
            }
            AlignSectionHeaders(view,sectionStyle,sectionNumberStyle);
        }

        private static bool HasSectionHeading(FrameworkElement element,Style sectionStyle,Style numberStyle)
        {
            if(element is TextBlock title)
                return ReferenceEquals(title.Style,sectionStyle)||ReferenceEquals(title.Style,numberStyle);
            if(element is Panel panel)
                return panel.Children.OfType<FrameworkElement>().Any(child=>HasSectionHeading(child,sectionStyle,numberStyle));
            if(element is Border border&&border.Child is FrameworkElement childElement)
                return HasSectionHeading(childElement,sectionStyle,numberStyle);
            return false;
        }
        private static void AlignValueEditor(FrameworkElement editor,double inset)
        {
            editor.HorizontalAlignment=HorizontalAlignment.Stretch;
            editor.VerticalAlignment=VerticalAlignment.Center;
            editor.Margin=new Thickness(inset,0,0,0);
        }

        // Responsive common label boundary: text and value columns line up across
        // ordinary, paired Min/Max and leading-checkbox DIM rows. A trailing icon
        // keeps its original fixed column. Use the row width, never screen DPI.
        private static void AlignPropertyColumns(Grid grid,int labelColumn,double maxWidth)
        {
            double leading=0;
            if(labelColumn==1 && grid.ColumnDefinitions.Count>=3)
            {
                leading=30;
                grid.ColumnDefinitions[0].Width=new GridLength(leading);
            }
            if(labelColumn<0||labelColumn>=grid.ColumnDefinitions.Count-1)return;
            BindingOperations.SetBinding(grid.ColumnDefinitions[labelColumn],ColumnDefinition.WidthProperty,
                new Binding(nameof(FrameworkElement.ActualWidth)){Source=grid,Mode=BindingMode.OneWay,
                    Converter=new PropertyLabelWidthConverter(maxWidth,leading)});
        }
        private sealed class PropertyLabelWidthConverter:IValueConverter
        {
            private readonly double _maximum,_leading;
            public PropertyLabelWidthConverter(double maximum,double leading){_maximum=maximum;_leading=leading;}
            public object Convert(object value,Type targetType,object parameter,CultureInfo culture)
            {
                double width=value is double w&&w>0?Math.Min(_maximum,Math.Max(90,w*.42)):_maximum;
                return new GridLength(Math.Max(48,Math.Floor(width)-_leading));
            }
            public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>Binding.DoNothing;
        }

        // The common Expander template reserves the right chevron. Align its header
        // content and any optional switch to one center, including long translated
        // captions. Reflow only a pure title pair, not interactive controls.
        private static FrameworkElement AlignHeaderPart(FrameworkElement part,Style sectionStyle,Style numberStyle)
        {
            part.VerticalAlignment=VerticalAlignment.Center;
            if(part is TextBlock text)
            {
                text.TextWrapping=TextWrapping.Wrap;
                text.VerticalAlignment=VerticalAlignment.Center;
                text.Margin=new Thickness(text.Margin.Left,0,text.Margin.Right,0);
                return text;
            }
            if(part is Border border && border.Child is FrameworkElement child)
            {
                var next=AlignHeaderPart(child,sectionStyle,numberStyle);
                if(!ReferenceEquals(child,next))border.Child=next;
                return border;
            }
            if(part is StackPanel panel && panel.Orientation==Orientation.Horizontal &&
                panel.Children.OfType<FrameworkElement>().Any(x=>
                    x is TextBlock t&&ReferenceEquals(t.Style,sectionStyle)||
                    x is StackPanel group&&group.Orientation==Orientation.Vertical&&group.Children.OfType<TextBlock>().Any(t=>ReferenceEquals(t.Style,sectionStyle))) &&
                panel.Children.Cast<UIElement>().All(x=>x is TextBlock||x is Border||x is System.Windows.Shapes.Shape||x is HnlIcon||
                    x is StackPanel group&&group.Orientation==Orientation.Vertical&&group.Children.OfType<TextBlock>().Any(t=>ReferenceEquals(t.Style,sectionStyle))) &&
                panel.ReadLocalValue(FrameworkElement.DataContextProperty)==DependencyProperty.UnsetValue)
            {
                var items=panel.Children.OfType<FrameworkElement>().ToArray();
                var flex=new Grid{Margin=new Thickness(panel.Margin.Left,0,panel.Margin.Right,0),
                    HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center};
                Grid.SetColumn(flex,Grid.GetColumn(panel));Grid.SetRow(flex,Grid.GetRow(panel));
                Grid.SetColumnSpan(flex,Grid.GetColumnSpan(panel));Grid.SetRowSpan(flex,Grid.GetRowSpan(panel));
                panel.Children.Clear();
                for(int i=0;i<items.Length;i++)
                {
                    var item=items[i];
                    bool title=item is TextBlock titleText&&ReferenceEquals(titleText.Style,sectionStyle)||
                        item is StackPanel titleGroup&&titleGroup.Orientation==Orientation.Vertical&&titleGroup.Children.OfType<TextBlock>().Any(t=>ReferenceEquals(t.Style,sectionStyle));
                    flex.ColumnDefinitions.Add(new ColumnDefinition{Width=title?new GridLength(1,GridUnitType.Star):GridLength.Auto});
                    item.VerticalAlignment=VerticalAlignment.Center;
                    item.Margin=new Thickness(item.Margin.Left,0,item.Margin.Right,0);
                    if(item is TextBlock label){label.TextWrapping=title?TextWrapping.Wrap:TextWrapping.NoWrap;label.TextAlignment=TextAlignment.Left;}
                    if(title&&item is StackPanel multiline)foreach(var line in multiline.Children.OfType<TextBlock>()){line.TextWrapping=TextWrapping.Wrap;line.TextAlignment=TextAlignment.Left;}
                    Grid.SetColumn(item,i);flex.Children.Add(item);
                }
                return flex;
            }
            if(part is Grid grid)
            {
                foreach(var cell in grid.Children.OfType<FrameworkElement>().ToArray())
                {
                    var next=AlignHeaderPart(cell,sectionStyle,numberStyle);
                    if(!ReferenceEquals(cell,next)){int at=grid.Children.IndexOf(cell);grid.Children.RemoveAt(at);grid.Children.Insert(at,next);}
                    if(next is CheckBox check && Grid.GetColumn(check)==grid.ColumnDefinitions.Count-1)
                    {
                        check.HorizontalAlignment=HorizontalAlignment.Right;
                        check.Margin=new Thickness(check.Margin.Left,0,0,0);
                    }
                }
            }
            return part;
        }

        private static void AlignSectionHeaders(VxtPaletteView view,Style sectionStyle,Style numberStyle)
        {
            foreach(var expander in Walk(view).OfType<Expander>().ToArray())
                if(expander.Header is FrameworkElement header)
                {
                    var next=AlignHeaderPart(header,sectionStyle,numberStyle);
                    if(!ReferenceEquals(next,header))expander.Header=next;
                }
            // Also cover non-expanding numbered action headers (e.g. lay-in Hatch).
            foreach(var grid in Walk(view).OfType<Grid>().ToArray())
                if(grid.Parent is StackPanel && grid.Children.OfType<StackPanel>().Any(p=>
                    p.Children.OfType<TextBlock>().Any(x=>ReferenceEquals(x.Style,sectionStyle))))
                    AlignHeaderPart(grid,sectionStyle,numberStyle);
        }

        private static readonly DependencyProperty StandardFormRowProperty =
            DependencyProperty.RegisterAttached("StandardFormRow",typeof(bool),typeof(VxtPaletteTypography),new PropertyMetadata(false));
        private static void MarkStandardFormRow(FrameworkElement element) => element.SetValue(StandardFormRowProperty,true);
        // Presentation diagnostic marker for geometry regression fixture, not a CAD/profile setting.
        public static bool IsStandardFormRow(FrameworkElement element) => (bool)element.GetValue(StandardFormRowProperty);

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
