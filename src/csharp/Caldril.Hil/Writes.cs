namespace Caldril.Hil;

// Which members and variables an operation can write, itself or through what it runs. Members go by name alone, so
// two of one name in different types are taken for one.
public sealed class Writes
{
    // What can happen to a list and to an object besides getting something else in a place it has.
    public const string Shorter = "#shorter", Gone = "#gone";

    private sealed class Set
    {
        public HashSet<int> Members { get; } = [];
        public HashSet<int> Variables { get; } = [];
        // It runs code that is not known here, or lets other fibers run: any of the program's.
        public bool Others { get; set; }
    }

    private readonly Numbers<string> members = new();
    private readonly Numbers<Variable> variables = new();
    private readonly CallGraph.Reached writtenMembers, writtenVariables, runsOthers;
    private readonly HashSet<int> allMembers = [], allVariables = [];

    public Writes(Program program)
    {
        var functions = program.Functions.ToList();
        var own = new Dictionary<Function, Set>();
        foreach (var f in functions)
        {
            var writes = own[f] = new();
            // What a constructor writes to its own object nobody has seen yet.
            foreach (var op in Program.Walk(f.Body).Where(IsEvent))
                // A variable that no function made inside has is nobody else's to write.
                if (op is not { Kind: OpKind.Store, Variable.IsCaptured: false } && !(f.Kind is FunctionKind.Constructor or FunctionKind.Fields && op.Kind is OpKind.Write or OpKind.WriteAt && op.Operands[0] is Operand.Named { Variable.Kind: VariableKind.This }))
                    Direct(op, writes);
            allMembers.UnionWith(writes.Members);
            allVariables.UnionWith(writes.Variables);
        }
        var calls = new CallGraph(functions, static f => Program.Walk(f.Body).Where(IsEvent).SelectMany(Runs));
        writtenMembers = calls.Of(members.All.Count, f => own[f].Members);
        writtenVariables = calls.Of(variables.All.Count, f => own[f].Variables);
        runsOthers = calls.Of(1, f => own[f].Others ? [0] : []);
    }

    public static bool IsEvent(Op op) => op.Kind is OpKind.Call or OpKind.New or OpKind.CallSuper or OpKind.CallTagged or OpKind.Decorate or OpKind.Await or OpKind.Yield or OpKind.YieldAll or OpKind.ReadAccessor or
        OpKind.WriteAccessor or OpKind.Write or OpKind.WriteAt or OpKind.Delete or OpKind.Store || op is { Kind: OpKind.ForEach, Name: "await of" };

    public bool Can(Op op, IReadOnlySet<string> members, IReadOnlySet<Variable> variables)
    {
        var direct = new Set();
        Direct(op, direct);
        var (asked, held) = ((List<int>)[.. members.Select(this.members.Known).OfType<int>()], (List<int>)[.. variables.Select(this.variables.Known).OfType<int>()]);
        return asked.Exists(direct.Members.Contains) || held.Exists(direct.Variables.Contains) || direct.Others && Anyone() ||
            Runs(op).Any(called => writtenMembers.Of(called).Any(set => asked.Exists(set.Contains)) || writtenVariables.Of(called).Any(set => held.Exists(set.Contains)) || runsOthers.Of(called).Any(static set => set.Count > 0) && Anyone());

        bool Anyone() => asked.Exists(allMembers.Contains) || held.Exists(allVariables.Contains);
    }

    private void Direct(Op op, Set into)
    {
        switch (op.Kind)
        {
            case OpKind.Write or OpKind.WriteAccessor:
                into.Members.Add(members.Of(op.Name!));
                if (op.Name == "length") into.Members.Add(members.Of(Shorter));
                break;
            case OpKind.WriteAt: into.Members.Add(members.Of("[]")); break;
            case OpKind.Delete: into.Members.UnionWith([members.Of(op.Name ?? "[]"), members.Of(Gone)]); break;
            case OpKind.Store: into.Variables.Add(variables.Of(op.Variable!)); break;
            case OpKind.Await or OpKind.Yield or OpKind.YieldAll or OpKind.ForEach: into.Others = true; break;
            case OpKind.Call or OpKind.New or OpKind.CallSuper or OpKind.CallTagged or OpKind.Decorate:
                if (op.Kind != OpKind.Decorate && op.Target is null) into.Others = true;
                foreach (var target in op.Calls) switch (target)
                {
                    case Target.Library library:
                        if (library.Name is "Array.push" or "Array.pop" or "Array.shift" or "Array.unshift" or "Array.splice" or "Array.sort" or "Array.reverse" or "Array.fill" or "Array.copyWithin")
                            into.Members.UnionWith([members.Of("[]"), members.Of("length")]);
                        if (library.Name is "Array.pop" or "Array.shift" or "Array.splice") into.Members.Add(members.Of(Shorter));
                        // It can call a function it is given, and which one that is may not be known here.
                        into.Others |= !op.RunsLater && op.Parts.Any(static part => part.Value is not Operand.Code && part.Value.TypeOf.Kinds.HasFlag(Kinds.Function));
                        break;
                    case Target.One or Target.OneOf { And: null }: break;
                    default: into.Others = true; break;
                }
                break;
        }
    }

    // The functions of the program that it runs before it is done.
    private static IEnumerable<IReadOnlyList<Function>> Runs(Op op) => op.Kind == OpKind.Isolate ? [] :
        (op.RunsLater ? [] : op.Parts.Select(static part => part.Value).OfType<Operand.Code>().Select(static code => (IReadOnlyList<Function>)[code.Function]))
        .Prepend(op.Target switch { Target.One one => [one.Function], Target.OneOf many => many.Functions, Target.Value { Held: Operand.Code code } => [code.Function], _ => [] });
}
