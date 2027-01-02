using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static readonly TypeRef Unknown = new("unknown", Kinds.Unknown) { Shape = new(() => Caldril.Shapes.Ty.Unknown) };

    // spec: CMP-HIL-006(25). Preserve the actual value, including undefined.
    // Only uses which inspect the value as-is can discard a claimed type.
    // A local name in this chain is a binding of the saved value, not an
    // instruction to evaluate its source again.
    private bool Observe(Operand original, Operand saved, Dictionary<Op, Op[]> proposed,
        Dictionary<Op, Op[]>? observed = null)
    {
        Queue<Operand> pending = new();
        pending.Enqueue(original);
        while (pending.TryDequeue(out var value))
        {
            if (!uses.TryGetValue(value, out var readers)) continue;
            foreach (var op in readers.Distinct())
            {
                CompilationBudget.Checkpoint();
                if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, Changes: false,
                    IsCaptured: false } local, Relies: Relies.None, Detail: null } &&
                    !exposed.Contains(local) && declarations.TryGetValue(local, out var declaration))
                {
                    if (!proposed.TryAdd(declaration, []) || !proposed.TryAdd(op, [])) return false;
                    pending.Enqueue(new Operand.Named(local));
                    continue;
                }
                var previous = proposed.GetValueOrDefault(op) ?? observed?.GetValueOrDefault(op);
                if (previous is { Length: not 1 }) return false;
                var use = previous?[0] ?? op;
                if (use.IsOpen || use.Detail != null || use.Regions.Count != 0 ||
                    use is not ({ Kind: OpKind.TypeOf or OpKind.Same or OpKind.Absent or OpKind.Missing, Relies: Relies.None }
                        or { Kind: OpKind.Call, Target: Target.Library { Name: "Console.log" }, Relies: Relies.FixedGlobal }) ||
                    use.Held == value || use.Parts.Any(p => p.Kind != PartKind.Item)) return false;
                proposed[op] = [new(use.Kind)
                {
                    Name = use.Name, Target = use.Target, Held = use.Held, Relies = use.Relies,
                    Operands = [.. use.Operands.Select(Replace)],
                    Parts = [.. use.Parts.Select(p => p with { Value = Replace(p.Value) })],
                    Result = use.Result, At = use.At,
                }];
                Operand Replace(Operand operand) => operand == value ? saved : operand;
            }
        }
        return true;
    }

    private List<Op>? observationCandidates;

    // spec: CMP-HIL-006(44). Keep the value a JavaScript observer would
    // receive, including a missing item. Two reads can feed the same call.
    // Merge their substitutions only after checking all uses of each result.
    private void ObservedValues()
    {
        if (observationCandidates == null) return;
        Dictionary<Op, Op[]> observed = [];
        foreach (var op in observationCandidates)
        {
            CompilationBudget.Checkpoint();
            if (op is not { Result: { } result, IsOpen: false, Held: null } ||
                changes.ContainsKey(op) || observed.ContainsKey(op) || !Bans.Refusals(op, level).Any()) continue;
            Dictionary<Op, Op[]> proposed = [];
            Operand saved;
            switch (op)
            {
                case { Kind: OpKind.ReadAt, Operands: [var receiver, var index], Detail: null, From: null }
                    when result.Type.Shape != null && !result.Type.IsOpen &&
                        (op.Relies == Relies.InRange && receiver.TypeOf.Only(Kinds.Array) && index.TypeOf.Only(Kinds.Number) ||
                         op.Relies == (Relies.KeyPresent | Relies.PlainMember) && receiver.TypeOf.Only(Kinds.Object) &&
                         KnownKeys(index) is { } names && names.All(OwnName)):
                    var item = Temp(Optional(result.Type));
                    saved = item;
                    proposed.Add(op, [new(OpKind.ReadAt) { Operands = op.Operands, Detail = HilBuilder.OrAbsent,
                        Result = item, Relies = op.Relies & Relies.PlainMember, At = op.At }]);
                    break;
                case { Kind: OpKind.Claim, Detail: "!" or null, Relies: Relies.ClaimHolds, Operands: [var value] }
                    when value.TypeOf.Only(Kinds.Primitive) && result.Type.Only(Kinds.Primitive):
                    saved = value;
                    proposed.Add(op, []);
                    break;
                default: continue;
            }
            if (!Observe(result, saved, proposed, observed) || proposed.Keys.Any(changes.ContainsKey)) continue;
            foreach (var pair in proposed) observed[pair.Key] = pair.Value;
        }
        Commit(observed);
    }
}
