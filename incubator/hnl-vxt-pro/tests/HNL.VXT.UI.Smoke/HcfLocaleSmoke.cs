using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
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
        internal static void RunWallNarrow(VxtPaletteView view, Window window, string outDir,Action<string> setCadSeparator)
        {
            var gear=Nodes(view).OfType<Button>().Single(b=>b.Name=="SharedSettingsButton");
            Action open=()=>{if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}};
            Action close=()=>{if(view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}};
            open();
            var settings=Nodes(view).OfType<ComboBox>().ToArray();
            var mode=settings.First(c=>Equals(c.Tag,"Chế độ màu"));
            var font=settings.First(c=>Equals(c.Tag,"Cỡ chữ"));
            var language=settings.First(c=>Equals(c.Tag,"Ngôn ngữ"));
            var oldMode=mode.SelectedItem;var oldFont=font.SelectedItem;var oldLanguage=language.SelectedItem;
            var oldWidth=window.Width;var oldHeight=window.Height;var oldTab=view.ViewModel.SelectedCeilingTabIndex;
            var wall=view.ViewModel.WallDraft;
            var oldWallMode=wall.WallMode; var oldSheets=wall.DrawSheets;var oldDim=wall.DrawDimensions;
            var oldDimStyle=wall.DimStyle;var oldDirection=wall.Direction;
            var oldGauge=wall.StudGauge;var oldFaceA=wall.FaceA;var oldFaceB=wall.FaceB;
            int decimalChecks=0;
            const string longStyle="HNL_TEST_DIMSTYLE_LONG_NAME_2026_WITHOUT_SPACES_FOR_NARROW_PALETTE";
            int openings=0;int languageOpenings=0;
            try
            {
                foreach(var width in new[]{360.0,470.0})
                foreach(var theme in new[]{"Tối","Sáng"})
                foreach(var lang in new[]{"Vi","En"})
                {
                    window.Width=width;window.Height=740;view.ViewModel.SelectedCeilingTabIndex=2;Drain(view);
                    open();mode.SelectedItem=theme;font.SelectedItem="120%";language.SelectedItem=lang;Drain(view);
                    Assert(language.Items.Cast<string>().SequenceEqual(new[]{"Vi","En"}),"canonical language choices");
                    Assert(Equals(language.SelectedItem,lang)&&VxtLanguage.Instance.IsEnglish==(lang=="En"),"language selection and locale agree");
                    Assert(Text(language,"Vi")=="Tiếng Việt"&&Text(language,"En")=="English","full language autonyms");
                    language.BringIntoView();Drain(view);language.ApplyTemplate();language.IsDropDownOpen=true;Drain(view);
                    var languagePopup=language.Template.FindName("PART_Popup",language) as Popup;
                    var languageChild=languagePopup?.Child as FrameworkElement;
                    Assert(languagePopup!=null&&languagePopup.IsOpen&&languageChild!=null&&languageChild.ActualWidth>0,"language popup opened");
                    Assert(languageChild.ActualWidth<=language.ActualWidth+2&&ReferenceEquals(languagePopup.PlacementTarget,language),"language popup bounded");
                    Assert(languageChild.PointToScreen(new Point(languageChild.ActualWidth,0)).X<=
                        language.PointToScreen(new Point(language.ActualWidth,0)).X+3,"language popup not extending right");
                    var languageBitmap=new RenderTargetBitmap((int)Math.Ceiling(languageChild.ActualWidth),
                        (int)Math.Ceiling(languageChild.ActualHeight),96,96,PixelFormats.Pbgra32);
                    languageBitmap.Render(languageChild);var languageEncoder=new PngBitmapEncoder();
                    languageEncoder.Frames.Add(BitmapFrame.Create(languageBitmap));
                    var languageSuffix=theme=="Tối"?"dark":"light";
                    using(var file=File.Create(Path.Combine(outDir,"language-autonyms-"+width+"-"+languageSuffix+"-"+lang+".png")))languageEncoder.Save(file);
                    language.IsDropDownOpen=false;Drain(view);
                    Assert(Equals(language.SelectedItem,lang),"opening language popup preserves selection");
                    languageOpenings++;close();
                    wall.WallMode="Mặt đứng"; wall.DrawSheets=true;wall.DrawDimensions=true;
                    wall.DimStyle=longStyle;Drain(view);
                    var host=Nodes(view).OfType<ContentControl>().Single(c=>c.Name=="WallDraftHost");
                    foreach(var e in Nodes(host).OfType<Expander>()) e.IsExpanded=true;
                    Drain(view);
                    if(width==470.0&&theme=="Sáng")
                    {
                        wall.StudGauge="0.55";wall.FaceA="9;12.7";wall.FaceB="15.9;15.9";
                        TextBox Field(string name)=>Nodes(host).OfType<TextBox>().Single(t=>
                            System.Windows.Data.BindingOperations.GetBinding(t,TextBox.TextProperty)?.Path?.Path==name);
                        foreach(var separator in new[]{",","."})
                        {
                            setCadSeparator(separator);Drain(view);
                            var gauge=Field("StudGauge");var faceA=Field("FaceA");var faceB=Field("FaceB");
                            Assert(gauge.Text=="0"+separator+"55"&&faceA.Text=="9;12"+separator+"7"&&
                                faceB.Text=="15"+separator+"9;15"+separator+"9","wall rendered decimal and semicolon layer format "+lang+"/"+separator);
                            var snapshot=wall.Snapshot();
                            Assert(Math.Abs(snapshot.StudGauge-0.55)<1e-9&&snapshot.FaceA.SequenceEqual(new[]{9.0,12.7})&&
                                snapshot.FaceB.SequenceEqual(new[]{15.9,15.9}),"wall CAD separator changes presentation only");
                            decimalChecks++;
                        }
                    }
                    var combos=Nodes(host).OfType<ComboBox>().Where(c=>new[]{"WallModes","Directions","DimStyleOptions"}.Contains(Source(c))).ToArray();
                    Assert(combos.Length==3,"all three wall selectors");
                    foreach(var combo in combos)
                    {
                        combo.BringIntoView();Drain(view);combo.ApplyTemplate();
                        Assert(combo.IsVisible&&combo.IsEnabled&&combo.ActualWidth>30,"wall selector realized "+Source(combo));
                        var bounds=combo.TransformToAncestor(host).TransformBounds(new Rect(0,0,combo.ActualWidth,combo.ActualHeight));
                        Assert(bounds.Left>=-1&&bounds.Right<=host.ActualWidth+1,"wall selector inside host "+Source(combo));
                        var selected=combo.SelectedItem;var index=combo.SelectedIndex;
                        combo.IsDropDownOpen=true;Drain(view);
                        var popup=combo.Template.FindName("PART_Popup",combo) as Popup;
                        var child=popup?.Child as FrameworkElement;
                        Assert(popup!=null&&popup.IsOpen&&child!=null&&child.ActualWidth>0,"wall popup opened "+Source(combo));
                        Assert(child.ActualWidth<=combo.ActualWidth+2,"wall popup bounded "+Source(combo)+" "+child.ActualWidth+"/"+combo.ActualWidth);
                        Assert(ReferenceEquals(popup.PlacementTarget,combo),"wall popup anchored to selector");
                        var r=child.PointToScreen(new Point(child.ActualWidth,0));
                        var a=combo.PointToScreen(new Point(combo.ActualWidth,0));
                        Assert(r.X<=a.X+3,"wall popup not extending right of selector "+Source(combo));
                        if(Source(combo)=="DimStyleOptions")
                        {
                            Assert(Equals(combo.SelectedItem,longStyle),"long CAD style preserved");
                            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(child.ActualWidth),(int)Math.Ceiling(child.ActualHeight),96,96,PixelFormats.Pbgra32);
                            bitmap.Render(child);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            var suffix=theme=="Tối"?"dark":"light";
                            using(var file=File.Create(Path.Combine(outDir,"wall-dropdown-"+width+"-"+suffix+"-"+lang+".png")))encoder.Save(file);
                        }
                        combo.IsDropDownOpen=false;Drain(view);
                        Assert(combo.SelectedIndex==index&&Equals(combo.SelectedItem,selected),"wall choice not changed by opening popup");
                        openings++;
                    }
                }
                Console.WriteLine("PASS language autonyms: "+languageOpenings+" actual selector popups, 360/470 DIP, light/dark Vi/En, canonical preference keys retained.");
                Console.WriteLine("PASS wall responsive: "+openings+" actual selector popups, 360/470 DIP, dark/light, Vi/En, 120%, long CAD style preserved.");
                Assert(decimalChecks==4,"both CAD separators in both UI languages tested");
                Console.WriteLine("PASS wall CAD decimal: "+decimalChecks+" actual field displays preserve semicolon layers and exact numeric snapshots in Vi/En.");
            }
            finally
            {
                wall.WallMode=oldWallMode;wall.DrawSheets=oldSheets;wall.DrawDimensions=oldDim;
                wall.DimStyle=oldDimStyle;wall.Direction=oldDirection;
                wall.StudGauge=oldGauge;wall.FaceA=oldFaceA;wall.FaceB=oldFaceB;setCadSeparator(".");
                window.Width=oldWidth;window.Height=oldHeight;open();mode.SelectedItem=oldMode;font.SelectedItem=oldFont;
                language.SelectedItem=oldLanguage;Drain(view);close();view.ViewModel.SelectedCeilingTabIndex=oldTab;Drain(view);
            }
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
            Assert(Text(language,"Vi")=="Tiếng Việt"&&Text(language,"En")=="English","English UI language autonyms");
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
            Assert(Text(language,"Vi")=="Tiếng Việt"&&Text(language,"En")=="English","Vietnamese UI language autonyms");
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
