namespace Caldril.TypeScript.Frontend.Tests;

// `v ??= yield x`, `||=` and `&&=`: the generator suspends only where the assignment happens.
public sealed class GeneratorLogicalAssignmentTests
{
    [Theory]
    [InlineData("""function* g(v: boolean): Generator<number, void, boolean> { v ||= yield 1; console.log(v); v &&= yield 2; console.log(v); } const i = g(false); i.next(); i.next(true); i.next(false); const j = g(true); console.log(j.next().value); j.next(true);""",
        "true\nfalse\ntrue\n2\ntrue")]
    [InlineData("""function* g(o: { v?: number }): Generator<string, number, number> { o.v ??= yield "a"; return o.v; } const i = g({}); console.log(i.next().value, i.next(7).value); console.log(g({ v: 2 }).next().value);""",
        "a 7\n2")]
    [InlineData("""function* g(xs: (number | undefined)[]): Generator<string, number, number> { let k = 0; xs[k++] ??= yield "a"; return xs[0]! + k; } const i = g([undefined]); console.log(i.next().value, i.next(7).value); console.log(g([2]).next().value);""",
        "a 8\n3")]
    [InlineData("""function* g(d: Record<string, number>): Generator<string, number, number> { d.a ??= yield "a"; d["b"] ??= yield "b"; return d.a + d.b; } const i = g({ b: 1 }); console.log(i.next().value, i.next(7).value);""",
        "a 8")]
    [InlineData("""function* g(v: number | undefined): Generator<number, number, number> { const r = (v ??= yield 1); return r + 1; } const i = g(undefined); i.next(); console.log(i.next(5).value, g(3).next().value);""",
        "6 4")]
    [InlineData("""function* g(v: number | undefined): Generator<number, number, number> { v ??= (yield 1) + (yield 2); return v; } const i = g(undefined); i.next(); i.next(5); console.log(i.next(6).value, g(3).next().value);""",
        "11 3")]
    [InlineData("""class A { n?: number; #p?: number; *g(): Generator<number, number, number> { this.n ??= yield 1; this.#p ??= yield 2; return this.n + this.#p; } } const i = new A().g(); i.next(); i.next(1); console.log(i.next(2).value);""",
        "3")]
    [InlineData("""function* g(m: () => { v?: number }): Generator<string, void, number> { m().v ??= yield "a"; } let n = 0; const o: { v?: number } = {}; const i = g(() => { n++; return o; }); i.next(); i.next(4); console.log(n, o.v);""",
        "1 4")]
    [InlineData("""function* h(): Generator<number, number, number> { return (yield 9) * 2; } function* g(v: number | undefined): Generator<number, number, number> { v ??= yield* h(); return v; } const i = g(undefined); console.log(i.next().value, i.next(4).value);""",
        "9 8")]
    [InlineData("""function* g(s: string | null): Generator<number, string, string> { while (s === null) { s ??= yield 1; } return s; } const i = g(null); i.next(); console.log(i.next("k").value);""",
        "k")]
    [InlineData("""function* g(o: { a?: { b?: number } }): Generator<string, number, number> { o.a ??= {}; o.a.b ??= (yield "x") + (yield "y"); return o.a.b; } const i = g({}); console.log(i.next().value, i.next(1).value, i.next(2).value); console.log(g({ a: { b: 4 } }).next().value);""",
        "x y 3\n4")]
    [InlineData("""const log: string[] = []; const o: { v: number | null } = { v: null }; const f = () => { log.push("f"); return o; }; const k = () => { log.push("k"); return "v" as const; }; function* g(): Generator<string, void, number | null> { f()[k()] ??= yield "a"; f().v ??= yield "b"; } const i = g(); i.next(); i.next(null); i.next(6); console.log(log.join(), o.v);""",
        "f,k,f 6")]
    [InlineData("""function* g(v: number | undefined, w: number | undefined): Generator<string, number, number> { v ??= w ??= yield "a"; return v * 10 + (w ?? 0); } let i = g(undefined, undefined); i.next(); console.log(i.next(3).value, g(1, undefined).next().value, g(undefined, 2).next().value);""",
        "33 10 22")]
    [InlineData("""function* g(v: number | undefined): Generator<string, void, number> { try { v ??= yield "a"; console.log("no"); } catch (e) { console.log("c", (e as Error).message, v); } finally { console.log("f"); } } const i = g(undefined); i.next(); i.throw(new Error("m")); const j = g(undefined); j.next(); j.return();""",
        "c m undefined\nf\nf")]
    [InlineData("""function* g(xs: boolean[]): Generator<string, void, boolean> { for (let i = 0; i < 3; i++) xs[i] ||= yield "at" + i; } const a = [false, true, false]; const i = g(a); console.log(i.next().value, i.next(true).value); console.log(i.next(false).done, a.join());""",
        "at0 at2\ntrue true,true,false")]
    [InlineData("""class P { #v = false; get v(): boolean { console.log("get"); return this.#v; } set v(x: boolean) { console.log("set", x); this.#v = x; } } function* g(p: P): Generator<string, void, boolean> { p.v ||= yield "a"; p.v ||= yield "b"; p.v &&= yield "c"; } const i = g(new P()); i.next(); console.log(i.next(true).value); console.log(i.next(false).done);""",
        "get\nset true\nget\nget\nc\nset false\ntrue")]
    [InlineData("""function* h(): Generator<number, string, string> { return (yield 1) + (yield 2); } function* g(s?: string): Generator<number, void, string> { s ??= yield* h(); console.log(s); } const i = g(); i.next(); i.next("a"); i.next("b"); console.log(g("k").next().done);""",
        "ab\nk\ntrue")]
    [InlineData("""function* g(v?: number): Generator<string, void, number> { const f = () => v; v ??= yield "a"; console.log(f(), v); if (v > 0) { let w: number | undefined; w ??= v + (yield "b"); console.log(w); } } const i = g(); i.next(); i.next(2); i.next(3);""",
        "2 2\n5")]
    [InlineData("""function* g(v: number | undefined): Generator<string, void, number> { console.log("w", (v ??= yield "a"), yield "b"); } const i = g(undefined); i.next(); console.log(i.next(1).value); i.next(2); const j = g(7); console.log(j.next().value); j.next(8);""",
        "b\nw 1 2\nb\nw 7 8")]
    [InlineData("""function* g(d: Record<string, { n: number }>, k: string): Generator<string, void, { n: number }> { d[k] &&= yield "a"; d[k] ??= yield "b"; } const d: Record<string, { n: number }> = {}; const i = g(d, "z"); console.log(i.next().value, i.next({ n: 3 }).done, d.z.n); const j = g(d, "z"); console.log(j.next().value, j.next({ n: 4 }).done, d.z.n);""",
        "b true 3\na true 4")]
    [InlineData("""function* g(v: number | undefined): Generator<string, void, number> { void (v ??= yield "a"); console.log(v); return void (v ??= yield "b"); } const i = g(undefined); i.next(); console.log(i.next(8).done);""",
        "8\ntrue")]
    [InlineData("""async function* g(v?: number): AsyncGenerator<string, number, number> { v ??= yield "a"; let s: string | null = null; s ??= await Promise.resolve("z"); return v + s.length; } await (async () => { const i = g(); console.log((await i.next()).value, (await i.next(5)).value); console.log((await g(7).next()).value); })();""",
        "a 6\n8")]
    public async Task TheRightSideRunsOnlyWhereItIsAssigned(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }
}
