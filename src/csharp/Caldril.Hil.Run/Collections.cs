namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly Dictionary<string, Symbol> registry = new(StringComparer.Ordinal);
    private void Getter(Obj o, Key key, Body get) =>
        Define(o, key, new(null, A.Accessor | A.Configurable, new(Native(FunctionName(key, FunctionKind.Getter), 0, get), null)));

    private void Symbols(Obj ctor)
    {
        Fn(ctor, "for", 1, (_, a) =>
        {
            var name = Str(Arg(a));
            return registry.TryGetValue(name, out var symbol) ? symbol : registry[name] = NewSymbol(name);
        });
        Fn(ctor, "keyFor", 1, (_, a) => Arg(a) is not Symbol s ? throw Fail("Expected a symbol") :
            s.Description != null && registry.GetValueOrDefault(s.Description) == s ? s.Description : U);
        var proto = prototypes["Symbol"];
        Getter(proto, "description", (x, _) => SymbolValue(x).Description ?? U);
        Data(proto, Sym("toPrimitive"), Native("[Symbol.toPrimitive]", 1, (x, _) => SymbolValue(x)), A.Configurable);
        Symbol SymbolValue(object? x) => (x is Obj o ? boxes.GetValueOrDefault(o) : x) as Symbol ?? throw Fail("Expected a symbol");
    }

    private sealed record Entry(object? Key, object? Value);
    private void Collections()
    {
        foreach (string name in new[] { "Map", "Set", "WeakMap", "WeakSet" })
        {
            bool weak = name.StartsWith("Weak", StringComparison.Ordinal), map = name.EndsWith("Map", StringComparison.Ordinal);
            string add = map ? "set" : "add";
            var proto = prototypes[name] = Create();
            Data(proto, Sym("toStringTag"), name, A.Configurable);
            // Leave deleted positions empty. A live iterator sees later insertions
            // even if clear() or delete() ran inside the callback.
            var weakEntries = new System.Runtime.CompilerServices.ConditionalWeakTable<Obj, System.Runtime.CompilerServices.ConditionalWeakTable<object, Entry>>();
            List<Entry?> Table(object? x) => x is Obj o && collections.TryGetValue(o, out var t) && t.Kind == name
                ? t.Items : throw Fail("Expected " + name);

            var constructor = Builtin(name, 0, (_, _) => throw Fail(name + " requires new"), (target, a) =>
            {
                var o = store.Create(ConstructorPrototype(target, name));
                collections[o] = (name, []);
                if (weak) weakEntries.Add(o, new());
                if (Absent(Arg(a))) return o;
                var fn = Get(o, add);
                if (!Callable(fn)) throw Fail("Invalid collection method");
                var it = Open(a[0]);
                foreach (var item in it.All())
                    try
                    {
                        if (map) Call(fn, o, Get(Require(item), "0"), Get(item, "1"));
                        else Call(fn, o, item);
                    }
                    catch (Thrown) { try { it.Close(); } catch (Thrown) { } throw; }
                return o;
            });
            Fn(proto, add, map ? 2 : 1, (x, a) =>
            {
                var table = Table(x);
                var key = Arg(a);
                if (weak && key is not Obj && (key is not Symbol s || registry.ContainsValue(s))) throw Fail("Invalid weak key");
                if (key is 0d) key = 0d;
                var item = new Entry(key, map ? Arg(a, 1) : key);
                if (weak) { weakEntries.GetOrCreateValue(Require(x)).AddOrUpdate(key!, item); return x; }
                int index = FindEntry(table, key);
                if (index < 0) table.Add(item);
                else table[index] = item;
                return x;
            });
            Fn(proto, "has", 1, (x, a) =>
            {
                var table = Table(x);
                return weak ? Arg(a) != null && weakEntries.GetOrCreateValue(Require(x)).TryGetValue(Arg(a)!, out _) : FindEntry(table, Arg(a)) >= 0;
            });
            if (map) Fn(proto, "get", 1, (x, a) =>
            {
                var table = Table(x);
                if (weak) return Arg(a) != null && weakEntries.GetOrCreateValue(Require(x)).TryGetValue(Arg(a)!, out var entry) ? entry.Value : U;
                int i = FindEntry(table, Arg(a));
                return i < 0 ? U : table[i]!.Value;
            });
            Fn(proto, "delete", 1, (x, a) =>
            {
                var table = Table(x);
                if (weak) return Arg(a) != null && weakEntries.GetOrCreateValue(Require(x)).Remove(Arg(a)!);
                int i = FindEntry(table, Arg(a));
                if (i >= 0) table[i] = null;
                return i >= 0;
            });
            if (map)
            {
                var insert = Get(proto, "set");
                foreach (bool computed in new[] { false, true })
                    Fn(proto, computed ? "getOrInsertComputed" : "getOrInsert", 2, (x, a) =>
                    {
                        var table = Table(x);
                        var key = weak ? WeakKey(Arg(a)) : Arg(a);
                        var value = Arg(a, 1);
                        if (computed && !Callable(value)) throw Fail("Expected a callback");
                        if (key is 0d) key = 0d;
                        if (weak)
                        {
                            if (weakEntries.GetOrCreateValue(Require(x)).TryGetValue(key!, out var old)) return old.Value;
                        }
                        else if (FindEntry(table, key) is int index && index >= 0) return table[index]!.Value;
                        if (computed) value = Call(value, U, key);
                        // The callback may have added the key in the meantime.
                        Call(insert, x, key, value);
                        return value;
                    });
            }
            if (weak) continue;
            Getter(constructor, Sym("species"), (x, _) => x);
            Getter(proto, "size", (x, _) => (double)Table(x).Count(e => e != null));
            Fn(proto, "clear", 0, (x, _) =>
            {
                var table = Table(x);
                for (int i = 0; i < table.Count; i++) table[i] = null;
                return U;
            });
            IEnumerable<Entry> EachEntry(List<Entry?> table)
            {
                for (int i = 0; i < table.Count; i++)
                    if (table[i] is { } e) yield return e;
            }
            Fn(proto, "forEach", 1, (x, a) =>
            {
                if (!Callable(Arg(a))) throw Fail("Expected a callback");
                foreach (var e in EachEntry(Table(x))) Call(a[0], Arg(a, 1), e.Value, e.Key, x);
                return U;
            });
            foreach (string kind in new[] { "entries", "keys", "values" })
                Fn(proto, kind, 0, (x, _) => Iterator(EachEntry(Table(x)).Select(e => kind switch
                {
                    "entries" => ArrayOf([e.Key, e.Value]), "keys" => e.Key, _ => e.Value
                }), name + " Iterator"));
            if (!map) Data(proto, "keys", Get(proto, "values"));
            Data(proto, Sym("iterator"), Get(proto, map ? "entries" : "values"));
        }
    }
}
