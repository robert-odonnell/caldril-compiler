namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private object? TemporalMethod(Moment m, string method, object?[] args)
    {
        var first = Arg(args);
        var second = Arg(args, 1);
        if (method == "toLocaleString") return TemporalLocale(m, first, second);
        if (method is "toJSON" or "toString") return TemporalText(m, method == "toString" ? first : U);
        if (m.Parts != null) return DurationAction(m, method, first);
        switch (method)
        {
            case "equals":
                var other = ToMoment(m.Kind, first, U);
                return m == other;
            case "since": case "until": return TemporalObject(Until(m, first, second, method == "since"));
            case "round": return TemporalObject(RoundTime(m, first));
            case "add": case "subtract":
                var p = ToDuration(first).Parts!;
                bool constrain = m.Kind is "Instant" or "PlainTime" || Constrain(Options(second));
                return TemporalObject(AddParts(m, method == "add" ? p : p.Select(n => -n).ToArray(), constrain));
            case "with":
                var input = Require(first);
                if (moments.TryGetValue(input, out var fields) && fields.Kind is not ("Duration" or "Instant") ||
                    Get(input, "calendar") != U || Get(input, "timeZone") != U) throw Fail("Cannot replace calendar or time zone");
                return TemporalObject(Bag(m.Kind, input, m, second));
            case "withCalendar":
                if (first == U) throw Fail("Missing calendar");
                return TemporalObject(m with { Calendar = CalendarId(first) });
            case "withTimeZone": return TemporalObject(m with { Zone = ZoneId(first) });
            case "toZonedDateTimeISO": return TemporalObject(new("ZonedDateTime", m.Stamp, Zone: ZoneId(first)));
            case "toZonedDateTime":
                string zone;
                var local = m.Stamp;
                bool start = m.Kind == "PlainDate";
                string how = "compatible";
                if (m.Kind == "PlainDate" && first is Obj obj && Get(obj, "timeZone") is var id && id != U)
                {
                    zone = ZoneId(id);
                    if (Get(obj, "plainTime") is var value && value != U)
                    {
                        start = false;
                        local += ToMoment("PlainTime", value, U).Stamp;
                    }
                }
                else zone = ZoneId(first);
                if (m.Kind == "PlainDateTime") how = Disambiguation(Options(second));
                return TemporalObject(new("ZonedDateTime", start ? StartOfDay(local, zone) : InZone(local, zone, how), m.Calendar, zone));
            case "getTimeZoneTransition": return Transition(m, first);
            case "toInstant": return TemporalObject(new("Instant", m.Stamp));
            case "toPlainDate" when m.Kind is "PlainYearMonth" or "PlainMonthDay":
                return TemporalObject(CompleteDate(m, Require(first)));
            case "startOfDay": case "withPlainTime": case "toPlainDateTime" when m.Kind == "PlainDate":
                var time = first == U || method == "startOfDay" ? 0 : ToMoment("PlainTime", first, U).Stamp;
                var stamp = (BigInteger)LocalDate(m).Number * DayNs + time;
                if (m.Zone != null) return TemporalObject(m with
                {
                    Stamp = first == U || method == "startOfDay" ? StartOfDay(stamp, m.Zone) : InZone(stamp, m.Zone)
                });
                return TemporalObject(new("PlainDateTime", stamp, m.Calendar));
            default: return TemporalObject(Plain(m, method[2..]));
        }
    }
}
