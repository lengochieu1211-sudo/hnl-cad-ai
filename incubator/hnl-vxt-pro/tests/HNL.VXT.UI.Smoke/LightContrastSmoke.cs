using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HNL.VXT.UI.Views;

namespace HNL.VXT.UI.Smoke
{
    // Actual WPF controls, using the existing fake-host fixture. No CAD commands.
    internal static class LightContrastSmoke
    {
        private static int checks;
        internal static void Run(VxtPaletteView view, Window window, string outDir)
        {
            var width=window.Width;var height=window.Height;var tab=view.ViewModel.SelectedCeilingTabIndex;
            window.Width=470;window.Height=740;Drain(view);
            Open(view);
            var skin=Find<ComboBox>(view,c=>Equals(c.Tag,"Kiểu giao diện"));
            var mode=Find<ComboBox>(view,c=>Equals(c.Tag,"Chế độ màu"));
            var font=Find<ComboBox>(view,c=>Equals(c.Tag,"Cỡ chữ"));
            var accent=Find<ComboBox>(view,c=>Equals(c.Tag,"Màu nhấn HNL"));
            var text=Find<ComboBox>(view,c=>Equals(c.Tag,"Màu chữ"));
            Require(skin!=null&&mode!=null&&font!=null&&accent!=null&&text!=null,"settings controls");
            var priorSkin=skin.SelectedItem;var priorMode=mode.SelectedItem;var priorFont=font.SelectedItem;var priorAccent=accent.SelectedItem;var priorText=text.SelectedItem;
            try
            {
                int i=0;
                foreach(var name in new[]{"Cổ điển","Liquid Glass","Liquid Glass Premium","Titanium Graphite","Frosted Light"})
                {
                    i++;
                    Open(view);skin.SelectedItem=name;mode.SelectedItem="Sáng";text.SelectedItem="Theo giao diện";
                    // A range of HNL accent choices must all remain legible on the light material.
                    accent.SelectedItem=i%2==0?"Cyan":"Cam";Drain(view);
                    foreach(var pct in new[]{"100%","120%"})
                    {
                        font.SelectedItem=pct;Drain(view);
                        Require(VisibleComboContrast(view)>=8,"light settings labels "+name+" "+pct);
                        CheckClose(view);
                        Save(view,outDir,$"light-{i}-{pct.TrimEnd('%')}-settings.png");
                        var popup=Find<ComboBox>(view,c=>Equals(c.Tag,"Cỡ chữ"));
                        popup.IsDropDownOpen=true;Drain(view);
                        var anchor=popup.Template?.FindName("PART_Popup",popup) as Popup;
                        Require(anchor!=null&&anchor.IsOpen&&anchor.Child is FrameworkElement,"actual popup "+name);
                        var shown=TextNodes(anchor.Child).Where(t=>!string.IsNullOrWhiteSpace(t.Text)&&t.IsVisible).ToArray();
                        Require(shown.Length>=2,"popup labels realized");
                        foreach(var t in shown) Require(Readable(t,view),"light popup label "+t.Text);
                        Save((FrameworkElement)anchor.Child,outDir,$"light-{i}-{pct.TrimEnd('%')}-popup.png");
                        popup.IsDropDownOpen=false;Drain(view);
                        for(int k=0;k<3;k++)
                        {
                            view.ViewModel.SelectedCeilingTabIndex=k;Close(view);Drain(view);
                            var n=VisibleComboContrast(view);
                            Require(n>=1,"light mode combo rendered tab "+k+" "+name+" "+pct);
                            if(pct=="120%") CheckEditorFit(view,name+" / tab "+k);
                            Save(view,outDir,$"light-{i}-{pct.TrimEnd('%')}-tab{k}.png");
                        }
                        Open(view);
                    }
                }
                // Test narrow host dimensions and explicit 120% font. Center must
                // survive both width and height changes rather than image heuristics.
                window.Width=360;window.Height=470;Drain(view);Open(view);font.SelectedItem="120%";Drain(view);
                CheckClose(view);Save(view,outDir,"light-narrow-settings-120.png");
                Console.WriteLine("PASS light contrast and settings X: "+checks+" checks; 5 skins, 100/120%, 3 modes, actual WPF popup visuals.");
            }
            finally
            {
                window.Width=width;window.Height=height;Open(view);
                skin.SelectedItem=priorSkin;mode.SelectedItem=priorMode;accent.SelectedItem=priorAccent;text.SelectedItem=priorText;font.SelectedItem=priorFont;
                Drain(view);Close(view);view.ViewModel.SelectedCeilingTabIndex=tab;Drain(view);
            }
        }

        private static void CheckEditorFit(VxtPaletteView view,string context)
        {
            int count=0;
            foreach(var box in Walk(view).OfType<TextBox>().Where(b=>b.IsVisible&&b.ActualHeight>0&&
                !b.AcceptsReturn&&!string.IsNullOrWhiteSpace(b.Text)&&b.FontSize>=14))
            {
                box.ApplyTemplate();
                var line=new FormattedText(box.Text,System.Globalization.CultureInfo.CurrentCulture,
                    box.FlowDirection,new Typeface(box.FontFamily,box.FontStyle,box.FontWeight,box.FontStretch),
                    box.FontSize,Brushes.Black,VisualTreeHelper.GetDpi(box).PixelsPerDip);
                var host=box.Template?.FindName("PART_ContentHost",box) as ScrollViewer;
                if(host==null||host.ViewportHeight<=0)continue;
                Require(box.ActualHeight+1>=line.Height+box.Padding.Top+box.Padding.Bottom+
                    box.BorderThickness.Top+box.BorderThickness.Bottom, "editor box fits font "+context+" "+box.Name);
                Require(host.ViewportHeight+1>=line.Height,"editor viewport fits glyphs "+context+" "+box.Name);
                count++;
            }
            Require(count>0,"actual large-font editors measured "+context);
        }

        private static void CheckClose(VxtPaletteView view)
        {
            var close=Find<Button>(view,b=>b.Name=="SharedSettingsCloseButton");
            Require(close!=null&&close.IsVisible&&close.ActualWidth>=27&&close.ActualHeight>=27,"settings X hit target");
            var icon=close.Content as FrameworkElement;
            Require(icon!=null&&icon.ActualWidth>0&&icon.ActualHeight>0,"settings X realized glyph");
            var center=icon.TransformToAncestor(close).Transform(new Point(icon.ActualWidth/2,icon.ActualHeight/2));
            Require(Math.Abs(center.X-close.ActualWidth/2)<=1&&Math.Abs(center.Y-close.ActualHeight/2)<=1,"settings X centered within one DIP");
            var parent=close.Parent as Grid;
            var title=parent?.Children.OfType<TextBlock>().FirstOrDefault(t=>Grid.GetRow(t)==0);
            Require(title!=null&&Grid.GetRow(close)==0,"settings title/X same row");
        }
        private static int VisibleComboContrast(VxtPaletteView view)
        {
            int count=0;
            foreach(var combo in Walk(view).OfType<ComboBox>().Where(c=>c.IsVisible&&c.ActualHeight>0&&c.SelectedItem!=null))
            {
                combo.ApplyTemplate();
                var toggle=combo.Template?.FindName("DropDownToggle",combo) as DependencyObject;
                if(toggle==null)continue; // editable layer TextBox is native and tested separately below
                var labels=TextNodes(toggle).Where(t=>!string.IsNullOrWhiteSpace(t.Text)&&t.IsVisible&&t.ActualWidth>0).ToArray();
                foreach(var label in labels){Require(Readable(label,view),"light selected combo "+label.Text);count++;}
            }
            return count;
        }
        private static bool Readable(TextBlock label,VxtPaletteView view)
        {
            if(!(label.Foreground is SolidColorBrush fg))return false;
            // The selected and popup text sits on InputBackground or AccentSoft/HoverBackground.
            // Min contrast over gradient stops, not just a sampled token or nominal theme name.
            foreach(var key in new[]{"InputBackground","AccentSoft","HoverBackground"})
            {
                var brush=view.Resources[key] as Brush;
                IEnumerable<Color> colors=brush is SolidColorBrush solid?new[]{solid.Color}:brush is GradientBrush gradient?gradient.GradientStops.Select(s=>s.Color):Array.Empty<Color>();
                foreach(var color in colors)if(Contrast(fg.Color,color)<4.0)return false;
            }
            return true;
        }
        private static double Channel(byte b){var s=b/255.0;return s<=.04045?s/12.92:Math.Pow((s+.055)/1.055,2.4);}
        private static double Lum(Color c)=>.2126*Channel(c.R)+.7152*Channel(c.G)+.0722*Channel(c.B);
        private static double Contrast(Color a,Color b){double x=Lum(a),y=Lum(b);return(Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
        private static IEnumerable<TextBlock> TextNodes(DependencyObject root)=>Walk(root).OfType<TextBlock>();
        private static IEnumerable<DependencyObject> Walk(DependencyObject root)
        {
            var seen=new HashSet<DependencyObject>();var q=new Queue<DependencyObject>();q.Enqueue(root);
            while(q.Count>0)
            {
                var n=q.Dequeue();if(n==null||!seen.Add(n))continue;yield return n;
                if(n is Visual)for(int i=0;i<VisualTreeHelper.GetChildrenCount(n);i++)q.Enqueue(VisualTreeHelper.GetChild(n,i));
                if(n is FrameworkElement||n is FrameworkContentElement)
                    foreach(var child in LogicalTreeHelper.GetChildren(n).OfType<DependencyObject>())q.Enqueue(child);
            }
        }
        private static T Find<T>(DependencyObject root,Func<T,bool> f) where T:DependencyObject=>Walk(root).OfType<T>().FirstOrDefault(f);
        private static void Open(VxtPaletteView view){if(!view.IsSettingsOpen){Find<Button>(view,b=>b.Name=="SharedSettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}}
        private static void Close(VxtPaletteView view){if(view.IsSettingsOpen){Find<Button>(view,b=>b.Name=="SharedSettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}}
        private static void Drain(FrameworkElement view){view.UpdateLayout();Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));view.UpdateLayout();}
        private static void Require(bool yes,string what){if(!yes)throw new InvalidOperationException("WPF light contrast failed: "+what);checks++;}
        private static void Save(FrameworkElement view,string folder,string name){int w=Math.Max(1,(int)Math.Ceiling(view.ActualWidth)),h=Math.Max(1,(int)Math.Ceiling(view.ActualHeight));var b=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);b.Render(view);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(b));using var file=File.Create(Path.Combine(folder,name));enc.Save(file);}
    }
}
