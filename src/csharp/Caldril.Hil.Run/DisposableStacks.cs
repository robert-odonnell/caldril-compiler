namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private sealed class Disposable
    {
        internal Stack<Resource> Resources = [];
        internal bool Disposed;
    }

    private void DisposableStacks(bool async)
    {
        string name = async ? "AsyncDisposableStack" : "DisposableStack";
        ObjectTable<Disposable> stacks = new();
        var proto = prototypes[name] = Create();
        Obj Make(Obj? target, Stack<Resource> resources)
        {
            var obj = store.Create(target != null && ConstructorPrototype(target, name) is Obj p ? p : proto);
            stacks[obj] = new() { Resources = resources };
            return obj;
        }
        Disposable State(object? self, bool pending = true)
        {
            if (!stacks.TryGetValue(Require(self), out var state)) throw Fail("Expected " + name);
            if (pending && state.Disposed) throw Fail("Already disposed", "ReferenceError");
            return state;
        }

        Builtin(name, 0, (_, _) => throw Fail(name + " requires new"), (target, _) => Make(target, []));
        Data(proto, Sym("toStringTag"), name, A.Configurable);
        Getter(proto, "disposed", (x, _) => State(x, false).Disposed);
        Fn(proto, "use", 1, (x, a) =>
        {
            AddResource(State(x).Resources, Arg(a), async);
            return Arg(a);
        });
        Fn(proto, "adopt", 2, (x, a) =>
        {
            var state = State(x);
            var value = Arg(a);
            var dispose = Arg(a, 1);
            if (!Callable(dispose)) throw Fail("Expected a disposer");
            var method = Native("", 0, (_, _) => Call(dispose, U, value));
            state.Resources.Push(new(U, method, async, false));
            return value;
        });
        Fn(proto, "defer", 1, (x, a) =>
        {
            var state = State(x);
            if (!Callable(Arg(a))) throw Fail("Expected a disposer");
            state.Resources.Push(new(U, a[0], async, false));
            return U;
        });
        Fn(proto, "move", 0, (x, _) =>
        {
            var state = State(x);
            var moved = Make(null, state.Resources);
            state.Resources = [];
            state.Disposed = true;
            return moved;
        });

        async Task<Completion> Dispose(object? self)
        {
            try
            {
                var state = State(self, false);
                if (state.Disposed) return Normal(U);
                state.Disposed = true;
                return await DisposeResources(state.Resources, Normal(U));
            }
            catch (Thrown e) { return Failure(e); }
        }
        var close = async ? Native("disposeAsync", 0, (x, _) => Async(Dispose(x))) :
            Native("dispose", 0, (x, _) => Dispose(x).GetAwaiter().GetResult());
        Data(proto, async ? "disposeAsync" : "dispose", close);
        Data(proto, Sym(async ? "asyncDispose" : "dispose"), close);
    }
}
