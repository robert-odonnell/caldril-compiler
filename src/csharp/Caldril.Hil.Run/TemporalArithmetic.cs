namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Moment AddParts(Moment m, BigInteger[] parts, bool constrain)
    {
        var time = TimeSum(parts);
        if (m.Kind == "PlainTime") return new(m.Kind, ((m.Stamp + time) % DayNs + DayNs) % DayNs);
        if (m.Kind == "Instant" && LeadingUnit(parts) < 4) throw Range("Calendar unit on instant");
        bool date = m.Kind is "PlainDate" or "PlainYearMonth";
        if (date) time = time / DayNs * DayNs;
        var stamp = m.Stamp;
        if (LeadingUnit(parts) < 4 || m.Kind == "PlainYearMonth")
        {
            var d = LocalDate(m);
            if (m.Kind == "PlainYearMonth")
            {
                if (parts.Skip(2).Any(v => !v.IsZero)) throw Range("Expected years or months");
                d = LocalDate(Plain(m, "PlainYearMonth"));
                ValidateMoment(new("PlainDate", d.Stamp));
            }
            if (!parts[0].IsZero || !parts[1].IsZero)
            {
                var months = (BigInteger)d.Year * 12 + d.Month - 1 + parts[0] * 12 + parts[1];
                var y = FloorDiv(months, 12);
                if (BigInteger.Abs(y) > 300000) throw Range("Date out of range");
                if (!GregorianMonths(m.Calendar))
                    d = ShiftMonths(m.Calendar, d, (int)parts[0], (int)parts[1], constrain);
                else d = Regulate((int)y, (int)(months - y * 12) + 1, d.Day, d.Clock, constrain);
            }
            stamp = d.Stamp + (7 * parts[2] + parts[3]) * DayNs;
            if (m.Zone != null) stamp = InZone(stamp, m.Zone);
        }
        var result = m with { Stamp = stamp + time };
        if (m.Kind == "PlainYearMonth")
        {
            ValidateMoment(result with { Kind = "PlainDate" });
            result = Plain(result, m.Kind);
        }
        ValidateMoment(result);
        return result;
    }

    // Find the last whole calendar unit before the endpoint. A day can have
    // a different length on each side of a change of offset.
    private (BigInteger[] Parts, BigInteger Remainder) WholeUnits(Moment start, Moment end, int largest, int smallest)
    {
        var p = new BigInteger[10];
        var anchor = start;
        int sign = (end.Stamp - start.Stamp).Sign;
        var target = LocalDate(end);
        for (int i = largest; i <= Math.Min(3, smallest) && sign != 0; i++)
        {
            if (i == 2 && largest != 2 && smallest != 2) continue;
            var current = LocalDate(anchor);
            p[i] = i switch
            {
                0 or 1 when !GregorianMonths(start.Calendar) => CalendarDistance(start.Calendar, current, target, i),
                0 => target.Year - current.Year,
                1 => (target.Year - current.Year) * 12 + target.Month - current.Month,
                2 => (target.Number - current.Number) / 7,
                _ => target.Number - current.Number
            };
            if (p[i].Sign != sign) { p[i] = 0; continue; }
            // Compare before constraining. A shorter last month can end
            // before the starting day, even when Add lands on its last day.
            if (i <= 1)
            {
                int order = i == 0 ? string.CompareOrdinal((string)TemporalField(start, "monthCode"),
                    (string)TemporalField(end, "monthCode")) : 0;
                if (order == 0 && start.Kind != "PlainYearMonth")
                    order = ((double)TemporalField(start, "day")).CompareTo((double)TemporalField(end, "day"));
                if (Math.Sign(order) == sign) p[i] -= sign;
            }
            while (true)
            {
                Tick();
                try { anchor = AddParts(start, p, true); }
                catch (Thrown) when (!p[i].IsZero)
                {
                    p[i] -= sign;
                    anchor = AddParts(start, p, true);
                }
                if ((anchor.Stamp - end.Stamp).Sign != sign || p[i].IsZero) break;
                p[i] -= sign;
            }
        }
        return (p, end.Stamp - anchor.Stamp);
    }

    private double TotalUnits(Moment start, Moment end, int unit)
    {
        if (unit >= 4 || unit == 3 && start.Zone == null) return Ratio(end.Stamp - start.Stamp, Scales[unit]);
        var (p, rest) = WholeUnits(start, end, unit, unit);
        if (rest.IsZero && start.Zone == null) return (double)p[unit];
        var whole = p[unit];
        p[unit] += end.Stamp < start.Stamp ? -1 : 1;
        var length = BigInteger.Abs(AddParts(start, p, true).Stamp - end.Stamp + rest);
        if (length.IsZero) throw Range("Missing calendar unit");
        return Ratio(whole * length + rest, length);
    }

    private Moment Difference(Moment start, Moment end, int largest, int smallest, int increment, string mode)
    {
        if (largest >= 4 || largest == 3 && start.Zone == null)
        {
            var result = new BigInteger[10];
            Balance(result, largest, RoundNs(end.Stamp - start.Stamp, (BigInteger)increment * Scales[smallest], mode));
            return Duration(result);
        }
        var (p, rest) = WholeUnits(start, end, largest, smallest);
        if (start.Zone != null && smallest >= 4 && (smallest != 9 || increment != 1))
        {
            var boundary = LocalDate(end with { Stamp = end.Stamp - rest }).Stamp + (end.Stamp < start.Stamp ? -DayNs : DayNs);
            ValidateMoment(start with { Stamp = InZone(boundary, start.Zone) });
        }
        if (smallest < 4)
        {
            var value = p[smallest];
            if (rest.IsZero && increment == 1) return Duration(p);
            int sign = end.Stamp < start.Stamp ? -1 : 1;
            p[smallest] = value / increment * increment;
            var near = AddParts(start, p, true);
            p[smallest] += increment * sign;
            var far = AddParts(start, p, true);
            var length = BigInteger.Abs(far.Stamp - near.Stamp);
            if (length.IsZero) throw Range("Missing calendar unit");
            var rounded = RoundNs(value / increment * length + end.Stamp - near.Stamp, length, mode);
            if (rounded / length == value / increment) p[smallest] -= increment * sign;
            else if (largest < smallest && smallest != 2) p = WholeUnits(start, far, largest, smallest).Parts;
        }
        else
        {
            var ns = RoundNs(rest, (BigInteger)increment * Scales[smallest], mode);
            if (largest < 4 && BigInteger.Abs(ns) >= Scales[4] * 22)
            {
                var rounded = end with { Stamp = end.Stamp - rest + ns };
                (p, ns) = WholeUnits(start, rounded, largest, smallest);
            }
            Balance(p, Math.Max(4, largest), ns);
        }
        return Duration(p);
    }

    private Moment Until(Moment m, object? value, object? options, bool since)
    {
        var other = ToMoment(m.Kind, value, U);
        if (m.Calendar != other.Calendar) throw Range("Different calendars");
        var opts = Options(options);
        int min = m.Kind is "Instant" or "PlainTime" ? 4 : 0;
        int max = m.Kind == "PlainYearMonth" ? 1 : m.Kind == "PlainDate" ? 3 : 9;
        int largest = Unit(Option(opts, "largestUnit"), -1, true);
        int n = Increment(opts);
        var mode = RoundMode(opts, "trunc");
        int smallest = Unit(Option(opts, "smallestUnit"), max);
        if (largest == -1) largest = Math.Min(smallest, m.Kind switch
        {
            "PlainYearMonth" => 0, "PlainDate" or "PlainDateTime" => 3, "Instant" => 6, _ => 4
        });
        if (largest < min || smallest > max || largest < 4 && m.Zone != other.Zone) throw Range("Invalid units or zones");
        CheckUnits(largest, smallest, n);
        if (since) mode = mode switch
        {
            "ceil" => "floor", "floor" => "ceil", "halfCeil" => "halfFloor", "halfFloor" => "halfCeil", _ => mode
        };
        if (m.Kind == "PlainYearMonth")
        {
            m = Plain(m, m.Kind) with { Kind = "PlainDate" };
            other = Plain(other, other.Kind) with { Kind = "PlainDate" };
            if (m.Stamp == other.Stamp) return Duration(new BigInteger[10]);
            ValidateMoment(m);
            ValidateMoment(other);
        }
        var result = Difference(m, other, largest, smallest, n, mode);
        return since ? Duration(result.Parts!.Select(x => -x).ToArray()) : result;
    }
}
