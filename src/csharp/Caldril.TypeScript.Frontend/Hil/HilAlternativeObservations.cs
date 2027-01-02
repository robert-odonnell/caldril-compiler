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
    private bool Observe(Operand original, Operand saved, Dictionary<Op, Op[]> proposed)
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
                if (proposed.TryGetValue(op, out var previous) && previous.Length != 1) return false;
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
}
