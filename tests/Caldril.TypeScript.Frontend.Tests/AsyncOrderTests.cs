using System.Runtime.CompilerServices;

namespace Caldril.TypeScript.Frontend.Tests;

// The order in which async bodies, awaits and promise jobs run follows from two rules.
// A call runs its body to its first await. A settled promise's jobs run in queue order.
// Level 3 allows an explicitly discarded promise to schedule the jobs whose order we observe.
public sealed class AsyncOrderTests
{
    // spec: VM-FIBER-006(6), VM-FIBER-005(5)
    [Fact]
    public Task AnAwaitOfASettledPromiseLetsTheCallerContinue() => Output("""
        async function f(): Promise<void> { console.log(1); await Promise.resolve(); console.log(3); }
        void f();
        console.log(2);
        """, "1\n2\n3\n");

    // spec: VM-FIBER-006(6)
    [Fact]
    public Task NestedCallsReturnInTheOrderOfTheCallStack() => Output("""
        async function h(): Promise<void> { console.log("h1"); await Promise.resolve(); console.log("h2"); }
        async function g(): Promise<void> { console.log("g1"); await h(); console.log("g2"); }
        async function f(): Promise<void> { console.log("f1"); await g(); console.log("f2"); }
        void f();
        console.log("main");
        """, "f1\ng1\nh1\nmain\nh2\ng2\nf2\n");

    // spec: VM-FIBER-005(4)
    [Fact]
    public Task AThrowBeforeTheFirstAwaitReachesTheAwaitAndNotTheCall() => Output("""
        async function fails(): Promise<number> { console.log("body"); throw new Error("early"); }
        let task: Promise<number> | null = null;
        try { task = fails(); console.log("returned"); }
        catch (e) { console.log("caught at the call"); }
        try { await task!; }
        catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
        """, "body\nreturned\ncaught early\n");

    // spec: VM-FIBER-005(4), VM-FIBER-011(1)
    [Fact]
    public async Task AnUnawaitedThrowBeforeTheFirstAwaitFailsTheRunAtItsEnd()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            async function fails(): Promise<void> { throw new Error("nobody waits"); }
            void fails();
            console.log("main ends");
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("main ends\n", run.StandardOutput);
        Assert.Contains("nobody waits", run.StandardError, StringComparison.Ordinal);
        Assert.Contains("fiber 1 faulted and was never joined", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public Task AReactionRegisteredInAnEagerBodyKeepsItsPlace() => Output("""
        const settled = Promise.resolve(1);
        async function f(): Promise<void> {
            void settled.then(() => console.log("inner reaction"));
            await settled;
            console.log("inner await");
        }
        void f();
        void settled.then(() => console.log("outer reaction"));
        await settled;
        console.log("outer await");
        """, "inner reaction\ninner await\nouter reaction\nouter await\n");

    // The body enters at the first next(). A second request made while
    // the body waits at an await is served once the first has settled.
    [Fact]
    public Task AGeneratorsFirstNextEntersItsBodyAndALaterOneWaits() => Output("""
        let release: () => void = () => {};
        const gate = new Promise<void>(resolve => { release = () => resolve(); });
        async function* values(): AsyncGenerator<number, void, void> {
            console.log("enter");
            await gate;
            console.log("resume");
            yield 1;
            console.log("again");
            yield 2;
        }
        const it = values();
        const first = it.next();
        console.log("first asked");
        const second = it.next();
        console.log("second asked");
        void first.then(step => console.log("first settled"));
        release();
        console.log("released");
        await second;
        console.log("second settled");
        """, "enter\nfirst asked\nsecond asked\nreleased\nresume\nagain\nfirst settled\nsecond settled\n");

    // Every ready promise job runs before the next timer.
    // spec: VM-FIBER-001(2)
    [Theory]
    [InlineData("an await of a settled promise", """
        setTimeout(() => console.log("timer"), 0);
        async function f(): Promise<void> { console.log("body"); await Promise.resolve(); console.log("after"); }
        void f();
        console.log("main");
        """, "body main after timer")]
    [InlineData("a chain and a promise settled by a job", """
        let open: () => void = () => {};
        const gate = new Promise<void>(resolve => { open = () => resolve(); });
        setTimeout(() => console.log("timer"), 0);
        async function f(): Promise<void> { await gate; console.log("gate"); await gate; console.log("again"); }
        void f();
        void Promise.reject<number>(new Error("x")).catch(() => { console.log("catch"); open(); return 1; }).finally(() => console.log("finally"));
        """, "catch gate finally again timer")]
    [InlineData("adoption and asynchronous iteration", """
        setTimeout(() => console.log("timer"), 0);
        const ready = Promise.resolve(1);
        async function adopt(): Promise<number> { return ready; }
        async function* values(): AsyncGenerator<number, void, void> { yield 1; await ready; yield 2; }
        for await (const value of values()) console.log(value);
        await adopt();
        console.log("end");
        """, "1 2 end timer")]
    [InlineData("the jobs of each timer", """
        setTimeout(() => { console.log("t1"); void Promise.resolve().then(() => console.log("job1")).then(() => console.log("job2")); }, 0);
        setTimeout(() => { console.log("t2"); void Promise.resolve().then(() => console.log("job3")); }, 0);
        setTimeout(() => console.log("t3"), 0);
        """, "t1 job1 job2 t2 job3 t3")]
    [InlineData("a timer cleared and one set by a job", """
        const cleared = setTimeout(() => console.log("cleared"), 0);
        setTimeout(() => console.log("t1"), 0);
        void Promise.resolve().then(() => { clearTimeout(cleared); console.log("job1"); setTimeout(() => console.log("t2"), 0); })
            .then(() => console.log("job2"));
        """, "job1 job2 t1 t2")]
    [InlineData("delays that count from the call", """
        import { nowMs } from "caldril:clock";
        setTimeout(() => console.log("first"), 1);
        const start = nowMs();
        while (nowMs() - start < 5) {}
        setTimeout(() => console.log("second"), 0);
        """, "first second")]
    public async Task PromiseJobsRunBeforeTheNextTimer(string what, string source, string expected)
    {
        var compiled = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(compiled.Succeeded, string.Join("\n", compiled.Diagnostics.Items.Select(d => d.Message)));
        var run = await Toolchain.RunImageAsync(compiled.Image!, "Jobs_" + string.Concat(what.Where(char.IsLetter)), [], grantClock: true);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected.Replace(' ', '\n') + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // How many turns a promise takes to settle, counted by a task that prints a number a turn.
    // The number before "settled" is one less than the turns from the call to the reaction.
    [Theory]
    [InlineData("a returned value", "async function f(): Promise<number> { return 1; }", "f()", 0)]
    [InlineData("a returned await", "async function f(): Promise<number> { return await ready; }", "f()", 1)]
    // Adoption queues a job that registers on the adopted promise, and then waits for it.
    [InlineData("a returned promise", "async function f(): Promise<number> { return ready; }", "f()", 2)]
    [InlineData("an arrow's promise", "const f = async (): Promise<number> => ready;", "f()", 2)]
    [InlineData("a returned task that waits a turn", "async function g(): Promise<number> { await ready; return 1; } async function f(): Promise<number> { return g(); }", "f()", 2)]
    [InlineData("a returned task that waits two turns", "async function g(): Promise<number> { await ready; await ready; return 1; } async function f(): Promise<number> { return g(); }", "f()", 3)]
    [InlineData("resolve with a value", "", "new Promise<number>(resolve => resolve(1))", 0)]
    [InlineData("resolve with a promise", "", "new Promise<number>(resolve => resolve(ready))", 2)]
    [InlineData("then", "", "ready.then(n => n)", 1)]
    [InlineData("then returning a promise", "", "ready.then(n => ready)", 3)]
    [InlineData("finally", "", "ready.finally(() => {})", 3)]
    [InlineData("finally returning a promise", "", "ready.finally(() => ready)", 3)]
    [InlineData("finally returning a rejected promise", "", "ready.finally(() => Promise.reject<number>(new Error())).catch(() => 0)", 4)]
    [InlineData("finally throwing", "", "ready.finally(() => { throw new Error(); }).catch(() => 0)", 2)]
    [InlineData("Promise.all", "", "Promise.all([ready, ready])", 1)]
    [InlineData("Promise.all of nothing", "const none: Promise<number>[] = [];", "Promise.all(none)", 0)]
    [InlineData("Promise.race", "", "Promise.race([ready, ready])", 1)]
    [InlineData("await using of a synchronous disposer", "class R { [Symbol.dispose](): void {} } async function f(): Promise<number> { await using r = new R(); return 1; }", "f()", 1)]
    // A yield and a return with a value await their operand.
    [InlineData("a generator's yield", "async function* g(): AsyncGenerator<number, void, void> { yield 1; }", "g().next()", 1)]
    [InlineData("a generator's yield of a promise", "async function* g(): AsyncGenerator<number, void, void> { yield ready; }", "g().next()", 1)]
    [InlineData("a generator's return statement", "async function* g(): AsyncGenerator<number, number, void> { return 1; }", "g().next()", 1)]
    [InlineData("a generator's end", "async function* g(): AsyncGenerator<number, void, void> { const on: boolean = 1 > 2; if (on) yield 1; }", "g().next()", 0)]
    [InlineData("a generator's return()", "async function* g(): AsyncGenerator<number, number, void> { yield 1; return 2; }", "g().return(3)", 1)]
    public async Task APromiseSettlesAfterTheLanguagesNumberOfTurns(string what, string declare, string promise, int before)
    {
        var expected = string.Concat(Enumerable.Range(1, before).Select(n => $"{n}\n")) + "settled\n" +
            string.Concat(Enumerable.Range(before + 1, 5 - before).Select(n => $"{n}\n"));
        await Output($$"""
            const ready = Promise.resolve(1);
            {{declare}}
            async function count(): Promise<void> {
                for (let n = 1; n <= 5; n++) { await ready; console.log(n); }
            }
            const promise = {{promise}};
            void promise.then(() => console.log("settled"));
            void count();
            """, expected, "Turns_" + string.Concat(what.Where(char.IsLetter)));
    }

    // `return p` leaves the function and adopts p after that: a catch around it does not see
    // p's rejection, a finally or an iterator's close runs before p settles, and `return await p` differs in both.
    [Theory]
    [InlineData("try { return late(); } catch { console.log(\"catch\"); return 0; }", "late|out: late")]
    [InlineData("try { return await late(); } catch { console.log(\"catch\"); return 0; }", "late|catch|0")]
    [InlineData("try { return Promise.reject<number>(new Error(\"now\")); } catch { return 0; }", "out: now")]
    [InlineData("try { return late(); } finally { console.log(\"finally\"); }", "finally|late|out: late")]
    [InlineData("try { return await late(); } finally { console.log(\"finally\"); }", "late|finally|out: late")]
    [InlineData("try { throw new Error(); } catch { return late(); } finally { console.log(\"finally\"); }", "finally|late|out: late")]
    [InlineData("try { try { return late(); } finally { console.log(1); } } catch { return 0; } finally { console.log(2); }", "1|2|late|out: late")]
    [InlineData("for (const n of one()) return late(); return 0;", "closed|late|out: late")]
    [InlineData("try { for (const n of one()) { if (n > 0) return late(); } } catch { return 0; } return 0;", "closed|late|out: late")]
    public async Task AReturnedPromiseIsAdoptedAfterTheFunctionIsLeft(string body, string expected) => await Output($$"""
        async function late(): Promise<number> { await Promise.resolve(); console.log("late"); throw new Error("late"); }
        function* one(): Generator<number, void, void> { try { yield 1; } finally { console.log("closed"); } }
        async function f(): Promise<number> { {{body}} }
        try { console.log(await f()); } catch (e) { console.log("out: " + (e instanceof Error ? e.message : "")); }
        """, expected.Replace('|', '\n') + "\n");

    private static async Task Output(string source, string expected, [CallerMemberName] string name = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
