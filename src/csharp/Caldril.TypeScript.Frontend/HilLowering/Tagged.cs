using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Op, int> templateSites = [];
    private static readonly IrType Pieces = IrType.ArrayOf(IrType.String);

    // spec: TS-SYNTAX-007(2). The arrays belong to a site, not to
    // a particular call. Keep their identities across invocations.
    private void PrepareTemplates()
    {
        foreach (var (_, op) in AllOps)
        {
            if (op.Kind != OpKind.CallTagged || op.Target is Target.Library { Name: "String.raw" }) continue;
            var slot = fields.Count;
            templateSites.Add(op, slot);
            var parts = op.Parts.Where(p => p.Kind == PartKind.Text).ToArray();
            if (parts.Any(p => p.Value is not Operand.Constant { Kinds: Kinds.String }))
            {
                Lacks("an undefined cooked template piece", op.At);
                continue;
            }
            InitialField("<>template" + slot, ArrayOf(IrType.String, [.. parts.Select(p =>
                FunctionLowering.Literal(((Operand.Constant)p.Value).Text))]));
            InitialField("<>raw" + slot, ArrayOf(IrType.String, [.. parts.Select(p => Text(p.Name!))]));
        }
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression[] TaggedArguments(Op op) =>
            [new IrExpression.GetField(State, owner.templateSites[op], Pieces),
                .. op.Parts.Where(p => p.Kind != PartKind.Text).Select(p => Value(p.Value))];

        private IrExpression.Let RawPieces(IrExpression cooked)
        {
            var array = Local("pieces", cooked.Type);
            IrExpression raw = new IrExpression.Trap(Pieces, TrapCode.TypeMismatch, $"{here}: expected a template site");
            foreach (var slot in owner.templateSites.Values)
                raw = Cond(Eq(Fit(Get(array), Any), Fit(new IrExpression.GetField(State, slot, Pieces), Any)),
                    new IrExpression.GetField(State, slot + 1, Pieces), raw);
            return new IrExpression.Let(array, cooked, raw);
        }

        // spec: TS-TEXT-004(1). Raw parts retain escape spellings.
        private IrExpression RawText(Op op) => Joined([.. op.Parts.Select(part =>
            part.Kind == PartKind.Text ? Text(part.Name!) : Interpolate(Value(part.Value)))]);
    }
}
