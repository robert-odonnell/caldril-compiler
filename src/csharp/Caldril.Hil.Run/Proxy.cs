namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class Proxy(Obj target, Obj handler)
    {
        internal Obj Target => target;
        internal Obj? Handler = handler;
    }
    private readonly ObjectTable<Proxy> proxies = new();

    private object? Trap(Proxy proxy, string method, params object?[] args)
    {
        if (proxy.Handler is not { } handler) throw Fail("Revoked proxy");
        Enter();
        try
        {
            var fn = Get(handler, method);
            return Absent(fn) ? Early : Call(fn, handler, [proxy.Target, .. args]);
        }
        finally { depth--; }
    }

    private void Proxies()
    {
        Obj Make(object?[] args)
        {
            var target = Require(Arg(args));
            var o = store.Create();
            var proxy = proxies[o] = new(target, Require(Arg(args, 1)));
            if (Callable(target))
                calls[o] = (self, a) =>
                {
                    var result = Trap(proxy, "apply", self, ArrayOf(a));
                    return result == Early ? Call(target, self, a) : result;
                };
            if (constructors.ContainsKey(target))
                constructors[o] = (newTarget, a) =>
                {
                    var result = Trap(proxy, "construct", ArrayOf(a), newTarget);
                    return result == Early ? Build(target, a, newTarget) : Normal(Require(result));
                };
            return o;
        }
        var ctor = Builtin("Proxy", 2, (_, _) => throw Fail("Proxy requires new"), (_, a) => Make(a));
        Fn(ctor, "revocable", 2, (_, a) =>
        {
            var proxy = Make(a);
            var result = Create();
            Put(result, "proxy", proxy);
            Put(result, "revoke", Native("", 0, (_, _) => { proxies[proxy].Handler = null; return U; }));
            return result;
        });
    }

    private object? ProxyRead(Proxy proxy, Key key, object? receiver)
    {
        var result = Trap(proxy, "get", KeyValue(key), receiver);
        if (result == Early) return Read(proxy.Target, key, receiver);
        if (Own(proxy.Target, key) is { Configurable: false, Writable: false } p &&
            (p.Accessors == null ? !SameValue(p.Value, result) : p.Accessors.Get == null && result != U))
            throw Fail("Proxy returned an incompatible value");
        return result;
    }

    private bool ProxyWrite(Proxy proxy, Key key, object? value, object? receiver)
    {
        var result = Trap(proxy, "set", KeyValue(key), value, receiver);
        if (result == Early) return Set(proxy.Target, key, value, receiver);
        if (!Truth(result)) return false;
        if (Own(proxy.Target, key) is { Configurable: false, Writable: false } p &&
            (p.Accessors == null ? !SameValue(p.Value, value) : p.Accessors.Set == null))
            throw Fail("Proxy cannot write this property");
        return true;
    }

    private Property? ProxyOwn(Proxy proxy, Key key)
    {
        var result = Trap(proxy, "getOwnPropertyDescriptor", KeyValue(key));
        if (result != Early && result != U && result is not Obj) throw Fail("Invalid proxy descriptor");
        var old = Own(proxy.Target, key);
        if (result == Early) return old;
        if (result == U)
        {
            if (old != null && (!old.Configurable || !Extensible(proxy.Target))) throw Fail("Proxy hid a property");
            return null;
        }
        bool extensible = Extensible(proxy.Target);
        var desc = Description(result).Complete(null);
        if ((old == null ? !extensible : !old.Allows(desc)) ||
            !desc.Configurable && (old is not { Configurable: false } || old.Writable && !desc.Writable))
            throw Fail("Invalid proxy descriptor");
        return desc;
    }

    private bool Has(Obj o, Key key)
    {
        ReadNamespace(o, key);
        if (NumericKey(o, key, out _, out int index)) return index >= 0;
        if (!proxies.TryGetValue(o, out var proxy)) return o.Own(key) != null || o.Prototype is { } parent && Has(parent, key);
        var result = Trap(proxy, "has", KeyValue(key));
        if (result == Early) return Has(proxy.Target, key);
        if (!Truth(result) && Own(proxy.Target, key) is { } p && (!p.Configurable || !Extensible(proxy.Target)))
            throw Fail("Proxy hid a property");
        return Truth(result);
    }

    private bool Delete(Obj o, Key key)
    {
        ReadNamespace(o, key);
        if (NumericKey(o, key, out _, out int index)) return index < 0;
        if (!proxies.TryGetValue(o, out var proxy))
        {
            if (!o.Delete(key)) return false;
            mapped.Remove((o, key));
            return true;
        }
        var result = Trap(proxy, "deleteProperty", KeyValue(key));
        if (result == Early) return Delete(proxy.Target, key);
        if (Truth(result) && Own(proxy.Target, key) is { } p && (!p.Configurable || !Extensible(proxy.Target)))
            throw Fail("Proxy cannot delete this property");
        return Truth(result);
    }

    private IEnumerable<Key> ProxyKeys(Proxy proxy)
    {
        var result = Trap(proxy, "ownKeys");
        if (result == Early) return Keys(proxy.Target);
        var list = Require(result);
        long length = LengthOf(list);
        List<Key> keys = [];
        for (long i = 0; i < length; i++)
        {
            Tick();
            var x = Get(list, Index(i));
            keys.Add(x is string or Symbol ? ToKey(x) : throw Fail("Invalid key"));
        }
        if (keys.Distinct().Count() != keys.Count) throw Fail("Duplicate proxy key");
        bool extensible = Extensible(proxy.Target);
        var own = Keys(proxy.Target).ToList();
        var required = own.Where(k => Own(proxy.Target, k)?.Configurable == false).ToList();
        if (required.Except(keys).Any() || !extensible && !own.ToHashSet().SetEquals(keys))
            throw Fail("Invalid proxy keys");
        return keys;
    }
}
