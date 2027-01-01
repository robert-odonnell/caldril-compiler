namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class MathRegressionTests
{
    [Fact]
    public async Task MathMatchesRecordedResultsAndRoundsHalvesUp()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function negativeZero(value: number): boolean { return value === 0 && 1 / value < 0; }
            function main(): number {
                if (Math.sin(-6.8141435999999995) !== -0.5063599307774066) return 1;
                if (Math.acos(0.5238347059999999) !== 1.0194497951222008) return 2;
                if (Math.atan(0.370881272) !== 0.3551548502003321) return 3;
                if (Math.log10(Math.PI) !== 0.4971498726941338 || Math.cbrt(0.5) !== 0.7937005259840998) return 4;
                if (1.1 ** 2.2 !== 1.2332863005546628 || Math.pow(Math.PI, 0.1) !== 1.1212823532318632) return 5;
                const notNumber = 1 ** (1 / 0);
                if (notNumber === notNumber) return 6;
                if (Math.hypot(1.1, 2.2, 3.3) !== 4.115823125451335 || Math.hypot(3e-200, 4e-200, 1e-199) !== 1.1180339887498948e-199) return 7;
                if (Math.round(2.5) !== 3 || Math.round(-2.5) !== -2 || Math.round(1.5) !== 2) return 8;
                if (!negativeZero(Math.round(-0.5)) || !negativeZero(Math.round(-0.49999999999999994))) return 9;
                if (Math.round(0.49999999999999994) !== 0 || negativeZero(Math.round(0.49999999999999994))) return 10;
                if (Math.round(4503599627370495.5) !== 4503599627370496 || Math.round(-4503599627370495.5) !== -4503599627370495) return 11;
                const roundedNan = Math.round(0 / 0);
                if (roundedNan === roundedNan || Math.round(1 / 0) !== 1 / 0) return 12;
                if (Math.sign(-3) !== -1 || Math.sign(0.25) !== 1 || !negativeZero(Math.sign(-0)) || negativeZero(Math.sign(0))) return 13;
                const signNan = Math.sign(0 / 0);
                if (signNan === signNan) return 14;
                if (Math.LOG10E !== 0.4342944819032518 || Math.LOG2E !== 1.4426950408889634 || Math.SQRT1_2 !== 0.7071067811865476) return 15;
                if (Math.trunc(-2.7) !== -2 || Math.floor(-2.5) !== -3 || Math.sqrt(2) !== 1.4142135623730951) return 16;
                if (Math.expm1(-0.5) !== -0.3934693402873666 || Math.log1p(2) !== 1.0986122886681096 || Math.log2(8) !== 3) return 17;
                if (Math.sinh(2) !== 3.626860407847019 || Math.cosh(Math.E) !== 7.610125138662288 || Math.tanh(0.5) !== 0.46211715726000974) return 18;
                if (Math.asinh(1) !== 0.881373587019543 || Math.acosh(Math.PI) !== 1.811526272460853 || Math.atanh(0.5) !== 0.5493061443340548) return 19;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task UnaryTranscendentalsAndCeilingPreserveSpecialValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
                const infinity = 1.0 / 0.0;
                if (1.0 / Math.tan(-0.0) !== -infinity || 1.0 / Math.asin(-0.0) !== -infinity) return 1;
                if (Math.asin(1) < 1.5707963267948965 || Math.asin(1) > 1.5707963267948968) return 2;
                if (Math.tan(0.5) < 0.5463024898437904 || Math.tan(0.5) > 0.5463024898437906) return 3;
                const outside = Math.asin(2);
                const infinite = Math.tan(infinity);
                if (outside === outside || infinite === infinite) return 4;
                if (Math.ceil(1.1) !== 2 || 1.0 / Math.ceil(-0.25) !== -infinity) return 5;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task NumberIsIntegerAcceptsOnlyFiniteWholeNumbers()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Reads { count: number = 0; }
            const reads = new Reads();
            function counted(value: number): number { reads.count++; return value; }
            function main(): number {
                const infinity = 1.0 / 0.0;
                const teeth: number = 42;
                if (!Number.isInteger(teeth) || !Number.isInteger(-0.0) || !Number.isInteger(1e300)) return 1;
                if (Number.isInteger(2.5) || Number.isInteger(infinity) || Number.isInteger(-infinity)) return 2;
                if (Number.isInteger(infinity - infinity)) return 3;
                if (!Number.isInteger(counted(7)) || reads.count !== 1) return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task LocalAndParameterMathValuesKeepTheirMembersAndConstants()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class OwnMath {
                PI: number = 7;
                max(value: number): number { return value + 10; }
                hypot(value: number): number { return value + 20; }
                abs(value: number): number { return value + 30; }
            }
            function call(Math: OwnMath): number { return Math.max(2) + Math.PI; }
            function destructured({ Math }: { Math: OwnMath }): number { return Math.hypot(3); }
            function main(): number {
                const Math = new OwnMath();
                if (Math.max(1) !== 11 || Math.PI !== 7 || call(Math) !== 19) return 1;
                if (destructured({Math}) !== 23) return 2;
                const callback: (Math: OwnMath) => number = Math => Math.max(4);
                if (callback(Math) !== 14) return 3;
                if (Math.abs(-3) !== 27) return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task ModuleMathDeclarationsAreNotRewrittenByName()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [("app.ts", """
            export {};
            class Math { static max(value: number): number { return value + 100; } }
            function main(): number { return Math.max(2) === 102 ? 0 : 1; }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task MathArgumentsAndSpreadSnapshotsEvaluateBeforeTheHelper()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const trace: number[] = []; function record(n: number): number { trace.push(n); return n; }
            console.log(Math.max(record(1), ...[record(2), record(3)]), trace.join(","));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 1,2,3", run.StandardOutput.TrimEnd());
    }
}
