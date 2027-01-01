using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

// String primitives over the VM's byte-level string intrinsics (STD-STR-*):
// @string_byte_length (45), @string_byte_at (46), @string_starts_with_at (47),
// @string_compare (9), @string_to_bytes_utf8 (36) and
// @string_from_bytes_utf8 (37). Offsets and counts go through Int32Operand
// (FunctionEmitter.Arrays.cs), so a non-integral one traps as InvalidString.
internal sealed partial class FunctionEmitter
{
    // The one quiet NaN the VM stores (INTRINSIC-CORE-008).

    private Register EmitString(IrExpression.StringOperation operation)
    {
        switch (operation)
        {
            case IrExpression.StringByteLength length:
            {
                var text = StringOperand(length.Text);
                code.EmitMove(new Register(1), text);
                Release(text);
                code.EmitCallIntrinsic(IntrinsicId.StringByteLength, new CallFrameOperands(new Register(1), 1));
                return Int32Result();
            }
            case IrExpression.StringByteAt byteAt:
            {
                var text = StringOperand(byteAt.Text);
                var offset = OffsetOperand(byteAt.Offset);
                code.EmitMove(new Register(1), text);
                code.EmitMove(new Register(2), offset);
                Release(offset);
                Release(text);
                code.EmitCallIntrinsic(IntrinsicId.StringByteAt, new CallFrameOperands(new Register(1), 2));
                return Int32Result();
            }
            case IrExpression.StringStartsWithAt startsWith:
            {
                var text = StringOperand(startsWith.Text);
                var prefix = StringOperand(startsWith.Prefix);
                var offset = OffsetOperand(startsWith.Offset);
                code.EmitMove(new Register(1), text);
                code.EmitMove(new Register(2), prefix);
                code.EmitMove(new Register(3), offset);
                Release(offset);
                Release(prefix);
                Release(text);
                code.EmitCallIntrinsic(IntrinsicId.StringStartsWithAt, new CallFrameOperands(new Register(1), 3));
                return TakeResult(IrType.Boolean)!.Value;
            }
            case IrExpression.StringCompare compare:
            {
                var left = StringOperand(compare.Left);
                var right = StringOperand(compare.Right);
                code.EmitMove(new Register(1), left);
                code.EmitMove(new Register(2), right);
                Release(right);
                Release(left);
                code.EmitCallIntrinsic(IntrinsicId.StringCompare, new CallFrameOperands(new Register(1), 2));
                // Exactly -1, 0 or 1 on every machine (INTRINSIC-STRING-005(2)).
                var order = TakeResult(Int32)!.Value;
                var number = Acquire(IrType.Number);
                code.EmitUnary(OpCode.I32ToF64, number, order);
                Release(order);
                return number;
            }
            case IrExpression.StringToBytes toBytes:
            {
                var text = StringOperand(toBytes.Text);
                code.EmitMove(new Register(1), text);
                Release(text);
                code.EmitCallIntrinsic(IntrinsicId.StringToUtf8, new CallFrameOperands(new Register(1), 1));
                return TakeResult(IrType.Bytes)!.Value;
            }
            case IrExpression.StringFromBytes fromBytes:
            {
                if (!fromBytes.Bytes.Type.IsByteArray)
                    throw new NotSupportedException($"A string is made from a byte array, not {Describe(fromBytes.Bytes.Type)}.");
                var bytes = Value(fromBytes.Bytes);
                code.EmitMove(new Register(1), bytes);
                Release(bytes);
                code.EmitCallIntrinsic(IntrinsicId.StringFromUtf8, new CallFrameOperands(new Register(1), 1));
                return TakeResult(IrType.String)!.Value;
            }
            case IrExpression.StringCodePoints or IrExpression.StringAdvance or IrExpression.StringIndexOf or IrExpression.StringCut:
                return EmitCodePoints(operation);
            default:
                throw new NotSupportedException($"The backend cannot lower {operation.GetType().Name}.");
        }
    }

    // A frontend may have already checked this offset at the Caldril i32 boundary.
    private Register OffsetOperand(IrExpression operand) =>
        operand.Type == IrType.Int32 ? Value(operand) : Int32Operand(operand);

    private Register StringOperand(IrExpression text)
    {
        if (text.Type != IrType.String)
            throw new NotSupportedException($"A string operation was given {Describe(text.Type)}.");
        return Value(text);
    }

    private static int StringWindow(IrExpression.StringOperation operation) => operation switch
    {
        IrExpression.StringByteLength or IrExpression.StringToBytes or IrExpression.StringFromBytes => 1,
        IrExpression.StringByteAt or IrExpression.StringCompare => 2,
        _ => 3,
    };
}
