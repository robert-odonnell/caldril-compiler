using Caldril.Tools.IndexTool;

namespace Caldril.Compiler.Tests.Tools;

public sealed class IndexToolApplicationTests
{
    [Theory]
    [InlineData("--help", "Usage:")]
    [InlineData("--status", "TypeScript index     JSON Lines")]
    public void IndexToolReportsHelpAndStatus(string argument, string expected)
    {
        var output = new StringWriter();
        var error = new StringWriter();

        var exitCode = IndexToolApplication.Run([argument], output, error);

        Assert.Equal(0, exitCode);
        Assert.Contains(expected, output.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, error.ToString());
    }
}
