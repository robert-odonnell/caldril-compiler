namespace Caldril.TypeScript.Frontend.Tests;

// Level 3 permits explicit void for independent async calls. The tests exercise
// `for await` over a parameter that is one, an Iterable<T>, or either.
public sealed class AsyncIterableParameterTests
{
    // Leaving the loop early closes the generator, and waits for that.
    [Theory]
    [InlineData("12\n", "async function f(x: AsyncIterable<number>): Promise<string> { let s = \"\"; for await (const v of x) s += v; return s; } async function* g(): AsyncGenerator<number> { yield 1; yield 2; } void f(g()).then((s) => { console.log(s); });")]
    [InlineData("1\nclosed\n", "async function f(x: AsyncIterable<number>): Promise<void> { for await (const v of x) { console.log(v); break; } } async function* g(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log(\"closed\"); } } void f(g());")]
    [InlineData("1\n", "class C { async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 1; } } async function f(x: AsyncIterable<number>): Promise<void> { for await (const v of x) console.log(v); } void f(new C());")]
    [InlineData("1\n", "const x: AsyncIterable<number> = (async function* () { yield 1; })(); async function m(): Promise<void> { for await (const v of x) console.log(v); } void m();")]
    [InlineData("0\n1\n", "class C implements AsyncIterable<number> { [Symbol.asyncIterator](): AsyncIterator<number> { let n = 0; return { next: async () => n < 2 ? { value: n++, done: false } : { value: undefined, done: true } }; } } async function f(x: AsyncIterable<number>): Promise<void> { for await (const v of x) console.log(v); } void f(new C());")]
    [InlineData("1\n2,3\n", "async function* g(): AsyncGenerator<number[]> { yield [1]; yield [2, 3]; } async function f(x: AsyncIterable<Iterable<number>>): Promise<void> { for await (const v of x) console.log([...v].join()); } void f(g());")]
    [InlineData("1\nclosed\n1\n2\nclosed\n", "async function* all(x: AsyncIterable<number>): AsyncGenerator<number> { yield* x; } async function* g(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log(\"closed\"); } } async function m(): Promise<void> { for await (const v of all(g())) { console.log(v); break; } for await (const v of all(g())) console.log(v); } void m();")]
    [InlineData("1\n1\n1\n", "async function* g(): AsyncGenerator<number> { yield 1; } function f<T>(x: AsyncIterable<T>): AsyncIterable<T> { return x; } async function m(): Promise<void> { for await (const v of f(g())) console.log(v); const o: { s: AsyncIterable<number> } = { s: g() }; for await (const v of o.s) console.log(v); const n: AsyncIterable<number> | undefined = g(); if (n) for await (const v of n) console.log(v); } void m();")]
    [InlineData("none\n1\n", "async function* g(): AsyncGenerator<number> { yield 1; } async function f(x?: AsyncIterable<number>): Promise<void> { if (x === undefined) { console.log(\"none\"); return; } for await (const v of x) console.log(v); } async function m(): Promise<void> { await f(); await f(g()); } void m();")]
    [InlineData("1\n", "async function* g(): AsyncGenerator<number> { yield 1; } function pick(b: boolean): AsyncIterable<number> { return b ? g() : g(); } async function m(): Promise<void> { for await (const v of pick(true)) console.log(v); } void m();")]
    [InlineData("1\n", "async function* g(): AsyncGenerator<{ a: number; b: number }> { yield { a: 1, b: 2 }; } async function f(x: AsyncIterable<{ a: number }>): Promise<void> { for await (const v of x) console.log(v.a); } void f(g());")]
    [InlineData("closed\n2\nclosed\nno0\n", "async function* g(): AsyncGenerator<number> { let n = 0; try { while (true) yield n++; } finally { await Promise.resolve(); console.log(\"closed\"); } } async function f(x: AsyncIterable<number>): Promise<number> { for await (const v of x) if (v === 2) return v; return -1; } async function t(x: AsyncIterable<number>): Promise<void> { for await (const v of x) throw new Error(\"no\" + v); } void f(g()).then((v) => { console.log(v); }).then(() => t(g())).catch((e) => { console.log((e as Error).message); });")]
    [InlineData("false1,false2,trueundefined\n", "async function* g(): AsyncGenerator<number> { yield 1; yield 2; } async function f(x: AsyncIterable<number>): Promise<void> { const it = x[Symbol.asyncIterator](); const a = it.next(), b = it.next(), c = it.next(); const r = await Promise.all([a, b, c]); console.log(r.map((s) => String(s.done) + String(s.value)).join()); } void f(g());")]
    public async Task AnAsyncGeneratorEntersAnAsyncIterable(string expected, string source) => await Output(source, expected);

    [Theory]
    [InlineData("1\n2\n", "async function* g(): AsyncGenerator<number> { yield 1; yield 2; } [g()].forEach(async (x: AsyncIterable<number>) => { for await (const v of x) console.log(v); });")]
    [InlineData("1\n", "class C { async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 1; } } [new C()].forEach(async (x: AsyncIterable<number>) => { for await (const v of x) console.log(v); });")]
    [InlineData("number 1\nnumber 1\n", "async function* g(): AsyncGenerator<number> { yield 1; } async function f(x: AsyncIterable<number | string>): Promise<void> { for await (const v of x) console.log(typeof v, v); } void f(g()); [g()].forEach(f);")]
    [InlineData("made\nmade\n1\n2\n1\n2\nmade\n3\n", "async function* g(n: number): AsyncGenerator<number> { console.log(\"made\"); yield n; } async function f(x: AsyncIterable<number> | Iterable<number>): Promise<void> { for await (const v of x) console.log(v); } async function m(): Promise<void> { await Promise.all([g(1), g(2)].map(async (x: AsyncIterable<number> | Iterable<number>) => { for await (const v of x) console.log(v); })); await Promise.all([[1], [2]].map(f)); await Promise.all([g(3)].map(f)); } void m();")]
    public async Task ACallbackTakesAnAsyncIterable(string expected, string source) => await Output(source, expected);

    // Which of the two protocols the loop follows is known when it starts. A sync item that is a task is awaited.
    [Theory]
    [InlineData("12 34 5\n", "async function f(x: AsyncIterable<number> | Iterable<number>): Promise<string> { let s = \"\"; for await (const v of x) s += v; return s; } async function* g(): AsyncGenerator<number> { yield 1; yield 2; } async function m(): Promise<void> { console.log(await f(g()), await f([3, 4]), await f([...new Set([5])])); } void m();")]
    [InlineData("0\n1\n5\n", "class C { [Symbol.asyncIterator](): AsyncIterator<number> { let n = 0; return { next: async () => n < 2 ? { value: n++, done: false } : { value: undefined, done: true } }; } } async function f(x: C | number[]): Promise<void> { for await (const v of x) console.log(v); } void f(new C()).then(() => f([5]));")]
    [InlineData("1\nclosed\nend\n7\nend\n8\nend\n9\nsync closed\nend\n", "class C { [Symbol.asyncIterator](): AsyncGenerator<number> { return this.go(); } async *go(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log(\"closed\"); } } } async function f(x: AsyncIterable<number> | Iterable<number>): Promise<void> { for await (const v of x) { console.log(v); break; } console.log(\"end\"); } async function m(): Promise<void> { await f(new C()); await f([7]); await f([...new Set([8])]); const sync: Iterable<number> = (function* () { try { yield 9; } finally { console.log(\"sync closed\"); } })(); await f(sync); } void m();")]
    [InlineData("1\n10\n2\n20\nclosed\n3\n30\n4\n40\n1\nclosed\n", "async function* all(x: AsyncIterable<number> | Iterable<number>): AsyncGenerator<number> { for await (const v of x) { yield v; yield v * 10; } } async function* g(): AsyncGenerator<number> { try { yield 1; yield 2; } finally { console.log(\"closed\"); } } async function m(): Promise<void> { for await (const v of all(g())) console.log(v); for await (const v of all([3, 4])) console.log(v); for await (const v of all(g())) { console.log(v); break; } } void m();")]
    [InlineData("1\nbad\n2\nworse\n", "async function f(x: Iterable<Promise<number>> | AsyncIterable<number>): Promise<void> { try { for await (const v of x) console.log(v); } catch (e) { console.log((e as Error).message); } } async function* g(): AsyncGenerator<number> { yield 1; throw new Error(\"bad\"); } async function m(): Promise<void> { await f(g()); await f([Promise.resolve(2), Promise.reject(new Error(\"worse\"))]); } void m();")]
    [InlineData("1\nret\nok\n", "const it: Iterable<number> = { *[Symbol.iterator]() { try { yield 1; } finally { console.log(\"ret\"); } } }; async function f(x: Iterable<number> | AsyncIterable<number>): Promise<void> { for await (const v of x) { console.log(v); break; } } void f(it).then(() => { console.log(\"ok\"); });")]
    [InlineData("1\n1\n1\n", "async function* g(): AsyncGenerator<number> { yield 1; } async function f(x: AsyncIterable<number> | Iterable<number>): Promise<void> { for (let i = 0; i < 2; i++) for await (const v of x) { const k = () => v; console.log(k()); } } void f([1]).then(() => f(g()));")]
    [InlineData("1\n2\n1 2\n", "let n = 0; function make(): AsyncIterable<number> | Iterable<number> { n++; return [1, 2]; } async function m(): Promise<void> { let v = 0; for await (v of make()) console.log(v); console.log(n, v); } void m();")]
    public async Task ForAwaitTakesAnAsyncOrASyncSource(string expected, string source) => await Output(source, expected);

    // Its cursor is closed on an early exit, which awaits what its return() gives.
    [Theory]
    [InlineData("1\n", "async function f(x: Iterable<number>): Promise<void> { for await (const v of x) console.log(v); } void f([1]);")]
    [InlineData("1\n2\n", "async function f(x: Iterable<number | Promise<number>>): Promise<void> { for await (const v of x) console.log(v); } void f([1, Promise.resolve(2)]);")]
    [InlineData("5\n", "async function f(x: number[] | string[]): Promise<void> { for await (const v of x) { console.log(v); break; } } void f([5]);")]
    [InlineData("1\nret\n1\nret\n4\nok\n", "class C implements Iterable<number> { *[Symbol.iterator]() { try { yield 1; yield 2; } finally { console.log(\"ret\"); } } } async function f(x: Iterable<number>): Promise<void> { for await (const v of x) { console.log(v); break; } } async function h(x: number[] | C): Promise<void> { for await (const v of x) { console.log(v); break; } } void f(new C()).then(() => h(new C())).then(() => h([4])).then(() => { console.log(\"ok\"); });")]
    [InlineData("3\n5\n", "async function* all(x: Iterable<number>): AsyncGenerator<number> { yield* x; } async function m(): Promise<void> { for await (const v of all([3, 4])) { console.log(v); break; } for await (const v of all(new Set([5]))) console.log(v); } void m();")]
    public async Task ForAwaitTakesAnIterable(string expected, string source) => await Output(source, expected);

    // The object made for a generator adds no turn: both loops, and the one between them, run as in JavaScript.
    [Fact]
    public async Task AnAsyncIterableTakesTheGeneratorsOwnTurns() => await Output("""
        async function* g(): AsyncGenerator<number> { console.log("a"); yield 1; console.log("b"); yield 2; }
        async function viewed(x: AsyncIterable<number>): Promise<void> { for await (const v of x) console.log("x", v); console.log("x end"); }
        async function direct(x: AsyncGenerator<number>): Promise<void> { for await (const v of x) console.log("y", v); console.log("y end"); }
        void viewed(g());
        void direct(g());
        void (async () => { for (let i = 0; i < 8; i++) { console.log("t", i); await Promise.resolve(); } })();
        """, "a\na\nt 0\nt 1\nx 1\nb\ny 1\nb\nt 2\nt 3\nx 2\ny 2\nt 4\nx end\ny end\nt 5\nt 6\nt 7\n");

    // An error private to another module ends the generator's worker, and still reaches the request made here.
    [Fact]
    public async Task APrivateFaultReachesTheLoop()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await FaultLibrary.GetAsync()], [("app.ts", """
            import { fail } from "Faults/faults.ts";
            async function* source(): AsyncGenerator<number> { try { yield 1; fail(); } finally { console.log("close"); } }
            async function each(x: AsyncIterable<number>): Promise<void> { for await (const v of x) console.log(v); }
            await each(source());
            """)], expectedTrap: FaultLibrary.Trap);
        Assert.Equal("1\nclose\n", run.StandardOutput);
        Assert.Equal("fail", FaultLibrary.RaiseSite(run));
    }

    [Fact]
    public async Task AHiddenAsyncIteratorTakesPrecedence() => await Output("""
        class C { *[Symbol.iterator](): Generator<number> { yield 1; } }
        class D extends C { async *[Symbol.asyncIterator](): AsyncGenerator<number> { yield 2; } }
        const c: C = new D();
        async function f(x: Iterable<number>): Promise<void> { for await (const v of x) console.log(v); }
        await f(c);
        """, "2\n");

    [Fact]
    public async Task AnIteratorCanReturnAnObjectAsUnknown()
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level2.Value, """
            class I implements Iterator<number, unknown> {
                next(): IteratorResult<number, unknown> { return { value: 1, done: false }; }
                return(): IteratorResult<number, unknown> { return { value: { a: 1 }, done: true }; }
            }
            class C implements Iterable<number, unknown> {
                [Symbol.iterator](): Iterator<number, unknown> { return new I(); }
            }
            const it = new C()[Symbol.iterator]();
            console.log(it.next().value);
            const done = it.return!();
            console.log(done.done, typeof done.value);
            """);
        Assert.True(result.ExitCode == 0, result.StandardError);
        Assert.Equal("1\ntrue object\n", result.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("async function* g(): AsyncGenerator<number> { yield 1; } const s = new Set<AsyncIterable<number>>(); const item = g(); s.add(item); console.log(s.has(item), s.has(g()));", "true false\n")]
    [InlineData("async function* g(): AsyncGenerator<number> { yield 1; } function f(a: AsyncIterable<number>, b: AsyncIterable<number>): boolean { return a === b; } const item = g(); console.log(f(item, item), f(g(), g()));", "true false\n")]
    [InlineData("async function f(x: AsyncGenerator<string> | string[]): Promise<void> { for await (const v of x) console.log(v.length); } async function* g(): AsyncGenerator<string> { yield \"ab\"; } async function m(): Promise<void> { await f(g()); await f([\"abc\"]); } await m();", "2\n3\n")]
    public async Task AnAsyncIterableRetainsItsIdentityAndProtocol(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }
}
