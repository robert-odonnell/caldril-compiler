namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // GetPrototypeFromConstructor consults GetFunctionRealm for a fallback.
    // Even in one realm the getter can have revoked a proxy in the chain.
    private Obj ConstructorPrototype(Obj target, string fallback)
    {
        if (Get(target, "prototype") is Obj proto) return proto;
        while (true)
        {
            if (bound.TryGetValue(target, out var inner)) target = inner;
            else if (proxies.TryGetValue(target, out var proxy))
            {
                if (proxy.Handler == null) throw Fail("Revoked proxy");
                target = proxy.Target;
            }
            else return origins.GetValueOrDefault(target, realm).Prototypes[fallback];
        }
    }

    private object?[] Arguments(object? value)
    {
        var obj = Require(value);
        long n = LengthOf(obj);
        if (n > 1000000) throw Fail("Too many arguments", "RangeError");
        var args = new object?[n];
        for (int i = 0; i < n; i++) { Tick(); args[i] = Get(obj, Index(i)); }
        return args;
    }

    private readonly ObjectTable<Obj> bound = new();
    private Obj Bind(object? self, object?[] a)
    {
        if (!Callable(self)) throw Fail("Not callable");
        var target = Require(self);
        var prototype = Parent(target);
        var length = Own(target, "length") != null ? Get(target, "length") : null;
        double count = length is double d && !double.IsNaN(d) ? Math.Max(0, Math.Truncate(d) - Math.Max(a.Length - 1, 0)) : 0;
        var fn = Native("bound " + (Get(self, "name") as string ?? ""), 0,
            (_, args) => Call(target, Arg(a), [.. a.Skip(1), .. args]));
        Data(fn, "length", count, A.Configurable);
        fn.SetPrototype(prototype);
        bound[fn] = target;
        if (constructors.ContainsKey(target))
            constructors[fn] = (newTarget, args) => Build(target, [.. a.Skip(1), .. args], newTarget == fn ? target : newTarget);
        return fn;
    }

    private void Reflection(Obj ctor)
    {
        Fn(prototypes["Function"], "bind", 1, Bind);
        Fn(prototypes["Function"], "toString", 0, (x, _) => NativeText(x));
        var reflect = Create();
        Data(global, "Reflect", reflect);
        Data(reflect, Sym("toStringTag"), "Reflect", A.Configurable);
        Fn(reflect, "ownKeys", 1, (_, a) => ArrayOf(Keys(Require(Arg(a))).Select(KeyValue)));
        Fn(reflect, "get", 2, (_, a) => Read(Require(Arg(a)), ToKey(Arg(a, 1)), a.Length > 2 ? a[2] : a[0]));
        Fn(reflect, "set", 3, (_, a) => Set(Require(Arg(a)), ToKey(Arg(a, 1)), Arg(a, 2), a.Length > 3 ? a[3] : a[0]));
        Fn(reflect, "deleteProperty", 2, (_, a) => Delete(Require(Arg(a)), ToKey(Arg(a, 1))));
        Fn(reflect, "has", 2, (_, a) => Has(Require(Arg(a)), ToKey(Arg(a, 1))));
        Fn(reflect, "apply", 3, (_, a) => Callable(Arg(a))
            ? Call(a[0], Arg(a, 1), Arguments(Arg(a, 2))) : throw Fail("Expected a function"));
        Fn(reflect, "construct", 2, (_, a) =>
        {
            var constructor = Require(Arg(a));
            var target = a.Length > 2 ? Require(a[2]) : constructor;
            if (!constructors.ContainsKey(constructor) || !constructors.ContainsKey(target)) throw Fail("Expected a constructor");
            return Construct(constructor, Arguments(Arg(a, 1)), target);
        });
        foreach (var api in new[] { ctor, reflect })
        {
            bool strict = api == reflect;
            Obj Object(object? x) => strict ? Require(x) : Box(x);
            Fn(api, "getOwnPropertyDescriptor", 2, (_, a) => Descriptor(Own(Object(Arg(a)), ToKey(Arg(a, 1)))));
            Fn(api, "defineProperty", 3, (_, a) =>
            {
                var o = Require(Arg(a));
                var key = ToKey(Arg(a, 1));
                bool ok = DefineChange(o, key, Description(Arg(a, 2)));
                return strict ? ok : ok ? o : throw Fail("Cannot define " + StrKey(key));
            });
            Fn(api, "getPrototypeOf", 1, (_, a) => Parent(Object(Arg(a))));
            Fn(api, "setPrototypeOf", 2, (_, a) =>
            {
                var o = Object(Arg(a));
                var parent = Prototype(Arg(a, 1));
                bool ok = Arg(a) is not Obj || SetParent(o, parent);
                return strict ? ok : ok ? a[0] : throw Fail("Invalid prototype");
            });
            Fn(api, "isExtensible", 1, (_, a) => strict ? Extensible(Require(Arg(a))) : Arg(a) is Obj o && Extensible(o));
            Fn(api, "preventExtensions", 1, (_, a) =>
            {
                bool ok = !strict && Arg(a) is not Obj || Prevent(Require(Arg(a)));
                return strict ? ok : ok ? Arg(a) : throw Fail("Cannot prevent extensions");
            });
        }
    }
}
