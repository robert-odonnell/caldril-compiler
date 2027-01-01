using Caldril.Backend.Ir;
using Caldril.Hil;
using View = Caldril.Shapes.View;
using TailKind = Caldril.Shapes.TailKind;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ASSIGN-024(10,68). A constraint on indexed access
    // need not be the caller's layout. Use the checked key readers
    // and writers on the original object when that is its only use.
    private readonly HashSet<Variable> keyInputs = [];

    private void PlanKeyInput(Variable p, Operand argument)
    {
        if (p.Changes || p.IsCaptured || Defaults(p) || DefaultInput(p) ||
            p.Type.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: TailKind.Dictionary }] ||
            argument.TypeOf.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: not TailKind.Dictionary }]) return;
        var name = new Operand.Named(p);
        if (StepsOf(p.Owner).Where(s => s.Uses.Contains(name)).All(s =>
            s.Kind is OpKind.ReadAt or OpKind.WriteAt && s.Operands[0] == name && s.Uses.Count(a => a == name) == 1))
            keyInputs.Add(p);
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-024(33,38), TS-PATTERN-010(6). A mapped
        // field may have more keys than the names in one instantiation.
        // Keep its dictionary and check each value when it is read.
        private bool KeepTable(Op op, IrType actual, IrType expected)
        {
            if (actual.Kind != IrTypeKind.Constructed || expected.IsNullable ||
                op.Kind is not (OpKind.Read or OpKind.ReadAt or OpKind.ForEach) ||
                owner.TableOf(actual.NonNull()) is not { IsWeak: false } table) return false;
            var item = op.Kind == OpKind.ForEach ? op.Item! : op.Result!;
            if (expected.IsShape && table.IsMap && table.Key == IrType.String &&
                item.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null } record] &&
                record.Ordered.All(m => m.Kind == Caldril.Shapes.MemberKind.Data && m.Key.Kind == Caldril.Shapes.KeyKind.Text))
            {
                entryViews.Add(item);
                return true;
            }
            // spec: TS-PATTERN-017(5). A nested array pattern
            // asks for the iterator, and returns the original value.
            return expected.IsArray && owner.StepsOf(function).Where(s => s.Uses.Contains(item)).ToArray() is
                [{ Kind: OpKind.Items, Item: not null }];
        }
    }
}
