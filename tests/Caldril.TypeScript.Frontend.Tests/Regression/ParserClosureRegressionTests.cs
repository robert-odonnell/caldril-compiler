namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ParserClosureRegressionTests
{
    [Fact]
    public async Task ALineThatStartsWithAParenthesisAfterAnArrowFunctionIsItsOwnStatement()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function g(x: number): number { return x + 40; }
            function main(): number {
                let n = 0;
                let m = 0;
                const f = (): void => { n = 100; }
                (g)(1)
                m = g(1);
                return (n + m) as number;
            }
            const result = main();
            if (result !== 41) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ALineThatStartsWithAParenthesisAfterACastIsItsOwnStatement()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function g(x: number): number { return x + 40; }
            function main(): number {
                const n = 1;
                let m = 0;
                const k = n as number
                (g)(1)
                m = g(k);
                return m as number;
            }
            const result = main();
            if (result !== 41) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task GenericConstructionStillCompiles()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box<T> { v: T; constructor(v: T) { this.v = v; } }
            function main(): number {
                const b = new Box<number>(7);
                return b.v as number;
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task AnArrowFunctionInParenthesesIsStillCalled()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
                const k = ((): number => { return 7; })();
                return k as number;
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
