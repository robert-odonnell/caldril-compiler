using Caldril.Backend.Ir;
using Caldril.TypeScript.Runtime;
using Caldril.Backend.Links;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;
using static Caldril.TypeScript.Frontend.Tests.RuntimeIr.IrPrograms;

namespace Caldril.TypeScript.Frontend.Tests.RuntimeIr;

// Math and Number: the VM's portable math intrinsics, and the runtime
// library's helpers over them (Library/RuntimeLibrary.Numbers.cs). Every
// value prints in ECMAScript notation (intrinsic 145) with its reciprocal
// beside it, so the reciprocal of a signed zero shows its sign. Native
// and WebAssembly builds must produce identical text.
public sealed class MathTests
{
    private static readonly double NaN = BitConverter.Int64BitsToDouble(0x7FF8000000000000);
    private const double Infinity = double.PositiveInfinity;

    private static readonly (string Name, double[] Inputs)[] Unary =
    [
        ("floor", [2.7, -2.7, -0.5, 1e300]), ("ceil", [2.2, -2.2, -0.5]), ("trunc", [2.7, -2.7, -0.5]), ("sqrt", [2, -1, 1e-310]),
        ("cbrt", [27, -8, 2]), ("exp", [1, -1, 710, 1e-10]), ("expm1", [1e-10, 1]), ("log", [10, 0, -1]), ("log1p", [1e-10, -1]), ("log2", [8, 3]),
        ("log10", [1000, 2]), ("sin", [1, 3.141592653589793, 1e10]), ("cos", [1, 3.141592653589793, 1e10]), ("tan", [1, 0.7853981633974483]),
        ("asin", [0.5, 2]), ("acos", [0.5, -1]), ("atan", [1, Infinity]), ("sinh", [1, -0.0]), ("cosh", [1]), ("tanh", [0.5, 30]),
        ("asinh", [1]), ("acosh", [2, 0.5]), ("atanh", [0.5, 1]),
    ];

    private static readonly (string Name, (double X, double Y)[] Inputs)[] Binary =
    [
        ("pow", [(2, 10), (2, 0.5), (1, NaN), (NaN, 0), (-8, 0.3333333333333333), (-0.0, -1), (10, 308), (10, -5)]),
        ("atan2", [(1, 1), (-0.0, -1), (0, -0.0), (1, 0)]),
    ];

    private static readonly double[] Rounds = [2.5, -2.5, -0.5, 0.49999999999999994, 4503599627370497, NaN, Infinity, -0.0, 1.5, -1.5, 0.5, -0.4];
    private static readonly double[] Signs = [3, -3, -0.0, 0, NaN, -Infinity];
    private static readonly double[] Absolutes = [-0.0, -3, 3, NaN, -Infinity];
    private static readonly (double A, double B)[] Pairs = [(0, -0.0), (-0.0, 0), (1, 2), (2, 1), (NaN, 1), (1, NaN), (-0.0, -0.0), (3, 3)];
    private static readonly double[][] Lists = [[], [3, 1, 2], [3, NaN, 1], [1, -0.0, 0], [0, -0.0, -1]];
    private static readonly string[] MathConstants = ["E", "LN10", "LN2", "LOG10E", "LOG2E", "PI", "SQRT1_2", "SQRT2"];
    private static readonly string[] NumberConstants =
        ["EPSILON", "MAX_SAFE_INTEGER", "MIN_SAFE_INTEGER", "MAX_VALUE", "MIN_VALUE", "POSITIVE_INFINITY", "NEGATIVE_INFINITY", "NaN"];
    private static readonly double[] Tested = [5, 5.5, Infinity, NaN, -0.0, 9007199254740992, 9007199254740991, -9007199254740991, 1e300];

    private static readonly string[] Floats =
    [
        "3.14", "  -0.5e-3xyz", "Infinityx", "-Infinity", "+.5", "5.", ".", "e5", "1e", "1e+", "0x10", "1e400", "-1e400", "1e-400", "\u00A0\u3000 42",
        "", "-", "-0", "123456789012345678901234567890", "0.1", "2.2250738585072011e-308", "4.9e-324", "2e-324", "1.7976931348623159e308", "0e500", "00012", "1_000",
        "١٢", "-.5", "1.e5", ".e5", "1e-7", "  +1E+2!", "infinity", "0." + new string('0', 329) + "1e5",
    ];

    private static readonly (string Text, double Radix)[] Integers =
    [
        ("42", 0), ("  -42px", 0), ("0x1F", 0), ("0X1f", 16), ("1f", 16), ("z", 36), ("Z9", 36), ("101", 2), ("12", 1), ("12", 37), ("0x", 0), ("", 0), ("-0", 0),
        ("123456789012345678901234567890", 0), ("9007199254740993", 10), ("1e3", 0), ("12.9", 0), ("ff", 4294967312), ("7", NaN), ("Infinity", 0), ("\u3000 7", 0),
        ("0x10", 10), ("-0x10", 0), ("777", 8), ("1fffffffffffff", 16), ("12", -4294967286), ("+5", 0), ("- 5", 0),
    ];

    // Includes pow(10, -5), which exercises the bundled fdlibm pow.
    private const string Expected =
        "floor(2.7): 2 0.5\n" +
        "floor(-2.7): -3 -0.3333333333333333\n" +
        "floor(-0.5): -1 -1\n" +
        "floor(1e+300): 1e+300 1e-300\n" +
        "ceil(2.2): 3 0.3333333333333333\n" +
        "ceil(-2.2): -2 -0.5\n" +
        "ceil(-0.5): 0 -Infinity\n" +
        "trunc(2.7): 2 0.5\n" +
        "trunc(-2.7): -2 -0.5\n" +
        "trunc(-0.5): 0 -Infinity\n" +
        "sqrt(2): 1.4142135623730951 0.7071067811865475\n" +
        "sqrt(-1): NaN NaN\n" +
        "sqrt(1e-310): 9.999999999999986e-156 1.0000000000000014e+155\n" +
        "cbrt(27): 3 0.3333333333333333\n" +
        "cbrt(-8): -2 -0.5\n" +
        "cbrt(2): 1.2599210498948732 0.7937005259840997\n" +
        "exp(1): 2.718281828459045 0.36787944117144233\n" +
        "exp(-1): 0.36787944117144233 2.718281828459045\n" +
        "exp(710): Infinity 0\n" +
        "exp(1e-10): 1.0000000001 0.9999999999\n" +
        "expm1(1e-10): 1.00000000005e-10 9999999999.5\n" +
        "expm1(1): 1.718281828459045 0.5819767068693265\n" +
        "log(10): 2.302585092994046 0.43429448190325176\n" +
        "log(0): -Infinity 0\n" +
        "log(-1): NaN NaN\n" +
        "log1p(1e-10): 9.999999999500001e-11 10000000000.5\n" +
        "log1p(-1): -Infinity 0\n" +
        "log2(8): 3 0.3333333333333333\n" +
        "log2(3): 1.584962500721156 0.6309297535714575\n" +
        "log10(1000): 3 0.3333333333333333\n" +
        "log10(2): 0.3010299956639812 3.321928094887362\n" +
        "sin(1): 0.8414709848078965 1.1883951057781212\n" +
        "sin(3.141592653589793): 1.2246467991473532e-16 8165619676597685\n" +
        "sin(10000000000): -0.4875060250875107 -2.0512566994848793\n" +
        "cos(1): 0.5403023058681398 1.8508157176809255\n" +
        "cos(3.141592653589793): -1 -1\n" +
        "cos(10000000000): 0.873119622676856 1.1453184352152657\n" +
        "tan(1): 1.5574077246549023 0.6420926159343306\n" +
        "tan(0.7853981633974483): 0.9999999999999999 1.0000000000000002\n" +
        "asin(0.5): 0.5235987755982989 1.9098593171027438\n" +
        "asin(2): NaN NaN\n" +
        "acos(0.5): 1.0471975511965979 0.9549296585513719\n" +
        "acos(-1): 3.141592653589793 0.3183098861837907\n" +
        "atan(1): 0.7853981633974483 1.2732395447351628\n" +
        "atan(Infinity): 1.5707963267948966 0.6366197723675814\n" +
        "sinh(1): 1.1752011936438014 0.8509181282393216\n" +
        "sinh(0): 0 -Infinity\n" +
        "cosh(1): 1.5430806348152437 0.6480542736638855\n" +
        "tanh(0.5): 0.46211715726000974 2.163953413738653\n" +
        "tanh(30): 1 1\n" +
        "asinh(1): 0.881373587019543 1.134592657106511\n" +
        "acosh(2): 1.3169578969248166 0.759325717500207\n" +
        "acosh(0.5): NaN NaN\n" +
        "atanh(0.5): 0.5493061443340548 1.820478453253675\n" +
        "atanh(1): Infinity 0\n" +
        "pow(2, 10): 1024 0.0009765625\n" +
        "pow(2, 0.5): 1.4142135623730951 0.7071067811865475\n" +
        "pow(1, NaN): NaN NaN\n" +
        "pow(NaN, 0): 1 1\n" +
        "pow(-8, 0.3333333333333333): NaN NaN\n" +
        "pow(0, -1): -Infinity 0\n" +
        "pow(10, 308): 1e+308 1e-308\n" +
        "pow(10, -5): 0.000009999999999999999 100000.00000000001\n" +
        "atan2(1, 1): 0.7853981633974483 1.2732395447351628\n" +
        "atan2(0, -1): -3.141592653589793 -0.3183098861837907\n" +
        "atan2(0, 0): 3.141592653589793 0.3183098861837907\n" +
        "atan2(1, 0): 1.5707963267948966 0.6366197723675814\n" +
        "round(2.5): 3 0.3333333333333333\n" +
        "round(-2.5): -2 -0.5\n" +
        "round(-0.5): 0 -Infinity\n" +
        "round(0.49999999999999994): 0 Infinity\n" +
        "round(4503599627370497): 4503599627370497 2.2204460492503126e-16\n" +
        "round(NaN): NaN NaN\n" +
        "round(Infinity): Infinity 0\n" +
        "round(0): 0 -Infinity\n" +
        "round(1.5): 2 0.5\n" +
        "round(-1.5): -1 -1\n" +
        "round(0.5): 1 1\n" +
        "round(-0.4): 0 -Infinity\n" +
        "sign(3): 1 1\n" +
        "sign(-3): -1 -1\n" +
        "sign(0): 0 -Infinity\n" +
        "sign(0): 0 Infinity\n" +
        "sign(NaN): NaN NaN\n" +
        "sign(-Infinity): -1 -1\n" +
        "abs(0): 0 Infinity\n" +
        "abs(-3): 3 0.3333333333333333\n" +
        "abs(3): 3 0.3333333333333333\n" +
        "abs(NaN): NaN NaN\n" +
        "abs(-Infinity): Infinity 0\n" +
        "min(0, 0): 0 -Infinity\n" +
        "max(0, 0): 0 Infinity\n" +
        "min(0, 0): 0 -Infinity\n" +
        "max(0, 0): 0 Infinity\n" +
        "min(1, 2): 1 1\n" +
        "max(1, 2): 2 0.5\n" +
        "min(2, 1): 1 1\n" +
        "max(2, 1): 2 0.5\n" +
        "min(NaN, 1): NaN NaN\n" +
        "max(NaN, 1): NaN NaN\n" +
        "min(1, NaN): NaN NaN\n" +
        "max(1, NaN): NaN NaN\n" +
        "min(0, 0): 0 -Infinity\n" +
        "max(0, 0): 0 -Infinity\n" +
        "min(3, 3): 3 0.3333333333333333\n" +
        "max(3, 3): 3 0.3333333333333333\n" +
        "minOf 0: Infinity 0; maxOf: -Infinity 0\n" +
        "minOf 3: 1 1; maxOf: 3 0.3333333333333333\n" +
        "minOf 3: NaN NaN; maxOf: NaN NaN\n" +
        "minOf 3: 0 -Infinity; maxOf: 1 1\n" +
        "minOf 3: -1 -1; maxOf: 0 Infinity\n" +
        "Math.E: 2.718281828459045\n" +
        "Math.LN10: 2.302585092994046\n" +
        "Math.LN2: 0.6931471805599453\n" +
        "Math.LOG10E: 0.4342944819032518\n" +
        "Math.LOG2E: 1.4426950408889634\n" +
        "Math.PI: 3.141592653589793\n" +
        "Math.SQRT1_2: 0.7071067811865476\n" +
        "Math.SQRT2: 1.4142135623730951\n" +
        "Number.EPSILON: 2.220446049250313e-16\n" +
        "Number.MAX_SAFE_INTEGER: 9007199254740991\n" +
        "Number.MIN_SAFE_INTEGER: -9007199254740991\n" +
        "Number.MAX_VALUE: 1.7976931348623157e+308\n" +
        "Number.MIN_VALUE: 5e-324\n" +
        "Number.POSITIVE_INFINITY: Infinity\n" +
        "Number.NEGATIVE_INFINITY: -Infinity\n" +
        "Number.NaN: NaN\n" +
        "is(5): true true true false\n" +
        "is(5.5): false false true false\n" +
        "is(Infinity): false false false false\n" +
        "is(NaN): false false false true\n" +
        "is(0): true true true false\n" +
        "is(9007199254740992): true false true false\n" +
        "is(9007199254740991): true true true false\n" +
        "is(-9007199254740991): true true true false\n" +
        "is(1e+300): true false true false\n" +
        "parseFloat 0: 3.14 0.3184713375796178\n" +
        "parseFloat 1: -0.0005 -2000\n" +
        "parseFloat 2: Infinity 0\n" +
        "parseFloat 3: -Infinity 0\n" +
        "parseFloat 4: 0.5 2\n" +
        "parseFloat 5: 5 0.2\n" +
        "parseFloat 6: NaN NaN\n" +
        "parseFloat 7: NaN NaN\n" +
        "parseFloat 8: 1 1\n" +
        "parseFloat 9: 1 1\n" +
        "parseFloat 10: 0 Infinity\n" +
        "parseFloat 11: Infinity 0\n" +
        "parseFloat 12: -Infinity 0\n" +
        "parseFloat 13: 0 Infinity\n" +
        "parseFloat 14: 42 0.023809523809523808\n" +
        "parseFloat 15: NaN NaN\n" +
        "parseFloat 16: NaN NaN\n" +
        "parseFloat 17: 0 -Infinity\n" +
        "parseFloat 18: 1.2345678901234568e+29 8.1000000729e-30\n" +
        "parseFloat 19: 0.1 10\n" +
        "parseFloat 20: 2.225073858507201e-308 4.494232837155791e+307\n" +
        "parseFloat 21: 5e-324 Infinity\n" +
        "parseFloat 22: 0 Infinity\n" +
        "parseFloat 23: Infinity 0\n" +
        "parseFloat 24: 0 Infinity\n" +
        "parseFloat 25: 12 0.08333333333333333\n" +
        "parseFloat 26: 1 1\n" +
        "parseFloat 27: NaN NaN\n" +
        "parseFloat 28: -0.5 -2\n" +
        "parseFloat 29: 100000 0.00001\n" +
        "parseFloat 30: NaN NaN\n" +
        "parseFloat 31: 1e-7 10000000\n" +
        "parseFloat 32: 100 0.01\n" +
        "parseFloat 33: NaN NaN\n" +
        "parseFloat 34: 0 Infinity\n" +
        "parseInt 0: 42 0.023809523809523808\n" +
        "parseInt 1: -42 -0.023809523809523808\n" +
        "parseInt 2: 31 0.03225806451612903\n" +
        "parseInt 3: 31 0.03225806451612903\n" +
        "parseInt 4: 31 0.03225806451612903\n" +
        "parseInt 5: 35 0.02857142857142857\n" +
        "parseInt 6: 1269 0.0007880220646178094\n" +
        "parseInt 7: 5 0.2\n" +
        "parseInt 8: NaN NaN\n" +
        "parseInt 9: NaN NaN\n" +
        "parseInt 10: NaN NaN\n" +
        "parseInt 11: NaN NaN\n" +
        "parseInt 12: 0 -Infinity\n" +
        "parseInt 13: 1.2345678901234568e+29 8.1000000729e-30\n" +
        "parseInt 14: 9007199254740992 1.1102230246251565e-16\n" +
        "parseInt 15: 1 1\n" +
        "parseInt 16: 12 0.08333333333333333\n" +
        "parseInt 17: 255 0.00392156862745098\n" +
        "parseInt 18: 7 0.14285714285714285\n" +
        "parseInt 19: NaN NaN\n" +
        "parseInt 20: 7 0.14285714285714285\n" +
        "parseInt 21: 0 Infinity\n" +
        "parseInt 22: -16 -0.0625\n" +
        "parseInt 23: 511 0.0019569471624266144\n" +
        "parseInt 24: 9007199254740991 1.1102230246251568e-16\n" +
        "parseInt 25: 12 0.08333333333333333\n" +
        "parseInt 26: 5 0.2\n" +
        "parseInt 27: NaN NaN\n";

    [Fact]
    public async Task MathAndNumberMatchRecordedOutput()
    {
        var run = await RunWithLibraryAsync((library, main) =>
        {
            var value = main.Local("value", IrType.Number);
            var other = main.Local("other", IrType.Number);
            var statements = new List<IrStatement>();
            // "<label><value> <1/value><rest>"
            void Line(IrExpression label, IrExpression result)
            {
                statements.Add(Set(value, result));
                statements.Add(Do(Print(Concat(label, Concat(NumberText(Get(value)),
                    Concat(Text(" "), NumberText(Div(Num(1), Get(value)))))))));
            }
            IrExpression Label(string name, params double[] inputs) =>
                Concat(Text(name + "("), Concat(inputs.Select(x => NumberText(Num(x))).Aggregate((a, b) => Concat(a, Concat(Text(", "), b))), Text("): ")));

            foreach (var (name, inputs) in Unary)
                foreach (var x in inputs)
                    Line(Label(name, x), RuntimeLibrary.MathFunction(name, Num(x)));
            foreach (var (name, inputs) in Binary)
                foreach (var (x, y) in inputs)
                    Line(Label(name, x, y), RuntimeLibrary.MathFunction(name, Num(x), Num(y)));
            foreach (var x in Rounds)
                Line(Label("round", x), library.Round(Num(x)));
            foreach (var x in Signs)
                Line(Label("sign", x), library.Sign(Num(x)));
            foreach (var x in Absolutes)
                Line(Label("abs", x), library.Abs(Num(x)));
            foreach (var (a, b) in Pairs)
            {
                Line(Label("min", a, b), library.Min(Num(a), Num(b)));
                Line(Label("max", a, b), library.Max(Num(a), Num(b)));
            }
            foreach (var list in Lists)
            {
                var values = ArrayOf(IrType.Number, [.. list.Select(Num)]);
                IrExpression Pair(IrLocal local) => Concat(NumberText(Get(local)), Concat(Text(" "), NumberText(Div(Num(1), Get(local)))));
                statements.Add(Set(value, library.MinOf(values)));
                statements.Add(Set(other, library.MaxOf(values)));
                statements.Add(Do(Print(Concat(Text($"minOf {list.Length}: "), Concat(Pair(value), Concat(Text("; maxOf: "), Pair(other)))))));
            }
            foreach (var name in MathConstants)
                statements.Add(Do(Print(Concat(Text($"Math.{name}: "), NumberText(Num(RuntimeLibrary.Constants["Math." + name]))))));
            foreach (var name in NumberConstants)
                statements.Add(Do(Print(Concat(Text($"Number.{name}: "), NumberText(Num(RuntimeLibrary.Constants["Number." + name]))))));
            foreach (var x in Tested)
            {
                IrExpression Flag(IrExpression test) => Intrinsic(IntrinsicId.BoolToString, IrType.String, test);
                var flags = new[] { library.IsInteger(Num(x)), library.IsSafeInteger(Num(x)), library.IsFinite(Num(x)), library.IsNaN(Num(x)) }
                    .Select(Flag).Aggregate((a, b) => Concat(a, Concat(Text(" "), b)));
                statements.Add(Do(Print(Concat(Label("is", x), flags))));
            }
            for (var index = 0; index < Floats.Length; index++)
                Line(Text($"parseFloat {index}: "), library.ParseFloat(Text(Floats[index])));
            for (var index = 0; index < Integers.Length; index++)
                Line(Text($"parseInt {index}: "), library.ParseInt(Text(Integers[index].Text), Num(Integers[index].Radix)));
            return statements;
        });

        AssertOutput(run, Expected);
    }

    // parseInt in a radix other than 10 accumulates exactly up to 2^53 and
    // fails beyond it.
    [Fact]
    public async Task ANonDecimalParseIntBeyond2To53Fails()
    {
        var run = await RunWithLibraryAsync((library, main) =>
        [
            PrintNumber(library.ParseInt(Text("1fffffffffffff"), Num(16))),
            PrintNumber(library.ParseInt(Text("3fffffffffffff"), Num(16))),
        ]);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("9007199254740991\n", run.StandardOutput);
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: parseInt:", run.StandardError);
    }

    [Fact]
    public void OnlyOneIntrinsicFunctionsBindDirectly()
    {
        Assert.Equal(IntrinsicId.F64Atan2, ((IrExpression.Intrinsic)RuntimeLibrary.MathFunction("atan2", Num(1), Num(2))).Id);
        // @f64_round rounds halves away from zero (C's round), not as Math.round.
        Assert.Throws<ArgumentException>(() => RuntimeLibrary.MathFunction("round", Num(1)));
    }

    private static Task<ToolRun> RunWithLibraryAsync(
        Func<RuntimeLibrary, IrFunctionBuilder, IEnumerable<IrStatement>> body,
        [System.Runtime.CompilerServices.CallerMemberName] string test = "") =>
        StringTests.RunWithLibraryAsync(body, test);
}
