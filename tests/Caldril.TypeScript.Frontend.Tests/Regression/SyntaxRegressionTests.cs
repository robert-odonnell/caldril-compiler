namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class SyntaxRegressionTests
{
    [Fact]
    public async Task ConstBindsImmutablyAndLetBindsMutably()
    {
        var result = await Toolchain.CompileAsync("""
            const fixed = 1; let variable = fixed; variable = 2; console.log(variable); fixed = 2;
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("constant", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task StatementsEndAtALineBreakWithoutASemicolon()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const n = 2
            const m = n + 1
            console.log(m)
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task AGenericCallPreservesItsTypeArguments()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function first<A,B>(a: A, b: B): A { return a; }
            console.log(first<number,string>(7, "two"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("7", run.StandardOutput.TrimEnd());
    }
}
