

namespace Caldril.Compiler.Tests.Vm;

// Type-parameter fields and captures hold a whole cell over two slots
//. Each program is compiled and run on the pinned VM, and its
// printed lines are the observable contract.
public sealed class GenericSlotTests
{
    // spec: VM-GEN-008(4)
    [Fact]
    public async Task TypeParameterFieldsKeepTheirNeighboursSlots()
    {
        var run = await VmProgram.RunAsync("generic/generic-fields");

        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(
            Lines("7", "-9", "100", "right", "left", "201", "42", "100"),
            run.StandardOutput);
    }

    // spec: VM-GEN-008(4)
    [Fact]
    public async Task TypeParameterCapturesKeepTheCapturesAfterThem()
    {
        var run = await VmProgram.RunAsync("generic/generic-captures");

        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(
            Lines("3", "number", "-5", "4", "text", "kept"),
            run.StandardOutput);
    }

    // The console writes the host's line ending.
    private static string Lines(params string[] lines) =>
        string.Concat(lines.Select(static line => line + "\n"));
}
