namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ProfileRegressionTests
{
    [Fact]
    public async Task AClosureCannotUseALaterNullCheck()
    {
        var result = await Toolchain.CompileAsync("""
            function f(x: string | undefined): number {
              const read = () => x.length;
              return x === undefined ? 0 : read();
            }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("undefined", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALocalBindingShadowsANamespaceImport()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [
            ("app.ts", """
                import * as values from "./values.ts";
                function f(values: number): number { return values; }
                console.log(values.n, f(2));
                """),
            ("values.ts", "export const n = 1;")]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task AClassImportedAsMathKeepsItsOwnMethod()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [
            ("app.ts", """
                import { Own as Math } from "./custom.ts";
                console.log(Math.max(2));
                """),
            ("custom.ts", "export class Own { static max(value: number): number { return value + 200; } }")]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("202", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task AnOverlappingDiscriminantCannotProveAField()
    {
        var result = await Toolchain.CompileAsync("""
            type Choice = { kind: "a" | "b"; x: number } | { kind: "c" };
            function f(c: Choice): number { return c.kind !== "a" ? c.x : 0; }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Property 'x'", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANullableUnionCanBeNarrowedInTwoSteps()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Box { value: number; }
            function f(x: number | Box | null): number {
              if (x === null) return 0;
              return typeof x === "number" ? x : x.value;
            }
            console.log(f(null), f(6), f({ value: 8 }));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0 6 8", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task ConstructorsAndMethodsKeepEarlierParameterCapturesAndRestPlans()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function mark(value: number): number { console.log(value); return value; }
            class Box {
              value: number = mark(1);
              constructor(first: number = mark(2), read: () => number = (): number => first, ...rest: number[]) {
                this.value = read() + rest.length;
                console.log("body");
              }
              sum(first: number, second: number = first + 1, ...rest: number[]): number {
                return first + second + rest.length;
              }
            }
            function main(): number {
              const first: number = 99;
              const empty = new Box();
              if (empty.value !== 2 || empty.sum(3) !== 7) return 1;
              const partial = new Box(mark(4));
              if (partial.value !== 4) return 2;
              const values: number[] = [6, 7];
              const spread = new Box(mark(4), (): number => 5, ...values, mark(8));
              if (spread.value !== 8 || spread.sum(1, 2, ...values) !== 5) return 3;
              return first === 99 ? 0 : 4;
            }
            if (main() !== 0) throw new Error("unexpected result");
            """);
        Assert.True(run.ExitCode == 0, $"Exit {run.ExitCode}: {run.StandardError}");
        Assert.Equal("1\n2\nbody\n4\n1\nbody\n4\n8\n1\nbody", run.StandardOutput.Replace("\r", "").Trim());
    }
}
