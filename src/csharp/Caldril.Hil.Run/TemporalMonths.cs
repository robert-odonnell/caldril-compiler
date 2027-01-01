namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // A year carries the month code with it. Only then count months by
    // ordinal position, including any intercalary month crossed on the way.
    private Iso ShiftMonths(string id, Iso d, int years, int months, bool constrain)
    {
        var cal = SystemCalendar(id) ?? throw Range("Calendar data unavailable");
        var year = (int)(double)CalendarField(id, d, "year")! + years;
        var code = (string)CalendarField(id, d, "monthCode")!;
        var day = (int)(double)CalendarField(id, d, "day")!;
        int month = MonthOrdinal(id, year, code, constrain);
        try
        {
            var date = cal.AddMonths(cal.ToDateTime(year, month, 1, 0, 0, 0, 0), months);
            return CalendarDate(id, cal.GetYear(date), cal.GetMonth(date), day, d.Clock, constrain);
        }
        catch (ArgumentException) { throw Range("Calendar data unavailable"); }
    }

    private int CalendarDistance(string id, Iso a, Iso b, int unit)
    {
        var cal = SystemCalendar(id) ?? throw Range("Calendar data unavailable");
        var first = (int)(double)CalendarField(id, a, "year")!;
        var last = (int)(double)CalendarField(id, b, "year")!;
        if (unit == 0) return last - first;
        int months = (int)(double)CalendarField(id, b, "month")! - (int)(double)CalendarField(id, a, "month")!;
        for (int year = Math.Min(first, last); year < Math.Max(first, last); year++)
        {
            Tick();
            months += Math.Sign(last - first) * cal.GetMonthsInYear(year);
        }
        return months;
    }
}
