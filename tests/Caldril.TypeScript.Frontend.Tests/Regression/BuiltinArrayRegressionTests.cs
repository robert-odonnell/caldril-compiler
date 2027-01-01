namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class BuiltinArrayRegressionTests
{
    [Fact]
    public async Task ArrayNamedImportsAndParametersKeepTheirOwnMethods()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Factory { from(n: number): number { return 2 * n; } }
            function call(Array: Factory): number { return Array.from(4); }
            console.log(call(new Factory()));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("8", run.StandardOutput.TrimEnd());
    }
}
