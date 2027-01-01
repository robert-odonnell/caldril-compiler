namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    // A realm owns its intrinsics, globals and module instances. Objects, symbols and jobs
    // belong to the agent, so a foreign object keeps its identity and internal slots.
    private sealed class Realm
    {
        internal Obj ArrayConstructor = null!;
        internal Obj SourcePrototype = null!;
        internal readonly Dictionary<string, Func<object?>> SourceReaders = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, Obj> ModuleSources = new(StringComparer.Ordinal);
        internal Obj Eval = null!;
        internal Obj Deny = null!;
        internal readonly Dictionary<string, Frame> Modules = new(StringComparer.Ordinal);
        internal readonly Dictionary<Operand, string> ScriptMembers = [];
        internal readonly Dictionary<string, (Frame Frame, Operand Value)> Lexical = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, Obj> Wrappers = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, Obj> CommonModules = new(StringComparer.Ordinal);
        internal readonly HashSet<string> Loading = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, Obj> IteratorNext = new(StringComparer.Ordinal);
        internal object? ArrayValues;
        internal Func<Func<object?>, Func<object?>, Obj> MakeHelper = null!;
        internal readonly Dictionary<string, Evaluation> Evaluations = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, Obj> Namespaces = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, Obj> Meta = new(StringComparer.Ordinal);
        internal readonly Dictionary<Space, Obj> Spaces = [];
        internal readonly Dictionary<Op, Obj> Templates = [];
        internal Obj PromiseConstructor = null!;
        internal Obj Regexp = null!;
        internal string Input = "";
        internal (string Text, Pattern.Span?[] Spans)? LastMatch;
        internal bool InvalidMatch;
        internal readonly Dictionary<string, Obj> Prototypes = new(StringComparer.Ordinal);
        internal Obj Global = null!;
        internal Obj? HtmlDda;
        internal readonly Dictionary<string, Obj> TypedConstructors = [];
    }

    private Realm realm = new();
    private readonly ObjectTable<Realm> origins = new();
    private readonly ObjectTable<bool> undetectable = new();

    private T InRealm<T>(Realm next, Func<T> run)
    {
        var caller = realm;
        realm = next;
        try { return run(); }
        finally { realm = caller; }
    }

    private Action Job(Action action)
    {
        var origin = realm;
        return () => InRealm(origin, () => { action(); return U; });
    }

    private Obj HostBindings()
    {
        htmlDda = Create();
        undetectable[htmlDda] = true;
        calls[htmlDda] = (_, _) => null;
        var api = Create();
        Data(api, "global", global, A.Ordinary);
        Data(api, "agent", Agents(), A.Ordinary);
        Data(api, "IsHTMLDDA", htmlDda, A.Ordinary);
        Data(api, "AbstractModuleSource", AbstractModuleSource(), A.Ordinary);
        Fn(api, "evalScript", 1, (_, a) => Evaluate(Str(Arg(a)), null, true));
        Fn(api, "createRealm", 0, (_, _) => InRealm(new(), () =>
        {
            Library();
            var child = HostBindings();
            Data(global, "$262", child);
            return child;
        }));
        Fn(api, "gc", 0, (_, _) => U);
        Fn(api, "detachArrayBuffer", 1, (_, a) =>
        {
            var block = OrdinaryBlock(Arg(a));
            if (!block.Detached) block.Detach();
            return U;
        });
        return api;
    }
}
