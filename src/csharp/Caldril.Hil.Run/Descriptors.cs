namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private static bool SameValue(object? x, object? y) => Equals(x, y) &&
        !(x is 0d && y is 0d && double.IsNegative((double)x) != double.IsNegative((double)y));

    private Property? Own(Obj obj, Key key)
    {
        ReadNamespace(obj, key);
        if (NumericKey(obj, key, out var view, out int index))
            return index < 0 ? null : new(Get(obj, key), view.Block.Immutable ? A.Enumerable : A.Ordinary);
        if (proxies.TryGetValue(obj, out var proxy)) return ProxyOwn(proxy, key);
        if (obj.Own(key) is not { } old) return null;
        if (live.TryGetValue((obj, key), out var read)) return old with { Value = read() };
        if (mapped.TryGetValue((obj, key), out var cell)) return old with { Value = cell.Value };
        return old;
    }

    private object Descriptor(Property? p)
    {
        if (p == null) return U;
        var o = Create();
        if (p.Accessors != null)
        {
            Data(o, "get", p.Accessors.Get ?? U, A.Ordinary);
            Data(o, "set", p.Accessors.Set ?? U, A.Ordinary);
        }
        else
        {
            Data(o, "value", p.Value, A.Ordinary);
            Data(o, "writable", p.Writable, A.Ordinary);
        }
        Data(o, "enumerable", p.Enumerable, A.Ordinary);
        Data(o, "configurable", p.Configurable, A.Ordinary);
        return o;
    }

    private Change Description(object? target)
    {
        var desc = Require(target);
        object? Field(string key) => Has(desc, key) ? Get(desc, key) : Early;
        var enumerable = Field("enumerable");
        var configurable = Field("configurable");
        var value = Field("value");
        var writable = Field("writable");
        object? Accessor(string key)
        {
            var fn = Field(key);
            return fn == Early || fn == U || Callable(fn) ? fn : throw Fail("Invalid accessor");
        }
        var get = Accessor("get");
        var set = Accessor("set");
        bool access = get != Early || set != Early, data = value != Early || writable != Early;
        if (access && data) throw Fail("Invalid descriptor");
        var fields = Create();
        void Add(string name, object? item, bool flag = false)
        {
            if (item != Early) Data(fields, name, flag ? Truth(item) : item, A.Ordinary);
        }
        Add("value", value);
        Add("writable", writable, true);
        Add("get", get);
        Add("set", set);
        Add("enumerable", enumerable, true);
        Add("configurable", configurable, true);
        return new(fields, old =>
        {
            A flags = (enumerable == Early ? old?.Enumerable == true : Truth(enumerable)) ? A.Enumerable : A.None;
            if (configurable == Early ? old?.Configurable == true : Truth(configurable)) flags |= A.Configurable;
            if (access || !data && old?.IsAccessor == true)
                return new(null, flags | A.Accessor, new(get == Early ? old?.Accessors?.Get : get == U ? null : get,
                    set == Early ? old?.Accessors?.Set : set == U ? null : set));
            if (writable == Early ? old?.Writable == true : Truth(writable)) flags |= A.Writable;
            return new(value != Early ? value : old is { IsAccessor: false } ? old.Value : U, flags);
        }, configurable != Early && !Truth(configurable), writable != Early && !Truth(writable));
    }

    private Obj DefineMany(Obj target, object? descriptors)
    {
        var obj = Box(descriptors);
        var list = Keys(obj).Where(k => Own(obj, k)?.Enumerable == true)
            .Select(k => (Key: k, Make: Description(Get(obj, k)))).ToList();
        foreach (var (key, make) in list) if (!DefineChange(target, key, make)) throw Fail("Cannot define property");
        return target;
    }

    private Obj? Prototype(object? x) => x == null ? null : Require(x);
    private IEnumerable<Key> Keys(Obj o)
    {
        ReadNamespace(o);
        return views.TryGetValue(o, out var view) && view.Kind != "DataView" ?
            Enumerable.Range(0, view.Count).Select(i => new Key(Index(i))).Concat(o.OwnKeys()) :
        proxies.TryGetValue(o, out var proxy) ? ProxyKeys(proxy) : namespaces.ContainsValue(o) ?
        o.OwnKeys().OrderBy(k => k.Kind).ThenBy(k => k.Name, StringComparer.Ordinal) : o.OwnKeys();
    }

    private void ObjectLibrary()
    {
        var ctor = Require(Get(global, "Object"));
        var proto = prototypes["Object"];
        Fn(ctor, "is", 2, (_, a) => SameValue(Arg(a), Arg(a, 1)));
        Fn(ctor, "hasOwn", 2, (_, a) => Own(Box(Arg(a)), ToKey(Arg(a, 1))) != null);
        Property? PropertyOf(object? receiver, object? key)
        {
            var name = ToKey(key);
            return Own(Box(receiver), name);
        }
        Fn(proto, "hasOwnProperty", 1, (x, a) => PropertyOf(x, Arg(a)) != null);
        Fn(proto, "propertyIsEnumerable", 1, (x, a) => PropertyOf(x, Arg(a))?.Enumerable == true);
        Fn(proto, "isPrototypeOf", 1, (x, a) =>
        {
            if (Arg(a) is not Obj o) return false;
            var self = Box(x);
            for (var p = Parent(o); p != null; p = Parent(p)) if (p == self) return true;
            return false;
        });
        Define(proto, "__proto__", new(null, A.Configurable | A.Accessor,
            new(Native("get __proto__", 0, (x, _) => Parent(Box(x))), Native("set __proto__", 1, (x, a) =>
            {
                if (Absent(x)) throw Fail("Missing prototype receiver");
                if (x is Obj o && Arg(a) is null or Obj && !SetParent(o, (Obj?)Arg(a))) throw Fail("Invalid prototype");
                return U;
            }))));
        Fn(ctor, "create", 2, (_, a) =>
        {
            var o = store.Create(Prototype(Arg(a)));
            return Arg(a, 1) == U ? o : DefineMany(o, a[1]);
        });
        Fn(ctor, "defineProperties", 2, (_, a) => DefineMany(Require(Arg(a)), Arg(a, 1)));
        Fn(ctor, "getOwnPropertyDescriptors", 1, (_, a) =>
        {
            var obj = Box(Arg(a));
            var result = Create();
            foreach (var key in Keys(obj)) if (Own(obj, key) is { } p) Data(result, key, Descriptor(p), A.Ordinary);
            return result;
        });
        foreach (string name in new[] { "keys", "values", "entries", "getOwnPropertyNames", "getOwnPropertySymbols" })
            Fn(ctor, name, 1, (_, a) =>
            {
                var o = Box(Arg(a));
                var result = Create("Array");
                foreach (var k in Keys(o))
                {
                    if ((k.Kind == Caldril.Shapes.KeyKind.Symbol) != (name == "getOwnPropertySymbols")) continue;
                    if (name is "keys" or "values" or "entries" && Own(o, k)?.Enumerable != true) continue;
                    Append(result, name switch
                    {
                        "values" => Get(o, k), "entries" => ArrayOf([k.Name, Get(o, k)]), _ => KeyValue(k)
                    });
                }
                return result;
            });
        Fn(ctor, "assign", 2, (_, a) =>
        {
            var obj = Box(Arg(a));
            foreach (var source in a.Skip(1).Where(item => !Absent(item)))
            {
                var from = Box(source);
                foreach (var key in Keys(from))
                    if (Own(from, key)?.Enumerable == true) Put(obj, key, Get(from, key));
            }
            return obj;
        });
        Fn(ctor, "fromEntries", 1, (_, a) =>
        {
            var o = Create();
            var it = Open(Arg(a));
            try
            {
                foreach (var item in it.All())
                {
                    var key = Get(Require(item), "0");
                    var v = Get(item, "1");
                    Data(o, ToKey(key), v, A.Ordinary);
                }
            }
            catch (Thrown) { CloseAll([it], true); throw; }
            return o;
        });
        foreach (string name in new[] { "freeze", "seal", "isFrozen", "isSealed" })
            Fn(ctor, name, 1, (_, a) => Integrity(name, Arg(a)));
        LegacyAccessors(proto);
        Reflection(ctor);
    }
}
