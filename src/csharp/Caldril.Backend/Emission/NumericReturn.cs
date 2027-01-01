using Caldril.Backend.Ir;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // spec: CMP-IR-018(3). A free function whose whole body is a
    // calculation on its two arguments can use the caller's registers.
    // Require both inputs exactly once, in their original order.
    private static IrExpression? NumericReturn(IrFunction function, IrExpression left, IrExpression right)
    {
        if (function is not { Kind: IrFunctionKind.Free, ParameterCount: 2, IsAsync: false } ||
            function.ReturnType != IrType.Number || left.Type != IrType.Number || right.Type != IrType.Number ||
            function.Body.Length is < 1 or > 3 ||
            function.Body[^1] is not IrStatement.Return { Value: { } expression }) return null;
        var before = function.Body.Length - 1;
        IrExpression Follow(IrExpression value)
        {
            if (before > 0 && value is IrExpression.Local local &&
                function.Body[before - 1] is IrStatement.Assign assignment && assignment.Target == local.Source &&
                local.Source.Index >= 2)
            {
                --before;
                return assignment.Value;
            }
            return value;
        }
        expression = Follow(expression);
        var unary = expression as IrExpression.Intrinsic;
        if (unary is { Id: IntrinsicId.F64Floor or IntrinsicId.F64Ceil or IntrinsicId.F64Trunc, Arguments: [var input] })
            expression = Follow(input);
        if (before != 0 || expression is not IrExpression.Binary
            { Left: IrExpression.Local { Source.Index: 0 }, Right: IrExpression.Local { Source.Index: 1 } } binary ||
            binary.Type != IrType.Number) return null;
        var calculation = binary with { Left = left, Right = right };
        if (unary == null) return calculation;
        return new IrExpression.Intrinsic(unary.Id, [calculation], unary.Type) { Span = unary.Span };
    }
}
