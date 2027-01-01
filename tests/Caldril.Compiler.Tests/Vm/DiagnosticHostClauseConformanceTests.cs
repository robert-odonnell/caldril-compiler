using Caldril.Compiler.Tests.Driver;
using System.Diagnostics;

namespace Caldril.Compiler.Tests.Vm;

public sealed partial class DebugToolDebuggerTests
{
    // spec: VM-DIAG-009(1)
    [Theory]
    [InlineData("caldril-run.exe")]
    [InlineData("caldril-trace.exe")]
    [InlineData("caldril-debug.exe")]
    public async Task EveryHostUsesTheSameModuleGraphAndExplicitRootAuthority(string tool)
    {
        using var directory = new TemporaryDirectory();
        var (module, _) = await PublishAsync(directory, "host-authority", "fn main() -> i32 { @print_i32(42); return 7; }");
        var allowed = await RunDiagnosticHostAsync(tool, module, "console:write");
        Assert.True(allowed.ExitCode == 7, allowed.StandardOutput + allowed.StandardError);
        Assert.Contains("42", allowed.StandardOutput, StringComparison.Ordinal);
        var denied = await RunDiagnosticHostAsync(tool, module, "console:read");
        Assert.NotEqual(7, denied.ExitCode);
        Assert.Contains("GrantMissing", denied.StandardOutput + denied.StandardError, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-011(4)
    [Fact]
    public async Task SourceLocalNamesDisappearWhenTheSidecarIsAbsent()
    {
        using var directory = new TemporaryDirectory();
        var (module, _) = await PublishAsync(directory, "name-sidecar", Program);
        File.Delete(Path.ChangeExtension(module, ".rdbg"));
        var session = await RunPromptAsync(module, "break name-sidecar.rill:10\nrun\ninfo locals\nquit");
        Assert.DoesNotContain("mut total:", session.StandardOutput, StringComparison.Ordinal);
        Assert.DoesNotContain("mut index:", session.StandardOutput, StringComparison.Ordinal);
        Assert.Contains("breakpoint", session.StandardOutput, StringComparison.Ordinal);
    }

    // spec: VM-DIAG-011(5)
    [Fact]
    public Task StampedGenericSlotsHaveNoExactModuleTypeButOrdinarySlotsDo() =>
        HostAbiConformanceTests.RunScenarioAsync("slot-types");

    private static async Task<VmProgram.ToolRun> RunDiagnosticHostAsync(string tool, string module, string grant)
    {
        var start = new ProcessStartInfo(VmProgram.LocateVmTool(tool))
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true
        };
        start.ArgumentList.Add(module);
        start.ArgumentList.Add("--allow");
        start.ArgumentList.Add(grant);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start diagnostic host.");
        using var timeout = HangBackstop.Start();
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            if (tool == "caldril-debug.exe") await process.StandardInput.WriteLineAsync("run");
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            return new VmProgram.ToolRun(process.ExitCode, await output, await error);
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }
}
