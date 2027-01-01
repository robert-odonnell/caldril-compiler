using System.Text.RegularExpressions;

namespace Caldril.TypeScript.Frontend.Tests;

// A faulted task nobody joins fails the run. Each program is also kept for the native/WASM comparison.
// Failure reports include the source of the fault and who observed it.
public sealed class AsyncFaultTests
{
    private const string Bad = """
        async function bad(): Promise<void> { throw new Error("lost"); }

        """;

    [Theory]
    [InlineData("void bad();", "bad<>body2,bad<>worker2", "fiber 1 faulted and was never joined\n")]
    // The module body is <>start. An uncaught top-level await reaches the main wrapper.
    [InlineData("try { throw new Error(\"local\"); } catch {} await bad();", "bad<>body3,<>start,main", "")]
    [InlineData("async function second(): Promise<void> { throw new Error(\"second\"); } void bad(); void second();", "bad<>body2,bad<>worker2", "fiber 1 faulted and was never joined\n(1 more unjoined fault)\n")]
    [InlineData("async function main(): Promise<void> { await bad(); } void main();",
        "bad<>body3,main~2<>body2,main~2<>worker2", "fiber 1 faulted and was never joined\n")]
    public async Task FaultReportFollowsDelivery(string use, string frames, string notes)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Bad + use);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        AssertReport(run, "Caldril.TypeScript.Runtime.Error: lost", frames, notes);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "other work\n")]
    public async Task AwaitDeliversTheOriginalObject(bool late, string beforeCatch)
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Lost extends Error { detail: number = 37; }
            const thrown = new Lost("lost");
            async function bad(): Promise<void> { throw thrown; }
            async function other(): Promise<void> { console.log("other work"); }
            const task = bad();
            """ + (late ? "await other();\n" : "") + """
            try { await task; } catch (e) {
              if (e instanceof Lost) console.log(e === thrown, e instanceof Error, e.detail, e.message);
            } finally { console.log("finally"); }
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("", run.StandardError);
        Assert.Equal(beforeCatch + "true true 37 lost\nfinally\n", run.StandardOutput);
    }

    [Fact]
    public async Task TwoWaitersReceiveTheSameFaultFromAPassedPromise()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const thrown = new Error("shared");
            async function pause(): Promise<void> {}
            async function bad(): Promise<number> { await pause(); throw thrown; }
            async function observe(p: Promise<number>, label: string): Promise<void> {
              try { await p; } catch (e) {
                if (e instanceof Error) console.log(`${label} ${e === thrown} ${e.message}`);
              }
            }
            const p = bad();
            const a = observe(p, "first");
            const b = observe(p, "second");
            await a;
            await b;
            await observe(p, "late");
            """);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("", run.StandardError);
        Assert.Equal("first true shared\nsecond true shared\nlate true shared\n", run.StandardOutput);
    }

    // No catch sees it, the finally runs, and the report
    // keeps the original raise site.
    [Fact]
    public async Task AnAwaitedForeignCodeRunsFinallyAndNoCatch()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()], [("app.ts", """
            import { fail } from "Faults/faults.ts";
            async function bad(): Promise<number> { return fail(); }
            try { console.log(await bad()); }
            catch (e) { console.log("caught"); }
            finally { console.log("finally"); }
            """)], expectedTrap: FaultLibrary.Trap);
        Assert.Equal(1, run.ExitCode);
        AssertReport(run, FaultLibrary.Trap + ": unhandled exception", "fail,<>start,main", "");
        Assert.Equal("finally\n", run.StandardOutput);
    }

    // Check the entire report, allowing the compiler to move the named instructions.
    private static void AssertReport(ToolRun run, string reason, string frames, string notes)
    {
        var report = Regex.Replace(run.StandardError.Replace("\r\n", "\n"), @" pc=0x[0-9A-Fa-f]+[^\n]*", "");
        var stack = string.Concat(frames.Split(',').Select(name => $"  at {name}\n"));
        Assert.Equal($"trap {reason}\nstack:\n{stack}{notes}", report);
    }
}
