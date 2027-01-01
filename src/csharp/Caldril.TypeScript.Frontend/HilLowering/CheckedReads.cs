using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-006(4), TS-ASSIGN-011(9). Holds checked both
        // the closed table and its dictionary flag. Only the true side
        // proves that layout, and only for the same immutable binding.
        private Dictionary<int, (Variable Binding, IrType Type)>? dictionaryTests;
        private (Variable Binding, IrType Type)? checkedDictionary;

        private void RememberDictionary(Operand.Temp test, Operand argument, Caldril.Shapes.Ty target)
        {
            if (argument is Operand.Named { Variable: { Kind: VariableKind.Const, Changes: false } binding } &&
                binding.Owner == function && target.Arms.ToArray() is
                    [Caldril.Shapes.View { Ordered.Length: 0, Tail.Kind: Caldril.Shapes.TailKind.Dictionary } view])
                (dictionaryTests ??= [])[test.Id] = (binding, owner.TypeOf(view));
        }

        private bool CheckedDictionary(Op op, IrType slot) =>
            checkedDictionary is { } proof && proof.Type == slot && op.Kind == OpKind.Narrow &&
            op.Operands is [Operand.Named name] && name.Variable == proof.Binding;
    }
}
