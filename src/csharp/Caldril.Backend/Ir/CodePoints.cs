using System.Collections.Immutable;

namespace Caldril.Backend.Ir;

// Code points over the VM's UTF-8 strings (INTRINSIC-STRING-014 to
// INTRINSIC-STRING-017): the three code-point intrinsics, beside the byte primitives
// of Strings.cs. A runtime library builds its code-point semantics on them
// (Caldril.TypeScript.Runtime, RuntimeLibrary.Strings.cs).
//
// - A well-formed sequence is one of Unicode's well-formed UTF-8 byte
//   sequences; a boundary is 0, the byte length, or an offset whose byte is
//   not a continuation byte (0x80..0xBF).
// - Offsets and counts are Numbers that must be integers within the i32
//   range, as for the byte primitives (Int32Operand); any other value traps
//   InvalidString, as an out-of-range one does.
// - Every failure is a hard trap, InvalidString: ill-formed text and offsets
//   that are not boundaries are refused, never reinterpreted. A program that
//   must accept arbitrary bytes validates them first, where they become its
//   strings, and fails there with an error it can catch.
public abstract partial record IrExpression
{
    // The number of well-formed sequences that make up the bytes [From, To)
    // (@string_code_points). Traps unless both offsets are boundaries, From
    // <= To, and those bytes are wholly well formed. s.length is
    // StringCodePoints(s, 0, byte length): O(1) for ASCII and a cached count
    // for other well-formed text.
    public sealed record StringCodePoints(IrExpression Text, IrExpression From, IrExpression To) : StringOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Text, From, To];
    }

    // The byte offset after Count well-formed sequences from the boundary
    // From, or the byte length when the string ends first
    // (@string_advance). Traps for a negative Count, or for an ill-formed
    // sequence among the bytes it walks.
    public sealed record StringAdvance(IrExpression Text, IrExpression From, IrExpression Count) : StringOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Text, From, Count];
    }

    // The least byte offset at or after From where Needle's bytes occur in
    // Text, or -1 (@string_index_of). An empty needle gives From. A byte
    // search: it traps only when From is outside the string. For
    // well-formed text every match starts at a boundary.
    public sealed record StringIndexOf(IrExpression Text, IrExpression Needle, IrExpression From) : StringOperation(IrType.Number)
    {
        public override ImmutableArray<IrExpression> Operands => [Text, Needle, From];
    }

    // Copy [From, To), checking the endpoints before allocation. A cut from a
    // well-formed string preserves well-formedness (INTRINSIC-STRING-018).
    public sealed record StringCut(IrExpression Text, IrExpression From, IrExpression To) : StringOperation(IrType.String)
    {
        public override ImmutableArray<IrExpression> Operands => [Text, From, To];
    }
}
