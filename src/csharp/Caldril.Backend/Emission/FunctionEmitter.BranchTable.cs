using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

internal sealed partial class FunctionEmitter
{
    // spec: OPCODE-010(6). A resume tests the same local against 0, 1, ...
    // A body can change the state, so retain later tests on fall-through.
    private int EmitStateTable(ImmutableArray<IrStatement> statements, int start)
    {
        if (statements[start] is not IrStatement.If(
            IrExpression.Binary(IrBinaryOperator.Equal, IrExpression.Local local, IrExpression.Number(0), _), _, []) ||
            local.Type != IrType.Number)
            return 0;
        var count = 0;
        while (start + count < statements.Length && count < ushort.MaxValue &&
            statements[start + count] is IrStatement.If(
                IrExpression.Binary(IrBinaryOperator.Equal, var source, IrExpression.Number(var number), _), _, []) &&
            local == source && number == count)
            count++;
        if (count < 5)
            return 0;

        var end = code.CreateLabel();
        var labels = new LabelId[count];
        for (var i = 0; i < count; i++)
            labels[i] = code.CreateLabel();
        var held = Value(local);
        var key = Acquire(Int32);
        var back = Acquire(IrType.Number);
        var exact = Acquire(IrType.Boolean);
        code.EmitUnary(OpCode.F64ToI32Wrap, key, held);
        code.EmitUnary(OpCode.I32ToF64, back, key);
        code.EmitBinary(OpCode.F64Equal, exact, back, held);
        code.EmitBranchFalse(exact, end);
        code.EmitBranchTable(key, (uint)count);
        foreach (var label in labels)
            code.EmitBranch(label);
        code.EmitBranch(end);
        Release(exact);
        Release(back);
        Release(key);
        Release(held);

        var test = false;
        for (var i = 0; i < count; i++)
        {
            var branch = (IrStatement.If)statements[start + i];
            using var span = EnterSpan(branch.Span);
            var next = code.CreateLabel();
            if (test)
                EmitJumpIfFalse(branch.Condition, next);
            code.MarkLabel(labels[i]);
            var flow = EmitBlock(branch.Then);
            if (i + 1 < count && flow == Flow.CanFallThrough &&
                branch.Then is [.., IrStatement.Assign(var slot, IrExpression.Number(var state))] && slot == local.Source)
            {
                // A known state can only enter a later arm on this pass.
                code.EmitBranch(state > i && state < count && state == (int)state ? labels[(int)state] : end);
            }
            else
                test |= flow == Flow.CanFallThrough;
            code.MarkLabel(next);
        }
        code.MarkLabel(end);
        return count;
    }
}
