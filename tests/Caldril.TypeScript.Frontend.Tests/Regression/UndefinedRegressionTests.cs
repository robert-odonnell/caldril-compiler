namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class UndefinedRegressionTests
{
    [Fact]
    public async Task CompoundGuardsNarrowBothValuesAndShortCircuitOperands()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Pt { z: number; }
            function both(a: Pt | undefined, b: Pt | undefined): number {
              if (a === undefined || b === undefined) return 0;
              return a.z + b.z;
            }
            function inverted(a: Pt | undefined, b: Pt | undefined): number {
              const present = a !== undefined && b !== undefined;
              if (!present) return 0;
              return a.z + b.z;
            }
            function short(a: Pt | undefined): boolean {
              return a !== undefined && a.z > 0;
            }
            function main(): number {
              const pt: Pt = {z: 4};
              if (short(undefined) || !short(pt)) return 1;
              return (both(pt, pt) + both(pt, undefined) + inverted(pt, pt) + inverted(undefined, pt)) as number;
            }
            const result = main();
            if (result !== 16) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task OptionalFieldsDefaultToUndefinedAndAllowTypedPresentValues()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Point { readonly x: number; }
            interface Shape { readonly point?: Point; readonly count?: number; }
            class Box { count?: number; }
            function main(): number {
                const absent: Shape = {};
                const present: Shape = {point: {x: 4}, count: 3};
                const box = new Box();
                if (typeof absent.point !== 'undefined' || box.count !== undefined) return 1;
                return ((absent.count ?? 8) + present.point!.x + present.count!) as number;
            }
            const result = main();
            if (result !== 15) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task OptionalChainsSkipKeysAndDefinedScalarsUnbox()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Counter { count: number = 0; }
            function key(counter: Counter): number { counter.count++; return 0; }
            function check(values: number[] | undefined, counter: Counter): number {
                return values?.[key(counter)] ?? 8;
            }
            function require(value: number | undefined): number { return value!; }
            function main(): number {
                const counter = new Counter();
                const first = check(undefined, counter);
                const second = check([4], counter);
                return (first + second + require(3) + counter.count) as number;
            }
            const result = main();
            if (result !== 16) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task AlternativeCompoundOutcomesDoNotPretendBothValuesArePresent()
    {
        var result = await Toolchain.CompileAsync("""
            function read(a: string | undefined, b: string | undefined): number { if (a !== undefined || b !== undefined) return a.length + b.length; return 0; }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("undefined", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task StrictUndefinedGuardsNarrowAndLooseEqualityTestsBothAbsentValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function value(input: number | undefined): number {
                const defined = input !== undefined;
                return defined ? input : 6;
            }
            function nullish(input: number | null | undefined): boolean { return input == null; }
            console.log(nullish(undefined), nullish(null), nullish(1), undefined == null, undefined != null);
            console.log(value(undefined) + value(7));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true false true false\n13\n", run.StandardOutput);
    }

    [Fact]
    public async Task UndefinedRemainsDistinctFromNullAndOptionalAccessReturnsUndefined()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Expr { readonly value: number; }
            function given(input: Expr | number | undefined, fallback: number): number {
                return typeof input === "object" ? input.value : fallback;
            }
            function read(input?: Expr): number { return input?.value ?? 7; }
            function absent(): Expr | undefined { return undefined; }
            const expression: Expr = { value: 9 };
            const missing = absent();
            console.log(typeof undefined, typeof null, missing !== undefined, undefined === null, typeof missing?.value);
            console.log(given(undefined, 5) + given(expression, 0) + read() + read(expression));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("undefined object false false undefined\n30\n", run.StandardOutput);
    }
}
