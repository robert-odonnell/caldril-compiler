using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class AsyncGeneratorTests
{
    // Leaving an async generator disposes its resources, and the
    // request that leaves it settles only after an async disposer finishes.
    [Fact]
    public async Task LeavingDisposesResourcesBeforeTheRequestSettles()
    {
        await Output("""
            class Sync { constructor(readonly name: string) {} [Symbol.dispose]() { console.log("dispose", this.name); } }
            async function pause(): Promise<void> {}
            class Async {
                constructor(readonly name: string) {}
                async [Symbol.asyncDispose](): Promise<void> { await pause(); console.log("async dispose", this.name); }
            }
            async function* values(): AsyncGenerator<number, number, void> {
                using a = new Sync("a");
                await using b = new Async("b");
                yield 1;
                yield 2;
                return 3;
            }
            const ended = values();
            for (let step = await ended.next(); !step.done; step = await ended.next()) console.log(step.value);
            console.log("ended");
            const closed = values();
            await closed.next();
            console.log((await closed.return(9)).value);
            const thrown = values();
            await thrown.next();
            try { await thrown.throw(new Error("stop")); } catch (e) { console.log(e instanceof Error ? e.message : "?"); }
            """, "1\n2\nasync dispose b\ndispose a\nended\nasync dispose b\ndispose a\n9\nasync dispose b\ndispose a\nstop\n");
    }

    // A resource acquired across a suspension is disposed once, and a
    // rejected disposal carries the body's error as the suppressed one.
    [Fact]
    public async Task RejectedDisposalSuppressesTheBodyError()
    {
        await Output("""
            class Bad { async [Symbol.asyncDispose](): Promise<void> { console.log("dispose"); throw new Error("cleanup"); } }
            async function make(): Promise<Bad> { return new Bad(); }
            async function* values(): AsyncGenerator<number, void, void> {
                for (const n of [1]) {
                    await using bad = await make();
                    yield n;
                    throw new Error("body");
                }
            }
            const it = values();
            console.log((await it.next()).value);
            try { await it.next(); } catch (e) {
                if (e instanceof SuppressedError) console.log(e.error instanceof Error ? e.error.message : "?", e.suppressed instanceof Error ? e.suppressed.message : "?");
            }
            console.log((await it.next()).done);
            """, "1\ndispose\ncleanup body\ntrue\n");
    }

    // Another module's private fault reaches the
    // request that met it and completes the generator, so a later request is done.
    [Fact]
    public async Task ForeignFaultReachesItsRequest()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()],
            [("app.ts", """
                import { fail } from "Faults/faults.ts";
                async function* values(): AsyncGenerator<number, void, void> { yield 1; yield fail(); }
                const it = values();
                console.log((await it.next()).value);
                const bad = it.next();
                const after = it.next();
                console.log((await after).done);
                await bad;
                """)], test: "AsyncGeneratorForeignFault");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("1\ntrue\n", run.StandardOutput);
        Assert.Contains(FaultLibrary.Trap, run.StandardError);
        Assert.Equal("fail", FaultLibrary.RaiseSite(run));
        Assert.DoesNotContain("was never joined", run.StandardError);
    }

    // An unfinished yield keeps exclusive ownership
    // of the head. Neither a reentrant next nor a queued throw interrupts it.
    [Fact]
    public async Task PendingYieldSerializesReentrantRequests()
    {
        await Output("""
            let release: (v: number) => void = v => {};
            const gate = new Promise<number>(resolve => { release = v => resolve(v); });
            const err = new Error("original");
            async function* body(): AsyncGenerator<number, number, number> {
                try {
                    void iterator.next(7);
                    const sent = yield gate;
                    console.log("sent", sent);
                    yield 2;
                } catch (e) { console.log("caught", e === err); yield 3; }
                finally { console.log("cleanup"); }
                return 5;
            }
            const iterator = body();
            const first = iterator.next(100);
            async function finish(): Promise<void> {
                const third = iterator.throw(err);
                release(1);
                console.log((await first).value, (await third).value);
                console.log((await iterator.next()).value);
            }
            await finish();
            """, "sent 7\ncaught true\n1 3\ncleanup\n5\n");
    }

    // An idle resume enters the body before the call returns its task.
    [Fact]
    public async Task IdleResumeEntersTheBodyAtTheCall()
    {
        await Output("""
            async function* values() { console.log("entered"); yield 1; }
            const iterator = values();
            console.log("created");
            const request = iterator.next();
            console.log("queued");
            console.log((await request).value);
            """, "created\nentered\nqueued\n1\n");
    }

    // A yield awaits its operand, so the second request finds the body busy
    // and waits. The body resumes for it as soon as the first request settles.
    [Fact]
    public async Task AQueuedResumeRunsWhenTheYieldBeforeItSettles()
    {
        await Output("""
            async function marker(n: number) { console.log("marker", n); }
            async function* values() {
                console.log("body", 1);
                yield 1;
                console.log("body", 2);
                void marker(2);
                void it.next();
                yield 2;
                console.log("body", 3);
            }
            const it = values();
            const first = it.next();
            void marker(1);
            const second = it.next();
            console.log("queued");
            await second;
            await first;
            await it.next();
            """, "body 1\nmarker 1\nqueued\nbody 2\nmarker 2\nbody 3\n");
    }

    // Await and implicit yield/return adoption preserve the thrown object.
    [Fact]
    public async Task AwaitYieldAndReturnPreserveTaskOutcomes()
    {
        await Output("""
            async function* items(err: Error): AsyncGenerator<number, number, unknown> {
                const n = await Promise.resolve(4);
                try { yield new Promise<number>((_, reject) => reject(err)); }
                catch (e) { console.log("same", e === err); }
                yield Promise.resolve(n);
                return Promise.resolve(8);
            }
            const it = items(new Error("oops"));
            const a = it.next();
            const b = it.next();
            console.log((await a).value, (await b).value, (await it.next()).done);
            """, "same true\n4 8 true\n");
    }

    // Symbol.asyncIterator takes precedence over a sync hook.
    [Fact]
    public async Task DelegationSelectsAsyncHookAndForwardsCompletions()
    {
        await Output("""
            class Source {
                *[Symbol.iterator]() { yield 99; }
                async *[Symbol.asyncIterator](): AsyncGenerator<number, number, number> {
                    try { const n = yield 3; return n; }
                    catch (e) { yield 4; return 5; }
                    finally { console.log("closed"); }
                }
            }
            async function* outer(): AsyncGenerator<number, number, number> {
                const n = yield* new Source();
                return n + 10;
            }
            const a = outer();
            console.log(a === a[Symbol.asyncIterator]());
            console.log((await a.next()).value, (await a.next(2)).value);
            const b = outer(); await b.next();
            console.log((await b.throw(new Error("x"))).value, (await b.next()).value);
            const c = outer(); await c.next();
            console.log((await c.return(9)).value);
            """, "true\nclosed\n3 12\nclosed\n4 15\nclosed\n9\n");
    }

    // Before entry and after completion, return still adopts its argument.
    // A rejected return at a suspended yield enters its catch, then the FIFO continues.
    [Fact]
    public async Task PromisedReturnIsUnwrappedAtTheSuspensionPoint()
    {
        await Output("""
            async function* g(err: Error): AsyncGenerator<number, number, unknown> {
                try { console.log("enter"); yield 1; }
                catch (e) { console.log(e === err); yield 2; }
                finally { console.log("finally"); }
                return 3;
            }
            const e = new Error("reason");
            const closed = g(e);
            console.log((await closed.return(Promise.resolve(9))).value, (await closed.next()).done);
            const it = g(e);
            await it.next();
            const bad = new Promise<number>((_, reject) => reject(e));
            const a = it.return(bad);
            const b = it.next();
            console.log((await a).value, (await b).value);
            try { await it.throw(e); } catch (err) { console.log(e === err); }
            console.log((await it.return(Promise.resolve(4))).value);
            """, "9 true\nenter\ntrue\nfinally\n2 3\ntrue\n4\n");
    }

    // Async-from-sync awaits both yielded and final values. A rejected
    // promise yielded by a sync generator closes that delegate.
    [Fact]
    public async Task SyncDelegationAwaitsPromisesAndClosesOnRejection()
    {
        await Output("""
            function* inner(fail: boolean): Generator<Promise<number>, Promise<number>, unknown> {
                try {
                    yield Promise.resolve(4);
                    if (fail) yield new Promise<number>((_, reject) => reject(new Error("bad")));
                    return Promise.resolve(7);
                } finally { console.log("close"); }
            }
            async function* outer(fail: boolean): AsyncGenerator<number, number, unknown> {
                try { const v = yield* inner(fail); return v + 10; }
                catch (e) { return 11; }
            }
            const a = outer(false);
            console.log((await a.next()).value, (await a.next()).value);
            const b = outer(true);
            console.log((await b.next()).value, (await b.next()).value);
            """, "close\n4 17\nclose\n4 11\n");
    }

    // A user async iterator returns a task for each result. A missing throw
    // waits for the delegate's return method before producing the TypeError.
    [Fact]
    public async Task StructuralAsyncDelegateAwaitsStepsAndClose()
    {
        await Output("""
            class Cursor {
                async next() { return {done: false, value: 6}; }
                async return() { await Promise.resolve(1); console.log("closed"); return {done: true, value: 7}; }
            }
            class Data { [Symbol.asyncIterator]() { return new Cursor(); } }
            async function* outer(): AsyncGenerator<number, void, unknown> {
                try { yield* new Data(); } catch (e) { console.log(e instanceof TypeError); }
            }
            const it = outer();
            console.log((await it.next()).value, (await it.throw(new Error("x"))).done);
            """, "closed\ntrue\n6 true\n");
    }

    // A queued request after rejection completes independently.
    [Fact]
    public async Task RejectionDoesNotConsumeLaterRequests()
    {
        await Output("""
            async function* g(e: Error): AsyncGenerator<number, number, unknown> {
                console.log("entered"); yield 1; throw e;
            }
            const reason = new Error("reason");
            const unopened = g(reason);
            try { await unopened.throw(reason); } catch (e) { console.log(e === reason); }
            console.log((await unopened.next()).done);
            const it = g(reason);
            const a = it.next();
            const fault = it.next();
            const end = it.next();
            console.log((await end).done, (await a).value);
            try { await fault; } catch (e) { console.log(e === reason); }
            """, "true\ntrue\nentered\ntrue 1\ntrue\n");
    }

    // Queue ordering joins a private worker. Ignoring
    // a rejected public request still reports its original fault at quiescence.
    [Fact]
    public async Task LaterRequestLeavesIgnoredRejectionUnobserved()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            async function* values(): AsyncGenerator<number, void, unknown> {
                yield 1;
                throw new Error("request failed");
            }
            const it = values();
            await it.next();
            void it.next();
            console.log((await it.next()).done);
            """);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("true\n", run.StandardOutput);
        Assert.Contains("request failed", run.StandardError);
        Assert.Contains("was never joined", run.StandardError);
    }

    // RMOD-IDENTITY-005(1), VM-LOAD-016. Both hooks fit on one exported
    // descriptor and one shape, in unsigned ID order. The consumer uses id 2.
    [Fact]
    public async Task ImportedSyncAndAsyncHooksRetainDifferentIdentities()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "BothHooks", [], ("api.ts", """
            export interface Step { done: boolean; value: number; }
            export interface Sync { next(): Step; }
            export interface Async { next(): Promise<Step>; }
            export interface Both { [Symbol.asyncIterator](): Async; [Symbol.iterator](): Sync; }
            export class Values {
                [Symbol.asyncIterator](): Async { return { async next(): Promise<Step> { return {done:false, value:7}; } }; }
                [Symbol.iterator](): Sync { return { next(): Step { return {done:false, value:4}; } }; }
            }
            export function source(): Both { return new Values(); }
            """));
        var declarations = library.Module.Declarations.Single(file => file.Path == "api.ts").Text;
        Assert.Contains("[Symbol.asyncIterator]", declarations, StringComparison.Ordinal);
        Assert.Contains("[Symbol.iterator]", declarations, StringComparison.Ordinal);
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Values, source } from "BothHooks/api.ts";
            console.log(new Values()[Symbol.iterator]().next().value);
            console.log((await new Values()[Symbol.asyncIterator]().next()).value);
            console.log((await source()[Symbol.asyncIterator]().next()).value);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("4\n7\n7\n", run.StandardOutput);
    }

    // A checked task-or-value union is distinguished at runtime.
    // A task passed to next remains the body input until the body awaits it.
    [Fact]
    public async Task UnionOperandsAndPromisedNextKeepTheirDistinctSemantics()
    {
        await Output("""
            async function* g(x: number | Promise<number>): AsyncGenerator<number, number, Promise<number>> {
                const sent = await (yield x);
                return sent;
            }
            const a = g(3);
            const b = g(Promise.resolve(4));
            const one = a.next(); const two = b.next();
            console.log((await one).value, (await two).value);
            console.log((await a.next(Promise.resolve(5))).value);
            function stop(x: number | Promise<number>) { return b.return(x); }
            console.log((await stop(Promise.resolve(8))).value);
            """, "3 4\n5\n8\n");
    }

    // A narrower synchronous view can hide an async
    // hook. Falling back must never silently run the wrong iterator.
    [Fact]
    public async Task AHiddenAsyncHookTakesPrecedence()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            interface Cursor { next(): {done: boolean; value: number}; }
            interface Source { [Symbol.iterator](): Cursor; }
            class Both {
                [Symbol.iterator](): Cursor { console.log("wrong"); return {next() { return {done:true,value:1}; }}; }
                async *[Symbol.asyncIterator]() { yield 2; }
            }
            async function* collect(s: Source) { yield* s; }
            console.log((await collect(new Both()).next()).value);
            """);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var run = await Toolchain.RunImageAsync(result.Image!);
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-018(5)
    [Fact]
    public async Task DelegatingToAnIteratorWithoutThrowRejectsWithTypeError()
    {
        const string functions = """
            async function* collect() { yield* [1, 2]; }
            const it = collect();
            await it.next();
            function inject(reason: unknown) { return it.throw(reason); }
            """;
        await Output(functions + """
            try { await inject(3); } catch (e) { console.log(e instanceof TypeError); }
            """, "true\n");

        var run = await Toolchain.CompileAndRunAsync(functions + "await inject(3);", expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.Equal(1, run.ExitCode);
        Assert.Empty(run.StandardOutput);
        Assert.StartsWith("trap Caldril.TypeScript.Runtime.Error: Iterator has no throw method", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOptionalAsyncHookTakesPrecedence() => await Output("""
        interface S { [Symbol.iterator](): Iterator<number>; [Symbol.asyncIterator]?(): AsyncIterator<string>; }
        class Both {
            *[Symbol.iterator]() { yield 1; }
            async *[Symbol.asyncIterator]() { yield "async"; }
        }
        async function* g(s: S) { yield* s; }
        console.log((await g(new Both()).next()).value);
        """, "async\n");

    [Fact]
    public async Task AComputedResumeAndAThrowBeforeEntrySettleTheirRequests() => await Output("""
        async function* g() { yield 1; }
        console.log((await g()["next"]()).value);
        try { await g().throw(2); } catch (e) { console.log(e === 2); }
        """, "1\ntrue\n");

    [Theory]
    [InlineData("try { yield 1; } finally { yield 2; }")]
    [InlineData("try { yield 1; } catch (e) { yield* [2]; throw e; }")]
    public async Task AYieldDuringUnwindingPreservesTheOriginalError(string body) => await Output($$"""
        async function* g() { {{body}} }
        const it = g();
        const original = new Error("original");
        console.log((await it.next()).value, (await it.throw(original)).value);
        try { await it.next(); } catch (e) { console.log(e === original); }
        """, "1 2\ntrue\n");

    // CMP-HIL-018(5,7). A rejected return is thrown at the suspension.
    // The last column counts entries before outer cleanup when returning 9.
    // Both async-from-sync delegation and a missing return take two turns.
    [Theory]
    [InlineData("[1, 2]", "", 2)]
    [InlineData("new Set([1, 2])", "", 2)]
    [InlineData("new Map([[1, 1]]).keys()", "", 2)]
    [InlineData("[7, 1, 2].keys()", "", 2)]
    [InlineData("inner()", "inner ", 4)]
    [InlineData("new Bare()", "", 2)]
    public async Task ReturnAtADelegatedYieldAwaitsItsValue(string source, string closed, int entries) => await Output($$"""
        async function* inner(): AsyncGenerator<number, void, unknown> { try { yield 1; yield 2; } finally { log.push("inner"); } }
        class Bare {
            [Symbol.asyncIterator]() { let n = 0; return { async next(): Promise<IteratorResult<number, undefined>> { return { done: false, value: ++n }; } }; }
        }
        const log: string[] = [];
        async function* g(): AsyncGenerator<number, number, unknown> {
            try { yield* {{source}}; } catch (e) { log.push("caught"); } finally { log.push("outer"); }
            return 0;
        }
        async function count(): Promise<void> { for (let i = 1; i < 4; i++) { await ready; log.push("" + i); } }
        const ready = Promise.resolve();
        async function stop(value: number | Promise<number>): Promise<string> {
            const it = g();
            await it.next();
            log.length = 0;
            const r = await (typeof value === "number" ? it.return(value) : it.return(value));
            return log.join(" ") + " " + r.value + " " + (await it.next()).done;
        }
        console.log(await stop(9));
        console.log(await stop(Promise.resolve(8)));
        console.log(await stop(Promise.reject<number>(new Error())));
        const it = g();
        await it.next();
        log.length = 0;
        const counting = count();
        await it.return(9);
        await counting;
        console.log(log.indexOf("outer"));
        """, $"{closed}outer 9 true\n{closed}outer 8 true\n{closed}caught outer 0 true\n{entries}\n");

    // A return method without a parameter leaves the iterator's completion type unknown.
    [Fact]
    public async Task DelegatesToASynchronousIteratorWhoseReturnTakesNothing() => await Output("""
        class Steps implements Iterator<number, number, unknown> {
            n = 0;
            next(): IteratorResult<number, number> { return this.n < 2 ? { done: false, value: ++this.n } : { done: true, value: 8 }; }
            return(): IteratorResult<number, number> { console.log("closed"); return { done: true, value: 7 }; }
        }
        class Source { [Symbol.iterator](): Steps { return new Steps(); } }
        async function* g(): AsyncGenerator<number, void, unknown> { const end = yield* new Source(); if (typeof end === "number") console.log(end); }
        for await (const n of g()) console.log(n);
        const it = g();
        await it.next();
        console.log((await it.return()).done);
        """, "1\n2\n8\nclosed\ntrue\n");

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
