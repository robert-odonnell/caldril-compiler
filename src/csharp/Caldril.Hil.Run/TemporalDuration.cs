using System.Text.RegularExpressions;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Moment Duration(BigInteger[] p)
    {
        // Duration fields are Numbers, including the result of balancing.
        for (int i = 7; i < p.Length; i++)
            if (BigInteger.Abs(p[i]) > 9007199254740991)
                p[i] = new BigInteger(double.Parse(p[i].ToString(InvariantCulture), InvariantCulture));
        if (p.Any(x => x.Sign > 0) && p.Any(x => x.Sign < 0)) throw Range("Mixed signs");
        if (p.Take(3).Any(x => BigInteger.Abs(x) >= (BigInteger.One << 32)) ||
            BigInteger.Abs(TimeSum(p, 3)) >= (BigInteger.One << 53) * SecondNs)
            throw Range("Duration too large");
        return new("Duration", 0, Parts: p);
    }

    private static BigInteger TimeSum(BigInteger[] p, int first = 4)
    {
        BigInteger total = 0;
        for (int i = first; i < p.Length; i++) total += p[i] * Scales[i];
        return total;
    }

    private static int LeadingUnit(BigInteger[] p)
    {
        int i = Array.FindIndex(p, n => !n.IsZero);
        return i < 0 ? 9 : i;
    }

    private static void Balance(BigInteger[] p, int first, BigInteger ns)
    {
        for (int i = first; i < p.Length; i++) p[i] = BigInteger.DivRem(ns, Scales[i], out ns);
    }

    [GeneratedRegex(@"^([+-]?)P(?:([0-9]+)Y)?(?:([0-9]+)M)?(?:([0-9]+)W)?(?:([0-9]+)D)?(?:T(?:([0-9]+)(?:[.,]([0-9]{1,9}))?H)?(?:([0-9]+)(?:[.,]([0-9]{1,9}))?M)?(?:([0-9]+)(?:[.,]([0-9]{1,9}))?S)?)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DurationPattern();

    private Moment ToDuration(object? value, Moment? basis = null)
    {
        var p = basis == null ? new BigInteger[10] : (BigInteger[])basis.Parts!.Clone();
        if (value is Obj obj)
        {
            if (basis == null && moments.TryGetValue(obj, out var m) && m.Parts != null) return m;
            bool found = false;
            foreach (var i in new[] { 3, 4, 8, 7, 5, 1, 9, 6, 2, 0 })
            {
                var component = Get(obj, TimeUnits[i] + "s");
                if (component == U) continue;
                found = true;
                p[i] = Integral(component);
            }
            if (!found) throw Fail("Missing duration fields");
            return Duration(p);
        }
        if (value is not string text || basis != null) throw Fail("Expected a duration");
        var match = DurationPattern().Match(text);
        if (!match.Success || text[^1] is 'P' or 'p' or 'T' or 't') throw Range("Invalid duration");
        var groups = match.Groups;
        int sign = groups[1].Length == 0 || groups[1].Value == "+" ? 1 : -1;
        bool fractional = false;
        for (int i = 0; i <= 6; i++)
        {
            int g = i < 4 ? i + 2 : 6 + (i - 4) * 2;
            if (!groups[g].Success) continue;
            if (fractional) throw Range("Fraction on other than last unit");
            p[i] = sign * Integral(groups[g].Value);
            if (i >= 4 && groups[g + 1].Success)
            {
                fractional = true;
                Balance(p, i + 1, (BigInteger)sign * FractionNs(groups[g + 1].Value) * (Scales[i] / SecondNs));
            }
        }
        return Duration(p);
    }

    private Moment? Relative(Obj? options)
    {
        var value = Option(options, "relativeTo");
        if (value == U) return null;
        if (value is Obj obj)
        {
            if (moments.TryGetValue(obj, out var m) && m.Kind is "PlainDate" or "ZonedDateTime" or "PlainDateTime")
                return m.Kind == "PlainDateTime" ? Plain(m, "PlainDate") : m;
            return ToMoment("Relative", obj, U);
        }
        bool zoned = value is string text && ParseDateText(text, "ZonedDateTime").Zone != null;
        return ToMoment(zoned ? "ZonedDateTime" : "PlainDate", value, U);
    }

    private int CompareDurations(Moment a, Moment b, object? options)
    {
        var relative = Relative(Options(options));
        if (a.Parts!.SequenceEqual(b.Parts!)) return 0;
        int first = Math.Min(LeadingUnit(a.Parts!), LeadingUnit(b.Parts!));
        if (first < 3 && relative == null) throw Range("Missing relativeTo");
        if (relative != null && first < (relative.Zone == null ? 3 : 4))
            return EndOfDuration(relative, a.Parts!).Stamp.CompareTo(EndOfDuration(relative, b.Parts!).Stamp);
        return TimeSum(a.Parts!, 3).CompareTo(TimeSum(b.Parts!, 3));
    }

    private Moment EndOfDuration(Moment basis, BigInteger[] p) =>
        AddParts(basis.Zone == null ? basis with { Kind = "PlainDateTime" } : basis, p, true);

    private object DurationAction(Moment m, string method, object? argument)
    {
        var p = m.Parts!;
        int first = LeadingUnit(p);
        if (method == "with") return TemporalObject(ToDuration(argument, m));
        if (method is "abs" or "negated")
            return TemporalObject(Duration(p.Select(n => method == "abs" ? BigInteger.Abs(n) : -n).ToArray()));
        if (method is "add" or "subtract")
        {
            var other = ToDuration(argument).Parts!;
            first = Math.Min(first, LeadingUnit(other));
            if (first < 3) throw Range("Cannot add calendar units without a date");
            var sum = new BigInteger[10];
            Balance(sum, first, TimeSum(p, 3) + (method == "add" ? 1 : -1) * TimeSum(other, 3));
            return TemporalObject(Duration(sum));
        }
        Obj? opts = argument is string ? null : Require(argument);
        bool total = method == "total";
        var requested = total ? U : Option(opts, "largestUnit");
        int largest = total ? 9 : Unit(requested, -1, true);
        var basis = Relative(opts);
        int increment = total ? 1 : Increment(opts);
        string mode = total ? "trunc" : RoundMode(opts, "halfExpand");
        int smallest = Unit(argument is string ? argument : Option(opts, total ? "unit" : "smallestUnit"), -1);
        if (requested == U && smallest < 0) throw Range("Missing unit");
        if (smallest < 0) smallest = 9;
        if (largest < 0) largest = Math.Min(first, smallest);
        if (total) largest = smallest;
        CheckUnits(largest, smallest, increment);
        if (!total && smallest <= 3 && increment > 1 && largest != smallest) throw Range("Invalid increment");
        if (basis == null)
        {
            if (Math.Min(largest, first) < 3) throw Range("Missing relativeTo");
            var ns = TimeSum(p, 3);
            if (total) return Ratio(ns, Scales[smallest]);
            var result = new BigInteger[10];
            Balance(result, largest, RoundNs(ns, (BigInteger)increment * Scales[smallest], mode));
            return TemporalObject(Duration(result));
        }
        if (p.All(n => n.IsZero) && (largest >= 4 || basis.Zone == null))
            return total ? 0d : TemporalObject(Duration(new BigInteger[10]));
        if (basis.Zone == null) ValidateMoment(basis with { Kind = "PlainDateTime" });
        var end = EndOfDuration(basis, p);
        if (total) return TotalUnits(basis, end, smallest);
        return TemporalObject(Difference(basis, end, largest, smallest, increment, mode));
    }
}
