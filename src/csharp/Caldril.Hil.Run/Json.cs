using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<string> rawJson = new();

    private void Json()
    {
        var json = Create();
        Data(global, "JSON", json);
        Data(json, Sym("toStringTag"), "JSON", A.Configurable);
        Fn(json, "isRawJSON", 1, (_, a) => Arg(a) is Obj obj && rawJson.ContainsKey(obj));
        Fn(json, "rawJSON", 1, (_, a) =>
        {
            string text = Str(Arg(a));
            if (text.Length == 0 || text[0] is '[' or '{' || char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[^1]))
                throw Fail("Expected a JSON primitive", "SyntaxError");
            new JsonReader(this, text).Parse(U);
            var obj = store.Create();
            Data(obj, "rawJSON", text, A.Enumerable);
            obj.PreventExtensions();
            rawJson[obj] = text;
            return obj;
        });
        Fn(json, "parse", 2, (_, a) => new JsonReader(this, Str(Arg(a))).Parse(Arg(a, 1)));
        Fn(json, "stringify", 3, (_, a) => Stringify(Arg(a), Arg(a, 1), Arg(a, 2)));
    }

    private static string Quote(string s)
    {
        var b = new StringBuilder("\"");
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsSurrogatePair(s, i)) { b.Append(c).Append(s[++i]); continue; }
            b.Append(c switch
            {
                '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", '\b' => "\\b", '\f' => "\\f",
                _ when c < ' ' || char.IsSurrogate(c) => "\\u" + ((int)c).ToString("x4", InvariantCulture),
                _ => c.ToString()
            });
        }
        return b.Append('"').ToString();
    }

    private object Stringify(object? value, object? replacer, object? spacer)
    {
        object? Unbox(object? x) => x is Obj box && boxes.TryGetValue(box, out var raw) ? raw switch
        {
            double => Num(box), string => Str(box), Symbol => x, _ => raw
        } : x;
        string[]? names = null;
        if (replacer is Obj list && IsArray(list))
        {
            long length = LengthOf(list);
            List<string> keys = [];
            for (long i = 0; i < length; i++)
            {
                Tick();
                var item = Get(list, Index(i));
                if (item is string or double || item is Obj box && boxes.GetValueOrDefault(box) is string or double)
                    keys.Add(Str(item));
            }
            names = [.. keys.Distinct(StringComparer.Ordinal)];
        }
        string gap = Unbox(spacer) switch
        {
            double n => new string(' ', (int)Math.Clamp(Truncate(n), 0, 10)),
            string s => s[..Math.Min(10, s.Length)], _ => ""
        };
        HashSet<Obj> active = [];
        var root = Create();
        Data(root, "", value, A.Ordinary);
        return Encode(root, "", "") ?? U;

        string? Encode(Obj holder, string key, string indent)
        {
            Tick();
            var x = Get(holder, key);
            if (x is Obj or BigInteger)
            {
                var toJson = Get(x, "toJSON");
                if (Callable(toJson)) x = Call(toJson, x, key);
            }
            if (Callable(replacer)) x = Call(replacer, holder, key, x);
            x = Unbox(x);
            if (x == U || x is Symbol || Callable(x)) return null;
            if (x is BigInteger) throw Fail("Cannot serialize BigInt");
            if (x is double d && !double.IsFinite(d)) return "null";
            if (x is string text) return Quote(text);
            if (x is not Obj o) return Str(x);
            if (rawJson.TryGetValue(o, out var raw)) return raw;
            if (!active.Add(o)) throw Fail("Circular JSON");
            if (active.Count > limits.Depth) throw Fail("Maximum call stack size exceeded", "RangeError");
            string inner = indent + gap;
            List<string> members = [];
            bool array = IsArray(o);
            if (array)
            {
                long count = LengthOf(o);
                for (long i = 0; i < count; i++) members.Add(Encode(o, Index(i), inner) ?? "null");
            }
            else
            {
                var keys = names ?? [.. Keys(o).Where(k => k.Kind == Caldril.Shapes.KeyKind.Text && Own(o, k)?.Enumerable == true).Select(k => k.Name)];
                foreach (var k in keys)
                    if (Encode(o, k, inner) is { } item) members.Add(Quote(k) + (gap.Length == 0 ? ":" : ": ") + item);
            }
            active.Remove(o);
            string prefix = gap.Length == 0 || members.Count == 0 ? "" : "\n" + inner;
            string suffix = prefix.Length == 0 ? "" : "\n" + indent;
            return (array ? "[" : "{") + prefix + string.Join("," + prefix, members) + suffix + (array ? "]" : "}");
        }
    }
}
