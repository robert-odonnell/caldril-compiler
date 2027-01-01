using System.Runtime.CompilerServices;

namespace Caldril.TypeScript.Frontend.Tests;

// Async programs that start more tasks than a 16-bit count could name
// (engineering/typescript-evolution/phase-3/24-async-scaling.html). A scheduling pass reads only
// the fibers that wait on a polled source (VM-FIBER-012).
// Expected output follows Caldril's TypeScript profile.
public sealed class AsyncScalingTests
{
    private static async Task<string> RunAsync(string source, [CallerMemberName] string test = "")
    {
        // These programs must complete more than 65,534 tasks. Their finite
        // task counts and results are the assertion, independent of elapsed time.
        var run = await Toolchain.CompileAndRunAsync(source, test, TestContext.Current.CancellationToken);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // 100,000 tasks, each awaited before the next starts.
    // spec: VM-FIBER-012(1)
    [Fact]
    public async Task SequentialAwaitsRunFarPastASixteenBitCount()
    {
        var output = await RunAsync("""
            async function id(i: number): Promise<number> { return i; }
            let total = 0;
            for (let i = 0; i < 100000; i++) { total += await id(i); }
            console.log(total);
            """);
        Assert.Equal("4999950000\n", output);
    }

    // 70 batches of 1,000 tasks, each batch started before any is awaited, so
    // a thousand fibers are live at once while earlier ones have finished.
    // spec: VM-FIBER-012(1), VM-FIBER-012(3)
    [Fact]
    public async Task BatchesOfStartedTasksRunFarPastASixteenBitCount()
    {
        var output = await RunAsync("""
            async function square(i: number): Promise<number> { return i * i % 7; }
            let total = 0;
            for (let batch = 0; batch < 70; batch++) {
              const tasks: Promise<number>[] = [];
              for (let i = 0; i < 1000; i++) { tasks.push(square(batch * 1000 + i)); }
              for (const t of tasks) { total += await t; }
            }
            console.log(total);
            """);
        Assert.Equal("140000\n", output);
    }

    // Tasks that build objects whose results the caller keeps, across the
    // collections that reclaim the results it drops.
    // spec: VM-GC-005(1)
    [Fact]
    public async Task ResultsKeptFromFinishedTasksStayIntact()
    {
        var output = await RunAsync("""
            class Box { n: number; constructor(n: number) { this.n = n; } }
            async function make(n: number): Promise<Box> { return new Box(n); }
            const kept: Box[] = [];
            let total = 0;
            for (let i = 0; i < 70000; i++) {
              const b = await make(i);
              if (i % 10000 === 0) { kept.push(b); }
              total += b.n % 3;
            }
            for (const b of kept) { console.log("box " + b.n); }
            console.log(total);
            """);
        Assert.Equal("box 0\nbox 10000\nbox 20000\nbox 30000\nbox 40000\nbox 50000\nbox 60000\n69999\n", output);
    }
}
