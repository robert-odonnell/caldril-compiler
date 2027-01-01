namespace Caldril.TypeScript.Frontend.Tests;

// 03-profile.md sections 2, 5 and 10: what finally, using and iterator close do when the error
// leaving them is not a TypeScript error. FaultLibrary's fail() throws an error
// code of the VM that no TypeScript class describes.
public sealed class ForeignFaultCleanupTests
{
    private const string Import = """
        import { fail } from "Faults/faults.ts";
        class Resource {
            constructor(public name: string) {}
            [Symbol.dispose](): void { console.log("dispose", this.name); }
        }

        """;

    // The cleanups run innermost first, no catch sees the error, and it leaves unchanged.
    // spec: VM-TRAP-014(2), CMP-IR-027(4)
    [Theory]
    [InlineData("nested", """
        try {
            using a = new Resource("a"), b = new Resource("b");
            try { fail(); }
            catch { console.log("wrong catch"); }
            finally { console.log("inner"); }
            console.log("wrong body");
        } catch (e) { console.log("wrong catch"); }
        finally {
            try { throw new Error("own"); } catch { console.log("outer"); }
        }
        """, "inner\ndispose b\ndispose a\nouter\n")]
    [InlineData("loop", """
        for (let i = 0; i < 2; i++) { try { if (i === 1) fail(); continue; } finally { console.log(i); } }
        """, "0\n1\n")]
    public async Task FinallyAndUsingRunAndTheErrorPassesOn(string name, string body, string expected)
    {
        var run = await Program($"function body(): void {{\n{body}\n}}\nbody();\n", FaultLibrary.Trap, "ForeignCleanup_" + name);
        Assert.Equal(expected, run.StandardOutput);
        Assert.Equal("fail", FaultLibrary.RaiseSite(run));
    }

    // An error of the cleanup replaces the one in flight. There is no object to suppress, so a
    // disposal's error arrives as itself.
    [Fact]
    public async Task AnErrorOfTheCleanupReplacesTheFault()
    {
        var run = await Program("""
            class Bad { [Symbol.dispose](): void { throw new Error("disposal"); } }
            function caught(body: () => void): void {
                try { body(); console.log("none"); } catch (e) { console.log(e instanceof Error ? e.name + " " + e.message : "?"); }
            }
            caught(() => { try { fail(); } finally { throw new Error("cleanup"); } });
            caught(() => { using a = new Resource("a"), b = new Bad(); fail(); });
            """, null);
        Assert.Equal(("", "Error cleanup\ndispose a\nError disposal\n"), (run.StandardError, run.StandardOutput));
    }

    // Section 10. The fault closes the iterator of the loop it leaves, runs a generator's own
    // cleanup, and completes that generator. An async function keeps each fault in its promise,
    // so that the program goes on.
    [Fact]
    public async Task IteratorsCloseAndGeneratorsComplete()
    {
        var run = await Program("""
            async function attempt(body: () => void): Promise<void> { body(); console.log("wrong attempt"); }
            function* numbers(): Generator<number, void, void> {
                try { yield 1; yield 2; } finally { console.log("closed"); }
            }
            function* faulty(): Generator<number, void, void> {
                using a = new Resource("a");
                try { yield 1; fail(); yield 2; } finally { console.log("cleanup"); }
            }
            const loop = attempt(() => { for (const n of numbers()) { console.log(n); fail(); } });
            const it = faulty();
            function step(): void { console.log(it.next().done); }
            step();
            const second = attempt(step);
            step();
            await Promise.all([loop, second]);
            """, FaultLibrary.Trap);
        Assert.Equal("1\nclosed\nfalse\ncleanup\ndispose a\ntrue\n", run.StandardOutput);
    }

    // Section 10. yield* in an async generator awaits each value of a synchronous cursor. A
    // rejection with a foreign fault closes that cursor too.
    [Fact]
    public async Task ADelegatedSynchronousCursorCloses()
    {
        var run = await Program("""
            async function bad(): Promise<number> { return fail(); }
            function* tasks(): Generator<Promise<number>, void, void> {
                try { yield bad(); } finally { console.log("closed"); }
            }
            async function* all(): AsyncGenerator<number, void, void> { yield* tasks(); }
            await all().next();
            """, FaultLibrary.Trap);
        Assert.Equal("closed\n", run.StandardOutput);
    }

    // Sections 5 and 6. An await inside the cleanup finishes before the fault goes on, and
    // finally on a task runs its callback. The report keeps the fault's raise site.
    [Fact]
    public async Task AsyncCleanupFinishesBeforeTheFaultGoesOn()
    {
        var run = await Program("""
            class Later {
                async [Symbol.asyncDispose](): Promise<void> { await tick(); console.log("disposed"); }
            }
            async function tick(): Promise<void> { console.log("tick"); }
            async function body(): Promise<number> {
                await using a = new Later();
                try { return fail(); } finally { await tick(); console.log("finally"); }
            }
            await body().finally(() => { console.log("reaction"); });
            """, FaultLibrary.Trap);
        Assert.Equal("tick\nfinally\ntick\ndisposed\nreaction\n", run.StandardOutput);
        Assert.Equal("fail", FaultLibrary.RaiseSite(run));
    }

    // TypeScript cannot cancel an isolate: the kept program CancelsAnIsolate spawns the one that runs the
    // library, and cancels it once the library's function waits.
    // spec: VM-TRAP-010(1), VM-ISO-007(3)
    [Fact]
    public async Task IsolateCancellationRunsCleanup()
    {
        var cases = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Cases", [], ("cases.ts", """
            class Resource { [Symbol.dispose](): void { console.log("dispose"); } }
            export function work(wait: () => void): void {
                try { using a = new Resource(); wait(); console.log("wrong body"); }
                catch { console.log("wrong catch"); }
                finally { console.log("finally"); }
            }
            """));
        var run = await LibraryObjects.RunCallerAsync("CancelsAnIsolate", cases);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("dispose\nfinally\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // spec: VM-TRAP-002
    [Fact]
    public async Task AHardTrapRunsNoCleanup()
    {
        var run = await Program("""
            const values = [1];
            let i = 3;
            try { using a = new Resource("a"); values[i] = 2; fail(); } catch { console.log("wrong catch"); } finally { console.log("wrong finally"); }
            """, "InvalidArray");
        Assert.Empty(run.StandardOutput);
    }

    // Runs a TypeScript program, which ends with the trap, if one is named.
    private static async Task<ToolRun> Program(string source, string? trap, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()], [("app.ts", Import + source)], name, trap);
        return run with { StandardOutput = run.StandardOutput.Replace("\r\n", "\n") };
    }
}
