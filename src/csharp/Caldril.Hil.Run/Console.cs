namespace Caldril.Hil.Run;

// What `console.log` writes. The standard leaves it to whoever runs the program, so it is what the VM writes: an object by its members, one of
// a class with the name of the class before them or as its own `toString` says, a collection by what it holds, and a value whose contents say
// nothing as what it is. The VM goes by the type where a value does not tell: it writes a record's keys in quotes and leaves out what is
// `private`.
internal sealed partial class Machine
{
    // What lies inside this many others is left out.
    private const int WrittenLevels = 4;

    private string Display(object? x, int level = 0)
    {
        if (x is BigInteger big) return big.ToString(InvariantCulture) + "n";
        if (x is Symbol symbol) return symbol.ToString();
        if (x is double number && number == 0 && double.IsNegative(number)) return "-0";
        if (x is not Obj o) return Str(x);
        if (errors.TryGetValue(o, out var error)) return error;
        if (Callable(o)) return classes.Any(pair => pair.Value.Values.Any(made => made.Constructor == o)) ? "[class" + (NameOf(o) is { Length: > 0 } called ? " " + called : "") + "]" : "[Function]";
        if (promises.ContainsKey(o)) return "[Promise]";
        if (generators.ContainsKey(o) || iterators.ContainsKey(o)) return "[Iterator]";
        if (asyncGenerators.ContainsKey(o)) return "[AsyncIterator]";
        if (dateValues.TryGetValue(o, out var time)) return double.IsNaN(time) ? "Invalid Date" : Str(Call(Get(prototypes["Date"], "toISOString"), o));
        if (patterns.ContainsKey(o)) return Str(o);
        if (buffers.TryGetValue(o, out var bytes)) return "ArrayBuffer(" + Str((double)bytes.Length) + ")";

        var isShort = level >= WrittenLevels;
        if (views.TryGetValue(o, out var view))
            return view.Data ? $"DataView({view.Size})" : $"{view.Kind}Array({view.Count}) " + Listed("[", "]", "", Enumerable.Range(0, view.Count).Select(i => Part(Get(o, Index((uint)i)))));
        if (collections.TryGetValue(o, out var held))
        {
            if (held.Kind.StartsWith("Weak", StringComparison.Ordinal)) return "[" + held.Kind + "]";
            var entries = held.Items.OfType<Entry>().ToList();
            return $"{held.Kind}({entries.Count}) " + Listed("{", "}", " ", entries.Select(entry => held.Kind == "Set" ? Part(entry.Key) : Part(entry.Key) + " => " + Part(entry.Value)));
        }
        if (o.IsArray) return Listed("[", "]", "", Items());

        var name = "";
        for (var from = o; from != null && !prototypes.ContainsValue(from); from = from.Prototype)
        {
            if (from.Own("toString") is { IsAccessor: false, Value: Obj text } && Callable(text)) return Str(Call(text, o));
            if (name.Length == 0 && from != o && from.Own("constructor") is { IsAccessor: false, Value: Obj maker }) name = NameOf(maker) is { Length: > 0 } made ? made + " " : "class ";
        }
        return name + Listed("{", "}", " ", Members());

        string Part(object? value) => value is string text ? Quote(text) : Display(value, level + 1);
        string Shown(Property? p) => p == null ? "<hole>" : p.IsAccessor ? "[Accessor]" : Part(p.Value);
        string Listed(string open, string close, string space, IEnumerable<string> parts)
        {
            if (isShort) return open + "..." + close;
            List<string> all = [];
            foreach (var part in parts) { Tick(); all.Add(part); }
            return all.Count == 0 ? open + close : open + space + string.Join(", ", all) + space + close;
        }
        IEnumerable<string> Items()
        {
            for (uint i = 0; i < o.Length; i++) yield return Shown(o.Own(Index(i)));
        }
        IEnumerable<string> Members()
        {
            // spec: TS-MODULE-009(14), TS-MODULE-009(21). The stored
            // property can be a placeholder for a live binding. Read
            // its descriptor without calling an ordinary getter.
            foreach (var key in namespaces.ContainsValue(o) ? Keys(o) : o.OwnKeys())
                if (Own(o, key) is { Enumerable: true } p) yield return Name(StrKey(key)) + ": " + Shown(p);
        }
        static string Name(string key) => key.Length > 0 && !char.IsAsciiDigit(key[0]) && key.All(static c => char.IsLetterOrDigit(c) || c is '_' or '$') || key.StartsWith("[Symbol(", StringComparison.Ordinal) ? key : Quote(key);
        static string? NameOf(Obj maker) => maker.Own("name")?.Value as string;
    }
}
