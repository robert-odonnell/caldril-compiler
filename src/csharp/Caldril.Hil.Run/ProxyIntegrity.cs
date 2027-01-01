namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private bool IsArray(object? x)
    {
        while (x is Obj o && proxies.TryGetValue(o, out var p))
        {
            if (p.Handler == null) throw Fail("Revoked proxy");
            x = p.Target;
        }
        return x is Obj { IsArray: true };
    }

    private bool Extensible(Obj o)
    {
        if (!proxies.TryGetValue(o, out var p)) return o.Extensible;
        var result = Trap(p, "isExtensible");
        bool actual = Extensible(p.Target);
        if (result != Early && Truth(result) != actual) throw Fail("Invalid proxy extensibility");
        return actual;
    }

    private bool Prevent(Obj o)
    {
        if (views.TryGetValue(o, out var view) && !view.Data && view.Block.Maximum != null) return false;
        if (!proxies.TryGetValue(o, out var p)) { o.PreventExtensions(); return true; }
        var result = Trap(p, "preventExtensions");
        if (result == Early) return Prevent(p.Target);
        if (!Truth(result)) return false;
        if (Extensible(p.Target)) throw Fail("Proxy target remains extensible");
        return true;
    }

    private Obj? Parent(Obj o)
    {
        if (!proxies.TryGetValue(o, out var p)) return o.Prototype;
        var result = Trap(p, "getPrototypeOf");
        if (result == Early) return Parent(p.Target);
        var prototype = Prototype(result);
        if (!Extensible(p.Target) && Parent(p.Target) != prototype) throw Fail("Incompatible proxy prototype");
        return prototype;
    }

    private bool SetParent(Obj o, Obj? prototype)
    {
        if (!proxies.TryGetValue(o, out var p))
            return o == prototypes["Object"] ? prototype == null : o.SetPrototype(prototype);
        var result = Trap(p, "setPrototypeOf", (object?)prototype);
        if (result == Early) return SetParent(p.Target, prototype);
        if (!Truth(result)) return false;
        if (!Extensible(p.Target) && Parent(p.Target) != prototype) throw Fail("Proxy did not change prototype");
        return true;
    }

    private sealed record Change(Obj Fields, Func<Property?, Property> Complete, bool Lock, bool ReadOnly);
    private bool DefineChange(Obj o, Key key, Change change)
    {
        if (!proxies.TryGetValue(o, out var p)) return TryDefine(o, key, change.Complete(Own(o, key)));
        var result = Trap(p, "defineProperty", KeyValue(key), change.Fields);
        if (result == Early) return DefineChange(p.Target, key, change);
        if (!Truth(result)) return false;
        var old = Own(p.Target, key);
        bool extensible = Extensible(p.Target);
        if (old == null ? !extensible || change.Lock : !old.Allows(change.Complete(old)) ||
            old.Configurable && change.Lock || !old.Configurable && old.Writable && change.ReadOnly)
            throw Fail("Invalid proxy definition");
        return true;
    }

    private object? Integrity(string name, object? value)
    {
        bool test = name is "isSealed" or "isFrozen";
        bool freeze = name is "freeze" or "isFrozen";
        if (value is not Obj o) return test ? true : value;
        if (test && Extensible(o)) return false;
        if (!test && !Prevent(o)) throw Fail("Cannot prevent extensions");
        foreach (var key in Keys(o).ToList())
        {
            if (test)
            {
                if (Own(o, key) is { } p && (p.Configurable || freeze && p.Writable)) return false;
                continue;
            }
            var desc = store.Create();
            if (freeze)
            {
                if (Own(o, key) is not { } old) continue;
                if (!old.IsAccessor) Data(desc, "writable", false, A.Ordinary);
            }
            Data(desc, "configurable", false, A.Ordinary);
            if (!DefineChange(o, key, Description(desc))) throw Fail("Cannot change integrity");
        }
        return test ? true : o;
    }
}
