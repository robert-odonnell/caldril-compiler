namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class AwaitValueRegressionTests
{
    [Theory]
    [InlineData("4", "4\n")]
    [InlineData("console.log(4)", "4\nundefined\n")]
    public async Task AwaitAcceptsAnOrdinaryValue(string value, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync($"async function work() {{ console.log(await {value}); }} await work();");
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
