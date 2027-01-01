namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // Legacy accessors describe the last successful match in this realm.
    private readonly ObjectTable<bool> derivedPatterns = new();
    private readonly ObjectTable<Realm> patternRealms = new();

    private void LegacyPatterns(Obj proto)
    {
        Fn(proto, "compile", 2, (x, a) =>
        {
            var receiver = Require(x);
            if (patternRealms.GetValueOrDefault(receiver) != realm || derivedPatterns.ContainsKey(receiver)) throw Fail("Invalid RegExp receiver");
            var source = Arg(a);
            var flags = Arg(a, 1);
            if (source is Obj obj && patterns.TryGetValue(obj, out var other))
            {
                if (flags != U) throw Fail("Cannot supply flags with a RegExp");
                flags = other.Flags;
                source = other.Source;
            }
            patterns[receiver] = CompilePattern(source, flags);
            Put(receiver, "lastIndex", 0d);
            return receiver;
        });
        foreach (var (name, alias) in new[] { ("input", "$_"), ("lastMatch", "$&"), ("lastParen", "$+"),
            ("leftContext", "$" + (char)96), ("rightContext", "$'") })
        {
            var get = Native("get " + name, 0, (x, _) => LegacyMatch(x, name, 0));
            var set = name != "input" ? null : Native("set input", 1, (x, a) =>
            {
                if (x != regexp) throw Fail("Invalid RegExp constructor");
                realm.Input = Str(Arg(a));
                return U;
            });
            var descriptor = new Property(null, A.Accessor | A.Configurable, new(get, set));
            Define(regexp, name, descriptor);
            Define(regexp, alias, descriptor);
        }
        for (int i = 1; i <= 9; i++)
        {
            int index = i;
            Getter(regexp, "$" + Index(i), (x, _) => LegacyMatch(x, "", index));
        }
    }

    private string LegacyMatch(object? x, string name, int index)
    {
        if (x != regexp || realm.InvalidMatch) throw Fail("Invalid RegExp static property");
        if (name == "input") return realm.Input;
        if (realm.LastMatch is not { } match) return "";
        var (text, spans) = match;
        if (name == "leftContext") return text[..spans[0]!.Start];
        if (name == "rightContext") return text[spans[0]!.End..];
        if (name == "lastParen")
        {
            if (spans.Length == 1) return "";
            index = spans.Length - 1;
        }
        return index < spans.Length && spans[index] is { } span ? text[span.Start..span.End] : "";
    }
}
