namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private object TemporalLocale(Moment m, object? locales, object? options)
    {
        if (m.Kind == "Duration")
            return FormatOutput(DurationParts(PrepareFormat("DurationFormat", locales, options), m.Parts!), false);
        var state = PrepareFormat("DateTimeFormat", locales, options);
        if (m.Kind == "PlainTime" && state.Settings.ContainsKey("dateStyle") ||
            m.Kind is "PlainDate" or "PlainYearMonth" or "PlainMonthDay" && state.Settings.ContainsKey("timeStyle"))
            throw Fail("Incompatible style for " + m.Kind);
        if (m.Zone != null)
        {
            if (state.ZoneProvided) throw Fail("ZonedDateTime already has a time zone");
            state.Settings["timeZone"] = m.Zone;
            if (state.DefaultFields) state.Settings["timeZoneName"] = "short";
        }
        CheckCalendar(state, m);
        if (m.Kind == "Instant") m = m with { Zone = state.Text("timeZone") };
        return FormatOutput(FormatDate(state, m), false);
    }

    private void CheckCalendar(IntlState state, Moment m)
    {
        if ((m.Calendar != "iso8601" || m.Kind is "PlainYearMonth" or "PlainMonthDay") &&
            m.Calendar != state.Text("calendar")) throw Range("Incompatible calendar");
    }

    private List<Piece> DatePieces(IntlState state, object? input)
    {
        var zone = state.Text("timeZone");
        Moment moment;
        if (input is Obj obj && moments.TryGetValue(obj, out var temporal))
        {
            if (temporal.Kind is "ZonedDateTime" or "Duration") throw Fail("Incompatible Temporal value");
            CheckCalendar(state, temporal);
            moment = temporal.Kind == "Instant" ? temporal with { Zone = zone } : temporal;
        }
        else
        {
            var ms = input == U ? host?.Now?.Invoke() ?? now : Clip(Num(input));
            if (!double.IsFinite(ms)) throw Range("Invalid date");
            moment = new("Date", new BigInteger(ms) * 1000000, Zone: zone);
        }
        return FormatDate(state, moment);
    }

    private List<Piece> FormatDate(IntlState state, Moment moment)
    {
        var settings = state.Settings;
        var zone = state.Text("timeZone");
        var date = LocalDate(moment);
        var info = state.Culture.DateTimeFormat;
        List<Piece> pieces = [];
        string Two(int n) => LocalDigits(state, n.ToString("D2", InvariantCulture));
        string Numeric(int n, string width) => width == "2-digit" ? Two(n % 100) : LocalDigits(state, n.ToString(InvariantCulture));
        void Literal(string text)
        {
            if (pieces.Count > 0 && pieces[^1].Type == "literal") pieces[^1] = new("literal", pieces[^1].Value + text);
            else pieces.Add(new("literal", text));
        }
        string Width(string key) => state.Text(key);
        string ds = Width("dateStyle"), ts = Width("timeStyle");
        var month = ds switch { "short" => "numeric", "medium" => "short", "full" or "long" => "long", _ => Width("month") };
        string day = ds.Length > 0 ? "numeric" : Width("day");
        string year = ds == "short" && state.Tag.Language == "en" ? "2-digit" : ds.Length > 0 ? "numeric" : Width("year");
        string weekday = ds == "full" ? "long" : Width("weekday");
        string hour = ts.Length > 0 ? "numeric" : Width("hour");
        string minute = ts.Length > 0 ? "2-digit" : Width("minute");
        string second = ts is "full" or "long" or "medium" ? "2-digit" : Width("second");
        bool temporalClock = state.DefaultFields && moment.Kind is "PlainTime" or "PlainDateTime" or "ZonedDateTime" or "Instant";
        if (temporalClock)
        {
            hour = "numeric";
            minute = second = "2-digit";
        }
        bool twelve = state.Cycle is "h11" or "h12";
        bool dateOnly = moment.Kind is "PlainDate" or "PlainYearMonth" or "PlainMonthDay";
        if (moment.Kind == "PlainTime")
        {
            if (hour == "" && minute == "" && second == "" && !settings.ContainsKey("fractionalSecondDigits") && !settings.ContainsKey("dayPeriod"))
                throw Fail("No time fields");
            month = day = year = weekday = "";
        }
        if (dateOnly)
        {
            ts = "";
            hour = minute = second = "";
            if (moment.Kind == "PlainYearMonth") day = weekday = "";
            if (moment.Kind == "PlainMonthDay") year = weekday = "";
            if (day == "" && month == "" && year == "" && weekday == "") throw Fail("No date fields");
        }
        int y = date.Year, m = date.Month, d = date.Day;
        if (state.Text("calendar") is not ("iso8601" or "gregory") && SystemCalendar(state.Text("calendar")) is { } calendar)
        {
            var wall = SystemDate(date.Stamp);
            if (wall < calendar.MinSupportedDateTime || wall > calendar.MaxSupportedDateTime) throw Range("Date outside calendar data");
            y = calendar.GetYear(wall);
            m = calendar.GetMonth(wall);
            d = calendar.GetDayOfMonth(wall);
        }
        if (weekday != "")
        {
            var dow = (DayOfWeek)(WeekDay(date.Number) % 7);
            string label = weekday == "short" ? info.GetAbbreviatedDayName(dow) : info.GetDayName(dow);
            pieces.Add(new("weekday", weekday == "narrow" ? StringInfo.GetNextTextElement(label) : label));
        }
        bool word = month is "long" or "short" or "narrow";
        var order = info.ShortDatePattern.Where(c => c is 'y' or 'M' or 'd').Distinct();
        foreach (char field in order)
        {
            string key = field switch { 'y' => "year", 'M' => "month", _ => "day" };
            string width = field switch { 'y' => year, 'M' => month, _ => day };
            if (width == "") continue;
            if (pieces.Count > 0)
                Literal(pieces[^1].Type == "weekday" ? ", " : !word ? info.DateSeparator :
                    field == 'y' && state.Tag.Language == "en" && pieces[^1].Type == "day" ? ", " : " ");
            string value = field switch
            {
                'y' => Numeric(y <= 0 ? 1 - y : y, year),
                'M' when word => width == "short" ? info.GetAbbreviatedMonthName(m) : info.GetMonthName(m),
                'M' => Numeric(m, month),
                _ => Numeric(d, day)
            };
            pieces.Add(new(key, width == "narrow" ? StringInfo.GetNextTextElement(value) : value));
        }
        if (settings.ContainsKey("era") && moment.Kind is not ("PlainTime" or "PlainMonthDay"))
        {
            if (pieces.Count > 0) Literal(" ");
            pieces.Add(new("era", y > 0 ? info.GetAbbreviatedEraName(Calendar.CurrentEra) : "BC"));
        }
        bool clock = false;
        foreach (var (key, width, index) in new[] { ("hour", hour, 4), ("minute", minute, 5), ("second", second, 6) })
        {
            if (width == "") continue;
            if (pieces.Count > 0) Literal(clock ? info.TimeSeparator : ", ");
            int n = date.Field(index);
            if (key == "hour") n = state.Cycle switch
            {
                "h11" => n % 12, "h12" => (n + 11) % 12 + 1, "h24" when n == 0 => 24, _ => n
            };
            pieces.Add(new(key, Numeric(n, clock || key == "minute" && second != "" || key == "hour" && !twelve && minute != "" ? "2-digit" : width)));
            clock = true;
        }
        if (!dateOnly && state.Number("fractionalSecondDigits") is > 0 and var digits)
        {
            if (clock) Literal(state.Culture.NumberFormat.NumberDecimalSeparator);
            pieces.Add(new("fractionalSecond", LocalDigits(state, Fraction(date.Clock, digits)[1..])));
        }
        if (twelve && hour != "" || !dateOnly && settings.ContainsKey("dayPeriod"))
        {
            if (pieces.Count > 0) Literal(" ");
            pieces.Add(new("dayPeriod", date.Field(4) < 12 ? info.AMDesignator : info.PMDesignator));
        }
        if (moment.Zone != null && (settings.ContainsKey("timeZoneName") || ts is "full" or "long"))
        {
            if (pieces.Count > 0) Literal(" ");
            var offset = ZoneOffset(zone, moment.Stamp);
            pieces.Add(new("timeZoneName", offset == 0 ? "UTC" : "GMT" + OffsetText(offset)));
        }
        return pieces;
    }
}
