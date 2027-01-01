namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<Realm> shadows = new();

    private void ShadowRealms()
    {
        var proto = prototypes["ShadowRealm"] = Create();
        Builtin("ShadowRealm", 0, (_, _) => throw Fail("ShadowRealm requires new"), (target, _) =>
        {
            var obj = store.Create(ConstructorPrototype(target, "ShadowRealm"));
            var inner = shadows[obj] = new();
            InRealm(inner, () =>
            {
                Library();
                foreach (var module in program.Modules.Where(m => !m.IsScript))
                    modules[module.File] = new(module.Start, null);
                foreach (var module in program.Modules.Where(m => !m.IsScript)) Link(module);
                return U;
            });
            return obj;
        });
        Data(proto, Sym("toStringTag"), "ShadowRealm", A.Configurable);
        Realm Inner(object? x) => shadows.GetValueOrDefault(Require(x)) ?? throw Fail("Expected a ShadowRealm");
        Fn(proto, "evaluate", 1, (x, a) =>
        {
            var inner = Inner(x);
            var script = Parse(Arg(a) as string ?? throw Fail("Expected source text"), new());
            // Parse errors belong to the caller. Anything thrown by execution stays inside.
            try
            {
                var value = InRealm(inner, () =>
                {
                    var frame = Script(script, null);
                    frame.Evaluated = true;
                    Instantiate(script, frame, null);
                    Execute(frame).GetAwaiter().GetResult().Unwrap();
                    return frame.Statement!.Value;
                });
                return Wrapped(value, inner);
            }
            catch (Thrown) { throw Fail("ShadowRealm evaluation failed"); }
        });
        Fn(proto, "importValue", 2, (x, a) =>
        {
            var inner = Inner(x);
            var specifier = Str(Arg(a));
            var name = Arg(a, 1) as string ?? throw Fail("Expected an export name");
            var caller = realm;
            var file = at.File;
            var promise = Pending();
            async Task Fetch()
            {
                try
                {
                    var path = ResolveFile(file, specifier);
                    (await LoadModule(path)).Unwrap();
                    var ns = Namespace(path);
                    if (ns.Own(name) == null) throw Fail("Missing export");
                    var value = Get(ns, name);
                    InRealm(caller, () => { Resolve(promise, Wrapped(value, inner)); return U; });
                }
                catch (Thrown)
                {
                    InRealm(caller, () => { Settle(promise, Error("TypeError", "ShadowRealm import failed"), true); return U; });
                }
            }
            jobs.Enqueue(() => InRealm(inner, () => { Watch(Fetch()); return U; }));
            return promise.Object;
        });
    }

    // GetWrappedValue never hands out the original function, even the second time.
    private object? Wrapped(object? value, Realm source)
    {
        if (value is not Obj target) return value;
        if (!Callable(target)) throw Fail("Only primitives and functions can cross realms");
        var destination = realm;
        try
        {
            var length = Own(target, "length") == null ? U : Get(target, "length");
            var wrapper = Native(Get(target, "name") as string ?? "", 0, (self, args) =>
            {
                try
                {
                    var result = InRealm(source, () =>
                    {
                        var arguments = args.Select(item => Wrapped(item, destination)).ToArray();
                        return Call(target, Wrapped(self, destination), arguments);
                    });
                    return Wrapped(result, source);
                }
                catch (Thrown) { throw Fail("Wrapped call failed"); }
            });
            Data(wrapper, "length", length is double n && n > 0 ? Math.Truncate(n) : 0d, A.Configurable);
            return wrapper;
        }
        catch (Thrown) { throw Fail("Cannot wrap function"); }
    }
}
