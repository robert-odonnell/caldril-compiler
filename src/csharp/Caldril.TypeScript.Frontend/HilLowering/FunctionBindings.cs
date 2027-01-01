using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // Functions in one block can refer to each other before their environments exist.
    // Capture a slot per declaration. Fill it once the closure has been made.
    private readonly Dictionary<Function, List<Function>> links = [];
    private readonly Dictionary<Function, IrType> bindings = [];
    private readonly Dictionary<Function, int> topLevel = [];
    private readonly HashSet<Function> linked = [];
    private readonly HashSet<Function> repeated = [];

    private void FindFunctionBindings()
    {
        foreach (var f in program.Functions) links[f] = [];
        HashSet<Function> created = [];
        foreach (var (_, op) in AllOps)
        {
            if (op.Kind == OpKind.Function) created.Add(op.Function!);
            if (op.Kind is OpKind.Loop or OpKind.ForEach)
                foreach (var step in Program.Walk(op.Regions.SelectMany(r => r.Body)))
                    if (step.Kind == OpKind.Function) repeated.Add(step.Function!);
        }
        foreach (var (caller, op) in AllOps)
        {
            if (op.Target is Target.One one) Use(caller, one.Function);
            foreach (var code in op.Uses.OfType<Operand.Code>()) Use(caller, code.Function);
        }

        void Use(Function caller, Function called)
        {
            if (!closures.Contains(called) || called.Within is not { } block || caller == block ||
                block.Kind == FunctionKind.Module && called.IsDeclared && !created.Contains(called)) return;
            linked.Add(called);
            if (block.Kind == FunctionKind.Module && !repeated.Contains(called)) return;
            for (var f = caller; f is not null && f != block; f = f.Within)
            {
                if (!links[f].Contains(called)) links[f].Add(called);
                closures.Add(f);
            }
        }
    }

    // spec: TS-FUNCTION-012(26). An extra argument can be observed
    // through the tuple's length. Do not discard one at a wider call.
    private readonly List<(Function Body, int Count)> tupleBodies = [];

    private Caldril.Shapes.Ty[]? FixedTail(Function f) =>
        f is { Kind: FunctionKind.Function or FunctionKind.Arrow or FunctionKind.Method, IsGenerator: false, Class: null } &&
        closures.Contains(f) && f.Parameters.LastOrDefault() is { IsRest: true } pack && !callbackPacks.Contains(pack)
            ? Hil.HilShapes.FixedTuple(pack.Type.Shape?.Value) : null;

    private readonly HashSet<Function> packedListeners = [];
    private readonly Dictionary<Function, int> listenerPrefix = [];

    private IrType FunctionType(Function f) => packedListeners.Contains(f)
        ? Signature([.. Enumerable.Repeat(Any, listenerPrefix[f]), IrType.ArrayOf(Any)], Result(f), true)
        : FixedTail(f) is { } items
        ? Signature([.. f.Parameters.SkipLast(1).Select(Parameter), .. items.Select(TypeOf)], Result(f))
        : Signature([.. f.Parameters.Select(Parameter)], Result(f), f.Parameters.LastOrDefault()?.IsRest == true);

    private IrType Binding(Function f)
    {
        if (bindings.TryGetValue(f, out var known)) return known;
        var type = FunctionType(f);
        var index = classes.Count;
        classes.Add(new($"<>function{index}", null, [new("function", type) { AssignedFlag = 1 }, new("set", IrType.Boolean)], []));
        return bindings[f] = IrType.Of(index);
    }

    private sealed partial class FunctionLowering
    {
        private readonly Dictionary<Function, IrLocal> functionSlots = [];

        private IrExpression FunctionSlot(Function called)
        {
            var type = owner.Binding(called);
            if (called.Within?.Kind == FunctionKind.Module && !owner.repeated.Contains(called))
            {
                if (!owner.topLevel.TryGetValue(called, out var field))
                    owner.topLevel[called] = field = owner.InitialField(called.Name + "/binding", new IrExpression.InitializeObject(type.Index, []));
                return new IrExpression.GetField(State, field, type);
            }
            if (functionSlots.TryGetValue(called, out var local)) return Get(local);
            if (function.Class is { IsMadeAnew: true } c && owner.classScopes[c] is { } scope &&
                Array.IndexOf(scope.Links, called) is >= 0 and var at)
                return new IrExpression.GetField(InstanceScope(c), scope.Variables.Length + at, type);
            if (environment is null || owner.links[function].IndexOf(called) is not (>= 0 and var index))
                throw new NotYetException("a function outside the block that made it");
            return new IrExpression.GetField(Get(self!), environment.Captures.Count + index, type);
        }

        private void StartBindings()
        {
            foreach (var f in owner.linked.Where(f => f.Within == function && (function.Kind != FunctionKind.Module || owner.repeated.Contains(f))))
            {
                var type = owner.Binding(f);
                var slot = functionSlots[f] = Local(f.Name + "/binding", type);
                if (!owner.repeated.Contains(f)) body.Add(Set(slot, new IrExpression.InitializeObject(type.Index, [])));
            }
        }
    }
}
