namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static readonly string[] DateOptions = ["weekday", "era", "year", "month", "day", "dayPeriod", "hour", "minute", "second", "fractionalSecondDigits", "timeZoneName"];

    private void DateSettings(IntlState state, Obj? opts, string? defaults)
    {
        var s = state.Settings;
        static string? CalendarOption(string? id) => id?.ToLowerInvariant() switch
        {
            "islamic" => "islamic-tbla",
            "islamicc" => "islamic-civil",
            "iso8601" or "gregory" => id.ToLowerInvariant(),
            string value when SystemCalendar(value) != null => value,
            _ => null
        };
        var keys = state.Tag.Keywords;
        var calendar = CalendarOption(TagOption(opts, "calendar", IsTypeName)) ?? CalendarOption(keys.GetValueOrDefault("ca"));
        s["calendar"] = calendar ?? CalendarName(state.Culture.DateTimeFormat.Calendar);
        s["numberingSystem"] = Numbering(state, opts);
        var twelve = Option(opts, "hour12");
        var hc = keys.GetValueOrDefault("hc");
        var cycle = Choice(opts, "hourCycle", hc is "h11" or "h12" or "h23" or "h24" ? hc : HourCycle(state.Culture), "h11", "h12", "h23", "h24");
        if (twelve != U) cycle = Truth(twelve) ? state.Tag.Language == "ja" ? "h11" : "h12" : "h23";
        state.Cycle = cycle;
        List<string> extensions = [];
        if (calendar != null && calendar == keys.GetValueOrDefault("ca")) extensions.Add("ca-" + calendar);
        if (twelve == U && cycle == hc) extensions.Add("hc-" + cycle);
        if (state.Text("numberingSystem") == keys.GetValueOrDefault("nu")) extensions.Add("nu-" + state.Text("numberingSystem"));
        if (extensions.Count > 0) s["locale"] = state.Text("locale").Split("-u-")[0] + "-u-" + string.Join("-", extensions);
        var timeZone = Option(opts, "timeZone");
        state.ZoneProvided = timeZone != U;
        string zone = timeZone == U ? LocalZone() : ZoneId(Str(timeZone), true);
        s["timeZone"] = zone;
        foreach (var key in DateOptions)
        {
            if (key == "fractionalSecondDigits")
            {
                int digits = Bounded(Option(opts, key), 1, 3, 0);
                if (digits != 0) s[key] = (double)digits;
                continue;
            }
            string[] values = key switch
            {
                "weekday" or "era" or "dayPeriod" => ["narrow", "short", "long"],
                "timeZoneName" => ["short", "long", "shortOffset", "longOffset", "shortGeneric", "longGeneric"],
                "month" => ["numeric", "2-digit", "narrow", "short", "long"],
                _ => ["numeric", "2-digit"]
            };
            var value = Choice(opts, key, "", values);
            if (value.Length != 0) s[key] = value;
        }
        Choice(opts, "formatMatcher", "best fit", "basic", "best fit");
        var dateStyle = Choice(opts, "dateStyle", "", "full", "long", "medium", "short");
        var timeStyle = Choice(opts, "timeStyle", "", "full", "long", "medium", "short");
        if (dateStyle != "" || timeStyle != "")
        {
            if (DateOptions.Any(s.ContainsKey) || defaults == "toLocaleTimeString" && dateStyle != "" ||
                defaults == "toLocaleDateString" && timeStyle != "") throw Fail("Incompatible date formatting options");
            if (dateStyle != "") s["dateStyle"] = dateStyle;
            if (timeStyle != "") s["timeStyle"] = timeStyle;
        }
        else
        {
            bool date = defaults != "toLocaleTimeString";
            bool time = defaults != "toLocaleDateString";
            if (!(date && s.Keys.Any(k => k is "weekday" or "year" or "month" or "day") ||
                time && s.Keys.Any(k => k is "dayPeriod" or "hour" or "minute" or "second" or "fractionalSecondDigits")))
            {
                state.DefaultFields = true;
                if (date) s["year"] = s["month"] = s["day"] = "numeric";
                if (time && defaults != null) { s["hour"] = "numeric"; s["minute"] = s["second"] = "2-digit"; }
            }
        }
        if (s.ContainsKey("hour") || timeStyle != "")
        {
            s["hourCycle"] = cycle;
            s["hour12"] = cycle is "h11" or "h12";
        }
    }
}
