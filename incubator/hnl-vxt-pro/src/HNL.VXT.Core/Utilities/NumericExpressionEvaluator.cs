using System;
using System.Globalization;

namespace HNL.VXT.Core.Utilities
{
    /// <summary>
    /// Small, deterministic arithmetic parser for VXT numeric inputs.
    /// Supports +, -, *, /, parentheses, unary signs, decimal comma/dot,
    /// and x/× as multiplication. No scripting/eval is used.
    /// </summary>
    public static class NumericExpressionEvaluator
    {
        // Bound pasted input and nesting before the recursive parser reaches the CLR stack.
        private const int MaximumInputLength = 4096;
        private const int MaximumNesting = 128;

        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        // A rounded display string is not a fresh edit of the stored exact value.
        public static bool IsUnchangedDisplay(string text, string displayed)
            => displayed != null && string.Equals(text, displayed, StringComparison.Ordinal);
        public static bool TryEvaluate(string text, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaximumInputLength) return false;

            try
            {
                var parser = new Parser(Normalize(text));
                value = parser.Parse();
                return IsFinite(value);
            }
            catch
            {
                value = 0.0;
                return false;
            }
        }

        public static bool IsPlainNumber(string text, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaximumInputLength) return false;
            var normalized = text.Trim().Replace(',', '.');
            if (double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && IsFinite(value)) return true;
            value = 0.0;
            return false;
        }

        private static string Normalize(string text)
        {
            return text
                .Trim()
                .Replace(',', '.')
                .Replace('×', '*')
                .Replace('x', '*')
                .Replace('X', '*')
                .Replace(':', '/');
        }

        private sealed class Parser
        {
            private readonly string _text;
            private int _index;
            private int _depth;

            public Parser(string text) => _text = text;

            public double Parse()
            {
                SkipWhiteSpace();
                if (Peek('=')) _index++;
                var result = ParseExpression();
                SkipWhiteSpace();
                if (_index != _text.Length)
                    throw new FormatException("Unexpected character.");
                return result;
            }

            private double ParseExpression()
            {
                var value = ParseTerm();
                while (true)
                {
                    SkipWhiteSpace();
                    if (Match('+')) value += ParseTerm();
                    else if (Match('-')) value -= ParseTerm();
                    else return value;
                }
            }

            private double ParseTerm()
            {
                var value = ParseFactor();
                while (true)
                {
                    SkipWhiteSpace();
                    if (Match('*')) value *= ParseFactor();
                    else if (Match('/'))
                    {
                        var divisor = ParseFactor();
                        if (Math.Abs(divisor) < 1e-15)
                            throw new DivideByZeroException();
                        value /= divisor;
                    }
                    else return value;
                }
            }

            private double ParseFactor()
            {
                if (++_depth > MaximumNesting)
                    throw new FormatException("Expression nesting exceeds limit.");
                try
                {
                    SkipWhiteSpace();
                    if (Match('+')) return ParseFactor();
                    if (Match('-')) return -ParseFactor();

                    if (Match('('))
                    {
                        var value = ParseExpression();
                        SkipWhiteSpace();
                        if (!Match(')')) throw new FormatException("Missing closing parenthesis.");
                        return value;
                    }

                    return ParseNumber();
                }
                finally { _depth--; }
            }

            private double ParseNumber()
            {
                SkipWhiteSpace();
                var start = _index;
                var hasDigit = false;
                var hasDot = false;

                while (_index < _text.Length)
                {
                    var c = _text[_index];
                    if (char.IsDigit(c))
                    {
                        hasDigit = true;
                        _index++;
                        continue;
                    }
                    if (c == '.' && !hasDot)
                    {
                        hasDot = true;
                        _index++;
                        continue;
                    }
                    break;
                }

                if (!hasDigit) throw new FormatException("Number expected.");

                // Scientific notation is useful for engineering data, e.g. 1.2e3.
                if (_index < _text.Length && (_text[_index] == 'e' || _text[_index] == 'E'))
                {
                    var expStart = _index++;
                    if (_index < _text.Length && (_text[_index] == '+' || _text[_index] == '-')) _index++;
                    var expDigits = _index;
                    while (_index < _text.Length && char.IsDigit(_text[_index])) _index++;
                    if (expDigits == _index)
                    {
                        _index = expStart;
                    }
                }

                var token = _text.Substring(start, _index - start);
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    throw new FormatException("Invalid number.");
                return value;
            }

            private bool Match(char c)
            {
                SkipWhiteSpace();
                if (_index >= _text.Length || _text[_index] != c) return false;
                _index++;
                return true;
            }

            private bool Peek(char c)
            {
                SkipWhiteSpace();
                return _index < _text.Length && _text[_index] == c;
            }

            private void SkipWhiteSpace()
            {
                while (_index < _text.Length && char.IsWhiteSpace(_text[_index])) _index++;
            }
        }
    }
}
