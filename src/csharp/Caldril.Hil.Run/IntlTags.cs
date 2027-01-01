namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // CultureInfo accepts some strings that are not language tags. Validate
    // the Unicode language identifier before asking the host for a culture.
    private sealed class LanguageTag
    {
        internal string Language = "";
        internal string? Script, Region;
        internal readonly SortedSet<string> Variants = new(StringComparer.Ordinal);
        internal readonly SortedSet<string> Attributes = new(StringComparer.Ordinal);
        internal readonly SortedDictionary<string, string> Keywords = new(StringComparer.Ordinal);
        internal readonly SortedDictionary<string, string> Extensions = new(StringComparer.Ordinal);
        internal string? Private;
        internal string BaseName => string.Join("-", new[] { Language, Script, Region }.Where(s => s != null).Concat(Variants));
        internal string Name
        {
            get
            {
                var list = new List<string> { BaseName };
                var unicode = Attributes.Concat(Keywords.Select(k => k.Value is "true" or "" ? k.Key : k.Key + "-" + k.Value));
                if (Attributes.Count + Keywords.Count > 0) Extensions["u"] = string.Join("-", unicode);
                foreach (var (key, value) in Extensions) { list.Add(key); list.Add(value); }
                if (Private != null) list.Add("x-" + Private);
                return string.Join("-", list);
            }
        }
    }

    private static bool Letters(string s) => s.All(char.IsAsciiLetter);
    private static bool IsRegion(string s) => s.Length == 2 && Letters(s) || s.Length == 3 && s.All(char.IsAsciiDigit);
    private static bool IsLanguage(string s) => s.Length is 2 or 3 or >= 5 and <= 8 && Letters(s);
    private static bool IsScriptName(string s) => s.Length == 4 && Letters(s);
    private static bool IsVariant(string s) => (s.Length is >= 5 and <= 8 || s.Length == 4 && char.IsAsciiDigit(s[0])) && s.All(char.IsAsciiLetterOrDigit);
    private static bool IsTypeName(string s) => s.Split('-').All(part => part.Length is >= 3 and <= 8 && part.All(char.IsAsciiLetterOrDigit));
    private static string Title(string s) => char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    private LanguageTag ParseTag(string input)
    {
        if (input.Any(c => c > 127)) throw Range("Invalid language tag");
        var words = input.ToLowerInvariant().Split('-');
        if (!IsLanguage(words[0]) || words.Any(w => w.Length is 0 or > 8 || !w.All(char.IsAsciiLetterOrDigit)))
            throw Range("Invalid language tag");
        var tag = new LanguageTag { Language = words[0] };
        int i = 1;
        if (i < words.Length && IsScriptName(words[i])) tag.Script = Title(words[i++]);
        if (i < words.Length && IsRegion(words[i])) tag.Region = words[i++].ToUpperInvariant();
        while (i < words.Length && IsVariant(words[i]))
            if (!tag.Variants.Add(words[i++])) throw Range("Duplicate variant");
        HashSet<string> seen = [];
        while (i < words.Length)
        {
            string extension = words[i++];
            if (extension.Length != 1 || !seen.Add(extension) || i == words.Length) throw Range("Invalid extension");
            if (extension == "x") { tag.Private = string.Join("-", words[i..]); break; }
            int start = i;
            while (i < words.Length && words[i].Length > 1) i++;
            if (start == i) throw Range("Missing extension value");
            if (extension == "u")
            {
                while (start < i && words[start].Length >= 3) tag.Attributes.Add(words[start++]);
                while (start < i)
                {
                    string key = words[start++];
                    if (!char.IsAsciiLetter(key[1])) throw Range("Invalid Unicode key");
                    int at = start;
                    while (start < i && words[start].Length >= 3) start++;
                    tag.Keywords.TryAdd(key, at == start ? "true" : string.Join("-", words[at..start]));
                }
            }
            else if (extension == "t")
            {
                static bool Key(string word) => word.Length == 2 && char.IsAsciiLetter(word[0]) && char.IsAsciiDigit(word[1]);
                int end = start;
                while (end < i && !Key(words[end])) end++;
                var sub = new List<string>();
                if (end > start) sub.Add(ParseTag(string.Join("-", words[start..end])).BaseName.ToLowerInvariant());
                List<string> pairs = [];
                while (end < i)
                {
                    int j = end++;
                    while (end < i && words[end].Length > 2) end++;
                    if (!Key(words[j]) || end == j + 1) throw Range("Invalid transformed field");
                    pairs.Add(string.Join("-", words[j..end]));
                }
                tag.Extensions[extension] = string.Join("-", sub.Concat(pairs.Order(StringComparer.Ordinal)));
            }
            else tag.Extensions[extension] = string.Join("-", words[start..i]);
        }
        return tag;
    }

    private List<LanguageTag> Locales(object? value)
    {
        if (value == U) return [];
        LanguageTag ReadTag(object? item)
        {
            if (item is Obj obj && formats.TryGetValue(obj, out var state) && state.Kind == "Locale") return state.Tag;
            if (item is not (string or Obj)) throw Fail("Invalid locale");
            return ParseTag(Str(item));
        }
        if (value is string || value is Obj o && formats.TryGetValue(o, out var fmt) && fmt.Kind == "Locale") return [ReadTag(value)];
        var list = Box(value);
        long count = LengthOf(list);
        HashSet<string> seen = [];
        List<LanguageTag> tags = [];
        for (long i = 0; i < count; i++)
        {
            Tick();
            if (!Has(list, Index(i))) continue;
            var tag = ReadTag(Get(list, Index(i)));
            if (seen.Add(tag.Name)) tags.Add(tag);
        }
        return tags;
    }

    private string? TagOption(Obj? options, string name, Func<string, bool> valid)
    {
        var input = Option(options, name);
        if (input == U) return null;
        var value = Str(input);
        if (!valid(value)) throw Range("Invalid " + name);
        return value;
    }

    private static readonly (string Name, string Key)[] UnicodeOptions =
    [
        ("calendar", "ca"), ("collation", "co"), ("firstDayOfWeek", "fw"), ("hourCycle", "hc"),
        ("caseFirst", "kf"), ("numeric", "kn"), ("numberingSystem", "nu")
    ];
    private static readonly string[] Weekdays = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    private IntlState LocaleState(object? value, object? options)
    {
        if (value is not (string or Obj)) throw Fail("Expected a language tag");
        var name = value is Obj o && formats.TryGetValue(o, out var fmt) && fmt.Kind == "Locale" ? fmt.Tag.Name : Str(value);
        var opts = options == U ? null : Box(options);
        var tag = ParseTag(name);
        if (TagOption(opts, "language", IsLanguage) is { } language) tag.Language = language.ToLowerInvariant();
        if (TagOption(opts, "script", IsScriptName) is { } script) tag.Script = Title(script);
        if (TagOption(opts, "region", IsRegion) is { } region) tag.Region = region.ToUpperInvariant();
        if (TagOption(opts, "variants", v => v.Split('-').All(IsVariant)) is { } variants)
        {
            tag.Variants.Clear();
            foreach (var variant in variants.ToLowerInvariant().Split('-'))
                if (!tag.Variants.Add(variant)) throw Range("Duplicate variant");
        }
        foreach (var (option, key) in UnicodeOptions)
        {
            var v = Option(opts, option);
            if (v == U) continue;
            string s = key == "kn" ? Truth(v) ? "true" : "false" : Str(v);
            if (key == "fw" && s.Length == 1 && s[0] is >= '0' and <= '7') s = Weekdays[(s[0] - '0') % 7];
            if (!IsTypeName(s) || key == "hc" && s is not ("h11" or "h12" or "h23" or "h24") ||
                key == "kf" && s is not ("upper" or "lower" or "false")) throw Range("Invalid " + option);
            tag.Keywords[key] = s.ToLowerInvariant();
        }
        return new("Locale", tag, RegionalCulture(tag));
    }

    // Region override takes precedence over the region subtag. A
    // subdivision supplies the region only when both are missing.
    private static CultureInfo RegionalCulture(LanguageTag tag)
    {
        static string? Region(string? value) => value is { Length: >= 3 } && IsRegion(value[..2]) ?
            value[..2].ToUpperInvariant() : null;
        var region = Region(tag.Keywords.GetValueOrDefault("rg")) ?? tag.Region ?? Region(tag.Keywords.GetValueOrDefault("sd"));
        if (region == null) return CultureFor(tag.BaseName);
        var name = tag.Language + "-" + region;
        if (Cultures.Value.Contains(name)) return CultureFor(name);
        return GetCultures(CultureTypes.SpecificCultures).FirstOrDefault(c =>
            c.Name.EndsWith("-" + region, StringComparison.OrdinalIgnoreCase)) ?? CultureFor(tag.BaseName);
    }
}
