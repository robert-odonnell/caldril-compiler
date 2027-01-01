using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-FUNCTION-009(13). A plain call supplies undefined.
        // The property access is what throws, inside the callee's try.
        // spec: CMP-HIL-014(1)
        private void CheckReceiver(Op op)
        {
            if (environment is null || op.Operands.Count == 0 ||
                op.Operands[0] is not Operand.Named { Variable: { Kind: VariableKind.This } variable } ||
                op.Kind is not (OpKind.Read or OpKind.ReadAccessor or OpKind.ReadAt or
                    OpKind.Write or OpKind.WriteAccessor or OpKind.WriteAt or OpKind.Call or OpKind.New)) return;
            IrExpression absent;
            // spec: TS-LINK-014(8). Creating the arrow did not
            // require this. Its first property access does.
            if (variable.Owner != function)
            {
                if (!MethodReceiver(variable) || !environment.Captures.Contains(variable)) return;
                absent = new IrExpression.IsNull(Capture(variable));
            }
            else if (receiverArgument is not null) absent = new IrExpression.IsNull(Get(receiverArgument));
            else if (function.Class is not null) absent = True;
            else return;
            var message = Text(op.Kind == OpKind.New ? "Value is not a constructor" : "Cannot convert undefined to object");
            var error = owner.TypeError(message);
            body.Add(IrCode.If(absent, error));
        }
    }
}
