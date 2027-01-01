namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void DurationSettings(IntlState state, Obj? opts)
    {
        var s = state.Settings;
        string style = Choice(opts, "style", "short", "long", "short", "narrow", "digital");
        s["style"] = style;
        bool numeric = false, fraction = false;
        for (int i = 0; i < 10; i++)
        {
            string key = TimeUnits[i] + "s";
            bool digit = numeric || style == "digital" && i >= 4;
            var fallback = digit ? "numeric" : style == "digital" ? "short" : style;
            string[] choices = i < 4 ? ["long", "short", "narrow"] : i < 7 ?
                ["long", "short", "narrow", "numeric", "2-digit"] : ["long", "short", "narrow", "numeric"];
            var given = Option(opts, key);
            string chosen = given == U ? fallback : Str(given);
            if (!choices.Contains(chosen)) throw Range("Invalid duration unit style");
            var show = Choice(opts, key + "Display", i > 6 && chosen == "numeric" || given == U && !(digit && i < 7) ? "auto" : "always", "auto", "always");
            if (i > 6 && chosen == "numeric" && show == "always") throw Range("Cannot display fractional unit separately");
            if (numeric && chosen is not ("numeric" or "2-digit")) throw Range("Expected a numeric unit");
            if (numeric && i is 5 or 6) chosen = "2-digit";
            numeric = chosen is "numeric" or "2-digit";
            if (fraction && !numeric) throw Range("Expected a fractional unit");
            fraction = i > 6 && numeric;
            s[key] = chosen;
            s[key + "Display"] = show;
        }
        var digits = Option(opts, "fractionalDigits");
        if (digits != U) s["fractionalDigits"] = (double)Bounded(digits, 0, 9, 0);
    }

    private List<Piece> DurationPieces(IntlState state, object? input)
    {
        if (input is not (Obj or string)) throw Fail("Expected duration fields");
        return DurationParts(state, ToDuration(input).Parts!);
    }

    private static string UnitName(IntlState state, string unit, string style, bool singular)
    {
        if (state.Tag.Language != "en") return unit;
        if (style == "long") return singular ? unit : unit + "s";
        bool narrow = style == "narrow";
        return unit switch
        {
            "year" => narrow ? "y" : singular ? "yr" : "yrs",
            "month" => narrow ? "m" : singular ? "mo" : "mos",
            "week" => narrow ? "w" : singular ? "wk" : "wks",
            "day" => narrow ? "d" : singular ? "day" : "days",
            "hour" => narrow ? "h" : "hr", "minute" => narrow ? "m" : "min", "second" => narrow ? "s" : "sec",
            "millisecond" => "ms", "microsecond" => "μs", "nanosecond" => "ns",
            _ => unit
        };
    }

    private List<Piece> DurationParts(IntlState state, BigInteger[] p)
    {
        bool negative = p[LeadingUnit(p)].Sign < 0;
        List<Piece> result = [];
        bool clock = false;
        for (int i = 0; i < 10; i++)
        {
            var unit = TimeUnits[i];
            var key = unit + "s";
            string style = state.Text(key);
            bool numeric = style is "numeric" or "2-digit";
            int digits = state.Number("fractionalDigits", -1);
            bool fraction = i is >= 6 and < 9 && state.Text(TimeUnits[i + 1] + "s") == "numeric";
            BigInteger whole = BigInteger.Abs(p[i]);
            string tail = "";
            if (fraction)
            {
                var ns = BigInteger.Abs(TimeSum(p, i));
                whole = ns / Scales[i];
                tail = Fraction((long)(ns * (SecondNs / Scales[i]) % SecondNs), digits);
            }
            bool between = i == 5 && clock && (!TimeSum(p, 6).IsZero || state.Text("secondsDisplay") == "always");
            if (!whole.IsZero || between || state.Text(key + "Display") == "always" || fraction && !TimeSum(p, i + 1).IsZero)
            {
                if (result.Count != 0)
                    result.Add(new("literal", numeric && clock ? state.Culture.DateTimeFormat.TimeSeparator :
                        state.Culture.TextInfo.ListSeparator + " "));
                var number = new IntlState("NumberFormat", state.Tag, state.Culture);
                var options = number.Settings;
                options["numberingSystem"] = state.Text("numberingSystem");
                options["minimumIntegerDigits"] = style == "2-digit" ? 2d : 1d;
                options["minimumFractionDigits"] = fraction ? (double)Math.Max(0, digits) : 0d;
                options["maximumFractionDigits"] = 9d;
                if (numeric) options["useGrouping"] = false;
                else
                {
                    options["style"] = "unit";
                    options["unit"] = unit;
                    options["unitDisplay"] = style;
                }
                var text = (negative ? "-" : "") + whole.ToString(InvariantCulture) + tail;
                result.AddRange(NumberPieces(number, text).Select(piece => piece with { Unit = unit }));
                negative = false;
                clock = numeric;
            }
            if (fraction) break;
        }
        return result;
    }
}
