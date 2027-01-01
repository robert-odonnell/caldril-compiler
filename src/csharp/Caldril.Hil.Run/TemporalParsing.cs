using System.Text.RegularExpressions;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static int ParseDigits(Match match, int group) => match.Groups[group].Success ?
        int.Parse(match.Groups[group].Value, InvariantCulture) : 0;
    private static int FractionNs(string text) => int.Parse(text.PadRight(9, '0'), InvariantCulture);

    [GeneratedRegex(@"^([0-9]{4}|[+-][0-9]{6})(-?)([0-9]{2})(?:\2([0-9]{2}))?\z")]
    private static partial Regex CalendarPattern();
    [GeneratedRegex(@"^([0-9]{2})(?:(:?)([0-9]{2})(?:\2([0-9]{2})(?:[.,]([0-9]{1,9}))?)?)?\z")]
    private static partial Regex ClockPattern();
    [GeneratedRegex(@"^(?:--)?([0-9]{2})-?([0-9]{2})\z")]
    private static partial Regex MonthDayPattern();
    [GeneratedRegex(@"^([a-z_][a-z0-9_-]*)=([a-zA-Z0-9]+(?:-[a-zA-Z0-9]+)*)\z")]
    private static partial Regex AnnotationPattern();

    private readonly record struct ParsedTime(Iso Date, string Calendar, string? Zone, string? Offset, bool HasTime);

    private ParsedTime ParseDateText(string source, string kind)
    {
        var parts = source.Split('[');
        bool critical = false;
        string? calendar = null, zone = null, offset = null;
        for (int i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            if (!part.EndsWith(']')) throw Range("Invalid annotation");
            bool required = part.StartsWith('!');
            var item = part[(required ? 1 : 0)..^1];
            if (item.Length == 0) throw Range("Empty annotation");
            var annotation = AnnotationPattern().Match(item);
            if (!annotation.Success)
            {
                if (i > 1 || item.Contains('=') || item.Any(c => !char.IsAsciiLetterOrDigit(c) && !"_+-.:/".Contains(c)))
                    throw Range("Invalid zone annotation");
                if (item[0] is '+' or '-') ReadOffset(item, true);
                else if (!ZonePattern().IsMatch(item)) throw Range("Invalid zone name");
                zone = item;
            }
            else if (annotation.Groups[1].Value == "u-ca")
            {
                if (calendar != null && (critical || required)) throw Range("Duplicate calendar");
                calendar ??= annotation.Groups[2].Value;
                critical |= required;
            }
            else if (required) throw Range("Unknown critical annotation");
        }
        string cal = kind is "PlainTime" or "Instant" ? "iso8601" : CalendarId(calendar ?? "iso8601", true);
        var text = parts[0];
        bool onlyTime = kind is "PlainTime" or "CalendarTime";
        int split = text.IndexOfAny(['T', 't', ' ']);
        int year = 1970, month = 1, day = 1;
        bool bare = split <= 0 && onlyTime;
        if (bare && split == 0 && text[0] == ' ') throw Range("Expected T");
        if (bare && split < 0)
        {
            var md = MonthDayPattern().Match(text);
            var ym = CalendarPattern().Match(text);
            if (md.Success && ParseDigits(md, 1) is > 0 and <= 12 && ParseDigits(md, 2) > 0 &&
                ParseDigits(md, 2) <= MonthLength(1972, ParseDigits(md, 1)) ||
                ym.Success && !ym.Groups[4].Success && ParseDigits(ym, 3) is > 0 and <= 12)
                throw Range("Ambiguous time");
        }
        if (!bare)
        {
            string date = split < 0 ? text : text[..split];
            var shortDate = MonthDayPattern().Match(date);
            if (kind == "PlainMonthDay" && shortDate.Success && split < 0)
            {
                if (cal != "iso8601") throw Range("Missing year");
                year = 1972;
                month = ParseDigits(shortDate, 1);
                day = ParseDigits(shortDate, 2);
            }
            else
            {
                var match = CalendarPattern().Match(date);
                if (!match.Success || match.Groups[1].Value == "-000000") throw Range("Invalid date");
                year = ParseDigits(match, 1);
                month = ParseDigits(match, 3);
                if (match.Groups[4].Success) day = ParseDigits(match, 4);
                else if (kind != "PlainYearMonth" || split >= 0 || cal != "iso8601") throw Range("Missing day");
            }
        }
        long clock = 0;
        if (split >= 0 || bare)
        {
            var time = text[(split + 1)..];
            int suffix = time.IndexOfAny(['+', '-', 'z', 'Z']);
            if (suffix >= 0)
            {
                offset = time[suffix..];
                ReadOffset(offset);
                if (offset is "Z" or "z" && kind is not ("Instant" or "ZonedDateTime")) throw Range("Unexpected UTC designator");
                time = time[..suffix];
            }
            var match = ClockPattern().Match(time);
            if (!match.Success) throw Range("Invalid time");
            int h = ParseDigits(match, 1), min = ParseDigits(match, 3), sec = ParseDigits(match, 4);
            if (h >= 24 || min >= 60 || sec > 60) throw Range("Invalid time");
            clock = (h * 3600 + min * 60 + Math.Min(sec, 59)) * SecondNs + FractionNs(match.Groups[5].Value);
        }
        // The ISO reference year for a month-day discards all but leap status.
        if (kind == "PlainMonthDay" && cal == "iso8601") year %= 400;
        return new(Regulate(year, month, day, clock, false), cal, zone, offset, split >= 0 || bare);
    }

    private Obj? Options(object? value) => value == U ? null : Require(value);
    private object? Option(Obj? obj, string key) => obj == null ? U : Get(obj, key);
    private string Choice(Obj? obj, string key, string fallback, params string[] allowed)
    {
        var value = Option(obj, key);
        if (value == U) return fallback;
        string choice = Str(value);
        if (!allowed.Contains(choice)) throw Range("Invalid " + key);
        return choice;
    }
    private bool Constrain(Obj? options) => Choice(options, "overflow", "constrain", "constrain", "reject") == "constrain";
    private string Disambiguation(Obj? options) => Choice(options, "disambiguation", "compatible", "compatible", "earlier", "later", "reject");

    private BigInteger Integral(object? value)
    {
        double number = Num(value);
        if (!double.IsInteger(number)) throw Range("Expected an integer");
        return new(number);
    }
    private BigInteger Epoch(object? value) => Primitive(value, "number") switch
    {
        BigInteger n => n, bool b => b ? BigInteger.One : BigInteger.Zero,
        string s => Integer(s) ?? throw Fail("Invalid integer", "SyntaxError"),
        _ => throw Fail("Expected BigInt")
    };
    private int Component(object? value, bool positive = false)
    {
        double n = Math.Truncate(Num(value));
        if (!double.IsFinite(n) || positive && n <= 0) throw Range("Invalid component");
        return (int)Math.Clamp(n, int.MinValue, int.MaxValue);
    }

    private long ClockFields(int[] values, bool constrain)
    {
        long clock = 0;
        for (int i = 0; i < 6; i++)
        {
            int limit = i == 0 ? 23 : i <= 2 ? 59 : 999;
            int v = Math.Clamp(values[i], 0, limit);
            if (!constrain && v != values[i]) throw Range("Invalid clock component");
            clock += v * Scales[i + 4];
        }
        return clock;
    }

    private Moment TemporalConstructor(string kind, object?[] a)
    {
        int Part(int index, int? fallback = null) => Arg(a, index) == U && fallback.HasValue ? fallback.Value : Component(Arg(a, index));
        if (kind == "Duration")
            return Duration(TimeUnits.Select((_, i) => Arg(a, i) == U ? BigInteger.Zero : Integral(a[i])).ToArray());
        if (kind is "Instant" or "ZonedDateTime")
        {
            var ns = Epoch(Arg(a));
            if (BigInteger.Abs(ns) > EpochLimit) throw Range("Invalid instant");
            if (kind == "Instant") return new(kind, ns);
            if (Arg(a, 1) is not string zone) throw Fail("Expected a zone identifier");
            return new(kind, ns, Zone: ZoneId(zone, true), Calendar: CalendarId(Arg(a, 2), true));
        }
        bool time = kind == "PlainTime", md = kind == "PlainMonthDay", ym = kind == "PlainYearMonth";
        int year = md || time ? 1972 : Part(0), month = time ? 1 : Part(md ? 0 : 1), day = time || ym ? 1 : Part(md ? 1 : 2);
        long clock = time || kind == "PlainDateTime" ? ClockFields(Enumerable.Range(time ? 0 : 3, 6).Select(i => Part(i, 0)).ToArray(), false) : 0;
        if (time) return new(kind, clock);
        var cal = CalendarId(Arg(a, md || ym ? 2 : kind == "PlainDateTime" ? 9 : 3), true);
        if (md) year = Part(3, 1972);
        if (ym) day = Part(3, 1);
        return new(kind, Regulate(year, month, day, clock, false).Stamp, cal);
    }
}
