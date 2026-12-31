# Standalone PowerShell preview/ComboBox fixture has no compiled HCE adapter.
# Model only its attached paint-state DP contract; the subsequent native WPF
# fixture loads the actual adapter type and verifies real offsets/idle behavior.
Add-Type -AssemblyName WindowsBase
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName System.Xaml
$scrollOwner = @'
using System.Windows;
namespace HNL.CeilingEstimator.AutoCAD {
    public static class HceScrollInteraction {
        public static readonly DependencyProperty SuppressHoverProperty =
            DependencyProperty.RegisterAttached("SuppressHover",typeof(bool),typeof(HceScrollInteraction),
                new FrameworkPropertyMetadata(false,FrameworkPropertyMetadataOptions.Inherits));
        public static bool GetSuppressHover(DependencyObject target) {
            return (bool)target.GetValue(SuppressHoverProperty);
        }
        public static void SetSuppressHover(DependencyObject target,bool value) {
            target.SetValue(SuppressHoverProperty,value);
        }
    }
}
'@
$refs = @(
    [System.Windows.DependencyObject].Assembly.Location,
    [System.Windows.UIElement].Assembly.Location,
    [System.Windows.FrameworkElement].Assembly.Location,
    [System.Xaml.XamlReader].Assembly.Location
) | Select-Object -Unique
$fixtureAssembly = Join-Path $env:RUNNER_TEMP "hce-scroll-parser-$PID.dll"
Add-Type -TypeDefinition $scrollOwner -ReferencedAssemblies $refs -OutputAssembly $fixtureAssembly
$null = [Reflection.Assembly]::LoadFrom($fixtureAssembly)
function Read-HceScrollAwareXaml([string]$xaml) {
    $assemblyName = [HNL.CeilingEstimator.AutoCAD.HceScrollInteraction].Assembly.GetName().Name
    $namespace = "xmlns:hce='clr-namespace:HNL.CeilingEstimator.AutoCAD;assembly=$assemblyName'"
    $baseNamespace = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'"
    return [System.Windows.Markup.XamlReader]::Parse($xaml.Replace($baseNamespace,"$baseNamespace $namespace"))
}
