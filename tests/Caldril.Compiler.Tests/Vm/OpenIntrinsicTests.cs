

namespace Caldril.Compiler.Tests.Vm;

// An intrinsic's safety is its own, so an ordinary module calls any public one, from any body.
public sealed class OpenIntrinsicTests
{
    // spec: INTRINSIC-002(6), INTRINSIC-008(1), CMP-TOKEN-003(5)
    [Fact]
    public async Task AnOrdinaryModuleCreatesALinkedProviderFromAnIssuedCollection()
    {
        var run = await VmProgram.RunAsync("open-intrinsic/open-provider");
        Assert.True(run.ExitCode == 42, $"exit {run.ExitCode}: {run.StandardError}");
    }

    // spec: INTRINSIC-008(1), INTRINSIC-008(2), INTRINSIC-008(3), OPCODE-008(2)
    [Theory]
    [InlineData("forged-create")]
    [InlineData("forged-not-found")]
    // A copy of an issued collection's text is an ordinary array.
    [InlineData("copied-collection")]
    public async Task AnArrayTheVmDidNotIssueNamesNoProvider(string program)
    {
        var run = await VmProgram.RunAsync("open-intrinsic/" + program);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("expected a VM-issued provider collection", run.StandardError, StringComparison.Ordinal);
    }
}
