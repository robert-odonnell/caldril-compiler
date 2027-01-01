using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// spec: CMP-IR-018, CMP-IR-019
// Scalar kinds and their operations (C2 step F1).
//
// The VM's i32, u8 and i64 values (VM-VALUES), as kinds of their own beside Number (the VM's f64)
// and Boolean:
// - i32 and u8 have constants and the operations a frontend lowers to: flags, byte fields and
//   identity comparisons. Addition wraps, and a shift masks its count to 31. TypeScript's own
//   arithmetic is on Numbers (Ir/ExecutableProgram.cs, IrExpression.Binary);
// - a u8 operation runs on the zero-extended value and keeps its low byte (VM-LAYOUT-003(3));
// - an i64 is only what an intrinsic gives. It is converted to a Number, and has no operation;
// - a numeric conversion is one VM conversion opcode, or none when the bits already hold the
//   value (u8 to i32).
public readonly partial record struct IrType
{
    public static readonly IrType I32 = new(IrTypeKind.I32);
    public static readonly IrType U8 = new(IrTypeKind.U8);
    public static readonly IrType I64 = new(IrTypeKind.I64);

    // A value of two 4-byte slots in an object: a Number or an i64.
    public bool IsWide => Kind is IrTypeKind.Number or IrTypeKind.I64;
}

public enum IrScalarOperator : byte
{
    Add,
    ShiftLeft,
    ShiftRight,
    BitwiseAnd,
    BitwiseOr,
    BitwiseXor,
    Equal,
    NotEqual,
    Less,
}

public abstract partial record IrExpression
{
    // A constant of an i32 or a u8.
    public sealed record ScalarConstant(IrType Scalar, int Value) : IrExpression(Scalar);

    // An operation on two i32 or two u8 operands. Addition, shifts and bitwise operators give that
    // kind; comparisons give a Boolean. Bitwise and, or and xor also take two Booleans and give a
    // Boolean.
    public sealed record ScalarBinary(IrScalarOperator Operator, IrExpression Left, IrExpression Right, IrType Result) : IrExpression(Result);

    // A numeric conversion: between i32 and u8, from either to a Number (exact), from an i64 to a
    // Number (the nearest value), or from a Number to an i32 (truncated and saturated, as
    // F64_TO_I32 does). An integer converted to u8 keeps its low byte.
    public sealed record Convert(IrExpression Value, IrType Target) : IrExpression(Target);

    // A new array of Length elements (an i32), each the zero value of its kind, with the element
    // witness of its element type (the outer witness, RMOD's OuterWitness purpose) and the
    // frontend's statement of whether its elements are references the collector traces. The IR
    // verifier refuses a statement that differs from the element kind's traced-ness (CMP-IR-019).
    public sealed record AllocateArray(IrType ArrayType, bool ElementsAreReferences, IrExpression Length) : IrExpression(ArrayType);
}

public static class IrScalars
{
    // The VM traces an array's elements exactly when its element kind is a reference or a type
    // parameter's value (VM-LAYOUT-003(4)); a byte array's never are.
    public static bool ElementsAreTraced(IrType arrayType) =>
        !arrayType.IsByteArray && (arrayType.ElementType().IsReference || arrayType.ElementType().IsTypeParameter);

    public static IrExpression I32(int value) => new IrExpression.ScalarConstant(IrType.I32, value);

    public static IrExpression U8(byte value) => new IrExpression.ScalarConstant(IrType.U8, value);
}

public abstract partial record IrExpression
{
    // The operands of a scalar node, in evaluation order, for passes that walk the tree.
    public static ImmutableArray<IrExpression> ScalarOperands(IrExpression expression) => expression switch
    {
        ScalarBinary binary => [binary.Left, binary.Right],
        Convert convert => [convert.Value],
        AllocateArray allocate => [allocate.Length],
        _ => [],
    };
}
