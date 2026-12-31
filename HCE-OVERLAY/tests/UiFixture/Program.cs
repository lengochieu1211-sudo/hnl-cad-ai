using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using HNL.CeilingEstimator.AutoCAD;
using Host=Autodesk.AutoCAD.ApplicationServices.Application;
internal static class Program {
    private static int checks,desktopCount;
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [STAThread] public static void Main(string[] args){
        var dest=Path.GetFullPath(args.Length>0?args[0]:"hce-ui-evidence");Directory.CreateDirectory(dest);
        new HceUiPreferences().Save(); // isolated Windows runner fixture profile ONLY
        var app=new System.Windows.Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var view=new HcePaletteView();
        var window=new Window{Title="HCE actual WPF fixture (not AutoCAD)",Width=420,Height=700,WindowStartupLocation=WindowStartupLocation.Manual,Left=10,Top=10,Topmost=true,Content=view};
        window.Show();Flush(view);
        var main=Walk(view).OfType<ComboBox>().Where(x=>x.Tag is string[]).ToArray();
        Check("actual calculator 5 real mode selectors",main.Length==5);
        var mode=main.Single(x=>((string[])x.Tag).SequenceEqual(new[]{"S","D","M"}));
        mode.SelectedIndex=1;Flush(view);
        var profile=HceLegacyProfiles.For(Host.DocumentManager.MdiActiveDocument.Database);
        Check("native view mode binding selects D",profile.Module=="D");
        var labelLayer=Walk(view).OfType<ComboBox>().Single(x=>x.Name=="hceLabelLayer");
        var tableLayer=Walk(view).OfType<ComboBox>().Single(x=>x.Name=="hceTableLayer");
        Check("default layer behavior unchanged",labelLayer.SelectedIndex==0&&tableLayer.SelectedIndex==0&&profile.LabelLayer==""&&profile.TableLayer=="");
        var layerGroup=Walk(view).OfType<Expander>().Single(x=>x.Name=="hceLayerSettings");
        var sizeGroup=Walk(view).OfType<Expander>().Single(x=>x.Name=="hceSizeSettings");
        var tableStyle=Walk(view).OfType<ComboBox>().Single(x=>x.Name=="hceCadTableStyle");
        var textStyle=Walk(view).OfType<ComboBox>().Single(x=>x.Name=="hceCadTextStyle");
        var tableHeight=Walk(view).OfType<TextBox>().Single(x=>x.Name=="hceTableTextHeight");
        var labelHeight=Walk(view).OfType<TextBox>().Single(x=>x.Name=="hceLabelTextHeight");
        Check("HCF-style output cards initially collapsed and independent",!layerGroup.IsExpanded&&!sizeGroup.IsExpanded&&ReferenceEquals(layerGroup.Style,sizeGroup.Style));
        Check("layer card owns both real DWG layer selectors only",Walk((DependencyObject)layerGroup.Content).OfType<ComboBox>().SequenceEqual(new[]{labelLayer,tableLayer}));
        Check("size/style card owns both real styles and numeric heights",Walk((DependencyObject)sizeGroup.Content).OfType<ComboBox>().SequenceEqual(new[]{tableStyle,textStyle})&&Walk((DependencyObject)sizeGroup.Content).OfType<TextBox>().SequenceEqual(new[]{tableHeight,labelHeight}));
        Check("four unwanted persistent explanations removed",!Walk(view).OfType<TextBlock>().Any(t=>
            t.Text.Contains("HCE không vẽ Dim")||t.Text.Contains("Ngôn ngữ hiện tại: Vi.")||
            t.Text.Contains("Cấu hình lần tính tiếp theo:")||t.Text.Contains("Cấu hình hiện tại")||
            t.Text.Contains("03  Kết quả")||t.Text.Contains("Chưa hỗ trợ xem trước hình học bố trí tấm.")));
        var calcButton=Walk(view).OfType<Button>().Single(t=>Equals(t.Content,"Chọn Hatch và tạo bảng"));
        Check("calculation provenance and preview limitation remain only in tooltip",
            calcButton.ToolTip is string hint&&hint.Contains("Cấu hình lần tính tiếp theo:")&&hint.Contains("chưa hỗ trợ xem trước"));
        var validation=Walk(view).OfType<TextBlock>().Single(t=>t.Name=="hceSettingsValidation");
        Check("no blank error footer for valid profile",validation.Visibility==Visibility.Collapsed);
        void ExpandCollapse(Expander group,bool expand){
            var peer=new System.Windows.Automation.Peers.ExpanderAutomationPeer(group);
            var provider=(System.Windows.Automation.Provider.IExpandCollapseProvider?)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.ExpandCollapse);
            if(provider==null)throw new InvalidOperationException("Missing real expander automation pattern");
            if(expand)provider.Expand();else provider.Collapse();Flush(view);
        }
        ExpandCollapse(layerGroup,true);Check("actual layer expand reveals both selectors",layerGroup.IsExpanded&&labelLayer.IsVisible&&tableLayer.IsVisible&&!sizeGroup.IsExpanded);
        ExpandCollapse(sizeGroup,true);Check("actual size expand reveals real styles and heights",sizeGroup.IsExpanded&&tableStyle.IsVisible&&textStyle.IsVisible&&tableHeight.IsVisible&&labelHeight.IsVisible);
        labelLayer.SelectedItem="USER_LAYER";tableLayer.SelectedItem="HNL_HCE_TABLE";
        tableStyle.SelectedItem="User_Table";textStyle.SelectedItem="User_Text";
        tableHeight.Text="125";tableHeight.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Flush(view);
        labelHeight.Text="150";labelHeight.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Flush(view);
        Check("independent layer choice and actual profile binding",profile.LabelLayer=="USER_LAYER"&&profile.TableLayer=="HNL_HCE_TABLE");
        Check("independent styles and dimensions preserve actual profile binding",profile.CadTableStyle=="User_Table"&&profile.TableTextStyle=="User_Text"&&Math.Abs(profile.TableTextHeight-125)<1e-9&&Math.Abs(profile.LabelTextHeight-150)<1e-9);
        tableHeight.Text="-1";tableHeight.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Flush(view);
        Check("real invalid numeric setting still shows actual validation",validation.Visibility==Visibility.Visible&&validation.Text.Contains("Cao chữ bảng")&&Math.Abs(profile.TableTextHeight-125)<1e-9);
        tableHeight.Text="125";tableHeight.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Flush(view);
        Check("corrected input removes error footer",validation.Visibility==Visibility.Collapsed);
        ExpandCollapse(sizeGroup,false);ExpandCollapse(layerGroup,false);
        Check("collapse hides options without clearing settings or invoking CAD",!tableStyle.IsVisible&&!labelLayer.IsVisible&&profile.CadTableStyle=="User_Table"&&profile.LabelLayer=="USER_LAYER"&&Host.DocumentManager.MdiActiveDocument.Commands.Count==0);
        ExpandCollapse(sizeGroup,true);ExpandCollapse(layerGroup,true);
        Check("reopen retains selected resource names and size fields",Equals(tableStyle.SelectedItem,"User_Table")&&Equals(textStyle.SelectedItem,"User_Text")&&Equals(labelLayer.SelectedItem,"USER_LAYER")&&tableHeight.Text=="125");
        var gear=Walk(view).OfType<Button>().Single(x=>x.Name=="hceAppearanceGear");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        var choices=Walk(view).OfType<ComboBox>().Where(x=>x.Name.StartsWith("appearance")).ToDictionary(x=>x.Name);
        Check("9 appearance preferences accessible",choices.Count==9&&choices.Values.All(x=>x.IsVisible)&&!mode.IsVisible);
        Check("settings close aligned with title",Walk(view).OfType<Button>().Any(x=>x.Name=="hceCloseAppearance"&&x.IsVisible&&x.ActualHeight>0));
        var language=choices["appearanceLanguage"];
        Check("language full autonyms",language.Items.Cast<string>().SequenceEqual(new[]{"Tiếng Việt","English"}));
        language.SelectedItem="English";Flush(view);
        Check("English setting labels and persisted choice",Walk(view).OfType<TextBlock>().Any(x=>x.IsVisible&&x.Text=="Language")&&HceUiPreferences.Load().Language=="English");
        Save(window,view,dest,"08-settings-english");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        Check("English calculator controls and stable profile",Equals(calcButton.Content,"Select Hatch and create table")&&profile.Module=="D"&&Equals(tableStyle.SelectedItem,"User_Table")&&Equals(labelLayer.SelectedItem,"USER_LAYER"));
        Check("English option template translates display without changing canonical choice",mode.SelectedItem as string=="Tấm dài"&&mode.ItemTemplate!=null);
        Save(window,view,dest,"08-calculator-english");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);language.SelectedItem="Tiếng Việt";Flush(view);
        Check("Vietnamese restored and saved",Equals(calcButton.Content,"Chọn Hatch và tạo bảng")&&HceUiPreferences.Load().Language=="Tiếng Việt");
        int i=0;
        foreach(var skin in HceUiPreferences.AppearanceKinds){
            choices["appearanceAppearanceKind"].SelectedItem=skin;
            choices["appearanceThemeMode"].SelectedItem="Tối";Flush(view);
            Check("HCF material "+skin,(view.Resources["AppBackground"] is LinearGradientBrush)==(skin!="Cổ điển"));
            choices["appearanceTextScale"].SelectedItem="100%";Flush(view);
            Check("settings 12 DIP field "+skin,Math.Abs(choices["appearanceAppearanceKind"].FontSize-12)<.01&&choices["appearanceAppearanceKind"].ActualHeight>=27);
            VerifyFormRhythm(view,skin+" settings 100",27,4);
            Save(window,view,dest,(++i).ToString("00")+"-settings");
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
            Check("actual calculator preserved "+skin,mode.IsVisible&&mode.SelectedIndex==1&&profile.Module=="D");
            VerifyFormRhythm(view,skin+" calculator 100",27,4);
            Save(window,view,dest,i.ToString("00")+"-calculator");
            Check("layer card has selectors only; no resource command button "+skin,!Walk((DependencyObject)layerGroup.Content).OfType<Button>().Any());
            tableLayer.BringIntoView();Flush(view);Save(window,view,dest,i.ToString("00")+"-layer-size-settings");
            Check("resource controls readable "+skin,tableHeight.ActualHeight>=27&&labelLayer.ActualHeight>=27&&tableStyle.ActualWidth>30&&layerGroup.IsExpanded&&sizeGroup.IsExpanded);
            VerifyScrollMotion(window,view,mode,skin+" dark",skin=="Liquid Glass"||skin=="Liquid Glass Premium");
            mode.IsDropDownOpen=true;Flush(view);Check("native WPF dropdown opens "+skin,mode.IsDropDownOpen);
            mode.IsDropDownOpen=false;Flush(view);
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        }
        foreach(var glass in new[]{"Liquid Glass","Liquid Glass Premium"}){
            choices["appearanceAppearanceKind"].SelectedItem=glass;
            choices["appearanceThemeMode"].SelectedItem="Sáng";Flush(view);
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
            VerifyScrollMotion(window,view,mode,glass+" light",true);
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        }
        choices["appearanceAppearanceKind"].SelectedItem="Liquid Glass";
        choices["appearanceThemeMode"].SelectedItem="Sáng";choices["appearanceAccentColor"].SelectedItem="Cam";
        choices["appearanceTextColor"].SelectedItem="Xanh HNL";choices["appearanceTextScale"].SelectedItem="120%";
        choices["appearanceRowSpacing"].SelectedItem="Thoáng";choices["appearanceColumnSpacing"].SelectedItem="Gọn";choices["appearanceCardSpacing"].SelectedItem="Thoáng";
        Flush(view);Check("HCF light + 120 percent actual settings",Math.Abs(choices["appearanceAppearanceKind"].FontSize-14.4)<.01);
        VerifyFormRhythm(view,"settings 120 spacious",35,8);
        Save(window,view,dest,"06-settings-120");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        Check("never changed user CAD calculation profile",mode.SelectedIndex==1&&profile.Module=="D"&&profile.LabelLayer=="USER_LAYER"&&profile.TableLayer=="HNL_HCE_TABLE"&&Host.DocumentManager.MdiActiveDocument.Commands.Count==0);
        Save(window,view,dest,"06-calculator-120");
        labelHeight.BringIntoView();Flush(view);Save(window,view,dest,"06-size-settings-120");
        tableLayer.BringIntoView();Flush(view);Save(window,view,dest,"06-layer-settings-120");
        window.Width=360;window.Height=535;Flush(view);
        Check("narrow actual client not clipped",view.ActualWidth<=window.ActualWidth&&gear.PointToScreen(new Point(gear.ActualWidth,0)).X<=view.PointToScreen(new Point(view.ActualWidth,0)).X+.5);
        VerifyFormRhythm(view,"calculator narrow 120 spacious",35,8);
        Save(window,view,dest,"07-narrow-calculator");
        foreach(var index in new[]{0,2,1}){mode.SelectedIndex=index;Flush(view);VerifyFormRhythm(view,"panel mode "+index+" 120",35,8);}
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        choices["appearanceRowSpacing"].SelectedItem="Tiêu chuẩn";Flush(view);VerifyFormRhythm(view,"settings standard 120",35,6);
        choices["appearanceRowSpacing"].SelectedItem="Thoáng";Flush(view);
        Save(window,view,dest,"07-narrow-settings-120");
        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Flush(view);
        var sizeBounds=tableHeight.TransformToAncestor(sizeGroup).TransformBounds(new Rect(0,0,tableHeight.ActualWidth,tableHeight.ActualHeight));
        var layerBounds=tableLayer.TransformToAncestor(layerGroup).TransformBounds(new Rect(0,0,tableLayer.ActualWidth,tableLayer.ActualHeight));
        Check("resource fields fit 360 DIP and 120 percent",sizeBounds.Right<=sizeGroup.ActualWidth+1&&layerBounds.Right<=layerGroup.ActualWidth+1&&tableHeight.ActualHeight>=32&&tableLayer.ActualHeight>=32);
        labelHeight.BringIntoView();Flush(view);Save(window,view,dest,"07-narrow-size-settings");
        tableLayer.BringIntoView();Flush(view);Save(window,view,dest,"07-narrow-layer-settings");
        Check("appearance changes do not overwrite new split group data",profile.CadTableStyle=="User_Table"&&profile.TableTextStyle=="User_Text"&&Math.Abs(profile.TableTextHeight-125)<1e-9&&Math.Abs(profile.LabelTextHeight-150)<1e-9);
        Check("palette has no resource creation button or implicit command",!Walk(view).OfType<Button>().Any(x=>Equals(x.Content,"Tạo tài nguyên HNL")||Equals(x.Content,"Create HNL resources"))&&Host.DocumentManager.MdiActiveDocument.Commands.Count==0);
        var stage=Walk(view).OfType<TextBlock>().Single(x=>x.Name=="hceStatusStage");
        var percent=Walk(view).OfType<TextBlock>().Single(x=>x.Name=="hceStatusPercent");
        var bar=Walk(view).OfType<ProgressBar>().Single(x=>x.Name=="hceStatusProgress");
        var footer=Walk(view).OfType<Border>().Single(x=>x.Name=="hceStatusFooter");
        view.UpdateWorkProgress(0,"Sẵn sàng tính tấm.",false);Flush(view);
        Check("idle footer only status, no dash or empty stripe",stage.Text=="Sẵn sàng tính tấm."&&percent.Visibility==Visibility.Collapsed&&bar.Visibility==Visibility.Collapsed&&footer.ActualHeight<42);
        Rect Bounds(FrameworkElement x)=>x.TransformToAncestor(view).TransformBounds(new Rect(0,0,x.ActualWidth,x.ActualHeight));
        void VerifyFooterAlignment(string label){

            var stageRect=Bounds(stage); var gearRect=Bounds(gear); var footerRect=Bounds(footer);
            var stop=Walk(view).OfType<Button>().Single(x=>x.Name=="hceStopButton");
            var rail=Walk(view).OfType<Grid>().Single(x=>x.Name=="hceRightRail");
            var stopRect=Bounds(stop);var railRect=Bounds(rail);
            Check(label+" gear and stop share same vertical rail center",Math.Abs(stopRect.X+stopRect.Width/2-gearRect.X-gearRect.Width/2)<=1.0&&Math.Abs(gearRect.Width-stopRect.Width)<1.0&&Math.Abs(gearRect.Height-stopRect.Height)<1.0);
            Check(label+" separate status footer and right rail",Math.Abs(footerRect.Right-railRect.Left)<=1.0&&railRect.Contains(gearRect)&&railRect.Contains(stopRect)&&stageRect.Right<=railRect.Left+1);
            Check(label+" stop and gear do not overlap",stopRect.Bottom<=gearRect.Top+1);
            if(label=="idle")Check("idle row baseline aligns alongside gear",Math.Abs(stageRect.Y+stageRect.Height/2-gearRect.Y-gearRect.Height/2)<=1.0);
            var bodyScroll=Walk(view).OfType<ScrollViewer>().Where(x=>x.IsVisible&&x.ScrollableHeight>20).OrderByDescending(x=>x.ScrollableHeight).FirstOrDefault();
            Check(label+" scrolling area above footer",bodyScroll==null||Bounds(bodyScroll).Bottom<=footerRect.Top+1);
        }
        VerifyFooterAlignment("idle");
        Save(window,view,dest,"09-footer-idle");
        view.UpdateWorkProgress(35,"Phân tích Hatch",false);Flush(view);
        Check("actual real progress displayed",bar.Value==35&&bar.IsVisible&&percent.Text=="35%"&&percent.IsVisible);
        VerifyFooterAlignment("busy");
        Save(window,view,dest,"09-footer-busy-35");
        view.UpdateWorkProgress(0,"Phân tích Hatch",true);Flush(view);
        Check("unknown work shows no fake percentage",bar.IsVisible&&bar.IsIndeterminate&&percent.Visibility==Visibility.Collapsed);
        view.UpdateWorkProgress(100,"Hoàn tất bảng S",false);Flush(view);
        Check("completed shows real 100 but no empty stripe",percent.IsVisible&&percent.Text=="100%"&&bar.Visibility==Visibility.Collapsed);
        VerifyFooterAlignment("completed");
        Save(window,view,dest,"09-footer-completed");
        view.UpdateWorkProgress(0,"Đã đổi cấu hình - cần chọn Hatch và tính lại (bảng CAD cũ giữ nguyên)",false);Flush(view);
        Check("stale result shows warning without fake percentage",percent.Visibility==Visibility.Collapsed&&bar.Visibility==Visibility.Collapsed&&stage.Text.StartsWith("Đã đổi cấu hình"));
        VerifyFooterAlignment("stale");
        Save(window,view,dest,"09-footer-stale");
        var oldHeight=window.Height;window.Height=155;Flush(view);VerifyFooterAlignment("short rail");Save(window,view,dest,"09-footer-short-rail");window.Height=oldHeight;Flush(view);
        File.WriteAllText(Path.Combine(dest,"SMOKE.txt"),$"PASS {checks} checks; {desktopCount} actual foreground desktop captures; fake host ONLY, not AutoCAD runtime.");
        Console.WriteLine($"HCE UI FIXTURE PASS {checks}/{checks}; desktop={desktopCount}");
        window.Close();app.Shutdown();
    }
    private static void VerifyFormRhythm(HcePaletteView view,string context,double editHeight,double rowGap)
    {
        var gear=Walk(view).OfType<Button>().Single(x=>x.Name=="hceAppearanceGear");
        var stop=Walk(view).OfType<Button>().Single(x=>x.Name=="hceStopButton");
        var rail=Walk(view).OfType<Grid>().Single(x=>x.Name=="hceRightRail");
        var footer=Walk(view).OfType<Border>().Single(x=>x.Name=="hceStatusFooter");
        Rect B(FrameworkElement e)=>e.TransformToAncestor(view).TransformBounds(new Rect(0,0,e.ActualWidth,e.ActualHeight));
        var g=B(gear);var s=B(stop);var r=B(rail);var f=B(footer);
        Check(context+" aligned stop and gear on independent rail",r.Contains(g)&&r.Contains(s)&&Math.Abs(g.X+g.Width/2-s.X-s.Width/2)<=1&&s.Bottom<=g.Top+1&&Math.Abs(f.Right-r.Left)<=1);
        var rows=Walk(view).OfType<Grid>().Where(x=>x.IsVisible&&Equals(x.Tag,"HCEAppearanceField")&&
            x.Children.OfType<Control>().Any(c=>Grid.GetColumn(c)==1&&(c is ComboBox||c is CheckBox||c is TextBox))).ToArray();
        Check(context+" has real form rows",rows.Length>=5);
        foreach(var row in rows)
        {
            var label=row.Children.OfType<TextBlock>().First(x=>Grid.GetColumn(x)==0);
            var editor=row.Children.OfType<Control>().First(c=>Grid.GetColumn(c)==1&&(c is ComboBox||c is CheckBox||c is TextBox));
            var l=label.TransformToAncestor(row).TransformBounds(new Rect(0,0,label.ActualWidth,label.ActualHeight));
            var e=editor.TransformToAncestor(row).TransformBounds(new Rect(0,0,editor.ActualWidth,editor.ActualHeight));
            Check(context+" consistent actual editor height "+label.Text,Math.Abs(editor.ActualHeight-editHeight)<=1.0&&row.ActualHeight+1>=editHeight);
            Check(context+" centered label/editor "+label.Text,Math.Abs(l.Y+l.Height/2-e.Y-e.Height/2)<=1.0);
            Check(context+" row gap and no overflow "+label.Text,Math.Abs(row.Margin.Bottom-rowGap)<.01&&row.Margin.Top==0&&e.Right<=row.ActualWidth+1&&l.Right<=e.Left+1);
            if(row.Parent is StackPanel parent)
            {
                int at=parent.Children.IndexOf(row);
                if(at+1<parent.Children.Count&&parent.Children[at+1] is Grid next&&next.IsVisible&&Equals(next.Tag,"HCEAppearanceField"))
                {
                    var a=row.TransformToAncestor(parent).TransformBounds(new Rect(0,0,row.ActualWidth,row.ActualHeight));
                    var b=next.TransformToAncestor(parent).TransformBounds(new Rect(0,0,next.ActualWidth,next.ActualHeight));
                    Check(context+" measured sibling spacing "+label.Text,Math.Abs(b.Top-a.Bottom-rowGap)<=1.0);
                }
            }
        }
        foreach(var button in Walk(view).OfType<Button>().Where(x=>x.IsVisible&&Equals(x.Tag,"HCEActionButton")))
            Check(context+" action row spacing "+button.Content,button.Margin.Top==0&&Math.Abs(button.Margin.Bottom-rowGap)<.01&&button.ActualHeight+1>=editHeight);
    }
    private static void VerifyScrollMotion(Window win,HcePaletteView view,ComboBox mode,string label,bool glass)
    {
        double oldHeight=win.Height;
        win.Height=420;Flush(view);
        var scroll=Walk(view).OfType<ScrollViewer>().Where(x=>x.IsVisible&&x.ScrollableHeight>20)
            .OrderByDescending(x=>x.ScrollableHeight).FirstOrDefault();
        Check(label+" real calculator scroll surface",scroll!=null);
        scroll.ScrollToTop();Flush(view);Thread.Sleep(260);Flush(view);
        var brush=view.Resources["AppBackground"];var template=mode.Template;
        var target=Math.Min(90,scroll.ScrollableHeight);
        scroll.ScrollToVerticalOffset(target);Flush(view);
        Check(label+" scroll down offset",scroll.VerticalOffset>0);
        Check(label+" inherited hover policy down",HceScrollInteraction.GetSuppressHover(view)==glass&&HceScrollInteraction.GetSuppressHover(mode)==glass);
        Check(label+" stable resources and template",ReferenceEquals(brush,view.Resources["AppBackground"])&&ReferenceEquals(template,mode.Template));
        scroll.ScrollToTop();Flush(view);
        Check(label+" scroll up offset and policy",scroll.VerticalOffset<.01&&HceScrollInteraction.GetSuppressHover(view)==glass);
        Thread.Sleep(260);Flush(view);
        Check(label+" idle restores hover",!HceScrollInteraction.GetSuppressHover(view)&&!HceScrollInteraction.GetSuppressHover(mode));
        win.Height=oldHeight;Flush(view);
    }
    private static IEnumerable<DependencyObject> Walk(DependencyObject d){yield return d;foreach(var x in LogicalTreeHelper.GetChildren(d))if(x is DependencyObject child)foreach(var e in Walk(child))yield return e;}
    private static void Check(string label,bool pass){if(!pass)throw new InvalidOperationException("FAIL "+label);checks++;Console.WriteLine("PASS "+label);}
    private static void Flush(FrameworkElement el){el.UpdateLayout();el.Dispatcher.Invoke(()=>{},DispatcherPriority.ApplicationIdle);}
    private static void Save(Window w,FrameworkElement view,string dir,string name){
        w.Activate();Flush(view);Thread.Sleep(100);Flush(view);
        var size=new System.Drawing.Size(Math.Max(1,(int)view.ActualWidth),Math.Max(1,(int)view.ActualHeight));
        var pt=view.PointToScreen(new Point(0,0));var rect=new System.Drawing.Rectangle((int)pt.X,(int)pt.Y,size.Width,size.Height);var screen=System.Windows.Forms.Screen.FromPoint(rect.Location);
        rect=System.Drawing.Rectangle.Intersect(rect,screen.Bounds);
        if(GetForegroundWindow()==new WindowInteropHelper(w).Handle && rect.Width>0&&rect.Height>0){
            using var shot=new System.Drawing.Bitmap(rect.Width,rect.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using(var g=System.Drawing.Graphics.FromImage(shot))g.CopyFromScreen(rect.Location,System.Drawing.Point.Empty,rect.Size);
            shot.Save(Path.Combine(dir,"desktop-"+name+".png"),System.Drawing.Imaging.ImageFormat.Png);desktopCount++;
        }else{
            var bmp=new RenderTargetBitmap(size.Width,size.Height,96,96,PixelFormats.Pbgra32);bmp.Render(view);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var fs=File.Create(Path.Combine(dir,"render-not-desktop-"+name+".png"));png.Save(fs);
        }
    }
}
