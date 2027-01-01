namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class Promise(Obj value)
    {
        internal Obj Object => value;
        internal object? Result;
        internal bool Done, Rejected;
        internal List<Action> Waiting = [];
    }
    private readonly ObjectTable<Promise> promises = new();

    private Promise Pending()
    {
        var obj = Create("Promise");
        return promises[obj] = new(obj);
    }

    private void Settle(Promise p, object? value, bool rejected)
    {
        if (p.Done) return;
        p.Done = true;
        p.Rejected = rejected;
        p.Result = value;
        foreach (var action in p.Waiting) jobs.Enqueue(action);
        p.Waiting.Clear();
    }

    private void Executor(Promise p, object? fn, object? receiver)
    {
        bool used = false;
        var resolve = Native("", 1, (_, a) =>
        {
            if (!used) { used = true; Resolve(p, Arg(a)); }
            return U;
        });
        var reject = Native("", 1, (_, a) =>
        {
            if (!used) { used = true; Settle(p, Arg(a), true); }
            return U;
        });
        try { Call(fn, receiver, resolve, reject); }
        catch (Thrown e) { if (!used) Settle(p, e.Value, true); }
    }

    private void Resolve(Promise p, object? x)
    {
        if (p.Done) return;
        if (p.Object == x) { Settle(p, Error("TypeError", "Promise cycle"), true); return; }
        if (x is Obj o)
        {
            object? then;
            try { then = Get(o, "then"); }
            catch (Thrown e) { Settle(p, e.Value, true); return; }
            if (Callable(then)) { jobs.Enqueue(Job(() => Executor(p, then, o))); return; }
        }
        Settle(p, x, false);
    }

    private Promise Resolved(object? x)
    {
        if (x is Obj o && promises.TryGetValue(o, out var existing) && Get(o, "constructor") == promiseConstructor) return existing;
        var p = Pending();
        Resolve(p, x);
        return p;
    }

    private void Observe(Promise p, Action reaction)
    {
        reaction = Job(reaction);
        if (p.Done) jobs.Enqueue(reaction);
        else p.Waiting.Add(reaction);
    }

    private Task<Completion> Await(object? value)
    {
        var p = Resolved(value);
        var completion = new TaskCompletionSource<Completion>();
        Observe(p, () =>
        {
            completion.SetResult(p.Rejected ? new(OpKind.Throw, p.Result, Place: at) : Normal(p.Result));
        });
        return completion.Task;
    }

    // Only the job queue completes awaits. A synchronous prefix runs before
    // this function returns its promise, including any calls before the first await.
    private Obj Async(Task<Completion> task)
    {
        var p = Pending();
        void Finish()
        {
            try
            {
                var result = task.GetAwaiter().GetResult();
                if (result.Throws) Settle(p, result.Value, true);
                else Resolve(p, result.Value);
            }
            catch (Thrown e) { Settle(p, e.Value, true); }
            catch (Stop e) { jobs.Enqueue(() => throw e); }
        }
        if (task.IsCompleted) Finish();
        else task.GetAwaiter().OnCompleted(Finish);
        return p.Object;
    }

    private Obj promiseConstructor { get => realm.PromiseConstructor; set => realm.PromiseConstructor = value; }
    private sealed record Capability(Obj Object, Obj Resolve, Obj Reject);
    private Capability NewCapability(object? ctor)
    {
        object? resolve = U, reject = U;
        var executor = Native("", 2, (_, a) =>
        {
            if (resolve != U || reject != U) throw Fail("Promise executor called twice");
            resolve = Arg(a);
            reject = Arg(a, 1);
            return U;
        });
        var result = Construct(ctor, [executor]);
        if (!Callable(resolve) || !Callable(reject)) throw Fail("Invalid promise constructor");
        return new(result, Require(resolve), Require(reject));
    }

    private Obj PromiseResolve(Obj ctor, object? x)
    {
        if (x is Obj o && promises.ContainsKey(o) && Get(o, "constructor") == ctor) return o;
        var p = NewCapability(ctor);
        Call(p.Resolve, U, x);
        return p.Object;
    }

    private Obj Then(object? self, object? yes, object? no)
    {
        if (self is not Obj obj || !promises.TryGetValue(obj, out var p)) throw Fail("Expected a promise");
        var child = NewCapability(Species(obj, promiseConstructor));
        Observe(p, () =>
        {
            var fn = p.Rejected ? no : yes;
            if (!Callable(fn)) { Call(p.Rejected ? child.Reject : child.Resolve, U, p.Result); return; }
            var result = Apply(fn, U, [p.Result]);
            Call(result.Throws ? child.Reject : child.Resolve, U, result.Value);
        });
        return child.Object;
    }

    private object? Finally(object? self, object? fn)
    {
        var ctor = Species(Require(self), promiseConstructor);
        object? Handler(bool reject) => !Callable(fn) ? fn : Native("", 1, (_, a) =>
        {
            var cleanup = PromiseResolve(ctor, Call(fn, U));
            var continuation = Native("", 0, (_, _) => reject ? new Completion(OpKind.Throw, Arg(a), Place: at) : Arg(a));
            return Call(Get(cleanup, "then"), cleanup, continuation);
        });
        return Call(Get(self, "then"), self, Handler(false), Handler(true));
    }

    private void Promises()
    {
        Jobs();
        var proto = prototypes["Promise"] = Create();
        var ctor = promiseConstructor = Builtin("Promise", 1, (_, _) => throw Fail("Promise requires new"), (target, a) =>
        {
            if (!Callable(Arg(a))) throw Fail("Expected a promise executor");
            var parent = ConstructorPrototype(target, "Promise");
            var p = Pending();
            p.Object.SetPrototype(parent);
            Executor(p, a[0], U);
            return p.Object;
        });
        Data(proto, Sym("toStringTag"), "Promise", A.Configurable);
        Getter(ctor, Sym("species"), (x, _) => x);
        Fn(ctor, "resolve", 1, (x, a) => PromiseResolve(Require(x), Arg(a)));
        Fn(ctor, "reject", 1, (x, a) =>
        {
            var p = NewCapability(x);
            Call(p.Reject, U, Arg(a));
            return p.Object;
        });
        Fn(proto, "then", 2, (x, a) => Then(x, Arg(a), Arg(a, 1)));
        Fn(proto, "catch", 1, (x, a) => Call(Get(x, "then"), x, U, Arg(a)));
        Fn(proto, "finally", 1, (x, a) => Finally(x, Arg(a)));
        foreach (string name in new[] { "all", "allSettled", "any", "race" })
            Fn(ctor, name, 1, (x, a) => Combine(name, Require(x), Arg(a)));
    }
}
