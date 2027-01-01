

namespace Caldril.Compiler.Tests.Vm;

public sealed class FiberTests
{
    // spec: VM-FIBER-005(3)
    [Theory]
    [InlineData("await-concrete")]
    [InlineData("await-protocol")]
    public async Task ConcreteAndProtocolAwaitJoinBeforeReading(string program)
    {
        var run = await VmProgram.RunAsync("fiber/" + program);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // spec: VM-FIBER-006(6), VM-FIBER-001(2)
    [Fact]
    public async Task AnAsyncCallRunsItsBodyToItsFirstStopAndASpawnOnlyQueues()
    {
        var run = await VmProgram.RunAsync("fiber/async-first-stop");
        Assert.True(run.ExitCode == 0, run.StandardError);
        // The spawned fiber was queued before inner first yielded.
        Assert.Equal("123456789", run.StandardOutput);
    }

    // spec: VM-FIBER-001(2), VM-FIBER-005(6)
    [Fact]
    public async Task ACompletedJoinAndATurnGoBeforeTheNextSpawnedFiber()
    {
        var run = await VmProgram.RunAsync("fiber/jobs-before-tasks");
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1234567", run.StandardOutput);
    }

    // spec: VM-FIBER-009(1)
    [Fact]
    public async Task ATimerFiberNeedsTheClockGrantAtTheCall()
    {
        var run = await VmProgram.RunAsync("fiber/timer-grant", "--allow", "console");
        Assert.Contains("GrantMissing", run.StandardError, StringComparison.Ordinal);
        Assert.Empty(run.StandardOutput);
    }

    // spec: VM-FIBER-005(4), VM-FIBER-011(1)
    [Fact]
    public async Task AThrowBeforeTheFirstStopFaultsTheTaskAndNotTheCaller()
    {
        var run = await VmProgram.RunAsync("fiber/early-throw");
        Assert.NotEqual(0, run.ExitCode);
        Assert.NotEqual(7, run.ExitCode);
        Assert.Equal("body returned", run.StandardOutput);
        Assert.StartsWith("trap AssertFail: ", run.StandardError, StringComparison.Ordinal);
        Assert.Contains("\nfiber 1 faulted and was never joined", run.StandardError, StringComparison.Ordinal);
    }
}
