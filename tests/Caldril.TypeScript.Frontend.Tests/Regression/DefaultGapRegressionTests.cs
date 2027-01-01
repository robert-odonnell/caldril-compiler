namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class DefaultGapRegressionTests
{
    [Fact]
    public async Task EarlierParametersAndChainedDefaultsUseSavedValuesInDeclarationScope()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function tick(value: number): number { console.log(value); return value; }
            function mutate(values: number[]): number { values[0] = 9; return 2; }
            function observed(first: number, second: number, third: number = first): number { return first * 100 + second * 10 + third; }
            function value(first: number, second: number = tick(first + 1), third: number = second + first, ...rest: number[]): number {
              return first * 100 + second * 10 + third + rest.length;
            }
            function main(): number {
              const first: number = 99;
              const second: number = 88;
              if (value(tick(2)) !== 235) return 1;
              if (value(tick(4), tick(5)) !== 459) return 2;
              if (value(tick(6), tick(7), tick(8), tick(9)) !== 679) return 3;
              const source: number[] = [1];
              if (observed(source[0], mutate(source)) !== 121 || source[0] !== 9) return 5;
              return first === 99 && second === 88 ? 0 : 4;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2\n3\n4\n5\n6\n7\n8\n9", run.StandardOutput.Replace("\r", "").Trim());
    }

    [Fact]
    public async Task EarlierParameterClosuresAndNestedDefaultCallsKeepTheirOwnValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function copy(value: number, result: number = value + 1): number { return result; }
            function compute(value: number, next: number = copy(value), result: number = copy(next)): number { return result; }
            function invoke(value: number, fn: () => number = (): number => value): number { return fn(); }
            function main(): number {
              const value: number = 99;
              if (compute(4) !== 6 || invoke(7) !== 7 || invoke(8) !== 8) return 1;
              return value === 99 ? 0 : 2;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task DefaultsRunOnlyWhenOmittedAfterExplicitArgumentsAndAllocateFreshArrays()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function tick(label: string): number { console.log(label); return 3; }
            function value(x: number, y: number = tick("default")): number { return x + y; }
            function fresh(xs: number[] = [1]): number { xs[0] += 1; return xs[0]; }
            function main(): number {
              if (value(tick("explicit")) !== 6) return 1;
              if (value(1, 2) !== 3) return 2;
              if (fresh() !== 2 || fresh() !== 2) return 3;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("explicit\ndefault", run.StandardOutput.Replace("\r", "").Trim());
    }

    [Fact]
    public async Task DefaultsRejectSelfAndLaterParameterDependencies()
    {
        var result = await Toolchain.CompileAsync("""
            function f(a: number = b, b: number = 1): number { return a; } console.log(f());
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains('b', StringComparison.OrdinalIgnoreCase));
    }
}
