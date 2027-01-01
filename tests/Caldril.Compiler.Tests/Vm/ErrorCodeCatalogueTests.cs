using Caldril.Compiler.Driver;

namespace Caldril.Compiler.Tests.Vm;

// The catalogue's three copies agree (Context item 1): Caldril may
// now name ServiceContractMismatch (28) and NativeFailed (29), which the VM
// always accepted in a handler, and may never name ProgramCode (31), which
// only reports a program-defined code. Caldril's own syntax for declaring codes
// is a separate language record (14, item 26).
public sealed class ErrorCodeCatalogueTests
{
    // spec: VM-TRAP-001(8)
    [Theory]
    [InlineData("ServiceContractMismatch")]
    [InlineData("NativeFailed")]
    public async Task RillThrowsAndCatchesEveryCatalogueCode(string code)
    {
        var run = await VmProgram.RunAsync("error-code/catalogue-" + code);
        Assert.True(run.ExitCode == 7, $"Exit {run.ExitCode}: {run.StandardError}");
    }
}
