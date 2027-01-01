namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static readonly string[] SimpleUnits = ("acre bit byte celsius centimeter day degree fahrenheit fluid-ounce foot gallon " +
        "gigabit gigabyte gram hectare hour inch kilobit kilobyte kilogram kilometer liter megabit megabyte meter microsecond mile " +
        "mile-scandinavian milliliter millimeter millisecond minute month nanosecond ounce percent petabyte pound second stone " +
        "terabit terabyte week yard year").Split(' ');

    private static string CalendarName(Calendar calendar) => calendar switch
    {
        HebrewCalendar => "hebrew", ThaiBuddhistCalendar => "buddhist", PersianCalendar => "persian",
        TaiwanCalendar => "roc", JapaneseCalendar => "japanese", ChineseLunisolarCalendar => "chinese",
        KoreanLunisolarCalendar => "dangi", HijriCalendar => "islamic-civil", UmAlQuraCalendar => "islamic-umalqura",
        _ => "gregory"
    };

    // ECMA-402, Numbering systems with simple digit mappings. Each row
    // starts at zero, including the systems outside the basic plane.
    private static readonly Dictionary<string, int> ZeroDigits = new(StringComparer.Ordinal)
    {
        ["adlm"] = 0x1E950, ["ahom"] = 0x11730, ["arab"] = 0x0660, ["arabext"] = 0x06F0,
        ["bali"] = 0x1B50, ["beng"] = 0x09E6, ["bhks"] = 0x11C50, ["brah"] = 0x11066,
        ["cakm"] = 0x11136, ["cham"] = 0xAA50, ["deva"] = 0x0966, ["diak"] = 0x11950,
        ["fullwide"] = 0xFF10, ["gara"] = 0x10D40, ["gong"] = 0x11DA0, ["gonm"] = 0x11D50,
        ["gujr"] = 0x0AE6, ["gukh"] = 0x16130, ["guru"] = 0x0A66, ["hmng"] = 0x16B50,
        ["hmnp"] = 0x1E140, ["java"] = 0xA9D0, ["kali"] = 0xA900, ["kawi"] = 0x11F50,
        ["khmr"] = 0x17E0, ["knda"] = 0x0CE6, ["krai"] = 0x16D70, ["lana"] = 0x1A80,
        ["lanatham"] = 0x1A90, ["laoo"] = 0x0ED0, ["latn"] = 0x0030, ["lepc"] = 0x1C40,
        ["limb"] = 0x1946, ["mathbold"] = 0x1D7CE, ["mathdbl"] = 0x1D7D8, ["mathmono"] = 0x1D7F6,
        ["mathsanb"] = 0x1D7EC, ["mathsans"] = 0x1D7E2, ["mlym"] = 0x0D66, ["modi"] = 0x11650,
        ["mong"] = 0x1810, ["mroo"] = 0x16A60, ["mtei"] = 0xABF0, ["mymr"] = 0x1040,
        ["mymrepka"] = 0x116DA, ["mymrpao"] = 0x116D0, ["mymrshan"] = 0x1090, ["mymrtlng"] = 0xA9F0,
        ["nagm"] = 0x1E4F0, ["newa"] = 0x11450, ["nkoo"] = 0x07C0, ["olck"] = 0x1C50,
        ["onao"] = 0x1E5F1, ["orya"] = 0x0B66, ["osma"] = 0x104A0, ["outlined"] = 0x1CCF0,
        ["rohg"] = 0x10D30, ["saur"] = 0xA8D0, ["segment"] = 0x1FBF0, ["shrd"] = 0x111D0,
        ["sind"] = 0x112F0, ["sinh"] = 0x0DE6, ["sora"] = 0x110F0, ["sund"] = 0x1BB0,
        ["sunu"] = 0x11BF0, ["takr"] = 0x116C0, ["talu"] = 0x19D0, ["tamldec"] = 0x0BE6,
        ["telu"] = 0x0C66, ["thai"] = 0x0E50, ["tibt"] = 0x0F20, ["tirh"] = 0x114D0,
        ["tnsa"] = 0x16AC0, ["tols"] = 0x11DE0, ["vaii"] = 0xA620, ["wara"] = 0x118E0,
        ["wcho"] = 0x1E2F0,
    };

    private static string NativeNumbering(CultureInfo culture)
    {
        int zero = char.ConvertToUtf32(culture.NumberFormat.NativeDigits[0], 0);
        return ZeroDigits.FirstOrDefault(pair => pair.Value == zero).Key ?? "latn";
    }

    private string Numbering(IntlState state, Obj? options)
    {
        var requested = TagOption(options, "numberingSystem", IsTypeName)?.ToLowerInvariant();
        var extension = state.Tag.Keywords.GetValueOrDefault("nu");
        if (requested == null || !ZeroDigits.ContainsKey(requested)) requested = extension;
        if (requested == null || !ZeroDigits.ContainsKey(requested)) return NativeNumbering(state.Culture);
        if (requested == extension) state.Settings["locale"] = state.Text("locale") + "-u-nu-" + requested;
        return requested;
    }

    private static string HourCycle(CultureInfo c) => c.DateTimeFormat.ShortTimePattern.Contains('h') ? "h12" : "h23";

    private IEnumerable<string> Supported(string key) => key switch
    {
        "calendar" => GetCultures(CultureTypes.SpecificCultures).SelectMany(c => c.OptionalCalendars.Select(CalendarName)).Concat(["iso8601", "chinese", "dangi", "islamic-tbla", "islamic-civil"]),
        "collation" => GetCultures(CultureTypes.SpecificCultures).Where(c => c.CompareInfo.Name.Contains('_')).Select(c => c.CompareInfo.Name.Split('_')[1]),
        "currency" => Currencies.Value.Keys,
        "numberingSystem" => ZeroDigits.Keys,
        "timeZone" => ZoneNames.Value.Keys.Where(id => id != "UTC"),
        "unit" => SimpleUnits,
        _ => throw Range("Unknown set of locale values")
    };

    private static IEnumerable<RegionInfo> Regions()
    {
        foreach (var c in GetCultures(CultureTypes.SpecificCultures))
        {
            RegionInfo region;
            try { region = new RegionInfo(c.Name); }
            catch (ArgumentException) { continue; }
            yield return region;
        }
    }

    private void InstallLocale(Obj proto, Func<object?, IntlState> read)
    {
        Fn(proto, "toString", 0, (x, _) => read(x).Tag.Name);
        Getter(proto, "baseName", (x, _) => read(x).Tag.BaseName);
        Getter(proto, "language", (x, _) => read(x).Tag.Language);
        Getter(proto, "script", (x, _) => read(x).Tag.Script ?? U);
        Getter(proto, "region", (x, _) => read(x).Tag.Region ?? U);
        Getter(proto, "variants", (x, _) => read(x).Tag.Variants is { Count: > 0 } set ? string.Join("-", set) : U);
        foreach (var (option, key) in UnicodeOptions)
            Getter(proto, option, (x, _) =>
            {
                var value = read(x).Tag.Keywords.GetValueOrDefault(key);
                if (key == "kn") return value == "true";
                return value == "true" ? "" : value ?? U;
            });
        foreach (var method in new[] { "maximize", "minimize" })
            Fn(proto, method, 0, (x, _) =>
            {
                var state = read(x);
                var tag = ParseTag(state.Tag.Name);
                if (BestCulture(tag.Language) != null)
                {
                    var culture = CreateSpecificCulture(tag.Language);
                    var region = culture.Name.Split('-').LastOrDefault(IsRegion);
                    var script = culture.Name.Split('-').FirstOrDefault(IsScriptName);
                    if (method == "maximize") { tag.Region ??= region; tag.Script ??= script; }
                    else
                    {
                        if (tag.Region == region) tag.Region = null;
                        if (tag.Script == script) tag.Script = null;
                    }
                }
                var obj = Create("Intl.Locale");
                formats[obj] = new("Locale", tag, CultureFor(tag.BaseName));
                return obj;
            });
        foreach (var (method, key) in new[] { ("getCalendars", "ca"), ("getCollations", "co"), ("getHourCycles", "hc"), ("getNumberingSystems", "nu") })
            Fn(proto, method, 0, (x, _) =>
            {
                var state = read(x);
                if (state.Tag.Keywords.TryGetValue(key, out var value)) return ArrayOf([value == "true" ? "" : value]);
                return key switch
                {
                    "ca" => ArrayOf(state.Culture.OptionalCalendars.Select(CalendarName).Distinct()),
                    "hc" => ArrayOf([HourCycle(state.Culture)]),
                    "nu" => ArrayOf([NativeNumbering(state.Culture)]),
                    _ => ArrayOf([])
                };
            });
        Fn(proto, "getTimeZones", 0, (x, _) =>
        {
            var region = read(x).Tag.Region;
            if (region == null) return U;
            return ArrayOf(ZoneNames.Value.Keys.Where(id => TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var win) &&
                TimeZoneInfo.TryConvertWindowsIdToIanaId(win, region, out var mapped) && id == mapped &&
                TimeZoneInfo.TryConvertWindowsIdToIanaId(win, out var generic) && mapped != generic).Order(StringComparer.Ordinal));
        });
        Fn(proto, "getTextInfo", 0, (x, _) =>
        {
            var obj = Create();
            Data(obj, "direction", read(x).Culture.TextInfo.IsRightToLeft ? "rtl" : "ltr", A.Ordinary);
            return obj;
        });
        Fn(proto, "getWeekInfo", 0, (x, _) =>
        {
            var state = read(x);
            var date = state.Culture.DateTimeFormat;
            int day = (int)date.FirstDayOfWeek;
            if (state.Tag.Keywords.TryGetValue("fw", out var dayName) && Array.IndexOf(Weekdays, dayName) is >= 0 and var n) day = n;
            var obj = Create();
            Data(obj, "firstDay", day == 0 ? 7d : (double)day, A.Ordinary);
            Data(obj, "weekend", ArrayOf([6d, 7d]), A.Ordinary);
            return obj;
        });
    }
}
