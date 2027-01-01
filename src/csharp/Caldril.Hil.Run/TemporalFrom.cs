namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Moment ToMoment(string kind, object? value, object? options)
    {
        var result = ConvertMoment(kind, value, options);
        ValidateMoment(result);
        return result;
    }

    private Moment ConvertMoment(string kind, object? value, object? options)
    {
        if (kind == "Duration") return ToDuration(value);
        if (value is Obj o && moments.TryGetValue(o, out var original))
        {
            if (kind == original.Kind)
            {
                if (kind != "Instant") ReadTemporalOptions(kind, options);
                return original;
            }
            if (kind == "Instant" && original.Kind == "ZonedDateTime") return new(kind, original.Stamp);
            if (kind is "PlainDate" or "PlainDateTime" && original.Kind is "PlainDate" or "PlainDateTime" or "ZonedDateTime" ||
                kind == "PlainTime" && original.Kind is "ZonedDateTime" or "PlainDateTime")
            {
                ReadTemporalOptions(kind, options);
                return Plain(original, kind);
            }
        }
        if (kind != "Instant" && value is Obj fields) return Bag(kind, fields, null, options);
        var text = value is Obj ? Str(value) : value as string ?? throw Fail("Expected a string or a property bag");
        var parsed = ParseDateText(text, kind);
        var date = parsed.Date;
        if (kind == "Instant")
        {
            if (parsed.Offset == null) throw Range("Missing UTC offset");
            return new(kind, date.Stamp - ReadOffset(parsed.Offset));
        }
        var (disambiguation, offset, _) = ReadTemporalOptions(kind, options);
        if (kind == "ZonedDateTime")
        {
            if (parsed.Zone == null) throw Range("Missing time zone");
            var zone = ZoneId(parsed.Zone);
            if (!parsed.HasTime) return new(kind, StartOfDay(date.Stamp, zone), parsed.Calendar, zone);
            return Zoned(date, zone, parsed.Calendar, parsed.Offset, disambiguation, offset);
        }
        return Plain(new("PlainDateTime", date.Stamp, parsed.Calendar), kind);
    }

    private (string, string, bool) ReadTemporalOptions(string kind, object? options, bool replace = false)
    {
        var obj = Options(options);
        bool zoned = kind == "ZonedDateTime";
        string how = zoned ? Disambiguation(obj) : "";
        string offset = zoned ? Choice(obj, "offset", replace ? "prefer" : "reject", "use", "ignore", "prefer", "reject") : "";
        return (how, offset, Constrain(obj));
    }

    private Moment Zoned(Iso date, string zone, string cal, string? supplied, string how, string offset)
    {
        if (supplied != null && offset is "prefer" or "reject" && Math.Abs(date.Number) > 100_000_000) throw Range("Local day outside representable range");
        if (supplied is "Z" or "z") return new("ZonedDateTime", date.Stamp, cal, zone);
        if (supplied != null && offset != "ignore")
        {
            var ns = ReadOffset(supplied);
            var instant = date.Stamp - ns;
            if (offset == "use" || ZoneOffset(zone, instant) == ns) return new("ZonedDateTime", instant, cal, zone);
            if (offset == "reject") throw Range("Incorrect offset");
        }
        return new("ZonedDateTime", InZone(date.Stamp, zone, how), cal, zone);
    }

    private Moment Bag(string kind, Obj input, Moment? original, object? options)
    {
        bool time = kind == "PlainTime", ym = kind == "PlainYearMonth", md = kind == "PlainMonthDay", zoned = kind is "ZonedDateTime" or "Relative";
        var calendar = original?.Calendar ?? (time ? "iso8601" : CalendarId(Get(input, "calendar")));
        var prior = original == null ? default : LocalDate(original);
        int? year = original == null ? null : prior.Year, month = original == null ? null : prior.Month, day = original == null ? null : prior.Day;
        if (original != null && !time && calendar != "iso8601")
        {
            year = (int)(double)TemporalField(original, "year");
            month = (int)(double)TemporalField(original, "month");
            day = ym ? 1 : (int)(double)TemporalField(original, "day");
        }
        string? era = null;
        int? eraYear = null;
        bool yearGiven = false;
        string? code = null, offset = zoned && original != null ? OffsetText(ZoneOffset(original.Zone!, original.Stamp)) : null;
        string? zone = original?.Zone;
        int[] parts = new int[6];
        bool any = false, monthGiven = false;
        bool clock = time || zoned || kind == "PlainDateTime";
        // Get and convert each property before looking up the next.
        foreach (string key in new[] { "day", "era", "eraYear", "hour", "microsecond", "millisecond", "minute", "month", "monthCode", "nanosecond", "offset", "second", "timeZone", "year" })
        {
            int unit = Array.IndexOf(TimeUnits, key);
            if (unit >= 4)
            {
                if (!clock) continue;
                var component = Get(input, key);
                if (component != U) any = true;
                parts[unit - 4] = component == U ? prior.Field(unit) : Component(component);
                continue;
            }
            if (time || ym && key == "day" || key == "offset" && !zoned ||
                key == "timeZone" && (!zoned || original != null)) continue;
            if (key is "era" or "eraYear" && !HasEra(calendar)) continue;
            var part = Get(input, key);
            if (part == U) continue;
            any = true;
            switch (key)
            {
                case "era": era = Primitive(part, "string") as string ?? throw Fail("Expected era"); break;
                case "eraYear": eraYear = Component(part); break;
                case "year":
                    if (md && calendar == "iso8601")
                    {
                        var value = Math.Truncate(Num(part));
                        if (!double.IsFinite(value)) throw Range("Invalid year");
                        year = (int)(value % 400);
                    }
                    else year = Component(part);
                    yearGiven = true;
                    break;
                case "month": month = Component(part, true); monthGiven = true; break;
                case "day": day = Component(part, true); break;
                case "monthCode":
                    code = Primitive(part, "string") as string ?? throw Fail("Expected month code string");
                    if (code.Length is not (3 or 4) || code.Length == 4 && code[3] != 'L' || code[0] != 'M' ||
                        !char.IsAsciiDigit(code[1]) || !char.IsAsciiDigit(code[2])) throw Range("Invalid month code");
                    break;
                case "offset":
                    offset = Primitive(part, "string") as string ?? throw Fail("Expected offset string");
                    if (offset is "Z" or "z") throw Range("Invalid offset");
                    ReadOffset(offset);
                    break;
                case "timeZone": zone = ZoneId(part); break;
            }
        }
        if (!any) throw Fail("No temporal fields");
        if ((era == null) != (eraYear == null)) throw Fail("Missing era or eraYear");
        if (!time && (year == null && eraYear == null && !md || month == null && code == null || day == null && !ym) || kind == "ZonedDateTime" && zone == null)
            throw Fail("Missing temporal field");
        var (how, behavior, constrain) = ReadTemporalOptions(kind, options, original != null);
        if (era != null)
        {
            int extended = ExtendedYear(calendar, era, eraYear!.Value);
            if (yearGiven && extended != year) throw Range("Inconsistent year");
            year = extended;
        }
        if (md && year == null && calendar != "iso8601")
        {
            if (code == null || monthGiven) throw Fail("A numeric month needs a year");
            return new(kind, ReferenceDate(calendar, code, day!.Value, constrain).Stamp, calendar);
        }
        if (original != null && !monthGiven && !time && calendar != "iso8601")
            code ??= (string)TemporalField(original, "monthCode");
        if (code != null)
        {
            int n = MonthOrdinal(calendar, year ?? 1972, code, constrain);
            if (monthGiven && month != n) throw Range("Inconsistent month");
            month = n;
        }
        long ns = ClockFields(parts, constrain);
        if (time) return new(kind, ns);
        var date = CalendarDate(calendar, year ?? 1972, month!.Value, day ?? 1, ns, constrain);
        if (md) date = ReferenceDate(date, calendar);
        if (kind == "Relative")
            return zone == null ? new("PlainDate", date.Stamp - ns, calendar) : Zoned(date, zone, calendar, offset, "compatible", "reject");
        if (zoned) return Zoned(date, zone!, calendar, offset, how, behavior);
        return new(kind, date.Stamp, calendar);
    }
}
