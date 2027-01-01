namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<(Obj Iterator, object? Next)> syncIterators = new();

    private Obj AsyncFromSync(Obj iterator)
    {
        if (!prototypes.TryGetValue("AsyncFromSyncIterator", out var proto))
        {
            proto = prototypes["AsyncFromSyncIterator"] = Create("AsyncIterator");
            foreach (string method in new[] { "next", "return", "throw" })
                Fn(proto, method, 1, (x, a) => SyncStep(x, method, a));
        }
        var wrapper = store.Create(proto);
        syncIterators[wrapper] = (iterator, Get(iterator, "next"));
        return wrapper;
    }

    // The wrapper resolves a promise for an iterator result. Its caller
    // awaits that promise, separately from the reaction on the value.
    private Obj SyncStep(object? wrapper, string method, object?[] args)
    {
        var reply = Pending();
        try
        {
            if (wrapper is not Obj obj || !syncIterators.TryGetValue(obj, out var record))
                throw Fail("Invalid async-from-sync receiver");
            var (iterator, next) = record;
            var fn = method == "next" ? next : Get(iterator, method);
            if (Absent(fn) && method == "return")
            {
                Resolve(reply, Pair(Arg(args), true));
                return reply.Object;
            }
            if (Absent(fn) && method == "throw")
            {
                new Cursor(this, iterator, next).Close();
                throw Fail("Iterator has no throw method");
            }
            var pair = Require(Call(fn, iterator, args));
            bool done = Truth(Get(pair, "done"));
            var value = Get(pair, "value");
            void Close()
            {
                if (!done && method != "return") CloseAll([new(this, iterator, next)], true);
            }
            Promise promise;
            try { promise = Resolved(value); }
            catch (Thrown) { Close(); throw; }
            Observe(promise, () =>
            {
                if (promise.Rejected)
                {
                    Close();
                    Settle(reply, promise.Result, true);
                }
                else Resolve(reply, Pair(promise.Result, done));
            });
        }
        catch (Thrown error) { Settle(reply, error.Value, true); }
        return reply.Object;
    }
}
