using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HNL.VXT.Core.Models;
using HNL.VXT.Core.Drafting;
using HNL.VXT.UI.Hosting;
using HNL.VXT.UI.Views;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.UI.Smoke
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Run in isolated CI only; the real palette remembers UI preferences.");
            var outDir = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "hcf-ui-smoke");
            Directory.CreateDirectory(outDir);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var host = new FakeHost();
            var view = new VxtPaletteView(host);
            var window = new Window { Width = 470, Height = 740, WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Content = view, Title = "HCF CI WPF test" };
            try
            {
                window.Show();
                Drain(view);
                VxtPaletteLocalMainUi.Apply(view);
                VxtPaletteCompactTuner.Apply(view, host, view.ViewModel);
                VxtPaletteRuntimePolish.Apply(view);
                VxtPaletteOptimizerUi.Apply(view);
                VxtPaletteView.ApplyLayerDimComboThemeFix(view);
                VxtPaletteSectionOrder.Apply(view);
                VxtPaletteToggleCompact.Apply(view);
                VxtPalettePreviewLegend.Apply(view);
                VxtPaletteTypography.Apply(view);
                VxtPaletteVisualIdentity.Apply(view);
                VxtPalettePropertiesLayout.Apply(view);
                VxtPaletteView.RefreshLayerDimComboTheme(view);
                VxtPaletteView.RefreshAllComboTheme(view);
                view.CompletePaletteLanguage();
                Drain(view);

                // Exercise the same numeric control used across the concealed and lay-in forms.
                var numeric=Find<HNL.VXT.UI.Controls.HnlNumericBox>(view,n=>n.GetBindingExpression(HNL.VXT.UI.Controls.HnlNumericBox.ValueProperty)?.ParentBinding.Path?.Path=="FurringSpacing");
                Require(numeric!=null,"actual furring numeric box");
                var numericText=Find<TextBox>(numeric,t=>t.Name=="ValueTextBox");
                Require(numericText!=null,"numeric editor");
                var originalNumeric=numeric.Value;
                numericText.Text="12,5";Drain(view);Require(Math.Abs(numeric.Value-12.5)<1e-9,"comma decimal");
                numericText.Text="12.5";Drain(view);Require(Math.Abs(numeric.Value-12.5)<1e-9,"dot decimal");
                numericText.Text="1220/3";numericText.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Drain(view);
                Require(Math.Abs(numeric.Value-1220.0/3)<1e-9,"formula retains exact value");
                numericText.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Drain(view);
                Require(Math.Abs(numeric.Value-1220.0/3)<1e-9,"untouched rounded display cannot round source");
                numericText.Text="1,234.5";numericText.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Drain(view);
                Require(Math.Abs(numeric.Value-1220.0/3)<1e-9,"reject mixed grouping and restore value");
                Require(!Equals(numericText.BorderBrush,Brushes.IndianRed)&&
                    numericText.ReadLocalValue(Control.BorderThicknessProperty)==DependencyProperty.UnsetValue,
                    "invalid numeric edit restored by LostFocus must clear error without reducing text viewport");
                host.DecimalSeparator=",";view.RefreshCadDecimal(true);Drain(view);
                Require(numericText.Text=="406,67"&&Math.Abs(numeric.Value-1220.0/3)<1e-9,"CAD comma format preserves exact value");
                Require(view.ViewModel.WallDraft.StudGauge=="0,55","CAD comma draft value");
                host.DecimalSeparator=".";view.RefreshCadDecimal(true);Drain(view);
                Require(numericText.Text=="406.67"&&view.ViewModel.WallDraft.StudGauge=="0.55","CAD dot format and draft value");
                numeric.Value=originalNumeric;Drain(view);

                // Keep the actual drawing settings non-default so accidental resets are detectable.
                view.ViewModel.MainMinSpacing = 725;
                view.ViewModel.SetBoundaryStatus("✓ Đã chọn 1 mảng trần", true);
                Drain(view);
                // Use the real palette Button/Loaded click handler, not a direct
                // ViewModel command. Native warning can coexist with ZERO HARD
                // plan constraints, and repeated Preview must retain the action.
                var create=Find<Button>(view,b=>b.Name=="ConcealedCreateButton");
                Require(create!=null,"actual concealed Create button");
                view.ViewModel.SetConstraintDiagnostics(null);
                view.ViewModel.SetNativeFootprintWarning();Drain(view);
                Require(view.ViewModel.OverrideableHardConstraintCount==0&&view.ViewModel.HasCreateWarning&&
                    Equals(create.Content,"Tạo có cảnh báo"),"native-only warning changes actual button");
                create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                Require(host.WarningCreateCalls==1&&host.CreateCalls==0,"actual warning button routes WARN with zero HARD");
                view.ViewModel.SetConstraintDiagnostics(null);Drain(view);
                Require(view.ViewModel.HasCreateWarning&&Equals(create.Content,"Tạo có cảnh báo"),"plan refresh retains native warning");
                create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                Require(host.WarningCreateCalls==2&&host.CreateCalls==0,"actual second click preserves WARN");
                view.ViewModel.SetBoundaryStatus("✓ Đã chọn 1 mảng trần",true);Drain(view);
                Require(!view.ViewModel.HasCreateWarning,"new boundary clears native-only warning");
                view.ViewModel.RetainExplicitWarningRetry();view.ViewModel.SetConstraintDiagnostics(null);Drain(view);
                Require(Equals(create.Content,"Tạo có cảnh báo"),"consumed Preview retains explicit warning intent");
                create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                Require(host.WarningCreateCalls==3&&host.CreateCalls==0,"explicit retry routes WARN");
                view.ViewModel.ClearCreateWarning();Drain(view);
                create.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                Require(host.WarningCreateCalls==3&&host.CreateCalls==1,"normal Create remains separate");
                Console.WriteLine("PASS actual concealed Create button: native-only warning, repeated Preview, explicit pending-preview retry, normal route.");
                var settingsBefore = view.ViewModel.Snapshot();
                var layBefore = view.ViewModel.LayIn.Snapshot();
                var callsBefore = host.PreviewCalls;
                Button gear = Find<Button>(view, b => b.Name == "SharedSettingsButton");
                Require(gear != null, "shared settings gear exists");
                gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Drain(view);
                Require(view.IsSettingsOpen && !view.IsSettingsClosed, "gear opens shared settings");
                var skin = Find<ComboBox>(view, c => Equals(c.Tag, "Kiểu giao diện"));
                var language = Find<ComboBox>(view, c => Equals(c.Tag, "Ngôn ngữ"));
                Require(skin != null && language != null, "skin/language live controls");
                Require(skin.Items.Count == 5, "five skin choices");
                language.SelectedItem = "En";
                Drain(view);
                Require(VxtLanguage.Instance.IsEnglish, "English selected");
                Require(Find<TextBlock>(view, t => t.Text == "Settings") != null, "English settings caption");
                language.SelectedItem = "Vi";
                Drain(view);
                Require(!VxtLanguage.Instance.IsEnglish, "Vietnamese selected");
                Require(Find<TextBlock>(view, t => t.Text == "Cài đặt") != null, "Vietnamese settings caption");
                HcfLocaleSmoke.Run(view, language);

                var choices = new[] { "Cổ điển", "Liquid Glass", "Liquid Glass Premium", "Titanium Graphite", "Frosted Light" };
                var seen = new HashSet<string>();
                for (int i = 0; i < choices.Length; i++)
                {
                    skin.SelectedItem = choices[i];
                    Drain(view);
                    var background = view.Resources["AppBackground"] as Brush;
                    Require(background != null, "background present");
                    if (i == 0) Require(background is SolidColorBrush, "classic solid material");
                    else Require(background is LinearGradientBrush, "glass vector material");
                    var fingerprint = background is LinearGradientBrush gradient ? string.Join(",", gradient.GradientStops.Select(g => g.Color.ToString())) : background.ToString();
                    Require(seen.Add(fingerprint), "distinct material " + choices[i]);
                    Require(view.ViewModel.Snapshot().MainMinSpacing == settingsBefore.MainMinSpacing, "main spacing unchanged");
                    Require(view.ViewModel.LayIn.Snapshot().GridSystem == layBefore.GridSystem, "lay-in grid unchanged");
                    Require(host.PreviewCalls == callsBefore, "appearance does not request CAD preview");
                    Save(view, outDir, $"0{i+1}-settings.png", 120);
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Drain(view);
                    Require(!view.IsSettingsOpen && view.IsSettingsClosed, "gear closes without replacing form");
                    Save(view, outDir, $"0{i+1}-concealed.png", 144);
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Drain(view);
                    Require(view.IsSettingsOpen, "reopen shared page");
                    Require(ReferenceEquals(skin, Find<ComboBox>(view, c => Equals(c.Tag, "Kiểu giao diện"))), "same settings instance retained");
                }

                // Exercise real ScrollViewer movement in both Liquid Glass variants/modes.
                // The hold changes only inherited hover paint state, not templates or resources.
                var scrollTheme = Find<ComboBox>(view, c => Equals(c.Tag, "Chế độ màu"));
                Require(scrollTheme!=null,"live color-mode selector");
                var oldSkin = skin.SelectedItem;
                var oldMode = scrollTheme.SelectedItem;
                window.Height=420;Drain(view);
                foreach(var choice in choices)
                {
                    bool liquid=choice=="Liquid Glass"||choice=="Liquid Glass Premium";
                    foreach(var mode in liquid?new[]{"Sáng","Tối"}:new[]{"Tối"})
                    {
                        if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                        skin.SelectedItem=choice;Drain(view);
                        scrollTheme.SelectedItem=mode;Drain(view);
                        gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                        var scroll=Find<ScrollViewer>(view,v=>v.IsVisible&&v.Content is StackPanel&&v.ScrollableHeight>40);
                        Require(scroll!=null,"concealed form is genuinely scrollable");
                        var button=Find<Button>(scroll,v=>v.IsVisible);
                        Require(button!=null,"scrollable form contains actual button");
                        scroll.ScrollToTop();Drain(view);
                        WaitScrollIdle(view);
                        var originalBrush=view.Resources["InputBackground"];
                        var originalTemplate=button.Template;
                        bool downObserved=false,upObserved=false;
                        ScrollChangedEventHandler observe=(sender,args)=>
                        {
                            if(!ReferenceEquals(args.OriginalSource,scroll)||args.VerticalChange==0)return;
                            Require(VxtPaletteView.GetSuppressScrollHover(view)==liquid&&
                                VxtPaletteView.GetSuppressScrollHover(button)==liquid,"hover hold inherited only in Liquid Glass");
                            if(args.VerticalChange>0)downObserved=true;else upObserved=true;
                        };
                        view.AddHandler(ScrollViewer.ScrollChangedEvent,observe,true);
                        try
                        {
                            scroll.ScrollToVerticalOffset(Math.Min(100,scroll.ScrollableHeight));Drain(view);
                            Require(scroll.VerticalOffset>0&&downObserved,"real downward scroll");
                            scroll.ScrollToTop();Drain(view);
                            Require(scroll.VerticalOffset<0.1&&upObserved,"real upward scroll");
                        }
                        finally {view.RemoveHandler(ScrollViewer.ScrollChangedEvent,observe);}
                        Require(ReferenceEquals(originalBrush,view.Resources["InputBackground"])&&
                            ReferenceEquals(originalTemplate,button.Template),"scroll does not recreate glass brush or template");
                        WaitScrollIdle(view);
                        Require(!VxtPaletteView.GetSuppressScrollHover(view)&&!VxtPaletteView.GetSuppressScrollHover(button),"normal hover restored after idle");
                    }
                }
                window.Height=740;Drain(view);
                if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                skin.SelectedItem=oldSkin;Drain(view);
                scrollTheme.SelectedItem=oldMode;Drain(view);
                Require(host.PreviewCalls == callsBefore, "glass scrolling does not request CAD preview");
                Console.WriteLine("PASS real WPF scroll: 2 Liquid Glass skins × light/dark with temporary hover hold, other 3 unchanged, stable template/brush, normal hover restored.");
                
                // A tab change closes the overlay. The same page can be reopened from lay-in.
                view.ViewModel.SelectedCeilingTabIndex = 1;
                Require(!host.LastDraftClearErase,"lay-in switch reuses shared native clear");
                Drain(view);
                Require(!view.IsSettingsOpen, "tab navigation closes settings");
                Save(view, outDir, "06-lay-in.png", 96);
                gear = Find<Button>(view, b => b.Name == "SharedSettingsButton");
                gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Drain(view);
                Require(view.IsSettingsOpen && ReferenceEquals(language, Find<ComboBox>(view, c => Equals(c.Tag, "Ngôn ngữ"))),
                    "same language/settings control available from both tabs");
                Save(view, outDir, "07-shared-settings-from-lay-in.png", 144);
                view.ViewModel.SelectedCeilingTabIndex = 2;
                Require(!host.LastDraftClearErase,"wall switch reuses shared native clear");
                Drain(view);
                Require(!view.IsSettingsOpen, "wall navigation closes shared settings");
                Require(view.ViewModel.WallDraft.Available && view.ViewModel.CeilingDraft.Available, "optional drafting bridge enabled");
                Require(Find<Button>(view,b=>b.Command==view.ViewModel.WallDraft.CreateCommand)!=null,"wall footer wired");
                var wall=view.ViewModel.WallDraft;
                Require(wall.StudSpacing=="610"&&Math.Abs(wall.Snapshot().StudSpacing-610)<1e-9,"fresh wall default C pitch 610 mm");
                Require(view.ViewModel.CeilingDraft.MaxXpGap=="1220/3","ceiling XP default remains unchanged");
                wall.StudSpacing="1210/3";
                wall.WallMode="Mặt đứng";
                wall.SheetWidth="invalid unused expression";
                wall.DrawDimensions=false;wall.DimStyle="missing style";
                var frameOnly=wall.Snapshot();
                Require(frameOnly.SheetWidth==1220&&frameOnly.DimStyle==""&&!frameOnly.DrawDimensions,
                    "disabled board/DIM input cannot block frame-only");
                wall.DrawSheets=true;
                bool rejectedActive=false;
                try{wall.Snapshot();}catch(InvalidOperationException){rejectedActive=true;}
                Require(rejectedActive,"active invalid sheet size must reject");
                wall.DrawSheets=false;wall.SheetWidth="1220";
                wall.DrawDimensions=true;wall.DimStyle="";
                Drain(view);
                Require(Find<ComboBox>(view,c=>Equals(c.SelectedItem,"Mặt đứng"))!=null,"wall dropdown selected elevation");
                var cBlock=Find<CheckBox>(view,c=>(System.Windows.Data.BindingOperations.GetBindingExpression(c,CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path)==nameof(wall.UseDynamicStudBlock));
                var uBlock=Find<CheckBox>(view,c=>(System.Windows.Data.BindingOperations.GetBindingExpression(c,CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path)==nameof(wall.UseDynamicTrackBlock));
                Require(cBlock!=null&&uBlock!=null,"both independent actual wall Block toggles wired");
                foreach(var property in new[]{nameof(wall.FlipProfile),nameof(wall.UseDynamicStudBlock),nameof(wall.UseDynamicTrackBlock)})
                {
                    var toggle=Find<CheckBox>(view,c=>System.Windows.Data.BindingOperations.GetBindingExpression(c,CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path==property);
                    var row=toggle?.Parent as Grid;
                    var peerInput=Find<TextBox>(view,c=>c.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path==nameof(wall.StudSpacing));
                    var peerRow=peerInput?.Parent as Grid;
                    Require(row!=null&&peerRow!=null&&VxtPaletteTypography.IsStandardFormRow(row)&&
                        row.MinHeight==peerRow.MinHeight&&row.Margin.Top==peerRow.Margin.Top&&row.Margin.Bottom==peerRow.Margin.Bottom,
                        "wall secondary switch uses same line height/gap as numeric input: "+property);
                }
                cBlock.IsChecked=true;Drain(view);
                Require(wall.Snapshot().UseDynamicStudBlock&&!wall.Snapshot().UseDynamicTrackBlock,"C only toggle");
                uBlock.IsChecked=true;Drain(view);
                Require(wall.Snapshot().UseDynamicStudBlock&&wall.Snapshot().UseDynamicTrackBlock,"both dynamic toggles");
                cBlock.IsChecked=false;Drain(view);
                Require(!wall.Snapshot().UseDynamicStudBlock&&wall.Snapshot().UseDynamicTrackBlock,"U only toggle");
                wall.WallMode="Mặt bằng";Drain(view);
                Require(!wall.Snapshot().UseDynamicTrackBlock&&wall.UseDynamicTrackBlock,"plan disables but retains elevation sample preference");
                wall.WallMode="Mặt đứng";uBlock.IsChecked=false;Drain(view);
                Console.WriteLine("PASS actual wall independent dynamic C/U toggles and plan-mode scope.");
                var studDirection=Find<ComboBox>(view,c=>System.Windows.Data.BindingOperations.GetBindingExpression(c,ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path==nameof(wall.StudDirection));
                Require(studDirection!=null&&Equals(studDirection.SelectedItem,"Tự động")&&wall.Snapshot().AutoStudDirection,"wall direction default auto");
                studDirection.SelectedItem="Phải → trái";Drain(view);
                Require(wall.Snapshot().Reverse&&!wall.Snapshot().AutoStudDirection,"manual right-to-left");
                wall.WallMode="Mặt bằng";Drain(view);
                Require(wall.StudDirection=="Từ cuối tuyến"&&wall.Snapshot().Reverse,"plan preserves reverse direction label");
                studDirection.SelectedItem="Từ đầu tuyến";Drain(view);
                Require(!wall.Snapshot().AutoStudDirection&&!wall.Snapshot().Reverse,"manual forward");
                studDirection.SelectedItem="Tự động";wall.WallMode="Mặt đứng";Drain(view);
                Require(wall.Snapshot().AutoStudDirection,"auto survives mode switch");
                wall.StudSpacing="610";studDirection.BringIntoView();Drain(view);
                Save(view,outDir,"wall-stud-direction-auto.png",144);
                studDirection.ApplyTemplate();studDirection.IsDropDownOpen=true;Drain(view);
                var directionPopup=studDirection.Template.FindName("PART_Popup",studDirection) as System.Windows.Controls.Primitives.Popup;
                var directionChild=directionPopup?.Child as FrameworkElement;
                Require(directionPopup!=null&&directionPopup.IsOpen&&directionChild!=null&&directionChild.ActualWidth>0,"actual wall stud direction popup opens");
                Save(directionChild,outDir,"wall-stud-direction-dropdown.png",144);
                studDirection.IsDropDownOpen=false;Drain(view);
                wall.DrawSheets=true;Drain(view);
                var boardBlock=Find<CheckBox>(view,c=>System.Windows.Data.BindingOperations.GetBindingExpression(c,CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path==nameof(wall.UseDynamicSheetBlock));
                Require(boardBlock!=null&&boardBlock.IsChecked==false&&!wall.Snapshot().UseDynamicSheetBlock,"board block checkbox default off");
                boardBlock.BringIntoView();Drain(view);Save(view,outDir,"wall-dynamic-board-toggle-off.png",144);
                boardBlock.IsChecked=true;Drain(view);
                Require(wall.Snapshot().UseDynamicSheetBlock&&!wall.Snapshot().UseDynamicStudBlock&&!wall.Snapshot().UseDynamicTrackBlock,"board block independently enabled");
                Save(view,outDir,"wall-dynamic-board-toggle-on.png",144);
                Require(wall.Snapshot().FrameRows==1,"one frame row remains default");
                var frameRows=Find<ComboBox>(view,c=>System.Windows.Data.BindingOperations.GetBindingExpression(c,ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path==nameof(wall.FrameRowChoice));
                Require(frameRows!=null,"frame rows dropdown wired");
                frameRows.SelectedItem="2 hàng";Drain(view);
                Require(wall.Snapshot().FrameRows==2&&wall.Snapshot().Row2Same&&wall.Snapshot().RowAlignment==DoubleWallAlignment.Staggered,"two rows shared and staggered");
                frameRows.BringIntoView();Drain(view);Save(view,outDir,"wall-two-frame-settings.png",144);
                var rowCard=Find<Expander>(view,e=>Equals(e.Header,"3a. Hàng khung thứ hai"));
                Require(rowCard!=null,"second frame section wired");
                rowCard.IsExpanded=true;rowCard.BringIntoView();Drain(view);
                Save(view,outDir,"wall-two-frame-row2.png",144);
                wall.Row2Same=false;wall.Row2StudWidth="64";wall.Row2TrackWidth="64";wall.RowAlignmentChoice="Lệch đầu tùy chỉnh";wall.Row2Offset="200";Drain(view);
                var two=wall.Snapshot();Require(two.FrameRows==2&&!two.Row2Same&&two.Row2StudWidth==64&&two.Row2TrackWidth==64&&two.RowAlignment==DoubleWallAlignment.Custom&&two.Row2Offset==200,"independent second row payload");
                Save(view,outDir,"wall-two-frame-independent.png",144);
                frameRows.SelectedItem="1 hàng";Drain(view);Require(wall.Snapshot().FrameRows==1,"single row again");
                wall.Row2Same=true;wall.RowAlignmentChoice="So le";wall.Row2Offset="305";
                wall.StudSpacing="1210/3"; // restore arithmetic fixture only after default screenshots
                wall.WallMode="Mặt bằng";Drain(view);
                Require(!wall.Snapshot().UseDynamicSheetBlock&&wall.UseDynamicSheetBlock,"plan disables board blocks without forgetting preference");
                wall.WallMode="Mặt đứng";boardBlock.IsChecked=false;wall.DrawSheets=false;Drain(view);
                Require(!wall.Snapshot().DoubleJamb,"normal door single C per side default");
                var openingSwitch=Find<CheckBox>(view,c=>System.Windows.Data.BindingOperations.GetBindingExpression(c,CheckBox.IsCheckedProperty)?.ParentBinding.Path.Path==nameof(wall.SelectWallOpenings));
                Require(openingSwitch!=null&&openingSwitch.IsChecked==false&&!wall.Snapshot().SelectWallOpenings,"wall opening section header default OFF");
                wall.OpeningSetback="invalid inactive";Require(wall.Snapshot().OpeningSetback==0,"disabled opening setback bypasses unused input");
                openingSwitch.IsChecked=true;wall.OpeningSetback="15.9";Drain(view);
                Require(wall.Snapshot().SelectWallOpenings&&Math.Abs(wall.Snapshot().OpeningSetback-15.9)<1e-8,"opening switch and setback payload");
                wall.WallMode="Mặt bằng";Drain(view);
                Require(wall.Snapshot().SelectWallOpenings&&Math.Abs(wall.Snapshot().OpeningSetback-15.9)<1e-8,"plan opening uses same settings");
                openingSwitch.IsChecked=false;wall.WallMode="Mặt đứng";wall.OpeningSetback="0";Drain(view);
                Require(!wall.Snapshot().SelectWallOpenings,"off clears opening selection request");
                SaveWallUPlan(outDir);
                SaveWallElevation(outDir);
                SaveWallUPlan(outDir,true);
                SaveWallElevation(outDir,true);
                Console.WriteLine("PASS wall opening toggle default off, shared plan/elevation setting, U geometry render.");

                ClickDraftPreview(view,wall.PreviewCommand);
                Require(host.LastDraft!=null && host.LastDraft.Mode==DraftMode.WallElevation && Math.Abs(host.LastDraft.StudSpacing-1210.0/3)<1e-7,"wall command uses exact formula");
                wall.SetStatus("TEST preview",true);
                Require(wall.CreateCommand.CanExecute(null),"successful Preview enables Create");
                wall.StudSpacing="1220/3";
                Require(!wall.CreateCommand.CanExecute(null)&&host.DraftClearCount>0,"edit invalidates old preview immediately");
                wall.PreviewCommand.Execute(null);
                wall.StudSpacing="1210/3";
                wall.SetStatus("TEST stale pending preview",true);
                Require(!wall.CreateCommand.CanExecute(null),"edits during pending preview reject stale result");
                wall.PreviewCommand.Execute(null);
                wall.SetStatus("TEST preview",true);
                Require(wall.CreateCommand.CanExecute(null),"fresh preview re-enables Create");
                wall.CreateCommand.Execute(null);
                Require(host.DraftCreate,"wall create request");
                var clearsBeforeEdit=host.DraftClearCount;
                wall.StudSpacing="610";
                Require(host.DraftClearCount>clearsBeforeEdit&&!wall.CreateCommand.CanExecute(null),"edit while Create pending cancels the host draft gate");
                wall.SetStatus("Late create callback",true);
                Require(!wall.CreateCommand.CanExecute(null),"late callback after edit cannot rearm Create");
                wall.FrameRowChoice="2 hàng";wall.ElevationViewGap="100";wall.DrawDimensions=true;
                var previousDraft=host.LastDraft;
                wall.PreviewCommand.Execute(null);
                Require(ReferenceEquals(host.LastDraft,previousDraft)&&wall.Status.Contains("200"),"invalid elevation gap stops before CAD source selection");
                wall.ElevationViewGap="500";wall.FrameRowChoice="1 hàng";wall.StudSpacing="1210/3";
                wall.SetStatus("Tạo xong",false);
                wall.PreviewCommand.Execute(null);
                wall.HideCommand.Execute(null);
                wall.SetStatus("Late callback after Hide",true);
                Require(!wall.CreateCommand.CanExecute(null),"Hide rejects late pending Preview result");
                Drain(view);
                wall.StudSpacing="610";Drain(view);
                ClickDraftPreview(view,wall.PreviewCommand);
                Require(host.LastDraft!=null&&Math.Abs(host.LastDraft.StudSpacing-610)<1e-9,"610 mm applied to actual elevation preview");
                wall.SetStatus("Chọn lại biên để xem trước.",false);Drain(view);
                Save(view,outDir,"08-wall-elevation.png",120);
                view.ViewModel.WallDraft.WallMode="Mặt bằng";
                Drain(view);
                ClickDraftPreview(view,wall.PreviewCommand);
                Require(host.LastDraft.Mode==DraftMode.WallPlan&&!host.LastDraft.DrawSheets,"wall plan framing-only actual preview click");
                wall.SetStatus("TEST preview",false);
                wall.WallMode="Mặt đứng";wall.DrawSheets=true;Drain(view);
                ClickDraftPreview(view,wall.PreviewCommand);
                Require(host.LastDraft.Mode==DraftMode.WallElevation&&host.LastDraft.DrawSheets&&!host.LastDraft.AllowCrossSeamsWithoutContinuousBacking,"wall sheet actual preview click without persistent approval");
                wall.SetStatus("TEST preview",false);wall.DrawSheets=false;wall.WallMode="Mặt bằng";Drain(view);
                Save(view,outDir,"09-wall-plan.png",96);
                view.ViewModel.SelectedCeilingTabIndex=0;
                Require(host.LastDraftClearErase,"concealed switch clears wall draft visual");
                Drain(view);
                var sheetHost=Find<ContentControl>(view,c=>c.Name=="ConcealedSheetHost");
                Require(sheetHost!=null,"concealed advanced host present");
                var sheetExpander=Find<Expander>(sheetHost,e=>true);
                Require(sheetExpander!=null&&!sheetExpander.IsExpanded&&!view.ViewModel.CeilingDraft.DrawSheets,"board advanced off/collapsed");
                var boardVm=view.ViewModel.CeilingDraft;
                var boardToggle=Find<CheckBox>((DependencyObject)sheetExpander.Header,t=>
                    System.Windows.Data.BindingOperations.GetBinding(t,System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.Path?.Path=="DrawSheets");
                var mainToggle=Find<CheckBox>(view,t=>
                    System.Windows.Data.BindingOperations.GetBinding(t,System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.Path?.Path=="DrawMain");
                Require(boardToggle!=null&&mainToggle!=null&&ReferenceEquals(boardToggle.Style,mainToggle.Style)&&
                    boardToggle.Width==mainToggle.Width&&boardToggle.Height==mainToggle.Height,"board header uses primary framing switch style and size");
                Require(Find<CheckBox>((DependencyObject)sheetExpander.Content,t=>
                    System.Windows.Data.BindingOperations.GetBinding(t,System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty)?.Path?.Path=="DrawSheets")==null,"no duplicate secondary board switch");
                Require(boardToggle.IsChecked==false&&boardToggle.IsEnabled&&!boardVm.PreviewCommand.CanExecute(null)&&
                    !boardVm.CreateCommand.CanExecute(null),"board default OFF blocks preview/create");
                boardToggle.BringIntoView();Drain(view);
                Save(view,outDir,"ceiling-sheet-switch-off-collapsed.png",144);
                sheetExpander.IsExpanded=true;Drain(view);
                Require(!((FrameworkElement)sheetExpander.Content).IsEnabled&&boardToggle.IsEnabled,"OFF disables body but not header switch");
                Find<HNL.VXT.UI.Controls.HnlNumericBox>(sheetHost,n=>n.GetBindingExpression(HNL.VXT.UI.Controls.HnlNumericBox.ValueProperty)?.ParentBinding.Path?.Path=="MaxXpGapNumeric")?.BringIntoView();
                Drain(view);Save(view,outDir,"ceiling-sheet-switch-off-expanded.png",144);
                var togglePeer=new System.Windows.Automation.Peers.CheckBoxAutomationPeer(boardToggle);
                var toggleProvider=togglePeer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle) as System.Windows.Automation.Provider.IToggleProvider;
                Require(toggleProvider!=null,"actual WPF board header automation toggle");
                toggleProvider.Toggle();Drain(view);
                Require(boardVm.DrawSheets&&boardToggle.IsChecked==true&&((FrameworkElement)sheetExpander.Content).IsEnabled&&boardVm.PreviewCommand.CanExecute(null),"real board switch enables body/preview");
                var boardMax=Find<HNL.VXT.UI.Controls.HnlNumericBox>(sheetHost,n=>
                    n.GetBindingExpression(HNL.VXT.UI.Controls.HnlNumericBox.ValueProperty)?.ParentBinding.Path?.Path=="MaxXpGapNumeric");
                var boardMaxText=boardMax==null?null:Find<TextBox>(boardMax,t=>t.Name=="ValueTextBox");
                Require(boardMaxText!=null&&boardMax.Step==numeric.Step&&boardMax.Minimum==numeric.Minimum&&Math.Abs(boardMax.Value-1220.0/3)<1e-9,"board XP uses same numeric control/default as furring");
                host.DecimalSeparator=",";view.RefreshCadDecimal(true);Drain(view);
                Require(boardMaxText.Text=="406,67"&&Math.Abs(boardVm.Snapshot().MaxXpGap-1220.0/3)<1e-9,"board XP CAD comma display preserves exact 1220/3");
                boardMaxText.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Drain(view);
                Require(Math.Abs(boardVm.Snapshot().MaxXpGap-1220.0/3)<1e-9,"board untouched rounded display cannot round source");
                boardMaxText.BringIntoView();Drain(view);Save(view,outDir,"ceiling-sheet-switch-on-xp-comma.png",144);
                host.DecimalSeparator=".";view.RefreshCadDecimal(true);Drain(view);
                Require(boardMaxText.Text=="406.67"&&Math.Abs(boardVm.Snapshot().MaxXpGap-1220.0/3)<1e-9,"board XP CAD dot display preserves exact 1220/3");
                boardMaxText.Text="600+25";boardMaxText.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Drain(view);
                Require(boardMaxText.Text=="625"&&Math.Abs(boardVm.Snapshot().MaxXpGap-625)<1e-9,"board XP formula commits exact value");
                boardMaxText.Text="1220/3";boardMaxText.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));Drain(view);
                Require(boardMaxText.Text=="406.67"&&Math.Abs(boardVm.Snapshot().MaxXpGap-1220.0/3)<1e-9,"board XP restored exact formula");
                boardVm.Direction="Tự động kết hợp";
                Drain(view);
                Require(Find<ComboBox>(sheetHost,c=>Equals(c.SelectedItem,"Tự động kết hợp"))!=null && Find<ComboBox>(sheetHost,c=>Equals(c.SelectedItem,"Tự động chọn"))!=null,"board dropdowns have visible selected values");
                ClickDraftPreview(view,view.ViewModel.CeilingDraft.PreviewCommand);
                Require(host.LastDraft.Mode==DraftMode.ConcealedSheets&&host.LastDraft.SheetDirection==SheetDirection.Mixed&&
                    Math.Abs(host.LastDraft.MaxXpGap-1220.0/3)<1e-9,"concealed board command reads exact XP and mode");
                boardVm.SetStatus("TEST preview",true);Drain(view);
                Require(boardVm.CreateCommand.CanExecute(null),"board fresh preview enables Create");
                int boardClearCount=host.DraftClearCount;
                toggleProvider.Toggle();Drain(view);
                Require(!boardVm.DrawSheets&&!boardVm.PreviewCommand.CanExecute(null)&&!boardVm.CreateCommand.CanExecute(null)&&
                    host.DraftClearCount>boardClearCount,"OFF clears old board preview and disarms output");
                boardVm.SetStatus("Late TEST preview callback",true);Drain(view);
                Require(!boardVm.CreateCommand.CanExecute(null),"OFF rejects stale preview callback");
                toggleProvider.Toggle();Drain(view);
                Require(boardVm.DrawSheets&&boardVm.PreviewCommand.CanExecute(null)&&!boardVm.CreateCommand.CanExecute(null)&&
                    boardVm.Direction=="Tự động kết hợp"&&Math.Abs(boardVm.Snapshot().MaxXpGap-1220.0/3)<1e-9,"ON restores settings but requires fresh preview");
                boardMaxText.BringIntoView();Drain(view);Save(view,outDir,"ceiling-sheet-switch-on-xp-dot.png",144);
                ClickDraftPreview(view,boardVm.PreviewCommand);
                Require(host.LastDraft.Mode==DraftMode.ConcealedSheets&&host.LastDraft.DrawSheets,"board new preview after re-enable");
                Console.WriteLine("PASS concealed board primary header OFF/ON automation, stale-preview disarm, exact XP formula and CAD decimal display, settings retained.");
                var concealedScroll=Find<ScrollViewer>(view,v=>v.Content is StackPanel panel&&panel.Children.Contains(sheetHost));
                concealedScroll?.ScrollToBottom();
                Drain(view);
                Save(view,outDir,"10-concealed-board-advanced.png",120);

                // Real WPF rail: shrink/rescale the same live palette, do not use a mock layout.
                view.ViewModel.SelectedCeilingTabIndex=0;
                Drain(view);
                gear=Find<Button>(view,b=>b.Name=="SharedSettingsButton");
                var stop=Find<Button>(view,b=>b.Name=="StopHcfButton");
                var rail=Find<ScrollViewer>(view,v=>v.Name=="RailOverflow");
                var tabScroll=Find<ScrollViewer>(view,v=>v.Name=="RailTabScroll");
                var tabs=Find<TabControl>(view,t=>t.Items.Count==3);
                Require(gear!=null&&stop!=null&&rail!=null&&tabScroll!=null&&tabs!=null,"actual rail controls and three tabs");
                Rect Bounds(FrameworkElement element,FrameworkElement ancestor)
                {
                    return element.TransformToAncestor(ancestor).TransformBounds(new Rect(0,0,element.ActualWidth,element.ActualHeight));
                }
                void CheckRail(bool normal)
                {
                    var a=Bounds(stop,rail);var b=Bounds(gear,rail);
                    Require(a.Width>=33&&a.Height>=33&&b.Width>=33&&b.Height>=33,"fixed stop/settings tap targets");
                    Require(a.Bottom<=b.Top+.1,"STOP and settings never overlap");
                    if(normal)Require(tabScroll.ScrollableHeight<=1,"normal rail has no tab scrolling");
                    foreach(TabItem tab in tabs.Items)Require(tab.ActualHeight>=99&&tab.ActualHeight<=117,"responsive tab target height");
                }
                FrameworkElement Viewport(ScrollViewer scroll)
                {
                    return scroll.Template?.FindName("PART_ScrollContentPresenter",scroll) as FrameworkElement ?? scroll;
                }
                void Reach(FrameworkElement item,ScrollViewer scroll)
                {
                    item.BringIntoView();Drain(view);
                    var r=Bounds(item,Viewport(scroll));
                    if(r.Top<-1||r.Bottom>scroll.ViewportHeight+1)
                    {
                        scroll.ScrollToVerticalOffset(scroll.VerticalOffset+r.Top);Drain(view);r=Bounds(item,Viewport(scroll));
                    }
                    Require(r.Top>=-1&&r.Bottom<=scroll.ViewportHeight+1,$"rail item fully reachable {item.Name}/{item.GetType().Name}: {r.Top:0.##}..{r.Bottom:0.##} viewport={scroll.ViewportHeight:0.##}, window={window.Height}");
                }
                for(int i=0;i<choices.Length;i++)
                {
                    window.Height=740;Drain(view);
                    if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                    skin.SelectedItem=choices[i];Drain(view);
                    var fontSize=Find<ComboBox>(view,box=>Equals(box.Tag,"Cỡ chữ"));
                    Require(fontSize!=null&&fontSize.Items.Cast<object>().Any(v=>v?.ToString()=="120%"),"live text scale selector");
                    fontSize.SelectedItem="100%";Drain(view);
                    Save(view,outDir,$"rail-{i+1}-normal-100.png",96);
                    fontSize.SelectedItem="120%";Drain(view);
                    Require(fontSize.SelectedItem?.ToString()=="120%","120% live text scale selected");
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                    CheckRail(true);
                    foreach(var height in new[]{320.0,245.0,155.0})
                    {
                        window.Height=height;Drain(view);CheckRail(false);
                        foreach(TabItem tab in tabs.Items)Reach(tab,tabScroll);
                        Reach(stop,rail);Reach(gear,rail);
                        if(height>=245)
                        {
                            var a=Bounds(stop,Viewport(rail));var b=Bounds(gear,Viewport(rail));
                            Require(a.Top>=-1&&b.Bottom<=rail.ViewportHeight+1,"both controls visible at usable short heights");
                        }
                        if(height==245)Save(view,outDir,$"rail-{i+1}-short.png",144);
                    }
                    window.Height=740;Drain(view);CheckRail(true);
                }
                Console.WriteLine("PASS actual WPF responsive rail: 5 skins, 740/320/245/155 DIP, 34-DIP action targets, independent scroll/reachability, restore.");
                Console.WriteLine("PASS drafting UI: separate wall tab, formula, disabled fields, stale-preview guard and preview/create bridge (fake host).");
                Console.WriteLine("PASS actual WPF shared settings: 5 skins, Vi/En, both tabs, no accidental geometry or preview calls, rendering at 96/120/144 DPI.");
                LightContrastSmoke.Run(view,window,outDir);
                HcfLocaleSmoke.RunWallNarrow(view,window,outDir,separator=>{host.DecimalSeparator=separator;view.RefreshCadDecimal(true);});
                // Actual board toggle rows: full-width label, reserved switch, normal size at both text scales.
                var ceilingDraft=view.ViewModel.CeilingDraft;
                ceilingDraft.ReuseOffcuts=false;
                ceilingDraft.DrawSheets=true;
                Require(ceilingDraft.ReuseOffcuts&&ceilingDraft.Snapshot().ReuseOffcuts,"legacy false normalized for ceiling board stock reuse");
                wall.WallMode="Mặt đứng";wall.DrawSheets=true;wall.ReuseOffcuts=false;
                Require(!wall.Snapshot().ReuseOffcuts,"wall stock reuse retains existing independent option");
                wall.ReuseOffcuts=true;
                Require(ceilingDraft.Snapshot().AllowCrossSeamsWithoutContinuousBacking,"ceiling 2D geometry may be drafted without verified transverse backing");
                Require(!wall.Snapshot().AllowCrossSeamsWithoutContinuousBacking,"wall remains strict by default");
                Require(Find<Expander>(sheetHost,e=>Equals(e.Tag,"HNL_CEILING_SHEET_TECHNICAL"))==null,"no redundant advanced switch group");
                Require(Find<TextBlock>(sheetHost,t=>t.Text=="Nối ngang không đỡ"||t.Text=="Xác nhận cấu tạo khi tạo")==null,"no redundant seam or confirmation labels");
                Require(!new HNL.VXT.UI.ViewModels.DraftViewModel(host,true).HasStatusHeadline,"ceiling initial status empty");
                ceilingDraft.SetStatus("",false);Drain(view);
                var statusLabel=Find<TextBlock>(sheetHost,t=>System.Windows.Data.BindingOperations.GetBinding(t,TextBlock.TextProperty)?.Path?.Path=="StatusHeadline");
                Require(statusLabel!=null&&statusLabel.Visibility==Visibility.Collapsed,"empty status creates no blank row");
                ceilingDraft.SetStatus("Xem trước sẵn sàng • mối nối ngang chưa xác minh.\nCảnh báo: Mối nối ngang chưa xác minh thanh đỡ. Chỉ là bản chia tấm 2D, không xác nhận cấu tạo.",false);Drain(view);
                Require(statusLabel.Visibility==Visibility.Visible&&statusLabel.Text.Contains("chưa xác minh"),"warning visible after preview");
                Require(Find<TextBlock>(sheetHost,t=>t.Text=="Tận dụng tấm dư")==null,"automatic stock reuse has no ceiling switch");
                Require(Find<TextBlock>(sheetHost,t=>t.Text=="Layer tấm"||t.Text=="Layer DIM"||t.Text=="Kiểu DIM")==null,"no duplicate resource fields in board card");
                var boardDimHost=Find<ContentControl>(view,e=>e.Name=="ConcealedSheetDimHost");
                Require(boardDimHost!=null,"board dimensions in common dimension section");
                var dimGroup=Find<Expander>(view,e=>Find<ContentControl>(e,h=>ReferenceEquals(h,boardDimHost))!=null);
                Require(dimGroup!=null,"board dim host under common expander");
                view.ViewModel.AutoDimension=false;dimGroup.IsExpanded=true;ceilingDraft.DrawDimensions=true;Drain(view);
                var dimField=Find<TextBox>(boardDimHost,t=>System.Windows.Data.BindingOperations.GetBinding(t,TextBox.TextProperty)?.Path?.Path=="DimLayer");
                var dimStyle=Find<ComboBox>(boardDimHost,t=>System.Windows.Data.BindingOperations.GetBinding(t,ComboBox.SelectedItemProperty)?.Path?.Path=="SelectedDimStyle");
                Require(dimField!=null&&dimStyle!=null&&dimField.IsEnabled&&dimStyle.IsEnabled,"board DIM independent of main framing DIM setting");
                ceilingDraft.DrawSheets=false;Drain(view);
                Require(!dimField.IsEnabled&&!dimStyle.IsEnabled,"OFF disables board-specific DIM settings");
                ceilingDraft.DrawSheets=true;Drain(view);
                Require(dimField.IsEnabled&&dimStyle.IsEnabled,"ON restores board-specific DIM settings");
                dimField.Text="HNL_TEST_SHEET_DIM";dimStyle.SelectedItem="Standard";Drain(view);
                Require(ceilingDraft.Snapshot().DimLayer=="HNL_TEST_SHEET_DIM"&&ceilingDraft.Snapshot().DimStyle=="Standard","moved DIM controls update board snapshot");
                var layerPanel=Find<Expander>(view,e=>Equals(e.Tag,"HNL_CEILING_SHEET_LAYER"));
                Require(layerPanel!=null,"board layer moved into common Layer & display");
                var sheetLayer=Find<TextBox>(layerPanel,t=>System.Windows.Data.BindingOperations.GetBinding(t,TextBox.TextProperty)?.Path?.Path=="CeilingSheetLayer");
                Require(sheetLayer!=null,"moved board layer retains binding");
                ceilingDraft.DrawSheets=false;Drain(view);
                Require(!sheetLayer.IsEnabled,"OFF disables board-specific layer setting");
                ceilingDraft.DrawSheets=true;Drain(view);
                Require(sheetLayer.IsEnabled,"ON restores board-specific layer setting");
                sheetLayer.Text="HNL_TEST_SHEET";Drain(view);
                Require(ceilingDraft.Snapshot().CeilingSheetLayer=="HNL_TEST_SHEET","moved layer updates board snapshot");
                ceilingDraft.DimLayer=HcfLayerNames.TcSheetDim;ceilingDraft.DimStyle="";ceilingDraft.CeilingSheetLayer=HcfLayerNames.TcSheet;
                Require(Find<TextBlock>(view,t=>t.Text=="Layer/DimStyle này được dùng cho cả Preview Dim và Dim tạo thật.")==null,"removed redundant visible note");

                foreach(var scale in new[]{"100%","120%"})
                {
                    if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                    var fontSize=Find<ComboBox>(view,box=>Equals(box.Tag,"Cỡ chữ"));
                    Require(fontSize!=null,"live scale picker for board labels");fontSize.SelectedItem=scale;Drain(view);
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                    foreach(var mode in new[]{0,2})
                    {
                        view.ViewModel.SelectedCeilingTabIndex=mode;
                        if(mode==0){sheetExpander.IsExpanded=true;view.ViewModel.CeilingDraft.DrawSheets=true;}
                        else {view.ViewModel.WallDraft.WallMode="Mặt đứng";view.ViewModel.WallDraft.DrawSheets=true;}
                        Drain(view);
                        var panel=mode==0?sheetHost:Find<ContentControl>(view,c=>c.Name=="WallDraftHost");
                        Require((Find<TextBlock>(panel,t=>t.Text=="Xác nhận cấu tạo khi tạo")!=null)==(mode==2),"wall one-time note retained, ceiling note removed");
                        foreach(var phrase in mode==0?Array.Empty<string>():new[]{"Tận dụng tấm dư","Nối ngang không đỡ"})
                        {
                            var label=Find<TextBlock>(panel,t=>t.Text==phrase);
                            Require(label!=null,"short label exists: "+phrase);
                            var row=label.Parent as Grid;var toggle=row?.Children.OfType<CheckBox>().SingleOrDefault();
                            Require(toggle!=null,"short label keeps switch binding");
                            label.BringIntoView();Drain(view);
                            var expected=new FormattedText(phrase,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                                new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,Brushes.Black,VisualTreeHelper.GetDpi(label).PixelsPerDip);
                            Require(label.ActualWidth+1>=expected.WidthIncludingTrailingWhitespace,"single line at normal palette width: "+phrase+"/"+scale);
                            Require(Bounds(label,row).Right<=Bounds(toggle,row).Left+1,"label/switch reserved columns");
                        }
                        Save(view,outDir,$"board-short-labels-{mode}-{scale.Replace("%","")}.png",144);
                    }
                }
                Console.WriteLine("PASS compact board options: automatic ceiling stock reuse, no unnecessary seam switch, actual warning and empty-status visibility, independent Layer/DIM, preserved wall settings, 100/120%.");
                LayerDisplaySmoke.Run(view,window,outDir);
                view.ViewModel.SelectedCeilingTabIndex=0;Drain(view);
                var boardHost=Find<ContentControl>(view,h=>h.Name=="ConcealedSheetHost");
                var hangerCard=Find<Border>(view,b=>b.Name=="ConcealedHangerCard");
                var stack=boardHost.Parent as StackPanel;
                Require(stack!=null&&stack.Children.IndexOf(boardHost)==stack.Children.IndexOf(hangerCard)+1,"Tấm trần directly after Ty treo in final runtime layout");
                var boardHeader=Find<Expander>(boardHost,e=>true);
                Require(Find<TextBlock>((DependencyObject)boardHeader.Header,t=>t.Text=="6.")!=null&&Find<TextBlock>((DependencyObject)boardHeader.Header,t=>t.Text=="Tấm trần")!=null,"section 6 uses numbered peer heading");
                var numberLabels=stack.Children.OfType<FrameworkElement>().SelectMany(e=>{
                    var exp=Find<Expander>(e,a=>true);var header=exp?.Header as DependencyObject;
                    if(header!=null){var n=Find<TextBlock>(header,t=>t.Style==view.Resources["SectionNumber"] as Style);return n!=null?new[]{n.Text}:Array.Empty<string>();}
                    var number=Find<TextBlock>(e,t=>t.Style==view.Resources["SectionNumber"] as Style);return number!=null?new[]{number.Text}:Array.Empty<string>();
                }).ToArray();
                Require(numberLabels.SequenceEqual(Enumerable.Range(1,10).Select(n=>n+".")),"unique sequential concealed headings 1–10: "+string.Join(",",numberLabels));
                boardHeader.IsExpanded=false;boardHost.BringIntoView();Drain(view);Save(view,outDir,"ceiling-sheets-section-6.png",144);
                PreviewLanguageSmoke.Run(view);
                if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                language.SelectedItem="En";Drain(view);gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                Require(Find<TextBlock>((DependencyObject)boardHeader.Header,t=>t.Text=="Ceiling sheets")!=null,"English numbered board heading");
                boardHeader.IsExpanded=true;Drain(view);
                Require(Find<TextBlock>(boardHost,t=>t.Text=="Technical options"||t.Text=="Unbacked cross-seams")==null,"no redundant advanced seam UI in English");
                Require(Find<TextBlock>(boardDimHost,t=>t.Text=="Board DIM layer")!=null,"English board DIM labels");
                boardHeader.IsExpanded=true;view.ViewModel.CeilingDraft.DrawSheets=true;
                view.ViewModel.CeilingDraft.SetStatus("Xem trước sẵn sàng • mối nối ngang chưa xác minh.\nMảnh tấm 5 • Tấm nguyên 3 • Dư 1.25 m² • Hao 0.5 m²\nCảnh báo: Mối nối ngang chưa xác minh thanh đỡ. Chỉ là bản chia tấm 2D, không xác nhận cấu tạo.",false);
                Drain(view);Find<TextBlock>(boardHost,t=>t.Text.StartsWith("Preview ready",StringComparison.Ordinal))?.BringIntoView();Drain(view);
                Require(view.ViewModel.CeilingDraft.StatusHeadline=="Preview ready • cross-joints not verified."&&view.ViewModel.CeilingDraft.StatusDetails.Contains("assembly not certified"),"English actual warning details");
                Save(view,outDir,"ceiling-sheets-preview-en.png",144);
                // Final spacing audit, using the live preference controls and real forms.
                int geometryChecks=0;
                window.Width=470;window.Height=740;
                foreach(var choice in choices)
                {
                    if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                    language.SelectedItem="Vi";Drain(view);
                    skin.SelectedItem=choice;Drain(view);
                    var density=Find<ComboBox>(view,c=>Equals(c.Tag,"Khoảng cách dòng"));
                    var font=Find<ComboBox>(view,c=>Equals(c.Tag,"Cỡ chữ"));
                    Require(density!=null&&font!=null,"actual form preference controls");
                    density.SelectedItem="Gọn";font.SelectedItem="100%";Drain(view);
                    geometryChecks+=VerifyRhythm(view,choice+" settings 100",27,4);
                    Save(view,outDir,"spacing-"+Array.IndexOf(choices,choice)+"-settings-100.png",96);
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                    foreach(var tab in new[]{0,1,2})
                    {
                        view.ViewModel.SelectedCeilingTabIndex=tab;Drain(view);
                        geometryChecks+=VerifyRhythm(view,choice+" mode "+tab+" 100",27,4);
                        Save(view,outDir,"spacing-"+Array.IndexOf(choices,choice)+"-mode-"+tab+"-100.png",96);
                        if(tab==0){SavePresetCrop(view,outDir,"skin-"+Array.IndexOf(choices,choice)+"-100");VerifyDirectionText(view,choice+" 100");}
                    }
                }
                if(!view.IsSettingsOpen){gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);}
                skin.SelectedItem="Liquid Glass Premium";Drain(view);
                var densityPicker=Find<ComboBox>(view,c=>Equals(c.Tag,"Khoảng cách dòng"));
                var fontPicker=Find<ComboBox>(view,c=>Equals(c.Tag,"Cỡ chữ"));
                fontPicker.SelectedItem="120%";window.Width=360;window.Height=520;Drain(view);
                foreach(var spaced in new[]{"Gọn","Tiêu chuẩn","Thoáng"})
                {
                    densityPicker.SelectedItem=spaced;Drain(view);
                    double rowGap=spaced=="Gọn"?4:spaced=="Tiêu chuẩn"?6:8;
                    geometryChecks+=VerifyRhythm(view,"narrow settings "+spaced,35,rowGap);
                    Save(view,outDir,"spacing-narrow-settings-"+rowGap+".png",96);
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                    foreach(var tab in new[]{0,1,2})
                    {
                        view.ViewModel.SelectedCeilingTabIndex=tab;Drain(view);
                        geometryChecks+=VerifyRhythm(view,"narrow mode "+tab+" "+spaced,35,rowGap);
                        Save(view,outDir,"spacing-narrow-"+tab+"-"+rowGap+".png",96);
                        if(tab==0){SavePresetCrop(view,outDir,"narrow-120-gap-"+rowGap);VerifyDirectionText(view,"narrow 120 "+spaced);}
                    }
                    gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                }
                gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Drain(view);
                window.Height=245;Drain(view);CheckRail(false);
                Save(view,outDir,"spacing-short-rail-120.png",96);
                Console.WriteLine("PASS HCF shared vertical rhythm and caption/icon alignment actual WPF "+geometryChecks+"/"+geometryChecks+" row assertions, five skins, three modules plus settings, 360 DIP at 120%, all three spacing preferences.");
                return 0;
            }
            finally { window.Close(); app.Shutdown(); }
        }

        private static ComboBox BoundCombo(VxtPaletteView view,string member)
            =>Find<ComboBox>(view,x=>x.IsVisible&&x.GetBindingExpression(ComboBox.SelectedItemProperty)?.ParentBinding.Path.Path==member);
        private static int VerifyPresetPair(VxtPaletteView view,string context)
        {
            var preset=BoundCombo(view,"SelectedPreset");var optimize=BoundCombo(view,"SelectedOptimizationMode");
            if(preset==null||optimize==null)return 0;
            if(!(preset.Parent is Grid first)||!(optimize.Parent is Grid second)||!ReferenceEquals(first.Parent,second.Parent))return 0;
            var parent=(FrameworkElement)first.Parent;
            Rect B(FrameworkElement e)=>e.TransformToAncestor(parent).TransformBounds(new Rect(0,0,e.ActualWidth,e.ActualHeight));
            var p=B(preset);var o=B(optimize);
            Require(Math.Abs(p.Left-o.Left)<=.5&&Math.Abs(p.Right-o.Right)<=.5,
                context+" actual Cấu hình / Chế độ tối ưu same dropdown edges: "+p.Left+".."+p.Right+" vs "+o.Left+".."+o.Right);
            Require(VxtPaletteTypography.IsStandardFormRow(first)&&VxtPaletteTypography.IsStandardFormRow(second)&&
                Math.Abs(first.ActualHeight-second.ActualHeight)<=1.5,context+" preset special editor row shares actual line rhythm");
            Console.WriteLine("PRESET "+context+": left="+p.Left.ToString("0.0")+", right="+p.Right.ToString("0.0"));
            return 2;
        }
        private static void SavePresetCrop(VxtPaletteView view,string folder,string suffix)
        {
            var preset=BoundCombo(view,"SelectedPreset");var optimize=BoundCombo(view,"SelectedOptimizationMode");
            if(preset?.Parent is Grid first&&optimize?.Parent is Grid second&&ReferenceEquals(first.Parent,second.Parent)&&first.Parent is FrameworkElement panel)
            {
                preset.BringIntoView();Drain(view);VerifyPresetPair(view,"crop "+suffix);
                var card=panel.Parent as Border;Save(card??panel,folder,"config-aligned-"+suffix+".png",144);
            }
        }
        private static void VerifyDirectionText(VxtPaletteView view,string context)
        {
            var direction=BoundCombo(view,"SelectedMainDirection");
            if(direction==null)return;
            var previous=direction.SelectedItem;
            direction.SelectedItem="Theo phương ngang";Drain(view);direction.BringIntoView();Drain(view);
            var selected=Find<TextBlock>(direction,x=>x.IsVisible&&x.Text=="Theo phương ngang");
            Require(selected!=null,context+" actual selected direction text exists");
            var required=new FormattedText(selected.Text,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface(selected.FontFamily,selected.FontStyle,selected.FontWeight,selected.FontStretch),selected.FontSize,Brushes.Black,VisualTreeHelper.GetDpi(selected).PixelsPerDip);
            if(direction.ActualWidth-32>=required.WidthIncludingTrailingWhitespace+1)
                Require(selected.ActualWidth+1>=required.WidthIncludingTrailingWhitespace,context+" direction text is readable when room permits");
            direction.SelectedItem=previous;Drain(view);
        }
        private static int VerifyHeaderAlignment(VxtPaletteView view,string context,IEnumerable<DependencyObject> nodes)
        {
            int checks=0;var sectionStyle=view.Resources["SectionTitle"] as Style;
            foreach(var exp in nodes.OfType<Expander>().Where(x=>x.IsVisible&&x.ActualWidth>0))
            {
                exp.ApplyTemplate();
                var header=exp.Template?.FindName("MainHeaderContent",exp) as FrameworkElement ??
                           exp.Template?.FindName("SubHeaderContent",exp) as FrameworkElement;
                var chevron=exp.Template?.FindName("MainHeaderToggle",exp) as FrameworkElement ??
                            exp.Template?.FindName("SubHeaderToggle",exp) as FrameworkElement;
                var row=exp.Template?.FindName("MainHeaderRow",exp) as Grid ??
                        exp.Template?.FindName("SubHeaderRow",exp) as Grid;
                if(header==null||chevron==null||row==null||row.ActualWidth<=0)continue;
                Rect B(FrameworkElement e,FrameworkElement ancestor)=>e.TransformToAncestor(ancestor).TransformBounds(new Rect(0,0,e.ActualWidth,e.ActualHeight));
                var h=B(header,row);var c=B(chevron,row);
                Require(Math.Abs(h.Top+h.Height/2-c.Top-c.Height/2)<=1.5,context+" actual caption/chevron center");checks++;
                Require(h.Right<=c.Left+1.5&&Math.Abs(c.Left+c.Width/2-(row.ActualWidth-row.ColumnDefinitions.Last().ActualWidth/2))<=1.5,context+" actual right-aligned chevron");checks++;
                if(exp.Header is FrameworkElement visual)
                {
                    var title=Find<TextBlock>(visual,t=>t.IsVisible&&ReferenceEquals(t.Style,sectionStyle));
                    if(title!=null)
                    {
                        // Composite diagnostic captions display a real summary beneath
                        // the title: the entire text block, not its first line, is centered.
                        FrameworkElement caption=title.Parent is StackPanel multi&&multi.Orientation==Orientation.Vertical&&multi.Children.OfType<TextBlock>().Count()>1?multi:title;
                        var b=B(caption,row);
                        Require(Math.Abs(b.Top+b.Height/2-c.Top-c.Height/2)<=1.5&&b.Right<=c.Left+1.5,context+" title/caption and chevron aligned "+title.Text+" y="+(b.Top+b.Height/2)+"/"+(c.Top+c.Height/2));checks++;
                    }
                    var toggle=Find<CheckBox>(visual,t=>t.IsVisible);
                    if(toggle!=null&&toggle.Parent is Grid g)
                    {
                        var tc=B(toggle,row);var local=B(toggle,g);
                        Require(Math.Abs(tc.Top+tc.Height/2-c.Top-c.Height/2)<=1.5,context+" header toggle and chevron aligned");checks++;
                        if(Grid.GetColumn(toggle)==g.ColumnDefinitions.Count-1)
                        {Require(Math.Abs(local.Right-g.ActualWidth)<=1.5,context+" header toggle right aligned");checks++;}
                    }
                }
            }
            var close=Find<Button>(view,b=>b.Name=="SharedSettingsCloseButton"&&b.IsVisible);
            if(close?.Parent is Grid closeRow)
            {
                var title=closeRow.Children.OfType<TextBlock>().FirstOrDefault(t=>Grid.GetRow(t)==0);
                if(title!=null)
                {
                    var x=close.TransformToAncestor(closeRow).TransformBounds(new Rect(0,0,close.ActualWidth,close.ActualHeight));
                    var y=title.TransformToAncestor(closeRow).TransformBounds(new Rect(0,0,title.ActualWidth,title.ActualHeight));
                    Require(Math.Abs(x.Top+x.Height/2-y.Top-y.Height/2)<=1.5,context+" settings title and close icon aligned");checks++;
                }
            }
            return checks;
        }
        private static int VerifyRhythm(VxtPaletteView view,string context,double editorHeight,double rowGap)
        {
            var all = new List<DependencyObject>();
            var seen=new HashSet<DependencyObject>();var pending=new Queue<DependencyObject>();pending.Enqueue(view);
            while(pending.Count>0)
            {
                var d=pending.Dequeue();if(d==null||!seen.Add(d))continue;all.Add(d);
                if(d is Visual)for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++)pending.Enqueue(VisualTreeHelper.GetChild(d,i));
                if(d is FrameworkElement||d is FrameworkContentElement)foreach(var child in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>())pending.Enqueue(child);
            }
            int checks=VerifyHeaderAlignment(view,context,all)+VerifyPresetPair(view,context),inputs=0,nonInputs=0,mixedPairs=0;
            double rowHeight=editorHeight+2;
            var fieldStyle=view.Resources["FieldLabel"] as Style;
            var secondaryStyle=view.Resources["SecondaryToggleSwitch"] as Style;
            bool HasInput(FrameworkElement e)=>e is Grid row&&row.Children.OfType<FrameworkElement>().Any(c=>c is TextBox||c is ComboBox||c is HNL.VXT.UI.Controls.HnlNumericBox);
            string RowName(FrameworkElement e)=> e is Grid row?string.Join("/",row.Children.OfType<TextBlock>().Select(x=>x.Text)):e is ContentControl c?Convert.ToString(c.Content):e is TextBlock t?t.Text:e.GetType().Name;
            // Prove actual secondary switches are in the standard rows, not omitted from the audit.
            foreach(var check in all.OfType<CheckBox>().Where(c=>c.IsVisible&&ReferenceEquals(c.Style,secondaryStyle)))
                if(check.Parent is Grid grid&&grid.Parent is StackPanel parent&&parent.Orientation==Orientation.Vertical&&
                   grid.Children.OfType<TextBlock>().Any(x=>ReferenceEquals(x.Style,fieldStyle)))
                {Require(VxtPaletteTypography.IsStandardFormRow(grid),context+" actual secondary checkbox included: "+RowName(grid));checks++;}
            var standard=all.OfType<FrameworkElement>().Where(x=>x.IsVisible&&VxtPaletteTypography.IsStandardFormRow(x)).ToArray();
            foreach(var row in standard)
            {
                var name=RowName(row);
                Require(Math.Abs(row.Margin.Top)<.01&&Math.Abs(row.Margin.Bottom-rowGap)<.01,context+" common line gap "+name);checks++;
                Require(Math.Abs(row.MinHeight-rowHeight)<.01&&row.ActualHeight+1.5>=rowHeight,context+" common line minimum "+name);checks++;
                bool wraps=false;
                if(row is Grid grid)
                {
                    foreach(var text in grid.Children.OfType<TextBlock>())
                        wraps|=text.ActualHeight>Math.Max(13,text.FontSize+2)*1.6;
                    if(HasInput(grid))
                    {
                        var labels=grid.Children.OfType<TextBlock>().Where(x=>!string.Equals(x.Text,"Min",StringComparison.OrdinalIgnoreCase)&&!string.Equals(x.Text,"Max",StringComparison.OrdinalIgnoreCase)).OrderBy(x=>Grid.GetColumn(x)).ToArray();
                        if(labels.Length>0&&Grid.GetColumn(labels[0])<=1)
                        {
                            int labelCol=Grid.GetColumn(labels[0]);
                            var columnChoice=Find<ComboBox>(view,c=>Equals(c.Tag,"Khoảng cách cột"));
                            double cap=columnChoice?.SelectedItem as string=="Thoáng"?142:columnChoice?.SelectedItem as string=="Gọn"?118:130;
                            double expected=Math.Floor(Math.Min(cap,Math.Max(90,grid.ActualWidth*.42)));
                            double actual=grid.ColumnDefinitions.Take(labelCol+1).Sum(c=>c.ActualWidth);
                            Require(Math.Abs(actual-expected)<=1.5,context+" common responsive property boundary "+name);checks++;
                        }
                    }
                    var cells=grid.Children.OfType<FrameworkElement>().Where(e=>e.IsVisible&&(e is ComboBox||e is TextBox||e is HNL.VXT.UI.Controls.HnlNumericBox||e is CheckBox||e is Button||e is TextBlock)).ToArray();
                    foreach(var cell in cells)
                    {
                        var box=cell.TransformToAncestor(grid).TransformBounds(new Rect(0,0,cell.ActualWidth,cell.ActualHeight));
                        Require(Math.Abs(box.Top+box.Height/2-grid.ActualHeight/2)<=1.5,context+" actual centered cell "+name);checks++;
                        Require(box.Left>=-1.5&&box.Right<=grid.ActualWidth+1.5,context+" actual cell fits "+name);checks++;
                        if(Grid.GetColumn(cell)==grid.ColumnDefinitions.Count-1 && ((cell is CheckBox rightCheck&&(rightCheck.Content==null||string.IsNullOrEmpty(rightCheck.Content as string))&&rightCheck.Width<=34)||(cell is Button rightIcon&&rightIcon.Width<=34)))
                        {Require(Math.Abs(box.Right-grid.ActualWidth)<=1.5,context+" trailing icon/switch right aligned "+name);checks++;}
                        if(cell is ComboBox||cell is TextBox||cell is HNL.VXT.UI.Controls.HnlNumericBox)
                        {Require(Math.Abs(cell.ActualHeight-editorHeight)<=1.5,context+" common editor height "+name);checks++;}
                    }
                }
                else if(row is TextBlock text)
                    wraps=(text.ActualHeight-text.Padding.Top-text.Padding.Bottom)>Math.Max(13,text.FontSize+2)*1.6;
                if(!wraps)
                {Require(Math.Abs(row.ActualHeight-rowHeight)<=1.5,context+" identical single-line actual height "+name);checks++;}
                if(HasInput(row))inputs++;else nonInputs++;
                if(row.Parent is StackPanel owner)
                {
                    int index=owner.Children.IndexOf(row);
                    if(index+1<owner.Children.Count&&owner.Children[index+1] is FrameworkElement next&&next.IsVisible&&VxtPaletteTypography.IsStandardFormRow(next))
                    {
                        var rb=row.TransformToAncestor(owner).TransformBounds(new Rect(0,0,row.ActualWidth,row.ActualHeight));
                        var nb=next.TransformToAncestor(owner).TransformBounds(new Rect(0,0,next.ActualWidth,next.ActualHeight));
                        Require(Math.Abs(nb.Top-rb.Bottom-rowGap)<=1.5,context+" actual adjacent gap "+name);checks++;
                        if(HasInput(row)!=HasInput(next)&&Math.Abs(row.ActualHeight-rowHeight)<=1.5&&Math.Abs(next.ActualHeight-rowHeight)<=1.5)
                        {Require(Math.Abs(row.ActualHeight-next.ActualHeight)<=1.5,context+" adjacent input/noninput equal line height "+name);checks++;mixedPairs++;}
                    }
                }
            }
            Require(inputs>0&&nonInputs>0,context+" actual mixed input/noninput row coverage");
            Console.WriteLine("RHYTHM "+context+": input="+inputs+", no-input="+nonInputs+", equal adjacent mixed pairs="+mixedPairs);
            Require(checks>=5,context+" actual rows measured");return checks;
        }
        private static void ClickDraftPreview(FrameworkElement view,System.Windows.Input.ICommand command)
        {
            var button=Find<Button>(view,b=>b.Command==command&&b.IsVisible);
            Require(button!=null&&button.IsEnabled,"actual Preview button enabled");
            button.BringIntoView();Drain(view);
            var peer=new System.Windows.Automation.Peers.ButtonAutomationPeer(button);
            var invoke=peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke) as System.Windows.Automation.Provider.IInvokeProvider;
            Require(invoke!=null,"actual WPF Preview automation invoke");
            invoke.Invoke();Drain(view);
        }

        private static void Require(bool condition, string what)
        { if (!condition) throw new InvalidOperationException("WPF test failed: " + what); }

        private static void WaitScrollIdle(FrameworkElement view)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(DispatcherPriority.Background)
                { Interval = TimeSpan.FromMilliseconds(350) };
            timer.Tick += (sender,args) => { timer.Stop(); frame.Continue=false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
            Drain(view);
        }

        private static void Drain(FrameworkElement view)
        {
            view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            view.UpdateLayout();
        }

        private static void SaveWallUPlan(string folder,bool dual=false)
        {
            var s=new DraftSettings{Mode=DraftMode.WallPlan,FrameRows=dual?2:1,FrameGap=20,RowAlignment=DoubleWallAlignment.Staggered,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=true,DrawDimensions=true};
            var vertices=new[]{new HNL.VXT.Core.Geometry.Point2(0,0),new HNL.VXT.Core.Geometry.Point2(0,2400),
                new HNL.VXT.Core.Geometry.Point2(4800,2400),new HNL.VXT.Core.Geometry.Point2(4800,0)};
            var plan=WallDraftPlanner.BuildPlan(vertices,s,new[]{new PlanOpening(1,1800,2800)});
            Require(plan.OpeningCount==1&&plan.StudCount>0&&plan.Dimensions.Count>3,"actual U plan engine result with stud center dimensions");
            const int width=1400,height=900;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,28,45)),null,new Rect(0,0,width,height));
                Point Project(HNL.VXT.Core.Geometry.Point2 point)=>new Point(172+point.X*.22,718-point.Y*.22);
                void Text(string content,double x,double y,double size,Brush brush)
                {
                    var text=new FormattedText(content,System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,1.0);
                    dc.DrawText(text,new Point(x,y));
                }
                Text(dual?"HCF — Mặt bằng vách chữ U hai hàng khung":"HCF — Mặt bằng vách chữ U",35,22,28,Brushes.White);
                Text("Kết quả hình học engine TEST; không phải ảnh AutoCAD",35,60,17,Brushes.LightSteelBlue);
                foreach(var path in plan.Paths)
                {
                    var aci=DraftColorPalette.DefaultAci(path.OutputKind);
                    var color=aci==2?Brushes.Gold:aci==4?Brushes.Cyan:aci==7?Brushes.White:Brushes.DeepSkyBlue;
                    var g=new StreamGeometry();
                    using(var cx=g.Open()){cx.BeginFigure(Project(path.Points[0]),false,path.Closed);cx.PolyLineTo(path.Points.Skip(1).Select(Project).ToList(),true,false);}
                    g.Freeze();dc.DrawGeometry(null,new Pen(color,1.2){LineJoin=PenLineJoin.Bevel,StartLineCap=PenLineCap.Flat,EndLineCap=PenLineCap.Flat},g);
                }
                // Render actual DraftDim geometry, not manually assigned labels.
                var dimBrush=Brushes.LightSteelBlue;var dimPen=new Pen(dimBrush,1);
                foreach(var dim in plan.Dimensions)
                {
                    var a=Project(dim.A);var b=Project(dim.B);var v=b-a;v.Normalize();
                    var n=new Vector(-v.Y,v.X);var side=Vector.Multiply(Project(dim.Offset)-a,n);
                    var f=a+n*side;var g=b+n*side;var ext=n*Math.Sign(side)*4;
                    dc.DrawLine(dimPen,a,f+ext);dc.DrawLine(dimPen,b,g+ext);dc.DrawLine(dimPen,f,g);
                    var tick=(v+n)*3.5;dc.DrawLine(dimPen,f-tick,f+tick);dc.DrawLine(dimPen,g-tick,g+tick);
                    var label=(f+(g-f)*.5)+n*Math.Sign(side)*12;
                    var value=dim.A.DistanceTo(dim.B).ToString("0.#",System.Globalization.CultureInfo.GetCultureInfo("vi-VN"));
                    var ft=new FormattedText(value,System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),13,dimBrush,1);
                    var angle=Math.Atan2(v.Y,v.X)*180/Math.PI;if(angle>90)angle-=180;if(angle<-90)angle+=180;
                    dc.PushTransform(new RotateTransform(angle,label.X,label.Y));
                    dc.DrawText(ft,new Point(label.X-ft.Width/2,label.Y-ft.Height/2));dc.Pop();
                }
                Text(dual?"2 hàng C76/U76 • khe 20 mm • C 610 so le • không có tấm giữa":"Lỗ mở 1000 mm • lùi xương 15,9 mm mỗi bên • bước C 610 mm",35,790,19,Brushes.White);
                Text("C vàng   U xanh lam   Tấm A/B xanh dương   Lỗ mở nét đứt trắng   DIM tim C–C",35,830,17,Brushes.LightSteelBlue);
            }
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(folder,dual?"wall-double-U-engine-plan.png":"wall-U-engine-plan.png"));png.Save(stream);
        }

        private static void SaveWallElevation(string folder,bool dual=false)
        {
            HNL.VXT.Core.Geometry.Point2 P(double x,double y)=>new HNL.VXT.Core.Geometry.Point2(x,y);
            HNL.VXT.Core.Geometry.Boundary2 R(double a,double b,double c,double d)=>new HNL.VXT.Core.Geometry.Boundary2(new[]{P(a,b),P(c,b),P(c,d),P(a,d)});
            var s=new DraftSettings{Mode=DraftMode.WallElevation,FrameRows=dual?2:1,RowAlignment=DoubleWallAlignment.Staggered,SelectWallOpenings=true,OpeningSetback=15.9,DrawSheets=false,DrawDimensions=false};
            var plan=WallDraftPlanner.BuildElevation(R(0,0,4800,3000),new[]{R(1800,0,2800,2100)},s);
            Require(plan.OpeningCount==1&&plan.StudCount>0&&plan.Paths.Count(p=>p.Kind==DraftKind.Opening&&p.MemberRole==DraftMemberRole.HorizontalTrack)==(dual?2:1),"actual selected-polyline elevation with door");
            int width=dual?1800:1400,height=900;
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(17,28,45)),null,new Rect(0,0,width,height));
                Point Project(HNL.VXT.Core.Geometry.Point2 p)=>dual?new Point(100+p.X*.155,765-p.Y*.155):new Point(172+p.X*.22,765-p.Y*.22);
                void Text(string content,double x,double y,double size,Brush brush)
                {
                    var ft=new FormattedText(content,System.Globalization.CultureInfo.GetCultureInfo("vi-VN"),FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,1.0);
                    dc.DrawText(ft,new Point(x,y));
                }
                Text(dual?"HCF — Mặt đứng hai hàng khung có cửa":"HCF — Mặt đứng vách có cửa",35,22,28,Brushes.White);
                Text("Kết quả engine từ Polyline kín; khung C/U, tạm ẩn tấm để kiểm tra",35,60,17,Brushes.LightSteelBlue);
                if(dual){Text("Hàng 1 — C610",100,242,22,Brushes.White);Text("Hàng 2 — so le 305",922,242,22,Brushes.White);}
                foreach(var path in plan.Paths)
                {
                    var aci=DraftColorPalette.DefaultAci(path.OutputKind);
                    var color=aci==2?Brushes.Gold:aci==4?Brushes.Cyan:Brushes.DeepSkyBlue;
                    var g=new StreamGeometry();
                    using(var cx=g.Open()){cx.BeginFigure(Project(path.Points[0]),false,path.Closed);cx.PolyLineTo(path.Points.Skip(1).Select(Project).ToList(),true,false);}
                    g.Freeze();dc.DrawGeometry(null,new Pen(color,1.5),g);
                }
                Text("Vách 4800 × 3000 mm • cửa 1000 × 2100 mm • lùi xương 15,9 mm",35,805,19,Brushes.White);
                Text(dual?"Mỗi hàng 1 C sát mỗi cạnh cửa • U đầu cửa riêng • không có tấm giữa":"Lưới C 610 liên tục từ mép • 1 C mỗi cạnh cửa • U ngang đầu cửa",35,845,17,Brushes.LightSteelBlue);
            }
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var stream=File.Create(Path.Combine(folder,dual?"wall-double-elevation-engine.png":"wall-elevation-engine.png"));png.Save(stream);
        }

        private static void Save(FrameworkElement view, string folder, string name, double dpi)
        {
            var scale = dpi / 96;
            var width = (int)Math.Ceiling(view.ActualWidth * scale);
            var height = (int)Math.Ceiling(view.ActualHeight * scale);
            Require(width > 0 && height > 0, "non-empty render bounds");
            var bitmap = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(folder, name)); png.Save(stream);
        }

        private static T Find<T>(DependencyObject root, Func<T, bool> test) where T : DependencyObject
        {
            var seen = new HashSet<DependencyObject>();
            var pending = new Queue<DependencyObject>(); pending.Enqueue(root);
            while (pending.Count > 0)
            {
                var node = pending.Dequeue();
                if (node == null || !seen.Add(node)) continue;
                if (node is T found && test(found)) return found;
                if (node is Visual)
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                        pending.Enqueue(VisualTreeHelper.GetChild(node, i));
                if (node is FrameworkElement || node is FrameworkContentElement)
                    foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) pending.Enqueue(child);
            }
            return null;
        }

        private sealed class FakeHost : IVxtHostBridge, IVxtLayerCatalog, IVxtDraftHost, IVxtDecimalHost
        {
            public int PreviewCalls { get; private set; }
            public int CreateCalls { get; private set; }
            public int WarningCreateCalls { get; private set; }
            public DraftSettings LastDraft {get;private set;}
            public bool DraftCreate {get;private set;}
            public void RequestDraft(DraftSettings settings,bool create){LastDraft=settings;DraftCreate=create;}
            public int DraftClearCount {get;private set;}
            public bool LastDraftClearErase {get;private set;}
            public void ClearDraft(bool eraseNative=true){ DraftClearCount++;LastDraftClearErase=eraseNative; }
            public bool IsDarkTheme => true;
            public string DecimalSeparator=".";
            public string GetDecimalSeparator()=>DecimalSeparator;
            public string[] GetLinetypeNames() => new[] { "Continuous", "HIDDEN" };
            public string[] GetDimStyleNames() => new[] { "Standard", "HNL_TEST_DIMSTYLE_LONG_NAME_2026_WITHOUT_SPACES_FOR_NARROW_PALETTE" };
            public string[] GetLayerNames() => new[] { "0", "HNL_XC", "HNL_XP" };
            public void SelectBoundary() { }
            public void PickBoundaryPoint() { }
            public void PickDirection(MainDirectionMode mode) { }
            public void PickBlock(BlockTarget target) { }
            public void PickEquipment(EquipmentTarget target) { }
            public void PickDimensionPosition(DimensionTarget target) { }
            public void RequestPreview(VxtSettings settings) => PreviewCalls++;
            public void ClearPreview() { }
            public string AnalyzeDiagnostics(VxtSettings settings) => "PASS";
            public string ExportDiagnostics(VxtSettings settings) => "";
            public void RequestRuntimeGolden() { }
            public void HighlightBoundary(int boundaryIndex) { }
            public void RequestCreate() => CreateCalls++;
            public void RequestCreateWithWarning() => WarningCreateCalls++;
            public void RequestStopHcf() { }
            public void PickLayInExistingHatches(LayInCeilingSettings settings) { }
            public void RequestLayInPreview(LayInCeilingSettings settings) => PreviewCalls++;
            public void ClearLayInPreview() { }
            public void RequestLayInCreate(LayInCeilingSettings settings) { }
            public void PickLayInManualStart(LayInCeilingSettings settings) { }
            public void PickLayInDoor(LayInCeilingSettings settings) { }
            public void PickLayInHangerBlock(LayInCeilingSettings settings) { }
            public void PickLayInStartMarkerBlock(LayInCeilingSettings settings) { }
            public void PickLayInDimensionPosition(bool horizontal, LayInCeilingSettings settings) { }
        }
    }
}
