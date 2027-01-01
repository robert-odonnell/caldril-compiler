namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private readonly ObjectTable<bool> uncloneable = new();
    private readonly ObjectTable<WeakReference<object>> weakRefs = new();
    private readonly ObjectTable<Cleanup> cleanups = new();
    private readonly List<WeakReference<Cleanup>> pendingCleanup = [];
    private readonly HashSet<object> kept = new(ReferenceEqualityComparer.Instance);

    private object WeakKey(object? x) => x is Obj || x is Symbol s && !registry.ContainsValue(s) ? x : throw Fail("Invalid weak key");

    private sealed record Registration(WeakReference<object> Target, object? Held, WeakReference<object>? Token);

    private sealed class Cleanup(Realm origin, object? callback)
    {
        internal bool Queued;
        internal Realm Origin => origin;
        internal object? Callback => callback;
        internal readonly List<Registration> Cells = [];
    }

    // A successful dereference keeps the target through the microtask queue.
    // Run callbacks on this agent, where they can unregister later holdings.
    private bool FinishTurn()
    {
        kept.Clear();
        for (int i = pendingCleanup.Count - 1; i >= 0; i--)
        {
            if (!pendingCleanup[i].TryGetTarget(out var cleanup) || cleanup.Cells.Count == 0)
            {
                pendingCleanup.RemoveAt(i);
                if (cleanup != null) cleanup.Queued = false;
                continue;
            }
            int index = cleanup.Cells.FindIndex(static cell => !cell.Target.TryGetTarget(out _));
            if (index < 0) continue;
            var held = cleanup.Cells[index].Held;
            cleanup.Cells.RemoveAt(index);
            InRealm(cleanup.Origin, () => Call(cleanup.Callback, U, held));
            return true;
        }
        return false;
    }

    private void WeakObjects()
    {
        foreach (string name in new[] { "WeakRef", "FinalizationRegistry" })
        {
            var proto = prototypes[name] = Create();
            Data(proto, Sym("toStringTag"), name, A.Configurable);
            Builtin(name, 1, (_, _) => throw Fail(name + " requires new"), (target, a) =>
            {
                var obj = store.Create(ConstructorPrototype(target, name));
                if (name == "WeakRef")
                {
                    var value = WeakKey(Arg(a));
                    kept.Add(value);
                    weakRefs[obj] = new(value);
                }
                else
                {
                    if (!Callable(Arg(a))) throw Fail("Expected a cleanup callback");
                    cleanups[obj] = new(realm, Arg(a));
                }
                uncloneable[obj] = true;
                return obj;
            });
        }
        Fn(prototypes["WeakRef"], "deref", 0, (x, _) =>
        {
            if (!weakRefs.TryGetValue(Require(x), out var reference)) throw Fail("Expected WeakRef");
            if (!reference.TryGetTarget(out var value)) return U;
            kept.Add(value);
            return value;
        });
        var registryProto = prototypes["FinalizationRegistry"];
        Cleanup Registry(object? x) => cleanups.GetValueOrDefault(Require(x)) ?? throw Fail("Expected FinalizationRegistry");
        Fn(registryProto, "register", 2, (x, a) =>
        {
            var cleanup = Registry(x);
            var target = WeakKey(Arg(a));
            if (target == Arg(a, 1)) throw Fail("A holding cannot be the target");
            WeakReference<object>? token = Arg(a, 2) == U ? null : new(WeakKey(a[2]));
            if (!cleanup.Queued)
            {
                cleanup.Queued = true;
                pendingCleanup.Add(new(cleanup));
            }
            cleanup.Cells.Add(new(new(target), Arg(a, 1), token));
            return U;
        });
        Fn(registryProto, "unregister", 1, (x, a) =>
        {
            var cleanup = Registry(x);
            var token = WeakKey(Arg(a));
            return cleanup.Cells.RemoveAll(cell => cell.Token?.TryGetTarget(out var value) == true && value == token) > 0;
        });
    }
}
