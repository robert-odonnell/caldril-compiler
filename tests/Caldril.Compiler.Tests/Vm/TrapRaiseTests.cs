

namespace Caldril.Compiler.Tests.Vm;

// The trap-raise intrinsic in compiled programs. The VM's own table of cases is
// components/caldril-vm/tests/portable/trap_raise_tests.cpp, which also runs in WebAssembly.
public sealed class TrapRaiseTests
{
    // A Caldril catch naming the code catches a THROW of it, and the finally runs;
    // neither sees @trap_raise of the same code, which reports its pending
    // message.
    // spec: VM-TRAP-002(6), VM-TRAP-013(1), VM-TRAP-013(2)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TrapRaiseIsCaughtByNoRillCatchAndRunsNoFinally(bool hard)
    {
        var run = await VmProgram.RunAsync(hard ? "trap/raise-hard" : "trap/raise-throw");
        if (hard)
        {
            Assert.Equal(1, run.ExitCode);
            Assert.Equal("", run.StandardOutput);
            Assert.StartsWith("trap NullDeref: value was null", run.StandardError, StringComparison.Ordinal);
        }
        else
        {
            Assert.True(run.ExitCode == 0, $"Exit {run.ExitCode}: {run.StandardError}");
            Assert.Equal("111\n222\n", run.StandardOutput.Replace("\r\n", "\n"));
        }
    }

    // spec: VM-TRAP-013(3)
    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(-1)]
    public async Task TrapRaiseOfACodeOutsideTheCatalogueTrapsInvalidIntrinsic(int code)
    {
        var run = await VmProgram.RunAsync($"trap/raise-invalid{code}");
        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith("trap InvalidIntrinsic:", run.StandardError, StringComparison.Ordinal);
    }
}
