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

                // Keep the actual drawing settings non-default so accidental resets are detectable.
                view.ViewModel.MainMinSpacing = 725;
                view.ViewModel.SetBoundaryStatus("✓ Đã chọn 1 mảng trần", true);
                Drain(view);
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
                wall.StudSpacing="1210/3";
                wall.WallMode="Mặt đứng";
                wall.SheetWidth="invalid unused expression";
                wall.DrawDimensions=false;wall.DimStyle="missing style";
                var frameOnly=wall.Snapshot();
                Require(frameOnly.SheetWidth==1220&&frameOnly.DimStyle==""&&!frameOnly.DrawDimensions,
                    "disabled board/DIM input cannot block frame-only");
                wall.DrawSheets=true;wall.AssemblyVerified=true;
                bool rejectedActive=false;
                try{wall.Snapshot();}catch(InvalidOperationException){rejectedActive=true;}
                Require(rejectedActive,"active invalid sheet size must reject");
                wall.DrawSheets=false;wall.SheetWidth="1220";
                wall.DrawDimensions=true;wall.DimStyle="";
                Drain(view);
                Require(Find<ComboBox>(view,c=>Equals(c.SelectedItem,"Mặt đứng"))!=null,"wall dropdown selected elevation");
                view.ViewModel.WallDraft.PreviewCommand.Execute(null);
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
                wall.SetStatus("Tạo xong",false);
                wall.PreviewCommand.Execute(null);
                wall.HideCommand.Execute(null);
                wall.SetStatus("Late callback after Hide",true);
                Require(!wall.CreateCommand.CanExecute(null),"Hide rejects late pending Preview result");
                Drain(view);
                Save(view,outDir,"08-wall-elevation.png",120);
                view.ViewModel.WallDraft.WallMode="Mặt bằng";
                Drain(view);
                Save(view,outDir,"09-wall-plan.png",96);
                view.ViewModel.SelectedCeilingTabIndex=0;
                Require(host.LastDraftClearErase,"concealed switch clears wall draft visual");
                Drain(view);
                var sheetHost=Find<ContentControl>(view,c=>c.Name=="ConcealedSheetHost");
                Require(sheetHost!=null,"concealed advanced host present");
                var sheetExpander=Find<Expander>(sheetHost,e=>true);
                Require(sheetExpander!=null&&!sheetExpander.IsExpanded&&!view.ViewModel.CeilingDraft.DrawSheets,"board advanced off/collapsed");
                sheetExpander.IsExpanded=true;
                view.ViewModel.CeilingDraft.DrawSheets=true;
                view.ViewModel.CeilingDraft.AssemblyVerified=true;
                view.ViewModel.CeilingDraft.Direction="Tự động kết hợp";
                Drain(view);
                Require(Find<ComboBox>(sheetHost,c=>Equals(c.SelectedItem,"Tự động kết hợp"))!=null && Find<ComboBox>(sheetHost,c=>Equals(c.SelectedItem,"Tự động chọn"))!=null,"board dropdowns have visible selected values");
                view.ViewModel.CeilingDraft.PreviewCommand.Execute(null);
                Require(host.LastDraft.Mode==DraftMode.ConcealedSheets&&host.LastDraft.SheetDirection==SheetDirection.Mixed,"concealed board command reads mode");
                var concealedScroll=Find<ScrollViewer>(view,v=>v.Content is StackPanel panel&&panel.Children.Contains(sheetHost));
                concealedScroll?.ScrollToBottom();
                Drain(view);
                Save(view,outDir,"10-concealed-board-advanced.png",120);
                Console.WriteLine("PASS drafting UI: separate wall tab, formula, disabled fields, stale-preview guard and preview/create bridge (fake host).");
                Console.WriteLine("PASS actual WPF shared settings: 5 skins, Vi/En, both tabs, no accidental geometry or preview calls, rendering at 96/120/144 DPI.");
                return 0;
            }
            finally { window.Close(); app.Shutdown(); }
        }

        private static void Require(bool condition, string what)
        { if (!condition) throw new InvalidOperationException("WPF test failed: " + what); }

        private static void Drain(FrameworkElement view)
        {
            view.UpdateLayout();
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            view.UpdateLayout();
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

        private sealed class FakeHost : IVxtHostBridge, IVxtLayerCatalog, IVxtDraftHost
        {
            public int PreviewCalls { get; private set; }
            public DraftSettings LastDraft {get;private set;}
            public bool DraftCreate {get;private set;}
            public void RequestDraft(DraftSettings settings,bool create){LastDraft=settings;DraftCreate=create;}
            public int DraftClearCount {get;private set;}
            public bool LastDraftClearErase {get;private set;}
            public void ClearDraft(bool eraseNative=true){ DraftClearCount++;LastDraftClearErase=eraseNative; }
            public bool IsDarkTheme => true;
            public string[] GetLinetypeNames() => new[] { "Continuous", "HIDDEN" };
            public string[] GetDimStyleNames() => new[] { "Standard" };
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
            public void RequestCreate() { }
            public void RequestCreateWithWarning() { }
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
