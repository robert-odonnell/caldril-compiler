namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static bool GregorianMonths(string calendar) => calendar is "iso8601" or "gregory" or "roc" or "buddhist" or "japanese";
    private static int YearOffset(string calendar) => calendar switch { "buddhist" => 543, "roc" => -1911, _ => 0 };
    private static bool HasEra(string calendar) => calendar is not ("iso8601" or "chinese" or "dangi");

    private int ExtendedYear(string calendar, string era, int year) => (calendar, era) switch
    {
        ("gregory" or "japanese", "ce" or "ad") or ("roc", "roc") or ("buddhist", "be") or ("hebrew" or "coptic", "am")
            or ("persian", "ap") or ("indian", "shaka") or ("ethioaa", "aa") or ("ethiopic", "am") => year,
        ("gregory" or "japanese", "bce" or "bc") or ("roc", "broc") => 1 - year,
        ("ethiopic", "aa") => year - 5500,
        ("japanese", "meiji") => year + 1867,
        ("japanese", "taisho") => year + 1911,
        ("japanese", "showa") => year + 1925,
        ("japanese", "heisei") => year + 1988,
        ("japanese", "reiwa") => year + 2018,
        (_, "ah") when calendar.StartsWith("islamic-", StringComparison.Ordinal) => year,
        (_, "bh") when calendar.StartsWith("islamic-", StringComparison.Ordinal) => 1 - year,
        _ => throw Range("Invalid era")
    };

    // HebrewCalendar numbers the two Adars in order. The inserted month
    // has code M05L in Temporal and precedes the regular Adar, M06.
    private static int LeapMonth(string id, Calendar cal, int year) =>
        id == "hebrew" ? cal.IsLeapYear(year) ? 6 : 0 : cal.GetLeapMonth(year);

    private int MonthOrdinal(string id, int year, string code, bool constrain)
    {
        int month = (code[1] - '0') * 10 + code[2] - '0';
        bool intercalary = code.Length == 4;
        if (month < 1 || month > 12) throw Range("Invalid month code");
        if (id is not ("hebrew" or "chinese" or "dangi"))
            return intercalary ? throw Range("Unexpected leap month") : month;
        int leap;
        try { leap = LeapMonth(id, SystemCalendar(id)!, year); }
        catch (ArgumentException) { throw Range("Calendar data unavailable"); }
        if (intercalary)
        {
            if (id == "hebrew" && month != 5 || !constrain && leap != month + 1) throw Range("Invalid leap month");
            if (leap == month + 1 || id == "hebrew") return month + 1;
        }
        return leap != 0 && month >= leap ? month + 1 : month;
    }
}
