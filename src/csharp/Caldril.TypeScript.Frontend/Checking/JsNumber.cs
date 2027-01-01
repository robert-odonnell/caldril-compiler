// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/jsnum/jsnum.go,
// string.go and pseudobigint.go: Number.String, FromString, IsNumericLiteralName,
// isStrWhiteSpace, tryParseInt, parseFloatString, trimLeadingZeros, trimTrailingZeros,
// toInt32, toUint32, Remainder, NewPseudoBigInt, ParseValidBigInt,
// ParsePseudoBigInt.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Number is a double; number-to-string uses .NET's shortest
// round-trip digits, laid out by ECMAScript's Number::toString (upstream marshals the
// float through its JSON encoder, which applies the same rule).

using System.Globalization;
using System.Numerics;
using System.Text;

namespace Caldril.TypeScript.Frontend.Checking;

internal static class JsNumber
{
    private const double MaxSafeInteger = 9007199254740991;

    public static string ToString(double n)
    {
        if (double.IsNaN(n))
            return "NaN";
        if (double.IsInfinity(n))
            return n < 0 ? "-Infinity" : "Infinity";
        if (n == 0)
            return "0";
        if (-MaxSafeInteger <= n && n <= MaxSafeInteger && Math.Floor(n) == n)
            return ((long)n).ToString(CultureInfo.InvariantCulture);
        var negative = n < 0;
        // Shortest round-trip digits.
        var (digits, exponent) = Decompose(Math.Abs(n).ToString("R", CultureInfo.InvariantCulture));
        var k = digits.Length;
        var nPos = exponent; // position of the decimal point relative to the digits
        var sb = new StringBuilder();
        if (negative)
            sb.Append('-');
        if (k <= nPos && nPos <= 21)
        {
            sb.Append(digits).Append('0', nPos - k);
        }
        else if (0 < nPos && nPos <= 21)
        {
            sb.Append(digits, 0, nPos).Append('.').Append(digits, nPos, k - nPos);
        }
        else if (-6 < nPos && nPos <= 0)
        {
            sb.Append("0.").Append('0', -nPos).Append(digits);
        }
        else
        {
            sb.Append(digits[0]);
            if (k > 1)
                sb.Append('.').Append(digits, 1, k - 1);
            var e = nPos - 1;
            sb.Append('e').Append(e >= 0 ? '+' : '-').Append(Math.Abs(e).ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    // Splits a .NET number string ("123.45", "1.2345E-07") into significant digits without
    // leading or trailing zeros and the position of the decimal point.
    private static (string Digits, int Exponent) Decompose(string s)
    {
        var exp = 0;
        var e = s.IndexOfAny(['E', 'e']);
        if (e >= 0)
        {
            exp = int.Parse(s.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            s = s[..e];
        }
        var dot = s.IndexOf('.', StringComparison.Ordinal);
        var intPart = dot >= 0 ? s[..dot] : s;
        var fracPart = dot >= 0 ? s[(dot + 1)..] : "";
        var all = intPart + fracPart;
        var point = intPart.Length + exp;
        var lead = 0;
        while (lead < all.Length && all[lead] == '0')
            lead++;
        all = all[lead..];
        point -= lead;
        all = all.TrimEnd('0');
        return (all, point);
    }

    public static double FromString(string s)
    {
        s = TrimWhiteSpace(s);
        switch (s)
        {
            case "":
                return 0;
            case "Infinity":
            case "+Infinity":
                return double.PositiveInfinity;
            case "-Infinity":
                return double.NegativeInfinity;
        }
        foreach (var r in s)
        {
            if (!IsNumberRune(r))
                return double.NaN;
        }
        if (TryParseInt(s, out var n))
            return n;
        var negative = s.StartsWith('-');
        if (negative)
            s = s[1..];
        else if (s.StartsWith('+'))
            s = s[1..];
        if (s.Length == 0 || !(char.IsAsciiDigit(s[0]) || s[0] == '.'))
            return double.NaN;
        var f = ParseFloatString(s);
        if (double.IsNaN(f))
            return double.NaN;
        return Math.CopySign(f, negative ? -1.0 : 1.0);
    }

    private static bool IsNumberRune(char r) =>
        char.IsAsciiDigit(r) || r is >= 'a' and <= 'f' or >= 'A' and <= 'F' || r is '.' or '-' or '+' or 'x' or 'X' or 'o' or 'O' or 'b' or 'B' or 'e' or 'E';

    public static bool IsNumericLiteralName(string name) => ToString(FromString(name)) == name;

    private static bool IsStrWhiteSpace(char r) =>
        r is '\n' or '\r' or '\u2028' or '\u2029' or '\t' or '\v' or '\f' or '\uFEFF' || CharUnicodeInfo.GetUnicodeCategory(r) == UnicodeCategory.SpaceSeparator;

    private static string TrimWhiteSpace(string s)
    {
        var start = 0;
        var end = s.Length;
        while (start < end && IsStrWhiteSpace(s[start]))
            start++;
        while (end > start && IsStrWhiteSpace(s[end - 1]))
            end--;
        return s[start..end];
    }

    private static bool TryParseInt(string s, out double result)
    {
        result = 0;
        var radix = s.Length > 2 && s[0] == '0' ? s[1] switch { 'b' or 'B' => 2, 'o' or 'O' => 8, 'x' or 'X' => 16, _ => 0 } : 0;
        if (radix != 0)
        {
            result = ParseDigits(s.AsSpan(2), radix);
            return true;
        }
        var t = TrimLeadingZeros(s);
        if (t.Length == 0 || !t.All(char.IsAsciiDigit))
            return false;
        result = (double)BigInteger.Parse(t, CultureInfo.InvariantCulture);
        return true;
    }

    private static double ParseDigits(ReadOnlySpan<char> digits, int radix)
    {
        var value = BigInteger.Zero;
        foreach (var digit in digits)
        {
            if (!char.IsAsciiHexDigit(digit) || Convert.ToInt32(digit.ToString(), 16) is var worth && worth >= radix)
                return double.NaN;
            value = value * radix + worth;
        }
        return (double)value;
    }

    private static double ParseFloatString(string s)
    {
        string a, b = "", c = "";
        bool hasDot, hasExp;
        var dot = s.IndexOf('.', StringComparison.Ordinal);
        hasDot = dot >= 0;
        if (hasDot)
        {
            a = s[..dot];
            var rest = s[(dot + 1)..];
            var e = rest.IndexOfAny(['e', 'E']);
            hasExp = e >= 0;
            b = hasExp ? rest[..e] : rest;
            c = hasExp ? rest[(e + 1)..] : "";
        }
        else
        {
            var e = s.IndexOfAny(['e', 'E']);
            hasExp = e >= 0;
            a = hasExp ? s[..e] : s;
            c = hasExp ? s[(e + 1)..] : "";
        }
        var sb = new StringBuilder();
        if (a.Length == 0)
        {
            if (hasDot && b.Length == 0)
                return double.NaN;
            if (hasExp && c.Length == 0)
                return double.NaN;
            sb.Append('0');
        }
        else
        {
            a = TrimLeadingZeros(a);
            if (!a.All(char.IsAsciiDigit))
                return double.NaN;
            sb.Append(a);
        }
        if (hasDot)
        {
            sb.Append('.');
            if (b.Length == 0)
            {
                sb.Append('0');
            }
            else
            {
                b = TrimTrailingZeros(b);
                if (!b.All(char.IsAsciiDigit))
                    return double.NaN;
                sb.Append(b);
            }
        }
        if (hasExp)
        {
            sb.Append('e');
            var negative = c.StartsWith('-');
            if (negative)
            {
                sb.Append('-');
                c = c[1..];
            }
            else if (c.StartsWith('+'))
            {
                c = c[1..];
            }
            c = TrimLeadingZeros(c);
            if (c.Length == 0 || !c.All(char.IsAsciiDigit))
                return double.NaN;
            sb.Append(c);
        }
        return double.TryParse(sb.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : double.NaN;
    }

    private static string TrimLeadingZeros(string s)
    {
        if (s.StartsWith('0'))
        {
            s = s.TrimStart('0');
            if (s.Length == 0)
                return "0";
        }
        return s;
    }

    private static string TrimTrailingZeros(string s)
    {
        if (s.EndsWith('0'))
        {
            s = s.TrimEnd('0');
            if (s.Length == 0)
                return "0";
        }
        return s;
    }

    public static int ToInt32(double x)
    {
        if (x >= int.MinValue && x <= int.MaxValue && Math.Truncate(x) == x)
            return (int)x;
        if (double.IsNaN(x) || double.IsInfinity(x))
            return 0;
        x = Math.Truncate(x);
        x %= 4294967296.0;
        return unchecked((int)(long)x);
    }

    public static uint ToUint32(double x) => unchecked((uint)ToInt32(x));

    public static double Remainder(double n, double d)
    {
        if (double.IsNaN(n) || double.IsNaN(d))
            return double.NaN;
        if (double.IsInfinity(n))
            return double.NaN;
        if (double.IsInfinity(d))
            return n;
        if (d == 0)
            return double.NaN;
        if (n == 0)
            return n;
        return n % d;
    }

    public static PseudoBigInt NewPseudoBigInt(string value, bool negative)
    {
        value = value.TrimStart('0');
        return new PseudoBigInt(negative && value.Length != 0, value);
    }

    // ParseValidBigInt over a literal's text, with the sign given separately (the `-` of a
    // prefix unary expression).
    public static PseudoBigInt ParsePseudoBigInt(string text, bool negative)
    {
        if (text.StartsWith('-'))
        {
            text = text[1..];
            negative = !negative;
        }
        return NewPseudoBigInt(ParsePseudoBigIntString(text), negative);
    }

    private static string ParsePseudoBigIntString(string s)
    {
        if (s.EndsWith('n'))
            s = s[..^1];
        if (s.Contains('_', StringComparison.Ordinal))
            s = s.Replace("_", "", StringComparison.Ordinal);
        var b1 = s.Length > 1 ? s[1] : '\0';
        if (b1 is not ('b' or 'B' or 'o' or 'O' or 'x' or 'X'))
        {
            s = s.TrimStart('0');
            return s.Length == 0 ? "0" : s;
        }
        var radix = b1 switch { 'b' or 'B' => 2, 'o' or 'O' => 8, _ => 16 };
        var value = BigInteger.Zero;
        foreach (var ch in s.AsSpan(2))
            value = value * radix + Convert.ToInt32(ch.ToString(), 16);
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
