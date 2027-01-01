using Caldril.Compiler.Tests.Driver;
using System.Diagnostics;

namespace Caldril.Compiler.Tests.Vm;

public sealed class RunnerTests
{
    // spec: VM-CONF-001
    [Fact]
    public async Task RunToolRejectsAnInvocationWithoutAModule()
    {
        using var process = Process.Start(new ProcessStartInfo(VmProgram.LocateVmTool("caldril-run.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Assert.NotNull(process);
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        try
        {
            using var timeout = HangBackstop.Start();
            await process.WaitForExitAsync(timeout.Token);
            Assert.NotEqual(0, process.ExitCode);
            Assert.Contains("usage", await output + await error, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }
}
