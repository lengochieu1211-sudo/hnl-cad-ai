using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace HNL.VXT.UI.Views
{
    public partial class VxtPaletteView
    {
        private static ControlTemplate _hnlComboTemplate;
        private DispatcherTimer _scrollHoverRestoreTimer;

        // Inherit a single paint-only state through the palette, not a resource
        // rewrite or tree walk on every scroll event. Real clicks, keyboard focus,
        // selected/disabled state and the existing rounded gradient materials remain.
        public static readonly DependencyProperty SuppressScrollHoverProperty =
            DependencyProperty.RegisterAttached("SuppressScrollHover", typeof(bool),
                typeof(VxtPaletteView), new FrameworkPropertyMetadata(false,
                    FrameworkPropertyMetadataOptions.Inherits));

        public static bool GetSuppressScrollHover(DependencyObject target)
            => (bool)target.GetValue(SuppressScrollHoverProperty);

        public static void SetSuppressScrollHover(DependencyObject target, bool value)
            => target.SetValue(SuppressScrollHoverProperty, value);

        private void HoldScrollHover()
        {
            if (!(TryFindResource("LiquidGlassScrollStable") is bool enabled) || !enabled)
                return;
            if (!GetSuppressScrollHover(this))
                SetSuppressScrollHover(this, true);
            // Restart only the idle timer on subsequent scroll steps; the inherited
            // state has already changed and is not reissued for every wheel notch.
            if (_scrollHoverRestoreTimer == null)
            {
                _scrollHoverRestoreTimer = new DispatcherTimer(DispatcherPriority.Background)
                    { Interval = TimeSpan.FromMilliseconds(180) };
                _scrollHoverRestoreTimer.Tick += (sender, args) => ResetScrollHover();
            }
            _scrollHoverRestoreTimer.Stop();
            _scrollHoverRestoreTimer.Start();
        }

        private void ResetScrollHover()
        {
            _scrollHoverRestoreTimer?.Stop();
            if (GetSuppressScrollHover(this))
                SetSuppressScrollHover(this, false);
        }

        private void OnPalettePreviewMouseWheel(object sender, MouseWheelEventArgs args)
        {
            // Suppress the gradient-to-hover exchange before mouse-wheel layout moves
            // a succession of buttons underneath a stationary pointer. Do not consume input.
            HoldScrollHover();
        }

        private void OnPaletteScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            // Include ScrollBar dragging, keyboard and programmatic scrolling, but not
            // pure extent/viewport changes caused by opening sections or resizing.
            if (args.VerticalChange != 0 || args.HorizontalChange != 0)
                HoldScrollHover();
        }

        protected override void OnInitialized(EventArgs e)
        {
            base.OnInitialized(e);
            Loaded += OnBetaLoaded;
            AddHandler(UIElement.PreviewMouseWheelEvent,
                new MouseWheelEventHandler(OnPalettePreviewMouseWheel), true);
            AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler(OnPaletteScrollChanged), true);
            Unloaded += (sender, args) => ResetScrollHover();
        }

        private void OnBetaLoaded(object sender, RoutedEventArgs e)
        {
            // Run after the enhancer has created dynamic panels and applied the active HNL theme.
            Dispatcher.BeginInvoke(new Action(() => FinalizeBetaUi(this)), DispatcherPriority.ContextIdle);
        }

        // Reapply after all dynamic Layer/DIM and narrow-dock passes finish.
        public static void RefreshAllComboTheme(VxtPaletteView view)
        {
            if (view != null) FinalizeBetaUi(view);
        }

        private static void FinalizeBetaUi(DependencyObject root)
        {
            if (root == null) return;

            var primary = FindBrush(root as FrameworkElement, "PrimaryText", Brushes.Black);
            var secondary = FindBrush(root as FrameworkElement, "SecondaryText", Brushes.Gray);
            var input = FindBrush(root as FrameworkElement, "InputBackground", Brushes.White);
            var border = FindBrush(root as FrameworkElement, "InputBorder", Brushes.Gray);
            var selected = FindBrush(root as FrameworkElement, "AccentSoft", Brushes.LightGray);

            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);

                var text = child as TextBlock;
                if (text != null && !string.IsNullOrWhiteSpace(text.Text) &&
                    (text.Text.StartsWith("Alpha.2:", StringComparison.OrdinalIgnoreCase) ||
                     text.Text.StartsWith("Alpha.5:", StringComparison.OrdinalIgnoreCase)))
                {
                    text.Text = "Beta.1: Preview và Tạo thật dùng chung engine Golden V6.7.4 • Create đã mở để kiểm thử chức năng.";
                }

                var combo = child as ComboBox;
                if (combo != null)
                    FixCombo(combo, primary, secondary, input, border, selected);

                FinalizeBetaUi(child);
            }
        }

        private void ComboBox_Loaded(object sender, RoutedEventArgs e)
        {
            var combo = sender as ComboBox;
            if (combo == null) return;

            var primary = FindBrush(combo, "PrimaryText", Brushes.Black);
            var secondary = FindBrush(combo, "SecondaryText", Brushes.Gray);
            var input = FindBrush(combo, "InputBackground", Brushes.White);
            var border = FindBrush(combo, "InputBorder", Brushes.Gray);
            var selected = FindBrush(combo, "AccentSoft", Brushes.LightGray);

            // Expander content can be materialized after the palette's first Loaded pass.
            // Theme every ComboBox on its own Loaded event so disabled DIM position rows
            // never fall back to the host AutoCAD/Windows white chrome.
            FixCombo(combo, primary, secondary, input, border, selected);
        }

        private static void FixCombo(ComboBox combo, Brush primary, Brush secondary, Brush input, Brush border, Brush selected)
        {
            combo.SetResourceReference(Control.ForegroundProperty, combo.IsEnabled?"PrimaryText":"DisabledText");
            combo.SetResourceReference(Control.BackgroundProperty,"InputBackground");
            combo.SetResourceReference(Control.BorderBrushProperty,"InputBorder");
            // Popup items must use HNL foreground/background even under AutoCAD stock themes.
            var popupItemStyle = combo.TryFindResource("HnlComboItemStyle") as Style;
            if (popupItemStyle != null)
                combo.ItemContainerStyle = popupItemStyle;

            // Override the Windows/AutoCAD system brushes used by the stock ComboBox chrome.
            // This prevents the white rectangle / white disabled text visible in dark AutoCAD themes.
            combo.Resources[SystemColors.WindowBrushKey] = input;
            combo.Resources[SystemColors.ControlBrushKey] = input;
            combo.Resources[SystemColors.ControlTextBrushKey] = primary;
            combo.Resources[SystemColors.ControlLightBrushKey] = input;
            combo.Resources[SystemColors.ControlLightLightBrushKey] = input;
            combo.Resources[SystemColors.ControlDarkBrushKey] = border;
            combo.Resources[SystemColors.ControlDarkDarkBrushKey] = border;
            combo.Resources[SystemColors.WindowFrameBrushKey] = border;
            combo.Resources[SystemColors.MenuBrushKey] = input;
            combo.Resources[SystemColors.MenuTextBrushKey] = primary;
            combo.Resources[SystemColors.GrayTextBrushKey] = secondary;
            combo.Resources[SystemColors.HighlightBrushKey] = selected;
            combo.Resources[SystemColors.HighlightTextBrushKey] = primary;
            combo.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = selected;
            combo.Resources[SystemColors.InactiveSelectionHighlightTextBrushKey] = primary;

            // Non-editable lists are the main VXT selectors. Give them a deterministic HNL template
            // rather than relying on the host AutoCAD/Windows theme (which caused the white controls).
            if (!combo.IsEditable)
                combo.Template = HnlComboTemplate();

            EnsureLocaleOptionTemplate(combo);
            combo.ApplyTemplate();
            ApplyEditableTextBoxColors(combo, primary, input, border);
            if (combo.IsEditable)
                ApplyStockComboChrome(combo, combo.IsEnabled ? primary : secondary, input, border);

            combo.IsEnabledChanged -= ComboIsEnabledChanged;
            combo.IsEnabledChanged += ComboIsEnabledChanged;
        }

        private static void ComboIsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            var combo = sender as ComboBox;
            if (combo == null) return;
            var primary = FindBrush(combo, "PrimaryText", Brushes.Black);
            var secondary = FindBrush(combo, "SecondaryText", Brushes.Gray);
            combo.SetResourceReference(Control.ForegroundProperty,combo.IsEnabled?"PrimaryText":"DisabledText");
            combo.Opacity = 1.0;
            var input = FindBrush(combo, "InputBackground", Brushes.White);
            var border = FindBrush(combo, "InputBorder", Brushes.Gray);
            if (combo.IsEditable)
            {
                combo.ApplyTemplate();
                ApplyStockComboChrome(combo, combo.IsEnabled ? primary : secondary, input, border);
            }
        }

        private static void ApplyStockComboChrome(DependencyObject root, Brush glyph, Brush input, Brush border)
        {
            if (root == null) return;
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                var toggle = child as System.Windows.Controls.Primitives.ToggleButton;
                if (toggle != null)
                {
                    toggle.Background = input;
                    toggle.Foreground = glyph;
                    toggle.BorderBrush = border;
                }

                var path = child as System.Windows.Shapes.Path;
                if (path != null)
                {
                    path.Fill = glyph;
                    path.Stroke = glyph;
                }

                ApplyStockComboChrome(child, glyph, input, border);
            }
        }

        private static ControlTemplate HnlComboTemplate()
        {
            if (_hnlComboTemplate != null) return _hnlComboTemplate;

            const string xaml = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
                 xmlns:local='clr-namespace:HNL.VXT.UI.Views;assembly=HNL.VXT.UI'
                 TargetType='{x:Type ComboBox}'>
  <Grid SnapsToDevicePixels='True' ClipToBounds='True'>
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
                                IsHitTestVisible='False' ClipToBounds='True'
                                Content='{Binding SelectionBoxItem, RelativeSource={RelativeSource AncestorType={x:Type ComboBox}}}'
                                ContentTemplate='{Binding SelectionBoxItemTemplate, RelativeSource={RelativeSource AncestorType={x:Type ComboBox}}}'
                                ContentTemplateSelector='{Binding ItemTemplateSelector, RelativeSource={RelativeSource AncestorType={x:Type ComboBox}}}'/>
              <Border Grid.Column='1' BorderBrush='{DynamicResource InputBorder}' BorderThickness='1,0,0,0'>
                <Path Width='8' Height='5' Stretch='Fill'
                      HorizontalAlignment='Center' VerticalAlignment='Center'
                      Fill='{DynamicResource PrimaryText}' Data='M 0 0 L 8 0 L 4 5 Z'/>
              </Border>
            </Grid>
          </Border>
          <ControlTemplate.Triggers>
            <MultiTrigger>
              <MultiTrigger.Conditions>
                <Condition Property='IsMouseOver' Value='True'/>
                <Condition Property='local:VxtPaletteView.SuppressScrollHover' Value='False'/>
              </MultiTrigger.Conditions>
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
           PlacementTarget='{Binding RelativeSource={RelativeSource TemplatedParent}}'
           IsOpen='{TemplateBinding IsDropDownOpen}'
           AllowsTransparency='True'
           Focusable='False'
           PopupAnimation='Fade'>
      <Border Margin='0,2,0,0'
              Width='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}'
              ClipToBounds='True'
              MaxHeight='{TemplateBinding MaxDropDownHeight}'
              Background='{DynamicResource InputBackground}'
              BorderBrush='{DynamicResource InputBorder}'
              BorderThickness='1'
              CornerRadius='{DynamicResource ControlCornerRadius}'>
        <ScrollViewer Margin='1' SnapsToDevicePixels='True' VerticalScrollBarVisibility='Auto'
                      ScrollViewer.CanContentScroll='False' HorizontalScrollBarVisibility='Disabled'
                      KeyboardNavigation.DirectionalNavigation='Contained'>
          <ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/>
        </ScrollViewer>
      </Border>
    </Popup>
  </Grid>
</ControlTemplate>";

            _hnlComboTemplate = (ControlTemplate)XamlReader.Parse(xaml);
            return _hnlComboTemplate;
        }

        private static void ApplyEditableTextBoxColors(DependencyObject root, Brush foreground, Brush background, Brush border)
        {
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                var box = child as TextBox;
                if (box != null)
                {
                    box.SetResourceReference(Control.ForegroundProperty,box.IsEnabled?"PrimaryText":"DisabledText");
                    box.SetResourceReference(Control.BackgroundProperty,"InputBackground");
                    box.SetResourceReference(Control.BorderBrushProperty,"InputBorder");
                    box.SetResourceReference(TextBox.CaretBrushProperty,"AccentStrong");
                }
                ApplyEditableTextBoxColors(child, foreground, background, border);
            }
        }

        private static Brush FindBrush(FrameworkElement element, string key, Brush fallback)
        {
            if (element != null)
            {
                var value = element.TryFindResource(key) as Brush;
                if (value != null) return value;
            }
            return fallback;
        }
    }
}
