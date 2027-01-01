using System.Collections.Frozen;
using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Math and Number. The math functions are the VM's intrinsics, which compute
// identical results on every host (INTRINSIC-CORE-008); the
// backend never evaluates math itself. What the profile defines beyond an
// intrinsic is written in TypeScript (Library/math.ts and number.ts): Math.round's
// ties, the signed zeros of min and max and Number's tests (RuntimeLibrary.Math.cs),
// and, since wave 14, parseFloat, parseInt and Number(text), bound here
// (34-runtime-library-in-typescript.md, section 16).
public sealed partial class RuntimeLibrary
{
    // Math functions that are one VM intrinsic, by their JavaScript name.
    // Math.round is not @f64_round, which rounds halves away from zero (C's
    // round); see Round.
    public static readonly FrozenDictionary<string, IntrinsicId> MathIntrinsics = new Dictionary<string, IntrinsicId>
    {
        ["floor"] = IntrinsicId.F64Floor,
        ["ceil"] = IntrinsicId.F64Ceil,
        ["trunc"] = IntrinsicId.F64Trunc,
        ["sqrt"] = IntrinsicId.F64Sqrt,
        ["cbrt"] = IntrinsicId.F64Cbrt,
        ["pow"] = IntrinsicId.F64Pow,
        ["exp"] = IntrinsicId.F64Exp,
        ["expm1"] = IntrinsicId.F64Expm1,
        ["log"] = IntrinsicId.F64Log,
        ["log1p"] = IntrinsicId.F64Log1p,
        ["log2"] = IntrinsicId.F64Log2,
        ["log10"] = IntrinsicId.F64Log10,
        ["sin"] = IntrinsicId.F64Sin,
        ["cos"] = IntrinsicId.F64Cos,
        ["tan"] = IntrinsicId.F64Tan,
        ["asin"] = IntrinsicId.F64Asin,
        ["acos"] = IntrinsicId.F64Acos,
        ["atan"] = IntrinsicId.F64Atan,
        ["atan2"] = IntrinsicId.F64Atan2,
        ["sinh"] = IntrinsicId.F64Sinh,
        ["cosh"] = IntrinsicId.F64Cosh,
        ["tanh"] = IntrinsicId.F64Tanh,
        ["asinh"] = IntrinsicId.F64Asinh,
        ["acosh"] = IntrinsicId.F64Acosh,
        ["atanh"] = IntrinsicId.F64Atanh,
        ["random"] = IntrinsicId.RandomNext,   // TS-TEXT-009
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // The Math and Number constants, as exact binary64 values
    // (each literal is the shortest decimal that reads back as that value).
    public static readonly FrozenDictionary<string, double> Constants = new Dictionary<string, double>
    {
        ["Math.E"] = 2.718281828459045,
        ["Math.LN10"] = 2.302585092994046,
        ["Math.LN2"] = 0.6931471805599453,
        ["Math.LOG10E"] = 0.4342944819032518,
        ["Math.LOG2E"] = 1.4426950408889634,
        ["Math.PI"] = 3.141592653589793,
        ["Math.SQRT1_2"] = 0.7071067811865476,
        ["Math.SQRT2"] = 1.4142135623730951,
        ["Number.EPSILON"] = 2.220446049250313e-16,
        ["Number.MAX_SAFE_INTEGER"] = 9007199254740991,
        ["Number.MIN_SAFE_INTEGER"] = -9007199254740991,
        ["Number.MAX_VALUE"] = 1.7976931348623157e308,
        ["Number.MIN_VALUE"] = 5e-324,
        ["Number.POSITIVE_INFINITY"] = double.PositiveInfinity,
        ["Number.NEGATIVE_INFINITY"] = double.NegativeInfinity,
        ["Number.NaN"] = NaN,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    // Math.<name>(arguments) for a function that is one intrinsic.
    public static IrExpression MathFunction(string name, params IrExpression[] arguments) =>
        MathIntrinsics.TryGetValue(name, out var id)
            ? new IrExpression.Intrinsic(id, [.. arguments], IrType.Number)
            : throw new ArgumentException($"Math.{name} is not one intrinsic.", nameof(name));

    // parseFloat(text): white space skipped, then the longest prefix that is a decimal literal
    // or "Infinity", signed; NaN when there is none (number.ts parseFloat). With wholeString it
    // is Number(text): the whole text, less the white space around it (number.ts fromString).
    // The VM parses the literal, correctly rounded on every host
    // (String.parse_f64_or_nan).
    public IrExpression ParseFloat(IrExpression text, bool wholeString = false) => wholeString
        ? Export("Number", "number.ts", "fromString", IrType.Number, text)
        : Export("parseFloat", "number.ts", "parseFloat", IrType.Number, text);

    // encodeURIComponent, decodeURIComponent, encodeURI and decodeURI (string.ts).
    public IrExpression UriText(IrExpression text, string name) =>
        Export(name, "string.ts", name.StartsWith("encode", StringComparison.Ordinal) ? "encodeUri" : "decodeUri", IrType.String,
            text, new IrExpression.Boolean(!name.EndsWith("Component", StringComparison.Ordinal)));

    // parseInt(text, radix): white space skipped, a sign, a 0x prefix for radix 16 or 0, then
    // the longest run of digits in the radix; NaN when there is none or the radix is outside
    // 2..36. An absent radix is 0 (number.ts parseInt). Decimal digits go to the VM's parse, so
    // a long one rounds to nearest; in any other radix the value is exact up to 2^53, and a
    // longer one fails rather than round (deferred).
    public IrExpression ParseInt(IrExpression text, IrExpression radix) =>
        Export("parseInt", "number.ts", "parseInt", IrType.Number, text, radix);
}
