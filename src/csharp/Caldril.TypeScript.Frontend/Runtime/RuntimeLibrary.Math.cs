using Caldril.Backend.Ir;

namespace Caldril.TypeScript.Runtime;

// Bind Math and Number helpers to declarations in the compiler's runtime object.
// The graph linker checks their signatures and lowers each reached body once.
public sealed partial class RuntimeLibrary
{
    internal Func<string, string, IrType, IrExpression[], IrExpression>? LocalExport { get; init; }

    // Math.round: halves toward +Infinity (math.ts).
    public IrExpression Round(IrExpression value) => Export("Math.round", "math.ts", "round", IrType.Number, value);

    // Math.sign: -1, 1, or the argument for 0, -0 and NaN.
    public IrExpression Sign(IrExpression value) => Export("Math.sign", "math.ts", "sign", IrType.Number, value);

    // Math.abs, with -0 as 0.
    public IrExpression Abs(IrExpression value) => Export("Math.abs", "math.ts", "abs", IrType.Number, value);

    // Math.min(a, b): NaN if either is, and -0 below 0.
    public IrExpression Min(IrExpression left, IrExpression right) => Export("Math.min", "math.ts", "min", IrType.Number, left, right);

    // Math.max(a, b): NaN if either is, and 0 above -0.
    public IrExpression Max(IrExpression left, IrExpression right) => Export("Math.max", "math.ts", "max", IrType.Number, left, right);

    // Math.min(...values) over a number array; Infinity for none.
    public IrExpression MinOf(IrExpression values) => Export("Math.min", "math.ts", "minOf", IrType.Number, values);

    // Math.max(...values) over a number array; -Infinity for none.
    public IrExpression MaxOf(IrExpression values) => Export("Math.max", "math.ts", "maxOf", IrType.Number, values);

    // Math.hypot(...values) over a number array; 0 for none.
    public IrExpression Hypot(IrExpression values) => Export("Math.hypot", "math.ts", "hypot", IrType.Number, values);

    // Number.isInteger: finite, with no fraction (math.ts).
    public IrExpression IsInteger(IrExpression value) => Export("Number.isInteger", "math.ts", "isInteger", IrType.Boolean, value);

    // Number.isSafeInteger: an integer of magnitude at most 2^53 - 1.
    public IrExpression IsSafeInteger(IrExpression value) => Export("Number.isSafeInteger", "math.ts", "isSafeInteger", IrType.Boolean, value);

    // Number.isFinite, and the global isFinite of a number.
    public IrExpression IsFinite(IrExpression value) => Export("Number.isFinite", "math.ts", "isFinite", IrType.Boolean, value);

    // Number.isNaN, and the global isNaN of a number.
    public IrExpression IsNaN(IrExpression value) => Export("Number.isNaN", "math.ts", "isNaN", IrType.Boolean, value);

    // Object.is of two numbers: NaN is itself, and -0 is not 0.
    public IrExpression SameNumber(IrExpression left, IrExpression right) => Export("Object.is", "math.ts", "sameNumber", IrType.Boolean, left, right);

    private IrExpression Export(string member, string file, string name, IrType result, params IrExpression[] arguments) =>
        LocalExport?.Invoke(file, name, result, arguments)
            ?? throw new RuntimeExportUnavailableException(member, file, name);
}
