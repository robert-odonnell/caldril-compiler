namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private async Task<object?> AwaitNative(object? x) => (await Await(x)).Unwrap();

    private async Task<Completion> FromAsync(object? receiver, object?[] args)
    {
        var source = Arg(args);
        var map = Arg(args, 1);
        if (map != U && !Callable(map)) throw Fail("Expected a mapper");
        var ctor = receiver is Obj c && constructors.ContainsKey(c) ? c : arrayConstructor;
        var async = Get(source, Sym("asyncIterator"));
        var fn = Absent(async) ? Get(source, Sym("iterator")) : async;
        if (Absent(fn))
        {
            var count = LengthOf(source);
            var array = Construct(ctor, [(double)count]);
            for (long i = 0; i < count; i++)
            {
                var x = await AwaitNative(Get(source, Index(i)));
                Data(array, Index(i), map == U ? x : await AwaitNative(Call(map, Arg(args, 2), x, (double)i)), A.Ordinary);
            }
            Put(array, "length", (double)count);
            return Normal(array);
        }
        var it = Require(Call(fn, source));
        if (Absent(async)) it = AsyncFromSync(it);
        var next = Get(it, "next");
        var result = Construct(ctor, []);
        long k = 0;
        while (true)
        {
            var pair = Require(await AwaitNative(Call(next, it)));
            if (Truth(Get(pair, "done"))) break;
            var x = Get(pair, "value");
            try
            {
                Data(result, Index(k), map == U ? x : await AwaitNative(Call(map, Arg(args, 2), x, (double)k)), A.Ordinary);
                k++;
            }
            catch (Thrown)
            {
                try
                {
                    var close = Get(it, "return");
                    if (!Absent(close)) await AwaitNative(Call(close, it));
                }
                catch (Thrown) { }
                throw;
            }
        }
        Put(result, "length", (double)k);
        return Normal(result);
    }

    private void AsyncLibrary()
    {
        var promise = Require(Get(global, "Promise"));
        Fn(promise, "withResolvers", 0, (x, _) =>
        {
            var p = NewCapability(x);
            var result = Create();
            Data(result, "promise", p.Object, A.Ordinary);
            Data(result, "resolve", p.Resolve, A.Ordinary);
            Data(result, "reject", p.Reject, A.Ordinary);
            return result;
        });
        foreach (string method in new[] { "allKeyed", "allSettledKeyed" })
            Fn(promise, method, 1, (x, a) => KeyedPromises(Require(x), Arg(a), method == "allSettledKeyed"));
        Fn(promise, "try", 1, (x, a) =>
        {
            var ctor = Require(x);
            var result = Apply(Arg(a), U, [.. a.Skip(1)]);
            if (!result.Throws) return PromiseResolve(ctor, result.Value);
            var p = NewCapability(ctor);
            Call(p.Reject, U, result.Value);
            return p.Object;
        });
        Fn(Require(Get(global, "Array")), "fromAsync", 1, (x, a) => Async(FromAsync(x, a)));
    }
}
