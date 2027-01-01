namespace Caldril.TypeScript.Frontend.Tests;

// `const r = ([a] = it())`: the value is the source, and the iterator is closed where the pattern stops early or fails
// (CMP-HIL-005(1,6)).
public sealed class IteratorPatternValueTests
{
    [Theory]
    [InlineData("""function* it() { try { yield 1; yield 2; } finally { console.log("closed"); } } let a: number; const r = ([a] = it()); console.log(a, typeof r);""",
        "closed\n1 object")]
    [InlineData("""const m = new Map([["k", 1]]); let k: string, v: number; for (const e of m) { const r = ([k, v] = e); console.log(k, v, r.length); }""",
        "k 1 2")]
    [InlineData("""function* it() { yield 1; yield 2; } let a: number; const r = ([a] = it()); console.log(a, r.next().done);""",
        "1 true")]
    [InlineData("""const st = new Set([1, 2]); let a: number; const r = ([a] = st); console.log(a, r === st, r.size);""",
        "1 true 2")]
    [InlineData("""class I { closed = 0; *[Symbol.iterator]() { try { yield 4; } finally { this.closed++; } } } let a: number; const r = ([a] = new I()); console.log(a, r.closed);""",
        "4 1")]
    [InlineData("""function* it() { try { yield 1; } finally { console.log("closed"); } } let a: number, b: number; console.log(([a, b = 7] = it()).next().done, a, b);""",
        "closed\ntrue 1 7")]
    [InlineData("""function* it() { try { yield 1; yield 2; } finally { console.log("closed"); } } class T { get v() { return 0; } set v(x: number) { throw new Error("set" + x); } } const t = new T(); let n = 0; function f() { try { const r = ([t.v] = it()); console.log("no", typeof r); } catch (e) { console.log((e as Error).message); } return n; } f();""",
        "closed\nset1")]
    [InlineData("""function* it(k: number) { try { yield k; yield 2; } finally { console.log("closed", k); } } function add(a: number, g: Generator<number>, b: number) { return a + b + (g.next().done ? 100 : 0); } let a = 0; console.log(add(a = 10, ([a] = it(5)), a)); if (([a] = it(6)).next().done) console.log("done", a);""",
        "closed 5\n115\nclosed 6\ndone 6")]
    [InlineData("""function* it() { try { yield [1, 2]; yield [3, 4]; } finally { console.log("closed"); } } let a = 0, b = 0, r: number[][] = []; const f = () => ([[a, b], ...r] = it()); console.log(f().next().done, a, b, r.length);""",
        "closed\ntrue 1 2 1")]
    [InlineData("""function* it() { try { yield 1; } finally { console.log("closed"); } } async function f() { let a = 0; const g = await Promise.resolve(([a] = it())); let b = 0; const r = { x: ([b] = it()), y: await Promise.resolve(3) }; console.log(a, b, r.y, g.next().done); } void f();""",
        "closed\nclosed\n1 1 3 true")]
    [InlineData("""function* it() { try { yield 1; yield 2; } finally { console.log("closed"); } } function* g(): Generator<number, void, number> { let a = 0; const r = ([a] = it()); const x = yield a; console.log(r.next().done, x); let b = 0; void (([b] = it())); yield b; } const i = g(); i.next(); console.log(i.next(5).value);""",
        "closed\ntrue 5\nclosed\n1")]
    [InlineData("""function* it(): Generator<number> { try { yield 1; throw new Error("two"); } finally { console.log("closed"); } } let a = 0, b = 0; let k = 0; for (let i = 0; i < 2; i++) { try { k += ([a, b] = it()).next().done ? 1 : 0; } catch (e) { console.log((e as Error).message, a, b, k); continue; } finally { console.log("f", i); } }""",
        "closed\ntwo 1 0 0\nf 0\nclosed\ntwo 1 0 0\nf 1")]
    [InlineData("""function* it() { try { yield { n: 1 }; yield { n: 2 }; } finally { console.log("closed"); } } interface N { n: number } const o: { p: N; q?: N } = { p: { n: 0 } }; const xs: N[] = [{ n: 9 }]; let j = 0; const w = ([o.p, xs[j++]] = it()); console.log(o.p.n, xs[0].n, j, typeof w); const z = ([{ n: j }] = it()) ? 1 : 2; console.log(j, z);""",
        "closed\n1 2 1 object\nclosed\n1 1")]
    [InlineData("""function* it() { try { yield 1; yield 2; } finally { console.log("closed"); } } function f(): Generator<number> { let a = 0; return ([a] = it()); } class C { a = 0; r = ([this.a] = it()); } console.log(f().next().done, new C().a); let q = 0; while (([q] = it()).next().done && q < 1) { } console.log(q);""",
        "closed\nclosed\ntrue 1\nclosed\n1")]
    [InlineData("""function* it() { try { yield 1; yield 2; } finally { console.log("closed"); } } let a = 0; const o = { g: ([a] = it()), h: a }; const p = `${a}${([a] = it()).next().done}`; console.log(o.h, p, o.g.next().done); let c = 1; const t = c > 0 ? ([c] = it()) : it(); console.log(c, t.next().done);""",
        "closed\nclosed\n1 1true true\nclosed\n1 true")]
    [InlineData("""function* g(): Generator<number> { try { yield 1; } finally { console.log("closed"); } } let a = 0; const o = [g()]; const r = [[a]] = o; console.log(a, r === o, r[0].next().done);""",
        "closed\n1 true true")]
    public async Task ThePatternsValueIsItsSource(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // An item that the source does not have stops a generic function where it takes the pattern apart, as it stops one
    // that names the type, unless the type given for T has an absent value.
    [Theory]
    [InlineData("number")]
    [InlineData("boolean")]
    [InlineData("string")]
    [InlineData("number | string")]
    [InlineData("{ a: number }")]
    [InlineData("A")]
    [InlineData("number[]")]
    public async Task AGenericPatternStopsWhereItsSourceHasNoItem(string given)
    {
        string[] functions =
        [
            "function f<T>(row: Iterable<T>): T { const [x] = row; console.log('no'); return x; }",
            "function f<T>([x]: Iterable<T>): T { console.log('no'); return x; }",
            "function f<T>(row: Iterable<T>): T { let x: T; [x] = row; console.log('no'); return x; }",
            "function f<T>(row: Iterable<T>): T { const g = () => { const [x] = new Set<T>(row); console.log('no'); return x; }; return g(); }",
            "class C<T> { m(row: Iterable<T>): T { for (const [x] of [new Set<T>(row)]) { console.log('no'); return x; } throw new Error('none'); } } const f = <T>(row: Iterable<T>): T => new C<T>().m(row);",
        ];
        foreach (var function in functions)
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"class A {{ a = 1; }} {function} f<{given}>([]);", expectedTrap: "InvalidArray");
            Assert.Equal("", run.StandardOutput);
            Assert.Matches(@"^trap InvalidArray: main\.ts:1:\d+: InRange\r?\n", run.StandardError);
        }
    }

    [Fact]
    public async Task LinkedItemChecksFollowTheConsumerOfEachInstantiation()
    {
        const string code = """
            export function first<T>(row: Iterable<T>): T { const [x] = row; return x; }
            export function show<T>(row: Iterable<T>): string { const [x] = row; return String(x); }
            export function forward<T>(row: Iterable<T>): T { return first<T>(row); }
            """;
        var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "Rows", null, [], ("rows.ts", code));
        Assert.False(refused.Succeeded);
        Assert.Contains("Destructuring an item that might be absent", TypeScriptProjects.Describe(refused), StringComparison.Ordinal);

        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Rows", [], ("rows.ts", code));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { first, show, forward } from "Rows/rows.ts";
            console.log(first<number | undefined>([]), first<unknown>([]), first<number>([2]));
            console.log(show<number>([]), forward<boolean | undefined>([]));
            console.log(forward<number>([]));
            """)], expectedTrap: "InvalidArray");
        Assert.Equal("undefined undefined 2\nundefined undefined\n", run.StandardOutput);
        Assert.Contains("InRange", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGenericPatternGivesUndefinedWhereItsTypeHasIt()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class A { a = 1; }
            function first<T>(row: Iterable<T>): T { const [x] = row; return x; }
            function second<T>(row: Iterable<T>, other: T): T { const [, x = other] = row; return x; }
            function rest<T>(row: Iterable<T>): number { const [...xs] = row; return xs.length; }
            console.log(first<number | undefined>([]), first<string | undefined>([]), first<A | undefined>([]) === undefined, first<unknown>([]));
            console.log(first<number>([0]), first<string>([""]), first<boolean>([false]), first<number | undefined>([undefined, 1]));
            console.log(second<number>([1], 5), second<string>(["a", "b"], "c"), rest<number>([]));
            """);
        Assert.Equal("undefined undefined true undefined\n0  false undefined\n5 b 0\n", run.StandardOutput);
    }
}
