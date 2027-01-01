using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // Arrays whose items are kept at the declared type of the variables they were read from.
    private readonly Dictionary<Op, Sequence> changedItems = [];

    // A callback can change a variable that TypeScript still takes for null, as in
    // `let n: number | null = null; xs.forEach(x => n = x); emit({ n })`. A literal that goes straight into a call
    // is seen by nobody else, so its field can hold what the variable may hold now. The call must accept that:
    // an object that is kept, or a parameter that asks for null, still gets the checked value.
    // spec: CMP-HIL-005(3,4), CMP-HIL-009(4)
    private void PlanChangedFields()
    {
        foreach (var scope in program.Functions)
        {
            var steps = StepsOf(scope);
            if (!Array.Exists(steps, Changed)) continue;
            var makers = steps.Where(s => s.Result != null).ToDictionary(Operand (s) => s.Result!);
            foreach (var call in steps)
            {
                if (call.Target is null || call.Kind is not (OpKind.Call or OpKind.New) || call.Parts.Any(p => p.Kind != PartKind.Item)) continue;
                for (var i = 0; i < call.Parts.Count; i++)
                {
                    List<(Op Literal, Ty Type)> wider = [];
                    if (Wider(call.Parts[i].Value, call, wider) is not { } type || Given(call, i) is not { } wanted || wanted != Ty.Unknown && !Takes(wanted, type)) continue;
                    foreach (var (literal, made) in wider)
                        if (made is View view) defaultLayouts[literal] = view;
                        else changedItems[literal] = (Sequence)made;
                }
            }

            // The type of a literal with the declared types of what it reads, or null where that changes nothing.
            Ty? Wider(Operand value, Op user, List<(Op, Ty)> made)
            {
                System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
                if (makers.GetValueOrDefault(value) is not { } op) return null;
                if (Changed(op)) return op.From!.Shape!.Value;
                if (op.Kind is not (OpKind.Object or OpKind.Array) || op.Space != null || defaultLayouts.ContainsKey(op) ||
                    Consumers(scope, value) is not [var only] || only != user) return null;
                var parts = op.Parts.Select(p => Wider(p.Value, op, made)).ToArray();
                if (parts.All(static p => p == null)) return null;
                Ty? result = op.Result!.Type.Shape?.Value.Arms.ToArray() switch
                {
                    [View { ClassName: null, Tail.Kind: TailKind.Exact } view] when op.Parts.All(static p => p.Kind == PartKind.Member) &&
                        op.Parts.Select(static p => p.Name).Distinct().Count() == op.Parts.Count =>
                        new View(view.Ordered.Select(m => parts[IndexOf(m)] is { } type ? m with { Type = type } : m), view.Tail),
                    [Sequence list] when op.Parts.All(static p => p.Kind == PartKind.Item) =>
                        new Sequence(Ty.Or([list.Item, .. parts.OfType<Ty>()]), list.Readonly),
                    _ => null,
                };
                if (result != null) made.Add((op, result));
                return result;

                int IndexOf(Member member) => op.Parts.ToList().FindIndex(p => p.Name == member.Key.Name);
            }
        }

        static bool Changed(Op op) => op is { Kind: OpKind.Load, CheckLiteral: false, Result: not null, From.Shape: not null } &&
            op.Relies.HasFlag(Relies.Unchanged) && op.From.Only(Kinds.Primitive);

        // What the call says it takes there.
        static Ty? Given(Op call, int at)
        {
            switch (call.Target)
            {
                case Target.One { Function: var called }: return Of(called);
                case Target.OneOf { And: null, Functions: { Count: > 0 } methods } when call.Kind == OpKind.Call:
                    var all = methods.Select(Of).ToArray();
                    return all.All(t => t is not null && t == all[0]) ? all[0] : null;
                case Target.Library { Name: "JSON.stringify" } when at == 0: return Ty.Unknown;
                case Target.Library { Name: "Console.log" or "Console.error" or "Console.warn" or "Console.info" or "Console.debug" }: return Ty.Unknown;
                case Target.Value or Target.Through:
                    var held = call.Target is Target.Value value ? value.Held : call.Held;
                    return held?.TypeOf.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable { Generic: false } callable] && at < callable.Parameters.Length &&
                        callable.Parameters[at] is var taken && taken is not Sequence ? taken : null;
                default: return null;
            }

            // A type parameter accepts the value too, but gives it back at the type TypeScript inferred for it.
            Ty? Of(Function called) => at < called.Parameters.Count && called.Parameters[at] is { IsRest: false, Type: var type } &&
                (!type.IsOpen || type.Text is "unknown" or "any") ? type.Shape?.Value : null;
        }

        // An open member can stand for a type parameter as well, so only a whole parameter that is unknown takes anything.
        static bool Takes(Ty wanted, Ty given)
        {
            System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();
            var arms = wanted.Arms.ToArray();
            return given.Arms.All(arm => arms.Contains(arm) || arm switch
            {
                View view => arms.OfType<View>().Any(to => to.ClassName == null && to.Tail.Kind != TailKind.Dictionary && to.Ordered.All(m =>
                    view.Ordered.FirstOrDefault(own => own.Key == m.Key) is { } own ? Takes(m.Type, own.Type) : m.Optional)),
                Sequence list => arms.OfType<Sequence>().Any(to => Takes(to.Item, list.Item)),
                _ => false,
            });
        }
    }
}
