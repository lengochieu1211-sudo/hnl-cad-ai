using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using HNL.VXT.UI.Controls;
using HNL.VXT.UI.ViewModels;

namespace HNL.VXT.UI.Views
{
    /// <summary>
    /// Final AutoCAD-hosted palette polish pass.
    /// Runs after dynamic panels have been created so placement and column alignment do not
    /// depend on WPF visual-tree materialization order inside PaletteSet.
    /// </summary>
    public static class VxtPaletteRuntimePolish
    {
        private const double CommonLabelWidth = 132.0;
        private const double CommonPickButtonWidth = 74.0;
        private const double CommonSettingsButtonWidth = 92.0;
        private const string FixedLayerDimTag = "HNL_VXT_FIXED_LAYER_DIM";

        private static readonly string[] RedundantSectionLabels =
        {
            "Bật Xương chính",
            "Bật Xương phụ",
            "Bật Ty treo"
        };

        public static void Apply(VxtPaletteView view)
        {
            if (view == null) return;

            ApplyNow(view);
            view.Loaded += (sender, args) =>
            {
                view.Dispatcher.BeginInvoke(
                    new Action(() => ApplyNow(view)),
                    DispatcherPriority.ContextIdle);
            };
        }

        private static void ApplyNow(VxtPaletteView view)
        {
            CompactHeader(view);
            EnsureFixedLayerAndDimPanel(view);
            HideRedundantSectionLabels(view);
            AlignInputColumns(view);
        }

        private static void CompactHeader(VxtPaletteView view)
        {
            var root = view.Content as Grid;
            if (root == null) return;

            Border header = null;
            foreach (UIElement child in root.Children)
            {
                var border = child as Border;
                if (border != null && Grid.GetRow(border) == 0)
                {
                    header = border;
                    break;
                }
            }
            if (header == null) return;

            header.Padding = new Thickness(8, 4, 8, 4);

            var headerGrid = header.Child as Grid;
            if (headerGrid == null) return;

            StackPanel titlePanel = null;
            Border liveBadge = null;
            foreach (UIElement child in headerGrid.Children)
            {
                var stack = child as StackPanel;
                if (stack != null && Grid.GetColumn(stack) == 1)
                    titlePanel = stack;

                var badge = child as Border;
                if (badge != null && Grid.GetColumn(badge) == 2)
                    liveBadge = badge;
            }

            if (liveBadge != null)
                liveBadge.Visibility = Visibility.Collapsed;

            if (titlePanel == null) return;

            var texts = new List<TextBlock>();
            foreach (UIElement child in titlePanel.Children)
            {
                var text = child as TextBlock;
                if (text != null) texts.Add(text);
            }

            // Keep product title + version + one shared drawing-unit line.
            // Branding is already carried by the HNL logo; the verbose subtitle stays hidden.
            foreach (var text in texts)
            {
                var value = text.Text ?? string.Empty;
                if (string.Equals(value, "HNL Tool", StringComparison.Ordinal))
                {
                    text.Visibility = Visibility.Collapsed;
                }
                else if (string.Equals(value, "Ceiling Framing Pro", StringComparison.OrdinalIgnoreCase))
                {
                    text.Visibility = Visibility.Visible;
                    text.FontSize = 13.0;
                    text.Margin = new Thickness(0);
                }
                else if (value.StartsWith("v7.", StringComparison.OrdinalIgnoreCase))
                {
                    text.Visibility = Visibility.Visible;
                    text.FontSize = 9.0;
                    text.Margin = new Thickness(0, 1, 0, 0);
                }
                else if (value.StartsWith("Đơn vị:", StringComparison.OrdinalIgnoreCase))
                {
                    text.Visibility = Visibility.Visible;
                    text.FontSize = 9.0;
                    text.Margin = new Thickness(0, 1, 0, 0);
                }
                else
                {
                    text.Visibility = Visibility.Collapsed;
                }
            }
        }

        private static void EnsureFixedLayerAndDimPanel(VxtPaletteView view)
        {
            var stack = GetContentStack(view);
            if (stack == null) return;

            FrameworkElement dimCard = null;
            Border fixedCard = null;
            var legacyCards = new List<UIElement>();

            foreach (UIElement child in stack.Children)
            {
                var element = child as FrameworkElement;
                if (element == null) continue;

                if (dimCard == null && (ContainsText(element, "Kích thước") || ContainsText(element, "Kích thước Dim") || ContainsText(element, "KÍCH THƯỚC Dim")))
                    dimCard = element;

                var border = element as Border;
                if (border != null && string.Equals(border.Tag as string, FixedLayerDimTag, StringComparison.Ordinal))
                {
                    fixedCard = border;
                    continue;
                }

                if (ContainsText(element, "Layer & kiểu nét") || ContainsText(element, "Layer & Dim"))
                    legacyCards.Add(child);
            }

            // The old Enhancer-created panel lived near Preview and depended on a later move.
            // Remove that copy and own one deterministic panel directly after Dim so the
            // primary workflow remains: Scope -> XC -> XP -> Ty -> MEP -> Dim -> Layer.
            foreach (var legacy in legacyCards)
                stack.Children.Remove(legacy);

            if (dimCard == null) return;

            if (fixedCard == null)
            {
                fixedCard = CreateFixedLayerAndDimCard(view);
                var dimIndex = stack.Children.IndexOf(dimCard);
                stack.Children.Insert(Math.Min(dimIndex + 1, stack.Children.Count), fixedCard);
            }
            else
            {
                var oldIndex = stack.Children.IndexOf(fixedCard);
                var dimIndex = stack.Children.IndexOf(dimCard);
                if (oldIndex >= 0 && dimIndex >= 0 && oldIndex != dimIndex + 1)
                {
                    stack.Children.Remove(fixedCard);
                    dimIndex = stack.Children.IndexOf(dimCard);
                    stack.Children.Insert(Math.Min(dimIndex + 1, stack.Children.Count), fixedCard);
                }
            }

            var topExpander = FindFirst<Expander>(fixedCard);
            if (topExpander != null) topExpander.IsExpanded = false;
        }

        private static Border CreateFixedLayerAndDimCard(VxtPaletteView view)
        {
            var card = new Border
            {
                Tag = FixedLayerDimTag,
                Style = view.TryFindResource("SectionCard") as Style,
                BorderBrush = view.TryFindResource("AccentBorder") as Brush
            };

            var expander = new Expander { IsExpanded = false };
            expander.Header = CreateLayerDimHeader(view);

            var body = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            body.Children.Add(CreateResourceExpander(
                view, "Xương chính", false,
                nameof(VxtPaletteViewModel.MainLayer),
                nameof(VxtPaletteViewModel.MainColorIndex),
                nameof(VxtPaletteViewModel.MainLinetype),
                nameof(VxtPaletteViewModel.MainLineweight)));
            body.Children.Add(CreateResourceExpander(
                view, "Xương phụ", false,
                nameof(VxtPaletteViewModel.FurringLayer),
                nameof(VxtPaletteViewModel.FurringColorIndex),
                nameof(VxtPaletteViewModel.FurringLinetype),
                nameof(VxtPaletteViewModel.FurringLineweight)));
            body.Children.Add(CreateResourceExpander(
                view, "Ty treo", false,
                nameof(VxtPaletteViewModel.HangerLayer),
                nameof(VxtPaletteViewModel.HangerColorIndex),
                nameof(VxtPaletteViewModel.HangerLinetype),
                nameof(VxtPaletteViewModel.HangerLineweight)));
            body.Children.Add(CreateResourceExpander(
                view, "Dim", true,
                nameof(VxtPaletteViewModel.DimensionLayer),
                nameof(VxtPaletteViewModel.DimensionColorIndex),
                nameof(VxtPaletteViewModel.DimensionLinetype),
                nameof(VxtPaletteViewModel.DimensionLineweight)));

            if(view.CeilingSheetLayerPanel!=null)
                body.Children.Add(new Expander
                {
                    Tag="HNL_CEILING_SHEET_LAYER",
                    Header=new TextBlock {Text="Tấm trần",FontWeight=FontWeights.SemiBold,FontSize=10.5},
                    Style=view.TryFindResource(typeof(Expander)) as Style,
                    Margin=new Thickness(0,0,0,3),IsExpanded=false,
                    Content=view.CeilingSheetLayerPanel
                });

            expander.Content = body;
            card.Child = expander;
            return card;
        }

        private static Grid CreateLayerDimHeader(VxtPaletteView view)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var number = new TextBlock
            {
                Text = "9.",
                Style = view.TryFindResource("SectionNumber") as Style,
                VerticalAlignment = VerticalAlignment.Center
            };
            var title = new TextBlock
            {
                Text = "Layer & hiển thị",
                Style = view.TryFindResource("SectionTitle") as Style,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 1);
            grid.Children.Add(number);
            grid.Children.Add(title);
            return grid;
        }

        private static Expander CreateResourceExpander(
            VxtPaletteView view,
            string title,
            bool expanded,
            string layerPath,
            string colorPath,
            string linetypePath,
            string lineweightPath)
        {
            var expander = new Expander
            {
                IsExpanded = expanded,
                Margin = new Thickness(0, 0, 0, 3),
                // Use the same expander/caret as every normal HCF section; badge identity remains in the header.
                Style = view.TryFindResource(typeof(Expander)) as Style,
                Header = new TextBlock
                {
                    Text = title,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 10.5
                }
            };

            var panel = new StackPanel { Margin = new Thickness(0, 5, 0, 3) };
            panel.Children.Add(CreateTextRow(view, "Layer", layerPath));
            panel.Children.Add(CreateColorRow(view, "Màu", colorPath));
            panel.Children.Add(CreateEditableComboRow(view, "Linetype", linetypePath, view.ViewModel.LinetypeOptions));
            panel.Children.Add(CreateEditableComboRow(view, "Lineweight", lineweightPath, view.ViewModel.LineweightOptions));

            if (title == "Dim")
            {
                var dimStyle=CreateDimStyleRow(view);
                dimStyle.ToolTip="Layer/DimStyle này được dùng cho cả Preview Dim và Dim tạo thật.";
                panel.Children.Add(dimStyle);
            }

            expander.Content = panel;
            return expander;
        }

        private static Grid CreateBaseRow(VxtPaletteView view, string label)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(CommonLabelWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock
            {
                Text = label,
                Style = view.TryFindResource("FieldLabel") as Style,
                VerticalAlignment = VerticalAlignment.Center
            });
            return row;
        }

        private static Grid CreateTextRow(VxtPaletteView view, string label, string bindingPath)
        {
            var row = CreateBaseRow(view, label);
            var input = new TextBox { Height = 27.0, HorizontalAlignment = HorizontalAlignment.Stretch };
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
            // Build the selectable color control directly. A later replacement of
            // an ACI numeric box could miss lazy TabItem content in AutoCAD palettes.
            string selectedPath;
            switch (bindingPath)
            {
                case nameof(VxtPaletteViewModel.MainColorIndex):
                    selectedPath = nameof(VxtPaletteViewModel.SelectedMainColor); break;
                case nameof(VxtPaletteViewModel.FurringColorIndex):
                    selectedPath = nameof(VxtPaletteViewModel.SelectedFurringColor); break;
                case nameof(VxtPaletteViewModel.HangerColorIndex):
                    selectedPath = nameof(VxtPaletteViewModel.SelectedHangerColor); break;
                case nameof(VxtPaletteViewModel.DimensionColorIndex):
                    selectedPath = nameof(VxtPaletteViewModel.SelectedDimensionColor); break;
                default:
                    throw new ArgumentException("Unknown HNL color property.", nameof(bindingPath));
            }

            var row = CreateBaseRow(view, "Màu");
            var selected = typeof(VxtPaletteViewModel).GetProperty(selectedPath)
                ?.GetValue(view.ViewModel, null) as string;
            var values = view.ViewModel.QuickColorOptions.ToList();
            // Retain a nonstandard ACI without silently converting the DWG setting.
            if (!string.IsNullOrWhiteSpace(selected) &&
                !values.Any(x => string.Equals(x, selected, StringComparison.OrdinalIgnoreCase)))
                values.Insert(0, selected);
            var combo = new ComboBox
            {
                Style = view.TryFindResource(typeof(ComboBox)) as Style,
                Height = 27.0,
                IsEditable = false,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = values.ToArray(),
                ToolTip = "Chọn màu theo tên; giữ nguyên giá trị ACI hiện tại nếu không đổi."
            };
            combo.SetBinding(ComboBox.SelectedItemProperty, new Binding(selectedPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            return row;
        }

        private static Grid CreateEditableComboRow(VxtPaletteView view, string label, string bindingPath, string[] items)
        {
            var row = CreateBaseRow(view, label);
            // Linetype/lineweight are choices from the active DWG, not editable text fields.
            // Bind the selected item immediately instead of relying on a later visual-tree
            // replacement which could leave white stock ComboBox chrome in AutoCAD.
            var selectedPath = string.Equals(label, "Lineweight", StringComparison.Ordinal)
                ? "Selected" + bindingPath : bindingPath;
            var currentProperty = typeof(VxtPaletteViewModel).GetProperty(selectedPath);
            var current = currentProperty?.GetValue(view.ViewModel, null) as string;
            var values = (items ?? Array.Empty<string>()).ToList();
            if (!string.IsNullOrWhiteSpace(current) &&
                !values.Any(x => string.Equals(x, current, StringComparison.OrdinalIgnoreCase)))
                values.Insert(0, current);

            var combo = new ComboBox
            {
                Height = 27.0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                IsEditable = false,
                ItemsSource = values.ToArray()
            };
            if (string.Equals(label, "Linetype", StringComparison.Ordinal))
                combo.SetBinding(ItemsControl.ItemsSourceProperty,
                    new Binding(nameof(VxtPaletteViewModel.LinetypeOptions))
                    { Mode = BindingMode.OneWay });
            combo.SetBinding(ComboBox.SelectedItemProperty, new Binding(selectedPath)
            {
                Mode = BindingMode.TwoWay,
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            return row;
        }

        private static Grid CreateDimStyleRow(VxtPaletteView view)
        {
            var row = CreateBaseRow(view, "DimStyle");
            var combo = new ComboBox
            {
                Height = 27.0,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            combo.SetBinding(ItemsControl.ItemsSourceProperty,
                new Binding(nameof(VxtPaletteViewModel.DimStyleOptions))
                { Mode = BindingMode.OneWay });
            combo.SetBinding(ComboBox.SelectedItemProperty, new Binding(nameof(VxtPaletteViewModel.SelectedDimensionStyle))
            {
                Mode = BindingMode.TwoWay
            });
            Grid.SetColumn(combo, 1);
            row.Children.Add(combo);
            return row;
        }

        private static void AlignInputColumns(VxtPaletteView view)
        {
            var stack = GetContentStack(view);
            if (stack == null) return;

            foreach (var node in Walk(stack))
            {
                var grid = node as Grid;
                if (grid != null)
                    NormalizeGrid(grid);

                var textBox = node as TextBox;
                if (textBox != null)
                {
                    textBox.Height = 27.0;
                    textBox.HorizontalAlignment = HorizontalAlignment.Stretch;
                }

                var combo = node as ComboBox;
                if (combo != null)
                {
                    combo.Height = 27.0;
                    combo.HorizontalAlignment = HorizontalAlignment.Stretch;
                }

                var numeric = node as HnlNumericBox;
                if (numeric != null)
                {
                    numeric.Height = 27.0;
                    numeric.HorizontalAlignment = HorizontalAlignment.Stretch;
                }
            }
        }

        private static void NormalizeGrid(Grid grid)
        {
            var columns = grid.ColumnDefinitions;
            if (columns == null || columns.Count < 2) return;

            // Compact Min/Max rows produced by VxtPaletteCompactTuner:
            // label + token + input + gap + token + input.
            if (columns.Count == 6 &&
                columns[0].Width.IsAbsolute && columns[1].Width.IsAbsolute &&
                columns[1].Width.Value >= 20.0 && columns[1].Width.Value <= 35.0)
            {
                columns[1].Width = new GridLength(27.0);
                columns[0].Width = new GridLength(CommonLabelWidth - 27.0);
                return;
            }

            // Dim target rows: checkbox + label + selector + pick button.
            if (columns.Count == 4 &&
                columns[0].Width.IsAbsolute && columns[1].Width.IsAbsolute &&
                columns[0].Width.Value >= 20.0 && columns[0].Width.Value <= 45.0 &&
                columns[1].Width.Value >= 80.0 && columns[1].Width.Value <= 130.0)
            {
                columns[0].Width = new GridLength(24.0);
                columns[1].Width = new GridLength(CommonLabelWidth - 24.0);
                columns[2].Width = new GridLength(1, GridUnitType.Star);
                if (columns[3].Width.IsAbsolute)
                    columns[3].Width = new GridLength(CommonPickButtonWidth);
                return;
            }

            var first = columns[0].Width;
            if (!first.IsAbsolute || first.Value < 100.0 || first.Value > 200.0) return;

            columns[0].Width = new GridLength(CommonLabelWidth);

            if (columns.Count == 2)
            {
                columns[1].Width = new GridLength(1, GridUnitType.Star);
                return;
            }

            if (columns.Count == 3)
            {
                columns[1].Width = new GridLength(1, GridUnitType.Star);
                var third = columns[2].Width;
                if (third.IsAbsolute && third.Value >= 55.0 && third.Value <= 110.0)
                {
                    var action = grid.Children
                        .OfType<Button>()
                        .FirstOrDefault(button => Grid.GetColumn(button) == 2);
                    var isSettings = action != null &&
                        (string.Equals(action.Tag as string, "Settings", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(action.Content as string, "Thiết lập", StringComparison.Ordinal));
                    columns[2].Width = new GridLength(
                        isSettings ? CommonSettingsButtonWidth : CommonPickButtonWidth);
                }
            }
        }

        private static void HideRedundantSectionLabels(VxtPaletteView view)
        {
            foreach (var label in RedundantSectionLabels)
            {
                foreach (var text in FindTexts(view, label))
                    text.Visibility = Visibility.Collapsed;
            }
        }

        private static StackPanel GetContentStack(VxtPaletteView view)
        {
            // After separating concealed and Lay-in into real WPF tabs, the
            // concealed ScrollViewer lives under the FIRST TabItem rather than
            // directly under the palette's root Grid. Never attach the legacy
            // Layer/DIM panel to Lay-in, and do not depend on which tab is active.
            var root = view.Content as Grid;
            if (root == null) return null;

            foreach (UIElement child in root.Children)
            {
                var tabs = child as TabControl;
                if (tabs != null && tabs.Items.Count > 0)
                {
                    var concealed = tabs.Items[0] as TabItem;
                    var scrollInTab = concealed?.Content as ScrollViewer;
                    var concealedStack = scrollInTab?.Content as StackPanel;
                    if (concealedStack != null) return concealedStack;
                }

                // Preserve the pre-tab layout used by older visual test hosts.
                var scroll = child as ScrollViewer;
                if (scroll != null && Grid.GetRow(scroll) == 1)
                    return scroll.Content as StackPanel;
            }
            return null;
        }

        private static bool ContainsText(DependencyObject root, string value)
            => FindText(root, value) != null;

        private static TextBlock FindText(DependencyObject root, string value)
        {
            foreach (var text in FindTexts(root, value)) return text;
            return null;
        }

        private static IEnumerable<TextBlock> FindTexts(DependencyObject root, string value)
        {
            foreach (var node in Walk(root))
            {
                var text = node as TextBlock;
                if (text != null && string.Equals(text.Text, value, StringComparison.OrdinalIgnoreCase))
                    yield return text;
            }
        }

        private static T FindFirst<T>(DependencyObject root) where T : DependencyObject
        {
            foreach (var node in Walk(root))
            {
                var typed = node as T;
                if (typed != null) return typed;
            }
            return null;
        }

        private static IEnumerable<DependencyObject> Walk(DependencyObject root)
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

                var border = current as Border;
                if (border?.Child != null) queue.Enqueue(border.Child);

                var decorator = current as Decorator;
                if (decorator?.Child != null) queue.Enqueue(decorator.Child);

                var headered = current as HeaderedContentControl;
                if (headered != null)
                {
                    var header = headered.Header as DependencyObject;
                    var content = headered.Content as DependencyObject;
                    if (header != null) queue.Enqueue(header);
                    if (content != null) queue.Enqueue(content);
                }
                else
                {
                    var contentControl = current as ContentControl;
                    var content = contentControl?.Content as DependencyObject;
                    if (content != null) queue.Enqueue(content);
                }

                var userControl = current as UserControl;
                var userContent = userControl?.Content as DependencyObject;
                if (userContent != null) queue.Enqueue(userContent);
            }
        }
    }
}
