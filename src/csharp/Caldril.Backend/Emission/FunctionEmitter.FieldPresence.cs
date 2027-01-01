using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // spec: CMP-HIL-005(2), CMP-HIL-005(5). A register borrowed only
    // by the first argument below. Never cache a field across statements.
    private sealed record PresentField(Register Source, IrType Target) : IrExpression(Target);

    // The order list is a nullable reference array. Only remove a
    // presence check, never a witness check or an array conversion.
    private bool SameField(IrExpression test, IrExpression.Narrow read) =>
        test is IrExpression.GetField { Target: IrExpression.Local { Type.Kind: IrTypeKind.Class },
            Type: { IsArray: true, IsNullable: true } } &&
        read.Value == test && read.Target == test.Type.NonNull() &&
        NarrowingWitness(test.Type, read.Target) is null;

    // spec: TS-RECORD-004(27). The setter checks the member slot and its
    // presence bit before moving the name. The order reader goes straight
    // to the call. Only accept direct reads and scalar tests in between.
    private bool EmitPresentField(IrStatement.If statement)
    {
        if (statement is not { Then: [var action], Else.IsEmpty: true })
            return false;
        var and = statement.Condition as IrExpression.Logical;
        if ((and?.Left ?? statement.Condition) is not IrExpression.Unary(IrUnaryOperator.Not, IrExpression.IsNull(var test) check) present ||
            and != null && (and.Operator != IrLogicalOperator.And || !PureTest(and.Right)))
            return false;
        var value = action switch
        {
            IrStatement.SetField { Target: IrExpression.Local } store => store.Value,
            IrStatement.Return give => give.Value,
            _ => null
        };
        if (value is not IrExpression.Inject(IrExpression.Call { Callee: IrCallee.Function,
                Arguments: [IrExpression.Narrow read, ..] } call, _) inject || !SameField(test, read))
            return false;

        var end = code.CreateLabel();
        Register held;
        using (EnterSpan(and?.Span))
        {
            using (EnterSpan(present.Span))
                held = BranchIfMissing(check, end);
            if (and != null)
                EmitJumpIfFalse(and.Right, end);
        }
        var args = call.Arguments.SetItem(0, new PresentField(held, read.Type) { Span = read.Span });
        var updated = inject with { Value = call with { Arguments = args } };
        EmitStatement(action is IrStatement.SetField set ? set with { Value = updated } :
            ((IrStatement.Return)action) with { Value = updated });
        Release(held);
        code.MarkLabel(end);
        return true;

        static bool PureTest(IrExpression test, int depth = 0) => depth < 8 && test switch
        {
            IrExpression.GetField { Target: IrExpression.Local { Type.Kind: IrTypeKind.Class } } or IrExpression.ScalarConstant => true,
            IrExpression.Unary(IrUnaryOperator.Not, var operand) => PureTest(operand, depth + 1),
            IrExpression.IsAbsence(var operand, _) => PureTest(operand, depth + 1),
            IrExpression.Logical(_, var left, var right) => PureTest(left, depth + 1) && PureTest(right, depth + 1),
            IrExpression.ScalarBinary(_, var left, var right, _) =>
                PureTest(left, depth + 1) && PureTest(right, depth + 1),
            _ => false
        };
    }

    private Register BranchIfMissing(IrExpression.IsNull check, LabelId missing)
    {
        using var test = EnterSpan(check.Span);
        var held = Value(check.Value);
        BranchIfNull(held, check.Value.Type, missing);
        return held;
    }

    // An earlier member may need a fresh initial order. The call is on
    // the absent arm only and its result is the one used on that arm.
    private Register? FieldOrDefault(IrExpression.Conditional conditional)
    {
        if (conditional is not (IrExpression.IsNull(var test) check, var fallback, IrExpression.Narrow read) ||
            !SameField(test, read) || fallback.Type != read.Type)
            return null;
        var result = AcquireForPaths(read.Type);
        var missing = code.CreateLabel();
        var end = code.CreateLabel();
        var held = BranchIfMissing(check, missing);
        code.EmitMove(result, held);
        Release(held);
        code.EmitBranch(end);
        code.MarkLabel(missing);
        var initial = Value(fallback);
        code.EmitMove(result, initial);
        Release(initial);
        code.MarkLabel(end);
        return result;
    }
}
