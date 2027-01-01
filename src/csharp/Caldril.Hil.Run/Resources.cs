namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed record Resource(object? Value, object? Method, bool Async, bool Fallback);

    private void Use(Frame env, object? value, bool async) => AddResource(env.Resources!, value, async);

    private void AddResource(Stack<Resource> resources, object? value, bool async)
    {
        if (Absent(value))
        {
            if (async) resources.Push(new(U, U, true, false));
            return;
        }
        var obj = Require(value);
        var method = async ? Get(obj, Sym("asyncDispose")) : U;
        bool fallback = async && Absent(method);
        if (!async || fallback) method = Get(obj, Sym("dispose"));
        if (!Callable(method)) throw Fail("Resource is not disposable");
        resources.Push(new(obj, method, async, fallback));
    }

    // DisposeResources. An empty async record still requires a turn before
    // the next synchronous disposer. A synchronous fallback discards its result.
    private async Task<Completion> Scope(Frame env, Op op)
    {
        var outer = env.Resources;
        var resources = env.Resources = [];
        var result = await Block(env, op.Regions[0].Body);
        env.Resources = outer;
        return await DisposeResources(resources, result);
    }

    private async Task<Completion> DisposeResources(Stack<Resource> resources, Completion result)
    {
        bool needsAwait = false, awaited = false;
        while (resources.TryPop(out var resource))
        {
            if (!resource.Async && needsAwait && !awaited)
            {
                await Await(U);
                needsAwait = false;
            }
            if (resource.Method == U) { needsAwait = true; continue; }
            var end = Apply(resource.Method, resource.Value, []);
            if (resource.Async && (!end.Throws || resource.Fallback))
            {
                awaited = true;
                try
                {
                    if (resource.Fallback) await Await(U);
                    else end = await Await(end.Value);
                }
                catch (Thrown e) { end = Failure(e); }
            }
            if (!end.Throws) continue;
            if (!result.Throws) { result = end; continue; }
            var suppressed = Error("SuppressedError", null);
            Data(suppressed, "error", end.Value);
            Data(suppressed, "suppressed", result.Value);
            result = new(OpKind.Throw, suppressed, Place: end.Place);
        }
        if (needsAwait && !awaited) await Await(U);
        return result;
    }
}
