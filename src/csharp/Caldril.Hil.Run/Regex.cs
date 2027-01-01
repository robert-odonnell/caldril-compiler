using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<Pattern> patterns = new();
    private Obj regexp { get => realm.Regexp; set => realm.Regexp = value; }
    private Obj PatternLiteral(string literal)
    {
        int split = literal.LastIndexOf('/');
        return PatternObject(literal[1..split], literal[(split + 1)..]);
    }

    private bool IsRegExp(object? value)
    {
        if (value is not Obj obj) return false;
        var match = Get(obj, Sym("match"));
        return match == U ? patterns.ContainsKey(obj) : Truth(match);
    }

    private Obj PatternObject(object? source, object? flags, Obj? target = null, bool regular = false)
    {
        if (source is Obj other && patterns.TryGetValue(other, out var known))
        {
            if (flags == U) flags = known.Flags;
            source = known.Source;
        }
        else if (regular)
        {
            var text = Get(source, "source");
            if (flags == U) flags = Get(source, "flags");
            source = text;
        }
        var obj = store.Create(target != null && ConstructorPrototype(target, "RegExp") is Obj p ? p : prototypes["RegExp"]);
        patternRealms[obj] = realm;
        patterns[obj] = CompilePattern(source, flags);
        if (target != null && target != regexp) derivedPatterns[obj] = true;
        Data(obj, "lastIndex", 0d, A.Writable);
        return obj;
    }

    private Pattern CompilePattern(object? source, object? flags)
    {
        try { return new(source == U ? "" : Str(source), flags == U ? "" : Str(flags), () => Tick()); }
        catch (Pattern.Syntax) { throw Fail($"Invalid regular expression: /{(source == U ? "" : Str(source))}/{(flags == U ? "" : Str(flags))}", "SyntaxError"); }
    }

    private static string PatternSource(string s)
    {
        if (s.Length == 0) return "(?:)";
        bool bracket = false, escaped = false;
        var b = new StringBuilder();
        foreach (char c in s)
        {
            if (c is '\n' or '\r' or '\u2028' or '\u2029')
            {
                if (!escaped) b.Append('\\');
                b.Append(c switch { '\n' => "n", '\r' => "r", '\u2028' => "u2028", _ => "u2029" });
            }
            else
            {
                if (!escaped && c is '[' or ']') bracket = c == '[';
                if (!escaped && !bracket && c == '/') b.Append('\\');
                b.Append(c);
            }
            escaped = !escaped && c == '\\';
        }
        return b.ToString();
    }

    private void RegularExpressions()
    {
        var proto = prototypes["RegExp"] = Create();
        regexp = Builtin("RegExp", 2, (_, a) =>
        {
            bool regular = IsRegExp(Arg(a));
            if (regular && Arg(a, 1) == U && Get(a[0], "constructor") == regexp) return a[0];
            return PatternObject(Arg(a), Arg(a, 1), regexp, regular);
        }, (t, a) => PatternObject(Arg(a), Arg(a, 1), t, IsRegExp(Arg(a))));
        LegacyPatterns(proto);
        Fn(regexp, "escape", 1, (_, a) => EscapePattern(Arg(a)));
        Getter(regexp, Sym("species"), (x, _) => x);
        Pattern Code(object? x) => patterns.GetValueOrDefault(Require(x)) ?? throw Fail("Expected a regular expression");
        var flags = new[] { ("hasIndices", 'd'), ("global", 'g'), ("ignoreCase", 'i'), ("multiline", 'm'),
            ("dotAll", 's'), ("unicode", 'u'), ("unicodeSets", 'v'), ("sticky", 'y') };
        Getter(proto, "flags", (x, _) => new string([.. flags.Where(f => Truth(Get(Require(x), f.Item1))).Select(f => f.Item2)]));
        Getter(proto, "source", (x, _) => x == proto ? "(?:)" : PatternSource(Code(x).Source));
        foreach (var (name, flag) in flags)
            Getter(proto, name, (x, _) => x == proto ? U : Code(x).Flags.Contains(flag));
        Fn(proto, "toString", 0, (x, _) => "/" + Str(Get(Require(x), "source")) + "/" + Str(Get(x, "flags")));
        Fn(proto, "exec", 1, (x, a) => Exec(Require(x), Code(x), Str(Arg(a))));
        Fn(proto, "test", 1, (x, a) => RegExpExec(Require(x), Str(Arg(a))) != null);
        foreach (var name in new[] { "match", "matchAll", "replace", "split", "search" })
            Data(proto, Sym(name), Native("[Symbol." + name + "]", name is "replace" or "split" ? 2 : 1,
                (x, a) => RegExpMethod(name, Require(x), Str(Arg(a)), Arg(a, 1))));
    }

    private Obj? RegExpExec(Obj re, string s)
    {
        Tick();
        var exec = Get(re, "exec");
        if (Callable(exec))
        {
            var match = Call(exec, re, s);
            return match == null ? null : Require(match);
        }
        return Exec(re, patterns.GetValueOrDefault(re) ?? throw Fail("Invalid RegExp receiver"), s);
    }

    private Obj? Exec(Obj re, Pattern code, string s)
    {
        bool sticky = code.Flags.Contains('y'), track = sticky || code.Flags.Contains('g');
        long index = Math.Max(0, Int(Get(re, "lastIndex")));
        if (!track) index = 0;
        var spans = index > s.Length ? null : code.Find(s, (int)index, sticky);
        if (track) Put(re, "lastIndex", spans == null ? 0d : (double)spans[0]!.End);
        if (spans == null) return null;
        if (patternRealms[re] == realm) realm.InvalidMatch = derivedPatterns.ContainsKey(re);
        if (patternRealms[re] == realm && !realm.InvalidMatch)
        {
            realm.Input = s;
            realm.LastMatch = (s, spans);
        }
        Obj Captures(bool indices)
        {
            var array = ArrayOf(spans.Select(p => p == null ? U : indices ?
                (object)ArrayOf([(double)p.Start, (double)p.End]) : s[p.Start..p.End]));
            if (!indices)
            {
                Data(array, "index", (double)spans[0]!.Start, A.Ordinary);
                Data(array, "input", s, A.Ordinary);
            }
            Obj? groups = null;
            foreach (var (name, ids) in code.Names)
            {
                var id = ids.FirstOrDefault(i => spans[i] != null);
                Data(groups ??= store.Create(), name, id == 0 ? U : Get(array, Index(id)), A.Ordinary);
            }
            Data(array, "groups", (object?)groups ?? U, A.Ordinary);
            return array;
        }
        var result = Captures(false);
        if (code.Flags.Contains('d')) Data(result, "indices", Captures(true), A.Ordinary);
        return result;
    }
}
