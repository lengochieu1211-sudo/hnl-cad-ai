using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HNL.VXT.UI.Views;

namespace HNL.VXT.UI.Smoke
{
    internal static class LayerDisplaySmoke
    {
        private static void Require(bool condition,string message)
        {if(!condition)throw new InvalidOperationException("Layer display smoke: "+message);}
        private static IEnumerable<DependencyObject> Tree(DependencyObject root)
        {
            var q=new Queue<DependencyObject>();var seen=new HashSet<DependencyObject>();q.Enqueue(root);
            while(q.Count>0)
            {
                var node=q.Dequeue();if(node==null||!seen.Add(node))continue;yield return node;
                if(node is Visual)for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)q.Enqueue(VisualTreeHelper.GetChild(node,i));
                if(node is FrameworkElement||node is FrameworkContentElement)
                    foreach(var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())q.Enqueue(child);
            }
        }
        private static T Find<T>(DependencyObject root,Func<T,bool> f) where T:DependencyObject=>Tree(root).OfType<T>().FirstOrDefault(f);
        private static void Drain(FrameworkElement view)
        {view.UpdateLayout();Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));view.UpdateLayout();}
        private static void Save(FrameworkElement view,string folder,string name,double dpi)
        {
            var scale=dpi/96.0;var bitmap=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*scale),(int)Math.Ceiling(view.ActualHeight*scale),dpi,dpi,PixelFormats.Pbgra32);
            bitmap.Render(view);
            var stride=bitmap.PixelWidth*4;var pixels=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(pixels,stride,0);
            Require(pixels.Where((value,index)=>index%4==3&&value>0).Count()>bitmap.PixelWidth*bitmap.PixelHeight/2,"visible screenshot alpha");
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var file=File.Create(Path.Combine(folder,name));png.Save(file);
        }
        internal static void Run(VxtPaletteView view,Window window,string folder)
        {
            window.Width=470;window.Height=740;
            view.ViewModel.SelectedCeilingTabIndex=0;Drain(view);
            var gear=Find<Button>(view,b=>b.Name=="SharedSettingsButton");
            var card=Find<Border>(view,b=>Equals(b.Tag,"HNL_VXT_FIXED_LAYER_DIM"));
            Require(gear!=null&&card!=null,"actual concealed Layer & display card");
            var root=card.Child as Expander;Require(root!=null,"actual section expander");
            var subs=((StackPanel)root.Content).Children.OfType<Expander>().ToArray();
            Require(subs.Length==5,"XC/XP/Ty/DIM/board layer sections");
            var commonExpander=(Style)view.TryFindResource(typeof(Expander));
            var old=(Style)view.TryFindResource("SubExpanderStyle");
            var commonCombo=(Style)view.TryFindResource(typeof(ComboBox));
            Require(commonExpander!=null&&old!=null&&commonCombo!=null,"shared and baseline templates");
            Require(subs.All(e=>ReferenceEquals(e.Style,commonExpander)),"all nested expanders use common HCF style");
            foreach(var theme in new[]{"Tối","Sáng"})
            foreach(var scale in new[]{"100%","120%"})
            {
                if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                var mode=Find<ComboBox>(view,c=>Equals(c.Tag,"Chế độ màu"));
                var size=Find<ComboBox>(view,c=>Equals(c.Tag,"Cỡ chữ"));
                Require(mode!=null&&size!=null,"live theme/scale settings");
                mode.SelectedItem=theme;size.SelectedItem=scale;Drain(view);
                mode.ApplyTemplate();var standardTemplate=mode.Template;
                Require(standardTemplate!=null,"real common HCF settings dropdown template");
                gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                root.IsExpanded=true;
                for(int i=0;i<subs.Length;i++)subs[i].IsExpanded=i==0||i==3||i==4;
                Drain(view);card.BringIntoView();Drain(view);
                var combos=Tree(card).OfType<ComboBox>().ToArray();
                Require(combos.Length==13,"13 color/linetype/lineweight/DIM style selectors");
                var selected=combos.Select(x=>x.SelectedItem).ToArray();
                foreach(var combo in combos)
                {
                    combo.ApplyTemplate();
                    Require(ReferenceEquals(combo.Style,commonCombo)&&ReferenceEquals(combo.Template,standardTemplate),"same selector style/template as HCF settings");
                }
                var themeName=theme=="Tối"?"dark":"light";
                var suffix=themeName+"-"+scale.Replace("%","");
                // Render baseline subsection template only to document the actual previous visual,
                // without changing product source or selected model values.
                foreach(var sub in subs)sub.Style=old;
                Drain(view);card.BringIntoView();Drain(view);Save(view,folder,"layer-display-before-"+suffix+".png",144);
                foreach(var sub in subs)sub.Style=commonExpander;
                Drain(view);card.BringIntoView();Drain(view);
                Require(subs.All(e=>ReferenceEquals(e.Template,root.Template)),"same native HCF expander template");
                Require(selected.SequenceEqual(combos.Select(x=>x.SelectedItem)),"selected resources preserved");
                Save(view,folder,"layer-display-after-"+suffix+".png",144);
                Save(view,folder,"layer-display-full-"+suffix+".png",144);
            }
            Console.WriteLine("PASS Layer/display: 5 sections common chevron, 13 native HCF selectors, both themes x 100/120%, resource selections retained, actual comparative renders.");
        }
    }
}
