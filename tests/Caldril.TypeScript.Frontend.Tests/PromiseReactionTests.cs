namespace Caldril.TypeScript.Frontend.Tests;

// A reaction is a new task and observes only its source.
public sealed class PromiseReactionTests
{
    [Fact]
    public async Task RegistrationsFromTwoFibersPreserveOrder()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            async function gateTask(): Promise<number> { await Promise.resolve(); return 3; }
            const gate = gateTask();
            const sources: Promise<number>[] = [];
            async function later(): Promise<void> {
                await gate;
                void sources[0].then(n => console.log("second", n));
            }
            void later();
            async function pending(): Promise<number> { return await gate; }
            const source = pending();
            sources.push(source);
            void source.then(n => console.log("first", n));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("first 3\nsecond 3\n", run.StandardOutput);
    }

    [Fact]
    public async Task EarlierReactionPrecedesAwaitOnPendingSource()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            async function pending(): Promise<number> {
                await Promise.resolve();
                return 3;
            }
            const task = pending();
            void task.then(n => console.log("reaction", n));
            console.log("await", await task);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("reaction 3\nawait 3\n", run.StandardOutput);
    }

    [Fact]
    public async Task SettledSourceSchedulesInOrderAndAdoptsCallbackTask()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const source = Promise.resolve(3);
            await source;
            const result = source.then(async n => { console.log("first"); return n + 2; });
            void source.then(n => console.log(n));
            console.log("registered");
            console.log(await result.finally(() => Promise.resolve(99)));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("registered\nfirst\n3\n5\n", run.StandardOutput);
    }

    [Fact]
    public async Task RecoveryAndCleanupPreserveOrReplaceOriginalObject()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Reason { n = 10; }
            const original = new Reason();
            const replacement = new Error("replacement");
            async function fail(): Promise<number> { throw original; }
            const source = fail();
            console.log(await source.then<number, number>(null, e => e === original ? 1 : 0));
            const forwarded = source.finally(() => console.log("cleanup"));
            console.log(await forwarded.catch(e => e === original ? 2 : 0));
            const changed = source.finally(async () => { throw replacement; });
            console.log(await changed.catch(e => e === replacement ? 3 : 0));
            const thrown = Promise.resolve(0).then((n): number => { throw original; }, () => 99);
            console.log(await thrown.catch(e => e === original ? 4 : 0));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1\ncleanup\n2\n3\n4\n", run.StandardOutput);
    }

    [Fact]
    public async Task SelfResolutionRejectsWithTypeError()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const tasks: Promise<number>[] = [];
            tasks.push(Promise.resolve(2).then(() => tasks[0]));
            console.log(await tasks[0].catch(e => e instanceof TypeError ? 42 : 0));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("42\n", run.StandardOutput);
    }

    [Fact]
    public async Task AbsentHandlersForwardAndThrowingCleanupOverridesFulfillment()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function maybe(handler?: (n: number) => number) {
                return Promise.resolve(3).then(handler);
            }
            console.log(await maybe(n => n + 2));
            const task = maybe().then(undefined, null).catch().finally(null);
            console.log(await task);
            const reason = new Error("cleanup");
            const failed = task.finally(() => { throw reason; });
            console.log(await failed.catch(e => e === reason ? 17 : 0));
            async function never(): Promise<never> { throw reason; }
            console.log(await never().catch<number>(() => 21));
            console.log(await Promise.resolve().then<string>(unit => typeof unit));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("5\n3\n17\n21\nundefined\n", run.StandardOutput);
    }

    // VM-FIBER-011(1): observing the source transfers the failure to the returned task.
    [Fact]
    public async Task IgnoredReactionReportsItsOwnUnobservedFault()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            async function fail(): Promise<number> { throw new Error("lost"); }
            void fail().then();
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("Caldril.TypeScript.Runtime.Error: lost", run.StandardError);
        Assert.Contains("fiber 2 faulted and was never joined", run.StandardError);
        Assert.DoesNotContain("more unjoined", run.StandardError);
    }

    [Fact]
    public async Task AForwardedValueMustMatchTheClaimedReactionType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value,
            "const x = await Promise.resolve(1).then<string>(); console.log(x);", expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.StandardOutput);
        Assert.Contains("trap TypeMismatch: main.ts:1:17: expected String", run.StandardError);
    }
}
