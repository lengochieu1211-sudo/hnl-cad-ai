using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using HNL.VXT.UI.Appearance;
using HNL.VXT.UI.Infrastructure;

namespace HNL.VXT.UI.Views
{
    public partial class VxtPaletteView
    {
        private sealed class OriginalLabel
        {
            public string Text;
            public string Tip;
            public string AutomationName;
            public DataTemplate ContentTemplate;
            public DataTemplate HeaderTemplate;
            public bool ContentApplied;
            public bool HeaderApplied;
        }

        private bool _languagePolishReady;
        private readonly ConditionalWeakTable<DependencyObject, OriginalLabel> _languageOriginals =
            new ConditionalWeakTable<DependencyObject, OriginalLabel>();

        // Only fixed semantic options and reserved DIM actions are translated. Never translate
        // actual resource names, editable input, or SelectedItem.
        private static readonly HashSet<string> LocaleOptionPaths = new HashSet<string>(StringComparer.Ordinal)
        {
            "Presets", "OptimizationModeOptions", "MainDirectionOptions", "MainLayoutOptions",
            "HangerLayoutOptions", "DimensionPositionOptions", "DirectionOptions", "StartOptions",
            "DimensionOptions", "HorizontalPositionOptions", "VerticalPositionOptions",
            "QuickColorOptions", "LineweightOptions", "WallModes", "Directions", "SheetStarts"
        };

        // Runtime Layer/DIM controls may supply a snapshot array instead of ItemsSource binding.
        // Match exact semantic SelectedItem bindings, never guess by Vietnamese-looking text.
        private static readonly HashSet<string> LocaleSelectedPaths = new HashSet<string>(StringComparer.Ordinal)
        {
            "SelectedMainColor", "SelectedFurringColor", "SelectedHangerColor", "SelectedDimensionColor",
            "SelectedMainLineweight", "SelectedFurringLineweight", "SelectedHangerLineweight", "SelectedDimensionLineweight",
        };

        private static readonly DataTemplate LocaleTextTemplate = CreateLocaleTextTemplate();
        private static readonly DataTemplate LocaleOptionTemplate = CreateLocaleTextTemplate(true);
        private static readonly DataTemplate LocaleDimOptionTemplate = CreateLocaleTextTemplate(true, true);
        private static readonly DataTemplate LocaleLanguageOptionTemplate = CreateLocaleTextTemplate(true, language: true);

        internal static void EnsureLocaleOptionTemplate(ComboBox combo)
        {
            if (combo == null || combo.IsEditable || !string.IsNullOrEmpty(combo.DisplayMemberPath)) return;
            // Language names are autonyms, not translated values. Keep the
            // canonical Vi/En strings in ItemsSource, SelectedItem and storage.
            if (Equals(combo.Tag,"Ngôn ngữ"))
            {
                if (!ReferenceEquals(combo.ItemTemplate,LocaleLanguageOptionTemplate))
                    combo.SetCurrentValue(ItemsControl.ItemTemplateProperty,LocaleLanguageOptionTemplate);
                return;
            }
            var path = BindingOperations.GetBinding(combo, ItemsControl.ItemsSourceProperty)?.Path?.Path;
            var selected = BindingOperations.GetBinding(combo, ComboBox.SelectedItemProperty)?.Path?.Path;
            var items = combo.ItemsSource;
            var preferenceOptions = ReferenceEquals(items, VxtUiPreferences.ThemeModes) ||
                ReferenceEquals(items, VxtUiPreferences.AccentColors) ||
                ReferenceEquals(items, VxtUiPreferences.TextColors) ||
                ReferenceEquals(items, VxtUiPreferences.SpacingModes);
            bool dim = path == "DimStyleOptions";
            if (!dim && !preferenceOptions && !(path != null && LocaleOptionPaths.Contains(path)) &&
                !(selected != null && LocaleSelectedPaths.Contains(selected))) return;
            var next = dim ? LocaleDimOptionTemplate : LocaleOptionTemplate;
            // Idempotent even when earlier legacy theme passes replace ItemTemplate.
            // Install the bilingual display binding in both Vi/En; no source/selection mutation.
            if (!ReferenceEquals(combo.ItemTemplate, next))
                combo.SetCurrentValue(ItemsControl.ItemTemplateProperty, next);
        }

        private static DataTemplate CreateLocaleTextTemplate(bool option = false, bool dim = false, bool language = false)
        {
            var factory = new FrameworkElementFactory(typeof(TextBlock));
            var binding = new MultiBinding { Converter = new LocaleDisplayConverter(), ConverterParameter = language ? "language" : dim ? "dim" : null, Mode = BindingMode.OneWay };
            binding.Bindings.Add(new Binding());
            binding.Bindings.Add(new Binding(nameof(VxtLanguage.IsEnglish)) { Source = VxtLanguage.Instance, Mode = BindingMode.OneWay });
            factory.SetBinding(TextBlock.TextProperty, binding);
            if (option)
            {
                // Resolve the palette brush in both selected item and popup; do not retain old skin colours.
                var style = new Style(typeof(TextBlock));
                style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("PrimaryText")));
                var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
                disabled.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("DisabledText")));
                style.Triggers.Add(disabled);
                factory.SetValue(FrameworkElement.StyleProperty, style);
                factory.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
                // Popup rows wrap to the bounded selector width. The closed
                // selection stays one line (ToggleButton ancestor), with ellipsis
                // and full text tooltip for a long CAD resource name.
                style.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
                foreach (var enabled in new[]{true,false})
                {
                    var selectedText = new DataTrigger {
                        Binding = new Binding("IsEnabled") { RelativeSource = new RelativeSource(
                            RelativeSourceMode.FindAncestor, typeof(System.Windows.Controls.Primitives.ToggleButton), 1) },
                        Value = enabled };
                    selectedText.Setters.Add(new Setter(TextBlock.TextWrappingProperty,TextWrapping.NoWrap));
                    selectedText.Setters.Add(new Setter(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis));
                    style.Triggers.Add(selectedText);
                }
                factory.SetBinding(FrameworkElement.ToolTipProperty,new Binding("Text"){RelativeSource=RelativeSource.Self});
            }
            return new DataTemplate { VisualTree = factory };
        }

        private sealed class LocaleDisplayConverter : IMultiValueConverter
        {
            public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            {
                var text = values.Length > 0 ? values[0] as string : null;
                if (Equals(parameter,"language"))
                    return text == "Vi" ? "Tiếng Việt" : text == "En" ? "English" : text ?? "";
                return VxtLanguage.OptionText(text ?? "", values.Length > 1 && values[1] is bool en && en, Equals(parameter, "dim"));
            }
            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
                => throw new NotSupportedException("Display-only translation");
        }

        internal void ChangePaletteLanguage(bool english)
        {
            VxtLanguage.Instance.Select(english);
            if (_languagePolishReady) ApplyPaletteLanguage();
        }

        internal void InitializePaletteLanguage()
        {
            // Restore the canonical Vietnamese labels before any legacy Loaded layout patch.
            // Reapply translation after those patches have rebuilt their cards.
            Unloaded += (sender, args) => TranslatePaletteTree(false);
            Loaded += (sender, args) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_languagePolishReady) return;
                Dispatcher.BeginInvoke((Action)ApplyPaletteLanguage, DispatcherPriority.ApplicationIdle);
            }), DispatcherPriority.ApplicationIdle);
        }

        public void CompletePaletteLanguage()
        {
            _languagePolishReady = true;
            VxtPaletteEnhancer.RefreshFinalAppearance(this);
            ApplyPaletteLanguage();
        }

        internal void RestoreCanonicalPaletteLabels()
        {
            if (_languagePolishReady) TranslatePaletteTree(false);
        }

        internal void RefreshLanguageAfterAppearance()
        {
            if (_languagePolishReady) ApplyPaletteLanguage();
        }

        private void ApplyPaletteLanguage()
        {
            TranslatePaletteTree(VxtLanguage.Instance.IsEnglish);
            ViewModel?.NotifyLanguageChanged();
        }

        private void TranslatePaletteTree(bool english)
        {
            foreach (var node in LanguageTree(this))
            {
                var original = _languageOriginals.GetValue(node, _ => new OriginalLabel());
                // Ignore generated data/template text, editable fields and user-authored resource names.
                if (node is TextBlock text && text.TemplatedParent == null &&
                    !BindingOperations.IsDataBound(text, TextBlock.TextProperty))
                {
                    var current = text.Text;
                    if (original.Text == null && VxtLanguage.HasTranslation(current))
                        original.Text = current;
                    else if (original.Text != null && !VxtLanguage.Matches(current, original.Text) &&
                        VxtLanguage.HasTranslation(current))
                        original.Text = current;
                    if (original.Text != null)
                    {
                        var next = english ? VxtLanguage.English(original.Text) : original.Text;
                        if (!string.Equals(current, next, StringComparison.Ordinal)) text.SetCurrentValue(TextBlock.TextProperty, next);
                    }
                }

                if (node is FrameworkElement element)
                {
                    // Tooltips can contain a drawing-user-selected value; only exact known literals.
                    if (element.ToolTip is string tip && !BindingOperations.IsDataBound(element, FrameworkElement.ToolTipProperty))
                    {
                        if (original.Tip == null && VxtLanguage.HasTranslation(tip)) original.Tip = tip;
                        if (original.Tip != null) element.SetCurrentValue(FrameworkElement.ToolTipProperty,
                            english ? VxtLanguage.English(original.Tip) : original.Tip);
                    }
                    var accessible = AutomationProperties.GetName(element);
                    if (original.AutomationName == null && VxtLanguage.HasTranslation(accessible)) original.AutomationName = accessible;
                    if (original.AutomationName != null)
                        element.SetCurrentValue(AutomationProperties.NameProperty, english ? VxtLanguage.English(original.AutomationName) : original.AutomationName);
                }

                // Display template keeps Button.Content and command/style triggers canonical.
                if (node is Button || node is CheckBox)
                {
                    var control = (ContentControl)node;
                    if (english && !original.ContentApplied && control.Content is string caption && VxtLanguage.HasTranslation(caption) && control.ContentTemplate == null)
                    {
                        original.ContentTemplate = control.ContentTemplate;
                        control.SetCurrentValue(ContentControl.ContentTemplateProperty, LocaleTextTemplate);
                        original.ContentApplied = true;
                    }
                    else if (!english && original.ContentApplied)
                    {
                        control.SetCurrentValue(ContentControl.ContentTemplateProperty, original.ContentTemplate);
                        original.ContentApplied = false;
                    }
                }
                if (node is Expander expander)
                {
                    if (english && !original.HeaderApplied && expander.Header is string title &&
                        VxtLanguage.HasTranslation(title) && expander.HeaderTemplate == null)
                    {
                        original.HeaderTemplate = expander.HeaderTemplate;
                        expander.SetCurrentValue(HeaderedContentControl.HeaderTemplateProperty, LocaleTextTemplate);
                        original.HeaderApplied = true;
                    }
                    else if (!english && original.HeaderApplied)
                    {
                        expander.SetCurrentValue(HeaderedContentControl.HeaderTemplateProperty, original.HeaderTemplate);
                        original.HeaderApplied = false;
                    }
                }
                if (node is ComboBox combo)
                    EnsureLocaleOptionTemplate(combo);
            }
        }

        private static IEnumerable<DependencyObject> LanguageTree(DependencyObject root)
        {
            var visited = new HashSet<DependencyObject>();
            var pending = new Queue<DependencyObject>();
            pending.Enqueue(root);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                if (current == null || !visited.Add(current)) continue;
                yield return current;
                // Do not walk ComboBox generated list/selection text or user text fields.
                if (current is ComboBox || current is TextBox || current is ComboBoxItem ||
                    current is ListBoxItem || current is ItemsPresenter) continue;
                if (current is FrameworkElement || current is FrameworkContentElement)
                    foreach (var child in LogicalTreeHelper.GetChildren(current).OfType<DependencyObject>()) pending.Enqueue(child);
                if (current is Visual)
                    for (int i = 0; i < VisualTreeHelper.GetChildrenCount(current); i++)
                        pending.Enqueue(VisualTreeHelper.GetChild(current, i));
            }
        }
    }
}
