using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace HNL.VXT.UI.Views
{
    /// <summary>
    /// Deterministic production order for the AutoCAD palette sections.
    /// Keep calculation/binding logic untouched; only reorders top-level cards.
    /// Desired order after the structural sections:
    /// Ceiling sheets -> MEP avoidance -> Dim -> Layer/Display resources -> Diagnostics -> Preview.
    /// </summary>
    public static class VxtPaletteSectionOrder
    {
        private const string FixedLayerDimTag = "HNL_VXT_FIXED_LAYER_DIM";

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
            var stack = GetContentStack(view);
            if (stack == null) return;

            UIElement dim = null;
            UIElement avoidance = null;
            UIElement layerDim = null;
            UIElement diagnostics = null;
            UIElement preview = null;
            UIElement advancedDraft = null;
            UIElement hanger = null;

            foreach (UIElement child in stack.Children)
            {
                var element = child as FrameworkElement;
                if (element == null) continue;

                if(string.Equals(element.Name,"ConcealedHangerCard",StringComparison.Ordinal)){hanger=child;continue;}
                if(string.Equals(element.Name, "ConcealedSheetHost", StringComparison.Ordinal))
                { advancedDraft = child; continue; }
                var border = element as Border;
                if (border != null && string.Equals(border.Tag as string, FixedLayerDimTag, StringComparison.Ordinal))
                {
                    layerDim = child;
                    continue;
                }

                if (ContainsText(element, "Kích thước") || ContainsText(element, "Kích thước Dim"))
                    dim = child;
                else if (ContainsText(element, "Né MEP") || ContainsText(element, "Né thiết bị MEP") || ContainsText(element, "Né thiết bị"))
                    avoidance = child;
                else if (ContainsText(element, "Kiểm tra bố trí") || ContainsText(element, "Phân tích & kiểm tra lỗi"))
                    diagnostics = child;
                else if (string.Equals(element.Name, "LivePreviewCard", StringComparison.Ordinal) ||
                         ContainsText(element, "Xem trước") ||
                         ContainsText(element, "Xem trước trên bản vẽ"))
                    preview = child;
            }

            // Reorder only when all production cards are present. This avoids disturbing
            // partial designer/test trees and preserves all existing bindings/controls.
            if (dim == null || avoidance == null || layerDim == null || preview == null) return;

            stack.Children.Remove(avoidance);
            stack.Children.Remove(dim);
            stack.Children.Remove(layerDim);
            if (diagnostics != null) stack.Children.Remove(diagnostics);
            stack.Children.Remove(preview);

            // Keep the board section directly after Ty treo; never append it after Preview.
            if(advancedDraft!=null&&hanger!=null)
            {
                stack.Children.Remove(advancedDraft);
                stack.Children.Insert(stack.Children.IndexOf(hanger)+1,advancedDraft);
            }
            // Append the final production tail in the user workflow order.
            stack.Children.Add(avoidance);
            stack.Children.Add(dim);
            stack.Children.Add(layerDim);
            if (diagnostics != null) stack.Children.Add(diagnostics);
            stack.Children.Add(preview);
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
        {
            foreach (var node in Walk(root))
            {
                var text = node as TextBlock;
                if (text != null && string.Equals(text.Text, value, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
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
