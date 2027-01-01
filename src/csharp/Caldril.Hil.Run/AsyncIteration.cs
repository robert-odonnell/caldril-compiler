namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private Obj AsyncGenerator(Obj fun, Func<Generator, Task<Completion>> start)
    {
        var iterator = store.Create(Get(fun, "prototype") as Obj ?? prototypes["AsyncGenerator"]);
        uncloneable[iterator] = true;
        var g = new Generator();
        Queue<(string Method, object? Value, Promise Reply)> requests = [];
        async Task Process()
        {
            while (requests.TryPeek(out var request))
            {
                var (method, value, reply) = request;
                try
                {
                    if (method == "return")
                    {
                        Completion awaited;
                        try { awaited = await Await(value); }
                        catch (Thrown error) { awaited = Failure(error); }
                        if (awaited.Throws) method = "throw";
                        value = awaited.Value;
                    }
                    if (g.Done || g.Body == null && method != "next")
                    {
                        g.Done = true;
                        if (method == "throw") Settle(reply, value, true);
                        else Resolve(reply, Pair(method == "return" ? value : U, true));
                    }
                    else
                    {
                        g.Signal = new();
                        if (g.Body == null)
                        {
                            g.Body = start(g);
                            if (!g.Body.IsCompleted) g.Body.GetAwaiter().OnCompleted(() => g.Signal.TrySetResult());
                        }
                        else Resume(g, method, value);
                        if (!g.Body.IsCompleted) await g.Signal.Task;
                        g.Done = g.Body.IsCompleted;
                        var result = g.Done ? await g.Body : Normal(g.Current);
                        if (result.Throws) Settle(reply, result.Value, true);
                        else Resolve(reply, Pair(result.Value, g.Done));
                    }
                }
                catch (Thrown e) { g.Done = true; Settle(reply, e.Value, true); }
                requests.Dequeue();
            }
        }
        asyncGenerators[iterator] = (method, value) =>
        {
            var p = Pending();
            requests.Enqueue((method, value, p));
            if (requests.Count == 1) Watch(Process());
            return p.Object;
        };
        return iterator;
    }

    private void Watch(Task task)
    {
        if (task.IsCompleted) task.GetAwaiter().GetResult();
        else task.GetAwaiter().OnCompleted(() =>
        {
            if (task.IsFaulted) jobs.Enqueue(() => task.GetAwaiter().GetResult());
        });
    }

    private async Task<Completion> AwaitEach(Frame env, Op op, object? x)
    {
        var async = Get(x, Sym("asyncIterator"));
        var iterator = Absent(async) ? AsyncFromSync(StartIterator(x)) : Require(Call(async, x));
        var next = Get(iterator, "next");
        while (true)
        {
            var step = await Await(Call(next, iterator));
            if (step.Abrupt) return step;
            var pair = Require(step.Value);
            if (Truth(Get(pair, "done"))) return Normal(U);
            env.Temps[op.Item!.Id] = Get(pair, "value");
            var end = await Block(env.Block(), op.Regions[0].Body);
            if (!end.Abrupt || end.Targets(OpKind.Continue, op.Detail)) continue;
            try
            {
                var close = Get(iterator, "return");
                if (!Absent(close))
                {
                    var closed = await Await(Call(close, iterator));
                    if (closed.Abrupt && !end.Throws) return closed;
                    if (!end.Throws) Require(closed.Value);
                }
            }
            catch (Thrown) when (end.Throws) { }
            return end.Targets(OpKind.Break, op.Detail) ? Normal(U) : end;
        }
    }
}
