namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class IntlState(string kind, LanguageTag tag, CultureInfo culture)
    {
        internal readonly string Kind = kind;
        internal readonly CultureInfo Culture = culture;
        internal readonly LanguageTag Tag = tag;
        internal readonly Dictionary<string, object> Settings = new(StringComparer.Ordinal);
        internal string Text(string key, string fallback = "") => Settings.GetValueOrDefault(key) as string ?? fallback;
        internal int Number(string key, int fallback = 0) => Settings.GetValueOrDefault(key) is double n ? (int)n : fallback;
        internal bool Flag(string key) => Settings.GetValueOrDefault(key) is true;
        internal Obj? Bound;
        internal string? Cycle;
        internal bool ZoneProvided, DefaultFields;
    }

    private readonly ObjectTable<IntlState> formats = new();
    private readonly ObjectTable<(IntlState State, string Input)> segments = new();
    private static readonly string[] Services = ["Locale", "Collator", "NumberFormat", "DateTimeFormat", "PluralRules",
        "ListFormat", "RelativeTimeFormat", "Segmenter", "DisplayNames", "DurationFormat"];
    private static readonly Lazy<HashSet<string>> Cultures = new(() =>
        GetCultures(CultureTypes.AllCultures).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));

    private void Internationalization()
    {
        var api = Create();
        Data(global, "Intl", api);
        Data(api, Sym("toStringTag"), "Intl", A.Configurable);
        Fn(api, "getCanonicalLocales", 1, (_, a) => ArrayOf(Locales(Arg(a)).Select(t => t.Name)));
        Fn(api, "supportedValuesOf", 1, (_, a) => ArrayOf(Supported(Str(Arg(a))).Distinct().Order(StringComparer.Ordinal)));
        var fallback = NewSymbol("IntlLegacyConstructedSymbol").Key;
        foreach (string kind in Services)
        {
            string name = "Intl." + kind;
            var proto = prototypes[name] = Create();
            Obj ConstructFormat(Obj? target, object?[] a)
            {
                var created = store.Create(target == null ? proto : ConstructorPrototype(target, name));
                formats[created] = PrepareFormat(kind, Arg(a), Arg(a, 1));
                uncloneable[created] = true;
                return created;
            }
            bool legacy = kind is "NumberFormat" or "DateTimeFormat";
            Obj ctor = null!;
            ctor = Native(kind, kind == "Locale" ? 1 : kind == "DisplayNames" ? 2 : 0, (x, a) =>
            {
                if (!legacy && kind != "Collator") throw Fail(name + " requires new");
                var value = ConstructFormat(null, a);
                if (!legacy || x is not Obj receiver || !OrdinaryInstance(ctor, receiver)) return value;
                Data(receiver, fallback, value, A.None);
                return receiver;
            });
            constructors[ctor] = (target, a) => Normal(ConstructFormat(target, a));
            Data(ctor, "prototype", proto, A.None);
            Data(proto, "constructor", ctor);
            Data(api, kind, ctor);
            Data(proto, Sym("toStringTag"), name, A.Configurable);
            IntlState This(object? self) => formats.TryGetValue(Require(self), out var fmt) && fmt.Kind == kind ?
                fmt : throw Fail("Expected " + name);
            IntlState Unwrap(object? self)
            {
                if (legacy && self is Obj o && !formats.ContainsKey(o) && OrdinaryInstance(ctor, o))
                    return This(Get(o, fallback));
                return This(self);
            }
            if (kind == "Locale")
            {
                InstallLocale(proto, This);
                continue;
            }
            Fn(ctor, "supportedLocalesOf", 1, (_, a) =>
            {
                var list = Locales(Arg(a));
                Matcher(Arg(a, 1) == U ? null : Box(a[1]));
                return ArrayOf(list.Where(tag => BestCulture(tag.BaseName) != null).Select(tag => tag.Name));
            });
            Fn(proto, "resolvedOptions", 0, (x, _) => Resolved(Unwrap(x)));
            if (kind is "Collator" or "NumberFormat" or "DateTimeFormat")
            {
                bool compare = kind == "Collator";
                Getter(proto, compare ? "compare" : "format", (x, _) =>
                {
                    var state = Unwrap(x);
                    return state.Bound ??= Native("", compare ? 2 : 1, (_, a) => compare ?
                        Collate(state, Str(Arg(a)), Str(Arg(a, 1))) : FormatValue(state, a, false));
                });
            }
            if (kind is "NumberFormat" or "DateTimeFormat")
            {
                Fn(proto, "formatRange", 2, (x, a) => FormatRange(This(x), a, false));
                Fn(proto, "formatRangeToParts", 2, (x, a) => FormatRange(This(x), a, true));
            }
            int arity = kind == "RelativeTimeFormat" ? 2 : 1;
            if (kind is "ListFormat" or "DurationFormat" or "RelativeTimeFormat")
                Fn(proto, "format", arity, (x, a) => FormatValue(This(x), a, false));
            if (kind.EndsWith("Format", StringComparison.Ordinal))
                Fn(proto, "formatToParts", arity, (x, a) => FormatValue(This(x), a, true));
            if (kind == "PluralRules")
            {
                Fn(proto, "select", 1, (x, a) => Plural(This(x), DecimalValue(Arg(a))));
                Fn(proto, "selectRange", 2, (x, a) => PluralRange(This(x), a));
            }
            if (kind == "DisplayNames") Fn(proto, "of", 1, (x, a) => DisplayName(This(x), Str(Arg(a))));
            if (kind == "Segmenter") InstallSegments(proto, This);
        }
    }

    private void Matcher(Obj? opts) => Choice(opts, "localeMatcher", "best fit", "lookup", "best fit");
    private static string? BestCulture(string name)
    {
        while (!Cultures.Value.Contains(name))
        {
            int cut = name.LastIndexOf('-');
            if (cut < 0) return null;
            name = name[..cut];
        }
        return name;
    }
    private static CultureInfo CultureFor(string tag)
    {
        try { return GetCultureInfo(tag); }
        catch (CultureNotFoundException) { return InvariantCulture; }
    }
    private static string DefaultCulture => CurrentCulture.Name is "" ? "en-US" : CurrentCulture.Name;

    private IntlState PrepareFormat(string kind, object? locales, object? options, string? defaults = null)
    {
        if (kind == "Locale") return LocaleState(locales, options);
        var list = Locales(locales);
        var opts = kind is "ListFormat" or "DisplayNames" or "Segmenter" or "DurationFormat"
            ? Options(options) : options == U ? null : Box(options);
        if (kind == "DisplayNames" && opts == null) throw Fail("Missing display name options");
        var requested = list.FirstOrDefault(t => BestCulture(t.BaseName) != null);
        string locale = requested == null ? DefaultCulture : BestCulture(requested.BaseName)!;
        var state = new IntlState(kind, requested ?? ParseTag(locale), CultureFor(locale));
        var settings = state.Settings;
        settings["locale"] = locale;
        void Add(string key, string fallback, params string[] values) => settings[key] = Choice(opts, key, fallback, values);
        if (kind == "Collator") Add("usage", "sort", "sort", "search");
        Matcher(opts);
        if (kind is "NumberFormat" or "RelativeTimeFormat" or "DurationFormat")
            settings["numberingSystem"] = Numbering(state, opts);
        switch (kind)
        {
            case "Collator": CollatorSettings(state, opts); break;
            case "Segmenter": Add("granularity", "grapheme", "grapheme", "word", "sentence"); break;
            case "PluralRules":
                Add("type", "cardinal", "cardinal", "ordinal");
                Add("notation", "standard", "standard", "scientific", "engineering", "compact");
                string compact = Choice(opts, "compactDisplay", "short", "short", "long");
                if (state.Text("notation") == "compact") settings["compactDisplay"] = compact;
                DigitOptions(state, opts, 0, 3);
                settings["pluralCategories"] = ArrayOf(PluralForms(state));
                break;
            case "NumberFormat": NumberSettings(state, opts); break;
            case "DateTimeFormat": DateSettings(state, opts, defaults); break;
            case "DisplayNames":
                Add("style", "long", "narrow", "short", "long");
                Add("type", "", "language", "region", "script", "currency", "calendar", "dateTimeField");
                if (state.Text("type") == "") throw Fail("Missing display name type");
                Add("fallback", "code", "code", "none");
                var display = Choice(opts, "languageDisplay", "dialect", "dialect", "standard");
                if (state.Text("type") == "language") settings["languageDisplay"] = display;
                break;
            case "ListFormat":
                Add("type", "conjunction", "conjunction", "disjunction", "unit");
                Add("style", "long", "long", "short", "narrow");
                break;
            case "RelativeTimeFormat":
                Add("style", "long", "long", "short", "narrow");
                Add("numeric", "always", "always", "auto");
                break;
            case "DurationFormat": DurationSettings(state, opts); break;
        }
        return state;
    }

    private Obj Resolved(IntlState state)
    {
        var obj = Create();
        IEnumerable<string> order = state.Kind switch
        {
            "DateTimeFormat" => ["locale", "calendar", "numberingSystem", "timeZone", "hourCycle", "hour12",
                .. DateOptions, "dateStyle", "timeStyle"],
            "PluralRules" => ["locale", "type", "notation", "compactDisplay", "minimumIntegerDigits",
                "minimumFractionDigits", "maximumFractionDigits", "minimumSignificantDigits",
                "maximumSignificantDigits", "pluralCategories", "roundingIncrement", "roundingMode",
                "roundingPriority", "trailingZeroDisplay"],
            "NumberFormat" => ["locale", "numberingSystem", "style", "currency", "currencyDisplay", "currencySign",
                "unit", "unitDisplay", "minimumIntegerDigits", "minimumFractionDigits", "maximumFractionDigits",
                "minimumSignificantDigits", "maximumSignificantDigits", "useGrouping", "notation", "compactDisplay",
                "signDisplay", "roundingIncrement", "roundingMode", "roundingPriority", "trailingZeroDisplay"],
            _ => state.Settings.Keys
        };
        foreach (var key in order)
            if (state.Settings.TryGetValue(key, out var value))
                Data(obj, key, key == "pluralCategories" ? ArrayOf(PluralForms(state)) : value, A.Ordinary);
        return obj;
    }

    private readonly record struct Piece(string Type, string Value, string? Unit = null, string? Source = null);
    private object FormatOutput(IEnumerable<Piece> pieces, bool parts)
    {
        if (!parts) return string.Concat(pieces.Select(part => part.Value));
        return ArrayOf(pieces.Select(part =>
        {
            var obj = Create();
            Data(obj, "type", part.Type, A.Ordinary);
            Data(obj, "value", part.Value, A.Ordinary);
            if (part.Unit != null) Data(obj, "unit", part.Unit, A.Ordinary);
            if (part.Source != null) Data(obj, "source", part.Source, A.Ordinary);
            return obj;
        }));
    }

    private object FormatValue(IntlState state, object?[] args, bool parts) => FormatOutput(state.Kind switch
    {
        "NumberFormat" => NumberPieces(state, Arg(args)),
        "DateTimeFormat" => DatePieces(state, Arg(args)),
        "ListFormat" => ListPieces(state, Arg(args)),
        "RelativeTimeFormat" => RelativePieces(state, Num(Arg(args)), Str(Arg(args, 1))),
        "DurationFormat" => DurationPieces(state, Arg(args)),
        _ => throw Fail("Invalid formatter")
    }, parts);

    private object FormatRange(IntlState state, object?[] args, bool parts)
    {
        var first = Arg(args);
        var last = Arg(args, 1);
        if (first == U || last == U) throw Fail("Missing endpoint");
        bool date = state.Kind == "DateTimeFormat";
        if (date)
        {
            string? Kind(object? item) => item is Obj o && moments.TryGetValue(o, out var m) ? m.Kind : null;
            if (Kind(first) == null) first = Num(first);
            if (Kind(last) == null) last = Num(last);
            if (Kind(first) != Kind(last)) throw Fail("Incompatible range endpoints");
        }
        var a = date ? DatePieces(state, first) : NumberPieces(state, first);
        var b = date ? DatePieces(state, last) : NumberPieces(state, last);
        if (a.Concat(b).Any(p => p.Type == "nan")) throw Range("Invalid range endpoint");
        if (a.SequenceEqual(b)) return FormatOutput(a.Select(p => p with { Source = "shared" }), parts);
        return FormatOutput(a.Select(p => p with { Source = "startRange" })
            .Append(new("literal", date ? " – " : "–", Source: "shared"))
            .Concat(b.Select(p => p with { Source = "endRange" })), parts);
    }
}
