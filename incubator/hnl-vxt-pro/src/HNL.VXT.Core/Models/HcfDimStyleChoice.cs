using System;
using System.Linq;

namespace HNL.VXT.Core.Models
{
    public static class HcfDimStyleChoice
    {
        public const string DimName = "HNL_DIM";
        public const string TextName = "HNL_TEXT";
        public const string Current = "Hiện hành";
        public const string CreatePrefix = "Tạo HNL_DIM từ ";
        public static bool IsCreate(string value) => value != null && value.StartsWith(CreatePrefix, StringComparison.Ordinal);
        public static string BaseName(string value)
        {
            var name = IsCreate(value) ? value.Substring(CreatePrefix.Length) : value;
            return string.Equals(name, Current, StringComparison.Ordinal) ? string.Empty : (name ?? string.Empty);
        }
        public static string[] Options(string[] names)
        {
            var actual = (names ?? Array.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToArray();
            // Explicit creation is offered only when target name is free. Existing HNL_DIM
            // is selected as an ordinary DWG style, never silently replaced.
            var choices = new[] { Current }.Concat(actual);
            if (!actual.Contains(DimName, StringComparer.OrdinalIgnoreCase))
                choices = choices.Concat(new[] { CreatePrefix + Current }).Concat(actual.Select(n => CreatePrefix + n));
            return choices.ToArray();
        }
    }
}
