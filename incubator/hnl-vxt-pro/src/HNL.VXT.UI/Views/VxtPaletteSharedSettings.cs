using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using HNL.VXT.UI.Appearance;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HNL.VXT.UI.Views
{
    public partial class VxtPaletteView
    {
        public static readonly DependencyProperty IsSettingsOpenProperty =
            DependencyProperty.Register(nameof(IsSettingsOpen), typeof(bool), typeof(VxtPaletteView),
                new PropertyMetadata(false));

        public static readonly DependencyProperty IsSettingsClosedProperty =
            DependencyProperty.Register(nameof(IsSettingsClosed), typeof(bool), typeof(VxtPaletteView),
                new PropertyMetadata(true));

        public bool IsSettingsOpen => (bool)GetValue(IsSettingsOpenProperty);
        public bool IsSettingsClosed => (bool)GetValue(IsSettingsClosedProperty);
        private IInputElement _focusBeforeSettings;
        private Button _settingsCloseButton;

        private void PaletteScrollBar_Loaded(object sender, RoutedEventArgs e)
            => VxtPaletteMaterials.RefreshScrollBar(sender as ScrollBar);

        internal void InitializeSharedSettings()
        {
            PreviewKeyDown += SharedSettingsPreviewKeyDown;
            Unloaded += (sender, args) => CloseSharedSettings(false);
            ViewModel.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(ViewModel.SelectedCeilingTabIndex))
                    CloseSharedSettings(false);
            };
        }

        internal void AttachSharedSettings(FrameworkElement settings, Button closeButton)
        {
            // A single persistent settings page; not inserted into either ceiling workflow.
            SharedSettingsHost.Content = settings;
            _settingsCloseButton = closeButton;
        }

        private void SharedSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            if (IsSettingsOpen) CloseSharedSettings(true);
            else OpenSharedSettings();
        }

        internal void OpenSharedSettings()
        {
            if (IsSettingsOpen || SharedSettingsHost.Content == null) return;
            _focusBeforeSettings = Keyboard.FocusedElement;
            SetValue(IsSettingsOpenProperty, true);
            SetValue(IsSettingsClosedProperty, false);
            SharedSettingsOverlay.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(new Action(() => _settingsCloseButton?.Focus()),
                DispatcherPriority.Input);
        }

        internal void CloseSharedSettings(bool restoreFocus = true)
        {
            if (!IsSettingsOpen) return;
            foreach (var combo in EnumerateVisualCombos(SharedSettingsHost))
                if (combo.IsDropDownOpen) combo.IsDropDownOpen = false;
            SharedSettingsOverlay.Visibility = Visibility.Collapsed;
            SetValue(IsSettingsOpenProperty, false);
            SetValue(IsSettingsClosedProperty, true);
            var previous = _focusBeforeSettings;
            _focusBeforeSettings = null;
            if (restoreFocus && previous is UIElement element && element.IsVisible && element.IsEnabled)
                Dispatcher.BeginInvoke(new Action(() => Keyboard.Focus(previous)), DispatcherPriority.Input);
        }

        private void SharedSettingsPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!IsSettingsOpen || e.Key != Key.Escape) return;
            // First Escape closes the combo popup. A second Escape closes shared settings.
            foreach (var combo in EnumerateVisualCombos(SharedSettingsHost))
                if (combo.IsDropDownOpen) return;
            e.Handled = true;
            CloseSharedSettings(true);
        }

        private static IEnumerable<ComboBox> EnumerateVisualCombos(DependencyObject node)
        {
            if (!(node is Visual)) yield break;
            if (node is ComboBox combo) yield return combo;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                foreach (var child in EnumerateVisualCombos(VisualTreeHelper.GetChild(node, i))) yield return child;
        }
    }
}
