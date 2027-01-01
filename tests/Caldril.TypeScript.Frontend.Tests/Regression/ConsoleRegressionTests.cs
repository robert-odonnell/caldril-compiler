namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ConsoleRegressionTests
{
    // TS-LIBRARY-011(34)
    [Fact]
    public async Task ConsoleWritesScriptMapInNativeMapFieldThroughUnknown()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            /** @library a */
            export type M = ReadonlyMap<string, number>;
            const m: M = new Map<string, number>([["x", 1]]);
            const o = { m };
            console.log(o as unknown);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("""{ m: Map(1) { "x" => 1 } }""", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task ConsoleLogWritesOneTextLineAndEvaluatesItOnce()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let count = 0; function next(): string { ++count; return "line"; }
            console.log(next()); console.log(count);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("line\n1", run.StandardOutput.TrimEnd());
    }
}
