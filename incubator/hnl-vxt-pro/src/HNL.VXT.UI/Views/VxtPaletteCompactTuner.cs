using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HNL.VXT.Core.Models;
using HNL.VXT.UI.Controls;
using HNL.VXT.UI.Hosting;
using HNL.VXT.UI.ViewModels;

namespace HNL.VXT.UI.Views
{
    /// <summary>
    /// Runtime layout pass for the production palette. Keep the original XAML as the
    /// stable functional template, then make the AutoCAD-hosted palette denser and align
    /// every form row to one common label/input/button grid. This is intentionally a
    /// separate pass so the legacy/Golden bindings stay untouched.
    /// </summary>
    public static class VxtPaletteCompactTuner
    {
        private const double LabelWidth = 132.0;
        private const double PickButtonWidth = 74.0;
        private const double SettingsButtonWidth = 92.0;
        private const double PairLabelWidth = LabelWidth;
        private const double PairTokenWidth = 34.0;
        private static bool _blockLayerSyncHooked;
        private static bool _pairedRowsApplied;

        public static void Apply(VxtPaletteView view, IVxtHostBridge host, VxtPaletteViewModel vm)
        {
            if (view == null || host == null || vm == null) return;

            ApplyNow(view);
            HookBlockLayerSync(host, vm);

            // Some bindings/header visuals are materialized only after AutoCAD hosts the
            // UserControl. Re-run once at Loaded so the compact metrics are deterministic.
            view.Loaded += (sender, args) => ApplyNow(view);
        }

        private static void HookBlockLayerSync(IVxtHostBridge host, VxtPaletteViewModel vm)
        {
            if (_blockLayerSyncHooked) return;
            _blockLayerSyncHooked = true;

            vm.PropertyChanged += (sender, args) =>
            {
                if (args == null) return;
                if (args.PropertyName == nameof(VxtPaletteViewModel.MainBlockName))
                    SyncLayerFromPickedBlock(host, vm, BlockTarget.Main);
                else if (args.PropertyName == nameof(VxtPaletteViewModel.FurringBlockName))
                    SyncLayerFromPickedBlock(host, vm, BlockTarget.Furring);
                else if (args.PropertyName == nameof(VxtPaletteViewModel.HangerBlockName))
                    SyncLayerFromPickedBlock(host, vm, BlockTarget.Hanger);
            };
        }

        private static void SyncLayerFromPickedBlock(IVxtHostBridge host, VxtPaletteViewModel vm, BlockTarget target)
        {
            try
            {
                // Keep UI independent of the AutoCAD assembly. The concrete host exposes
                // this optional method; reflection avoids widening the stable bridge contract.
                var method = host.GetType().GetMethod(
                    "GetSelectedBlockLayer",
                    BindingFlags.Instance | BindingFlags.Public,
                    null,
                    new[] { typeof(BlockTarget) },
                    null);
                if (method == null) return;

                var layer = method.Invoke(host, new object[] { target }) as string;
                if (string.IsNullOrWhiteSpace(layer)) return;

                switch (target)
                {
                    case BlockTarget.Main:
                        vm.MainLayer = layer;
                        break;
                    case BlockTarget.Furring:
                        vm.FurringLayer = layer;
                        break;
                    case BlockTarget.Hanger:
                        vm.HangerLayer = layer;
                        break;
                }
            }
            catch
            {
                // Layer sync is a convenience parity feature; a host/version-specific
                // reflection failure must never block drawing.
            }
        }

        private static void ApplyNow(VxtPaletteView view)
        {
            CompactHeaderAndFooter(view);
            EnsureUnitLabel(view);
            SurfaceLayerAndDimPanel(view);
            RemoveDuplicateDimResourceRows(view);
            CompactMinMaxRows(view);
            SpaceSectionHeaderToggles(view);
            CompactScrollableContent(view);
        }

        private static void CompactHeaderAndFooter(VxtPaletteView view)
        {
            var root = view.Content as Grid;
            if (root == null) return;

            foreach (var child in root.Children)
            {
                var border = child as Border;
                if (border == null) continue;

                var row = Grid.GetRow(border);
                if (row == 0)
                {
                    border.Padding = new Thickness(8, 3, 8, 3);
                    foreach (var text in Descendants<TextBlock>(border))
                    {
                        if (text.Text == "HNL Tool")
                            text.Visibility = Visibility.Collapsed;
                        else if (string.Equals(text.Text, "Ceiling Framing Pro", StringComparison.OrdinalIgnoreCase))
                        {
                            text.FontSize = 13.0;
                            text.Margin = new Thickness(0);
                        }
                        else if (!string.IsNullOrWhiteSpace(text.Text) && text.Text.StartsWith("v7.", StringComparison.OrdinalIgnoreCase))
                        {
                            text.FontSize = 9.0;
                            text.Margin = new Thickness(0, 1, 0, 0);
                        }
                        else if (!string.IsNullOrWhiteSpace(text.Text) && text.Text.IndexOf("WYSIWYG", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            text.Visibility = Visibility.Collapsed;
                        }
                    }
                }
                else if (row == 2)
                {
                    border.Padding = new Thickness(6, 4, 6, 4);
                    foreach (var text in Descendants<TextBlock>(border))
                    {
                        if (!string.IsNullOrWhiteSpace(text.Text) &&
                            (text.Text.StartsWith("Alpha.", StringComparison.OrdinalIgnoreCase) ||
                             text.Text.IndexOf("Golden Test", StringComparison.OrdinalIgnoreCase) >= 0))
                            text.Visibility = Visibility.Collapsed;
                    }
                    foreach (var button in Descendants<Button>(border))
                        button.Height = 27.0;
                }
            }
        }

        private static void EnsureUnitLabel(VxtPaletteView view)
        {
            var root = view.Content as Grid;
            if (root == null) return;

            Border header = null;
            foreach (var child in root.Children)
            {
                var border = child as Border;
                if (border != null && Grid.GetRow(border) == 0)
                {
                    header = border;
                    break;
                }
            }
            if (header == null) return;

            foreach (var existing in Descendants<TextBlock>(header))
            {
                if (!string.IsNullOrWhiteSpace(existing.Text) &&
                    existing.Text.StartsWith("Đơn vị:", StringComparison.OrdinalIgnoreCase))
                    return;
            }

            StackPanel titleStack = null;
            foreach (var stack in Descendants<StackPanel>(header))
            {
                foreach (var text in Descendants<TextBlock>(stack))
                {
                    if (string.Equals(text.Text, "Ceiling Framing Pro", StringComparison.OrdinalIgnoreCase))
                    {
                        titleStack = stack;
                        break;
                    }
                }
                if (titleStack != null) break;
            }
            if (titleStack == null) return;

            var unit = new TextBlock
            {
                Text = "Đơn vị: mm",
                
                FontSize = 9.0,
                Margin = new Thickness(0, 1, 0, 0),
                ToolTip = "Đơn vị kích thước đang dùng trong HNL Tool - HCF"
            };

            unit.SetResourceReference(TextBlock.ForegroundProperty,"SecondaryText");
            var insertAt = Math.Min(3, titleStack.Children.Count);
            titleStack.Children.Insert(insertAt, unit);
        }

        private static void SpaceSectionHeaderToggles(VxtPaletteView view)
        {
            var toggleStyle = view.Resources["ToggleSwitch"] as Style;
            foreach (var check in Descendants<CheckBox>(view))
            {
                if (toggleStyle == null || !ReferenceEquals(check.Style, toggleStyle)) continue;

                check.Margin = new Thickness(6, 0, 0, 0);

                var grid = Ancestor<Grid>(check);
                if (grid == null) continue;

                foreach (var text in grid.Children)
                {
                    var label = text as TextBlock;
                    if (label == null || Grid.GetColumn(label) != 1) continue;
                    label.Margin = new Thickness(18, 0, 6, 0);
                }
            }
        }

        private static void SurfaceLayerAndDimPanel(VxtPaletteView view)
        {
            var layerTitle =
                FindText(view, "Lớp và hiển thị") ??
                FindText(view, "Layer & hiển thị") ??
                FindText(view, "LAYER & HIỂN THỊ") ??
                FindText(view, "CÀI ĐẶT LAYER & Dim") ??
                FindText(view, "LAYER & KIỂU NÉT") ??
                FindText(view, "LAYER & Dim");
            if (layerTitle == null) return;

            layerTitle.Text = "Lớp và hiển thị";
            var layerExpander = Ancestor<Expander>(layerTitle);
            if (layerExpander != null) layerExpander.IsExpanded = false;

            var layerCard = AncestorBorderOwnedByStack(layerTitle);
            var dimTitle = FindText(view, "Kích thước") ?? FindText(view, "Kích thước Dim") ?? FindText(view, "KÍCH THƯỚC Dim");
            var dimCard = AncestorBorderOwnedByStack(dimTitle);
            var stack = layerCard?.Parent as StackPanel;
            if (stack == null || dimCard == null || !ReferenceEquals(dimCard.Parent, stack)) return;

            var oldIndex = stack.Children.IndexOf(layerCard);
            var dimIndex = stack.Children.IndexOf(dimCard);
            if (oldIndex < 0 || dimIndex < 0) return;

            stack.Children.Remove(layerCard);
            dimIndex = stack.Children.IndexOf(dimCard);
            stack.Children.Insert(Math.Min(dimIndex + 1, stack.Children.Count), layerCard);
        }

        private static void RemoveDuplicateDimResourceRows(VxtPaletteView view)
        {
            // Old view injected Layer Dim + DimStyle a second time inside the Dim card.
            // The new visible LAYER & Dim panel owns these fields, so remove the duplicate.
            var text = FindText(view, "Layer Dim");
            if (text == null) return;
            var duplicate = AncestorBorderOwnedByStack(text);
            var parent = duplicate?.Parent as StackPanel;
            if (duplicate != null && parent != null)
                parent.Children.Remove(duplicate);
        }

        private static void CompactMinMaxRows(VxtPaletteView view)
        {
            // This pass reparents the already-bound numeric controls; it never recreates
            // bindings or touches VxtSettings. Apply once because ApplyNow runs pre-Loaded
            // and again after AutoCAD materializes the palette visual tree.
            if (_pairedRowsApplied) return;

            var changed = false;
            changed |= TryPairNumericRows(
                view,
                "Khoảng cách tâm Min", "Khoảng cách tâm Max", "Khoảng cách tâm",
                "Min", "Max");
            changed |= TryPairNumericRows(
                view,
                "Khoảng cách biên Min", "Khoảng cách biên Max", "Khoảng cách biên",
                "Min", "Max");

            // The labels above occur once in Xương chính and once in Ty treo. After the
            // first pair is moved, search again to compact the second section as well.
            changed |= TryPairNumericRows(
                view,
                "Khoảng cách tâm Min", "Khoảng cách tâm Max", "Khoảng cách tâm",
                "Min", "Max");
            changed |= TryPairNumericRows(
                view,
                "Khoảng cách biên Min", "Khoảng cách biên Max", "Khoảng cách biên",
                "Min", "Max");

            if (changed) _pairedRowsApplied = true;
        }

        private static bool TryPairNumericRows(
            VxtPaletteView view,
            string firstLabel,
            string secondLabel,
            string compactLabel,
            string firstToken,
            string secondToken)
        {
            var firstText = FindText(view, firstLabel);
            var secondText = FindText(view, secondLabel);
            if (firstText == null || secondText == null) return false;

            var firstGrid = Ancestor<Grid>(firstText);
            var secondGrid = Ancestor<Grid>(secondText);
            if (firstGrid == null || secondGrid == null || ReferenceEquals(firstGrid, secondGrid)) return false;

            var parent = firstGrid.Parent as StackPanel;
            if (parent == null || !ReferenceEquals(secondGrid.Parent, parent)) return false;

            var firstNumeric = FirstDescendant<HnlNumericBox>(firstGrid);
            var secondNumeric = FirstDescendant<HnlNumericBox>(secondGrid);
            if (firstNumeric == null || secondNumeric == null) return false;

            var firstIndex = parent.Children.IndexOf(firstGrid);
            var secondIndex = parent.Children.IndexOf(secondGrid);
            if (firstIndex < 0 || secondIndex < 0) return false;
            var insertIndex = Math.Min(firstIndex, secondIndex);

            // Detach the bound controls before removing their original rows.
            var firstOwner = firstNumeric.Parent as Panel;
            var secondOwner = secondNumeric.Parent as Panel;
            firstOwner?.Children.Remove(firstNumeric);
            secondOwner?.Children.Remove(secondNumeric);

            parent.Children.Remove(firstGrid);
            parent.Children.Remove(secondGrid);

            var row = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PairLabelWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PairTokenWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(PairTokenWidth) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var label = NewFieldLabel(view, compactLabel);
            var token1 = NewFieldLabel(view, firstToken);
            var token2 = NewFieldLabel(view, secondToken);
            token1.HorizontalAlignment = HorizontalAlignment.Center;
            token2.HorizontalAlignment = HorizontalAlignment.Center;

            Grid.SetColumn(label, 0);
            Grid.SetColumn(token1, 1);
            Grid.SetColumn(firstNumeric, 2);
            Grid.SetColumn(token2, 4);
            Grid.SetColumn(secondNumeric, 5);

            firstNumeric.Height = 24.0;
            firstNumeric.HorizontalAlignment = HorizontalAlignment.Stretch;
            secondNumeric.Height = 24.0;
            secondNumeric.HorizontalAlignment = HorizontalAlignment.Stretch;

            row.Children.Add(label);
            row.Children.Add(token1);
            row.Children.Add(firstNumeric);
            row.Children.Add(token2);
            row.Children.Add(secondNumeric);
            parent.Children.Insert(Math.Min(insertIndex, parent.Children.Count), row);
            return true;
        }

        private static TextBlock NewFieldLabel(VxtPaletteView view, string text)
        {
            return new TextBlock
            {
                Text = text,
                Style = view.Resources["FieldLabel"] as Style,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 10.5
            };
        }

        private static void CompactScrollableContent(VxtPaletteView view)
        {
            foreach (var scroll in Descendants<ScrollViewer>(view))
                if (scroll.Name != "RailOverflow" && scroll.Name != "RailTabScroll")
                    scroll.Padding = new Thickness(8, 6, 8, 6);

            var sectionStyle = view.Resources["SectionCard"] as Style;
            foreach (var border in Descendants<Border>(view))
            {
                if (sectionStyle != null && ReferenceEquals(border.Style, sectionStyle))
                {
                    border.Padding = new Thickness(8, 6, 8, 6);
                    border.Margin = new Thickness(0, 0, 0, 5);
                    border.CornerRadius = new CornerRadius(7);
                }
            }

            foreach (var expander in Descendants<Expander>(view))
            {
                var stack = expander.Content as StackPanel;
                if (stack != null)
                    stack.Margin = new Thickness(stack.Margin.Left, Math.Min(stack.Margin.Top, 6), stack.Margin.Right, stack.Margin.Bottom);
            }

            foreach (var grid in Descendants<Grid>(view))
            {
                if (grid.Margin.Bottom > 4 || grid.Margin.Top > 3)
                    grid.Margin = new Thickness(grid.Margin.Left, Math.Min(grid.Margin.Top, 3), grid.Margin.Right, Math.Min(grid.Margin.Bottom, 4));
                AlignFormColumns(grid);
            }

            foreach (var text in Descendants<TextBlock>(view))
            {
                if (text.Style == view.Resources["SectionTitle"] as Style)
                    text.FontSize = 11.0;
                else if (text.Style == view.Resources["FieldLabel"] as Style)
                    text.FontSize = 10.5;

                if (text.TextWrapping != TextWrapping.NoWrap && text.FontSize > 0)
                {
                    text.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                    text.LineHeight = Math.Max(12.0, text.FontSize + 2.0);
                }
            }

            // Keep the broad fallback pass conservative. Only VxtPalettePropertiesLayout
            // forces true Property rows down to 24 DIP. Applying 24 DIP to every control in
            // the whole visual tree can fight nested control MinHeight/template metrics and
            // cause expensive WPF Measure/Arrange churn inside AutoCAD's PaletteSet host.
            foreach (var textBox in Descendants<TextBox>(view))
            {
                textBox.Height = 27.0;
                textBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            foreach (var combo in Descendants<ComboBox>(view))
            {
                combo.Height = 27.0;
                combo.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            foreach (var numeric in Descendants<HnlNumericBox>(view))
            {
                numeric.Height = 27.0;
                numeric.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
            foreach (var button in Descendants<Button>(view))
            {
                // This is the dedicated power action in the 40-DIP navigation rail,
                // NOT a form button. Shrinking it to 27 DIP clips its icon and label.
                // Keep its 64-DIP XAML height and horizontal "Tắt" text on every
                // Loaded/Palette reopen pass, while compacting ordinary form buttons.
                if (string.Equals(button.Name, "StopHcfButton", StringComparison.Ordinal))
                    continue;
                if (button.Height > 34.0 || double.IsNaN(button.Height)) button.Height = 27.0;
            }
        }

        private static void AlignFormColumns(Grid grid)
        {
            if (grid.ColumnDefinitions.Count < 2) return;
            var first = grid.ColumnDefinitions[0].Width;
            if (!first.IsAbsolute) return;

            // Functional form grids in the original XAML use 112 / 155 / 190 px labels.
            // Normalize those families to the same vertical axis. Paired Min/Max rows
            // already use the same 142 px shared label axis and are handled separately.
            if (first.Value < 100.0 || first.Value > 195.0) return;
            if (Math.Abs(first.Value - PairLabelWidth) < 0.1 && grid.ColumnDefinitions.Count == 6) return;

            grid.ColumnDefinitions[0].Width = new GridLength(LabelWidth);

            if (grid.ColumnDefinitions.Count == 2)
            {
                grid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
                return;
            }

            if (grid.ColumnDefinitions.Count == 3)
            {
                grid.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
                var third = grid.ColumnDefinitions[2].Width;
                if (third.IsAbsolute && third.Value >= 60.0 && third.Value <= 105.0)
                {
                    var action = grid.Children
                        .OfType<Button>()
                        .FirstOrDefault(button => Grid.GetColumn(button) == 2);
                    var isSettings = action != null &&
                        (string.Equals(action.Tag as string, "Settings", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(action.Content as string, "Thiết lập", StringComparison.Ordinal));
                    grid.ColumnDefinitions[2].Width = new GridLength(
                        isSettings ? SettingsButtonWidth : PickButtonWidth);
                }
            }
        }

        private static T FirstDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            foreach (var item in Descendants<T>(root)) return item;
            return null;
        }

        private static TextBlock FindText(DependencyObject root, string value)
        {
            if (root == null) return null;
            foreach (var text in Descendants<TextBlock>(root))
                if (string.Equals(text.Text, value, StringComparison.Ordinal)) return text;
            return null;
        }

        private static Border AncestorBorderOwnedByStack(DependencyObject child)
        {
            var current = child;
            while (current != null)
            {
                var border = current as Border;
                if (border != null && border.Parent is StackPanel) return border;
                current = Parent(current);
            }
            return null;
        }

        private static T Ancestor<T>(DependencyObject child) where T : DependencyObject
        {
            var current = Parent(child);
            while (current != null)
            {
                var typed = current as T;
                if (typed != null) return typed;
                current = Parent(current);
            }
            return null;
        }

        private static DependencyObject Parent(DependencyObject child)
        {
            if (child == null) return null;
            var framework = child as FrameworkElement;
            if (framework?.Parent != null) return framework.Parent;
            try { return VisualTreeHelper.GetParent(child); }
            catch { return null; }
        }

        private static System.Collections.Generic.IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;

            var visualCount = 0;
            try { visualCount = VisualTreeHelper.GetChildrenCount(root); }
            catch { }

            if (visualCount > 0)
            {
                for (var i = 0; i < visualCount; i++)
                {
                    DependencyObject child;
                    try { child = VisualTreeHelper.GetChild(root, i); }
                    catch { continue; }

                    var typed = child as T;
                    if (typed != null) yield return typed;
                    foreach (var nested in Descendants<T>(child)) yield return nested;
                }
                yield break;
            }

            // Before Loaded, dynamically-created controls may only be reachable through
            // the logical tree. Never walk visual and logical copies in the same pass;
            // doing both multiplies traversal work on every nested panel.
            foreach (var logical in LogicalTreeHelper.GetChildren(root))
            {
                var dep = logical as DependencyObject;
                if (dep == null) continue;
                var typed = dep as T;
                if (typed != null) yield return typed;
                foreach (var nested in Descendants<T>(dep)) yield return nested;
            }
        }
    }
}
