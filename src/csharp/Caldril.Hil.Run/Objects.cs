namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private const A Hidden = A.Writable | A.Configurable;
    private readonly ObjectTable<object> boxes = new();
    private sealed class Symbol(string? description, Key key)
    {
        internal Key Key => key;
        internal string? Description => description;
        public override string ToString() => $"Symbol({description})";
    }
    // A symbol key carries the very same string as its symbol. Keep the
    // symbol alive while any property or descriptor still has that key.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<string, Symbol> symbols = new();
    private long symbolCount;
    private readonly Dictionary<string, Symbol> wellKnown = new(StringComparer.Ordinal);
    private Symbol NewSymbol(string? description)
    {
        var key = new Key(new string(Index(symbolCount++).AsSpan()), Caldril.Shapes.KeyKind.Symbol);
        var symbol = new Symbol(description, key);
        symbols.Add(key.Name, symbol);
        return symbol;
    }
    private Symbol SymbolOf(Key key) => symbols.TryGetValue(key.Name, out var symbol) ? symbol : throw new InvalidOperationException();
    private Key Sym(string name) => wellKnown[name].Key;
    private static string Index(long i) => i.ToString(InvariantCulture);
    private string StrKey(Key key) => key.Kind == Caldril.Shapes.KeyKind.Symbol ? "[" + SymbolOf(key) + "]" : key.Name;
    private object KeyValue(Key key) => key.Kind == Caldril.Shapes.KeyKind.Symbol ? SymbolOf(key) : key.Name;
    private Key ToKey(object? value)
    {
        var key = Primitive(value, "string");
        return key is Symbol s ? s.Key : Str(key);
    }
    private Key Member(string name) => name.StartsWith("[Symbol.", StringComparison.Ordinal) && name.EndsWith(']') &&
        wellKnown.TryGetValue(name[8..^1], out var s) ? s.Key : name;

    private Obj Create(string kind = "Object") => store.Create(prototypes[kind], kind == "Array");
    private static bool Absent(object? x) => x == null || x == U;
    private Obj Require(object? x) => x as Obj ?? throw Fail("Expected an object");
    private Obj Box(object? value)
    {
        if (value is Obj o) return o;
        if (Absent(value)) throw Fail("Cannot convert " + Str(value) + " to object");
        var box = Create(value switch { string => "String", Symbol => "Symbol", BigInteger => "BigInt", bool => "Boolean", _ => "Number" });
        boxes[box] = value!;
        if (value is string text)
        {
            Data(box, "length", (double)text.Length, A.None);
            for (int i = 0; i < text.Length; i++) { Tick(); Data(box, Index(i), text[i].ToString(), A.Enumerable); }
        }
        return box;
    }

    private void Data(Obj obj, Key key, object? value, A flags = Hidden) => Define(obj, key, new(value, flags));
    private void Define(Obj obj, Key key, Property p)
    {
        if (!TryDefine(obj, key, p)) throw Fail("Cannot define " + StrKey(key));
    }
    private bool TryDefine(Obj obj, Key key, Property p)
    {
        Tick();
        ReadNamespace(obj, key);
        if (NumericKey(obj, key, out var view, out int index))
        {
            if (index < 0) return false;
            if (view.Block.Immutable) return p.Flags == A.Enumerable && SameValue(p.Value, Get(obj, key));
            if (p.Flags != A.Ordinary) return false;
            var bits = Bits(view.Kind, p.Value);
            if (index < view.Count) WriteBytes(view, index * view.Width, view.Width, true, bits);
            return true;
        }
        if (live.TryGetValue((obj, key), out var read))
            return p.Flags == (A.Writable | A.Enumerable) && SameValue(p.Value, read());
        if (proxies.ContainsKey(obj))
            return DefineChange(obj, key, new(Require(Descriptor(p)), _ => p, !p.Configurable, !p.IsAccessor && !p.Writable));
        if (obj.IsArray && key == "length" && !p.IsAccessor)
        {
            uint n = UInt(Num(p.Value));
            if (n != Num(p.Value)) throw Fail("Invalid array length", "RangeError");
            p = p with { Value = (double)n };
        }
        if (!obj.Define(key, p)) return false;
        if (mapped.TryGetValue((obj, key), out var cell))
        {
            if (!p.IsAccessor) cell.Value = p.Value;
            if (!p.Writable) mapped.Remove((obj, key));
        }
        return true;
    }

    private Obj ArrayOf(IEnumerable<object?> values)
    {
        var a = Create("Array");
        foreach (var value in values) Append(a, value);
        return a;
    }
    private void Append(Obj a, object? value) => Data(a, Index(a.Length), value, A.Ordinary);

    private object? Get(object? target, Key key)
    {
        if (target is string s)
        {
            if (key == "length") return (double)s.Length;
            if (Obj.Index(key) is uint i && i < s.Length) return s[(int)i].ToString();
            return Read(prototypes["String"], key, s);
        }
        return Read(Box(target), key, target);
    }
    private object? Read(Obj target, Key key, object? receiver)
    {
        ReadNamespace(target, key);
        if (NumericKey(target, key, out var view, out int index))
            return index < 0 ? U : ReadBytes(view, index * view.Width, view.Kind, view.Width, true);
        if (proxies.TryGetValue(target, out var proxy)) return ProxyRead(proxy, key, receiver);
        if (live.TryGetValue((target, key), out var read)) return read();
        if (mapped.TryGetValue((target, key), out var cell)) return cell.Value;
        if (target.Own(key) is not { } p) return target.Prototype == null ? U : Read(target.Prototype, key, receiver);
        if (p.Accessors == null) return p.Value;
        return p.Accessors.Get is { } get ? Call(get, receiver) : U;
    }

    private bool Set(Obj target, Key key, object? value, object? receiver)
    {
        bool numeric = NumericKey(target, key, out var view, out int index);
        if (numeric)
        {
            if (view.Block.Immutable) return false;
            if (receiver == target)
            {
                // Conversion can resize or detach the buffer, even for an invalid index.
                var bits = Bits(view.Kind, value);
                NumericKey(target, key, out view, out index);
                if (index >= 0) WriteBytes(view, index * view.Width, view.Width, true, bits);
                return true;
            }
            if (index < 0) return true;
        }
        if (proxies.TryGetValue(target, out var proxy)) return ProxyWrite(proxy, key, value, receiver);
        if (deferred.ContainsKey(target) || live.ContainsKey((target, key))) return false;
        var p = numeric ? Own(target, key) : target.Own(key);
        if (p == null && target.Prototype is { } parent) return Set(parent, key, value, receiver);
        if (p?.Accessors != null)
        {
            if (p.Accessors.Set is not { } set) return false;
            Call(set, receiver, value);
            return true;
        }
        if (p is { Writable: false } || receiver is not Obj obj) return false;
        var own = Own(obj, key);
        if (own is { Writable: false } || own?.IsAccessor == true) return false;
        if (own == null) return TryDefine(obj, key, new(value));
        if (!proxies.ContainsKey(obj)) return TryDefine(obj, key, own with { Value = value });
        var fields = Create();
        Data(fields, "value", value, A.Ordinary);
        return DefineChange(obj, key, new(fields, old => new(value, old?.Flags ?? A.None), false, false));
    }
    private void Put(Obj obj, Key key, object? value)
    {
        if (!Set(obj, key, value, obj)) throw Fail("Cannot write " + StrKey(key));
    }

    private void Copy(Obj obj, object? source, HashSet<Key>? excluded = null)
    {
        if (Absent(source) && excluded == null) return;
        var from = Box(source);
        foreach (var key in Keys(from))
            if (excluded?.Contains(key) != true && Own(from, key) is { Enumerable: true })
                Data(obj, key, Get(from, key), A.Ordinary);
    }

    private void Method(Obj obj, Key key, Obj code, FunctionKind kind, bool enumerable)
    {
        A flags = A.Configurable | (enumerable ? A.Enumerable : 0);
        if (kind == FunctionKind.Method) Data(obj, key, code, flags | A.Writable);
        else
        {
            var old = obj.Own(key)?.Accessors;
            Define(obj, key, new(null, flags | A.Accessor, kind == FunctionKind.Getter
                ? new(code, old?.Set) : new(old?.Get, code)));
        }
    }
}
