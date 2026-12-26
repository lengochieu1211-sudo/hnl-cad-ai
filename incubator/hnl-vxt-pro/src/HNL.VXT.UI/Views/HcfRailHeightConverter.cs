using System;
using System.Globalization;
using System.Windows.Data;

namespace HNL.VXT.UI.Views
{
    /// <summary>Keep icons and touch targets full-size; reduce only unused vertical space.
    /// Normal height retains the original 116-DIP tabs. Short rails scroll independently.
    /// The outer rail scroll is a last-resort fallback when even the fixed buttons cannot fit.</summary>
    public sealed class HcfRailHeightConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            var h=value is double d&&!double.IsNaN(d)&&!double.IsInfinity(d)&&d>0?d:506.0;
            // 10 padding + 38 Stop + 44 Settings, with minimum 100-DIP tab viewport.
            var available=Math.Max(104.0,h-92.0);
            return string.Equals(parameter as string,"Viewport",StringComparison.Ordinal)
                ? available : Math.Max(100.0,Math.Min(116.0,Math.Floor(available/3.0)));
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
