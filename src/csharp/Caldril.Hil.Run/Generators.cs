namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // A suspended body holds the continuation of its yield. Resuming runs that
    // continuation on this same thread up to the next yield or completion.
    private sealed class Generator
    {
        internal TaskCompletionSource? Signal;
        internal TaskCompletionSource<Completion>? Resume;
        internal Task<Completion>? Body;
        internal object? Current;
        internal bool Running, Done, Delegated;
    }

    private Obj GeneratorObject(Obj fun, Func<Generator, Task<Completion>> start)
    {
        var iterator = store.Create(Get(fun, "prototype") as Obj ?? prototypes["Generator"]);
        uncloneable[iterator] = true;
        var g = new Generator();
        generators[iterator] = (method, value) => Advance(g, method, value, start);
        return iterator;
    }

    private Completion Advance(Generator g, string method, object? value, Func<Generator, Task<Completion>> start)
    {
        if (g.Running) return Failure(Fail("Generator is already running"));
        if (g.Done || g.Body == null && method != "next")
        {
            g.Done = true;
            if (method == "throw") return new(OpKind.Throw, value, Place: at);
            return Normal(Pair(method == "return" ? value : U, true));
        }
        g.Running = true;
        try
        {
            if (g.Body == null) g.Body = start(g);
            else Resume(g, method, value);
            if (!g.Body.IsCompleted) return Normal(g.Delegated ? g.Current : Pair(g.Current, false));
            g.Done = true;
            var result = g.Body.GetAwaiter().GetResult();
            return result.Abrupt ? result : Normal(Pair(result.Value, true));
        }
        finally { g.Running = false; }
    }

    private void Resume(Generator g, string method, object? value)
    {
        var resume = g.Resume!;
        g.Resume = null;
        resume.SetResult(method switch
        {
            "throw" => new(OpKind.Throw, value, Place: at),
            "return" => new(OpKind.Return, value),
            _ => Normal(value)
        });
    }

    private static Task<Completion> Yield(Generator g, object? value, bool delegated = false)
    {
        g.Current = value;
        g.Delegated = delegated;
        var resume = g.Resume = new();
        g.Signal?.TrySetResult();
        return resume.Task;
    }

    private async Task<Completion> Delegate(Generator g, object? source)
    {
        var async = g.Signal != null ? Get(source, Sym("asyncIterator")) : U;
        var iterator = Absent(async) ? StartIterator(source) : Require(Call(async, source));
        if (g.Signal != null && Absent(async)) iterator = AsyncFromSync(iterator);
        var next = Get(iterator, "next");
        string method = "next";
        object? received = U;
        while (true)
        {
            var fn = method == "next" ? next : Get(iterator, method);
            if (Absent(fn) && method == "return")
            {
                if (g.Signal != null) received = (await Await(received)).Unwrap();
                return new(OpKind.Return, received);
            }
            if (Absent(fn) && method == "throw")
            {
                if (g.Signal == null) new Cursor(this, iterator, next).Close();
                else
                {
                    var close = Get(iterator, "return");
                    if (!Absent(close)) Require((await Await(Call(close, iterator))).Unwrap());
                }
                throw Fail("Iterator has no throw method");
            }
            var item = Call(fn, iterator, received);
            var step = g.Signal == null ? Normal(item) : await Await(item);
            if (step.Abrupt) return step;
            var result = Require(step.Value);
            bool done = Truth(Get(result, "done"));
            // A synchronous yield* passes the result object through without reading value.
            Completion resume;
            if (g.Signal == null && !done) resume = await Yield(g, result, true);
            else
            {
                var value = Get(result, "value");
                if (done) return method == "return" ? new(OpKind.Return, value) : Normal(value);
                resume = await Yield(g, value);
            }
            received = resume.Value;
            method = resume.Kind switch { OpKind.Throw => "throw", OpKind.Return => "return", _ => "next" };
        }
    }
}
