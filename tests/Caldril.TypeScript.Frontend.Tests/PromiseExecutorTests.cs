namespace Caldril.TypeScript.Frontend.Tests;

public sealed class PromiseExecutorTests
{
    [Fact]
    public async Task ExecutorRunsInlineAndTheFirstCallWins()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            async function later(): Promise<void> { console.log("later"); }
            void later();
            const p = new Promise<number>((resolve, reject) => {
                console.log("executor");
                resolve(7);
                reject(new Error("late"));
                resolve(9);
                throw new Error("later still");
            });
            console.log(await p);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("later\nexecutor\n7\n", run.StandardOutput);
    }

    [Fact]
    public async Task RejectAndExecutorThrowKeepOriginalObject()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Reason { value = 8; }
            const reason = new Reason();
            const a = new Promise<number>((resolve, reject) => { reject(reason); resolve(0); });
            const b = new Promise<number>(() => { throw reason; });
            try { await a; } catch (e) { console.log(e === reason); }
            try { await b; } catch (e) { console.log(e === reason); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\ntrue\n", run.StandardOutput);
    }

    [Fact]
    public async Task EscapedResolverAdoptsAndWakesInRegistrationOrder()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            let finish: (value: number | Promise<number>) => void = value => {};
            const p = new Promise<number>(resolve => { finish = resolve; });
            void p.then(n => console.log("first", n));
            async function observe(): Promise<void> { console.log("second", await p); }
            void observe();
            async function settle(): Promise<void> {
                void p.then(n => console.log("third", n));
                finish(Promise.resolve(6));
                finish(9);
            }
            void settle();
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("first 6\nsecond 6\nthird 6\n", run.StandardOutput);
    }

    // The rejection keeps a linked class's identity.
    [Fact]
    public async Task RejectKeepsAnImportedClassObject()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Reasons", [], ("reason.ts", "export class Reason { n = 3; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Reason } from "Reasons/reason.ts";
            const reason = new Reason();
            const failed = new Promise<number>((resolve, reject) => reject(reason));
            try { await failed; } catch (e) { console.log(e === reason); }
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n", run.StandardOutput);
    }

    [Fact]
    public async Task SelfResolutionRejectsWithTypeError()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let finish: (value: number | Promise<number>) => void = value => {};
            const p = new Promise<number>(resolve => { finish = resolve; });
            finish(p);
            try { await p; } catch (e) { console.log(e instanceof TypeError); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n", run.StandardOutput);
    }

    [Fact]
    public async Task UnclaimedTaskPermitsEntryToFinish()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            void new Promise<number>(() => {}).then(n => console.log(n));
            console.log("finished");
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("finished\n", run.StandardOutput);
    }

    [Fact]
    public async Task AwaitingUnclaimedTaskDeadlocksAtQuiescence()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            console.log("waiting");
            await new Promise<number>(() => {});
            console.log("resumed");
            """, expectedTrap: "InvalidIntrinsic");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("waiting\n", run.StandardOutput);
        Assert.Contains("deadlock/no runnable fibers", run.StandardError);
    }

    [Fact]
    public async Task AdoptionForwardsTheOriginalFaultAfterClaim()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const reason = new Error("source");
            async function fail(): Promise<number> { throw reason; }
            const p = new Promise<number>((resolve, reject) => {
                resolve(fail());
                reject(new Error("too late"));
                throw new Error("also too late");
            });
            try { await p; } catch (e) { console.log(e === reason); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n", run.StandardOutput);
    }

    [Fact]
    public async Task VoidResolutionAndUnobservedRejection()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const done = new Promise<void>(resolve => resolve());
            await done;
            console.log("done");
            new Promise<number>((resolve, reject) => reject(new Error("lost")));
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("done\n", run.StandardOutput);
        Assert.Contains("lost", run.StandardError);
        Assert.Contains("was never joined", run.StandardError);
    }

    [Fact]
    public async Task NamedExecutorAndNullableValuesPreserveIdentity()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box { value = 42; }
            const box = new Box();
            function start(yes: (value: Box) => void): Promise<number> { yes(box); return Promise.resolve(13); }
            console.log((await new globalThis.Promise<Box>(start)) === box);
            const absent = new Promise<number | undefined>(yes => yes(undefined));
            console.log((await absent) === undefined);
            const source = Promise.resolve();
            await new Promise<void>(yes => yes(source));
            console.log("joined");
            const record = await new Promise<{ n: number }>(yes => yes({ n: 5 }));
            console.log(record.n);
            let fail: (reason: Error) => void = e => {};
            const failed = new Promise<number>((yes, no) => { fail = no; });
            const reason = new Error("escaped");
            fail(reason);
            try { await failed; } catch (e) { console.log(e === reason); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\ntrue\njoined\n5\ntrue\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("new Promise<number>(async resolve => { resolve(1); })")]
    [InlineData("new Promise<number>(exec)")]
    [InlineData("new Promise<number>(f)")]
    public async Task AnAsyncExecutorCanResolveThePromise(string construction)
    {
        var run = await Toolchain.RunLevel4Async($$"""
            async function exec(r: (v: number) => void) { r(1); }
            const f: (r: (v: number) => void) => void = async r => { r(1); };
            console.log(await {{construction}});
            """);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("(resolve, reject) => { reject(); }", "undefined")]
    [InlineData("(resolve, reject) => { reject('text'); }", "text")]
    [InlineData("(resolve, reject) => { reject({ value: 1 }); }", "{\"value\":1}")]
    [InlineData("(resolve, reject) => { const alias = reject; alias('bad'); }", "bad")]
    [InlineData("(resolve, reject) => { const alias: (x: object) => void = reject; alias({}); }", "{}")]
    [InlineData("exec", "{}")]
    public async Task ARejectionKeepsItsReason(string executor, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            function exec(r: (v: number) => void, j: (x: object) => void) { j({}); }
            try { await new Promise<number>({{executor}}); }
            catch (e) { console.log(typeof e === "object" ? JSON.stringify(e) : e); }
            """);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // An executor may annotate its reject parameter with the class it rejects with.
    [Fact]
    public async Task AnExecutorNamesTheClassItRejectsWith()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts",
            "export class Reason { constructor(public text: string) {} } export class Failure extends Error {}"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Reason, Failure } from "Lib/lib";
            class Closer extends Reason {}
            class Own { constructor(public n: number) {} }
            const closer = new Closer("c");
            type Resolve = (value: number) => void;
            const show = (e: unknown) => { console.log(e === closer, e instanceof Failure, e instanceof Own); return 0; };
            await new Promise<number>((resolve: Resolve, reject: (e: Reason) => void) => { reject(closer); }).catch(show);
            await new Promise<number>((resolve: Resolve, reject: (e: Failure) => void) => { reject(new Failure("f")); }).catch(show);
            await new Promise<number>((resolve: Resolve, reject: (e: Own) => void) => { reject(new Own(1)); }).catch(show);
            await new Promise<number>((resolve: Resolve, reject: (e: Closer) => void) => { reject(closer); }).catch(show);
            console.log(await new Promise<number>((resolve: Resolve, reject: (e: Reason) => void) => { resolve(4); }));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true false false\nfalse true false\nfalse false true\ntrue false false\n4\n", run.StandardOutput);
    }
}
