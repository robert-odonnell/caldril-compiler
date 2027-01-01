namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private string CalendarId(object? value, bool identifierOnly = false)
    {
        if (value == U) return "iso8601";
        if (!identifierOnly && value is Obj obj && moments.TryGetValue(obj, out var other) && other.Kind is not ("PlainTime" or "Duration" or "Instant"))
            return other.Calendar;
        if (value is not string name) throw Fail("Expected a calendar identifier");
        if (!identifierOnly && name.Length > 0 && (char.IsAsciiDigit(name[0]) || name[0] is '+' or '-' or 'T' or 't'))
        {
            var main = name.Split('[')[0];
            string kind = MonthDayPattern().IsMatch(main) ? "PlainMonthDay" :
                CalendarPattern().Match(main) is { Success: true } date && !date.Groups[4].Success ? "PlainYearMonth" : "ZonedDateTime";
            try { return ParseDateText(name, kind).Calendar; }
            catch (Thrown) { return ParseDateText(name, "CalendarTime").Calendar; }
        }
        if (name.Any(c => c > 127)) throw Range("Invalid calendar");
        return name.ToLowerInvariant() switch
        {
            "islamicc" => "islamic-civil",
            "ethiopic-amete-alem" => "ethioaa",
            "iso8601" or "gregory" or "hebrew" or "japanese" or "persian" or "buddhist" or "roc" or "chinese" or "dangi"
                or "islamic-civil" or "islamic-tbla" or "islamic-umalqura"
                or "indian" or "coptic" or "ethiopic" or "ethioaa" => name.ToLowerInvariant(),
            _ => throw Range("Unknown calendar")
        };
    }

    private static Calendar? SystemCalendar(string id) => id switch
    {
        "hebrew" => new HebrewCalendar(),
        "buddhist" => new ThaiBuddhistCalendar(),
        "roc" => new TaiwanCalendar(),
        "japanese" => new JapaneseCalendar(),
        "persian" => new PersianCalendar(),
        "chinese" => new ChineseLunisolarCalendar(),
        "dangi" => new KoreanLunisolarCalendar(),
        "islamic-umalqura" => new UmAlQuraCalendar(),
        "islamic-tbla" => new HijriCalendar { HijriAdjustment = 0 },
        "islamic-civil" => new HijriCalendar { HijriAdjustment = -1 },
        _ => null
    };

    private object? CalendarField(string id, Iso d, string name)
    {
        if (GregorianMonths(id))
        {
            int extended = d.Year + YearOffset(id);
            if (name == "year") return (double)extended;
            if (name is not ("era" or "eraYear")) return null;
            if (id == "buddhist") return name == "era" ? "be" : (double)extended;
            if (id == "roc") return name == "era" ? extended >= 1 ? "roc" : "broc" : extended >= 1 ? (double)extended : 1d - extended;
            if (d.Year < 1873) return name == "era" ? d.Year > 0 ? "ce" : "bce" : d.Year > 0 ? (double)d.Year : 1d - d.Year;
            if (d.Year > 9999) return name == "era" ? "reiwa" : d.Year - 2018d;
        }
        var cal = SystemCalendar(id);
        if (cal == null) throw Range("Calendar data unavailable");
        var date = SystemDate(d.Stamp);
        if (d.Year is < 1 or > 9999 || date < cal.MinSupportedDateTime || date > cal.MaxSupportedDateTime)
            throw Range("Date outside calendar data");
        var year = cal.GetYear(date);
        var era = cal.GetEra(date);
        var month = cal.GetMonth(date);
        int leap = LeapMonth(id, cal, year);
        int code = leap > 0 && month >= leap ? month - 1 : month;
        return name switch
        {
            "year" => id == "japanese" ? (double)d.Year : (double)year,
            "month" => (double)month, "day" => (double)cal.GetDayOfMonth(date),
            "monthCode" => "M" + code.ToString("D2", InvariantCulture) + (month == leap ? "L" : ""),
            "dayOfYear" => (double)cal.GetDayOfYear(date), "daysInYear" => (double)cal.GetDaysInYear(year, era),
            "monthsInYear" => (double)cal.GetMonthsInYear(year, era), "daysInMonth" => (double)cal.GetDaysInMonth(year, month, era),
            "inLeapYear" => cal.IsLeapYear(year, era),
            "era" => id switch
            {
                "japanese" => era switch { 1 => "meiji", 2 => "taisho", 3 => "showa", 4 => "heisei", _ => "reiwa" },
                "buddhist" => "be", "roc" => "roc", "persian" => "ap", "hebrew" => "am",
                "chinese" or "dangi" => U, _ => "ah"
            },
            "eraYear" => id is "chinese" or "dangi" ? U : (double)year,
            _ => null
        };
    }

    private Iso CalendarDate(string calendar, int y, int month, int day, long time, bool constrain)
    {
        if (GregorianMonths(calendar)) return Regulate(y - YearOffset(calendar), month, day, time, constrain);
        var cal = SystemCalendar(calendar) ?? throw Range("Calendar data unavailable");
        try
        {
            if (constrain)
            {
                month = Math.Min(month, cal.GetMonthsInYear(y));
                day = Math.Min(day, cal.GetDaysInMonth(y, month));
            }
            var date = cal.ToDateTime(y, month, day, 0, 0, 0, 0);
            return new(date.Year, date.Month, date.Day, time);
        }
        catch (ArgumentException) { throw Range("Invalid calendar date"); }
    }
}
