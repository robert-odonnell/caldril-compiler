using static Caldril.Compiler.Tests.Vm.VmProgram;

namespace Caldril.Compiler.Tests.Vm;

public sealed class ToolOutputTests
{
    // spec: CMP-CONFORM-003(2), VM-DIAG-009(2), VM-DIAG-009(3), VM-DIAG-009(5)
    [Fact]
    public async Task TheThreeToolsReportOneProgramOfControlFlowAndDirectCalls()
    {
        // main adds 1 to 5 through a call to add, in a loop, and returns 15.
        using var directory = new TemporaryDirectory();
        var module = Publish("caldril-trace/control", directory.Path);

        var disassembleTool = await RunToolAsync(LocateVmTool("caldril-disassemble.exe"), module);
        Assert.Equal(0, disassembleTool.ExitCode);
        Assert.Empty(disassembleTool.StandardError);
        Assert.Contains("I32_ADD", disassembleTool.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("CALL_WINDOW f0", disassembleTool.StandardOutput, StringComparison.Ordinal);

        var runTool = await RunToolAsync(LocateVmTool("caldril-run.exe"), module);
        Assert.Equal(15, runTool.ExitCode);
        Assert.Empty(runTool.StandardOutput);
        Assert.Empty(runTool.StandardError);

        var trace = await RunToolAsync(LocateVmTool("caldril-trace.exe"), module);
        Assert.Equal(15, trace.ExitCode);
        Assert.Empty(trace.StandardOutput);
        Assert.Contains("control!add", trace.StandardError, StringComparison.Ordinal);
        Assert.Contains("exit 15", trace.StandardError, StringComparison.Ordinal);
    }
}
