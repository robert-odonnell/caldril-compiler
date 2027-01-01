namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ForAwaitOfTests
{
    // Both forms of the head unwrap assignments
    // from a synchronous source, including mixed carriers and an empty source.
    [Fact]
    public async Task AwaitsSyncValuesWithDeclarationsAndAssignments()
    {
        await Output("""
            async function f(): Promise<void> {
                const xs: Promise<number>[] = [];
                for await (const x of xs) { console.log(x); }
            }
            async function assign(xs: Promise<number>[]): Promise<void> {
                let n: number;
                for await (n of xs) { console.log(n); }
            }
            async function task(n: number): Promise<number> { console.log("task", n); return n; }
            const mixed: (Promise<number> | number | undefined)[] = [1, task(2), undefined];
            for await (let x of mixed) console.log(x);
            await f();
            await assign([task(3)]);
            """, "task 2\n1\n2\nundefined\ntask 3\n3\n");
    }

    // Array and Map cursors stay live.
    [Fact]
    public async Task BuiltinsAreLiveAndPatternsRetainTheirPositions()
    {
        await Output("""
            const xs = [1, 2];
            const captures: (() => number)[] = [];
            for await (let n of xs) {
                captures.push(() => n);
                if (n === 1) xs.push(3);
                n += 10;
            }
            console.log(captures[0](), captures[1](), captures[2]());
            for await (const cp of "A🍎") console.log(cp);
            const map = new Map<string, number>();
            map.set("a", 4); map.set("b", 5);
            for await (const [key, value] of map) {
                console.log(key, value);
                if (key === "a") { map.delete("b"); map.set("c", 6); }
            }
            let left = 0, right = 0;
            for await ([left, right] of [[7, 8]]) console.log(left, right);
            const set = new Set<number>([9, 10]);
            for await (const n of set) {
                console.log(n);
                if (n === 9) { set.delete(10); set.add(11); }
            }
            """, "11 12 13\nA\n🍎\na 4\nc 6\n7 8\n9\n11\n", TestLevel.Level3);
    }

    // The head refuses var as every loop does.
    [Theory]
    [InlineData("async function f() { for await (var n of [1]) console.log(n); }")]
    [InlineData("async function* f() { for await (var n of [1]) yield n; }")]
    public async Task VarHeadsAreRefused(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("var", StringComparison.Ordinal) &&
            d.Message.Contains("let", StringComparison.Ordinal));
    }

    // A cursor's async hook wins. Exhaustion never invokes return.
    [Fact]
    public async Task AsyncHookWinsAndExhaustionDoesNotClose()
    {
        await Output("""
            class Cursor {
                i = 0;
                async next() { this.i++; return {done: this.i > 2, value: this.i}; }
                async return() { console.log("closing"); return {done: true, value: 0}; }
            }
            class Both {
                [Symbol.iterator]() { console.log("wrong hook"); return {next() { return {done: false, value: 0}; }}; }
                [Symbol.asyncIterator]() { console.log("open"); return new Cursor(); }
            }
            function source(): Both { console.log("source"); return new Both(); }
            class Work {
                async run(): Promise<void> { for await (const n of source()) console.log(n); }
            }
            const run = async (): Promise<void> => { await new Work().run(); };
            await run();
            """, "source\nopen\n1\n2\n");
    }

    // In-loop continue keeps the cursor.
    // Outer continue, break and return close it once. A body error wins.
    [Fact]
    public async Task AbruptCompletionsAwaitCloseAndPreservePrecedence()
    {
        await Output("""
            class Cursor {
                index = 0;
                constructor(readonly fail: boolean) {}
                async next() { return {done: false, value: ++this.index}; }
                async return() {
                    const marker = await later();
                    console.log(marker, this.index);
                    if (this.fail) throw new Error("close");
                    return {done: true, value: 0};
                }
            }
            async function later(): Promise<string> { return "closed"; }
            class Data {
                constructor(readonly bad: boolean) {}
                [Symbol.asyncIterator]() { return new Cursor(this.bad); }
            }
            async function returning(): Promise<number> {
                for await (const n of new Data(false)) return n;
                return 0;
            }
            outer: for (const j of [0, 1]) {
                inner: for await (const n of new Data(false)) {
                    if (n === 1) continue inner;
                    if (j === 0) continue outer;
                    break;
                }
            }
            console.log("return", await returning());
            try { for await (const n of new Data(true)) break; }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            const body = new Error("body");
            try { for await (const n of new Data(true)) throw body; }
            catch (e) { console.log("same", e === body); }
            """, "closed 2\nclosed 2\nclosed 1\nreturn 1\nclosed 1\nclose\nclosed 1\nsame true\n");
    }

    // Taking a faulty step leaves the cursor alone,
    // while a rejected task in a successful synchronous step closes it.
    [Fact]
    public async Task RejectedNextAndRejectedSyncValueHaveDifferentCleanup()
    {
        await Output("""
            class Cursor {
                async next(): Promise<{done: boolean, value: number}> { throw new Error("next"); }
                async return() { console.log("wrong close"); return {done: true, value: 0}; }
            }
            class Data { [Symbol.asyncIterator]() { return new Cursor(); } }
            try { for await (const n of new Data()) console.log(n); }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            async function reject(e: Error): Promise<number> { throw e; }
            const reason = new Error("value");
            function* source(): Generator<Promise<number>, void, void> {
                try { yield Promise.resolve(4); yield reject(reason); }
                finally { console.log("closed sync"); throw new Error("cleanup"); }
            }
            try { for await (const n of source()) console.log(n); }
            catch (e) { console.log(e === reason); }
            """, "next\n4\nclosed sync\ntrue\n");
    }

    // Closing a suspended generator
    // during unwinding cannot replace the original body error or its raise site.
    [Fact]
    public async Task FailingCloseKeepsTheOriginalRaiseSite()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function raiseFromBody(): void { throw new Error("body fault"); }
            async function* source(): AsyncGenerator<number, void, void> {
                try { yield 1; }
                finally { console.log("closed"); throw new Error("close fault"); }
            }
            async function* middle(): AsyncGenerator<number, void, void> {
                for await (const n of source()) { yield n; raiseFromBody(); }
            }
            const it = middle();
            console.log((await it.next()).value);
            await it.next();
            """, expectedTrap: "Caldril.TypeScript.Runtime.Error");
        Assert.Equal("1\nclosed\n", run.StandardOutput);
        Assert.Contains("body fault", run.StandardError, StringComparison.Ordinal);
        Assert.StartsWith("  at raiseFromBody ", FirstFrame(run), StringComparison.Ordinal);
    }

    // A generator keeps both the active
    // iteration and its resource while suspended, and disposes before close.
    [Fact]
    public async Task GeneratorBodiesResumeAndDisposeBeforeClosing()
    {
        await Output("""
            class Resource {
                constructor(readonly n: number) {}
                [Symbol.dispose](): void { console.log("sync", this.n); }
                async [Symbol.asyncDispose](): Promise<void> { console.log("async", this.n); }
            }
            async function* resources(): AsyncGenerator<Resource, void, void> {
                try { yield new Resource(1); yield new Resource(2); }
                finally { console.log("closed"); }
            }
            async function* values(): AsyncGenerator<number, void, void> {
                loop: for await (await using item of resources()) {
                    yield item.n;
                    if (item.n === 1) continue loop;
                }
            }
            const it = values();
            console.log((await it.next()).value);
            console.log((await it.next()).value);
            await it.return();
            for await (using item of [new Resource(3)]) console.log(item.n);
            """, "1\nasync 1\n2\nasync 2\nclosed\n3\nsync 3\n");
    }

    // A private code disposes the
    // resource, closes the iterator and reports the original raise site.
    [Fact]
    public async Task PrivateFaultRunsCleanupAndPassesThrough()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()], [("app.ts", """
            import { fail } from "Faults/faults.ts";
            class Resource {
                [Symbol.dispose]() { console.log("dispose"); }
            }
            async function* source(): AsyncGenerator<Resource, void, void> {
                try { yield new Resource(); }
                finally { console.log("close"); }
            }
            async function body(): Promise<void> {
                for await (using item of source()) {
                    console.log("entered");
                    fail();
                }
            }
            await body();
            """)], expectedTrap: FaultLibrary.Trap);
        Assert.Equal("entered\ndispose\nclose\n", run.StandardOutput);
        Assert.Equal("fail", FaultLibrary.RaiseSite(run));
    }

    [Fact]
    public async Task HiddenAsyncHookTakesPrecedenceOverTheSyncHook()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, """
            class SyncCursor { next() { return {done: false, value: 1}; } }
            interface SyncOnly { [Symbol.iterator](): SyncCursor; }
            class Both {
                [Symbol.iterator](): SyncCursor { console.log("wrong hook"); return new SyncCursor(); }
                async *[Symbol.asyncIterator](): AsyncGenerator<number, void, void> { yield 2; }
            }
            const view: SyncOnly = new Both();
            for await (const n of view) console.log(n);
            """);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        var run = await Toolchain.RunImageAsync(result.Image!);
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
    }

    // An ordinary async iterator's value is taken
    // as-is while the next() task itself is joined.
    [Fact]
    public async Task AsyncStepLeavesItsTaskValuedElementUnchanged()
    {
        await Output("""
            let resolve: (n: number) => void = n => {};
            const pending = new Promise<number>(r => { resolve = n => r(n); });
            class Reply {
                readonly done = false;
                constructor(readonly value: Promise<number>) {}
            }
            class Cursor {
                async next(): Promise<Reply> { return new Reply(pending); }
            }
            class Data { [Symbol.asyncIterator]() { return new Cursor(); } }
            for await (const task of new Data()) {
                console.log("body");
                resolve(5);
                console.log(await task);
                break;
            }
            """, "body\n5\n");
    }

    // Async-from-sync return also awaits the
    // returned result's value, even when done is true.
    [Fact]
    public async Task SyncReturnAwaitsItsResultValue()
    {
        await Output("""
            class Step {
                constructor(readonly done: boolean, readonly value: Promise<number>) {}
            }
            async function reject(): Promise<number> { console.log("closing"); throw new Error("close value"); }
            class Cursor {
                next(): Step { return new Step(false, Promise.resolve(7)); }
                return(): Step { return new Step(true, reject()); }
            }
            class Data { [Symbol.iterator]() { return new Cursor(); } }
            try { for await (const n of new Data()) { console.log(n); break; } }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "7\nclosing\nclose value\n");
    }

    [Fact]
    public async Task AnOptionalAsyncHookIsPreferredWhenPresent() => await Output("""
        interface S { [Symbol.iterator](): Iterator<number>; [Symbol.asyncIterator]?(): AsyncIterator<string>; }
        class Both {
            *[Symbol.iterator]() { yield 1; }
            async *[Symbol.asyncIterator]() { yield "async"; }
        }
        async function f(s: S) { for await (const x of s) console.log(x); }
        await f(new Both());
        """, "async\n");

    [Fact]
    public async Task AnAsyncLoopPreservesTheObjectToRethrow() => await Output("""
        const error = new Error("lost");
        async function* f() {
            try { throw error; }
            catch (e) { for await (const x of [1]) yield x; throw e; }
        }
        try { for await (const x of f()) console.log(x); }
        catch (e) { console.log(e === error); }
        """, "1\ntrue\n");

    // The TypeScript error survives outside async contexts.
    [Fact]
    public async Task PreservesTypeScriptDiagnosticOutsideAnAsyncContext()
    {
        var result = await Toolchain.CompileAsync("function f() { for await (const n of [1]) console.log(n); }");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1103" &&
            d.Message.Contains("only allowed within async functions", StringComparison.Ordinal));
    }

    // CMP-HIL-024(3)
    [Fact]
    public async Task ATopLevelLoopCompletesBeforeTheImportingFileRuns()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [], [
            ("app.ts", "import './library.ts'; console.log('main');"),
            ("library.ts", "for await (const n of [1]) console.log(n);")]);
        Assert.Equal((0, "1\nmain\n"), (run.ExitCode, run.StandardOutput));
    }

    // The value a synchronous iterator completes with is awaited when an async loop or yield* leaves
    // it. IteratorResult<T> gives that value the type any; an unknown or void one is as common.
    [Theory]
    [InlineData("IteratorResult<number>", "undefined")]
    [InlineData("IteratorResult<number, unknown>", "undefined")]
    [InlineData("IteratorResult<number, unknown>", "8")]
    [InlineData("IteratorResult<number, unknown>", "\"end\"")]
    [InlineData("IteratorResult<number, void>", "undefined")]
    [InlineData("IteratorResult<number, number | undefined>", "8")]
    public async Task AnIteratorsCompletionTypeMayBeOpen(string result, string end) => await Output($$"""
        class Steps {
            n = 0;
            next(): {{result}} { return this.n < 3 ? { done: false, value: ++this.n } : { done: true, value: {{end}} }; }
            return(): {{result}} { console.log("closed"); return { done: true, value: {{end}} }; }
        }
        class Source { [Symbol.iterator]() { return new Steps(); } }
        async function* g(): AsyncGenerator<number, void, unknown> { yield* new Source(); }
        for await (const n of new Source()) console.log(n);
        for await (const n of new Source()) if (n === 2) break;
        for await (const n of g()) if (n === 2) break;
        """, "1\n2\n3\nclosed\nclosed\n");

    // spec: CMP-HIL-017(3). A synchronous iterator can finish with
    // a promise even when its completion is typed as unknown.
    [Fact]
    public async Task AnObjectBehindAnOpenCompletionTypeIsAwaited()
    {
        await Output("""
            async function complete(fail: boolean): Promise<number> {
                await Promise.resolve();
                if (fail) throw new Error("close rejected");
                console.log("completed");
                return 1;
            }
            class Steps {
                constructor(private readonly fail: boolean) {}
                next(): IteratorResult<number, unknown> { return { done: false, value: 1 }; }
                return(): IteratorResult<number, unknown> { return { done: true, value: complete(this.fail) }; }
            }
            class Source {
                constructor(private readonly fail: boolean) {}
                [Symbol.iterator]() { return new Steps(this.fail); }
            }
            for await (const n of new Source(false)) break;
            console.log("after");
            try { for await (const n of new Source(true)) break; }
            catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "completed\nafter\nclose rejected\n");
    }

    // A loop left early calls return() with nothing, which TypeScript lets a required parameter receive.
    [Theory]
    [InlineData("for (const n of new Source()) break;", "(value: number)", false)]
    [InlineData("for await (const n of new Source()) break;", "(value: number)", false)]
    [InlineData("const [first] = new Source();", "(value: number)", false)]
    [InlineData("function* g() { yield* new Source(); }", "(value: number)", false)]
    [InlineData("async function* g() { yield* new Source(); }", "(value: number)", false)]
    [InlineData("const all = [...new Source()];", "(value: number)", true)]
    [InlineData("for (const n of new Source()) break;", "(value?: number)", true)]
    [InlineData("for (const n of new Source()) break;", "(value: number | undefined)", true)]
    [InlineData("for (const n of new Source()) break;", "(value: unknown)", true)]
    public async Task AnIteratorsReturnAcceptsNoArgument(string use, string parameters, bool accepted)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, $$"""
            class Steps {
                next(): IteratorResult<number, number> { return { done: true, value: 1 }; }
                return{{parameters}}: IteratorResult<number, number> { return { done: true, value: 1 }; }
            }
            class Source { [Symbol.iterator]() { return new Steps(); } }
            {{use}}
            """);
        if (accepted)
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        else
            Assert.Contains("make the parameter optional", Assert.Single(result.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    private static string FirstFrame(ToolRun run) =>
        run.StandardError.Split('\n').First(line => line.StartsWith("  at ", StringComparison.Ordinal));

    private static async Task Output(string source, string expected, TestLevel level = TestLevel.Level4, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, name)
            : await Toolchain.RunLevel4Async(source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
