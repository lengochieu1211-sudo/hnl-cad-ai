using System.Globalization;

namespace HNL.VXT.Core.Utilities
{
    public static class HcfDecimalFormat
    {
        public static string Normalize(string separator) => separator == "," ? "," : ".";
        public static string Format(double value,string separator,string format="0.##")
            => value.ToString(format,CultureInfo.InvariantCulture).Replace(".",Normalize(separator));
        // Existing formulas retain every operator and digit. A semicolon separates layers.
        // Invalid/unfinished input remains untouched, never interpreted as grouped digits.
        public static string ReformatExpression(string text,string separator,bool layers=false)
        {
            if(string.IsNullOrWhiteSpace(text))return text;
            var parts=layers?text.Split(';'):new[]{text};
            foreach(var part in parts)if(!NumericExpressionEvaluator.TryEvaluate(part,out _))return text;
            return text.Replace(',','.').Replace(".",Normalize(separator));
        }
    }
}
