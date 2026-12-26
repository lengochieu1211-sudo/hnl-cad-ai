using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using HNL.VXT.UI.Infrastructure;
using HNL.VXT.UI.Views;
using HNL.VXT.Core.Models;

namespace HNL.VXT.UI.Smoke
{
    internal static class HcfLocaleSmoke
    {
        private static void Assert(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException("HCF locale smoke: " + message);
        }
        private static IEnumerable<DependencyObject> Nodes(DependencyObject root)
        {
            var seen = new HashSet<DependencyObject>(); var pending = new Queue<DependencyObject>();
            pending.Enqueue(root);
            while (pending.Count > 0)
            {
                var node = pending.Dequeue(); if (node == null || !seen.Add(node)) continue;
                yield return node;
                if (node is ComboBox || node is TextBox) continue;
                if (node is FrameworkElement || node is FrameworkContentElement)
                    foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) pending.Enqueue(child);
                if (node is Visual)
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) pending.Enqueue(VisualTreeHelper.GetChild(node, i));
            }
        }
        private static string Source(ComboBox c) => BindingOperations.GetBinding(c, ItemsControl.ItemsSourceProperty)?.Path?.Path;
        private static string Selected(ComboBox c) => BindingOperations.GetBinding(c, ComboBox.SelectedItemProperty)?.Path?.Path;
        private static void Drain(VxtPaletteView view)
        {
            view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            view.UpdateLayout();
        }
        private static string Text(ComboBox combo, string item)
        {
            Assert(combo.ItemTemplate != null, "missing item template " + (Source(combo) ?? Selected(combo)));
            var presenter=new ContentPresenter{Content=item,ContentTemplate=combo.ItemTemplate};
            presenter.Measure(new Size(300,32));presenter.Arrange(new Rect(0,0,300,32));
            presenter.ApplyTemplate();
            var text=VisualTreeHelper.GetChildrenCount(presenter)>0?VisualTreeHelper.GetChild(presenter,0) as TextBlock:null;
            Assert(text != null, "text item template " + (Source(combo) ?? Selected(combo)));
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.DataBind, new Action(() => { }));
            return text.Text;
        }
        internal static void Run(VxtPaletteView view, ComboBox language)
        {
            var combos = Nodes(view).OfType<ComboBox>().ToArray();
            string[] sources = { "Presets", "OptimizationModeOptions", "MainDirectionOptions", "MainLayoutOptions", "HangerLayoutOptions",
                "DimensionPositionOptions", "DirectionOptions", "StartOptions", "DimensionOptions", "HorizontalPositionOptions",
                "VerticalPositionOptions", "QuickColorOptions", "LineweightOptions", "WallModes", "Directions", "SheetStarts", "DimStyleOptions" };
            string[] selected = { "SelectedMainColor", "SelectedFurringColor", "SelectedHangerColor", "SelectedDimensionColor",
                "SelectedMainLineweight", "SelectedFurringLineweight", "SelectedHangerLineweight", "SelectedDimensionLineweight" };
            var options = combos.Where(c => sources.Contains(Source(c)) || selected.Contains(Selected(c)) ||
                new[]{"Chế độ màu","Màu nhấn HNL","Màu chữ","Khoảng cách dòng","Khoảng cách cột","Khoảng cách các khối"}.Contains(c.Tag as string)).ToArray();
            Assert(options.Any(c => selected.Contains(Selected(c)) && Source(c) == null), "runtime snapshot arrays included");
            Assert(new[]{"WallModes","Directions","SheetStarts","DimStyleOptions"}.All(p=>options.Any(c=>Source(c)==p)), "wall and board choices included");
            var original = options.Select(c=>new { Combo=c, Item=c.SelectedItem, Index=c.SelectedIndex, Items=c.Items.Cast<object>().ToArray() }).ToArray();
            language.SelectedItem = "En"; Drain(view);
            // Real WPF data templates, with canonical items left unchanged.
            foreach (var record in original)
                foreach (string item in record.Items.OfType<string>())
                    Assert(Text(record.Combo,item)==VxtLanguage.OptionText(item,true,Source(record.Combo)=="DimStyleOptions"),
                        "English choice " + item + " / " + (Source(record.Combo) ?? Selected(record.Combo)));
            Assert(VxtLanguage.OptionText("Layer cũ",true)=="Legacy layers", "legacy preset English");
            Assert(VxtLanguage.OptionText("Mặc định",true,true)=="Mặc định","DWG style name retained even if UI word");
            Assert(VxtLanguage.OptionText(HcfDimStyleChoice.CreatePrefix+"Đỏ",true,true)=="Create HNL_DIM from Đỏ","DIM creation action keeps exact style suffix");
            var visible = options.FirstOrDefault(c=>c.IsVisible && c.IsEnabled && c.Items.Count>1);
            Assert(visible!=null,"visible option for actual popup");
            visible.IsDropDownOpen=true; Drain(view);
            Assert(visible.IsDropDownOpen,"actual dropdown opens");
            language.SelectedItem="Vi"; Drain(view);
            foreach (var record in original)
            {
                Assert(record.Index==record.Combo.SelectedIndex && Equals(record.Item,record.Combo.SelectedItem), "selected value retained");
                Assert(record.Items.SequenceEqual(record.Combo.Items.Cast<object>()),"canonical list retained");
                foreach (string item in record.Items.OfType<string>())
                    Assert(Text(record.Combo,item)==item,"Vietnamese choice retained "+item);
            }
            visible.IsDropDownOpen=false; Drain(view);
            Console.WriteLine("HCF locale: " + options.Length + " actual dropdowns tested, Vi/En, open popup and resource-name preservation PASS");
        }
    }
}
