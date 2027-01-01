namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static BigInteger FloorDiv(BigInteger n, BigInteger d) => n.Sign < 0 ? (n - d + 1) / d : n / d;
    private static int DayNumber(int year, int month, int day) => (int)YearStart(year) + MonthStart(year, month - 1) + day - 1;
    private static int MonthLength(int y, int m) => m == 12 ? 31 : MonthStart(y, m) - MonthStart(y, m - 1);
    private static int WeekDay(int day) => ((day + 3) % 7 + 7) % 7 + 1;

    private void ValidateMoment(Moment m)
    {
        if (m.Kind == "Duration") return;
        if (m.Kind == "PlainYearMonth")
        {
            if (m.Stamp < (BigInteger)DayNumber(-271821, 4, 1) * DayNs || m.Stamp >= (BigInteger)DayNumber(275760, 10, 1) * DayNs)
                throw Range("Year-month out of range");
        }
        else if (m.Kind is "Instant" or "ZonedDateTime" ? BigInteger.Abs(m.Stamp) > EpochLimit :
            m.Stamp < -EpochLimit - DayNs || m.Stamp >= EpochLimit + DayNs ||
            m.Kind == "PlainDateTime" && m.Stamp == -EpochLimit - DayNs) throw Range("Date out of range");
    }

    private readonly record struct Iso(int Year, int Month, int Day, long Clock)
    {
        internal int Number => DayNumber(Year, Month, Day);
        internal BigInteger Stamp => (BigInteger)Number * DayNs + Clock;
        internal int Field(int unit) => (int)(Clock / Scales[unit] % (unit switch { 4 => 24, 5 or 6 => 60, _ => 1000 }));
        internal string Date => FormattableString.Invariant($"{IsoYear(Year)}-{Month:00}-{Day:00}");
    }

    private static string IsoYear(int year) => year is >= 0 and <= 9999 ? year.ToString("D4", InvariantCulture) :
        (year < 0 ? "-" : "+") + Math.Abs(year).ToString("D6", InvariantCulture);

    private Iso SplitNs(BigInteger stamp)
    {
        if (BigInteger.Abs(stamp) > EpochLimit + DayNs * 400) throw Range("Date out of range");
        int day = (int)FloorDiv(stamp, DayNs);
        var p = Components(day * Day);
        return new((int)p[0], (int)p[1] + 1, (int)p[2], (long)(stamp - (BigInteger)day * DayNs));
    }

    private Iso LocalDate(Moment m) => SplitNs(m.Zone == null ? m.Stamp : m.Stamp + ZoneOffset(m.Zone, m.Stamp));
    private Moment Plain(Moment m, string kind)
    {
        var date = LocalDate(m);
        return kind switch
        {
            "PlainTime" => new(kind, date.Clock),
            "PlainDateTime" => new(kind, date.Stamp, m.Calendar),
            "PlainYearMonth" => new(kind, MonthStartDate(date, m.Calendar).Stamp, m.Calendar),
            "PlainMonthDay" => new(kind, ReferenceDate(date, m.Calendar).Stamp, m.Calendar),
            _ => new(kind, (date with { Clock = 0 }).Stamp, m.Calendar)
        };
    }

    private Iso Regulate(int year, int month, int day, long clock, bool constrain)
    {
        if (year is < -271822 or > 275761 || month <= 0 || day <= 0) throw Range("Invalid date");
        if (constrain) month = Math.Min(month, 12);
        if (month > 12) throw Range("Invalid month");
        int last = MonthLength(year, month);
        if (constrain) day = Math.Min(day, last);
        if (day > last) throw Range("Invalid day");
        return new(year, month, day, clock);
    }

    private object TemporalField(Moment m, string name)
    {
        if (m.Parts is { } p)
        {
            int sign = p.FirstOrDefault(n => !n.IsZero).Sign;
            if (name == "sign") return (double)sign;
            if (name == "blank") return sign == 0;
            return (double)p[Array.IndexOf(TimeUnits, name[..^1])];
        }
        if (name == "epochNanoseconds") return m.Stamp;
        if (name == "epochMilliseconds") return (double)FloorDiv(m.Stamp, 1000000);
        if (name == "timeZoneId") return m.Zone!;
        if (name == "calendarId") return m.Calendar;
        if (name == "offset") return OffsetText(ZoneOffset(m.Zone!, m.Stamp));
        if (name == "offsetNanoseconds") return (double)ZoneOffset(m.Zone!, m.Stamp);
        var d = LocalDate(m);
        int i = Array.IndexOf(TimeUnits, name);
        if (i >= 4) return (double)d.Field(i);
        if (name == "hoursInDay")
        {
            var midnight = (BigInteger)d.Number * DayNs;
            return (double)(StartOfDay(midnight + DayNs, m.Zone!) - StartOfDay(midnight, m.Zone!)) / Scales[4];
        }
        if (name == "dayOfWeek") return (double)WeekDay(d.Number);
        if (name == "daysInWeek") return 7d;
        if (name is "weekOfYear" or "yearOfWeek")
        {
            if (m.Calendar != "iso8601") return U;
            int thursday = d.Number + 4 - WeekDay(d.Number);
            int year = SplitNs((BigInteger)thursday * DayNs).Year;
            return name == "yearOfWeek" ? (double)year : 1d + Math.Floor((thursday - YearStart(year)) / 7);
        }
        if (m.Calendar is not ("iso8601" or "gregory") && CalendarField(m.Calendar, d, name) is { } field) return field;
        return name switch
        {
            "year" => (double)d.Year, "month" => (double)d.Month, "day" => (double)d.Day,
            "monthCode" => "M" + d.Month.ToString("D2", InvariantCulture),
            "daysInMonth" => (double)MonthLength(d.Year, d.Month),
            "dayOfYear" => d.Number - YearStart(d.Year) + 1,
            "daysInYear" => YearStart(d.Year + 1) - YearStart(d.Year),
            "monthsInYear" => 12d,
            "inLeapYear" => MonthLength(d.Year, 2) == 29,
            "eraYear" when m.Calendar == "gregory" => d.Year > 0 ? (double)d.Year : 1d - d.Year,
            "era" when m.Calendar == "gregory" => d.Year > 0 ? "ce" : "bce",
            _ => U
        };
    }
}
