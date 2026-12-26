from pathlib import Path
import re
import xml.etree.ElementTree as ET
root=Path(__file__).resolve().parents[1]/'src'
ui=root/'HNL.VXT.UI'
acad=root/'HNL.VXT.AutoCAD'
view=(ui/'Views/VxtPaletteView.xaml').read_text(encoding='utf-8-sig')
loc=(ui/'Infrastructure/VxtLanguage.cs').read_text(encoding='utf-8-sig')
visual=(ui/'Views/VxtPaletteLanguage.cs').read_text(encoding='utf-8-sig')
ET.fromstring(view)
enhancer=(ui/'Views/VxtPaletteEnhancer.cs').read_text(encoding='utf-8-sig')
assert 'x:Name="SharedSettingsButton"' in view and 'Kind="Gear"' in view
assert 'LanguageVi_Click' not in view and 'LanguageEn_Click' not in view
assert '"Ngôn ngữ", new[] { "Vi", "En" }' in enhancer
assert 'view.ChangePaletteLanguage(v == "En")' in enhancer
assert 'Width="40"' in view and 'IsItemsHost="True"' in view and 'StopHcfButton_Click' in view
# All fixed Vietnamese labels and tooltips represented in source dictionary; no global string replacement on DWG.
catalog={a.casefold() for a in re.findall(r'\{ "([^"]+)", "[^"]+" \}',loc)}
for key,value in re.findall(r'(Text|Content|Header|ToolTip|AutomationProperties.Name)="([^"{}]+)"',view):
    if re.search('[À-ỹĐđ]',value):
        assert value.casefold() in catalog, (key,value)
assert 'File.WriteAllText(PreferenceFile, english ? "En" : "Vi")' in loc
assert 'MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No' in loc
for f,branch in [('VxtPaletteViewModel.cs','false'),('LayInCeilingViewModel.cs','true')]:
    text=(ui/'ViewModels'/f).read_text(encoding='utf-8-sig')
    method=text.split('private void ResetDefaults()',1)[1]
    assert method.index('if (!VxtLanguage.ConfirmReset('+branch+')) return;') < method.index('_settings = new ')
assert 'ConfirmAppearanceReset()) return;' in (ui/'Views/VxtPaletteEnhancer.cs').read_text(encoding='utf-8-sig')
assert 'combo.SetCurrentValue(ItemsControl.ItemTemplateProperty, next)' in visual
assert 'var next = dim ? LocaleDimOptionTemplate : LocaleOptionTemplate;' in visual
assert 'LocaleLanguageOptionTemplate = CreateLocaleTextTemplate(true, language: true)' in visual
assert 'return text == "Vi" ? "Tiếng Việt" : text == "En" ? "English" : text ?? "";' in visual
assert 'Equals(combo.Tag,"Ngôn ngữ")' in visual
assert 'EnsureLocaleOptionTemplate(combo);' in (ui/'Views/VxtPaletteView.Beta.cs').read_text(encoding='utf-8-sig')
assert 'SelectedItem =' not in visual and 'ItemsSource =' not in visual
assert 'combo.IsEditable' in visual and 'LocaleOptionPaths' in visual
assert 'Clear();' in (acad/'VxtPaletteService.cs').read_text(encoding='utf-8-sig')
stop=(acad/'VxtPaletteService.cs').read_text(encoding='utf-8-sig').split('internal static void StopInCommandContext()',1)[1].split('private static void ScheduleUiPolish',1)[0]
for s in ('PausePreviews();','VxtTransientPreview.Instance.Clear();','LayInCadRuntime.ClearPreview();','TrackedDrawableCount > 0','LayInCadRuntime.ActiveDrawableCount > 0','_active = false;','doc.Editor.Regen();','doc.Editor.UpdateScreen();'):
    assert s in stop, s
assert stop.index('TrackedDrawableCount > 0') < stop.index('_active = false;') < stop.index('doc.Editor.Regen();')
assert 'Erase(' not in stop
print('PASS language source coverage, display-only option values, reset guards and modal STOP repaint. Native WPF/CAD acceptance remains required.')
