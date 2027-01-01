using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Library;

// spec: CMP-HIL-022(4). Only checked runtime bodies use this private
// prelude. Byte offsets are checked before entering a VM intrinsic.
internal static class StringMethods
{
    internal static IrExpression Operand(string name, StringMethods.Method method, int index, IrExpression argument)
    {
        var (parameter, offset) = method.Parameters[index];
        return offset ? Offset(argument, $"String.{name}: argument {index + 1} ('{parameter}')") : argument;
    }

    // An i32 argument: an integral constant in range as it is, or a checked value.
    internal static IrExpression Offset(IrExpression value, string what) =>
        value is IrExpression.Number { Value: var constant } && double.IsInteger(constant) && constant is >= int.MinValue and <= int.MaxValue
            ? value
            : new IrExpression.CheckedInt32(value, $"{what} must be an integer from -2147483648 to 2147483647, not ", IsByte: false);

    internal sealed record Method(ImmutableArray<(string Name, bool IsOffset)> Parameters, IrType Result, Func<IrExpression, IrExpression[], IrExpression> Build);

    public static IReadOnlyDictionary<string, Method> All { get; } = new Dictionary<string, Method>(StringComparer.Ordinal)
    {
        // @string_concat (7).
        ["concat"] = new([("other", false)], IrType.String,
            static (s, a) => new IrExpression.Intrinsic(IntrinsicId.StringConcat, [s, a[0]], IrType.String)),
        // @string_starts_with_at (47): false, not a trap, for an offset outside the string.
        ["starts_with_at"] = new([("value", false), ("at", true)], IrType.Boolean,
            static (s, a) => new IrExpression.StringStartsWithAt(s, a[0], a[1])),
        // The code-point intrinsics (165 to 167).
        ["code_points"] = new([("fromByte", true), ("toByte", true)], IrType.Number,
            static (s, a) => new IrExpression.StringCodePoints(s, a[0], a[1])),
        ["advance"] = new([("fromByte", true), ("count", true)], IrType.Number,
            static (s, a) => new IrExpression.StringAdvance(s, a[0], a[1])),
        ["index_of"] = new([("needle", false), ("fromByte", true)], IrType.Number,
            static (s, a) => new IrExpression.StringIndexOf(s, a[0], a[1])),
        // @string_byte_length (45) and @string_byte_at (46), and IntrinsicId.StringCut.
        ["byte_length"] = new([], IrType.Number,
            static (s, a) => new IrExpression.StringByteLength(s)),
        ["byte_at"] = new([("index", true)], IrType.Number,
            static (s, a) => new IrExpression.StringByteAt(s, a[0])),
        ["cut"] = new([("fromByte", true), ("toByte", true)], IrType.String,
            static (s, a) => new IrExpression.StringCut(s, a[0], a[1])),
        // IntrinsicId.StringParseF64OrNan: Caldril's f64 is a number as it is.
        ["parse_f64_or_nan"] = new([], IrType.Number,
            static (s, a) => new IrExpression.Intrinsic(IntrinsicId.StringParseF64OrNan, [s], IrType.Number)),
    };

    // The prelude's String methods a TypeScript string does not have under their own names: the
    // profile's `length` and `slice` count code points.
    public static ImmutableArray<string> Excluded { get; } = ["length", "slice"];
}
