namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj KeyedPromises(Obj ctor, object? input, bool settled)
    {
        var result = NewCapability(ctor);
        var values = store.Create();
        int pending = 1;
        object? Complete() => --pending == 0 ? Call(result.Resolve, U, values) : U;
        try
        {
            var resolve = Get(ctor, "resolve");
            if (!Callable(resolve)) throw Fail("Expected a resolve method");
            var obj = Require(input);
            foreach (var key in Keys(obj))
            {
                if (Own(obj, key)?.Enumerable != true) continue;
                var value = Get(obj, key);
                // Reserve the key now. The reactions can run in any order.
                Data(values, key, U, A.Ordinary);
                var p = Call(resolve, ctor, value);
                bool used = false;
                Obj Handler(bool reject) => Native("", 1, (_, a) =>
                {
                    if (used) return U;
                    used = true;
                    var item = Arg(a);
                    if (settled)
                    {
                        var entry = Create();
                        Data(entry, "status", reject ? "rejected" : "fulfilled", A.Ordinary);
                        Data(entry, reject ? "reason" : "value", item, A.Ordinary);
                        item = entry;
                    }
                    Data(values, key, item, A.Ordinary);
                    return Complete();
                });
                pending++;
                Call(Get(p, "then"), p, Handler(false), settled ? Handler(true) : result.Reject);
            }
            Complete();
        }
        catch (Thrown e) { Call(result.Reject, U, e.Value); }
        return result.Object;
    }
}
