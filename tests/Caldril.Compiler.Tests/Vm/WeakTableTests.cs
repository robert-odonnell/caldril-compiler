

namespace Caldril.Compiler.Tests.Vm;

public sealed class WeakTableTests
{
    // VM-VAL-003: a reference-typed intrinsic operand still needs an identity.
    [Theory]
    [InlineData("string-key")]
    [InlineData("i32-key")]
    public async Task WeakTableLookupRejectsNonIdentityReferences(string program)
    {
        var run = await VmProgram.RunAsync("weak-table/" + program);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("InvalidHandle: invalid weak table key", run.StandardError, StringComparison.Ordinal);
    }
}
