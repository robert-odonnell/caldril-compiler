using Caldril.Backend.Ir;
using Caldril.Bytecode;

namespace Caldril.Backend.Emission;

// CMP-IR-018(3): Number bitwise operations apply ToInt32 before the shift or mask.
internal sealed partial class FunctionEmitter
{
    private Register ToInt32(IrExpression operand)
    {
        // The low 32 bits of a bitwise result, or of a constant, are known without its number:
        // converting an i32 or a u32 to binary64 is exact, and ToInt32 takes the same bits back.
        if (operand is IrExpression.Binary { Operator: >= IrBinaryOperator.BitwiseAnd and <= IrBinaryOperator.UnsignedShiftRight } bitwise)
        {
            using var span = EnterSpan(operand.Span);
            return EmitInt32(bitwise);
        }
        const double MaximumSafeInteger = 9007199254740991;
        if (operand is IrExpression.Number { Value: >= -MaximumSafeInteger and <= MaximumSafeInteger } constant && constant.Value == Math.Truncate(constant.Value))
        {
            using var span = EnterSpan(operand.Span);
            var literal = Acquire(Int32);
            code.EmitI32Const(literal, unchecked((int)(long)constant.Value));
            return literal;
        }
        var number = Value(operand);
        var integer = Acquire(Int32);
        code.EmitUnary(OpCode.F64ToI32Wrap, integer, number);
        Release(number);
        return integer;
    }

    // spec: CMP-IR-018(3), OPCODE-010(8). The signed result of & is
    // exactly representable as a Number, so zero tests need no round trip.
    private Register EmitBitTest(Register word, int mask)
    {
        var result = Acquire(IrType.Boolean);
        code.EmitI32Test(result, word, unchecked((uint)mask));
        Release(word);
        return result;
    }

    private Register EmitBitwise(IrExpression.Binary binary)
    {
        var integer = EmitInt32(binary);
        var number = Acquire(IrType.Number);
        var conversion = binary.Operator == IrBinaryOperator.UnsignedShiftRight ? OpCode.U32ToF64 : OpCode.I32ToF64;
        code.EmitUnary(conversion, number, integer);
        Release(integer);
        return number;
    }

    private Register EmitInt32(IrExpression.Binary binary)
    {
        var left = ToInt32(binary.Left);
        var right = ToInt32(binary.Right);
        // VM shifts mask the count to five bits.
        code.EmitBinary(binary.Operator switch
        {
            IrBinaryOperator.BitwiseAnd => OpCode.I32And,
            IrBinaryOperator.BitwiseOr => OpCode.I32Or,
            IrBinaryOperator.BitwiseXor => OpCode.I32Xor,
            IrBinaryOperator.ShiftLeft => OpCode.I32ShiftLeft,
            IrBinaryOperator.ShiftRight => OpCode.I32ShiftRight,
            IrBinaryOperator.UnsignedShiftRight => OpCode.I32ShiftRightUnsigned,
            _ => throw new ArgumentOutOfRangeException(nameof(binary))
        }, left, left, right);
        Release(right);
        return left;
    }
}
