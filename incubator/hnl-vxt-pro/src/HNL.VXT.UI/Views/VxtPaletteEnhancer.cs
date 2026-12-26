using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using HNL.VXT.UI.Appearance;
using HNL.VXT.UI.Controls;
using HNL.VXT.UI.Hosting;
using HNL.VXT.UI.Infrastructure;
using HNL.VXT.UI.ViewModels;

namespace HNL.VXT.UI.Views
{
    internal static class VxtPaletteEnhancer
    {
        private sealed class UiState
        {
            public VxtUiPreferences Preferences;
            public IVxtHostBridge Host;
            public VxtPaletteViewModel ViewModel;
            public bool Captured;
            public bool RefreshingPreferences;
            public StackPanel SettingsPanel;
            public readonly Dictionary<FrameworkElement, Thickness> Margins = new Dictionary<FrameworkElement, Thickness>();
        }

        private static readonly ConditionalWeakTable<VxtPaletteView, UiState> States = new ConditionalWeakTable<VxtPaletteView, UiState>();

        public static void Apply(VxtPaletteView view, IVxtHostBridge host, VxtPaletteViewModel vm)
        {
            var state = new UiState
            {
                Preferences = VxtUiPreferences.Load(),
                Host = host,
                ViewModel = vm
            };

            States.Add(view, state);
            ApplyTheme(view, state);
            AddLayerAppearancePanel(view, state);
            AddAppearancePanel(view, state);
            FixFooterVersion(view);
            FixComboBoxes(view, state);

            view.Loaded += (sender, args) =>
            {
                // Startup polish creates/reorders sections. Capture the final baseline only after it.
                ApplyAppearance(view, state);
            };
        }

        public static void RefreshFinalAppearance(VxtPaletteView view)
        {
            if (view == null || !States.TryGetValue(view, out var state)) return;
            CaptureMetrics(view, state);
            state.Captured = true;
            ApplyAppearance(view, state);
        }

        private static void AddLayerAppearancePanel(VxtPaletteView view, UiState state)
        {
            var stack = FindContentStack(view);
            if (stack == null) return;
            var insert = FindInsertBeforePreview(stack);

            var border = CreateSectionCard(view);
            var expander = new Expander { IsExpanded = false };
            expander.Header = CreateHeader(view, "Layer & kiểu nét", "#64748B");

            var panel = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            panel.Children.Add(CreateResourceGroup(view, state.ViewModel, "Xương chính",
                nameof(VxtPaletteViewModel.MainLayer), nameof(VxtPaletteViewModel.MainColorIndex),
                nameof(VxtPaletteViewModel.MainLinetype), nameof(VxtPaletteViewModel.MainLineweight), false));
            panel.Children.Add(CreateResourceGroup(view, state.ViewModel, "Xương phụ",
                nameof(VxtPaletteViewModel.FurringLayer), nameof(VxtPaletteViewModel.FurringColorIndex),
                nameof(VxtPaletteViewModel.FurringLinetype), nameof(VxtPaletteViewModel.FurringLineweight), false));
            panel.Children.Add(CreateResourceGroup(view, state.ViewModel, "Ty treo",
                nameof(VxtPaletteViewModel.HangerLayer), nameof(VxtPaletteViewModel.HangerColorIndex),
                nameof(VxtPaletteViewModel.HangerLinetype), nameof(VxtPaletteViewModel.HangerLineweight), false));
            panel.Children.Add(CreateResourceGroup(view, state.ViewModel, "Dim",
                nameof(VxtPaletteViewModel.DimensionLayer), nameof(VxtPaletteViewModel.DimensionColorIndex),
                nameof(VxtPaletteViewModel.DimensionLinetype), nameof(VxtPaletteViewModel.DimensionLineweight), true));

            var hint = new TextBlock
            {
                Text = "Màu dùng chỉ số ACI 0–256. Lineweight -3 = mặc định, -2 = ByBlock, -1 = ByLayer.",
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            if (view.Resources["HintText"] is Style hintStyle) hint.Style = hintStyle;
            panel.Children.Add(hint);

            expander.Content = panel;
            border.Child = expander;
            stack.Children.Insert(insert, border);
        }

        private static Border CreateResourceGroup(
            VxtPaletteView view,
            VxtPaletteViewModel vm,
            string title,
            string layerPath,
            string colorPath,
            string linetypePath,
            string lineweightPath,
            bool includeDimStyle)
        {
            var border = new Border
            {
                BorderBrush = GetBrush(view, "CardBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var panel = new StackPanel();
            var titleText = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
            panel.Children.Add(titleText);
            panel.Children.Add(CreateTextRow(view, "Layer", layerPath));
            panel.Children.Add(CreateColorRow(view, "Màu ACI", colorPath));
            panel.Children.Add(CreateEditableComboRow(view, vm, "Linetype", linetypePath, vm.LinetypeOptions));
            panel.Children.Add(CreateEditableComboRow(view, vm, "Lineweight", lineweightPath, vm.LineweightOptions));
            if (includeDimStyle)
                panel.Children.Add(CreateComboRow(view, "DimStyle", nameof(VxtPaletteViewModel.SelectedDimensionStyle), vm.DimStyleOptions));
            border.Child = panel;
            return border;
        }

        private static Grid CreateTextRow(VxtPaletteView view, string label, string bindingPath)
        {
            var row = CreateFormRow(view, label);
            var input = new TextBox();
            input.SetBinding(TextBox.TextProperty, new Binding(bindingPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
            });
            Grid.SetColumn(input, 1);
            row.Children.Add(input);
            return row;
        }

        private static Grid CreateColorRow(VxtPaletteView view, string label, string bindingPath)
        {
            var row = CreateFormRow(view, label);
            var input = new HnlNumericBox { Minimum = 0, Maximum = 256, Step = 1, Unit = "ACI" };
            input.SetBinding(HnlNumericBox.ValueProperty, new Binding(bindingPath) { Mode = BindingMode.TwoWay });
            Grid.SetColumn(input, 1);
            row.Children.Add(input);
            return row;
        }

        private static Grid CreateEditableComboRow(VxtPaletteView view, VxtPaletteViewModel vm, string label, string bindingPath, string[] items)
        {
            var row = CreateFormRow(view, label);
            var combo = new ComboBox { IsEditable = true, ItemsSource = items };
            combo.SetBinding(ComboBox.TextProperty, new Binding(bindingPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
            });
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            return row;
        }

        private static Grid CreateComboRow(VxtPaletteView view, string label, string bindingPath, string[] items)
        {
            var row = CreateFormRow(view, label);
            var combo = new ComboBox { ItemsSource = items };
            combo.SetBinding(ComboBox.SelectedItemProperty, new Binding(bindingPath) { Mode = BindingMode.TwoWay });
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            return row;
        }

        private static Grid CreateFormRow(VxtPaletteView view, string label)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var text = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            if (view.Resources["FieldLabel"] is Style style) text.Style = style;
            row.Children.Add(text);
            return row;
        }

        private static void AddAppearancePanel(VxtPaletteView view, UiState state)
        {
            // The shared page is not a TabItem and never re-parents either drawing form.
            // Preference choices and styles are reused from HCF's existing appearance system.
            var outer = new Grid { Margin = new Thickness(6), ClipToBounds = true };
            outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            var heading = CreateSectionCard(view);
            heading.Margin = new Thickness(0, 0, 0, 5);
            var head = new Grid();
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // Two rows: title/close share the same baseline; subtitle cannot pull X
            // down as it wraps at 120% font or narrow dock width.
            head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            head.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var title = new TextBlock { Text = "Cài đặt", VerticalAlignment = VerticalAlignment.Center };
            if (view.Resources["SectionTitle"] is Style section) title.Style = section;
            head.Children.Add(title);
            var subtitle = new TextBlock { Text = "Dùng chung Trần chìm và Trần nổi", Margin = new Thickness(0, 4, 0, 0), TextWrapping=TextWrapping.Wrap };
            if (view.Resources["HintText"] is Style hint) subtitle.Style = hint;
            Grid.SetRow(subtitle,1);Grid.SetColumnSpan(subtitle,2);head.Children.Add(subtitle);
            var close = new Button { Name="SharedSettingsCloseButton", Width = 28, Height = 28, Padding = new Thickness(0), ToolTip = "Đóng cài đặt",
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,
                HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,UseLayoutRounding=true };
            close.Style = view.TryFindResource("CompactButton") as Style;
            var cross = new System.Windows.Shapes.Path { Data=Geometry.Parse("M0,0 L12,12 M12,0 L0,12"),
                Width=14,Height=14,Stretch=Stretch.Uniform,StrokeThickness=1.6,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                SnapsToDevicePixels=true,IsHitTestVisible=false };
            cross.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "PrimaryText");
            close.Content = cross;
            System.Windows.Automation.AutomationProperties.SetName(close, "Đóng cài đặt");
            close.Click += (sender, args) => view.CloseSharedSettings(true);
            Grid.SetColumn(close, 1); head.Children.Add(close);
            heading.Child = head; outer.Children.Add(heading);

            var border = CreateSectionCard(view);
            border.Margin = new Thickness(0);
            var panel = new StackPanel();
            state.SettingsPanel = panel;
            panel.Children.Add(CreatePreferenceRow(view, state, "Kiểu giao diện", VxtUiPreferences.AppearanceKinds,
                () => state.Preferences.AppearanceKind, v => state.Preferences.SelectAppearance(v)));
            panel.Children.Add(CreatePreferenceRow(view, state, "Ngôn ngữ", new[] { "Vi", "En" },
                () => VxtLanguage.Instance.IsEnglish ? "En" : "Vi", v => view.ChangePaletteLanguage(v == "En")));
            panel.Children.Add(CreatePreferenceRow(view, state, "Chế độ màu", VxtUiPreferences.ThemeModes,
                () => state.Preferences.ThemeMode, v => state.Preferences.ThemeMode = v));
            panel.Children.Add(CreatePreferenceRow(view, state, "Màu nhấn HNL", VxtUiPreferences.AccentColors,
                () => state.Preferences.AccentColor, v => state.Preferences.AccentColor = v));
            panel.Children.Add(CreatePreferenceRow(view, state, "Màu chữ", VxtUiPreferences.TextColors,
                () => state.Preferences.TextColor, v => state.Preferences.TextColor = v));
            panel.Children.Add(CreatePreferenceRow(view, state, "Cỡ chữ", VxtUiPreferences.TextScales,
                () => state.Preferences.TextScale, v => state.Preferences.TextScale = v));
            panel.Children.Add(CreatePreferenceRow(view, state, "Khoảng cách dòng", VxtUiPreferences.SpacingModes,
                () => state.Preferences.RowSpacing, v => state.Preferences.RowSpacing = v));
            panel.Children.Add(CreatePreferenceRow(view, state, "Khoảng cách cột", VxtUiPreferences.SpacingModes,
                () => state.Preferences.ColumnSpacing, v => state.Preferences.ColumnSpacing = v));
            panel.Children.Add(CreatePreferenceRow(view, state, "Khoảng cách các khối", VxtUiPreferences.SpacingModes,
                () => state.Preferences.CardSpacing, v => state.Preferences.CardSpacing = v));
            var reset = new Button
            {
                Content = "Khôi phục giao diện mặc định",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 6, 0, 0)
            };
            if (view.Resources["CompactButton"] is Style compact) reset.Style = compact;
            reset.Click += (sender, args) =>
            {
                if (!VxtLanguage.ConfirmAppearanceReset()) return;
                // Appearance reset does not reset language, current drawing or either ceiling's settings.
                state.Preferences.Reset();
                state.Preferences.Save();
                RefreshPreferenceCombos(state);
                ApplyAppearance(view, state);
            };
            panel.Children.Add(reset);
            border.Child = panel;
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = border };
            Grid.SetRow(scroll, 1);
            outer.Children.Add(scroll);
            view.AttachSharedSettings(outer, close);
        }

        private static Grid CreatePreferenceRow(VxtPaletteView view, UiState state, string label,
            string[] items, Func<string> getter, Action<string> setter)
        {
            var row = CreateFormRow(view, label);
            row.ColumnDefinitions[0].Width = new GridLength(136);
            row.MinHeight = 29;
            if (row.Children[0] is TextBlock text) text.TextWrapping = TextWrapping.Wrap;
            var combo = new ComboBox { ItemsSource = items, SelectedItem = getter(), Tag = label, MinWidth = 0 };
            if (label == "Kiểu giao diện") combo.ItemTemplate = CreateSkinItemTemplate();
            combo.SelectionChanged += (sender, args) =>
            {
                if (state.RefreshingPreferences || !(combo.SelectedItem is string selected)) return;
                setter(selected);
                if (label == "Ngôn ngữ") return;
                // A skin selection adjusts its default mode and accent atomically.
                RefreshPreferenceCombos(state);
                state.Preferences.Save();
                ApplyAppearance(view, state);
            };
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            return row;
        }

        private static void RefreshPreferenceCombos(UiState state)
        {
            state.RefreshingPreferences = true;
            try
            {
                foreach (var row in state.SettingsPanel.Children.OfType<Grid>())
                    foreach (var combo in row.Children.OfType<ComboBox>())
                    {
                        switch (combo.Tag as string)
                        {
                            case "Kiểu giao diện": combo.SelectedItem = state.Preferences.AppearanceKind; break;
                            case "Ngôn ngữ": combo.SelectedItem = VxtLanguage.Instance.IsEnglish ? "En" : "Vi"; break;
                            case "Chế độ màu": combo.SelectedItem = state.Preferences.ThemeMode; break;
                            case "Màu nhấn HNL": combo.SelectedItem = state.Preferences.AccentColor; break;
                            case "Màu chữ": combo.SelectedItem = state.Preferences.TextColor; break;
                            case "Cỡ chữ": combo.SelectedItem = state.Preferences.TextScale; break;
                            case "Khoảng cách dòng": combo.SelectedItem = state.Preferences.RowSpacing; break;
                            case "Khoảng cách cột": combo.SelectedItem = state.Preferences.ColumnSpacing; break;
                            case "Khoảng cách các khối": combo.SelectedItem = state.Preferences.CardSpacing; break;
                        }
                    }
            }
            finally { state.RefreshingPreferences = false; }
        }

        private static DataTemplate CreateSkinItemTemplate()
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var swatch = new FrameworkElementFactory(typeof(Border));
            swatch.SetValue(Border.WidthProperty, 16.0);
            swatch.SetValue(Border.HeightProperty, 14.0);
            swatch.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            swatch.SetValue(Border.BorderThicknessProperty, new Thickness(1, 1, 4, 1));
            swatch.SetValue(Border.BorderBrushProperty, Brush("#38BDF8"));
            swatch.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));
            swatch.SetBinding(Border.BackgroundProperty, new Binding(".") { Converter = new SkinSwatchConverter() });
            row.AppendChild(swatch);
            var text = new FrameworkElementFactory(typeof(TextBlock));
            var language = new MultiBinding { Mode = BindingMode.OneWay, Converter = new SkinLabelConverter() };
            language.Bindings.Add(new Binding("."));
            language.Bindings.Add(new Binding(nameof(VxtLanguage.IsEnglish)) { Source = VxtLanguage.Instance });
            text.SetBinding(TextBlock.TextProperty, language);
            text.SetValue(FrameworkElement.StyleProperty, ComboValueTextStyle());
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            row.AppendChild(text);
            return new DataTemplate { VisualTree = row };
        }

        private sealed class SkinSwatchConverter : IValueConverter
        {
            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            {
                var style = value as string;
                var material = VxtPaletteMaterials.Resolve(style, style != "Frosted Light");
                return Brush(material?.CardTop ?? "#252A30");
            }
            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }

        private sealed class SkinLabelConverter : IMultiValueConverter
        {
            public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            {
                var label = values.Length > 0 ? values[0] as string ?? "" : "";
                return values.Length > 1 && values[1] is bool english && english ? VxtLanguage.English(label) : label;
            }
            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }

        private static void ApplyAppearance(VxtPaletteView view, UiState state)
        {
            view.RestoreCanonicalPaletteLabels();
            ApplyTheme(view, state);
            FixComboBoxes(view, state);
            VxtPaletteView.RefreshAllComboTheme(view);
            VxtPaletteMaterials.RefreshScrollBars(view);
            if (!state.Captured)
            {
                view.RefreshLanguageAfterAppearance();
                return;
            }

            var columnFactor = SpacingFactor(state.Preferences.ColumnSpacing, 0.72, 1.0, 1.28);
            // Keep the validated form grid and paired Min/Max rows intact. Only the
            // horizontal cell/gutter spacing is scaled; vertical row/card gaps use
            // the canonical Typography pass (no cumulative scaling).
            foreach (var pair in state.Margins)
            {
                var element = pair.Key;
                var m = pair.Value;
                var current = element.Margin;
                element.Margin = new Thickness(m.Left * columnFactor, current.Top, m.Right * columnFactor, current.Bottom);
            }
            VxtPaletteTypography.ReapplyPreferences(view);
            view.RefreshLanguageAfterAppearance();
        }

        private static void ApplyTheme(VxtPaletteView view, UiState state)
        {
            var dark = state.Preferences.ThemeMode == "Tối" ||
                       (state.Preferences.ThemeMode == "Theo AutoCAD" && state.Host.IsDarkTheme);

            view.Resources["AppBackground"] = Brush(dark ? "#1B1F23" : "#F3F6F8");
            view.Resources["CardBackground"] = Brush(dark ? "#252A30" : "#FFFFFF");
            view.Resources["CardBorder"] = Brush(dark ? "#3B424A" : "#D7E0E7");
            view.Resources["InputBackground"] = Brush(dark ? "#1E2328" : "#FFFFFF");
            view.Resources["InputBorder"] = Brush(dark ? "#4A535D" : "#C7D2DC");
            view.Resources["HoverBackground"] = Brush(dark ? "#323941" : "#EEF4F8");
            view.Resources["HeaderBackground"] = Brush(dark ? "#0B1118" : "#0F172A");
            view.Resources["Success"] = Brush("#22C55E");
            view.Resources["DisabledBackground"] = Brush(dark ? "#29323B" : "#DFE8F0");
            view.Resources["DisabledText"] = Brush(dark ? "#AEB8C4" : "#40566C");

            var primary = dark ? "#F1F5F9" : "#172033";
            var secondary = dark ? "#AEB8C4" : state.Preferences.AppearanceKind == "Cổ điển" ? "#64748B" : "#43576B";
            switch (state.Preferences.TextColor)
            {
                case "Sáng":
                    // A bright font on a light input is unreadable: keep theme contrast.
                    if (dark) { primary = "#F8FAFC"; secondary = "#CBD5E1"; }
                    break;
                case "Tối":
                    // A dark font on a dark input is unreadable: keep theme contrast.
                    if (!dark) { primary = "#172033"; secondary = "#475569"; }
                    break;
                case "Xanh HNL": primary = dark ? "#93C5FD" : "#1D4ED8"; secondary = state.Preferences.AppearanceKind == "Cổ điển" ? (dark ? "#60A5FA" : "#24548A") : (dark ? "#93C5FD" : "#24548A"); break;
            }
            if (!dark && state.Preferences.AppearanceKind != "Cổ điển" && state.Preferences.TextColor != "Xanh HNL")
                secondary = "#43576B";
            view.Resources["PrimaryText"] = Brush(primary);
            view.Resources["SecondaryText"] = Brush(secondary);

            var accent = Accent(state.Preferences.AccentColor, dark);
            view.Resources["Accent"] = Brush(accent.Strong);
            view.Resources["AccentStrong"] = Brush(accent.Strong);
            view.Resources["PrimaryActionText"] = ContrastingText(accent.Strong);
            view.Resources["PrimaryHoverText"] = ContrastingText(dark ? "#323941" : "#EEF4F8");
            view.Resources["AccentSoft"] = Brush(accent.Soft);
            view.Resources["AccentBorder"] = Brush(accent.Border);
            VxtPaletteMaterials.Apply(view, state.Preferences.AppearanceKind, dark, accent.Strong);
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

        private static void FixComboBoxes(DependencyObject root, UiState state)
        {
            foreach (var combo in VxtPaletteTypography.Walk(root).OfType<ComboBox>())
            {
                // The closed ComboBox caches SelectionBoxItemTemplate; a captured
                // dark Brush survives even after replacing ItemTemplate. Use resources,
                // not brush snapshots, in both selected value and popup item templates.
                combo.SetResourceReference(Control.ForegroundProperty,combo.IsEnabled?"PrimaryText":"DisabledText");
                combo.SetResourceReference(Control.BackgroundProperty,"InputBackground");
                combo.SetResourceReference(Control.BorderBrushProperty,"InputBorder");
                combo.ItemTemplate = (combo.Tag as string) == "Kiểu giao diện"
                    ? CreateSkinItemTemplate() : CreateComboItemTemplate();
                var itemStyle=combo.TryFindResource("HnlComboItemStyle") as Style;
                if(itemStyle!=null)combo.ItemContainerStyle=itemStyle;
            }
        }

        private static Style ComboValueTextStyle()
        {
            var style=new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("PrimaryText")));
            var disabled=new Trigger{Property=UIElement.IsEnabledProperty,Value=false};
            disabled.Setters.Add(new Setter(TextBlock.ForegroundProperty,new DynamicResourceExtension("DisabledText")));
            style.Triggers.Add(disabled);
            return style;
        }

        private static DataTemplate CreateComboItemTemplate()
        {
#pragma warning disable 0618
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("."));
            text.SetValue(FrameworkElement.StyleProperty,ComboValueTextStyle());
            text.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            return new DataTemplate { VisualTree = text };
#pragma warning restore 0618
        }

        private static void CaptureMetrics(VxtPaletteView view, UiState state)
        {
            // Both form trees and the settings page, never the navigation rail,
            // root overlay width, fixed footer, or AutoCAD host window.
            var roots = new List<DependencyObject>();
            foreach (var tabControl in VxtPaletteTypography.Walk(view).OfType<TabControl>())
                foreach (var tab in tabControl.Items.OfType<TabItem>())
                    if (tab.Content is DependencyObject content) roots.Add(content);
            if (state.SettingsPanel != null) roots.Add(state.SettingsPanel);
            foreach (var root in roots)
                foreach (var node in VxtPaletteTypography.Walk(root))
                {
                    if (!(node is FrameworkElement element) || ReferenceEquals(element, root)) continue;
                    if ((element is Grid || element is Border || element is StackPanel) &&
                        !state.Margins.ContainsKey(element))
                        state.Margins[element] = element.Margin;
                }
        }

        private static double ParsePercent(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 1.0;
            if (double.TryParse(value.Replace("%", string.Empty), out var percent))
                return Math.Max(0.8, Math.Min(1.3, percent / 100.0));
            return 1.0;
        }

        private static double SpacingFactor(string value, double compact, double normal, double comfortable)
        {
            if (value == "Gọn") return compact;
            if (value == "Thoáng") return comfortable;
            return normal;
        }

        private static Border CreateSectionCard(VxtPaletteView view)
        {
            var border = new Border();
            if (view.Resources["SectionCard"] is Style style) border.Style = style;
            return border;
        }

        private static Grid CreateHeader(VxtPaletteView view, string title, string color)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var marker = new Border
            {
                Width = 4,
                Height = 18,
                CornerRadius = new CornerRadius(2),
                Background = Brush(color),
                Margin = new Thickness(0, 0, 8, 0)
            };
            var text = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center };
            if (view.Resources["SectionTitle"] is Style style) text.Style = style;
            Grid.SetColumn(text, 1);
            grid.Children.Add(marker);
            grid.Children.Add(text);
            return grid;
        }

        private static void FixFooterVersion(VxtPaletteView view)
        {
            foreach (var text in FindAll<TextBlock>(view))
            {
                if (!string.IsNullOrWhiteSpace(text.Text) && text.Text.StartsWith("Alpha.2:", StringComparison.Ordinal))
                    text.Text = "Alpha.5: Giao diện tùy biến • Layer/kiểu nét tương thích V6.7.4 • Tạo thật vẫn khóa đến khi Golden Test hoàn tất.";
            }
        }

        private static StackPanel FindContentStack(VxtPaletteView view)
        {
            var tabs=FindFirst<TabControl>(view);
            var concealed=tabs!=null&&tabs.Items.Count>0?tabs.Items[0] as TabItem:null;
            var scroll=concealed?.Content as ScrollViewer;
            return scroll?.Content as StackPanel;
        }

        private static int FindInsertBeforePreview(StackPanel stack)
        {
            for (var i = 0; i < stack.Children.Count; i++)
            {
                var element = stack.Children[i] as FrameworkElement;
                if (element != null && string.Equals(element.Name, "LivePreviewCard", StringComparison.Ordinal))
                    return i;

                var node = stack.Children[i] as DependencyObject;
                if (ContainsText(node, "Xem trước") || ContainsText(node, "Xem trước trên bản vẽ"))
                    return i;
            }
            return stack.Children.Count;
        }

        private static bool ContainsText(DependencyObject root, string value)
        {
            if (root == null) return false;
            if (root is TextBlock text && string.Equals(text.Text, value, StringComparison.OrdinalIgnoreCase)) return true;
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
                if (ContainsText(VisualTreeHelper.GetChild(root, i), value)) return true;
            return false;
        }

        private static T FindFirst<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) return null;
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed) return typed;
                var nested = FindFirst<T>(child);
                if (nested != null) return nested;
            }
            return null;
        }

        private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            var result = new List<T>();
            FindAll(root, result);
            return result;
        }

        private static void FindAll<T>(DependencyObject root, List<T> result) where T : DependencyObject
        {
            if (root == null) return;
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T typed) result.Add(typed);
                FindAll(child, result);
            }
        }

        private static Brush GetBrush(FrameworkElement element, string key)
        {
            if (element == null) return null;
            return element.TryFindResource(key) as Brush;
        }

        private static SolidColorBrush Brush(string hex)
            => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
}
