namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private int Unit(object? value, int fallback, bool auto = false)
    {
        if (value == U) return fallback;
        string name = Str(value);
        if (auto && name == "auto") return fallback;
        int unit = Array.FindIndex(TimeUnits, u => u == name || u + "s" == name);
        return unit == -1 ? throw Range("Invalid time unit") : unit;
    }

    private string RoundMode(Obj? options, string fallback) => Choice(options, "roundingMode", fallback,
        "ceil", "floor", "trunc", "expand", "halfCeil", "halfFloor", "halfTrunc", "halfExpand", "halfEven");

    private int Increment(Obj? options)
    {
        var value = Option(options, "roundingIncrement");
        int n = value == U ? 1 : Component(value, true);
        return n > 1_000_000_000 ? throw Range("Invalid increment") : n;
    }

    private void CheckUnits(int largest, int smallest, int increment, bool instant = false)
    {
        if (largest > smallest) throw Range("Inconsistent units");
        if (smallest < 4) return;
        long radix = (instant ? DayNs : Scales[smallest - 1]) / Scales[smallest];
        if (radix % increment != 0 || !instant && radix == increment) throw Range("Invalid rounding increment");
    }

    // Work on the distance from zero, including the tie for halfEven.
    private static BigInteger RoundNs(BigInteger ns, BigInteger step, string mode)
    {
        var q = BigInteger.DivRem(BigInteger.Abs(ns), step, out var rest);
        if (rest.IsZero) return ns;
        bool up = mode switch
        {
            "ceil" => ns.Sign > 0,
            "floor" => ns.Sign < 0,
            "expand" => true,
            "trunc" => false,
            _ when 2 * rest != step => 2 * rest > step,
            "halfEven" => !q.IsEven,
            "halfFloor" => ns.Sign < 0,
            "halfCeil" => ns.Sign > 0,
            _ => mode == "halfExpand"
        };
        return ns.Sign * (up ? q + 1 : q) * step;
    }

    private Moment RoundMoment(Moment m, int unit, BigInteger step, string mode)
    {
        if (m.Kind == "Instant")
        {
            if (m.Stamp.Sign < 0)
                mode = mode switch { "expand" => "ceil", "trunc" => "floor", "halfExpand" => "halfCeil", "halfTrunc" => "halfFloor", _ => mode };
            return m with { Stamp = RoundNs(m.Stamp, step, mode) };
        }
        var local = LocalDate(m);
        var midnight = local.Stamp - local.Clock;
        if (unit == 3 && m.Zone != null)
        {
            var start = StartOfDay(midnight, m.Zone);
            var length = StartOfDay(midnight + DayNs, m.Zone) - start;
            if (length <= 0) throw Range("Invalid local day");
            return m with { Stamp = start + RoundNs(m.Stamp - start, length, mode) };
        }
        var clock = RoundNs(local.Clock, step, mode);
        if (m.Kind == "PlainTime") return new(m.Kind, clock % DayNs);
        if (m.Zone == null) return m with { Stamp = midnight + clock };
        return Zoned(SplitNs(midnight + clock), m.Zone, m.Calendar, OffsetText(ZoneOffset(m.Zone, m.Stamp)), "compatible", "prefer");
    }

    private Moment RoundTime(Moment m, object? value)
    {
        var opts = value is string ? null : Require(value);
        int n = Increment(opts);
        string mode = RoundMode(opts, "halfExpand");
        int unit = Unit(value is string ? value : Option(opts, "smallestUnit"), -1);
        if (unit < 3 || unit == 3 && (n != 1 || m.Kind is "PlainTime" or "Instant")) throw Range("Invalid unit");
        CheckUnits(unit, unit, n, m.Kind == "Instant");
        return RoundMoment(m, unit, (BigInteger)n * Scales[unit], mode);
    }

    private static double Ratio(BigInteger n, BigInteger d)
    {
        // Keep guard digits until the last conversion to binary64.
        if (n.IsZero) return 0;
        return double.Parse((n * BigInteger.Pow(10, 70) / d).ToString(InvariantCulture) + "e-70", InvariantCulture);
    }
}
