namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class RestValueRegressionTests
{
    [Fact]
    public async Task InferredAndExplicitFunctionValuesCollectRestAndSpreadArguments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function sum(label: string, ...values: number[]): number {
              let result = label.length as number;
              for (const value of values) result += value;
              return result;
            }
            function invoke(fn: (label: string, ...values: number[]) => number): number {
              return fn("ab", 1, ...[2, 3]);
            }
            function main(): number {
              const inferred = sum;
              const explicit: (label: string, ...values: number[]) => number = sum;
              const arrow = (...values: number[]): number => values.length as number;
              if (inferred("a") !== 1 || inferred("a", 2, 3) !== 6) return 1;
              if (explicit("", ...[4, 5]) !== 9 || invoke(explicit) !== 8) return 2;
              if (arrow() !== 0 || arrow(1, ...[2, 3], 4) !== 4) return 3;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task SpreadArgumentsSnapshotElementsBeforeLaterOperandsMutateTheirSource()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function mutate(values: number[]): number {
              values[0] = 9;
              return 3;
            }
            function digits(...values: number[]): number {
              let result: number = 0;
              for (const value of values) result = result * 10 + value;
              return result;
            }
            function main(): number {
              const fn = digits;
              const first: number[] = [1, 2];
              if (fn(...first, mutate(first), ...first) !== 12392) return 1;
              const second: number[] = [4, 5];
              const array = [...second, mutate(second), ...second];
              return fn(...array) === 45395 ? 0 : 2;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task NamedRestCallsEvaluateOmittedLeadingDefaultsInParameterOrder()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const log: number[] = [0];
            function mark(value: number): number {
              log[0] = log[0] * 10 + value;
              return value;
            }
            function capture(first: number = mark(1), second: number = mark(2), ...rest: number[]): number {
              return first * 100 + second * 10 + rest.length;
            }
            function main(): number {
              if (capture() !== 120 || log[0] !== 12) return 1;
              log[0] = 0;
              if (capture(mark(3)) !== 320 || log[0] !== 32) return 2;
              log[0] = 0;
              if (capture(mark(4), mark(5), mark(6)) !== 451 || log[0] !== 456) return 3;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task FunctionValuesRejectArgumentsOutsideTheirRestShape()
    {
        var result = await Toolchain.CompileAsync("""
            const sum = (...ns: number[]): number => ns.length; const alias = sum; console.log(alias("x"));
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }
}
