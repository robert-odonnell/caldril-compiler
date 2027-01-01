using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// Raw arrays: the VM's own arrays (VM-LAYOUT-003(2), VM-LAYOUT-009,
// STDLIB-ARRAYS), the primitive the TypeScript runtime library builds
// `Array<T>` on (engineering/typescript-evolution/phase-3/10-arrays-and-strings.html).
//
// An array type is structural: `IrType.ArrayOf(element)` for any value type,
// with no program-level table. It holds its element type whole, by reference,
// so the element can be anything an IrType is (another array, a class, a
// function value, and whatever later kinds and properties add, such as
// nullability), and two array types are equal exactly when their elements are.
//
// A byte array (IrType.Bytes) stores each element in one byte, as the VM's
// array<u8>, and reads and writes it as a Number from 0 to 255. It is what
// strings convert to and from (@string_to_bytes_utf8, @string_from_bytes_utf8).
public readonly partial record struct IrType
{
    // The array's element is the field `element`, declared with IrType's
    // other instance state in Ir/ExecutableProgram.cs.

    private IrType(ArrayElement element)
        : this(IrTypeKind.Array)
    {
        this.element = element;
    }

    // (Built from the kind, not from IrType.Number: static initializers in
    // different files of a partial type run in no defined order.)
    public static readonly IrType Bytes = new(new ArrayElement(new IrType(IrTypeKind.Number), Packed: true));

    public static IrType ArrayOf(IrType element)
    {
        if (element.Kind is IrTypeKind.Void or IrTypeKind.ExitCode)
            throw new ArgumentException($"An array cannot hold a {element.Kind} value.", nameof(element));
        return new(new ArrayElement(element, Packed: false));
    }

    // The array as a host's contract spells it, which says nothing of its elements' nullability
    // (CMP-NATIVE-003(1)). The VM has it as another type than ArrayOf's: the two differ as elements of
    // an array of arrays, whose tests and casts compare the element type.
    public static IrType ContractArrayOf(IrType element) => new(new ArrayElement(element, Packed: false, InContract: true));

    public bool IsContractArray => IsArray && element is { InContract: true };

    public bool IsArray => Kind == IrTypeKind.Array;

    public bool IsByteArray => IsArray && element is { Packed: true };

    // The element type a read yields; a byte array's elements are Numbers.
    // (A method, not a property, so that the record's ToString never calls it
    // on a type that is not an array.)
    public IrType ElementType() =>
        IsArray && element is { } array ? array.Type : throw new InvalidOperationException($"A {Kind} type has no element type.");

    private sealed record ArrayElement(IrType Type, bool Packed, bool InContract = false);
}

// Array operations. Positions, lengths and counts are Numbers and must be
// integers: a fractional, NaN or out-of-range value traps exactly as an
// out-of-bounds integer does (the VM's InvalidArray, INTRINSIC-ARRAY-007), so an
// out-of-bounds read fails at run time and the element type stays T (profile
// Q2). Every operation evaluates its operands left to right.
public abstract partial record IrExpression
{
    public abstract record ArrayOperation : IrExpression
    {
        private protected ArrayOperation(IrType type)
            : base(type)
        {
        }

        // The operands in evaluation order, for passes that walk the tree.
        public abstract ImmutableArray<IrExpression> Operands { get; }
    }

    // A new array of Length elements, every one Fill (evaluated once, after
    // the allocation). The profile's arrays are dense, so there is no array
    // with holes, and no reference element is ever null.
    public sealed record NewArray(IrType ArrayType, IrExpression Length, IrExpression Fill) : ArrayOperation(ArrayType)
    {
        public override ImmutableArray<IrExpression> Operands => [Length, Fill];
    }

    // `[e1, e2, ...]`: a new array of the elements in order.
    public sealed record ArrayLiteral(IrType ArrayType, ImmutableArray<IrExpression> Elements) : ArrayOperation(ArrayType)
    {
        public override ImmutableArray<IrExpression> Operands => Elements;
    }

    // The array may be held as an Object: every array has its length in one place.
    public sealed record ArrayLength(IrExpression Array) : ArrayOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Array];
    }

    // The element at Index; traps when Index is not an integer in
    // 0 <= Index < length.
    public sealed record ArrayGet(IrExpression Array, IrExpression Index) : ArrayOperation(Array.Type.ElementType())
    {
        public override ImmutableArray<IrExpression> Operands => [Array, Index];
    }

    // The element at Index of an array held as an Object, whose element type only the
    // array itself knows: a reference as it is, a scalar in a box. Its index rule is ArrayGet's.
    public sealed record ArrayGetObject(IrExpression Array, IrExpression Index) : ArrayOperation(IrType.Object.OrNull())
    {
        public override ImmutableArray<IrExpression> Operands => [Array, Index];
    }

    // The same array read at another element type: a class instance as its base or as an object, a number
    // or boolean as the object that ArrayGet then boxes it into. Nothing is stored through it, and what
    // makes a new array from it copies the elements first: a slice has the array's own element type.
    // At a type parameter it is a value out of a slot whose own type is that parameter: an array is the one that was
    // put there, whatever its element type, and any other value is cast and tested as Narrow does.
    public sealed record ArrayView(IrExpression Array, IrType As) : ArrayOperation(As)
    {
        public override ImmutableArray<IrExpression> Operands => [Array];
    }

    // A new array of Count elements copied from Start; traps when the range
    // is not within the source (INTRINSIC-ARRAY-005(2)).
    public sealed record ArraySlice(IrExpression Array, IrExpression Start, IrExpression Count) : ArrayOperation(Array.Type)
    {
        public override ImmutableArray<IrExpression> Operands => [Array, Start, Count];
    }

    // Appends a snapshot of Values to Target in place and yields the new
    // length; Target keeps its identity, so every alias sees the elements
    // (INTRINSIC-ARRAY-008). Both must be the same array type.
    public sealed record ArrayAppend(IrExpression Target, IrExpression Values) : ArrayOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Target, Values];
    }

    // Shortens Target in place to its first Length elements and yields
    // Length; traps when Length is negative or beyond the current length
    // (INTRINSIC-ARRAY-009).
    public sealed record ArrayTruncate(IrExpression Target, IrExpression Length) : ArrayOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Target, Length];
    }
}

public abstract partial record IrStatement
{
    // `array[index] = value`, in place; traps when Index is not an integer in
    // 0 <= Index < length (an assignment never grows the array).
    public sealed record ArraySet(IrExpression Array, IrExpression Index, IrExpression Value) : IrStatement;
}
