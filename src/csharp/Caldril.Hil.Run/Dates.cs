using System.Text.RegularExpressions;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static readonly string[] DateParts = ["FullYear", "Month", "Date", "Hours", "Minutes", "Seconds", "Milliseconds", "Day"];
    private const double Day = 86400000;
    private static readonly string[] Months = "Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec".Split(' ');
    private static readonly string[] Days = "Sun Mon Tue Wed Thu Fri Sat".Split(' ');
    private static double Clip(double n) => Math.Abs(n) <= 8.64e15 ? Math.Truncate(n) + 0d : double.NaN;
    private static double YearStart(double y) => 365 * (y - 1970) + Math.Floor((y - 1969) / 4) -
        Math.Floor((y - 1901) / 100) + Math.Floor((y - 1601) / 400);
    private static int MonthStart(int year, int month)
    {
        ReadOnlySpan<int> starts = [0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334];
        return starts[month] + (month >= 2 && year % 4 == 0 && (year % 100 != 0 || year % 400 == 0) ? 1 : 0);
    }

    private static double Time(double[] p)
    {
        if (p.Any(x => !double.IsFinite(x))) return double.NaN;
        double year = Math.Truncate(p[0]), month = Math.Truncate(p[1]);
        year += Math.Floor(month / 12);
        if (Math.Abs(year) > 1000000) return double.NaN;
        int m = ((int)(month % 12) + 12) % 12;
        var date = YearStart(year) + MonthStart((int)year, m) + Math.Truncate(p[2]) - 1;
        return Clip(date * Day + Math.Truncate(p[3]) * 3600000 + Math.Truncate(p[4]) * 60000 +
            Math.Truncate(p[5]) * 1000 + Math.Truncate(p[6]));
    }

    private static double[] Components(double time)
    {
        int day = (int)Math.Floor(time / Day);
        int year = 1970 + (int)Math.Floor(day / 365.2425);
        while (YearStart(year) > day) year--;
        while (YearStart(year + 1) <= day) year++;
        int within = day - (int)YearStart(year);
        int month = 11;
        while (MonthStart(year, month) > within) month--;
        int ms = (int)(time - day * Day);
        return [year, month, within - MonthStart(year, month) + 1, ms / 3600000, ms / 60000 % 60, ms / 1000 % 60, ms % 1000, ((day + 4) % 7 + 7) % 7];
    }

    private static string DateText(double t, string kind)
    {
        if (double.IsNaN(t)) return "Invalid Date";
        var p = Components(t);
        string year = ((int)Math.Abs(p[0])).ToString(kind == "toISOString" && p[0] is < 0 or > 9999 ? "D6" : "D4", InvariantCulture);
        year = (p[0] < 0 ? "-" : kind == "toISOString" && p[0] > 9999 ? "+" : "") + year;
        string clock = FormattableString.Invariant($"{p[3]:00}:{p[4]:00}:{p[5]:00}");
        string day = Days[(int)p[7]], month = Months[(int)p[1]], date = p[2].ToString("00", InvariantCulture);
        string shortDate = $"{day} {month} {date} {year}";
        string longTime = clock + " GMT+0000 (Coordinated Universal Time)";
        return kind switch
        {
            "toISOString" => FormattableString.Invariant($"{year}-{p[1]+1:00}-{date}T{clock}.{p[6]:000}Z"),
            "toUTCString" => $"{day}, {date} {month} {year} {clock} GMT",
            "toDateString" => shortDate, "toTimeString" => longTime, _ => shortDate + " " + longTime
        };
    }

    [GeneratedRegex(@"^([+-][0-9]{6}|[0-9]{4})(?:-([0-9]{2})(?:-([0-9]{2}))?)?(?:T([0-9]{2}):([0-9]{2})(?::([0-9]{2})(?:\.([0-9]+))?)?(?:Z|([+-])([0-9]{2}):?([0-9]{2}))?)?$")]
    private static partial Regex IsoDate();

    // spec: TS-DATE-001(7). The host calendar covers years 1 through
    // 9999. Read our own full date text across the entire time range.
    [GeneratedRegex(@"^[A-Za-z]{3}(?:, ([0-9]{2}) ([A-Za-z]{3})| ([A-Za-z]{3}) ([0-9]{2})) (-?[0-9]{4,6}) ([0-9]{2}):([0-9]{2}):([0-9]{2}) GMT")]
    private static partial Regex DisplayedDate();

    private static double ReadDisplayedDate(string text)
    {
        var match = DisplayedDate().Match(text);
        if (!match.Success) return double.NaN;
        int NumberAt(int i) => int.Parse(match.Groups[i].Value, InvariantCulture);
        var utc = match.Groups[1].Success;
        var month = Array.IndexOf(Months, match.Groups[utc ? 2 : 3].Value);
        var time = Time([NumberAt(5), month, NumberAt(utc ? 1 : 4), NumberAt(6), NumberAt(7), NumberAt(8), 0]);
        return DateText(time, utc ? "toUTCString" : "toString") == text ? time : double.NaN;
    }

    // spec: TS-DATE-001(7). A time alone or a day without a
    // year must not acquire today's date from the machine calendar.
    [GeneratedRegex(@"(?:^|\s)(?:[0-9]{1,4}[-/.\s]+(?:[a-zA-Z]+|[0-9]{1,2})|[a-zA-Z]+[-/.\s]+[0-9]{1,4})[,\s./-]+[0-9]{1,4}(?![0-9:]|\s*[aApP][mM])")]
    private static partial Regex CalendarFields();

    private static double CalendarDate(string text)
    {
        if (!CalendarFields().IsMatch(text)) return double.NaN;
        return DateTimeOffset.TryParse(text, InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? Clip(parsed.ToUnixTimeMilliseconds()) : double.NaN;
    }

    private static double ParseDate(string text)
    {
        const string utc = " GMT+0000 (Coordinated Universal Time)";
        if (text.EndsWith(utc, StringComparison.Ordinal) || text.EndsWith(" GMT", StringComparison.Ordinal))
        {
            var shown = ReadDisplayedDate(text);
            if (!double.IsNaN(shown)) return shown;
            if (text.EndsWith(utc, StringComparison.Ordinal)) text = text[..^utc.Length] + " GMT";
        }
        var m = IsoDate().Match(text);
        if (!m.Success) return CalendarDate(text);
        int Part(int i, int fallback = 0) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value, InvariantCulture) : fallback;
        double[] p = [Part(1), Part(2, 1) - 1, Part(3, 1), Part(4), Part(5), Part(6),
            int.Parse(m.Groups[7].Value.PadRight(3, '0').AsSpan(0, 3), InvariantCulture)];
        if (m.Groups[1].Value == "-000000" || p[1] is < 0 or > 11 || p[2] is < 1 or > 31 || p[3] > 24 ||
            p[3] == 24 && (p[4] + p[5] + p[6]) != 0 || p[4] > 59 || p[5] > 59 || Part(9) > 23 || Part(10) > 59)
            return double.NaN;
        p[4] -= (m.Groups[8].Value == "-" ? -1 : 1) * (60 * Part(9) + Part(10));
        return Time(p);
    }

    private readonly ObjectTable<double> dateValues = new();
    private void Dates()
    {
        var dates = dateValues;
        var proto = prototypes["Date"] = Create();
        double Now() => host?.Now?.Invoke() ?? now;
        double ReadDate(object? x) => dates.TryGetValue(Require(x), out var time) ? time : throw Fail("Expected a date");
        double FromArgs(object?[] a)
        {
            double[] p = [double.NaN, 0, 1, 0, 0, 0, 0];
            for (int i = 0; i < Math.Min(p.Length, a.Length); i++) p[i] = Num(a[i]);
            if (Math.Truncate(p[0]) is >= 0 and <= 99) p[0] = Math.Truncate(p[0]) + 1900;
            return Time(p);
        }
        var ctor = Builtin("Date", 7, (_, _) => DateText(Now(), "toString"), (target, a) =>
        {
            var obj = store.Create(ConstructorPrototype(target, "Date"));
            dates[obj] = a.Length switch
            {
                0 => Now(), 1 when a[0] is Obj o && dates.TryGetValue(o, out var t) => t,
                1 => Primitive(a[0]) switch { string s => ParseDate(s), var v => Clip(Num(v)) },
                _ => FromArgs(a)
            };
            return obj;
        });
        Fn(ctor, "now", 0, (_, _) => Now());
        Fn(ctor, "parse", 1, (_, a) => ParseDate(Str(Arg(a))));
        Fn(ctor, "UTC", 7, (_, a) => FromArgs(a));
        Fn(proto, "valueOf", 0, (x, _) => ReadDate(x));
        Fn(proto, "getTime", 0, (x, _) => ReadDate(x));
        Fn(proto, "setTime", 1, (x, a) => { ReadDate(x); return dates[Require(x)] = Clip(Num(Arg(a))); });
        Fn(proto, "getTimezoneOffset", 0, (x, _) => double.IsNaN(ReadDate(x)) ? double.NaN : 0d);
        Data(proto, Sym("toPrimitive"), Native("[Symbol.toPrimitive]", 1, (x, a) =>
            OrdinaryPrimitive(Require(x), Arg(a) switch
            {
                "number" => "number", "string" or "default" => "string", _ => throw Fail("Invalid hint")
            })), A.Configurable);
        foreach (string name in new[] { "toString", "toUTCString", "toISOString", "toDateString", "toTimeString" })
            Fn(proto, name, 0, (x, _) =>
            {
                var t = ReadDate(x);
                if (name == "toISOString" && double.IsNaN(t)) throw Fail("Invalid time value", "RangeError");
                return DateText(t, name);
            });
        foreach (string name in new[] { "toLocaleString", "toLocaleTimeString", "toLocaleDateString" })
            Fn(proto, name, 0, (x, a) =>
            {
                var stamp = ReadDate(x);
                if (double.IsNaN(stamp)) return "Invalid Date";
                return FormatValue(PrepareFormat("DateTimeFormat", Arg(a), Arg(a, 1), name), [stamp], false);
            });
        Data(proto, "toGMTString", Get(proto, "toUTCString"));
        Fn(proto, "getYear", 0, (x, _) => double.IsNaN(ReadDate(x)) ? double.NaN : Components(ReadDate(x))[0] - 1900);
        Fn(proto, "setYear", 1, (x, a) =>
        {
            var time = ReadDate(x);
            var parts = Components(double.IsNaN(time) ? 0 : time);
            var year = Math.Truncate(Num(Arg(a)));
            parts[0] = year is >= 0 and <= 99 ? year + 1900 : year;
            return dates[Require(x)] = Time(parts);
        });
        Fn(proto, "toJSON", 1, (x, _) => Primitive(x, "number") is double d && !double.IsFinite(d)
            ? null : Call(Get(x, "toISOString"), x));
        foreach (string prefix in new[] { "", "UTC" })
            foreach (var (index, part) in DateParts.Index())
            {
                Fn(proto, "get" + prefix + part, 0, (x, _) => double.IsNaN(ReadDate(x)) ? double.NaN : Components(ReadDate(x))[index]);
                if (index == 7) continue;
                int count = (index < 3 ? 3 : 7) - index;
                Fn(proto, "set" + prefix + part, count, (x, a) =>
                {
                    var t = ReadDate(x);
                    var p = Components(double.IsNaN(t) ? 0 : t);
                    for (int j = 0; j < Math.Max(1, Math.Min(count, a.Length)); j++) p[index + j] = Num(Arg(a, j));
                    if (double.IsNaN(t) && index != 0) return double.NaN;
                    return dates[Require(x)] = Time(p);
                });
            }
    }
}
