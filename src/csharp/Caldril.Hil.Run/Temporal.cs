namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private const long SecondNs = 1_000_000_000, DayNs = 86400 * SecondNs;
    private static readonly BigInteger EpochLimit = new BigInteger(100_000_000) * DayNs;
    private static readonly string[] TimeUnits = ["year", "month", "week", "day", "hour", "minute", "second", "millisecond", "microsecond", "nanosecond"];
    private static readonly long[] Scales = [0, 0, DayNs * 7, DayNs, SecondNs * 3600, SecondNs * 60, SecondNs, 1000000, 1000, 1];
    private static readonly string[] TimeFields = TimeUnits[4..];
    private static readonly string[] DateFields = ["calendarId", "era", "eraYear", "year", "month", "monthCode", "day", "dayOfWeek", "dayOfYear",
        "weekOfYear", "yearOfWeek", "daysInWeek", "daysInMonth", "daysInYear", "monthsInYear", "inLeapYear"];

    // A plain stamp is local time on the ISO calendar. An instant or zoned stamp
    // counts nanoseconds from the epoch. Keep calendar units unbalanced in durations.
    private sealed record Moment(string Kind, BigInteger Stamp, string Calendar = "iso8601", string? Zone = null, BigInteger[]? Parts = null);
    private readonly ObjectTable<Moment> moments = new();

    private void Temporal()
    {
        var api = Create();
        Data(global, "Temporal", api);
        Data(api, Sym("toStringTag"), "Temporal", A.Configurable);
        var current = Create();
        Data(api, "Now", current);
        Data(current, Sym("toStringTag"), "Temporal.Now", A.Configurable);
        Fn(current, "timeZoneId", 0, (_, _) => TimeZoneInfo.Local.Id == "Etc/UTC" ? "UTC" : TimeZoneInfo.Local.Id);
        Fn(current, "instant", 0, (_, _) => TemporalObject(new("Instant", CurrentNs())));
        foreach (string kind in new[] { "PlainDate", "PlainTime", "PlainDateTime", "ZonedDateTime" })
            Fn(current, char.ToLowerInvariant(kind[0]) + kind[1..] + "ISO", 0, (_, a) =>
            {
                var zone = Arg(a) == U ? LocalZone() : ZoneId(a[0]);
                var z = new Moment("ZonedDateTime", CurrentNs(), Zone: zone);
                return TemporalObject(kind == z.Kind ? z : Plain(z, kind));
            });
        Fn(prototypes["Date"], "toTemporalInstant", 0, (x, _) =>
        {
            if (!dateValues.TryGetValue(Require(x), out double ms)) throw Fail("Expected Date");
            if (!double.IsFinite(ms)) throw Range("Invalid date");
            return TemporalObject(new("Instant", new BigInteger(ms) * 1000000));
        });
        foreach (string kind in new[] { "Duration", "Instant", "PlainTime", "PlainDate", "PlainDateTime", "PlainMonthDay", "PlainYearMonth", "ZonedDateTime" })
            TemporalType(api, kind);
    }

    private BigInteger CurrentNs() => new BigInteger(host?.Now?.Invoke() ?? now) * 1000000;
    private Thrown Range(string text) => Fail(text, "RangeError");
    private Obj TemporalObject(Moment value, Obj? target = null)
    {
        ValidateMoment(value);
        var name = "Temporal." + value.Kind;
        var result = store.Create(target == null ? prototypes[name] : ConstructorPrototype(target, name));
        moments[result] = value;
        return result;
    }

    private void TemporalType(Obj api, string kind)
    {
        string tag = "Temporal." + kind;
        var proto = prototypes[tag] = Create();
        int length = kind switch { "Duration" or "PlainTime" => 0, "Instant" => 1, "PlainDate" or "PlainDateTime" => 3, _ => 2 };
        var ctor = Native(kind, length, (_, _) => throw Fail(kind + " requires new"));
        constructors[ctor] = (target, a) => Normal(TemporalObject(TemporalConstructor(kind, a), target));
        Data(ctor, "prototype", proto, A.None);
        Data(proto, "constructor", ctor);
        Data(api, kind, ctor);
        Data(proto, Sym("toStringTag"), tag, A.Configurable);
        Moment This(object? self) => self is Obj o && moments.TryGetValue(o, out var m) && m.Kind == kind ? m : throw Fail("Expected " + tag);
        Fn(ctor, "from", 1, (_, a) => TemporalObject(ToMoment(kind, Arg(a), Arg(a, 1))));
        if (kind != "PlainMonthDay")
            Fn(ctor, "compare", 2, (_, a) =>
            {
                var first = ToMoment(kind, Arg(a), U);
                var second = ToMoment(kind, Arg(a, 1), U);
                return (double)(kind == "Duration" ? CompareDurations(first, second, Arg(a, 2)) : first.Stamp.CompareTo(second.Stamp));
            });
        if (kind == "Instant")
        {
            Fn(ctor, "fromEpochMilliseconds", 1, (_, a) => TemporalObject(new(kind, Integral(Arg(a)) * 1000000)));
            Fn(ctor, "fromEpochNanoseconds", 1, (_, a) => TemporalObject(new(kind, Epoch(Arg(a)))));
        }
        string[] fields = kind switch
        {
            "Duration" => [.. TimeUnits.Select(u => u + "s"), "sign", "blank"],
            "Instant" => ["epochMilliseconds", "epochNanoseconds"],
            "PlainTime" => TimeFields,
            "PlainMonthDay" => ["calendarId", "monthCode", "day"],
            "PlainYearMonth" => ["calendarId", "era", "eraYear", "year", "month", "monthCode", "daysInMonth", "daysInYear", "monthsInYear", "inLeapYear"],
            "PlainDate" => DateFields,
            "PlainDateTime" => [.. DateFields, .. TimeFields],
            _ => [.. DateFields, .. TimeFields, "epochMilliseconds", "epochNanoseconds", "timeZoneId", "offset", "offsetNanoseconds", "hoursInDay"]
        };
        foreach (var field in fields) Getter(proto, field, (x, _) => TemporalField(This(x), field));
        string methods = kind switch
        {
            "Duration" => "with negated abs add subtract round total",
            "Instant" => "add subtract until since round equals toZonedDateTimeISO",
            "PlainDate" => "with withCalendar add subtract until since equals toPlainDateTime toZonedDateTime toPlainYearMonth toPlainMonthDay",
            "PlainDateTime" => "with withPlainTime withCalendar add subtract until since round equals toZonedDateTime toPlainDate toPlainTime",
            "PlainMonthDay" => "with equals toPlainDate",
            "PlainTime" => "with add subtract until since round equals",
            "PlainYearMonth" => "with add subtract until since equals toPlainDate",
            _ => "with withPlainTime withTimeZone withCalendar add subtract until since round equals startOfDay getTimeZoneTransition toInstant toPlainDate toPlainTime toPlainDateTime"
        };
        foreach (var method in (methods + " toString toJSON toLocaleString").Split(' '))
        {
            int arity = method switch
            {
                "toJSON" or "toString" or "toLocaleString" or "toPlainDateTime" or "toPlainTime" or "toInstant" or "negated" or "abs"
                    or "startOfDay" or "withPlainTime" or "toPlainMonthDay" or "toPlainYearMonth" => 0,
                "toPlainDate" when kind is "ZonedDateTime" or "PlainDateTime" => 0,
                _ => 1
            };
            Fn(proto, method, arity, (x, a) => TemporalMethod(This(x), method, a));
        }
        Fn(proto, "valueOf", 0, (_, _) => throw Fail("Cannot convert Temporal values to numbers"));
    }
}
