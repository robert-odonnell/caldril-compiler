namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ArrayMutationRegressionTests
{
    [Fact]
    public async Task PopMutatesTheOriginalArray()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const a = [1, 2]; const b = a; console.log(b.pop(), a.join(","));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2 1", run.StandardOutput.TrimEnd());
    }
}
