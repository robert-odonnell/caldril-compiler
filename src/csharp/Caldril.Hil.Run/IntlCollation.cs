using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void CollatorSettings(IntlState state, Obj? opts)
    {
        var settings = state.Settings;
        var keys = state.Tag.Keywords;
        TagOption(opts, "collation", IsTypeName);
        var numeric = Option(opts, "numeric");
        var first = keys.GetValueOrDefault("kf") is "upper" or "lower" ? keys["kf"] : "false";
        var caseFirst = Choice(opts, "caseFirst", first, "upper", "lower", "false");
        settings["sensitivity"] = Choice(opts, "sensitivity", "variant", "base", "accent", "case", "variant");
        var ignore = Option(opts, "ignorePunctuation");
        settings["ignorePunctuation"] = ignore == U ? state.Tag.Language == "th" : Truth(ignore);
        settings["collation"] = "default";
        settings["numeric"] = numeric == U ? keys.GetValueOrDefault("kn") == "true" : Truth(numeric);
        settings["caseFirst"] = caseFirst;
        List<string> extension = [];
        if (keys.GetValueOrDefault("kf") == caseFirst) extension.Add("kf-" + caseFirst);
        if (keys.TryGetValue("kn", out var kn) && (kn == "true") == state.Flag("numeric")) extension.Add(kn == "true" ? "kn" : "kn-false");
        if (extension.Count != 0) settings["locale"] = state.Text("locale") + "-u-" + string.Join("-", extension);
    }

    private static double Collate(IntlState state, string a, string b)
    {
        // Canonical ordering can cross the boundary of a precomposed letter.
        static string Ordered(string value)
        {
            try { return value.Normalize(NormalizationForm.FormD); }
            catch (ArgumentException) { return value; } // Unpaired surrogate.
        }
        a = Ordered(a);
        b = Ordered(b);
        var compare = state.Culture.CompareInfo;
        var options = state.Text("sensitivity") switch
        {
            "base" => CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace,
            "accent" => CompareOptions.IgnoreCase,
            "case" => CompareOptions.IgnoreNonSpace,
            _ => CompareOptions.None
        };
        if (state.Flag("ignorePunctuation")) options |= CompareOptions.IgnoreSymbols;
        if (state.Flag("numeric")) options |= CompareOptions.NumericOrdering;
        int result = Math.Sign(compare.Compare(a, b, options));
        if (result != 0 && state.Text("caseFirst") is "upper" or "lower" &&
            compare.Compare(a, b, options | CompareOptions.IgnoreCase) == 0)
        {
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
                if (char.IsUpper(a[i]) != char.IsUpper(b[i])) return char.IsUpper(a[i]) == (state.Text("caseFirst") == "upper") ? -1d : 1d;
        }
        return result;
    }

    private string LocaleCase(string text, bool upper, object? locales)
    {
        var list = Locales(locales);
        var language = list.FirstOrDefault()?.Language ?? CurrentCulture.TwoLetterISOLanguageName;
        if (language is "tr" or "az")
            text = upper ? text.Replace('i', 'İ') : text.Replace("İ", "i", StringComparison.Ordinal).Replace('I', 'ı').Replace('İ', 'i');
        return ChangeCase(text, upper);
    }

    private void InstallSegments(Obj proto, Func<object?, IntlState> read)
    {
        var group = prototypes["Segments"] = Create();
        Fn(proto, "segment", 1, (x, a) =>
        {
            var obj = store.Create(group);
            segments[obj] = (read(x), Str(Arg(a)));
            return obj;
        });
        (IntlState State, string Text) Read(object? x) => segments.TryGetValue(Require(x), out var record) ? record : throw Fail("Expected Segments");
        Fn(group, "containing", 1, (x, a) =>
        {
            var (state, text) = Read(x);
            long at = Int(Arg(a));
            if (at < 0 || at >= text.Length) return U;
            foreach (var (start, end, word) in Boundaries(text, state.Text("granularity")))
                if (end > at) return Segment(text, start, end, word);
            return U;
        });
        Data(group, Sym("iterator"), Native("[Symbol.iterator]", 0, (x, _) =>
        {
            var (state, text) = Read(x);
            return Iterator(Boundaries(text, state.Text("granularity")).Select(p => Segment(text, p.Start, p.End, p.Word)), "Segmenter String Iterator");
        }));
    }

    private Obj Segment(string input, int start, int end, bool? word)
    {
        var obj = Create();
        Data(obj, "segment", input[start..end], A.Ordinary);
        Data(obj, "index", (double)start, A.Ordinary);
        Data(obj, "input", input, A.Ordinary);
        if (word.HasValue) Data(obj, "isWordLike", word.Value, A.Ordinary);
        return obj;
    }

    // Use the host's extended grapheme clusters as the indivisible elements
    // of the coarser word and sentence boundaries.
    private IEnumerable<(int Start, int End, bool? Word)> Boundaries(string input, string kind)
    {
        int pos = 0;
        while (pos < input.Length)
        {
            Tick();
            int start = pos;
            bool word = char.IsLetterOrDigit(input, start) || input[start] == '_';
            bool space = char.IsWhiteSpace(input, start);
            bool stop = false;
            do
            {
                char c = input[pos];
                pos += StringInfo.GetNextTextElementLength(input.AsSpan(pos));
                if (pos == input.Length || kind == "grapheme") break;
                if (kind == "word")
                {
                    if (word && input[pos] is '\'' or '’' && pos + 1 < input.Length && char.IsLetter(input, pos + 1)) pos++;
                    if (word && (char.IsLetterOrDigit(input, pos) || input[pos] == '_') || space && char.IsWhiteSpace(input, pos)) continue;
                    break;
                }
                if (c is '\r' or '\n') break;
                stop |= c is '.' or '!' or '?' or '。' or '！' or '？';
                if (stop && !char.IsWhiteSpace(input, pos) && input[pos] is not ('"' or '”' or '’')) break;
            } while (true);
            yield return (start, pos, kind == "word" ? word : null);
        }
    }
}
