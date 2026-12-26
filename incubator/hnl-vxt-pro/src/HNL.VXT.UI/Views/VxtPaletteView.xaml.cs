using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using HNL.VXT.UI.Controls;
using HNL.VXT.Core.Utilities;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using HNL.VXT.UI.Hosting;
using HNL.VXT.UI.Infrastructure;
using HNL.VXT.Core.Preview;
using HNL.VXT.UI.ViewModels;

namespace HNL.VXT.UI.Views
{
    public partial class VxtPaletteView : UserControl
    {
        private readonly IVxtHostBridge _host;
        private DispatcherTimer _cadDecimalTimer;
        private string _cadDecimal;
        public void RefreshCadDecimal(bool force=false)
        {
            if(!force&&Keyboard.FocusedElement is TextBox)return;
            var raw=(_host as IVxtDecimalHost)?.GetDecimalSeparator();
            if(raw==null&&_cadDecimal!=null)return;
            var separator=HcfDecimalFormat.Normalize(raw);
            if(separator==_cadDecimal&&!force)
            {
                ViewModel?.WallDraft?.RefreshDecimalFormat(separator);
                ViewModel?.CeilingDraft?.RefreshDecimalFormat(separator);
                return;
            }
            _cadDecimal=separator;
            HnlNumericBox.SetDecimalSeparator(this,separator);
            ViewModel?.WallDraft?.RefreshDecimalFormat(separator);
            ViewModel?.CeilingDraft?.RefreshDecimalFormat(separator);
        }

        public VxtPaletteView(IVxtHostBridge host)
        {
            InitializeComponent();
            _host = host;
            ApplyTheme(host.IsDarkTheme);
            ViewModel = new VxtPaletteViewModel(host);
            DataContext = ViewModel;
            InitializeDrafting();
            AddDimensionResourceFields();
            AddDiagnosticCenter();
            VxtPaletteEnhancer.Apply(this, host, ViewModel);
            InitializePaletteLanguage();
            InitializeSharedSettings();
            RefreshCadDecimal(true);
            _cadDecimalTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
            _cadDecimalTimer.Tick+=(sender,args)=>RefreshCadDecimal();
            Loaded+=(sender,args)=>{RefreshCadDecimal();_cadDecimalTimer.Start();};
            Unloaded+=(sender,args)=>_cadDecimalTimer.Stop();
        }

        public VxtPaletteViewModel ViewModel { get; }

        private void StopHcfButton_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                VxtLanguage.Pick("Tắt công cụ vẽ trần và dừng xem trước? AutoCAD vẫn tiếp tục chạy.", "Stop ceiling framing and remove preview? AutoCAD will remain open."),
                VxtLanguage.Pick("HNL Tool - Tắt công cụ vẽ trần", "HNL Tool - Stop ceiling framing"),
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
            if (result == MessageBoxResult.Yes)
                _host.RequestStopHcf();
        }

        private void AddDimensionResourceFields()
        {
            var dimExpander = FindExpanderByHeaderText(this, "KÍCH THƯỚC Dim");
            var content = dimExpander?.Content as StackPanel;
            if (content == null) return;

            var block = new Border
            {
                BorderBrush = (Brush)Resources["CardBorder"],
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 9, 0, 0),
                Margin = new Thickness(0, 9, 0, 0)
            };

            var panel = new StackPanel();
            panel.Children.Add(CreateDimensionResourceRow(
                "Lớp DIM",
                nameof(VxtPaletteViewModel.DimensionLayer),
                "Lớp dùng khi ghi và xem trước kích thước. Nếu lớp chưa có, dùng thiết lập hiện hành."));
            panel.Children.Add(CreateDimensionResourceRow(
                "Kiểu DIM",
                nameof(VxtPaletteViewModel.DimensionStyle),
                "Chọn kiểu kích thước. Để trống để dùng kiểu hiện hành của bản vẽ.",
                new Thickness(0, 7, 0, 0)));

            var hint = new TextBlock
            {
                Text = "Để trống: dùng kiểu kích thước hiện hành của bản vẽ.",
                Margin = new Thickness(190, 5, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            if (Resources["HintText"] is Style hintStyle)
                hint.Style = hintStyle;
            panel.Children.Add(hint);

            block.Child = panel;
            content.Children.Add(block);
        }

        private Grid CreateDimensionResourceRow(string label, string bindingPath, string toolTip, Thickness? margin = null)
        {
            var row = new Grid { Margin = margin ?? new Thickness(0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var text = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = toolTip
            };
            if (Resources["FieldLabel"] is Style fieldLabelStyle)
                text.Style = fieldLabelStyle;

            var input = new TextBox
            {
                ToolTip = toolTip,
                MinWidth = 120
            };
            input.SetBinding(TextBox.TextProperty, new Binding(bindingPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
            });
            Grid.SetColumn(input, 1);

            row.Children.Add(text);
            row.Children.Add(input);
            return row;
        }

        private void AddDiagnosticCenter()
        {
            // Use a compile-time XAML anchor, not the visible Vietnamese title. The previous
            // title lookup was case-sensitive, so changing "XEM TRƯỚC..." to "Xem trước..."
            // silently removed the entire M01/M02 clickable diagnostic panel at runtime.
            var liveCard = LivePreviewCard;
            var parent = liveCard?.Parent as StackPanel;
            if (parent == null) return;

            var card = new Border
            {
                Style = Resources["SectionCard"] as Style,
                BorderBrush = (Brush)Resources["AccentBorder"]
            };

            var panel = new StackPanel();

            var header = new Grid { Margin = new Thickness(0) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titlePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titlePanel.Children.Add(new System.Windows.Shapes.Rectangle
            {
                Width = 4,
                Height = 18,
                RadiusX = 2,
                RadiusY = 2,
                Fill = Brush("#F59E0B"),
                Margin = new Thickness(0, 0, 8, 0)
            });
            var titleTextStack = new StackPanel();
            var title = new TextBlock { Text = "Kiểm tra bố trí" };
            if (Resources["SectionTitle"] is Style sectionTitle) title.Style = sectionTitle;
            titleTextStack.Children.Add(title);

            var constraintSummary = new TextBlock
            {
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 0)
            };
            constraintSummary.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
            constraintSummary.SetBinding(
                TextBlock.TextProperty,
                new Binding(nameof(VxtPaletteViewModel.ConstraintSummary)));
            titleTextStack.Children.Add(constraintSummary);
            titlePanel.Children.Add(titleTextStack);
            header.Children.Add(titlePanel);

            var stateBadge = new Border
            {
                Background = (Brush)Resources["AccentSoft"],
                BorderBrush = (Brush)Resources["AccentBorder"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(7, 3, 7, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            stateBadge.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            stateBadge.SetResourceReference(Border.BorderBrushProperty, "AccentBorder");
            var stateText = new TextBlock
            {
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            };
            stateText.SetResourceReference(TextBlock.ForegroundProperty, "AccentStrong");
            stateText.SetBinding(TextBlock.TextProperty, new Binding(nameof(VxtPaletteViewModel.DiagnosticState)));
            stateBadge.Child = stateText;
            Grid.SetColumn(stateBadge, 1);
            header.Children.Add(stateBadge);
            var scope = new TextBlock
            {
                Text = "Kiểm tra: khoảng cách tối thiểu/tối đa • biên trần • Block XC/XP/Ty • kiểu DIM • tài nguyên bản vẽ.",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            if (Resources["HintText"] is Style hintStyle) scope.Style = hintStyle;
            panel.Children.Add(scope);

            var statusBox = new Border
            {
                Background = (Brush)Resources["InputBackground"],
                BorderBrush = (Brush)Resources["InputBorder"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 8)
            };
            statusBox.SetResourceReference(Border.BackgroundProperty, "InputBackground");
            statusBox.SetResourceReference(Border.BorderBrushProperty, "InputBorder");
            var status = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 11
            };
            status.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryText");
            status.SetBinding(TextBlock.TextProperty, new Binding(nameof(VxtPaletteViewModel.DiagnosticStatus)));
            statusBox.Child = status;
            panel.Children.Add(statusBox);

            var constraintLabel = new TextBlock
            {
                Text = "Chi tiết từng mảng (chọn M01, M02... để tìm Polyline):",
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 4)
            };
            constraintLabel.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
            panel.Children.Add(constraintLabel);

            var constraintList = new ListBox
            {
                ItemsSource = ViewModel.ConstraintDiagnostics,
                DisplayMemberPath = nameof(VxtConstraintDiagnostic.DisplayText),
                MaxHeight = 108,
                Margin = new Thickness(0, 0, 0, 8),
                Background = (Brush)Resources["InputBackground"],
                BorderBrush = (Brush)Resources["InputBorder"],
                BorderThickness = new Thickness(1),
                ToolTip = "Chọn M01, M02... để tìm và làm nổi bật Polyline biên trần trong AutoCAD"
            };
            constraintList.SetResourceReference(ListBox.BackgroundProperty, "InputBackground");
            constraintList.SetResourceReference(ListBox.BorderBrushProperty, "InputBorder");
            constraintList.SetResourceReference(ListBox.ForegroundProperty, "PrimaryText");
            constraintList.SelectionChanged += (sender, args) =>
            {
                var item = constraintList.SelectedItem as VxtConstraintDiagnostic;
                if (item == null) return;
                if (ViewModel.FocusConstraintDiagnosticCommand.CanExecute(item))
                    ViewModel.FocusConstraintDiagnosticCommand.Execute(item);
                constraintList.SelectedItem = null;
            };
            panel.Children.Add(constraintList);

            var golden = new Button
            {
                Content = "Chạy kiểm tra chuẩn 6000×4000",
                Command = ViewModel.RuntimeGoldenCommand,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 7),
                ToolTip = "Chạy kiểm tra chuẩn bằng Core và API AutoCAD; chỉ dùng đối tượng tạm, không lưu vào DWG"
            };
            if (Resources["CompactButton"] is Style goldenStyle) golden.Style = goldenStyle;
            panel.Children.Add(golden);

            var buttons = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var analyze = new Button
            {
                Content = "Phân tích nhanh",
                Command = ViewModel.AnalyzeDiagnosticsCommand,
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = "Kiểm tra cấu hình, biên trần, Block, kiểu DIM và tài nguyên bản vẽ"
            };
            if (Resources["CompactButton"] is Style compactStyle) analyze.Style = compactStyle;
            buttons.Children.Add(analyze);

            var export = new Button
            {
                Content = "Xuất gói chẩn đoán ZIP",
                Command = ViewModel.ExportDiagnosticsUiCommand,
                Margin = new Thickness(4, 0, 0, 0),
                ToolTip = "Xuất gói đầy đủ để phân tích sâu khi có lỗi"
            };
            if (Resources["CompactButton"] is Style compactStyle2) export.Style = compactStyle2;
            Grid.SetColumn(export, 1);
            buttons.Children.Add(export);
            panel.Children.Add(buttons);

            var packageLabel = new TextBlock
            {
                Text = "Gói chẩn đoán gần nhất:",
                FontSize = 11
            };
            packageLabel.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
            panel.Children.Add(packageLabel);

            var packagePath = new TextBlock
            {
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap
            };
            packagePath.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
            packagePath.SetBinding(TextBlock.TextProperty, new Binding(nameof(VxtPaletteViewModel.DiagnosticPackagePath)));
            panel.Children.Add(packagePath);

            var commandHint = new TextBlock
            {
                Text = "Lệnh kiểm tra: HNLVXTGOLDEN • HNLVXTANALYZE • HNLVXTDIAG",
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            commandHint.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
            panel.Children.Add(commandHint);

            var expander = new Expander
            {
                Header = header,
                Content = panel,
                IsExpanded = false,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ToolTip = "Nhấn để xem/ẩn chi tiết lỗi, cảnh báo và công cụ phân tích"
            };

            card.Child = expander;
            parent.Children.Insert(parent.Children.IndexOf(liveCard), card);
        }

        private static Expander FindExpanderByHeaderText(DependencyObject parent, string text)
        {
            if (parent == null) return null;
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is Expander expander && ContainsText(expander.Header as DependencyObject, text))
                    return expander;
                var nested = FindExpanderByHeaderText(child, text);
                if (nested != null) return nested;
            }
            return null;
        }

        private static TextBlock FindTextBlockByText(DependencyObject parent, string text)
        {
            if (parent == null) return null;
            if (parent is TextBlock direct && direct.Text == text) return direct;
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < count; i++)
            {
                var found = FindTextBlockByText(VisualTreeHelper.GetChild(parent, i), text);
                if (found != null) return found;
            }
            return null;
        }

        private static bool ContainsText(DependencyObject parent, string text)
        {
            if (parent == null) return false;
            if (parent is TextBlock textBlock && textBlock.Text == text) return true;
            var count = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < count; i++)
            {
                if (ContainsText(VisualTreeHelper.GetChild(parent, i), text)) return true;
            }
            return false;
        }

        private void ApplyTheme(bool dark)
        {
            Resources["AppBackground"] = Brush(dark ? "#1B1F23" : "#F3F6F8");
            Resources["CardBackground"] = Brush(dark ? "#252A30" : "#FFFFFF");
            Resources["CardBorder"] = Brush(dark ? "#3B424A" : "#D7E0E7");
            Resources["PrimaryText"] = Brush(dark ? "#F1F5F9" : "#172033");
            Resources["SecondaryText"] = Brush(dark ? "#AEB8C4" : "#64748B");
            Resources["InputBackground"] = Brush(dark ? "#1E2328" : "#FFFFFF");
            Resources["InputBorder"] = Brush(dark ? "#4A535D" : "#C7D2DC");
            Resources["HoverBackground"] = Brush(dark ? "#323941" : "#EEF4F8");
            Resources["Accent"] = Brush("#0EA5E9");
            Resources["AccentStrong"] = Brush(dark ? "#38BDF8" : "#0284C7");
            Resources["PrimaryActionText"] = VxtPaletteEnhancer.ContrastingText(dark ? "#38BDF8" : "#0284C7");
            Resources["PrimaryHoverText"] = VxtPaletteEnhancer.ContrastingText(dark ? "#323941" : "#EEF4F8");
            Resources["AccentSoft"] = Brush(dark ? "#102F3E" : "#EAF8FE");
            Resources["AccentBorder"] = Brush(dark ? "#155E75" : "#BAE6FD");
            Resources["HeaderBackground"] = Brush(dark ? "#0B1118" : "#0F172A");
            Resources["Success"] = Brush("#22C55E");
            Resources["DisabledBackground"] = Brush(dark ? "#29323B" : "#DFE8F0");
            Resources["DisabledText"] = Brush(dark ? "#AEB8C4" : "#40566C");

            ApplyComboBoxTheme();
        }

        private void ApplyComboBoxTheme()
        {
            var inputBackground = (Brush)Resources["InputBackground"];
            var inputBorder = (Brush)Resources["InputBorder"];
            var primaryText = (Brush)Resources["PrimaryText"];
            var hoverBackground = (Brush)Resources["HoverBackground"];
            var selectedBackground = (Brush)Resources["AccentSoft"];

            Resources[SystemColors.WindowBrushKey] = inputBackground;
            Resources[SystemColors.WindowTextBrushKey] = primaryText;
            Resources[SystemColors.ControlBrushKey] = inputBackground;
            Resources[SystemColors.ControlTextBrushKey] = primaryText;
            Resources[SystemColors.HighlightBrushKey] = selectedBackground;
            Resources[SystemColors.HighlightTextBrushKey] = primaryText;
            Resources[SystemColors.InactiveSelectionHighlightBrushKey] = selectedBackground;
            Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = primaryText;

            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Segoe UI")));
            itemStyle.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, primaryText));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, inputBackground));
            itemStyle.Setters.Add(new Setter(Control.BorderBrushProperty, inputBorder));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, hoverBackground));
            hover.Setters.Add(new Setter(Control.ForegroundProperty, primaryText));
            itemStyle.Triggers.Add(hover);

            var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, selectedBackground));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, primaryText));
            itemStyle.Triggers.Add(selected);

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            itemStyle.Triggers.Add(disabled);

            Resources[typeof(ComboBoxItem)] = itemStyle;
        }

        private static SolidColorBrush Brush(string hex) =>
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }
}