namespace Caldril.Hil;

// What a function can bring about, itself or through what it calls.
public sealed class Effects
{
    // What it may ask of the host, as `service:right`.
    public IReadOnlyCollection<string> Grants => Named(names.Grants, reached.Grants);
    // Packages it calls whose code is not part of the program.
    public IReadOnlyCollection<string> Packages => Named(names.Packages, reached.Packages);
    // Functions it is given, or finds in an object, and calls: a parameter, or a member of an interface.
    public IReadOnlyCollection<string> Through => [.. through.Union(Named(names.Through, reached.Through))];
    private const string Held = "a function it holds";
    // It calls something of which nothing is known.
    public bool IsOpen { get; private set; }
    public bool Suspends { get; private set; }
    public bool StartsFibers { get; private set; }
    public bool RunsLater { get; private set; }

    // What it does itself, until it is known what it comes to with all it calls. Of what it was given it calls nothing that
    // means something elsewhere, so that a parameter's name stays with it.
    private readonly HashSet<string> through = [];
    private (Numbers<string> Grants, Numbers<string> Packages, Numbers<string> Through) names = (new(), new(), new());
    private (IdSet Grants, IdSet Packages, IdSet Through) reached = (IdSet.Empty, IdSet.Empty, IdSet.Empty);

    private static List<string> Named(Numbers<string> names, IdSet ids) => [.. ids.Ids.Select(id => names.All[id])];

    // Works out every function's effects. What a function calls that it was given is worked out where it is given.
    // spec: CMP-HIL-004(6)
    public static void Of(Program program)
    {
        var functions = program.Functions.ToList();
        var names = (Grants: new Numbers<string>(), Packages: new Numbers<string>(), Through: new Numbers<string>());
        var own = new Dictionary<Function, (HashSet<int> Grants, HashSet<int> Packages, HashSet<int> Flags)>();
        const int Open = 0, Fibers = 1, Later = 2;
        foreach (var f in functions)
        {
            var (effects, does) = (f.Effects, own[f] = ([], [], []));
            effects.names = names;
            foreach (var op in Program.Walk(f.Body))
            {
                if (Hil.Grants.Of(op) is { } grant) does.Grants.Add(names.Grants.Of(grant));
                if (op.Kind is OpKind.Await or OpKind.Yield or OpKind.YieldAll || op is { Kind: OpKind.ForEach, Name: "await of" } or { Kind: OpKind.Using, Detail: "await" }) effects.Suspends = true;
                if (op.StartsFiber) does.Flags.Add(Fibers);
                if (op.RunsLater) does.Flags.Add(Later);
                if (op.Kind is not (OpKind.Call or OpKind.New or OpKind.CallTagged or OpKind.CallSuper or OpKind.Decorate)) continue;
                // A function it was given, and hands on.
                foreach (var part in op.Parts)
                    if (part.Value is Operand.Named { Variable: { Kind: VariableKind.Parameter } handed } && handed.Type.Only(Kinds.Function | Kinds.Absent) && handed.Type.May(Kinds.Function)) effects.through.Add(handed.Name);
                foreach (var target in op.Calls) switch (target)
                {
                    case Target.Package p: does.Packages.Add(names.Packages.Of(p.Module)); break;
                    case Target.Through t: effects.through.Add(t.Member); break;
                    case Target.OneOf { And: { } and }: effects.through.Add(and); break;
                    case Target.Open: does.Flags.Add(Open); break;
                    case Target.Value { Held: Operand.Named { Variable: var v } }: effects.through.Add(v.Name); break;
                    case Target.Value { Held: Operand.Code or Operand.Made }: break;
                    case Target.Value: effects.through.Add(Held); break;
                }
            }
            foreach (var name in effects.through.Where(static name => name.Contains('.', StringComparison.Ordinal) || name == Held)) names.Through.Of(name);
        }
        // A function handed to a call is taken to be called, now or later.
        var calls = new CallGraph(functions, static f => Program.Walk(f.Body).SelectMany(static op => op.Kind is OpKind.Call or OpKind.New or OpKind.CallTagged or OpKind.CallSuper or OpKind.Element or OpKind.Decorate
            ? op.Parts.Select(static part => Code(part.Value)).OfType<Function>().Select(static given => (IReadOnlyList<Function>)[given]).Prepend(Callees(op)) : [Callees(op)]));
        var grants = calls.Of(names.Grants.All.Count, f => own[f].Grants);
        var packages = calls.Of(names.Packages.All.Count, f => own[f].Packages);
        var through = calls.Of(names.Through.All.Count, f => f.Effects.through.Select(names.Through.Known).OfType<int>());
        var flags = calls.Of(3, f => own[f].Flags);
        foreach (var f in functions)
        {
            f.Effects.reached = (grants[f], packages[f], through[f]);
            (f.Effects.IsOpen, f.Effects.StartsFibers, f.Effects.RunsLater) = (flags[f].Contains(Open), flags[f].Contains(Fibers), flags[f].Contains(Later));
        }
        Surroundings(functions);
        Boundaries(functions);
    }

    // A function that uses another one made around it needs what that one captures, for it is the one of the same run.
    private static void Surroundings(List<Function> functions)
    {
        var uses = functions.Where(static f => f.Within is { Kind: not FunctionKind.Module }).Select(static f => (Function: f, Used: Program.Walk(f.Body)
            .SelectMany(static op => op.Uses.OfType<Operand.Code>().Select(static code => code.Function).Concat(op.Target is Target.One one ? [one.Function] : []))
            .Where(static used => used.Class is null && used.Within is { Kind: not FunctionKind.Module }).Distinct().ToList())).Where(static at => at.Used.Count > 0).ToList();
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var (f, used) in uses)
                foreach (var needed in used.SelectMany(static other => other.Captures).ToList())
                    if (Around(f).Contains(needed.Owner))
                        for (var at = f; at is not null && at != needed.Owner; at = at.Within)
                            if (!at.Captures.Contains(needed))
                            {
                                at.Captures.Add(needed);
                                changed = true;
                            }
        }

        static IEnumerable<Function> Around(Function f)
        {
            for (var at = f.Within; at is not null; at = at.Within) yield return at;
        }
    }

    // What crosses into isolates, and what fibers and later callbacks share with the code that started them: the variables
    // around it that change, where the function they are of does not run as part of it.
    private static void Boundaries(List<Function> functions)
    {
        if (!functions.Exists(static f => Program.Walk(f.Body).Any(IsBoundary))) return;
        var shared = new Numbers<Variable>();
        var uses = functions.ToDictionary(static f => f, f => (List<int>)[.. Used(f).Where(v => v.Changes && v.Kind != VariableKind.This && v.Owner != f).Distinct().Select(shared.Of)]);
        var of = shared.All.Select(static (variable, id) => (variable, id)).ToLookup(static one => one.variable.Owner, static one => one.id);
        var reached = new CallGraph(functions, static f => Program.Walk(f.Body).SelectMany(static op => op.Uses.Select(Code).OfType<Function>().Select(static code => (IReadOnlyList<Function>)[code]).Prepend(Callees(op))))
            .Of(shared.All.Count, f => uses[f], f => of[f]);
        var lists = new Dictionary<IdSet, IReadOnlyList<Variable>>();
        var builder = new IdSet.Builder(shared.All.Count);
        foreach (var op in functions.SelectMany(static f => Program.Walk(f.Body)).Where(IsBoundary))
        {
            if (op.Kind == OpKind.Isolate)
            {
                op.Reaches = Copied(op);
                continue;
            }
            var started = reached.Of(Callees(op)).Concat(op.RunsLater ? op.Parts.Select(static part => Code(part.Value)).OfType<Function>().Select(code => reached[code]) : []).ToList();
            if (started.MaxBy(static one => one.Count) is { } largest) builder.Begin(largest);
            foreach (var one in started) builder.Add(one);
            var all = builder.Take();
            op.Reaches = lists.TryGetValue(all, out var known) ? known : lists[all] = [.. all.Ids.Select(id => shared.All[id])];
        }
    }

    private static bool IsBoundary(Op op) => op.Kind == OpKind.Isolate || op.StartsFiber || op.RunsLater;

    private static IEnumerable<Variable> Used(Function f) => Program.Walk(f.Body).SelectMany(static op => op.Uses.OfType<Operand.Named>().Select(static named => named.Variable).Concat(op.Variable is { } variable ? [variable] : []));

    // An isolate has a copy of all that is around it, what never changes too.
    private static List<Variable> Copied(Op isolate)
    {
        var reached = new HashSet<Function>();
        var todo = new Stack<Function>(Callees(isolate, throughIsolates: true));
        var used = new List<Variable>();
        while (todo.TryPop(out var next))
        {
            if (!reached.Add(next)) continue;
            used.AddRange(Used(next));
            foreach (var inner in Program.Walk(next.Body))
            {
                foreach (var callee in Callees(inner)) todo.Push(callee);
                foreach (var code in inner.Uses.Select(Code).OfType<Function>()) todo.Push(code);
            }
        }
        return [.. used.Where(v => !reached.Contains(v.Owner) && v.Kind != VariableKind.This).Distinct()];
    }

    private static Function? Code(Operand operand) => operand is Operand.Code c ? c.Function : null;

    private static IReadOnlyList<Function> Callees(Op op, bool throughIsolates = false) => op.Kind == OpKind.Isolate && !throughIsolates ? [] : op.Target switch
    {
        Target.One one => [one.Function],
        Target.OneOf many => many.Functions,
        Target.Value { Held: Operand.Code c } => [c.Function],
        _ => [],
    };
}

// What the host has to allow for a use of the library. Only the host can do these: everything else is computing.
public static class Grants
{
    public static string? Of(Op op) => op.Kind is OpKind.Call or OpKind.New or OpKind.CallTagged ? op.Target switch
    {
        Target.Library l => Library(op.Kind != OpKind.New ? l.Name : l.Name == "Date" && op.Parts.Count == 0 ? "new Date()" : "new " + l.Name),
        Target.Package p => Host(p.Module, p.Name),
        _ => null,
    } ?? Named(op) : op.Kind == OpKind.Global ? Global(op.Name!) : Named(op);

    // `document.title = ...` and `localStorage.getItem(...)` ask by the name of what they use.
    private static string? Named(Op op) => op.Operands is [Operand.Outside outside, ..] ? Global(outside.Name) : null;

    private static string? Library(string name) => name switch
    {
        _ when name.StartsWith("Console.", StringComparison.Ordinal) => "console:write",
        "Date.now" or "Date" or "new Date()" or "Performance.now" => "clock:read",
        "setTimeout" or "setInterval" or "setImmediate" or "clearTimeout" or "clearInterval" or "requestAnimationFrame" => "clock:wait",
        "Math.random" or "Crypto.getRandomValues" or "Crypto.randomUUID" => "random:read",
        "fetch" or "new XMLHttpRequest" or "new WebSocket" or "new EventSource" or "Navigator.sendBeacon" => "network:connect",
        "eval" or "new Function" or "Function" => "code:run",
        "new Worker" or "new SharedWorker" => "isolate:start",
        "runIsolated" => "isolate:start",
        _ when name.StartsWith("Storage.", StringComparison.Ordinal) => "storage:use",
        _ when name.StartsWith("Document.", StringComparison.Ordinal) || name.StartsWith("Window.", StringComparison.Ordinal) || name.StartsWith("Element.", StringComparison.Ordinal) ||
            name.StartsWith("Node.", StringComparison.Ordinal) || name.StartsWith("HTML", StringComparison.Ordinal) || name.StartsWith("EventTarget.", StringComparison.Ordinal) => "page:use",
        _ => null,
    };

    private static string? Global(string name) => name.Split('.')[0] switch
    {
        "document" or "window" or "navigator" or "location" or "history" or "self" => "page:use",
        "localStorage" or "sessionStorage" => "storage:use",
        "process" => "process:use",
        _ => null,
    };

    private static string? Host(string module, string name) => module.Replace("node:", "", StringComparison.Ordinal).Split('/')[0] switch
    {
        "fs" => "files:use",
        "child_process" or "worker_threads" or "cluster" => "process:start",
        "http" or "https" or "net" or "tls" or "dgram" or "dns" or "http2" => "network:connect",
        "os" or "process" => "process:use",
        "crypto" => "random:read",
        "vm" => "code:run",
        _ => null,
    };
}
