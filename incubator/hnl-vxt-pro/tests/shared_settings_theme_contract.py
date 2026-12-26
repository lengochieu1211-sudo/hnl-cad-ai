from pathlib import Path
import re
import math
root=Path(__file__).resolve().parents[1]/'src'/'HNL.VXT.UI'
read=lambda p:(root/p).read_text(encoding='utf-8-sig')
x=read('Views/VxtPaletteView.xaml');e=read('Views/VxtPaletteEnhancer.cs');p=read('Appearance/VxtUiPreferences.cs');m=read('Appearance/VxtPaletteMaterials.cs');s=read('Views/VxtPaletteSharedSettings.cs');l=read('Views/VxtPaletteLanguage.cs')
assert 'AppearanceKinds = { "Cổ điển", "Liquid Glass", "Liquid Glass Premium", "Titanium Graphite", "Frosted Light" }' in p
for name in ('Liquid Glass','Liquid Glass Premium','Titanium Graphite','Frosted Light'):
    assert f'case "{name}":' in m
assert 'value.AppearanceKind = ReadChoice' in p and 'key.SetValue(nameof(AppearanceKind)' in p
assert 'AccentColor = "Xanh HNL"' in p and 'ThemeMode = kind == "Frosted Light" ? "Sáng"' in p
assert 'SharedSettingsOverlay" Grid.Row="1"' in x and 'Margin="0,0,40,0" Visibility="Collapsed"' in x
assert x.count('IsEnabled="{Binding IsSettingsClosed') == 2
assert 'AttachSharedSettings(outer, close)' in e and 'stack.Children.Insert(insert, border)' not in e.split('private static void AddAppearancePanel',1)[1].split('private static Grid CreatePreferenceRow',1)[0]
assert 'state.RefreshingPreferences' in e and 'VxtPaletteTypography.ReapplyPreferences(view)' in e
assert 'RestoreCanonicalPaletteLabels();' in e and 'RefreshLanguageAfterAppearance();' in e
assert 'VxtPaletteMaterials.Apply(view, state.Preferences.AppearanceKind, dark, accent.Strong);' in e
assert 'VxtPaletteMaterials.RefreshScrollBars(view);' in e
assert 'SharedSettingsHost.Content = settings' in s and 'SetValue(IsSettingsClosedProperty, false);' in s
assert 'SharedSettingsOverlay.Visibility = Visibility.Collapsed;' in s
assert 'SelectedCeilingTabIndex =' not in s and 'ScrollTo' not in s and 'Snapshot(' not in s and 'RequestPreview' not in s
assert 'UseLayoutRounding="True" SnapsToDevicePixels="True"' in x
assert 'ViewModel.Snapshot' not in e and 'RequestPreview(' not in e
assert 'if (material == null)' in m and 'PrimaryActionBackground' in m
classic=m.split('if (material == null)',1)[1].split('view.Resources["AppBackground"]',1)[0]
assert 'Contrast(readable,background)<4.5' in classic and 'view.Resources["AccentStrong"]=accentBrush;' in classic and 'return;' in classic
assert 'Contrast(foreground, light) >= 4.5' in m and 'Contrast(foreground, shade) >= 4.5' in m
# Contrast for body text against each of the four material gradient endpoints.
def lum(h):
    channels=[int(h[i:i+2],16)/255 for i in (1,3,5)]
    linear=[c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4 for c in channels]
    return sum(a*b for a,b in zip(linear,(.2126,.7152,.0722)))
def contrast(a,b):
    a,b=sorted((lum(a),lum(b)))
    return (b+.05)/(a+.05)
materials=re.findall(r'new Material\((.*?)\)',m,re.S)
assert len(materials)==8, len(materials)
for i,raw in enumerate(materials):
    colors=re.findall(r'"(#[0-9A-F]{6})"',raw)
    dark=i%2==0
    primary='#F1F5F9' if dark else '#172033'
    secondary='#AEB8C4' if dark else '#43576B'
    for bg in colors[:6]:
        assert contrast(primary,bg)>=4.5,(i,primary,bg,contrast(primary,bg))
        # secondary is at least WCAG AA for ordinary labels; on light cards the
        # palette uses a slightly darker secondary when needed.
        assert contrast(secondary,bg)>=4.5,(i,secondary,bg)
print('PASS 5 skin presets, common settings overlay, safe preference switching, fixed navigation and vector materials.')
