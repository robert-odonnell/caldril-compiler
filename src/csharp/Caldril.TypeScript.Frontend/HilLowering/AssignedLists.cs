using Caldril.Backend.Ir;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-016(7). A let without an annotation can have
        // open storage even after assignment. Recover only an agreed
        // concrete layout and check the current value before writing.
        private IrType? AssignedList(Operand source)
        {
            var variable = source is Operand.Named named ? named.Variable :
                owner.StepsOf(function).FirstOrDefault(s => s.Kind == OpKind.Load && s.Result == source)?.Variable;
            if (variable == null) return null;
            IrType? found = null;
            foreach (var (_, op) in owner.AllOps)
            {
                if (op.Kind != OpKind.Store || op.Variable != variable) continue;
                var type = TypeOf(op.Operands[0].TypeOf);
                if (!type.IsArray || type.IsNullable || found != null && type != found) return null;
                found = type;
            }
            return found;
        }
    }
}
