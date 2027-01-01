namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Iso MonthStartDate(Iso date, string id)
    {
        if (GregorianMonths(id)) return date with { Day = 1, Clock = 0 };
        int ordinal = (int)(double)CalendarField(id, date, "day")!;
        return SplitNs((BigInteger)(date.Number - ordinal + 1) * DayNs);
    }

    private Iso ReferenceDate(Iso date, string id)
    {
        if (GregorianMonths(id)) return date with { Year = 1972, Clock = 0 };
        var code = (string)CalendarField(id, date, "monthCode")!;
        int day = (int)(double)CalendarField(id, date, "day")!;
        return ReferenceDate(id, code, day, false);
    }

    // A month and day refer to the last occurrence up to the end of 1972,
    // falling forward when a leap month does not occur in the earlier window.
    private Iso ReferenceDate(string id, string code, int day, bool constrain)
    {
        if (GregorianMonths(id)) return Regulate(1972, MonthOrdinal(id, 1972, code, constrain), day, 0, constrain);
        var cal = SystemCalendar(id) ?? throw Range("Calendar data unavailable");
        if (id is "chinese" or "dangi") return LunarReference(cal, id, code, day, constrain);
        var end = new DateTime(1972, 12, 31);
        int pivot = cal.GetYear(end);
        int first = cal.GetYear(cal.MinSupportedDateTime.Year >= 1900 ? cal.MinSupportedDateTime : new DateTime(1900, 1, 1));
        int last = cal.GetYear(new DateTime(2035, 12, 31));
        Iso? fallback = null, future = null;
        int best = 0;
        foreach (int year in Enumerable.Range(first, pivot - first + 1).Reverse().Concat(Enumerable.Range(pivot, last - pivot + 1)))
        {
            Tick();
            int month;
            try { month = MonthOrdinal(id, year, code, false); }
            catch (Thrown) { continue; }
            int days = cal.GetDaysInMonth(year, month);
            var d = cal.ToDateTime(year, month, Math.Min(day, days), 0, 0, 0, 0);
            if (d > end && year == pivot)
            {
                if (days >= day) future = new(d.Year, d.Month, d.Day, 0);
                continue;
            }
            if (year > pivot && future != null) return future.Value;
            if (days >= day) return new(d.Year, d.Month, d.Day, 0);
            if (days > best)
            {
                best = days;
                fallback = new(d.Year, d.Month, d.Day, 0);
            }
        }
        if (future != null) return future.Value;
        if (constrain && fallback.HasValue) return fallback.Value;
        throw Range("No matching month and day");
    }

    // NonISOMonthDayToISOReferenceDate, table 6. The reference year is
    // an ISO year. Two different lunar years can overlap it.
    private Iso LunarReference(Calendar cal, string id, string code, int day, bool constrain)
    {
        if (day > 30 && !constrain) throw Range("Invalid lunar day");
        day = Math.Min(day, 30);
        int month = (code[1] - '0') * 10 + code[2] - '0';
        if (month is < 1 or > 12) throw Range("Invalid month code");
        int[] common = [1970, 1972, id == "dangi" ? 1968 : 1966, 1970, 1972, 1971, 1972, 1971, 1972, 1972, 1970, 1972];
        int[] leap = [0, 1947, 1966, 1963, 1971, 1960, 1968, 1957, 2014, 1984, day <= 10 ? 2033 : 2034, 0];
        int[] longLeap = [0, 0, 1955, 1944, 1952, 1941, 1938, 0, 0, 0, 0, 0];
        int iso = code.Length == 4 ? (day == 30 ? longLeap : leap)[month - 1] : 0;
        if (iso == 0)
        {
            if (code.Length == 4 && !constrain) throw Range("No lunar reference date");
            code = code[..3];
            iso = day == 30 ? common[month - 1] : 1972;
        }
        for (int year = iso; year >= iso - 1; year--)
        {
            int ordinal;
            try { ordinal = MonthOrdinal(id, year, code, false); }
            catch (Thrown) { continue; }
            if (cal.GetDaysInMonth(year, ordinal) < day) continue;
            var date = cal.ToDateTime(year, ordinal, day, 0, 0, 0, 0);
            if (date.Year == iso) return new(date.Year, date.Month, date.Day, 0);
        }
        throw Range("No matching lunar date in calendar data");
    }

    private Moment CompleteDate(Moment m, Obj fields)
    {
        bool md = m.Kind == "PlainMonthDay";
        int year, day;
        if (md)
        {
            object? era = HasEra(m.Calendar) ? Get(fields, "era") : U;
            object? eraYear = HasEra(m.Calendar) ? Get(fields, "eraYear") : U;
            var given = Get(fields, "year");
            if ((era == U) != (eraYear == U) || given == U && era == U) throw Fail("Expected year");
            year = era == U ? Component(given) : ExtendedYear(m.Calendar, Str(era), Component(eraYear));
            if (era != U && given != U && Component(given) != year) throw Range("Inconsistent year");
            day = (int)(double)TemporalField(m, "day");
        }
        else
        {
            var given = Get(fields, "day");
            if (given == U) throw Fail("Expected day");
            day = Component(given, true);
            year = (int)(double)TemporalField(m, "year");
        }
        int month = MonthOrdinal(m.Calendar, year, (string)TemporalField(m, "monthCode"), true);
        return new("PlainDate", CalendarDate(m.Calendar, year, month, day, 0, true).Stamp, m.Calendar);
    }
}
