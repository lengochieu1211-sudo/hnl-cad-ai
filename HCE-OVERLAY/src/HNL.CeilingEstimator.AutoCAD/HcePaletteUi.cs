using System;
using DrawingSize = System.Drawing.Size;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using HNL.CeilingEstimator.Core.Models;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Threading;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using CadApplication = Autodesk.AutoCAD.ApplicationServices.Application;
using WpfButton = System.Windows.Controls.Button;
using WpfBorder = System.Windows.Controls.Border;
using WpfText = System.Windows.Controls.TextBlock;

namespace HNL.CeilingEstimator.AutoCAD
{
    /// <summary>
    /// Dedicated HCE presentation surface derived from the established VXT
    /// compact Palette layout. No geometry or packing code lives here.
    /// Only existing public CAD commands execute calculation/QA.
    /// </summary>
    public sealed class HcePaletteCommands
    {
        [CommandMethod("HCESTOP", CommandFlags.Modal)]
        public void Stop() { HcePaletteService.StopInCommandContext(); }

        // Called only from the public HCE launcher; do not register a second
        // user-facing command for this same Palette.
        public void Open()
        {
            try { HcePaletteService.Show(); }
            catch (System.Exception ex)
            {
                CadApplication.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                    "\nHNL Tool - HCE palette could not open: " + ex.Message +
                    ". Run HCECALC to calculate directly.");
            }
        }
    }

    internal static class HcePaletteService
    {
        private static bool _active;
        private static bool _calculationRunning;
        internal static bool IsCalculating => _calculationRunning;

        // Progress is presentation-only. No AutoCAD database mutations or engine
        // calls occur here. The native AutoCAD progress meter runs independently.
        internal static void BeginCalculation(HceLegacyProfile settings, IntPtr nativeDatabase)
        {
            _calculationRunning = true;
            // Snapshot is authoritative even if the WPF selection changes
            // while AutoCAD is processing its modal Hatch command.
            _view?.BeginWork(settings, nativeDatabase);
            _view?.UpdateWorkProgress(0, "Chuẩn bị phân tích Hatch...", false);
        }

        internal static void ReportCalculation(int percent, string stage, bool indeterminate = false)
        {
            _view?.UpdateWorkProgress(percent, stage, indeterminate);
        }

        internal static void EndCalculation(bool complete)
        {
            _calculationRunning = false;
            _view?.EndWork(complete);
        }

        internal static void RefreshResourcesAfterCommand()
        {
            if(_view==null || !_active)return;
            try { _view.Dispatcher.BeginInvoke(new Action(()=>_view?.RefreshLegacyControls()),
                System.Windows.Threading.DispatcherPriority.ApplicationIdle); }
            catch(System.Exception) { /* committed resource creation must not be reported as failed on UI teardown */ }
        }

        internal static void ForgetDatabase(IntPtr key)
        {
            _view?.ForgetDatabase(key);
        }

        internal static void StopInCommandContext()
        {
            var doc = CadApplication.DocumentManager.MdiActiveDocument;
            if (_calculationRunning)
            {
                doc?.Editor.WriteMessage("\nHNL Tool - HCE đang tính; không thể đóng giữa phép tính.");
                return;
            }
            _active = false;
            if (_palette != null) _palette.Visible = false;
            // No longer refresh the hidden UI when another DWG activates.
            doc?.Editor.WriteMessage("\nHNL Tool - Đã tắt HCE; AutoCAD vẫn chạy. Gõ HCE để mở lại.");
        }

        private static readonly Guid PaletteId = new Guid("3214F7D5-9F11-4DB9-8369-6D40F07C2A8E");
        // CI stamps this once, at build time in Vietnam local time (UTC+07).
        // Never use DateTime.Now here: opening the palette is not a software update.
        // Update the native AutoCAD PaletteSet.Name, NOT an extra WPF line.
        // Keep the caption short enough for docked panels; preserve the GUID.
        internal const string PaletteCaption = "HNL Ceiling Estimator Pro • HCE_UPDATED_AT_VN";
        internal const string BuildInfo = "v0.3.0  ·  Cập nhật HCE_UPDATED_AT_VN";
        private static PaletteSet? _palette;
        private static HcePaletteView? _view;

        public static void Show()
        {
            _active = true;
            if (_palette == null)
            {
                // Lazy UI initialization: no WPF work on AutoCAD startup.
                var view = new HcePaletteView();
                var palette = new PaletteSet(PaletteCaption, PaletteId)
                {
                    // Constructor's first argument doubles as an AutoCAD
                    // restore command with a GUID. Name is the native window
                    // caption, so set it separately without changing the GUID.
                    Name = PaletteCaption,
                    Style = PaletteSetStyles.ShowAutoHideButton |
                            PaletteSetStyles.ShowCloseButton |
                            PaletteSetStyles.ShowPropertiesMenu,
                    DockEnabled = DockSides.Left | DockSides.Right,
                    MinimumSize = new DrawingSize(360, 470),
                    Size = new DrawingSize(420, 730),
                    KeepFocus = false
                };
                // Internal tab ID only. A single PaletteSet visual needs no displayed tab;
                // never enable ShowTabForSingle or add a duplicate visible header.
                palette.AddVisual("HCE", view);
                _view = view;
                _palette = palette;
                // Apply the settings of the active DWG on every document switch.
                CadApplication.DocumentManager.DocumentActivated += (sender, args) =>
                {
                    if (!_active || _palette == null || !_palette.Visible) return;
                    var currentView = _view;
                    if (currentView == null) return;
                    try
                    {
                        currentView.Dispatcher.BeginInvoke(
                            new Action(() => currentView.RefreshLegacyControls(onlyOnDocumentChange: true)),
                            System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    }
                    catch (System.Exception)
                    {
                        // AutoCAD may be tearing down its dispatcher; presentation is fail-open.
                    }
                };
            }
            _view?.RefreshLegacyControls();
            _view?.UpdateWorkProgress(0, "Sẵn sàng tính tấm.", false);
            // AutoCAD can restore an older caption from profile persistence.
            // Reapply on every show; do not reset dock/size/position settings.
            _palette.Name = PaletteCaption;
            _palette.Visible = true;
            // Emit binary build identity to detect a stale AutoCAD-loaded DLL.
            CadApplication.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                "\nHNL Tool - " + PaletteCaption);
        }
    }

    // Inherited paint-only input state. The public owner is also resolvable by
    // runtime-parsed XAML in each AutoCAD bridge and the isolated WPF fixture.
    public static class HceScrollInteraction
    {
        public static readonly DependencyProperty SuppressHoverProperty =
            DependencyProperty.RegisterAttached("SuppressHover",typeof(bool),typeof(HceScrollInteraction),
                new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.Inherits));
        public static bool GetSuppressHover(DependencyObject target) =>
            (bool)target.GetValue(SuppressHoverProperty);
        public static void SetSuppressHover(DependencyObject target,bool value) =>
            target.SetValue(SuppressHoverProperty,value);

        internal static object Parse(string xaml)
        {
            const string xmlns="xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            var local="xmlns:hce='clr-namespace:HNL.CeilingEstimator.AutoCAD;assembly="+
                typeof(HceScrollInteraction).Assembly.GetName().Name+"'";
            return XamlReader.Parse(xaml.Replace(xmlns,xmlns+" "+local));
        }
    }

    internal sealed class HcePaletteView : UserControl
    {
        // Match HCF Segoe UI typography and standard spacing without touching CAD units.
        private const double BodyTextSize = 12.0;
        private const double HintTextSize = 11.0;
        private const double ControlMinHeight = 27.0;
        private const double RowSpacing = 6.0;
        private const double CardSpacing = 7.0;
        private readonly SolidColorBrush _background;
        private readonly SolidColorBrush _surface;
        private readonly SolidColorBrush _border;
        private readonly SolidColorBrush _primary;
        private readonly SolidColorBrush _muted;
        private readonly SolidColorBrush _accent;
        private readonly SolidColorBrush _accentSoft;
        private readonly SolidColorBrush _workSuccess = Brush("#22C55E");
        private readonly SolidColorBrush _workCanceled = Brush("#F59E0B");
        private readonly System.Collections.Generic.Dictionary<string, ComboBox> _legacySelectors =
            new System.Collections.Generic.Dictionary<string, ComboBox>();
        private Grid? _legacyPriorityRow;
        private CheckBox? _legacySnap;
        private TextBox? _legacyTolerance;
        private ComboBox? _legacyTableStyle;
        private ComboBox? _legacyCadTableStyle;
        private ComboBox? _legacyLabelLayer;
        private ComboBox? _legacyTableLayer;
        private TextBox? _legacyTableHeight;
        private TextBox? _legacyLabelHeight;
        private CheckBox? _legacyCutList;
        private ComboBox? _legacyCutMode;
        private WpfText? _legacyValidation;
        private WpfText? _workStage;
        private WpfText? _workPercent;
        private WpfBorder? _workIndicator;
        private ProgressBar? _workProgress;
        private WpfButton? _stopHceButton;
        private StackPanel? _legacySettingsEditor;
        private WpfButton? _nextCalculationButton;
        private HceLegacyProfile? _calculationSnapshot;
        private HceLegacyProfile? _lastCompletedSnapshot;
        private IntPtr _calculationNativeDb;
        private IntPtr _lastCompletedNativeDb;
        private bool _changedWhileCalculating;
        private bool _loadingLegacyControls;
        private IntPtr _lastLegacyDatabaseKey;
        private readonly bool _hostDark;
        private HceUiPreferences _appearance;
        private WpfBorder? _appearancePanel;
        private UIElement? _mainBody;
        private WpfButton? _appearanceGear;
        private bool _loadingAppearance;
        private DispatcherTimer _scrollHoverRestoreTimer;
        private bool IsLiquidGlass =>
            _appearance!=null&&(_appearance.AppearanceKind=="Liquid Glass"||_appearance.AppearanceKind=="Liquid Glass Premium");

        private void HoldScrollHover()
        {
            if(!IsLiquidGlass)return;
            if(!HceScrollInteraction.GetSuppressHover(this))HceScrollInteraction.SetSuppressHover(this,true);
            // Subsequent wheel/drag steps only restart the idle timer. No visual
            // tree walk, brush/template allocation, relayout or input capture.
            if(_scrollHoverRestoreTimer==null)
            {
                _scrollHoverRestoreTimer=new DispatcherTimer(DispatcherPriority.Background)
                    {Interval=TimeSpan.FromMilliseconds(180)};
                _scrollHoverRestoreTimer.Tick+=(sender,args)=>ResetScrollHover();
            }
            _scrollHoverRestoreTimer.Stop();
            _scrollHoverRestoreTimer.Start();
        }

        private void ResetScrollHover()
        {
            _scrollHoverRestoreTimer?.Stop();
            if(HceScrollInteraction.GetSuppressHover(this))HceScrollInteraction.SetSuppressHover(this,false);
        }

        private void OnPalettePreviewMouseWheel(object sender,MouseWheelEventArgs args)
            => HoldScrollHover();

        private void OnPaletteScrollChanged(object sender,ScrollChangedEventArgs args)
        {
            // Ignore pure extent/viewport changes; handle actual offsets from
            // mouse wheel, scrollbar drag, keyboard and programmatic scrolling.
            if(args.VerticalChange!=0||args.HorizontalChange!=0)HoldScrollHover();
        }
        private readonly System.Collections.Generic.Dictionary<ComboBox, string> _appearanceChoices =
            new System.Collections.Generic.Dictionary<ComboBox, string>();
        private readonly System.Collections.Generic.Dictionary<TextBlock, double> _baseTextSizes =
            new System.Collections.Generic.Dictionary<TextBlock, double>();
        private readonly System.Collections.Generic.Dictionary<FrameworkElement, Thickness> _baseMargins =
            new System.Collections.Generic.Dictionary<FrameworkElement, Thickness>();
        private readonly System.Collections.Generic.Dictionary<FrameworkElement, double> _baseMinHeights =
            new System.Collections.Generic.Dictionary<FrameworkElement, double>();

        public HcePaletteView()
        {
            var dark = true;
            try { dark = Convert.ToInt32(CadApplication.GetSystemVariable("COLORTHEME"), CultureInfo.InvariantCulture) == 0; }
            catch { /* preserve dark default if host has no theme variable */ }

            _hostDark = dark;
            _appearance = HceUiPreferences.Load();
            _background = Brush(dark ? "#1B1F23" : "#F3F6F8");
            _surface = Brush(dark ? "#252A30" : "#FFFFFF");
            _border = Brush(dark ? "#3B424A" : "#D7E0E7");
            _primary = Brush(dark ? "#F1F5F9" : "#172033");
            _muted = Brush(dark ? "#AEB8C4" : "#64748B");
            _accent = Brush(dark ? "#38BDF8" : "#0284C7");
            _accentSoft = Brush(dark ? "#102F3E" : "#EAF8FE");
            InstallVxtTheme(dark);

            Background = _background;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = BodyTextSize;
            UseLayoutRounding=true; SnapsToDevicePixels=true;
            MinWidth = 0; // PaletteSet retains 360 minimum; the child must fit the actual client viewport.
            Content = BuildLayout();
            BindThemeTree(this);
            ApplyAppearance();
            Loaded += (o,e) => { HcePaletteMaterials.RefreshScrollBars(this); ScheduleFieldWidths(); };
            SizeChanged += (o,e)=>ScheduleFieldWidths();
            AddHandler(UIElement.PreviewMouseWheelEvent,new MouseWheelEventHandler(OnPalettePreviewMouseWheel),true);
            AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(OnPaletteScrollChanged),true);
            Unloaded += (o,e)=>ResetScrollHover();
            RefreshLegacyControls();
        }


        private void InstallVxtTheme(bool dark)
        {
            // Mirror the current HNL Ceiling Framing Pro palette resources.
            Resources["AppBackground"] = _background;
            Resources["CardBackground"] = _surface;
            Resources["CardBorder"] = _border;
            Resources["PrimaryText"] = _primary;
            Resources["SecondaryText"] = _muted;
            Resources["AccentStrong"] = _accent;
            Resources["AccentSoft"] = _accentSoft;
            Resources["AccentBorder"] = Brush(dark ? "#155E75" : "#BAE6FD");

            var inputBackground = Brush(dark ? "#1E2328" : "#FFFFFF");
            var inputBorder = Brush(dark ? "#4A535D" : "#C7D2DC");
            Resources["InputBackground"] = inputBackground;
            Resources["InputBorder"] = inputBorder;
            Resources["ComboArrowBackground"] = Brush(dark ? "#303840" : "#E7EEF5");
            Resources["HoverBackground"] = Brush(dark ? "#323941" : "#EEF4F8");
            Resources[SystemColors.WindowBrushKey] = inputBackground;
            Resources[SystemColors.WindowTextBrushKey] = _primary;
            Resources[SystemColors.ControlBrushKey] = inputBackground;
            Resources[SystemColors.ControlTextBrushKey] = _primary;
            Resources[SystemColors.HighlightBrushKey] = _accentSoft;
            Resources[SystemColors.HighlightTextBrushKey] = _primary;
            Resources[SystemColors.InactiveSelectionHighlightBrushKey] = _accentSoft;
            Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = _primary;

            var popupStyle = new Style(typeof(ComboBoxItem));
            popupStyle.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PrimaryText")));
            popupStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("InputBackground")));
            popupStyle.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("InputBorder")));
            popupStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            var hover = new MultiTrigger();
            hover.Conditions.Add(new System.Windows.Condition(UIElement.IsMouseOverProperty,true));
            hover.Conditions.Add(new System.Windows.Condition(HceScrollInteraction.SuppressHoverProperty,false));
            hover.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PrimaryText")));
            hover.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("HoverBackground")));
            popupStyle.Triggers.Add(hover);
            var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("PrimaryText")));
            selected.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("AccentSoft")));
            popupStyle.Triggers.Add(selected);
            Resources[typeof(ComboBoxItem)] = popupStyle;

            // Compact output sections use HCF's right-hand chevron and existing themed
            // palette brushes. Only these resource groups collapse; no CAD state changes.
            const string outputExpanderXaml = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Expander}'>
              <Setter Property='Foreground' Value='{DynamicResource PrimaryText}'/>
              <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
              <Setter Property='Template'><Setter.Value>
                <ControlTemplate TargetType='{x:Type Expander}'>
                  <Grid SnapsToDevicePixels='True'>
                    <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
                    <ToggleButton x:Name='ResourceHeaderToggle' Grid.Row='0' MinHeight='24'
                      IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'
                      Content='{TemplateBinding Header}' HorizontalContentAlignment='Stretch'>
                      <ToggleButton.Template>
                        <ControlTemplate TargetType='{x:Type ToggleButton}'>
                          <Grid Background='Transparent'>
                            <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='24'/></Grid.ColumnDefinitions>
                            <ContentPresenter Grid.Column='0' VerticalAlignment='Center' HorizontalAlignment='Stretch'
                               ContentSource='Content' Margin='0,0,5,0'/>
                            <Path x:Name='ResourceChevron' Grid.Column='1' Width='6' Height='10' Stretch='Fill'
                                HorizontalAlignment='Center' VerticalAlignment='Center' Stroke='{DynamicResource SecondaryText}'
                                StrokeThickness='1.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round'
                                StrokeLineJoin='Round' Data='M 0 0 L 5 5 L 0 10'/>
                          </Grid>
                          <ControlTemplate.Triggers>
                            <Trigger Property='IsChecked' Value='True'>
                              <Setter TargetName='ResourceChevron' Property='Data' Value='M 0 0 L 5 5 L 10 0'/>
                              <Setter TargetName='ResourceChevron' Property='Width' Value='10'/>
                              <Setter TargetName='ResourceChevron' Property='Height' Value='6'/>
                              <Setter TargetName='ResourceChevron' Property='Stroke' Value='{DynamicResource AccentStrong}'/>
                            </Trigger>
                            <MultiTrigger>
                              <MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/>
                                <Condition Property='hce:HceScrollInteraction.SuppressHover' Value='False'/></MultiTrigger.Conditions>
                              <Setter TargetName='ResourceChevron' Property='Stroke' Value='{DynamicResource AccentStrong}'/>
                            </MultiTrigger>
                            <Trigger Property='IsKeyboardFocused' Value='True'>
                              <Setter TargetName='ResourceChevron' Property='Stroke' Value='{DynamicResource AccentStrong}'/>
                            </Trigger>
                            <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.55'/></Trigger>
                          </ControlTemplate.Triggers>
                        </ControlTemplate>
                      </ToggleButton.Template>
                    </ToggleButton>
                    <ContentPresenter x:Name='ResourceExpandSite' Grid.Row='1' ContentSource='Content'
                       HorizontalAlignment='Stretch' Visibility='Collapsed'/>
                  </Grid>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsExpanded' Value='True'><Setter TargetName='ResourceExpandSite' Property='Visibility' Value='Visible'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate>
              </Setter.Value></Setter>
            </Style>";
            Resources["HceOutputExpanderStyle"]=(Style)HceScrollInteraction.Parse(outputExpanderXaml);

            // AutoCAD can apply host/Windows chrome that leaves a white ComboBox
            // surface/arrow over light text. Own the non-editable ComboBox visuals.
            const string comboXaml = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                                            xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                                            TargetType='{x:Type ComboBox}'>
                <Setter Property='Foreground' Value='{DynamicResource PrimaryText}'/>
                <Setter Property='Background' Value='{DynamicResource InputBackground}'/>
                <Setter Property='BorderBrush' Value='{DynamicResource InputBorder}'/>
                <Setter Property='FontFamily' Value='Segoe UI'/>
                <Setter Property='FontSize' Value='{DynamicResource HceBodySize}'/>
                <Setter Property='MinHeight' Value='27'/>
                <Setter Property='HorizontalAlignment' Value='Stretch'/>
                <Setter Property='MaxDropDownHeight' Value='320'/>
                <Setter Property='Template'>
                    <Setter.Value>
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 TargetType='{x:Type ComboBox}'>
  <Grid SnapsToDevicePixels='True'>
    <ToggleButton x:Name='DropDownToggle'
                  Focusable='False'
                  Foreground='{DynamicResource PrimaryText}'
                  ClickMode='Press'
                  IsChecked='{Binding IsDropDownOpen, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'>
      <ToggleButton.Template>
        <ControlTemplate TargetType='{x:Type ToggleButton}'>
          <Border x:Name='Chrome'
                  Background='{DynamicResource InputBackground}'
                  BorderBrush='{DynamicResource InputBorder}'
                  BorderThickness='1'
                  CornerRadius='{DynamicResource ControlCornerRadius}'>
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width='*'/>
                <ColumnDefinition Width='28'/>
              </Grid.ColumnDefinitions>
              <ContentPresenter Grid.Column='0'
                                TextElement.Foreground='{DynamicResource PrimaryText}'
                                Margin='8,0,4,0'
                                HorizontalAlignment='Stretch'
                                VerticalAlignment='Center'
                                IsHitTestVisible='False'
                                Content='{Binding SelectionBoxItem, RelativeSource={RelativeSource AncestorType={x:Type ComboBox}}}'>
                  <ContentPresenter.ContentTemplate>
                    <Binding Path='ItemTemplate' RelativeSource='{RelativeSource AncestorType={x:Type ComboBox}}'/>
                  </ContentPresenter.ContentTemplate>
                </ContentPresenter>
              <Border Grid.Column='1' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1,0,0,0'>
                <Path Width='8' Height='5' Stretch='Fill'
                      HorizontalAlignment='Center' VerticalAlignment='Center'
                      Fill='{DynamicResource PrimaryText}' Data='M 0 0 L 8 0 L 4 5 Z'/>
              </Border>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='hce:HceScrollInteraction.SuppressHover' Value='False'/></MultiTrigger.Conditions>
              <Setter TargetName='Chrome' Property='BorderBrush' Value='{DynamicResource AccentStrong}'/>
              <Setter TargetName='Chrome' Property='Background' Value='{DynamicResource HoverBackground}'/>
            </MultiTrigger>
            <Trigger Property='IsChecked' Value='True'>
              <Setter TargetName='Chrome' Property='BorderBrush' Value='{DynamicResource AccentStrong}'/>
            </Trigger>
            <Trigger Property='IsEnabled' Value='False'>
              <Setter TargetName='Chrome' Property='Background' Value='{DynamicResource InputBackground}'/>
            </Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </ToggleButton.Template>
    </ToggleButton>

    <Popup x:Name='PART_Popup'
           Placement='Bottom'
           IsOpen='{TemplateBinding IsDropDownOpen}'
           AllowsTransparency='True'
           Focusable='False'
           PopupAnimation='Fade'>
      <Border Margin='0,2,0,0'
              MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}'
              MaxHeight='{TemplateBinding MaxDropDownHeight}'
              Background='{DynamicResource InputBackground}'
              BorderBrush='{DynamicResource InputBorder}'
              BorderThickness='1'
              CornerRadius='{DynamicResource ControlCornerRadius}'>
        <ScrollViewer Margin='1' SnapsToDevicePixels='True' VerticalScrollBarVisibility='Auto'
                      ScrollViewer.CanContentScroll='True'
                      KeyboardNavigation.DirectionalNavigation='Contained'>
          <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
        </ScrollViewer>
      </Border>
    </Popup>
  </Grid>
</ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>";
            Resources[typeof(ComboBox)] = (Style)HceScrollInteraction.Parse(comboXaml);
            InstallCommonStyles();
            HcePaletteAppearance.ApplyTheme(this, _appearance, _hostDark);
            Resources["HceBodySize"] = 12.0;
        }

        private void InstallCommonStyles()
        {
            const string common = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<ControlTemplate x:Key='GlassVerticalScrollTemplate' TargetType='{x:Type ScrollBar}'>
            <Grid Background='{DynamicResource GlassScrollTrack}' SnapsToDevicePixels='True'>
                <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'
                       Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}'
                       Value='{Binding Value, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}'
                       ViewportSize='{TemplateBinding ViewportSize}'>
                    <Track.DecreaseRepeatButton>
                        <RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False'
                                      CommandTarget='{Binding RelativeSource={RelativeSource AncestorType={x:Type ScrollBar}}}'>
                            <RepeatButton.Template>
                                <ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate>
                            </RepeatButton.Template>
                        </RepeatButton>
                    </Track.DecreaseRepeatButton>
                    <Track.Thumb>
                        <Thumb MinHeight='15' Focusable='False'>
                            <Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>
                                <Border Background='{DynamicResource GlassScrollThumb}' CornerRadius='3' Margin='4,1,4,1'/>
                            </ControlTemplate></Thumb.Template>
                        </Thumb>
                    </Track.Thumb>
                    <Track.IncreaseRepeatButton>
                        <RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False'
                                      CommandTarget='{Binding RelativeSource={RelativeSource AncestorType={x:Type ScrollBar}}}'>
                            <RepeatButton.Template>
                                <ControlTemplate TargetType='{x:Type RepeatButton}'><Border Background='Transparent'/></ControlTemplate>
                            </RepeatButton.Template>
                        </RepeatButton>
                    </Track.IncreaseRepeatButton>
                </Track>
            </Grid>
        </ControlTemplate>
<Style TargetType='{x:Type Button}'>
 <Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='{DynamicResource HceBodySize}'/>
 <Setter Property='Foreground' Value='{DynamicResource PrimaryText}'/><Setter Property='Background' Value='{DynamicResource InputBackground}'/>
 <Setter Property='BorderBrush' Value='{DynamicResource InputBorder}'/><Setter Property='BorderThickness' Value='1'/>
 <Setter Property='Padding' Value='10,3'/><Setter Property='MinHeight' Value='27'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type Button}'>
  <Border x:Name='ButtonChrome' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='{DynamicResource ControlCornerRadius}'>
   <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' Margin='{TemplateBinding Padding}'/>
  </Border><ControlTemplate.Triggers>
   <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='hce:HceScrollInteraction.SuppressHover' Value='False'/></MultiTrigger.Conditions><Setter TargetName='ButtonChrome' Property='Background' Value='{DynamicResource HoverBackground}'/><Setter TargetName='ButtonChrome' Property='BorderBrush' Value='{DynamicResource AccentStrong}'/><Setter Property='Foreground' Value='{DynamicResource PrimaryHoverText}'/></MultiTrigger>
   <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='ButtonChrome' Property='BorderBrush' Value='{DynamicResource AccentStrong}'/></Trigger>
   <Trigger Property='IsPressed' Value='True'><Setter TargetName='ButtonChrome' Property='Opacity' Value='0.85'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter TargetName='ButtonChrome' Property='Opacity' Value='0.55'/></Trigger>
  </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='{x:Type TextBox}'>
 <Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='{DynamicResource HceBodySize}'/>
 <Setter Property='Foreground' Value='{DynamicResource PrimaryText}'/><Setter Property='Background' Value='{DynamicResource InputBackground}'/>
 <Setter Property='BorderBrush' Value='{DynamicResource InputBorder}'/><Setter Property='BorderThickness' Value='1'/>
 <Setter Property='Padding' Value='6,2'/><Setter Property='MinHeight' Value='27'/><Setter Property='VerticalContentAlignment' Value='Center'/>
 <Setter Property='CaretBrush' Value='{DynamicResource AccentStrong}'/><Setter Property='SelectionBrush' Value='{DynamicResource AccentSoft}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='{x:Type TextBox}'>
  <Border x:Name='InputChrome' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='{DynamicResource ControlCornerRadius}' Padding='{TemplateBinding Padding}'>
   <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center' HorizontalAlignment='Stretch'/>
  </Border><ControlTemplate.Triggers>
   <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='InputChrome' Property='BorderBrush' Value='{DynamicResource AccentStrong}'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter TargetName='InputChrome' Property='Opacity' Value='0.6'/></Trigger>
  </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='{x:Type CheckBox}'><Setter Property='FontFamily' Value='Segoe UI'/><Setter Property='FontSize' Value='{DynamicResource HceBodySize}'/><Setter Property='Foreground' Value='{DynamicResource PrimaryText}'/><Setter Property='MinHeight' Value='27'/><Setter Property='VerticalContentAlignment' Value='Center'/></Style>
</ResourceDictionary>";
            Resources.MergedDictionaries.Add((ResourceDictionary)HceScrollInteraction.Parse(common));
        }

        // Match by original object identity, not by arbitrary color. Existing local
        // warning/STOP semantic colors stay independent from appearance.
        private readonly System.Collections.Generic.Dictionary<TextBlock,string> _localTexts = new System.Collections.Generic.Dictionary<TextBlock,string>();
        private readonly System.Collections.Generic.Dictionary<ContentControl,string> _localContents = new System.Collections.Generic.Dictionary<ContentControl,string>();
        private readonly System.Collections.Generic.Dictionary<FrameworkElement,string> _localTips = new System.Collections.Generic.Dictionary<FrameworkElement,string>();
        private readonly System.Collections.Generic.List<ComboBox> _localCombos = new System.Collections.Generic.List<ComboBox>();
        private string _rawWorkStage="Sẵn sàng tính tấm.", _rawValidation="";
        private bool? _lastEnglish;
        private bool English => _appearance.Language == "English";
        private static readonly System.Collections.Generic.KeyValuePair<string,string>[] LocalText = {
            new System.Collections.Generic.KeyValuePair<string,string>(" | Liệt kê: ", " | Cut list: "),
            new System.Collections.Generic.KeyValuePair<string,string>("Không liệt kê", "Off"),
            new System.Collections.Generic.KeyValuePair<string,string>("Đổi loại tấm không tự cập nhật bảng CAD cũ.", "Changing panel type does not update existing CAD tables."),
            new System.Collections.Generic.KeyValuePair<string,string>("Hoàn tất tạo bảng CAD.", "CAD table created."),
            new System.Collections.Generic.KeyValuePair<string,string>("Bắt đầu đọc Hatch.", "Starting Hatch scan."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đã đọc ", "Scanned "),
            new System.Collections.Generic.KeyValuePair<string,string>("Đang phân tích hình học Hatch.", "Analyzing Hatch geometry."),
            new System.Collections.Generic.KeyValuePair<string,string>("Tối ưu ghép mảnh biên: ", "Optimizing border pieces: "),
            new System.Collections.Generic.KeyValuePair<string,string>(" nhóm. Đang xử lý Core...", " groups. Processing core..."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đã phân tích và ghép xong.", "Analysis and packing complete."),
            new System.Collections.Generic.KeyValuePair<string,string>("Chờ chọn vị trí đặt bảng.", "Waiting for table insertion point."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đang lập bảng CAD (không tạo mã chữ).", "Creating CAD table (without cell labels)."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đang lập bảng CAD và mã chữ.", "Creating CAD table and cell labels."),
            new System.Collections.Generic.KeyValuePair<string,string>("Căn bảng: ", "Sizing table: "),
            new System.Collections.Generic.KeyValuePair<string,string>(" hàng.", " rows."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đọc Hatch: ", "Reading Hatch: "),
            new System.Collections.Generic.KeyValuePair<string,string>("Phân tích Hatch: ", "Analyzing Hatch: "),
            new System.Collections.Generic.KeyValuePair<string,string>("Cao chữ bảng: 0 = theo TableStyle. Dùng số dương để đặt chiều cao chữ (mm) cho bảng CAD mới. Chiều rộng cột và chiều cao hàng tự khớp MTEXT; bảng CAD cũ không tự cập nhật.", "Table text height: 0 uses TableStyle; a positive value sets text height (mm) for the new CAD table. Rows and columns fit MTEXT; existing tables are unchanged."),

            new System.Collections.Generic.KeyValuePair<string,string>("Module khung trần chìm thuộc HNL Ceiling Framing Pro (HCF). Chức năng tính tấm trong HCE không thay thế thuật toán xương trần.", "Concealed framing belongs to HNL Ceiling Framing Pro (HCF). HCE panel calculation does not replace framing."),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo Layer hiện hành nếu không chọn. Chỉ áp dụng cho đối tượng mới; Layer cũ không đổi.", "Uses current layer if unspecified. Applies only to new objects; existing layers are unchanged."),
            new System.Collections.Generic.KeyValuePair<string,string>("Chế độ liệt kê mảnh cắt chỉ áp dụng cho bảng mới. Bảng CAD đã tạo không tự cập nhật.", "Cut-piece list mode applies only to new tables. Existing tables do not update automatically."),
            new System.Collections.Generic.KeyValuePair<string,string>("Cần cài HNL Ceiling Framing Pro. Đây là lệnh mở module gốc, không tạo khung từ HCE.", "Requires HCF. Opens the original module; does not create framing from HCE."),
            new System.Collections.Generic.KeyValuePair<string,string>("Quét Hatch của không gian hiện hành và in kết quả theo handle; không tạo bảng.", "Scan Hatch in the current space and print results by handle; no tables are created."),
            new System.Collections.Generic.KeyValuePair<string,string>("Phần trăm HCE theo từng giai đoạn: đọc Hatch, phân tích, ghép tấm, lập bảng.", "HCE progress by stage: read Hatch, analyze, pack and create table."),
            new System.Collections.Generic.KeyValuePair<string,string>("Xem pattern, scale, vòng biên và lý do từ chối. Không ghi thêm đối tượng.", "Inspect pattern, scale, boundaries and rejection reasons. No objects are created."),
            new System.Collections.Generic.KeyValuePair<string,string>("Khôi phục riêng giao diện HCE? Không đổi cấu hình tính tấm hoặc bản vẽ.", "Reset HCE appearance only? Calculation settings and drawings are unchanged."),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool: Chọn đầy đủ Hệ trần / Loại tấm / Chế độ lưới trước khi tính.", "HNL Tool: Select ceiling system, panel type and grid mode before calculating."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đã đổi cấu hình - cần chọn Hatch và tính lại (bảng CAD cũ giữ nguyên)", "Settings changed - select Hatch and recalculate (existing CAD table unchanged)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Đã đổi cấu hình - không xác minh được lượt tính; kiểm tra log HCECALC", "Settings changed - calculation could not be verified; check HCECALC log"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chọn Hatch, tính lại và đặt bảng CAD mới. Nhấn Esc để hủy đặt bảng. ", "Select Hatch, calculate and place a new CAD table. Esc cancels placement. "),
            new System.Collections.Generic.KeyValuePair<string,string>("Hatch chưa rõ lưới hoặc đơn vị cần xác nhận.", "Unclear Hatch grids or units require confirmation."),
            new System.Collections.Generic.KeyValuePair<string,string>("Chỉ đổi giao diện HCE, không đổi cấu hình DWG, bảng hoặc kết quả.", "Changes only HCE appearance, not DWG settings, tables or results."),
            new System.Collections.Generic.KeyValuePair<string,string>("Kết quả trên dòng lệnh AutoCAD; chưa hỗ trợ xem trước hình học.", "Results appear in the AutoCAD command line; geometric preview is not supported."),
            new System.Collections.Generic.KeyValuePair<string,string>("Chiều cao mã ô N/G/L trong bản vẽ (mm), áp dụng khi tạo mới.", "Height of N/G/L cell labels in the drawing (mm), applied to new objects."),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểm thử trên bản sao DWG/DXF trước khi đưa vào thi công.", "Test on a DWG/DXF copy before construction."),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool: Cao mã ô phải lớn hơn 0 và không quá 10000 mm.", "HNL Tool: Cell label height must be greater than 0 and at most 10000 mm."),
            new System.Collections.Generic.KeyValuePair<string,string>("Tắt HCE? AutoCAD và bảng đã tạo vẫn được giữ nguyên.", "Close HCE? AutoCAD and created tables remain unchanged."),
            new System.Collections.Generic.KeyValuePair<string,string>("Tắt HCE: đóng giao diện; AutoCAD và bản vẽ vẫn mở.", "Close HCE; AutoCAD and the drawing remain open."),
            new System.Collections.Generic.KeyValuePair<string,string>("Chọn Hatch, tính và đặt bảng CAD mới. Esc để hủy. ", "Select Hatch, calculate and place a new CAD table. Esc cancels. "),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool: DWG đã đổi; chọn lại trước khi tính.", "HNL Tool: Drawing changed; select again before calculating."),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool: Cao chữ bảng phải từ 0 đến 10000 mm.", "HNL Tool: Table text height must be from 0 to 10000 mm."),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool: Dung sai phải từ 0 đến 10 mm.", "HNL Tool: Tolerance must be from 0 to 10 mm."),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool: Cấu hình tấm không hợp lệ: ", "HNL Tool: Invalid panel settings: "),
            new System.Collections.Generic.KeyValuePair<string,string>("Đang chờ AutoCAD nhận lệnh HCECALC...", "Waiting for AutoCAD to receive HCECALC..."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đã đổi cấu hình - bảng vừa tạo theo ", "Settings changed - table created using "),
            new System.Collections.Generic.KeyValuePair<string,string>("Kết thúc lệnh AutoCAD trước khi tính", "Finish the active AutoCAD command before calculating"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chỉ dùng với Tấm dài hoặc Kết hợp.", "Only used with Long or Combined panels."),
            new System.Collections.Generic.KeyValuePair<string,string>("Nhập dung sai lưới từ 0 đến 10 mm.", "Enter grid tolerance from 0 to 10 mm."),
            new System.Collections.Generic.KeyValuePair<string,string>("Chỉ dùng khi Loại tấm là Kết hợp.", "Only used with Combined panel type."),
            new System.Collections.Generic.KeyValuePair<string,string>("Bật Sai số lưới để nhập dung sai.", "Enable grid tolerance to edit this value."),
            new System.Collections.Generic.KeyValuePair<string,string>("Mở HNL Ceiling Framing Pro (HCF)", "Open HNL Ceiling Framing Pro (HCF)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cấu hình lần tính tiếp theo: ", "Next calculation: "),
            new System.Collections.Generic.KeyValuePair<string,string>("Khôi phục giao diện mặc định", "Reset appearance"),
            new System.Collections.Generic.KeyValuePair<string,string>("Đối chiếu Golden (HCEGOLDEN)", "Compare Golden (HCEGOLDEN)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chỉ kiểm tra, không sửa DWG.", "Read-only check; does not modify DWG."),
            new System.Collections.Generic.KeyValuePair<string,string>("(Theo CTABLESTYLE hiện hành)", "(Follow current CTABLESTYLE)"),
            new System.Collections.Generic.KeyValuePair<string,string>(" (không tự cập nhật bảng cũ)", " (existing tables unchanged)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chuẩn bị phân tích Hatch...", "Preparing Hatch analysis..."),
            new System.Collections.Generic.KeyValuePair<string,string>("Đã dừng hoặc hủy thao tác.", "Operation stopped or canceled."),
            new System.Collections.Generic.KeyValuePair<string,string>("Dùng chung giao diện HCE", "HCE interface preferences"),
            new System.Collections.Generic.KeyValuePair<string,string>("Quét Golden (read-only)", "Scan Golden (read-only)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chọn Hatch và tạo bảng", "Select Hatch and create table"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểm tra Hatch (HCEQA)", "Check Hatch (HCEQA)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo Hatch (gốc/hướng)", "Follow Hatch (origin/direction)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểm tra Hatch đã chọn", "Check selected Hatch"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cài đặt giao diện HCE", "HCE appearance settings"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kích thước & kiểu chữ", "Size & text style"),
            new System.Collections.Generic.KeyValuePair<string,string>("Khoảng cách các khối", "Card spacing"),
            new System.Collections.Generic.KeyValuePair<string,string>("02  Cài đặt tính tấm", "02  Panel settings"),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo Layer hiện hành", "Follow current layer"),
            new System.Collections.Generic.KeyValuePair<string,string>("(Theo bảng hiện tại)", "(Follow current table)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Sẵn sàng tính tấm.", "Ready to calculate panels."),
            new System.Collections.Generic.KeyValuePair<string,string>("HNL Tool - Tắt HCE", "HNL Tool - Close HCE"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tấm ngắn làm chính", "Short panels first"),
            new System.Collections.Generic.KeyValuePair<string,string>("Dung sai (0-10 mm)", "Tolerance (0–10 mm)"),

            new System.Collections.Generic.KeyValuePair<string,string>("Tấm dài làm chính", "Long panels first"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cao chữ bảng (mm)", "Table text height (mm)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Liệt kê mảnh biên", "List border pieces"),
            new System.Collections.Generic.KeyValuePair<string,string>("Khoảng cách dòng", "Row spacing"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chọn gốc + hướng", "Select origin + direction"),
            new System.Collections.Generic.KeyValuePair<string,string>("Khoảng cách cột", "Column spacing"),
            new System.Collections.Generic.KeyValuePair<string,string>("Ưu tiên kết hợp", "Combined priority"),
            new System.Collections.Generic.KeyValuePair<string,string>("Lớp và hiển thị", "Layers & display"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chi tiết (chậm)", "Detailed (slower)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Phân tích Hatch", "Analyze Hatch"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểm tra Golden", "Golden check"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểu giao diện", "Appearance"),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo giao diện", "Follow theme"),
            new System.Collections.Generic.KeyValuePair<string,string>("01  Chọn Hatch", "01  Select Hatch"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chế độ liệt kê", "List mode"),
            new System.Collections.Generic.KeyValuePair<string,string>("; cần tính lại", "; recalculate"),
            new System.Collections.Generic.KeyValuePair<string,string>("Hoàn tất bảng ", "Table completed: "),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểm tra Hatch", "Check Hatch"),
            new System.Collections.Generic.KeyValuePair<string,string>("Đang xử lý...", "Processing..."),
            new System.Collections.Generic.KeyValuePair<string,string>("Cao chữ bảng=", "Table text height="),
            new System.Collections.Generic.KeyValuePair<string,string>("Hướng tấm dài", "Long panel direction"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểu bảng CAD", "CAD table style"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cao mã ô (mm)", "Cell label height (mm)"),
            new System.Collections.Generic.KeyValuePair<string,string>("Đóng cài đặt", "Close settings"),
            new System.Collections.Generic.KeyValuePair<string,string>("Màu nhấn HNL", "HNL accent"),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo AutoCAD", "Follow AutoCAD"),
            new System.Collections.Generic.KeyValuePair<string,string>("03  Kiểm tra", "03  Checks"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kiểu chữ CAD", "CAD text style"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chế độ lưới", "Grid mode"),
            new System.Collections.Generic.KeyValuePair<string,string>("Sai số lưới", "Grid tolerance"),
            new System.Collections.Generic.KeyValuePair<string,string>("Chế độ màu", "Color mode"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tiêu chuẩn", "Standard"),
            new System.Collections.Generic.KeyValuePair<string,string>("Layer mã ô", "Cell label layer"),
            new System.Collections.Generic.KeyValuePair<string,string>("Layer bảng", "Table layer"),
            new System.Collections.Generic.KeyValuePair<string,string>("Trần chìm", "Concealed ceiling"),
            new System.Collections.Generic.KeyValuePair<string,string>("Đọc Hatch", "Read Hatch"),
            new System.Collections.Generic.KeyValuePair<string,string>("Ngôn ngữ", "Language"),
            new System.Collections.Generic.KeyValuePair<string,string>("Xanh HNL", "HNL blue"),
            new System.Collections.Generic.KeyValuePair<string,string>("Loại tấm", "Panel type"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tấm ngắn", "Short panels"),
            new System.Collections.Generic.KeyValuePair<string,string>("Căn lưới", "Grid alignment"),
            new System.Collections.Generic.KeyValuePair<string,string>("Bảng CAD", "CAD table"),
            new System.Collections.Generic.KeyValuePair<string,string>("Hiển thị", "Show"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tổng hợp", "Summary"),
            new System.Collections.Generic.KeyValuePair<string,string>("Ghép tấm", "Pack panels"),
            new System.Collections.Generic.KeyValuePair<string,string>("Lập bảng", "Create table"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cài đặt", "Settings"),
            new System.Collections.Generic.KeyValuePair<string,string>("Màu chữ", "Text color"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cổ điển", "Classic"),
            new System.Collections.Generic.KeyValuePair<string,string>("Xanh lá", "Green"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tắt HCE", "Close HCE"),
            new System.Collections.Generic.KeyValuePair<string,string>("Hệ trần", "Ceiling system"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tấm dài", "Long panels"),
            new System.Collections.Generic.KeyValuePair<string,string>("Kết hợp", "Combined"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cỡ chữ", "Text size"),
            new System.Collections.Generic.KeyValuePair<string,string>("Thoáng", "Spacious"),
            new System.Collections.Generic.KeyValuePair<string,string>("Hệ tấm", "Panel system"),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo X", "Along X"),
            new System.Collections.Generic.KeyValuePair<string,string>("Theo Y", "Along Y"),
            new System.Collections.Generic.KeyValuePair<string,string>("Sáng", "Light"),
            new System.Collections.Generic.KeyValuePair<string,string>(" | chữ ", " | text "),
            new System.Collections.Generic.KeyValuePair<string,string>("Tối", "Dark"),
            new System.Collections.Generic.KeyValuePair<string,string>("Tím", "Purple"),
            new System.Collections.Generic.KeyValuePair<string,string>("Cam", "Orange"),
            new System.Collections.Generic.KeyValuePair<string,string>("Gọn", "Compact"),
            new System.Collections.Generic.KeyValuePair<string,string>("Bật", "On"),
        };
        private static string Translate(string text, bool english)
        {
            if (!english || string.IsNullOrEmpty(text)) return text;
            foreach(var pair in LocalText) text=text.Replace(pair.Key,pair.Value);
            return text;
        }
        private string TranslateUi(string text) => Translate(text,English);
        private sealed class ChoiceTranslation : System.Windows.Data.IValueConverter
        {
            private readonly bool _english;
            private readonly bool _rawCadNames;
            internal ChoiceTranslation(bool english,bool rawCadNames){_english=english;_rawCadNames=rawCadNames;}
            public object Convert(object value,Type targetType,object parameter,CultureInfo culture)
            {
                var name=value as string ?? "";
                if (_rawCadNames && name!="Theo Layer hiện hành" && name!="(Theo CTABLESTYLE hiện hành)" && name!="(Theo bảng hiện tại)") return name;
                return Translate(name,_english);
            }
            public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture) => System.Windows.Data.Binding.DoNothing;
        }
        private void ApplyLanguage()
        {
            if (_lastEnglish==English) return;
            _lastEnglish=English;
            foreach(var entry in _localTexts) entry.Key.Text=TranslateUi(entry.Value);
            foreach(var entry in _localContents) entry.Key.Content=TranslateUi(entry.Value);
            foreach(var entry in _localTips) entry.Key.ToolTip=TranslateUi(entry.Value);
            foreach(var cb in _localCombos)
            {
                var rawCad=cb==_legacyLabelLayer || cb==_legacyTableLayer || cb==_legacyCadTableStyle || cb==_legacyTableStyle;
                var converter=new ChoiceTranslation(English,rawCad);
                var text=new FrameworkElementFactory(typeof(TextBlock));
                text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(){Converter=converter});
                text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);
                text.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
                text.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
                cb.ItemTemplate=new DataTemplate(){VisualTree=text};
                if(!_localTips.ContainsKey(cb))
                    cb.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("SelectedItem"){Source=cb,Converter=converter});
            }
            if (_workStage!=null) { _workStage.Text=TranslateUi(_rawWorkStage); _workStage.ToolTip=_workStage.Text; }
            if (_legacyValidation!=null) _legacyValidation.Text=TranslateUi(_rawValidation);
            if (_stopHceButton!=null) System.Windows.Automation.AutomationProperties.SetName(_stopHceButton,TranslateUi("Tắt HCE"));
            if (_appearanceGear!=null) System.Windows.Automation.AutomationProperties.SetName(_appearanceGear,TranslateUi("Cài đặt giao diện HCE"));
            var profile=ActiveLegacyProfile();
            if(profile!=null) RefreshSelectionState(profile);
        }
        private void SetValidation(string message)
        {
            _rawValidation=message;
            if(_legacyValidation!=null) _legacyValidation.Text=TranslateUi(message);
        }

        private void BindThemeTree(DependencyObject node)
        {
            if (node is FrameworkElement f)
            {
                var bind = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<DependencyProperty,string>>();
                var locals=f.GetLocalValueEnumerator();
                while(locals.MoveNext())
                {
                    var value=locals.Current.Value;
                    string? key = ReferenceEquals(value,_background)?"AppBackground":
                        ReferenceEquals(value,_surface)?"CardBackground":
                        ReferenceEquals(value,_border)?"CardBorder":
                        ReferenceEquals(value,_primary)?"PrimaryText":
                        ReferenceEquals(value,_muted)?"SecondaryText":
                        ReferenceEquals(value,_accent)?"AccentStrong":
                        ReferenceEquals(value,_accentSoft)?"AccentSoft":null;
                    if(key!=null) bind.Add(new System.Collections.Generic.KeyValuePair<DependencyProperty,string>(locals.Current.Property,key));
                }
                foreach(var pair in bind) f.SetResourceReference(pair.Key,pair.Value);
                if(f is TextBlock label && label!=_workStage && label!=_workPercent && label!=_legacyValidation && !string.IsNullOrEmpty(label.Text))
                    _localTexts[label]=label.Text;
                if(f is ContentControl content && !(f is ComboBox) && content.Content is string caption) _localContents[content]=caption;
                if(f.ToolTip is string tip && f!=_workStage) _localTips[f]=tip;
                if (f is TextBlock text && !_baseTextSizes.ContainsKey(text)) _baseTextSizes[text]=text.FontSize;
                if (f is TextBox box)
                {
                    box.SetResourceReference(Control.BackgroundProperty,"InputBackground");
                    box.SetResourceReference(Control.BorderBrushProperty,"InputBorder");
                    box.SetResourceReference(Control.FontSizeProperty,"HceBodySize");
                }
                if (f is ComboBox cb)
                {
                    _localCombos.Add(cb);
                    cb.SetResourceReference(Control.FontSizeProperty,"HceBodySize");
                    cb.SetResourceReference(Control.ForegroundProperty,"PrimaryText");
                    if(cb.ToolTip==null) cb.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding("SelectedItem"){Source=cb});
                }
                if ((f is Grid || f is StackPanel || f is WpfBorder) && !_baseMargins.ContainsKey(f))
                    _baseMargins[f]=f.Margin;
                if ((f is ComboBox || f is TextBox || f is CheckBox || f is WpfButton) && !_baseMinHeights.ContainsKey(f))
                    _baseMinHeights[f]=f.MinHeight;
            }
            foreach(var child in LogicalTreeHelper.GetChildren(node))
                if(child is DependencyObject d) BindThemeTree(d);
        }

        private void ApplyAppearance()
        {
            HcePaletteAppearance.ApplyTheme(this,_appearance,_hostDark);
            if(!IsLiquidGlass)ResetScrollHover();
            var scale = _appearance.TextScale=="90%"?.9 : _appearance.TextScale=="110%"?1.1 : _appearance.TextScale=="120%"?1.2 : 1.0;
            Resources["HceBodySize"]=BodyTextSize*scale;
            FontSize=BodyTextSize*scale;
            var rowGap=_appearance.RowSpacing=="Thoáng"?8.0:_appearance.RowSpacing=="Tiêu chuẩn"?6.0:4.0;
            var cardGap=_appearance.CardSpacing=="Thoáng"?9.0:_appearance.CardSpacing=="Tiêu chuẩn"?7.0:5.0;
            var columnGap=_appearance.ColumnSpacing=="Thoáng"?146.0:_appearance.ColumnSpacing=="Gọn"?130.0:138.0;
            // Same technical editor token as HCF: extra line height at 110/120% prevents
            // bottom-clipped glyphs. Keep row spacing independent from text scale.
            var editorHeight=Math.Ceiling(ControlMinHeight+Math.Max(0.0,BodyTextSize*scale-BodyTextSize)*3.0);
            foreach(var item in _baseTextSizes)
            {
                item.Key.FontSize=item.Value*scale;
                item.Key.LineHeight=Math.Max(13.0,item.Value+2.0)*scale;
            }
            foreach(var item in _baseMargins)
            {
                var m=item.Value;
                if (m.Bottom==CardSpacing && item.Key is WpfBorder) item.Key.Margin=new Thickness(m.Left,m.Top,m.Right,cardGap);
                else if (m.Bottom==RowSpacing) item.Key.Margin=new Thickness(m.Left,m.Top,m.Right,rowGap);
                if(item.Key is Grid grid && grid.ColumnDefinitions.Count==2 && grid.ColumnDefinitions[0].Width.IsAbsolute &&
                   (Math.Abs(grid.ColumnDefinitions[0].Width.Value-138)<.01 || grid.Tag as string=="HCEAppearanceField"))
                    grid.Tag="HCEAppearanceField";
                if(item.Key is Grid field && field.Tag as string=="HCEAppearanceField") field.ColumnDefinitions[0].Width=new GridLength(field.ActualWidth>0?Math.Min(columnGap,Math.Max(82,field.ActualWidth*.46)):columnGap);
            }
            foreach(var item in _baseMinHeights)
                if(item.Value>=ControlMinHeight && item.Key.Width!=34) item.Key.MinHeight=item.Value*scale;
            // Normalize only real property rows; preserve header, footer, rail and action
            // hierarchy. A long label may wrap and expand the row, while all editors
            // retain the same height and remain vertically centered.
            foreach(var item in _baseMargins)
            {
                if(item.Key is Grid row && Equals(row.Tag,"HCEAppearanceField"))
                {
                    var label=row.Children.OfType<TextBlock>().FirstOrDefault(x=>Grid.GetColumn(x)==0);
                    var editors=row.Children.OfType<Control>().Where(x=>Grid.GetColumn(x)==1&&(x is ComboBox||x is TextBox||x is CheckBox)).ToArray();
                    if(label==null||editors.Length==0)continue;
                    row.Margin=new Thickness(item.Value.Left,0,item.Value.Right,rowGap);
                    row.MinHeight=editorHeight;
                    label.VerticalAlignment=VerticalAlignment.Center;
                    label.Margin=new Thickness(label.Margin.Left,0,label.Margin.Right,0);
                    foreach(var editor in editors)
                    {
                        editor.MinHeight=editorHeight;
                        editor.Height=editorHeight;
                        editor.VerticalAlignment=VerticalAlignment.Center;
                        editor.VerticalContentAlignment=VerticalAlignment.Center;
                    }
                }
                else if(item.Key is StackPanel subcard && Equals(subcard.Tag,"HCEOutputRows"))
                    subcard.Margin=new Thickness(item.Value.Left,rowGap,item.Value.Right,item.Value.Bottom);
            }
            foreach(var item in _baseMinHeights)
                if(item.Key is WpfButton action && Equals(action.Tag,"HCEActionButton"))
                {
                    action.Margin=new Thickness(0,0,0,rowGap);
                    action.MinHeight=item.Value>ControlMinHeight?Math.Max(editorHeight,item.Value*scale):editorHeight;
                }
            SetResourceReference(BackgroundProperty,"AppBackground");
            HcePaletteMaterials.RefreshScrollBars(this);
            ScheduleFieldWidths();
            _loadingAppearance=true;
            try {
                foreach(var entry in _appearanceChoices)
                {
                    var value=typeof(HceUiPreferences).GetProperty(entry.Value)?.GetValue(_appearance,null) as string;
                    entry.Key.SelectedItem=value;
                }
            }finally{_loadingAppearance=false;}
            ApplyLanguage();
        }

        private WpfBorder BuildAppearancePanel()
        {
            var stack=new StackPanel { Margin=new Thickness(2,5,2,8) };
            var head=new StackPanel();
            var header=new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            header.Children.Add(Text("Cài đặt",BodyTextSize,_primary,FontWeights.SemiBold));
            var close=new WpfButton { Content="×", ToolTip="Đóng cài đặt", HorizontalAlignment=HorizontalAlignment.Right, Width=30, MinHeight=27, Name="hceCloseAppearance" };
            close.Click+=(o,e)=>ShowAppearance(false);Grid.SetColumn(close,1);header.Children.Add(close);head.Children.Add(header);
            head.Children.Add(Text("Dùng chung giao diện HCE",HintTextSize,_muted,FontWeights.Normal));
            stack.Children.Add(Card(head));
            var fields=new StackPanel();
            AddAppearanceChoice(fields,"Ngôn ngữ",nameof(HceUiPreferences.Language),HceUiPreferences.Languages);
            AddAppearanceChoice(fields,"Kiểu giao diện",nameof(HceUiPreferences.AppearanceKind),HceUiPreferences.AppearanceKinds);
            AddAppearanceChoice(fields,"Chế độ màu",nameof(HceUiPreferences.ThemeMode),HceUiPreferences.ThemeModes);
            AddAppearanceChoice(fields,"Màu nhấn HNL",nameof(HceUiPreferences.AccentColor),HceUiPreferences.AccentColors);
            AddAppearanceChoice(fields,"Màu chữ",nameof(HceUiPreferences.TextColor),HceUiPreferences.TextColors);
            AddAppearanceChoice(fields,"Cỡ chữ",nameof(HceUiPreferences.TextScale),HceUiPreferences.TextScales);
            AddAppearanceChoice(fields,"Khoảng cách dòng",nameof(HceUiPreferences.RowSpacing),HceUiPreferences.SpacingModes);
            AddAppearanceChoice(fields,"Khoảng cách cột",nameof(HceUiPreferences.ColumnSpacing),HceUiPreferences.SpacingModes);
            AddAppearanceChoice(fields,"Khoảng cách các khối",nameof(HceUiPreferences.CardSpacing),HceUiPreferences.SpacingModes);
            var reset=new WpfButton { Content="Khôi phục giao diện mặc định", Tag="HCEActionButton", MinHeight=27, Margin=new Thickness(0,0,0,RowSpacing) };
            reset.Click+=(o,e)=>{
                if(System.Windows.MessageBox.Show(TranslateUi("Khôi phục riêng giao diện HCE? Không đổi cấu hình tính tấm hoặc bản vẽ."),"HNL Tool",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question,System.Windows.MessageBoxResult.No)!=System.Windows.MessageBoxResult.Yes)return;
                _appearance.Reset();ApplyAppearance();_appearance.Save();
            };
            fields.Children.Add(reset);
            reset.ToolTip="Chỉ đổi giao diện HCE, không đổi cấu hình DWG, bảng hoặc kết quả.";// No permanent explanatory footer.
            stack.Children.Add(Card(fields));
            var overlay = new WpfBorder { Background=_background, Child=Scroll(stack), Visibility=System.Windows.Visibility.Collapsed };
            return overlay;
        }

        private bool _fieldWidthPending;
        private void ScheduleFieldWidths()
        {
            if(_fieldWidthPending)return;_fieldWidthPending=true;
            Dispatcher.BeginInvoke(new Action(()=>{
                _fieldWidthPending=false;
                var cap=_appearance.ColumnSpacing=="Thoáng"?146.0:_appearance.ColumnSpacing=="Gọn"?130.0:138.0;
                foreach(var item in _baseMargins)
                    if(item.Key is Grid field && field.Tag as string=="HCEAppearanceField" && field.ActualWidth>0)
                        field.ColumnDefinitions[0].Width=new GridLength(Math.Min(cap,Math.Max(82,field.ActualWidth*.46)));
            }),System.Windows.Threading.DispatcherPriority.Loaded);
        }
        private void ShowAppearance(bool open)
        {
            if(_appearancePanel!=null)_appearancePanel.Visibility=open?System.Windows.Visibility.Visible:System.Windows.Visibility.Collapsed;
            if(_mainBody!=null)_mainBody.Visibility=open?System.Windows.Visibility.Collapsed:System.Windows.Visibility.Visible;
            if(open) HcePaletteMaterials.RefreshScrollBars(this);
        }

        private void AddAppearanceChoice(StackPanel host,string caption,string property,string[] options)
        {
            var row=new Grid { Margin=new Thickness(0,0,0,RowSpacing), Tag="HCEAppearanceField" };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(138) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1,GridUnitType.Star) });
            row.Children.Add(Text(caption,BodyTextSize,_muted,FontWeights.Normal));
            var cb=new ComboBox { MinHeight=ControlMinHeight, ItemsSource=options, Name="appearance"+property, Foreground=_primary };
            _appearanceChoices.Add(cb,property);
            cb.SelectionChanged+=(o,e)=>{
                if(_loadingAppearance || !(cb.SelectedItem is string value))return;
                if(property==nameof(HceUiPreferences.AppearanceKind))_appearance.SelectAppearance(value);
                else typeof(HceUiPreferences).GetProperty(property)?.SetValue(_appearance,value,null);
                ApplyAppearance();_appearance.Save();
            };
            Grid.SetColumn(cb,1);row.Children.Add(cb);host.Children.Add(row);
        }

        // Copy the proven 36px/30px/106px vertical tab rail from the Framing Pro.
        // The rail is cosmetic: AutoCAD commands, settings and Core are unchanged.
        private static Style VxtModuleRailStyle()
        {
            const string xaml = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                                        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                                        TargetType='{x:Type TabControl}'>
                <Setter Property='BorderThickness' Value='0'/>
                <Setter Property='Background' Value='{DynamicResource AppBackground}'/>
                <Setter Property='Template'>
                    <Setter.Value>
                        <ControlTemplate TargetType='{x:Type TabControl}'>
                            <Grid Background='{TemplateBinding Background}'>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='36'/>
                                </Grid.ColumnDefinitions>
                                <ContentPresenter Grid.Column='0' x:Name='PART_SelectedContentHost'
                                                  ContentSource='SelectedContent'
                                                  HorizontalAlignment='Stretch' VerticalAlignment='Stretch'/>
                                <Border Grid.Column='1' Background='{DynamicResource CardBackground}'
                                        BorderBrush='{DynamicResource CardBorder}'
                                        BorderThickness='1,0,0,0' Padding='2,5,2,5'>
                                    <StackPanel Orientation='Vertical' IsItemsHost='True'
                                                HorizontalAlignment='Center' VerticalAlignment='Top'
                                                KeyboardNavigation.TabNavigation='Local'/>
                                </Border>
                            </Grid>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private static Style VxtModuleTabStyle()
        {
            const string xaml = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                                        xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                                        TargetType='{x:Type TabItem}'>
                <Setter Property='Foreground' Value='{DynamicResource SecondaryText}'/>
                <Setter Property='Background' Value='Transparent'/>
                <Setter Property='BorderBrush' Value='Transparent'/>
                <Setter Property='FontFamily' Value='Segoe UI'/>
                <Setter Property='FontSize' Value='11'/>
                <Setter Property='FontWeight' Value='SemiBold'/>
                <Setter Property='Width' Value='30'/>
                <Setter Property='Height' Value='106'/>
                <Setter Property='Padding' Value='4,9'/>
                <Setter Property='Cursor' Value='Hand'/>
                <Setter Property='Template'>
                    <Setter.Value>
                        <ControlTemplate TargetType='{x:Type TabItem}'>
                            <Border x:Name='ModeSegment' Background='{TemplateBinding Background}'
                                    BorderBrush='{TemplateBinding BorderBrush}'
                                    BorderThickness='1' CornerRadius='5'
                                    Width='{TemplateBinding Width}' Height='{TemplateBinding Height}'
                                    Margin='0,0,0,5'>
                                <ContentPresenter ContentSource='Header'
                                                  HorizontalAlignment='Center' VerticalAlignment='Center'
                                                  Margin='{TemplateBinding Padding}' RecognizesAccessKey='True'>
                                    <ContentPresenter.LayoutTransform>
                                        <RotateTransform Angle='-90'/>
                                    </ContentPresenter.LayoutTransform>
                                </ContentPresenter>
                            </Border>
                            <ControlTemplate.Triggers>
                                <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='hce:HceScrollInteraction.SuppressHover' Value='False'/></MultiTrigger.Conditions>
                                    <Setter TargetName='ModeSegment' Property='Background'
                                            Value='{DynamicResource AccentSoft}'/>
                                    <Setter Property='Foreground' Value='{DynamicResource PrimaryText}'/>
                                </MultiTrigger>
                                <Trigger Property='IsSelected' Value='True'>
                                    <Setter TargetName='ModeSegment' Property='Background'
                                            Value='{DynamicResource AccentStrong}'/>
                                    <Setter TargetName='ModeSegment' Property='BorderBrush'
                                            Value='{DynamicResource AccentStrong}'/>
                                    <!-- Dark ink on cyan is legible; fixes white-on-light-blue contrast. -->
                                    <Setter Property='Foreground' Value='#082F49'/>
                                </Trigger>
                                <Trigger Property='IsEnabled' Value='False'>
                                    <Setter TargetName='ModeSegment' Property='Opacity' Value='0.45'/>
                                </Trigger>
                            </ControlTemplate.Triggers>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>";
            return (Style)HceScrollInteraction.Parse(xaml);
        }

        private UIElement BuildFramingModule()
        {
            // The Framing Pro is a separate AutoCAD plugin. Do not pretend
            // its trần chìm engine has been merged into HCE.
            var content = new StackPanel { Margin = new Thickness(3, 9, 3, 10) };
            var section = Section("Trần chìm", "#38BDF8");
            section.Children.Add(Text(
                "Module khung trần chìm thuộc HNL Ceiling Framing Pro (HCF). Chức năng tính tấm trong HCE không thay thế thuật toán xương trần.",
                11, _muted, FontWeights.Normal));
            section.Children.Add(CommandButton("Mở HNL Ceiling Framing Pro (HCF)", "HCF", true));
            section.Children.Add(Text("Cần cài HNL Ceiling Framing Pro. Đây là lệnh mở module gốc, không tạo khung từ HCE.",
                10, _muted, FontWeights.Normal));
            content.Children.Add(Card(section));
            return Scroll(content);
        }

        private UIElement BuildLayout()
        {
            // Caption belongs exclusively to PaletteSet.Name above the UI.
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var body = BuildCalculationTab();
            _mainBody=body;
            Grid.SetRow(body, 0);
            root.Children.Add(body);
            _appearancePanel=BuildAppearancePanel();
            Grid.SetRow(_appearancePanel,0);root.Children.Add(_appearancePanel);

            // Compact data-driven progress; no empty stripe or placeholder at idle.
            var strip = new Grid();
            strip.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            strip.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var top = new Grid { Name = "hceFooterRow", MinHeight = 34 };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var stageRow = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            stageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            stageRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _workIndicator = new WpfBorder
            {
                Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
                Background = _muted, Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            stageRow.Children.Add(_workIndicator);
            _workStage = Text("Sẵn sàng tính tấm.", BodyTextSize, _primary, FontWeights.SemiBold);
            _workStage.Name = "hceStatusStage";
            _workStage.TextWrapping = TextWrapping.NoWrap;
            _workStage.TextTrimming = TextTrimming.CharacterEllipsis;
            _workStage.VerticalAlignment = VerticalAlignment.Center;
            _workStage.ToolTip = "Sẵn sàng tính tấm.";
            Grid.SetColumn(_workStage, 1);
            stageRow.Children.Add(_workStage);
            top.Children.Add(stageRow);

            _workPercent = Text("", BodyTextSize, _accent, FontWeights.SemiBold);
            _workPercent.Name = "hceStatusPercent";
            _workPercent.VerticalAlignment = VerticalAlignment.Center;
            _workPercent.Margin = new Thickness(9, 0, 6, 0);
            _workPercent.Visibility = System.Windows.Visibility.Collapsed;
            Grid.SetColumn(_workPercent, 1);
            top.Children.Add(_workPercent);
            strip.Children.Add(top);

            _workProgress = new ProgressBar
            {
                Name = "hceStatusProgress", Minimum = 0, Maximum = 100, Value = 0, Height = 5,
                Visibility = System.Windows.Visibility.Collapsed,
                IsIndeterminate = false,
                Foreground = _accent, Background = _border,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(10, 4, 10, 0),
                ToolTip = "Phần trăm HCE theo từng giai đoạn: đọc Hatch, phân tích, ghép tấm, lập bảng."
            };
            Grid.SetRow(_workProgress, 1);
            strip.Children.Add(_workProgress);

            var progressFooter = new WpfBorder
            {
                Background = _surface, BorderBrush = _border,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Name = "hceStatusFooter", Padding = new Thickness(0, 2, 0, 2), Child = strip
            };
            Grid.SetRow(progressFooter, 1);
            root.Children.Add(progressFooter);

            // Match HCF's independent right-hand 40px navigation rail.
            // STOP is not a calculation-mode tab and never cancels Core mid-run.
            var rightRail = new Grid
            {
                Name = "hceRightRail", Width = 40, Background = _surface,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            // STOP stays at the upper right; the native Palette title already names HCE.
            rightRail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightRail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rightRail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Match current HCF: compact icon-only red 34x34 STOP on the right rail.
            // Confirmation, cancellation guard and HCESTOP command stay unchanged.
            var stopIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M10,2 L10,10 M5,5 A8,8 0 1 0 15,5"),
                Width = 19, Height = 19, Stretch = Stretch.Uniform,
                Stroke = Brush("#FFFFFF"), StrokeThickness = 2.3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            _stopHceButton = new WpfButton
            {
                Name = "hceStopButton", Content = stopIcon, Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(0),
                Margin = new Thickness(3, 5, 3, 5),
                Background = Brush("#B83B45"), BorderBrush = Brush("#D5646F"),
                Foreground = Brush("#FFFFFF"),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "Tắt HCE: đóng giao diện; AutoCAD và bản vẽ vẫn mở."
            };
            System.Windows.Automation.AutomationProperties.SetName(_stopHceButton, "Tắt HCE");
            const string stopTemplateXaml = @"<ControlTemplate
                    xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                    TargetType='{x:Type Button}'>
                <Border x:Name='StopSurface' CornerRadius='5'
                        Background='{TemplateBinding Background}'
                        BorderBrush='{TemplateBinding BorderBrush}'
                        BorderThickness='{TemplateBinding BorderThickness}'>
                    <ContentPresenter HorizontalAlignment='Center'
                                      VerticalAlignment='Center'
                                      ContentSource='Content'/>
                </Border>
                <ControlTemplate.Triggers>
                    <Trigger Property='IsMouseOver' Value='True'>
                        <Setter TargetName='StopSurface' Property='Background' Value='#D34B57'/>
                        <Setter TargetName='StopSurface' Property='BorderBrush' Value='#F08490'/>
                    </Trigger>
                    <Trigger Property='IsPressed' Value='True'>
                        <Setter TargetName='StopSurface' Property='Background' Value='#96303A'/>
                    </Trigger>
                    <Trigger Property='IsEnabled' Value='False'>
                        <Setter TargetName='StopSurface' Property='Opacity' Value='0.45'/>
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>";
            _stopHceButton.Template = (ControlTemplate)XamlReader.Parse(stopTemplateXaml);
            _stopHceButton.Click += (sender, args) => RequestStopHce();
            Grid.SetRow(_stopHceButton, 0);
            rightRail.Children.Add(_stopHceButton);
            var gearIcon=new System.Windows.Shapes.Path { Data=Geometry.Parse("M10 3 L14 3 L14.7 6.2 L16.2 7.1 L19.3 6.2 L21.3 9.7 L19 12 L19 13 L21.3 15.3 L19.3 18.8 L16.2 17.9 L14.7 18.8 L14 22 L10 22 L9.3 18.8 L7.8 17.9 L4.7 18.8 L2.7 15.3 L5 13 L5 12 L2.7 9.7 L4.7 6.2 L7.8 7.1 L9.3 6.2 Z M9 12.5 A3 3 0 1 0 15 12.5 A3 3 0 1 0 9 12.5"), Width=19, Height=19, Stretch=Stretch.Uniform, StrokeThickness=1.7 };
            gearIcon.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"SecondaryText");
            _appearanceGear=new WpfButton { Content=gearIcon, Width=34, Height=34, Padding=new Thickness(0),
                VerticalAlignment=VerticalAlignment.Bottom, HorizontalAlignment=HorizontalAlignment.Center, Margin=new Thickness(0,2,0,2), ToolTip="Cài đặt giao diện HCE", Name="hceAppearanceGear" };
            System.Windows.Automation.AutomationProperties.SetName(_appearanceGear,"Cài đặt giao diện HCE");
            _appearanceGear.Click+=(o,e)=>ShowAppearance(_appearancePanel?.Visibility!=System.Windows.Visibility.Visible);
            Grid.SetRow(_appearanceGear,2);rightRail.Children.Add(_appearanceGear);
            Grid.SetColumn(rightRail, 1);
            Grid.SetRowSpan(rightRail, 2);
            root.Children.Add(rightRail);
            return root;
        }

        internal void UpdateWorkProgress(int percent, string stage, bool indeterminate)
        {
            // AutoCAD remains in charge of the real modal progress meter.
            // This Palette mirrors supplied stage percentages; never fake
            // a smooth percentage with timers or re-enter CAD transactions.
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(
                    () => UpdateWorkProgress(percent, stage, indeterminate)));
                return;
            }
            if (_workProgress == null || _workStage == null || _workPercent == null)
                return;

            var stageText = string.IsNullOrWhiteSpace(stage) ? "Đang xử lý..." : stage;
            var value = Math.Max(0, Math.Min(100, percent));
            var ready = !indeterminate && value == 0 && stageText == "Sẵn sàng tính tấm.";
            var stale = !indeterminate && value == 0 && stageText.StartsWith("Đã đổi cấu hình", StringComparison.Ordinal);
            var canceled = !indeterminate && value == 0 && stageText == "Đã dừng hoặc hủy thao tác.";
            var running = !ready && !stale && !canceled && (indeterminate || HcePaletteService.IsCalculating || (value > 0 && value < 100));
            var completed = !running && !indeterminate && value == 100;

            _rawWorkStage = stageText;
            _workStage.Text = TranslateUi(stageText);
            _workStage.ToolTip = _workStage.Text;
            _workProgress.Visibility = running ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            _workProgress.IsIndeterminate = running && indeterminate;
            if (!indeterminate) _workProgress.Value = ready || stale || canceled ? 0 : value;
            _workPercent.Visibility = completed || (running && !indeterminate) ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            _workPercent.Text = _workPercent.Visibility == System.Windows.Visibility.Visible ? value.ToString(CultureInfo.InvariantCulture) + "%" : "";
            if (_workIndicator != null)
            {
                if (completed || stale || canceled) _workIndicator.Background=completed?_workSuccess:_workCanceled;
                else _workIndicator.SetResourceReference(WpfBorder.BackgroundProperty,ready?"SecondaryText":"AccentStrong");
            }
            if (_stopHceButton != null)
                _stopHceButton.IsEnabled = !HcePaletteService.IsCalculating;
        }

        private void RequestStopHce()
        {
            if (HcePaletteService.IsCalculating) return;
            var confirmation = System.Windows.MessageBox.Show(
                TranslateUi("Tắt HCE? AutoCAD và bảng đã tạo vẫn được giữ nguyên."),
                TranslateUi("HNL Tool - Tắt HCE"),
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question,
                System.Windows.MessageBoxResult.No);
            if (confirmation != System.Windows.MessageBoxResult.Yes) return;
            var document = CadApplication.DocumentManager.MdiActiveDocument;
            if (document == null)
                HcePaletteService.StopInCommandContext();
            else
                document.SendStringToExecute("HCESTOP\n", true, false, false);
        }

        private UIElement BuildCalculationTab()
        {
            var content = new StackPanel { Margin = new Thickness(0, 6, 0, 8) };

            var selection = Section("01  Chọn Hatch", "#2497FF");
            var calculateButton = CommandButton("Chọn Hatch và tạo bảng", "HCECALC", true);
            _nextCalculationButton=calculateButton;
            calculateButton.ToolTip =
                "Chọn Hatch, tính lại và đặt bảng CAD mới. Nhấn Esc để hủy đặt bảng. " +
                "Kết quả trên dòng lệnh AutoCAD; chưa hỗ trợ xem trước hình học.";
            selection.Children.Add(calculateButton);
            content.Children.Add(Card(selection));

            content.Children.Add(Card(BuildLegacySettingsPanel()));

            // The existing progress strip and CAD command log show actual results.
            // Do not keep an empty "Kết quả" card solely to advertise a missing feature.
            var check = Section("03  Kiểm tra", "#A78BFA");
            var hatchCheck=CommandButton("Kiểm tra Hatch (HCEQA)", "HCEQA", false);
            hatchCheck.ToolTip="Chỉ kiểm tra, không sửa DWG.";check.Children.Add(hatchCheck);
            var goldenCheck=CommandButton("Đối chiếu Golden (HCEGOLDEN)", "HCEGOLDEN", false);
            goldenCheck.ToolTip="Chỉ kiểm tra, không sửa DWG.";check.Children.Add(goldenCheck);
            content.Children.Add(Card(check));

            return Scroll(content);
        }


        private StackPanel BuildLegacySettingsPanel()
        {
            var config = Section("Hệ tấm", "#22C55E");
            config.Children.Add(Choice("Family", "Hệ trần", new[] { "600 mm", "610 mm" },
                new[] { "600", "610" }));
            config.Children.Add(Choice("Module", "Loại tấm", new[] {
                "Tấm ngắn", "Tấm dài", "Kết hợp"
            }, new[] { "S", "D", "M" }));
            config.Children.Add(Choice("Priority", "Ưu tiên kết hợp", new[] {
                "Tấm ngắn làm chính", "Tấm dài làm chính"
            }, new[] { "S", "D" }));
            config.Children.Add(Choice("Direction", "Hướng tấm dài", new[] {
                "Theo X", "Theo Y"
            }, new[] { "X", "Y" }));

            var gridSection = Section("Căn lưới", "#2497FF");
            gridSection.Children.Add(Choice("Grid", "Chế độ lưới", new[] {
                "Theo Hatch (gốc/hướng)", "Chọn gốc + hướng", "WCS (0,0)"
            }, new[] { "3", "2", "1" }));
            var snapRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            snapRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            snapRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _legacySnap = new CheckBox { Content = "Bật", Foreground = _primary, MinHeight = ControlMinHeight, VerticalContentAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_legacySnap, 1);
            _legacySnap.Checked += (sender, args) => SaveLegacySnap(true);
            _legacySnap.Unchecked += (sender, args) => SaveLegacySnap(false);
            snapRow.Children.Add(Text("Sai số lưới", BodyTextSize, _muted, FontWeights.Normal));
            snapRow.Children.Add(_legacySnap);
            gridSection.Children.Add(snapRow);
            var tol = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            tol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            tol.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tol.Children.Add(Text("Dung sai (0-10 mm)", BodyTextSize, _muted, FontWeights.Normal));
            _legacyTolerance = new TextBox { MinHeight = ControlMinHeight,
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = _primary, Background = (Brush)Resources["InputBackground"],
                BorderBrush = (Brush)Resources["InputBorder"],
                Padding = new Thickness(6, 3, 6, 3) };
            _legacyTolerance.LostFocus += (sender, args) => SaveLegacyTolerance();
            Grid.SetColumn(_legacyTolerance, 1);
            tol.Children.Add(_legacyTolerance);
            gridSection.Children.Add(tol);

            var wrapped = new StackPanel();
            _legacySettingsEditor = wrapped;
            wrapped.Children.Add(Card(config));
            wrapped.Children.Add(Card(gridSection));
            var table = Section("Bảng CAD", "#A78BFA");
            var resources=new StackPanel{Tag="HCEOutputRows",Margin=new Thickness(0,RowSpacing,0,0)};
            var sizes=new StackPanel{Tag="HCEOutputRows",Margin=new Thickness(0,RowSpacing,0,0)};
            _legacyLabelLayer=AddLayerChoice(resources,"Layer mã ô","hceLabelLayer",true);
            _legacyTableLayer=AddLayerChoice(resources,"Layer bảng","hceTableLayer",false);
            var cadStyleRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            cadStyleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            cadStyleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cadStyleRow.Children.Add(Text("Kiểu bảng CAD", BodyTextSize, _muted, FontWeights.Normal));
            _legacyCadTableStyle = new ComboBox { MinHeight = ControlMinHeight, Foreground = _primary, Name="hceCadTableStyle" };
            _legacyCadTableStyle.SelectionChanged += (sender, args) =>
            {
                if (_loadingLegacyControls || _legacyCadTableStyle.SelectedIndex < 0) return;
                var profile = ActiveLegacyProfile();
                if (profile == null) return;
                profile.CadTableStyle = _legacyCadTableStyle.SelectedIndex == 0 ? string.Empty :
                    _legacyCadTableStyle.SelectedItem?.ToString() ?? string.Empty;
                RefreshSelectionState(profile);MarkResultsOutdated();
            };
            Grid.SetColumn(_legacyCadTableStyle, 1);
            cadStyleRow.Children.Add(_legacyCadTableStyle);
            sizes.Children.Add(cadStyleRow);
            var styleRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            styleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            styleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            styleRow.Children.Add(Text("Kiểu chữ CAD", BodyTextSize, _muted, FontWeights.Normal));
            _legacyTableStyle = new ComboBox
            {
                MinHeight = ControlMinHeight, Foreground = _primary, Name="hceCadTextStyle"
            };
            _legacyTableStyle.SelectionChanged += (sender, args) =>
            {
                if (_loadingLegacyControls || _legacyTableStyle.SelectedIndex < 0) return;
                var profile = ActiveLegacyProfile();
                if (profile == null) return;
                profile.TableTextStyle = _legacyTableStyle.SelectedIndex == 0 ? string.Empty :
                    _legacyTableStyle.SelectedItem?.ToString() ?? string.Empty;
                MarkResultsOutdated();
            };
            Grid.SetColumn(_legacyTableStyle, 1);
            styleRow.Children.Add(_legacyTableStyle);
            sizes.Children.Add(styleRow);

            // Resource creation remains the explicit HCESTYLE CAD command, not a palette button.
            // HCE creates text/table output, not Dimension entities. Do not invent DimStyle
            // controls or explanatory notes; supported settings remain separated by purpose.

            var heightRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            heightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            heightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heightRow.Children.Add(Text("Cao chữ bảng (mm)", BodyTextSize, _muted, FontWeights.Normal));
            _legacyTableHeight = new TextBox
            {
                Name="hceTableTextHeight",
                MinHeight = ControlMinHeight, HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = _primary, Background = (Brush)Resources["InputBackground"],
                BorderBrush = (Brush)Resources["InputBorder"],
                Padding = new Thickness(6, 3, 6, 3)
            };
            _legacyTableHeight.ToolTip =
                "Cao chữ bảng: 0 = theo TableStyle. Dùng số dương để đặt chiều cao chữ (mm) cho bảng CAD mới. " +
                "Chiều rộng cột và chiều cao hàng tự khớp MTEXT; bảng CAD cũ không tự cập nhật.";
            _legacyTableHeight.LostFocus += (sender, args) => SaveLegacyTableHeight();
            Grid.SetColumn(_legacyTableHeight, 1);
            heightRow.Children.Add(_legacyTableHeight);
            sizes.Children.Add(heightRow);
            var labelHeightRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            labelHeightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            labelHeightRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            labelHeightRow.Children.Add(Text("Cao mã ô (mm)", BodyTextSize, _muted, FontWeights.Normal));
            _legacyLabelHeight = new TextBox
            {
                Name="hceLabelTextHeight",
                MinHeight = ControlMinHeight, HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                Foreground = _primary, Background = (Brush)Resources["InputBackground"],
                BorderBrush = (Brush)Resources["InputBorder"],
                Padding = new Thickness(6, 3, 6, 3)
            };
            _legacyLabelHeight.ToolTip = "Chiều cao mã ô N/G/L trong bản vẽ (mm), áp dụng khi tạo mới.";
            _legacyLabelHeight.LostFocus += (sender, args) => SaveLegacyLabelHeight();
            Grid.SetColumn(_legacyLabelHeight, 1);
            labelHeightRow.Children.Add(_legacyLabelHeight);
            sizes.Children.Add(labelHeightRow);
            wrapped.Children.Add(OutputSettingsCard("Kích thước & kiểu chữ","hceSizeSettings",sizes));
            wrapped.Children.Add(OutputSettingsCard("Lớp và hiển thị","hceLayerSettings",resources));
            var cutListRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            cutListRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            cutListRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cutListLabel = Text("Liệt kê mảnh biên", BodyTextSize, _muted, FontWeights.Normal);
            cutListLabel.Cursor = System.Windows.Input.Cursors.Hand;
            cutListLabel.MouseLeftButtonUp += (sender, args) =>
            {
                if (_legacyCutList != null)
                    _legacyCutList.IsChecked = _legacyCutList.IsChecked != true;
            };
            cutListRow.Children.Add(cutListLabel);
            _legacyCutList = new CheckBox
            {
                Content = "Hiển thị", Foreground = _primary, MinHeight = ControlMinHeight,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _legacyCutList.Checked += (sender, args) => SaveLegacyCutList(true);
            _legacyCutList.Unchecked += (sender, args) => SaveLegacyCutList(false);
            Grid.SetColumn(_legacyCutList, 1);
            cutListRow.Children.Add(_legacyCutList);
            table.Children.Add(cutListRow);
            var cutModeRow = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            cutModeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            cutModeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cutModeLabel = Text("Chế độ liệt kê", BodyTextSize, _muted, FontWeights.Normal);
            cutModeLabel.Cursor = System.Windows.Input.Cursors.Hand;
            cutModeLabel.MouseLeftButtonUp += (sender, args) =>
            {
                if (_legacyCutMode != null)
                {
                    _legacyCutMode.Focus();
                    _legacyCutMode.IsDropDownOpen = true;
                }
            };
            cutModeRow.Children.Add(cutModeLabel);
            _legacyCutMode = new ComboBox { MinHeight = ControlMinHeight, Foreground = _primary };
            _legacyCutMode.ToolTip = "Chế độ liệt kê mảnh cắt chỉ áp dụng cho bảng mới. Bảng CAD đã tạo không tự cập nhật.";
            _legacyCutMode.Items.Add("Tổng hợp");
            _legacyCutMode.Items.Add("Chi tiết (chậm)");
            _legacyCutMode.SelectionChanged += (sender, args) =>
            {
                if (_loadingLegacyControls || _legacyCutMode.SelectedIndex < 0) return;
                var profile = ActiveLegacyProfile();
                if (profile == null) return;
                profile.CutListMode = _legacyCutMode.SelectedIndex == 1 ? "D" : "S";
                // Choosing Summary/Detail should also turn on the cut list.
                if (!profile.CutListEnabled)
                    profile.CutListEnabled = true;
                RefreshSelectionState(profile);
            };
            Grid.SetColumn(_legacyCutMode, 1);
            cutModeRow.Children.Add(_legacyCutMode);
            table.Children.Add(cutModeRow);
            wrapped.Children.Add(Card(table));
            _legacyValidation = Text("", 10, Brush("#F87171"), FontWeights.SemiBold);
            _legacyValidation.Name="hceSettingsValidation";_legacyValidation.Margin=new Thickness(3,0,3,4);
            _legacyValidation.SetResourceReference(TextBlock.ForegroundProperty,"HceErrorText");
            // An empty validation message must not occupy a row; real errors stay visible.
            var validationStyle=new Style(typeof(TextBlock));
            var emptyValidation=new Trigger{Property=TextBlock.TextProperty,Value=""};
            emptyValidation.Setters.Add(new Setter(UIElement.VisibilityProperty,System.Windows.Visibility.Collapsed));
            validationStyle.Triggers.Add(emptyValidation);_legacyValidation.Style=validationStyle;
            // Validation is a real status, not a repeated permanent configuration card.
            wrapped.Children.Add(_legacyValidation);
            var root = Section("02  Cài đặt tính tấm", "#22C55E");
            root.Children.Add(wrapped);
            return root;
        }

        private UIElement Choice(string key, string label, string[] names, string[] values)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Text(label, BodyTextSize, _muted, FontWeights.Normal));
            var selector = new ComboBox
            {
                MinHeight = ControlMinHeight, Foreground = _primary, Tag = values
            };
            foreach (var name in names) selector.Items.Add(name);
            selector.SelectionChanged += (sender, args) =>
            {
                if (_loadingLegacyControls || selector.SelectedIndex < 0) return;
                var profile = ActiveLegacyProfile();
                if (profile == null) return;
                var value = values[selector.SelectedIndex];
                switch (key)
                {
                    case "Family": profile.Family = value == "600" ? 600 : 610; break;
                    case "Module": profile.Module = value; break;
                    case "Priority": profile.Priority = value; break;
                    case "Direction": profile.Direction = value; break;
                    case "Grid": profile.GridMode = value; break;
                }
                // Keep the user's open ComboBox and focused row intact:
                // reloading every CAD TableStyle during SelectionChanged closes
                // the WPF popup and can discard its newly selected item.
                RefreshSelectionState(profile);
                MarkResultsOutdated();
                if (key == "Module")
                    CadApplication.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                        "\nHNL Tool - HCE UI chọn Loại tấm: mode=" + value +
                        " (bảng CAD đã tạo không tự cập nhật; cần tính lại).");
            };
            _legacySelectors[key] = selector;
            if (key == "Priority")
            {
                // This choice applies only to mixed stock. Keep its per-DWG
                // value for the next mixed selection but never show it for
                // short-only or long-only modes.
                _legacyPriorityRow = row;
                row.Visibility = System.Windows.Visibility.Collapsed;
            }
            Grid.SetColumn(selector, 1);
            row.Children.Add(selector);
            return row;
        }

        private static HceLegacyProfile? ActiveLegacyProfile()
        {
            var doc = CadApplication.DocumentManager.MdiActiveDocument;
            return doc == null ? null : HceLegacyProfiles.For(doc.Database);
        }

        private void SaveLegacySnap(bool enabled)
        {
            if (_loadingLegacyControls) return;
            var profile = ActiveLegacyProfile();
            if (profile == null) return;
            profile.SnapEnabled = enabled;
            RefreshSelectionState(profile);
        }

        // Accept either comma or dot decimal entry in AutoCAD's Vietnamese/
        // international Windows locale. This does not change numeric limits,
        // quantity calculations or the user's saved units (always millimeters).
        private static bool TryParseUiMm(string text, out double value)
        {
            return double.TryParse(text.Trim().Replace(',', '.'),
                       NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
                   !double.IsInfinity(value) && !double.IsNaN(value);
        }

        // Read the ACTUAL WPF dropdown selection at click-time. The prior
        // implementation committed only numeric TextBoxes: an AutoCAD activation
        // could reload an older per-DWG mode before the queued HCECALC began.
        private bool TryReadLegacyChoice(string key, out string value)
        {
            value = string.Empty;
            if (!_legacySelectors.TryGetValue(key, out var selector) ||
                !(selector.Tag is string[] choices) ||
                selector.SelectedIndex < 0 || selector.SelectedIndex >= choices.Length)
                return false;
            value = choices[selector.SelectedIndex];
            return true;
        }

        private bool CommitPendingCalculationSettings(Document document)
        {
            var active = CadApplication.DocumentManager.MdiActiveDocument;
            if (active == null || active.Database.UnmanagedObject != document.Database.UnmanagedObject)
            {
                if (_legacyValidation != null)
                    SetValidation("HNL Tool: DWG đã đổi; chọn lại trước khi tính.");
                return false;
            }
            var profile = HceLegacyProfiles.For(document.Database);
            if (profile == null || _loadingLegacyControls ||
                _legacyTableHeight == null || _legacyLabelHeight == null)
                return false;
            if (!TryReadLegacyChoice("Family", out var familyChoice) ||
                !TryReadLegacyChoice("Module", out var moduleChoice) ||
                !TryReadLegacyChoice("Priority", out var priorityChoice) ||
                !TryReadLegacyChoice("Direction", out var directionChoice) ||
                !TryReadLegacyChoice("Grid", out var gridChoice) ||
                !int.TryParse(familyChoice, NumberStyles.Integer, CultureInfo.InvariantCulture, out var family) ||
                (moduleChoice != "S" && moduleChoice != "D" && moduleChoice != "M"))
            {
                if (_legacyValidation != null)
                    SetValidation("HNL Tool: Chọn đầy đủ Hệ trần / Loại tấm / Chế độ lưới trước khi tính.");
                return false;
            }
            if (!TryParseUiMm(_legacyTableHeight.Text, out var tableHeight) ||
                tableHeight < 0 || tableHeight > 10000)
            {
                if (_legacyValidation != null)
                    SetValidation("HNL Tool: Cao chữ bảng phải từ 0 đến 10000 mm.");
                _legacyTableHeight.Focus();
                return false;
            }
            if (!TryParseUiMm(_legacyLabelHeight.Text, out var labelHeight) ||
                labelHeight <= 0 || labelHeight > 10000)
            {
                if (_legacyValidation != null)
                    SetValidation("HNL Tool: Cao mã ô phải lớn hơn 0 và không quá 10000 mm.");
                _legacyLabelHeight.Focus();
                return false;
            }
            var candidate = profile.Clone();
            candidate.Family = family;
            candidate.Module = moduleChoice;
            candidate.Priority = priorityChoice;
            candidate.Direction = directionChoice;
            candidate.GridMode = gridChoice;
            candidate.SnapEnabled = _legacySnap?.IsChecked == true;
            if (candidate.SnapEnabled)
            {
                if (_legacyTolerance == null ||
                    !TryParseUiMm(_legacyTolerance.Text, out var tolerance) ||
                    tolerance < 0 || tolerance > 10)
                {
                    if (_legacyValidation != null)
                        SetValidation("HNL Tool: Dung sai phải từ 0 đến 10 mm.");
                    _legacyTolerance?.Focus();
                    return false;
                }
                candidate.Tolerance = tolerance;
            }
            candidate.TableTextHeight = tableHeight;
            candidate.LabelTextHeight = labelHeight;
            if (_legacyTableStyle != null && _legacyTableStyle.SelectedIndex >= 0)
                candidate.TableTextStyle = _legacyTableStyle.SelectedIndex == 0
                    ? string.Empty : _legacyTableStyle.SelectedItem?.ToString() ?? string.Empty;
            if (_legacyCadTableStyle != null && _legacyCadTableStyle.SelectedIndex >= 0)
                candidate.CadTableStyle = _legacyCadTableStyle.SelectedIndex == 0
                    ? string.Empty : _legacyCadTableStyle.SelectedItem?.ToString() ?? string.Empty;
            candidate.LabelLayer=SelectedName(_legacyLabelLayer);
            candidate.TableLayer=SelectedName(_legacyTableLayer);
            try { candidate.ToOptions(); }
            catch (System.Exception ex)
            {
                if (_legacyValidation != null)
                    SetValidation("HNL Tool: Cấu hình tấm không hợp lệ: " + ex.Message);
                return false;
            }

            // Commit the visible selection and numeric settings together before
            // SendStringToExecute queues a command in AutoCAD's document context.
            profile.Family = candidate.Family;
            profile.Module = candidate.Module;
            profile.Priority = candidate.Priority;
            profile.Direction = candidate.Direction;
            profile.GridMode = candidate.GridMode;
            profile.SnapEnabled = candidate.SnapEnabled;
            profile.Tolerance = candidate.Tolerance;
            profile.TableTextHeight = candidate.TableTextHeight;
            profile.LabelTextHeight = candidate.LabelTextHeight;
            profile.TableTextStyle = candidate.TableTextStyle;
            profile.CadTableStyle = candidate.CadTableStyle;
            profile.LabelLayer=candidate.LabelLayer;
            profile.TableLayer=candidate.TableLayer;
            if (_legacyValidation != null) SetValidation(string.Empty);
            RefreshSelectionState(profile);
            HceLegacyProfiles.Queue(document.Database, candidate);
            document.Editor.WriteMessage(
                "\nHNL Tool - HCE Palette chốt lựa chọn: mode=" + profile.Module +
                " priority=" + profile.Priority + " family=" + profile.Family +
                " grid=" + profile.GridMode +
                " tableTextHeightMm=" + profile.TableTextHeight.ToString("0.###", CultureInfo.InvariantCulture) +
                " db=" + document.Database.UnmanagedObject +
                "; " + profile.Summary());
            return true;
        }

        private void SaveLegacyTolerance()
        {
            if (_loadingLegacyControls || _legacyTolerance == null) return;
            var profile = ActiveLegacyProfile();
            if (profile == null) return;
            if (TryParseUiMm(_legacyTolerance.Text, out var value) &&
                value >= 0 && value <= 10)
            {
                profile.Tolerance = value;
                if (_legacyValidation != null) SetValidation("");
                // A numeric blur must not rebuild all ComboBoxes and reset S/D/M.
                if (_legacyTolerance != null)
                    _legacyTolerance.Text = value.ToString("0.###", CultureInfo.CurrentCulture);
                RefreshSelectionState(profile);
            }
            else
            {
                if (_legacyValidation != null)
                    SetValidation("HNL Tool: Dung sai phải từ 0 đến 10 mm.");
            }
        }

        private void SaveLegacyTableHeight()
        {
            if (_loadingLegacyControls || _legacyTableHeight == null) return;
            var profile = ActiveLegacyProfile();
            if (profile == null) return;
            if (TryParseUiMm(_legacyTableHeight.Text, out var value) &&
                value >= 0 && value <= 10000)
            {
                var changed = Math.Abs(profile.TableTextHeight - value) > 1e-9;
                profile.TableTextHeight = value;
                if (_legacyValidation != null) SetValidation(string.Empty);
                UpdateNextCalculationHint(profile);
                if (changed) MarkResultsOutdated();
            }
            else if (_legacyValidation != null)
                SetValidation("HNL Tool: Cao chữ bảng phải từ 0 đến 10000 mm.");
        }

        private void SaveLegacyCutList(bool enabled)
        {
            if (_loadingLegacyControls) return;
            var profile = ActiveLegacyProfile();
            if (profile == null) return;
            profile.CutListEnabled = enabled;
            RefreshSelectionState(profile);
        }

        private void SaveLegacyLabelHeight()
        {
            if (_loadingLegacyControls || _legacyLabelHeight == null) return;
            var profile = ActiveLegacyProfile();
            if (profile == null) return;
            if (TryParseUiMm(_legacyLabelHeight.Text, out var height) &&
                height > 0 && height <= 10000)
            {
                profile.LabelTextHeight = height;
                if (_legacyValidation != null) SetValidation(string.Empty);
            }
            else if (_legacyValidation != null)
                SetValidation("HNL Tool: Cao mã ô phải lớn hơn 0 và không quá 10000 mm.");
        }

        private ComboBox AddLayerChoice(StackPanel host,string label,string id,bool forLabel)
        {
            var row=new Grid{Margin=new Thickness(0,0,0,RowSpacing)};
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(138)});
            row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            row.Children.Add(Text(label,BodyTextSize,_muted,FontWeights.Normal));
            var selector=new ComboBox{MinHeight=ControlMinHeight,Foreground=_primary,Name=id};
            selector.ToolTip="Theo Layer hiện hành nếu không chọn. Chỉ áp dụng cho đối tượng mới; Layer cũ không đổi.";
            selector.SelectionChanged+=(o,e)=>{
                if(_loadingLegacyControls||selector.SelectedIndex<0)return;
                var profile=ActiveLegacyProfile();if(profile==null)return;
                var name=SelectedName(selector);
                if(forLabel)profile.LabelLayer=name;else profile.TableLayer=name;
                RefreshSelectionState(profile);MarkResultsOutdated();
            };
            Grid.SetColumn(selector,1);row.Children.Add(selector);host.Children.Add(row);return selector;
        }

        private static string SelectedName(ComboBox? selector)
            => selector==null||selector.SelectedIndex<=0?string.Empty:selector.SelectedItem?.ToString()??string.Empty;

        private void RefreshOutputLayers(HceLegacyProfile profile)
        {
            var names=new System.Collections.Generic.List<string>();
            var doc=CadApplication.DocumentManager.MdiActiveDocument;
            if(doc!=null)try{
                using(var tr=doc.Database.TransactionManager.StartTransaction()){
                    var layers=(LayerTable)tr.GetObject(doc.Database.LayerTableId,OpenMode.ForRead);
                    foreach(ObjectId id in layers){var layer=(LayerTableRecord)tr.GetObject(id,OpenMode.ForRead);if(!layer.IsDependent)names.Add(layer.Name);}
                }
                names.Sort(StringComparer.OrdinalIgnoreCase);
            }catch(System.Exception){}
            FillLayer(_legacyLabelLayer,profile.LabelLayer,names);FillLayer(_legacyTableLayer,profile.TableLayer,names);
        }
        private static void FillLayer(ComboBox? selector,string selected,System.Collections.Generic.List<string> names)
        {
            if(selector==null)return;
            selector.Items.Clear();selector.Items.Add("Theo Layer hiện hành");
            foreach(var n in names)selector.Items.Add(n);
            int index=0;
            for(int i=1;i<selector.Items.Count;i++)if(string.Equals(selector.Items[i]?.ToString(),selected,StringComparison.OrdinalIgnoreCase)){index=i;break;}
            if(index==0&&!string.IsNullOrWhiteSpace(selected)){selector.Items.Add(selected);index=selector.Items.Count-1;}
            selector.SelectedIndex=index;
        }

        private void RefreshCadTableStyles(HceLegacyProfile profile)
        {
            if (_legacyCadTableStyle == null) return;
            _legacyCadTableStyle.Items.Clear();
            _legacyCadTableStyle.Items.Add("(Theo CTABLESTYLE hiện hành)");
            var doc = CadApplication.DocumentManager.MdiActiveDocument;
            if (doc != null)
            {
                try
                {
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var styles = (DBDictionary)tr.GetObject(
                            doc.Database.TableStyleDictionaryId, OpenMode.ForRead);
                        var names = new System.Collections.Generic.List<string>();
                        foreach (DBDictionaryEntry entry in styles) names.Add(entry.Key);
                        names.Sort(StringComparer.OrdinalIgnoreCase);
                        foreach (var name in names) _legacyCadTableStyle.Items.Add(name);
                    }
                }
                catch (System.Exception)
                {
                    // UI refresh never mutates the DWG; creation validates missing styles.
                }
            }
            var selected = 0;
            for (var i = 1; i < _legacyCadTableStyle.Items.Count; i++)
                if (string.Equals(_legacyCadTableStyle.Items[i]?.ToString(),
                    profile.CadTableStyle, StringComparison.OrdinalIgnoreCase))
                { selected = i; break; }
            // Preserve a style that was later removed; InsertTable reports it explicitly.
            if (selected == 0 && !string.IsNullOrEmpty(profile.CadTableStyle))
            {
                _legacyCadTableStyle.Items.Add(profile.CadTableStyle);
                selected = _legacyCadTableStyle.Items.Count - 1;
            }
            _legacyCadTableStyle.SelectedIndex = selected;
        }

        private void RefreshTableStyles(HceLegacyProfile profile)
        {
            if (_legacyTableStyle == null) return;
            _legacyTableStyle.Items.Clear();
            _legacyTableStyle.Items.Add("(Theo bảng hiện tại)");
            var doc = CadApplication.DocumentManager.MdiActiveDocument;
            if (doc != null)
            {
                try
                {
                    using (var tr = doc.Database.TransactionManager.StartTransaction())
                    {
                        var styles = (TextStyleTable)tr.GetObject(doc.Database.TextStyleTableId, OpenMode.ForRead);
                        foreach (ObjectId id in styles)
                        {
                            var style = (TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                            if (style.Name != null) _legacyTableStyle.Items.Add(style.Name);
                        }
                    }
                }
                catch (System.Exception)
                {
                    // Selection stays read-only: do not change a DWG because of GUI refresh.
                }
            }
            var selected = 0;
            for (var i = 1; i < _legacyTableStyle.Items.Count; i++)
                if (string.Equals(_legacyTableStyle.Items[i]?.ToString(), profile.TableTextStyle,
                    StringComparison.OrdinalIgnoreCase)) { selected = i; break; }
            // Preserve old choice in per-DWG memory even if its CAD style was deleted:
            // InsertTable will reject missing styles instead of silently picking another.
            if (selected == 0 && !string.IsNullOrEmpty(profile.TableTextStyle))
            {
                _legacyTableStyle.Items.Add(profile.TableTextStyle);
                selected = _legacyTableStyle.Items.Count - 1;
            }
            _legacyTableStyle.SelectedIndex = selected;
        }

        // Lightweight UI state only. Never clear or repopulate a ComboBox
        // while its SelectionChanged event is running, and never overwrite a
        // partially typed numeric value on an unrelated option change.
        // Changes never retrofit CAD objects that have already been created.
        // Do not discard a pending change during computation: after finishing
        // the status must be stale, never 100% for another selected mode.
        private void MarkResultsOutdated()
        {
            if (_loadingLegacyControls) return;
            if (HcePaletteService.IsCalculating)
            {
                _changedWhileCalculating = true;
                return;
            }
            UpdateWorkProgress(0, "Đã đổi cấu hình - cần chọn Hatch và tính lại (bảng CAD cũ giữ nguyên)", false);
        }

        private static string ModeText(HceLegacyProfile profile)
        {
            return profile.Module == "S" ? "Tấm ngắn (S)" :
                profile.Module == "D" ? "Tấm dài (D)" :
                "Kết hợp (M/" + profile.Priority + ")";
        }

        private void UpdateNextCalculationHint(HceLegacyProfile profile)
        {
            if (_nextCalculationButton == null) return;
            var typedHeight = _legacyTableHeight?.Text;
            _nextCalculationButton.ToolTip = TranslateUi("Chọn Hatch, tính và đặt bảng CAD mới. Esc để hủy. " +
                "Kết quả trên dòng lệnh AutoCAD; chưa hỗ trợ xem trước hình học. " +
                "Đổi loại tấm không tự cập nhật bảng CAD cũ. Hatch chưa rõ lưới hoặc đơn vị cần xác nhận.\n" +
                "Cấu hình lần tính tiếp theo: " + ModeText(profile) +
                " | Cao chữ bảng=" +
                (string.IsNullOrWhiteSpace(typedHeight)
                    ? profile.TableTextHeight.ToString("0.###", CultureInfo.InvariantCulture)
                    : typedHeight.Trim()) + " mm | Liệt kê: " +
                (profile.CutListEnabled ? (profile.CutListMode == "D" ? "Chi tiết (chậm)" : "Tổng hợp") : "Không liệt kê"));
        }

        // Compare the displayed options with the precise settings used to
        // create this table. This is independent of the shared per-DWG profile:
        // that profile can change while the calculation runs.
        private bool DisplayMatchesSnapshot(HceLegacyProfile settings, IntPtr nativeDatabase)
        {
            var currentDocument = CadApplication.DocumentManager.MdiActiveDocument;
            if (currentDocument == null ||
                currentDocument.Database.UnmanagedObject != nativeDatabase ||
                !TryReadLegacyChoice("Family", out var family) ||
                !TryReadLegacyChoice("Module", out var module) ||
                !TryReadLegacyChoice("Priority", out var priority) ||
                !TryReadLegacyChoice("Direction", out var direction) ||
                !TryReadLegacyChoice("Grid", out var grid) ||
                !TryParseUiMm(_legacyTableHeight?.Text ?? "", out var tableHeight) ||
                !TryParseUiMm(_legacyLabelHeight?.Text ?? "", out var labelHeight))
                return false;
            return family == settings.Family.ToString(CultureInfo.InvariantCulture) &&
                module == settings.Module && priority == settings.Priority &&
                direction == settings.Direction && grid == settings.GridMode &&
                Math.Abs(tableHeight - settings.TableTextHeight) < 1e-9 &&
                Math.Abs(labelHeight - settings.LabelTextHeight) < 1e-9 &&
                (_legacySnap?.IsChecked == true) == settings.SnapEnabled &&
                string.Equals(SelectedName(_legacyTableStyle),settings.TableTextStyle,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(SelectedName(_legacyCadTableStyle),settings.CadTableStyle,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(SelectedName(_legacyLabelLayer),settings.LabelLayer,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(SelectedName(_legacyTableLayer),settings.TableLayer,StringComparison.OrdinalIgnoreCase);
        }

        internal void BeginWork(HceLegacyProfile settings, IntPtr nativeDatabase)
        {
            _calculationSnapshot = settings.Clone();
            _calculationNativeDb = nativeDatabase;
            _changedWhileCalculating = !DisplayMatchesSnapshot(settings, nativeDatabase);
            // Do not let WPF show a different mode/height for a command that
            // already consumed its immutable profile snapshot.
            if (_legacySettingsEditor != null) _legacySettingsEditor.IsEnabled = false;
        }

        internal void EndWork(bool complete)
        {
            if (_legacySettingsEditor != null) _legacySettingsEditor.IsEnabled = true;
            var settings = _calculationSnapshot;
            var db = _calculationNativeDb;
            _calculationSnapshot = null;
            _calculationNativeDb = IntPtr.Zero;
            if (!complete)
            {
                UpdateWorkProgress(0, "Đã dừng hoặc hủy thao tác.", false);
                return;
            }
            if (settings == null)
            {
                UpdateWorkProgress(0, "Đã đổi cấu hình - không xác minh được lượt tính; kiểm tra log HCECALC", false);
                return;
            }
            _lastCompletedSnapshot = settings.Clone();
            _lastCompletedNativeDb = db;
            var changed = _changedWhileCalculating || !DisplayMatchesSnapshot(settings, db);
            var stamp = ModeText(settings) +
                " | chữ " + settings.TableTextHeight.ToString("0.###", CultureInfo.InvariantCulture) + " mm";
            if (changed)
                UpdateWorkProgress(0, "Đã đổi cấu hình - bảng vừa tạo theo " + stamp + "; cần tính lại", false);
            else
                UpdateWorkProgress(100, "Hoàn tất bảng " + stamp + " (không tự cập nhật bảng cũ)", false);
        }

        private void RefreshSelectionState(HceLegacyProfile profile)
        {
            // Do not display "Tấm ngắn làm chính" in D-only mode (or the
            // inverse). The remembered priority has no meaning until M.
            if (_legacyPriorityRow != null)
                _legacyPriorityRow.Visibility = profile.Module == "M"
                    ? System.Windows.Visibility.Visible
                    : System.Windows.Visibility.Collapsed;
            if (_legacySelectors.TryGetValue("Priority", out var priority))
            {
                priority.IsEnabled = profile.Module == "M";
                priority.ToolTip = TranslateUi("Chỉ dùng khi Loại tấm là Kết hợp.");
                ToolTipService.SetShowOnDisabled(priority, true);
            }
            if (_legacySelectors.TryGetValue("Direction", out var direction))
            {
                direction.IsEnabled = profile.Module != "S";
                direction.ToolTip = TranslateUi("Chỉ dùng với Tấm dài hoặc Kết hợp.");
                ToolTipService.SetShowOnDisabled(direction, true);
            }
            if (_legacyTolerance != null)
            {
                _legacyTolerance.IsEnabled = profile.SnapEnabled;
                _legacyTolerance.ToolTip = TranslateUi(profile.SnapEnabled
                    ? "Nhập dung sai lưới từ 0 đến 10 mm."
                    : "Bật Sai số lưới để nhập dung sai.");
                ToolTipService.SetShowOnDisabled(_legacyTolerance, true);
            }
            if (_legacyCutList != null &&
                _legacyCutList.IsChecked != profile.CutListEnabled)
            {
                // Prevent a programmatic checkbox synchronization from
                // raising another user-originated configuration event.
                var wasLoading = _loadingLegacyControls;
                _loadingLegacyControls = true;
                try { _legacyCutList.IsChecked = profile.CutListEnabled; }
                finally { _loadingLegacyControls = wasLoading; }
            }
            if (_legacyCutMode != null) _legacyCutMode.IsEnabled = true;
            UpdateNextCalculationHint(profile);

        }

        internal void ForgetDatabase(IntPtr key)
        {
            if (_lastLegacyDatabaseKey == key) _lastLegacyDatabaseKey = IntPtr.Zero;
        }

        internal void RefreshLegacyControls(bool onlyOnDocumentChange = false)
        {
            var doc = CadApplication.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            // DocumentActivated can fire while a WPF ComboBox is open; do not
            // reapply a stale selection for the same DWG while the user edits.
            if (onlyOnDocumentChange && _lastLegacyDatabaseKey == doc.Database.UnmanagedObject) return;
            var profile = HceLegacyProfiles.For(doc.Database);
            _loadingLegacyControls = true;
            try
            {
                SetChoice("Family", profile.Family.ToString(CultureInfo.InvariantCulture));
                SetChoice("Module", profile.Module);
                SetChoice("Priority", profile.Priority);
                SetChoice("Direction", profile.Direction);
                SetChoice("Grid", profile.GridMode);
                if (_legacySnap != null) _legacySnap.IsChecked = profile.SnapEnabled;
                if (_legacyTolerance != null)
                {
                    _legacyTolerance.Text = profile.Tolerance.ToString("0.###", CultureInfo.CurrentCulture);
                    _legacyTolerance.IsEnabled = profile.SnapEnabled;
                }
                RefreshOutputLayers(profile);
                RefreshCadTableStyles(profile);
                RefreshTableStyles(profile);
                if (_legacyTableHeight != null)
                    _legacyTableHeight.Text = profile.TableTextHeight.ToString("0.###", CultureInfo.CurrentCulture);
                if (_legacyLabelHeight != null)
                    _legacyLabelHeight.Text = profile.LabelTextHeight.ToString("0.###", CultureInfo.CurrentCulture);
                if (_legacyCutList != null) _legacyCutList.IsChecked = profile.CutListEnabled;
                if (_legacyCutMode != null)
                    _legacyCutMode.SelectedIndex = profile.CutListMode == "D" ? 1 : 0;
                RefreshSelectionState(profile);
                if (_legacyValidation != null) SetValidation("");
                _lastLegacyDatabaseKey = doc.Database.UnmanagedObject;
            }
            finally { _loadingLegacyControls = false; }
            if (_lastCompletedSnapshot != null &&
                !HcePaletteService.IsCalculating &&
                !DisplayMatchesSnapshot(_lastCompletedSnapshot, _lastCompletedNativeDb))
                MarkResultsOutdated();
        }

        private void SetChoice(string key, string value)
        {
            if (!_legacySelectors.TryGetValue(key, out var combo)) return;
            var values = (string[])combo.Tag;
            var found = Array.IndexOf(values, value);
            if (found >= 0) combo.SelectedIndex = found;
        }

        private UIElement BuildAuditTab()
        {
            var content = new StackPanel { Margin = new Thickness(0, 6, 0, 8) };
            var audit = Section("Ki\u1ec3m tra Hatch", "#2497FF");
            audit.Children.Add(Text("Xem pattern, scale, v\u00f2ng bi\u00ean v\u00e0 l\u00fd do t\u1eeb ch\u1ed1i. " +
                "Kh\u00f4ng ghi th\u00eam \u0111\u1ed1i t\u01b0\u1ee3ng.",
                11, _muted, FontWeights.Normal));
            audit.Children.Add(CommandButton("Ki\u1ec3m tra Hatch \u0111\u00e3 ch\u1ecdn", "HCEQA", false));
            content.Children.Add(Card(audit));

            var golden = Section("Ki\u1ec3m tra Golden", "#22C55E");
            golden.Children.Add(Text("Qu\u00e9t Hatch c\u1ee7a kh\u00f4ng gian hi\u1ec7n h\u00e0nh v\u00e0 " +
                "in k\u1ebft qu\u1ea3 theo handle; kh\u00f4ng t\u1ea1o b\u1ea3ng.",
                11, _muted, FontWeights.Normal));
            golden.Children.Add(CommandButton("Qu\u00e9t Golden (read-only)", "HCEGOLDEN", false));
            golden.Children.Add(Text("Ki\u1ec3m th\u1eed tr\u00ean b\u1ea3n sao DWG/DXF tr\u01b0\u1edbc khi \u0111\u01b0a v\u00e0o thi c\u00f4ng.",
                10, _muted, FontWeights.Normal));
            content.Children.Add(Card(golden));
            // The active HCE panel already contains the Calculate button.
            // Do not revive the obsolete DTC alias in auxiliary views.

            return Scroll(content);
        }

        private ScrollViewer Scroll(UIElement content)
        {
            return new ScrollViewer
            {
                Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false
            };
        }

        private StackPanel Section(string title, string accent)
        {
            var panel = new StackPanel();
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, RowSpacing) };
            var indicator=new WpfBorder
            {
                Background = Brush(accent), Width = 4, Height = 18,
                CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 8, 0)
            };
            indicator.SetResourceReference(WpfBorder.BackgroundProperty,"AccentStrong");row.Children.Add(indicator);
            row.Children.Add(Text(title, BodyTextSize, _primary, FontWeights.SemiBold));
            panel.Children.Add(row);
            return panel;
        }

        private WpfBorder OutputSettingsCard(string title,string id,StackPanel content)
        {
            var expander=new Expander{
                Name=id,Header=Text(title,BodyTextSize,_primary,FontWeights.SemiBold),
                Style=(Style)Resources["HceOutputExpanderStyle"],IsExpanded=false,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Content=content};
            System.Windows.Automation.AutomationProperties.SetName(expander,title);
            var panel=new StackPanel();panel.Children.Add(expander);return Card(panel);
        }

        private WpfBorder Card(StackPanel content)
        {
            var card=new WpfBorder
            {
                Background = _surface, BorderBrush = _border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6), Padding = new Thickness(10),
                Margin = new Thickness(2, 0, 2, CardSpacing), Child = content
            };
            card.SetResourceReference(WpfBorder.CornerRadiusProperty,"SectionCornerRadius");return card;
        }

        private UIElement Field(string label, string value)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, RowSpacing) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(138) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(Text(label, BodyTextSize, _muted, FontWeights.Normal));
            var valueText = Text(value, 11, _primary, FontWeights.SemiBold);
            valueText.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(valueText, 1);
            row.Children.Add(valueText);
            return row;
        }

        private WpfButton CommandButton(string title, string command, bool emphasized)
        {
            var button = new WpfButton
            {
                Content = title, Tag = "HCEActionButton", MinHeight = emphasized ? 34 : ControlMinHeight,
                FontFamily = new FontFamily("Segoe UI"), FontSize = BodyTextSize,
                FontWeight = emphasized ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = emphasized ? _accent : _accentSoft,
                Foreground = emphasized ? Brushes.White : _primary,
                BorderBrush = emphasized ? _accent : _border,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 0, 0, RowSpacing),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            button.SetResourceReference(Control.BackgroundProperty,emphasized?"PrimaryActionBackground":"InputBackground");
            button.SetResourceReference(Control.ForegroundProperty,emphasized?"PrimaryActionText":"PrimaryText");
            button.SetResourceReference(Control.BorderBrushProperty,emphasized?"AccentBorder":"InputBorder");
            button.SetResourceReference(Control.FontSizeProperty,"HceBodySize");
            button.Click += (sender, args) =>
            {
                var document = CadApplication.DocumentManager.MdiActiveDocument;
                if (document == null) return;
                // SendStringToExecute can otherwise be consumed as input by an
                // active MOVE/SELECT command (observed in user AutoCAD log).
                // Never cancel the user's command or claim calculation started.
                if (command == "HCECALC")
                {
                    if (HcePaletteService.IsCalculating)
                    {
                        document.Editor.WriteMessage("\nHNL Tool - HCE đang tính; không thể chạy lại.");
                        return;
                    }
                    int activeCommands;
                    try
                    {
                        activeCommands = Convert.ToInt32(
                            CadApplication.GetSystemVariable("CMDACTIVE"), CultureInfo.InvariantCulture);
                    }
                    catch (System.Exception)
                    {
                        document.Editor.WriteMessage(
                            "\nHNL Tool - Không xác định được trạng thái lệnh AutoCAD; không gửi HCECALC.");
                        return;
                    }
                    if (activeCommands != 0)
                    {
                        document.Editor.WriteMessage(
                            "\nHNL Tool - AutoCAD còn lệnh đang chạy (CMDACTIVE=" +
                            activeCommands + "). Hãy kết thúc lệnh hoặc nhấn Esc trước khi tính lại.");
                        UpdateWorkProgress(0, "Kết thúc lệnh AutoCAD trước khi tính", false);
                        return;
                    }
                    if (HceLegacyProfiles.IsQueued(document.Database))
                    {
                        document.Editor.WriteMessage(
                            "\nHNL Tool - HCECALC đang chờ; không gửi yêu cầu trùng.");
                        return;
                    }
                    if (!CommitPendingCalculationSettings(document)) return;
                    UpdateWorkProgress(0, "Đang chờ AutoCAD nhận lệnh HCECALC...", false);
                }
                if(command=="HCESTYLE"){
                    try{
                        if(HcePaletteService.IsCalculating||HceLegacyProfiles.IsQueued(document.Database)||Convert.ToInt32(CadApplication.GetSystemVariable("CMDACTIVE"),CultureInfo.InvariantCulture)!=0)
                        {document.Editor.WriteMessage("\nHNL Tool - Kết thúc lệnh hiện tại trước khi tạo tài nguyên HCE.");return;}
                    }catch(System.Exception){document.Editor.WriteMessage("\nHNL Tool - Không xác định trạng thái lệnh; hủy tạo tài nguyên.");return;}
                }
                document.Editor.WriteMessage("\nHNL Tool - Palette executing " + command + ".");
                // Invoke from the normal AutoCAD command stack, never from a WPF
                // Click transaction. This preserves selection and Undo semantics.
                try { document.SendStringToExecute(command + "\n", true, false, false); }
                catch (System.Exception ex)
                {
                    if (command == "HCECALC") HceLegacyProfiles.ClearQueued(document.Database);
                    document.Editor.WriteMessage("\nHNL Tool - Không thể gửi lệnh " +
                        command + ": " + ex.Message);
                }
            };
            return button;
        }

        private static WpfText Text(string value, double size, Brush color, FontWeight weight)
        {
            return new WpfText
            {
                Text = value, FontSize = Math.Max(HintTextSize, size), FontWeight = weight,
                FontFamily = new FontFamily("Segoe UI"), Foreground = color,
                TextWrapping = TextWrapping.Wrap,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                LineHeight = Math.Max(13.0, Math.Max(HintTextSize, size) + 2.0),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static SolidColorBrush Brush(string color)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }
    }

    internal static class HceLegacyProfiles
    {
        static HceLegacyProfiles()
        {
            CadApplication.DocumentManager.DocumentToBeDestroyed += (sender, args) =>
            {
                try
                {
                    var key = args.Document.Database.UnmanagedObject;
                    HceProfileSessionStore.Remove(key);
                    HcePaletteService.ForgetDatabase(key);
                }
                catch (System.Exception) { /* AutoCAD shutdown can dispose objects. */ }
            };
        }
        public static HceLegacyProfile For(Database database) =>
            HceProfileSessionStore.For(database.UnmanagedObject);
        public static void Queue(Database database, HceLegacyProfile settings) =>
            HceProfileSessionStore.Queue(database.UnmanagedObject, settings);
        public static bool IsQueued(Database database) =>
            HceProfileSessionStore.IsQueued(database.UnmanagedObject);
        public static HceLegacyProfile Consume(Database database, out bool fromPalette) =>
            HceProfileSessionStore.Consume(database.UnmanagedObject, out fromPalette);
        public static void ClearQueued(Database database) =>
            HceProfileSessionStore.ClearQueued(database.UnmanagedObject);
    }

}
