using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// Code-point and boundary operations share a three-register intrinsic call frame.
internal sealed partial class FunctionEmitter
{
    private Register EmitCodePoints(IrExpression.StringOperation operation)
    {
        var (id, second, third) = operation switch
        {
            IrExpression.StringCodePoints count => (IntrinsicId.StringCodePoints, count.From, count.To),
            IrExpression.StringCut cut => (IntrinsicId.StringCut, cut.From, cut.To),
            IrExpression.StringAdvance advance => (IntrinsicId.StringAdvance, advance.From, advance.Count),
            IrExpression.StringIndexOf search => (IntrinsicId.StringIndexOf, search.Needle, search.From),
            _ => throw new NotSupportedException($"The backend cannot lower {operation.GetType().Name}."),
        };
        var text = StringOperand(operation.Operands[0]);
        var middle = id == IntrinsicId.StringIndexOf ? StringOperand(second) : OffsetOperand(second);
        var last = OffsetOperand(third);
        code.EmitMove(new Register(1), text);
        code.EmitMove(new Register(2), middle);
        code.EmitMove(new Register(3), last);
        Release(last);
        Release(middle);
        Release(text);
        code.EmitCallIntrinsic(id, new CallFrameOperands(new Register(1), 3));
        return id == IntrinsicId.StringCut ? TakeResult(IrType.String)!.Value : Int32Result();
    }
}
