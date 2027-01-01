namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private int Bounded(object? value, int min, int max, int fallback)
    {
        if (value == U) return fallback;
        double d = Num(value);
        if (!double.IsFinite(d) || d < min || d > max) throw Range("Number option out of range");
        return (int)Math.Floor(d);
    }

    private void DigitOptions(IntlState state, Obj? opts, int minDefault, int maxDefault)
    {
        var s = state.Settings;
        var integer = Bounded(Option(opts, "minimumIntegerDigits"), 1, 21, 1);
        var minFrac = Option(opts, "minimumFractionDigits");
        var maxFrac = Option(opts, "maximumFractionDigits");
        var minSig = Option(opts, "minimumSignificantDigits");
        var maxSig = Option(opts, "maximumSignificantDigits");
        int increment = Bounded(Option(opts, "roundingIncrement"), 1, 5000, 1);
        if (increment is not (1 or 2 or 5 or 10 or 20 or 25 or 50 or 100 or 200 or 250 or 500 or 1000 or 2000 or 2500 or 5000))
            throw Range("Invalid rounding increment");
        string mode = RoundMode(opts, "halfExpand");
        string priority = Choice(opts, "roundingPriority", "auto", "auto", "morePrecision", "lessPrecision");
        string trailing = Choice(opts, "trailingZeroDisplay", "auto", "auto", "stripIfInteger");
        s["minimumIntegerDigits"] = (double)integer;
        bool significant = minSig != U || maxSig != U;
        bool compact = state.Text("notation") == "compact" && minFrac == U && maxFrac == U && !significant && priority == "auto";
        if (increment != 1) maxDefault = minDefault;
        if (priority != "auto" || !significant)
        {
            int min = Bounded(minFrac, 0, 100, -1);
            int max = Bounded(maxFrac, 0, 100, -1);
            if (min == -1) min = max == -1 ? minDefault : Math.Min(minDefault, max);
            if (max == -1) max = Math.Max(min, maxDefault);
            if (min > max) throw Range("Inconsistent fraction digits");
            s["minimumFractionDigits"] = compact ? 0d : (double)min;
            s["maximumFractionDigits"] = compact ? 0d : (double)max;
        }
        if (priority != "auto" || significant || compact)
        {
            int min = Bounded(minSig, 1, 21, 1);
            int max = Bounded(maxSig, min, 21, compact ? 2 : 21);
            s["minimumSignificantDigits"] = (double)min;
            s["maximumSignificantDigits"] = (double)max;
        }
        if (increment != 1)
        {
            if (significant || priority != "auto" || compact) throw Fail("Rounding increment needs fraction digits");
            if (state.Number("minimumFractionDigits") != state.Number("maximumFractionDigits")) throw Range("Inconsistent fraction digits");
        }
        s["roundingIncrement"] = (double)increment;
        s["roundingMode"] = mode;
        s["roundingPriority"] = compact ? "morePrecision" : priority;
        s["trailingZeroDisplay"] = trailing;
    }

    private void NumberSettings(IntlState state, Obj? opts)
    {
        var s = state.Settings;
        var style = Choice(opts, "style", "decimal", "decimal", "percent", "currency", "unit");
        s["style"] = style;
        var currency = TagOption(opts, "currency", code => code.Length == 3 && Letters(code))?.ToUpperInvariant();
        if (currency == null && style == "currency") throw Fail("Missing currency");
        var display = Choice(opts, "currencyDisplay", "symbol", "code", "symbol", "narrowSymbol", "name");
        var sign = Choice(opts, "currencySign", "standard", "standard", "accounting");
        var unit = TagOption(opts, "unit", text => text.Split("-per-") is { Length: <= 2 } parts && parts.All(SimpleUnits.Contains));
        if (unit == null && style == "unit") throw Fail("Missing unit");
        var unitDisplay = Choice(opts, "unitDisplay", "short", "short", "narrow", "long");
        int min = 0, max = style == "percent" ? 0 : 3;
        if (style == "currency")
        {
            s["currency"] = currency!;
            s["currencyDisplay"] = display;
            s["currencySign"] = sign;
            min = max = CurrencyInfo(currency!)?.NumberFormat.CurrencyDecimalDigits ?? 2;
        }
        if (style == "unit") { s["unit"] = unit!; s["unitDisplay"] = unitDisplay; }
        var notation = Choice(opts, "notation", "standard", "standard", "scientific", "engineering", "compact");
        s["notation"] = notation;
        if (style == "currency" && notation != "standard") { min = 0; max = 3; }
        DigitOptions(state, opts, min, max);
        var compact = Choice(opts, "compactDisplay", "short", "short", "long");
        if (notation == "compact") s["compactDisplay"] = compact;
        var grouping = Option(opts, "useGrouping");
        string fallback = notation == "compact" ? "min2" : "auto";
        s["useGrouping"] = grouping == U ? fallback : grouping is true ? "always" : !Truth(grouping) ? false :
            Str(grouping) switch
            {
                "true" or "false" => fallback,
                var group when group is "auto" or "always" or "min2" => group,
                _ => throw Range("Invalid grouping option")
            };
        s["signDisplay"] = Choice(opts, "signDisplay", "auto", "auto", "never", "always", "exceptZero", "negative");
        foreach (var key in new[] { "roundingIncrement", "roundingMode", "roundingPriority", "trailingZeroDisplay" })
            if (s.Remove(key, out var setting)) s[key] = setting;
    }

    private static readonly Lazy<Dictionary<string, CultureInfo>> Currencies = new(() =>
    {
        Dictionary<string, CultureInfo> result = new(StringComparer.Ordinal);
        foreach (var c in GetCultures(CultureTypes.SpecificCultures))
            try
            {
                var code = new RegionInfo(c.Name).ISOCurrencySymbol;
                if (code.Length == 3 && Letters(code)) result.TryAdd(code, c);
            }
            catch (ArgumentException) { }
        return result;
    });

    private static CultureInfo? CurrencyInfo(string currency) => Currencies.Value.GetValueOrDefault(currency);
}
