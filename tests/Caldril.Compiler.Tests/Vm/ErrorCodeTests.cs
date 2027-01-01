using Caldril.Bytecode;
using Caldril.Compiler.Driver;
using Caldril.Modules;

namespace Caldril.Compiler.Tests.Vm;

// Caldril's own error codes (VM-TRAP-014 to VM-TRAP-015): a
// module declares them, throws and catches them by identity, and carries an
// object payload on a code that names a payload class.
public sealed class ErrorCodeTests
{
    // spec: VM-TRAP-014(2)
    [Fact]
    public async Task NoCatalogueCatchCatchesADeclaredCode()
    {
        var run = await VmProgram.RunAsync("error-code/isolated");
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // spec: VM-TRAP-014(3)
    [Fact]
    public async Task AnUncaughtCodeReportsItsDisplayName()
    {
        var run = await VmProgram.RunAsync("error-code/uncaught");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains("uncaught.Gearbox.Stripped: the gear has no teeth", run.StandardError, StringComparison.Ordinal);
    }

    // spec: VM-TRAP-015(1)
    [Fact]
    public async Task ANullPayloadIsAHardTrapAtTheThrow()
    {
        var run = await VmProgram.RunAsync("error-code/null-payload");
        Assert.NotEqual(0, run.ExitCode);
        Assert.NotEqual(5, run.ExitCode);
        Assert.Contains("trap TypeMismatch", run.StandardError, StringComparison.Ordinal);
    }
}
