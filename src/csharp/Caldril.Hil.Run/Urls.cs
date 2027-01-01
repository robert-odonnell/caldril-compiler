namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private void Urls()
    {
        var proto = prototypes["URLSearchParams"] = Create();
        ObjectTable<List<(string Name, string Value)>> contents = new();
        List<(string Name, string Value)> List(object? x) => contents.GetValueOrDefault(Require(x)) ?? throw Fail("Expected URLSearchParams");
        Obj Params(object? from)
        {
            var result = Create("URLSearchParams");
            var pairs = contents[result] = [];
            if (from == U) return result;
            if (from is Obj o)
            {
                if (Absent(Get(o, Sym("iterator"))))
                {
                    foreach (var k in Keys(o))
                        if (k.Kind == Caldril.Shapes.KeyKind.Text && Own(o, k)?.Enumerable == true) pairs.Add((k.Name, Str(Get(o, k))));
                }
                else foreach (var pair in Values(o))
                {
                    var items = Values(pair).ToArray();
                    if (items.Length != 2) throw Fail("Expected two items");
                    pairs.Add((Str(items[0]), Str(items[1])));
                }
            }
            else
            {
                string query = Str(from);
                if (query.StartsWith('?')) query = query[1..];
                foreach (string item in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = item.Split('=', 2);
                    pairs.Add((Unescape(parts[0], true, true), parts.Length == 2 ? Unescape(parts[1], true, true) : ""));
                }
            }
            return result;
        }
        string Format(object? x) => string.Join("&", List(x).Select(p => Escape(p.Name, true, true) + "=" + Escape(p.Value, true, true)));
        Builtin("URLSearchParams", 0, (_, _) => throw Fail("Expected new"), (_, a) => Params(Arg(a)));
        Fn(proto, "toString", 0, (x, _) => Format(x));
        Getter(proto, "size", (x, _) => (double)List(x).Count);
        foreach (string name in new[] { "get", "getAll", "has", "set", "append", "delete", "sort" })
            Fn(proto, name, name == "sort" ? 0 : name is "set" or "append" ? 2 : 1, (x, a) =>
            {
                var list = List(x);
                string key = Str(Arg(a));
                if (name == "get") return list.Find(p => p.Name == key).Value;
                if (name == "getAll") return ArrayOf(list.Where(p => p.Name == key).Select(p => p.Value));
                if (name == "sort") { contents[Require(x)] = [.. list.OrderBy(p => p.Name, StringComparer.Ordinal)]; return U; }
                string value = Str(Arg(a, 1));
                bool Match((string Name, string Value) p) => p.Name == key && (Arg(a, 1) == U || p.Value == value);
                if (name == "has") return list.Exists(Match);
                if (name == "delete") list.RemoveAll(Match);
                else if (name == "set" && list.FindIndex(p => p.Name == key) is >= 0 and var index)
                {
                    list.RemoveAll(p => p.Name == key);
                    list.Insert(index, (key, value));
                }
                else list.Add((key, value));
                return U;
            });
        foreach (string kind in new[] { "entries", "keys", "values" })
            Fn(proto, kind, 0, (x, _) => Iterator(List(x).Select(p => kind switch
            {
                "entries" => (object)ArrayOf([p.Name, p.Value]), "keys" => p.Name, _ => p.Value
            }), "URLSearchParams Iterator"));
        Data(proto, Sym("iterator"), Get(proto, "entries"));
        var url = prototypes["URL"] = Create();
        Uri? ParseUrl(object?[] args)
        {
            string text = Str(Arg(args));
            if (Arg(args, 1) == U) return Uri.TryCreate(text, UriKind.Absolute, out var direct) ? direct : null;
            return Uri.TryCreate(Str(args[1]), UriKind.Absolute, out var basis) && Uri.TryCreate(basis, text, out var parsed) ? parsed : null;
        }
        Obj Make(Uri uri)
        {
            var o = Create("URL");
            var query = Params(uri.Query);
            string original = Format(query);
            string Search()
            {
                var current = Format(query);
                return original == current ? uri.Query : current == "" ? "" : "?" + current;
            }
            Getter(o, "href", (_, _) => uri.GetLeftPart(UriPartial.Path) + Search() + uri.Fragment);
            Getter(o, "search", (_, _) => Search());
            Data(o, "origin", uri.GetLeftPart(UriPartial.Authority));
            Data(o, "protocol", uri.Scheme + ":");
            Data(o, "hostname", uri.Host);
            Data(o, "host", uri.Authority);
            Data(o, "port", uri.IsDefaultPort ? "" : Index(uri.Port));
            Data(o, "pathname", uri.AbsolutePath);
            Data(o, "hash", uri.Fragment);
            Data(o, "searchParams", query);
            return o;
        }
        var ctor = Builtin("URL", 1, (_, _) => throw Fail("Expected new"), (_, a) => Make(ParseUrl(a) ?? throw Fail("Invalid URL")));
        Fn(ctor, "canParse", 1, (_, a) => ParseUrl(a) != null);
        Fn(ctor, "parse", 1, (_, a) => ParseUrl(a) is { } u ? Make(u) : null);
        Fn(url, "toString", 0, (x, _) => Get(x, "href"));
        Fn(url, "toJSON", 0, (x, _) => Get(x, "href"));
    }
}
