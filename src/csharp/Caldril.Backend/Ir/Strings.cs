using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// String primitives over the VM's storage: a string is a buffer of bytes,
// UTF-8 by convention, with no encoding metadata (VM-LAYOUT-003(1)). These
// operations work in bytes; the code-point semantics of the profile (section
// 5, Strings) are built on them by the runtime library (Caldril.TypeScript.Runtime), which is
// also the only producer that may cut a string: a byte offset or count that
// does not fall on a code-point boundary makes a string that is not UTF-8.
//
// Concatenation is IrExpression.Intrinsic(StringConcat), and number to string
// is IrExpression.Intrinsic(SourceNumberToString); equality is
// IrExpression.Binary.
//
// Byte offsets and counts are Numbers and must be integers; a fractional or
// NaN value traps as an out-of-range one does (the VM's InvalidString).
public abstract partial record IrExpression
{
    public abstract record StringOperation : IrExpression
    {
        private protected StringOperation(IrType type)
            : base(type)
        {
        }

        // The operands in evaluation order, for passes that walk the tree.
        public abstract ImmutableArray<IrExpression> Operands { get; }
    }

    // The number of bytes (@string_byte_length).
    public sealed record StringByteLength(IrExpression Text) : StringOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Text];
    }

    // The byte at Offset, 0 to 255; traps unless 0 <= Offset < byte length
    // (@string_byte_at).
    public sealed record StringByteAt(IrExpression Text, IrExpression Offset) : StringOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Text, Offset];
    }

    // Whether Text's bytes from Offset begin with Prefix's; false, not a
    // trap, when Offset is outside the string (@string_starts_with_at).
    public sealed record StringStartsWithAt(IrExpression Text, IrExpression Prefix, IrExpression Offset) : StringOperation(IrType.Boolean)
    {
        public override ImmutableArray<IrExpression> Operands => [Text, Prefix, Offset];
    }

    // -1, 0 or 1 as Left orders before, equal to or after Right, comparing
    // bytes as unsigned numbers (@string_compare). For UTF-8 that is
    // code-point order, which is how the profile's `<` and `>` compare
    // strings. The VM returns exactly -1, 0 or 1 on every machine
    // (INTRINSIC-STRING-005(2)), so the result is converted, not
    // normalized.
    public sealed record StringCompare(IrExpression Left, IrExpression Right) : StringOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Left, Right];
    }

    // A new byte array holding the string's bytes (@string_to_bytes_utf8).
    public sealed record StringToBytes(IrExpression Text) : StringOperation(IrType.Bytes)
    {
        public override ImmutableArray<IrExpression> Operands => [Text];
    }

    // A new string of the byte array's bytes, copied without validation
    // (@string_from_bytes_utf8).
    public sealed record StringFromBytes(IrExpression Bytes) : StringOperation(IrType.String)
    {
        public override ImmutableArray<IrExpression> Operands => [Bytes];
    }
}
