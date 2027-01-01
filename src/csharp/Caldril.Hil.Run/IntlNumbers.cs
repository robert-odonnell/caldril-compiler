namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Read decimal inputs before rounding. Converting a string or a BigInt to
    // double first can lose digits even when the result needs no rounding.
    private readonly record struct DecimalInput(BigInteger Coefficient, int Exponent, bool Negative, string? Special)
    {
        internal int Magnitude => Coefficient.IsZero ? 0 : Coefficient.ToString(InvariantCulture).Length - 1 + Exponent;
    }

    private DecimalInput DecimalValue(object? value)
    {
        var input = Primitive(value, "number");
        string text = input is BigInteger big ? big.ToString(InvariantCulture) :
            input is string s ? s.Trim(Spaces) : Num(input).ToString("R", InvariantCulture);
        if (text.Length == 0) return new(0, 0, false, null);
        if (input is string)
        {
            if (Radix(text) != 10 && Integer(text) is { } integer)
            {
                // The overflow threshold is halfway from the last finite
                // double to 2^1024. A BigInteger cast can truncate below it.
                if (integer >= (BigInteger.One << 1024) - (BigInteger.One << 970))
                    return new(0, 0, false, "infinity");
                return new(integer, 0, false, null);
            }
            double approximation = Num(input);
            if (double.IsInfinity(approximation)) return new(0, 0, approximation < 0, "infinity");
            if (approximation == 0) return new(0, 0, double.IsNegative(approximation), null);
        }
        bool negative = text[0] == '-';
        string digits = text[0] is '-' or '+' ? text[1..] : text;
        int exp = 0, marker = digits.IndexOfAny(['e', 'E']);
        if (marker != -1 && int.TryParse(digits.AsSpan(marker + 1), NumberStyles.AllowLeadingSign, InvariantCulture, out exp))
            digits = digits[..marker];
        int dot = digits.IndexOf('.');
        if (dot >= 0)
        {
            exp = Math.Clamp(exp, -10000, 10000) - (digits.Length - dot - 1);
            digits = digits.Remove(dot, 1);
        }
        if (digits.Length != 0 && digits.All(char.IsAsciiDigit))
        {
            Tick(digits.Length * 4L);
            var coefficient = BigInteger.Parse(digits, InvariantCulture);
            if (coefficient.IsZero || exp < -10000) return new(0, 0, negative, null);
            if (exp > 10000) return new(0, 0, negative, "infinity");
            return new(coefficient, exp, negative, null);
        }
        var number = Num(input);
        if (double.IsFinite(number)) return DecimalValue(number);
        return new(0, 0, number < 0, double.IsNaN(number) ? "nan" : "infinity");
    }

    private static (string Whole, string Fraction) DecimalDigits(IntlState state, DecimalInput number)
    {
        int magnitude = number.Magnitude;
        int fractionPlace = -state.Number("maximumFractionDigits", 3);
        int significantPlace = magnitude - state.Number("maximumSignificantDigits", 21) + 1;
        bool significant = state.Settings.ContainsKey("maximumSignificantDigits") && (state.Text("roundingPriority") switch
        {
            "morePrecision" => significantPlace <= fractionPlace,
            "lessPrecision" => significantPlace > fractionPlace,
            _ => true
        });
        int place = significant ? significantPlace : fractionPlace;
        int scale = Math.Max(-number.Exponent, -place);
        var n = number.Coefficient * BigInteger.Pow(10, scale + number.Exponent);
        var step = state.Number("roundingIncrement", 1) * BigInteger.Pow(10, scale + place);
        var rounded = BigInteger.Abs(RoundNs(number.Negative ? -n : n, step, state.Text("roundingMode", "halfExpand")));
        var digits = rounded.ToString(InvariantCulture);
        if (scale < 0) { digits += new string('0', -scale); scale = 0; }
        digits = digits.PadLeft(scale + 1, '0');
        var whole = digits[..(digits.Length - scale)];
        var fraction = digits[(digits.Length - scale)..].TrimEnd('0');
        int min = state.Number("minimumFractionDigits");
        if (significant)
        {
            int order = rounded.IsZero ? 0 : rounded.ToString(InvariantCulture).Length - scale - 1;
            min = Math.Max(0, state.Number("minimumSignificantDigits", 1) - order - 1);
        }
        if (fraction.Length != 0 || state.Text("trailingZeroDisplay") != "stripIfInteger") fraction = fraction.PadRight(min, '0');
        return (whole.PadLeft(state.Number("minimumIntegerDigits", 1), '0'), fraction);
    }

    private static string LocalDigits(IntlState state, string text)
    {
        int zero = ZeroDigits.GetValueOrDefault(state.Text("numberingSystem"), '0');
        return zero == '0' ? text : string.Concat(text.Select(c => char.IsAsciiDigit(c)
            ? char.ConvertFromUtf32(zero + c - '0') : c.ToString()));
    }

    private List<Piece> NumberPieces(IntlState state, object? input)
    {
        var n = DecimalValue(input);
        var info = state.Culture.NumberFormat;
        string style = state.Text("style"), sign = state.Text("signDisplay", "auto");
        if (style == "percent") n = n with { Exponent = n.Exponent + 2 };
        string notation = state.Text("notation");
        int exponent = notation switch
        {
            "scientific" => n.Magnitude,
            "engineering" => (int)Math.Floor(n.Magnitude / 3d) * 3,
            "compact" => Math.Clamp(n.Magnitude / 3, 0, 4) * 3,
            _ => 0
        };
        var (whole, fraction) = DecimalDigits(state, n with { Exponent = n.Exponent - exponent });
        bool zero = n.Special != "infinity" && whole.All(c => c == '0') && fraction.All(c => c == '0');
        bool minus = n.Negative && sign != "never" && (!zero || sign is "auto" or "always");
        bool accounting = minus && state.Text("currencySign") == "accounting";
        List<Piece> result = [];
        if (accounting) result.Add(new("literal", "("));
        else if (minus) result.Add(new("minusSign", info.NegativeSign));
        else if (sign == "always" || sign == "exceptZero" && !zero) result.Add(new("plusSign", info.PositiveSign));
        string currency = state.Text("currency");
        bool suffix = info.CurrencyPositivePattern is 1 or 3 || state.Text("currencyDisplay") == "name";
        string symbol = state.Text("currencyDisplay") switch
        {
            "code" => currency,
            "name" => Regions().FirstOrDefault(r => r.ISOCurrencySymbol == currency)?.CurrencyEnglishName ?? currency,
            _ => CurrencyInfo(currency)?.NumberFormat.CurrencySymbol ?? currency
        };
        if (style == "currency" && !suffix)
        {
            result.Add(new("currency", symbol));
            if (info.CurrencyPositivePattern == 2 || char.IsLetter(symbol[^1])) result.Add(new("literal", " "));
        }
        if (n.Special != null) result.Add(new(n.Special, n.Special == "nan" ? info.NaNSymbol : info.PositiveInfinitySymbol));
        else
        {
            int index = whole.Length;
            var sizes = info.NumberGroupSizes;
            int group = 0;
            Stack<string> groups = [];
            bool grouping = !state.Settings.TryGetValue("useGrouping", out var use) || use is not false;
            while (grouping && sizes.Length > 0 && sizes[group] > 0 && index > sizes[group] &&
                (state.Text("useGrouping") != "min2" || whole.Length > sizes[0] + 1))
            {
                groups.Push(whole[(index - sizes[group])..index]);
                index -= sizes[group];
                if (group < sizes.Length - 1) group++;
            }
            result.Add(new("integer", LocalDigits(state, whole[..index])));
            foreach (var section in groups)
            {
                result.Add(new("group", info.NumberGroupSeparator));
                result.Add(new("integer", LocalDigits(state, section)));
            }
            if (fraction.Length > 0)
            {
                result.Add(new("decimal", info.NumberDecimalSeparator));
                result.Add(new("fraction", LocalDigits(state, fraction)));
            }
            if (notation is "scientific" or "engineering")
            {
                result.Add(new("exponentSeparator", "E"));
                if (exponent < 0) result.Add(new("exponentMinusSign", info.NegativeSign));
                result.Add(new("exponentInteger", LocalDigits(state, Math.Abs(exponent).ToString(InvariantCulture))));
            }
            if (notation == "compact" && exponent > 0) result.Add(new("compact", "KMBT"[exponent / 3 - 1].ToString()));
        }
        if (style == "currency" && suffix)
        {
            if (info.CurrencyPositivePattern == 3 || char.IsLetter(symbol[0])) result.Add(new("literal", " "));
            result.Add(new("currency", symbol));
        }
        if (style == "percent")
        {
            if (info.PercentPositivePattern == 0) result.Add(new("literal", " "));
            result.Add(new("percentSign", info.PercentSymbol));
        }
        if (style == "unit")
        {
            if (state.Text("unitDisplay") != "narrow") result.Add(new("literal", " "));
            string unit = state.Text("unit");
            result.Add(new("unit", UnitName(state, unit, state.Text("unitDisplay"), whole == "1" && fraction.Length == 0)));
        }
        if (accounting) result.Add(new("literal", ")"));
        return result;
    }
}
