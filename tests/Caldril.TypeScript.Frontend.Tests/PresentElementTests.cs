using Caldril.TypeScript.Frontend.Tests.CrossProject;

namespace Caldril.TypeScript.Frontend.Tests;

// The caller of `present<T>(xs: T[]): NonNullable<T>[]` says how the elements are held, so
// present([1, undefined]) gives a number[].
public sealed class PresentElementTests
{
    private const string Line = "function l(s: string): void { console.log(s); }\n";

    [Theory]
    [InlineData("an array", """
        function pr<T>(xs: T[]): NonNullable<T>[] { const r: NonNullable<T>[] = []; for (const x of xs) if (x !== undefined && x !== null) r.push(x); return r; } const r = pr([1, undefined]); l(String(r[0] + 1)); r.push(4); l(r.join()); for (const x of r) l(String(x * 2)); l(r.map(x => x + 1).join());
        """, "2|1,4|2|8|2,5")]
    [InlineData("booleans", """
        function pr<T>(xs: T[]): NonNullable<T>[] { const r: NonNullable<T>[] = []; for (const x of xs) if (x !== undefined && x !== null) r.push(x); return r; } const u = pr([true, null]); l(String(u[0] === true) + u.length); const f: boolean[] = u; f.push(false); l(u.join());
        """, "true1|true,false")]
    [InlineData("a promise", """
        async function mk<T>(x: NonNullable<T>): Promise<NonNullable<T>[]> { return [x]; } l(String((await mk<number | undefined>(1))[0] + 1)); const n = await mk<number | undefined>(1).then(r => r[0] + r.length); l(String(n)); const o = await mk<{ v: number } | null>({ v: 3 }); l(String(o[0].v + 1));
        """, "2|2|4")]
    [InlineData("a class", """
        class C<T> { xs: NonNullable<T>[] = []; add(x: T) { if (x != null) this.xs.push(x); return this; } get(i: number): NonNullable<T> { return this.xs[i]; } all() { return this.xs; } async later(): Promise<NonNullable<T>[]> { return this.xs; } } const b = new C<number | undefined>().add(1).add(undefined); l(String(b.xs[0] + b.get(0))); b.xs.push(5); l(b.all().join()); l(String((await b.later())[1] + 1)); await b.later().then(r => l(String(r[0] + 1)));
        """, "2|1,5|6|2")]
    [InlineData("a function that passes it on", """
        function pr<T>(xs: T[]): NonNullable<T>[] { const r: NonNullable<T>[] = []; for (const x of xs) if (x !== undefined && x !== null) r.push(x); return r; } function two<T>(xs: T[]) { return pr(xs); } const r = two([1, undefined]); l(String(r[0] + 1)); r.push(3); l(r.join());
        """, "2|1,3")]
    [InlineData("a set", """
        function set<T>(xs: T[]): Set<NonNullable<T>> { const s = new Set<NonNullable<T>>(); xs.forEach(x => { if (x != null) s.add(x); }); return s; } const s = set([1, 1, undefined]); for (const x of s) l(String(x + 1)); s.add(4); l([...s].join());
        """, "2|1,4")]
    [InlineData("a callback", """
        function mapP<T, U>(xs: T[], f: (x: NonNullable<T>) => U): U[] { const r: U[] = []; for (const x of xs) if (x != null) r.push(f(x)); return r; } l(mapP([1, undefined], x => x + 1).join()); l(mapP(["a", null], x => x.length).join());
        """, "2|1")]
    [InlineData("a member", """
        function part<T>(xs: T[]): { ok: NonNullable<T>[]; missing: number } { const ok: NonNullable<T>[] = []; let missing = 0; for (const x of xs) if (x == null) missing++; else ok.push(x); return { ok, missing }; } const p = part([1, undefined, 5]); l(String(p.ok[1] + p.missing)); const { ok } = part([true, null]); l(String(ok[0] === true));
        """, "6|true")]
    [InlineData("tuples", """
        function zip<T, U>(a: T[], b: U[]): [NonNullable<T>, NonNullable<U>][] { const r: [NonNullable<T>, NonNullable<U>][] = []; for (let i = 0; i < a.length; i++) { const x = a[i], y = b[i]; if (x != null && y != null) r.push([x, y]); } return r; } for (const [x, y] of zip([1, undefined, 3], ["a", "b", null])) l(String(x + 1) + y.toUpperCase());
        """, "2A")]
    [InlineData("functions that call each other", """
        function pr<T>(xs: T[]): NonNullable<T>[] { const r: NonNullable<T>[] = []; for (const x of xs) if (x !== undefined && x !== null) r.push(x); return r; } function rec<T>(xs: T[], n: number): NonNullable<T>[] { return n === 0 ? pr(xs) : rec(xs, n - 1); } l(String(rec([1, undefined], 3)[0] + 1)); function a1<T>(xs: T[], n: number): NonNullable<T>[] { return n === 0 ? [] : b1(xs, n - 1); } function b1<T>(xs: T[], n: number): NonNullable<T>[] { return n === 0 ? pr(xs) : a1(xs, n - 1); } l(String(b1([4, undefined], 2)[0] + 1));
        """, "2|5")]
    [InlineData("objects", """
        function pr<T>(xs: T[]): NonNullable<T>[] { const r: NonNullable<T>[] = []; for (const x of xs) if (x !== undefined && x !== null) r.push(x); return r; } const src: ({ v: number } | undefined)[] = [{ v: 1 }, undefined]; const r = pr(src); r[0].v = 5; l(String(src[0]!.v)); r.push({ v: 2 }); l(r.map(o => o.v).join()); l(String(r.indexOf(src[0]!)));
        """, "5|5,2|0")]
    [InlineData("derived classes", """
        class C<T> { xs: NonNullable<T>[] = []; add(x: T) { if (x != null) this.xs.push(x); return this; } get(i: number): NonNullable<T> { return this.xs[i]; } all() { return this.xs; } async later(): Promise<NonNullable<T>[]> { return this.xs; } } class D<T> extends C<T> { last() { return this.xs[this.xs.length - 1]; } } const d = new D<number | undefined>().add(4); const e: C<number | undefined> = d; l(String(e.get(0) + e.xs[0])); const f = new D<number | undefined>(); f.add(2); l(String(f.last() + 1)); class N extends C<number | null> { sum() { return this.xs.reduce((a, b) => a + b, 0); } } const n = new N(); n.add(3); n.add(null); n.add(4); l(String(n.sum())); const m: C<number | null> = n; l(String(m.get(0) + 1));
        """, "8|3|7|4")]
    [InlineData("a class made in generic code", """
        class C<T> { xs: NonNullable<T>[] = []; add(x: T) { if (x != null) this.xs.push(x); return this; } get(i: number): NonNullable<T> { return this.xs[i]; } all() { return this.xs; } async later(): Promise<NonNullable<T>[]> { return this.xs; } } function build<T>(xs: T[]): C<T> { const c = new C<T>(); for (const x of xs) c.add(x); return c; } const c = build([1, undefined, 2]); l(String(c.get(1) + 1)); l(c.all().join()); function len<T>(c: C<T>) { return c.xs.length; } l(String(len(c)));
        """, "3|1,2|2")]
    [InlineData("an overload without type parameters", """
        function f(xs: number[]): number[]; function f<T>(xs: T[]): NonNullable<T>[]; function f<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } l(String(f([1, 2])[0] + 1)); l(String(f(["a", undefined])[0].length));
        """, "2|1")]
    [InlineData("overriding methods", """
        abstract class S { abstract pick<T>(xs: T[]): NonNullable<T>[]; } class A extends S { override pick<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } } class B extends A { override pick<T>(xs: T[]): NonNullable<T>[] { return super.pick(xs).slice(0, 1); } } const s: S = new B(); l(String(s.pick([4, undefined, 5])[0] + s.pick([4, undefined, 5]).length)); const q: S = new A(); l(String(q.pick([4, undefined, 5])[1] + 1));
        """, "5|6")]
    [InlineData("static methods", """
        class A { static pick<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } pick<T>(xs: T[]): NonNullable<T>[] { return A.pick(xs); } } l(String(A.pick([1, undefined])[0] + new A().pick([2, null])[0]));
        """, "3")]
    [InlineData("a constraint that may be absent", """
        function f<T extends number | undefined>(xs: T[]): NonNullable<T>[] { const r: NonNullable<T>[] = []; let n = 0; for (const x of xs) if (x !== undefined) { n += Number(x); r.push(x); } l(String(n)); for (const x of r) l(String(Number(x) + 1)); return r; } l(String(f([1, undefined, 3])[1] + 1));
        """, "4|2|4|4")]
    [InlineData("promises", """
        async function all<T>(xs: Promise<T>[]): Promise<NonNullable<T>[]> { const r: NonNullable<T>[] = []; for (const x of await Promise.all(xs)) if (x != null) r.push(x); return r; } const r = await all<number | undefined>([Promise.resolve<number | undefined>(1), Promise.resolve<number | undefined>(undefined)]); l(String(r[0] + r.length)); void all<number | null>([Promise.resolve<number | null>(2)]).then(r => r.map(x => x + 1)).then(r => l(r.join()));
        """, "2|3")]
    [InlineData("functions", """
        function f<T>(xs: T[]): () => NonNullable<T>[] { return () => xs.filter(x => x != null); } l(String(f([1, undefined])()[0] + 1)); function g<T>(x: NonNullable<T>): (y: NonNullable<T>) => NonNullable<T>[] { return y => [x, y]; } l(g<number | undefined>(1)(2).map(x => x + 1).join());
        """, "2|2,3")]
    [InlineData("what a class does with it", """
        class A<T> { protected xs: NonNullable<T>[] = []; put(...xs: NonNullable<T>[]) { this.xs.push(...xs); return this; } take(n = 1): NonNullable<T>[] { return this.xs.splice(0, n); } get all(): readonly NonNullable<T>[] { return this.xs; } map<U>(f: (x: NonNullable<T>) => U): U[] { return this.xs.map(f); } find(p: (x: NonNullable<T>) => boolean): NonNullable<T> | undefined { return this.xs.find(p); } } const a = new A<number | undefined>().put(1, 2, 3); l(a.take(2).map(x => x + 1).join()); l(a.all.join()); l(a.map(x => x * 2).join()); l(String(a.find(x => x > 2)! + 1)); l(String(a.find(x => x > 20) === undefined));
        """, "2,3|3|6|4|true")]
    [InlineData("a map", """
        function f<T>(xs: T[]): Map<NonNullable<T>, number> { const m = new Map<NonNullable<T>, number>(); for (const x of xs) if (x != null) m.set(x, (m.get(x) ?? 0) + 1); return m; } const m = f([1, 1, undefined, 2]); l(String(m.get(1))); for (const [k, v] of m) l(String(k + v)); l([...m.keys()].map(k => k + 1).join());
        """, "2|3|3|2,3")]
    [InlineData("arrays of arrays", """
        function f<T>(xs: T[][]): NonNullable<T>[][] { return xs.map(ys => ys.filter(y => y != null)); } const r = f([[1, undefined], [3]]); l(String(r[1][0] + 1)); l(r.flat().map(x => x + 1).join());
        """, "4|2,4")]
    [InlineData("T | undefined", """
        function f<T>(x: T | undefined): NonNullable<T>[] { return x == null ? [] : [x]; } l(String(f(4)[0] + 1)); l(String(f<number | null>(null).length)); function g<T>(x?: T): NonNullable<T>[] { if (x === undefined || x === null) return []; return [x]; } l(String(g(4)[0] + 1)); l(String(g<number>().length));
        """, "5|0|5|0")]
    [InlineData("NonNullable<T> | undefined", """
        function f<T>(xs: T[]): NonNullable<T>[] { let r: NonNullable<T>[] = []; let last: NonNullable<T> | undefined; for (const x of xs) { if (x == null) continue; last = x; r = [...r, last]; } if (last !== undefined) r[0] = last; const [a, ...b] = r; b.push(a); return b; } l(f([1, undefined, 7]).map(x => x + 1).join()); l(f(["a", "b"]).join());
        """, "8,8|b,b")]
    [InlineData("other types", """
        function pr<T>(xs: readonly T[]): NonNullable<T>[] { return xs.filter(x => x != null); } const big = pr<unknown>([1, "a", null]); l(String(big.length)); const an = pr<bigint | null>([1n, null]); l(String(an[0] + 1n)); const bo = pr<boolean | undefined>([false]); l(String(bo[0] === false)); enum E1 { A, B } const en = pr([E1.B, undefined]); l(String(en[0] === E1.B)); const lit = pr<"a" | "b" | undefined>(["a", undefined]); l(lit[0]); const fn = pr<(() => number) | undefined>([() => 4, undefined]); l(String(fn[0]() + 1)); const ar = pr<number[] | null>([[1], null]); l(String(ar[0][0] + 1));
        """, "2|2|true|true|a|5|2")]
    [InlineData("a method that an interface declares too, read at once", """
        interface S { pick<T>(xs: T[]): NonNullable<T>[]; } class A implements S { pick<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } } const a = new A(); const s: S = a; for (const x of a.pick([4, undefined])) l(String(x + 1));
        """, "5")]
    [InlineData("a function that is also a value, of strings", """
        function pr<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } const f = pr; const r = f(["a", undefined]); l(r[0].toUpperCase()); const q = pr(["a", undefined]); q.push("b"); l(q.join()); l([["c", undefined]].map(x => pr(x)).map(x => x[0].length).join());
        """, "A|a,b|1")]
    [InlineData("overloads", """
        function f<T>(xs: T[]): NonNullable<T>[]; function f<T>(xs: T[], d: NonNullable<T>): NonNullable<T>[]; function f<T>(xs: T[], d?: NonNullable<T>): NonNullable<T>[] { const r = xs.filter(x => x != null); if (d !== undefined) r.push(d); return r; } l(f([1, undefined]).map(x => x + 1).join()); const r = f([1, undefined], 4); r.push(6); l(r.join());
        """, "2|1,4,6")]
    [InlineData("a union of objects", """
        type R<T> = { ok: true; v: NonNullable<T>[] } | { ok: false }; function f<T>(xs: T[]): R<T> { const v: NonNullable<T>[] = []; for (const x of xs) { if (x == null) return { ok: false }; v.push(x); } return { ok: true, v }; } const r = f<number | undefined>([1, 2]); if (r.ok) l(String(r.v[0] + r.v[1])); l(String(f<string | null>([null]).ok));
        """, "3|false")]
    [InlineData("an interface", """
        interface W<T> { items: NonNullable<T>[]; add(x: NonNullable<T>): void; } class WI<T> implements W<T> { items: NonNullable<T>[] = []; add(x: NonNullable<T>) { this.items.push(x); } } const w: W<string> = new WI<string>(); w.add("a"); function use<T>(w: W<T>, x: T) { if (x != null) w.add(x); return w.items; } l(use(w, "b").join());
        """, "a,b")]
    [InlineData("an interface of numbers", """
        interface W<T> { items: NonNullable<T>[]; add(x: NonNullable<T>): void; } class WI<T> implements W<T> { items: NonNullable<T>[] = []; add(x: NonNullable<T>) { this.items.push(x); } } const w: W<number | undefined> = new WI<number | undefined>(); w.add(1); l(String(w.items[0] + 1));
        """, "2")]
    [InlineData("an object behind an interface", """
        interface W<T> { items: NonNullable<T>[]; } function mk<T>(xs: T[]): W<T> { return { items: xs.filter(x => x != null) }; } const w = mk([1, undefined]); l(String(w.items[0] + 1)); const v = mk(["a"]); l(v.items[0]);
        """, "2|a")]
    public async Task HoldsThemAsTheCallerDoes(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Line + source + "\nexport {};\n");
        Assert.True(run.ExitCode == 0, $"{what}: {run.StandardError}");
        Assert.Equal(expected, run.StandardOutput.ReplaceLineEndings("\n").TrimEnd('\n').Replace('\n', '|'));
    }

    private const string Made = """
        export function present<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); }
        export async function later<T>(x: NonNullable<T>): Promise<NonNullable<T>[]> { return [x]; }
        export class Kept<T> { xs: NonNullable<T>[] = []; add(x: NonNullable<T>) { this.xs.push(x); return this; } }
        function own<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); }
        export function total(xs: (number | undefined)[]): number { let n = 0; const kept = own(xs); kept.push(1); for (const x of kept) n += x; return n; }
        """;

    // A library says nothing of the element type. What it holds as the caller does still works, and a function that
    // only the library calls is told.
    [Theory]
    [InlineData("numbers", """import { present, later } from "Made/made.ts"; const r = present([1, 2]); r.push(3); console.log(r.join(), (await later<number>(4))[0] + 1);""", "1,2,3 5")]
    [InlineData("strings", """import { present } from "Made/made.ts"; const r = present(["a", undefined]); r.push("b"); console.log(r.join());""", "a,b")]
    [InlineData("objects", """import { present } from "Made/made.ts"; const r = present([{ v: 1 }, null]); r.push({ v: 2 }); console.log(r[0].v + r[1].v);""", "3")]
    [InlineData("a class", """import { Kept } from "Made/made.ts"; const k = new Kept<number>().add(1); k.xs.push(2); console.log(k.xs.join());""", "1,2")]
    [InlineData("the library's own calls", """import { total } from "Made/made.ts"; console.log(total([1, undefined, 2]));""", "4")]
    [InlineData("a function that passes it on", """import { present } from "Made/made.ts"; function two<T>(xs: T[]): NonNullable<T>[] { return present(xs); } const r = two(["a", null]); r.push("b"); console.log(r.join());""", "a,b")]
    public async Task ReadsALibrarys(string what, string source, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Made", [], ("made.ts", Made));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", source)]);
        Assert.True(run.ExitCode == 0, $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The library's definition is told how the elements are held, so a number that may be absent leaves its box.
    [Theory]
    [InlineData("""import { present } from "Made/made.ts"; const r = present([1, undefined]); console.log(r.length);""", "1")]
    [InlineData("""import { present } from "Made/made.ts"; console.log(present([1, undefined])[0] + 1);""", "2")]
    [InlineData("""import { later } from "Made/made.ts"; console.log((await later<number | undefined>(1))[0] + 1);""", "2")]
    [InlineData("""import { Kept } from "Made/made.ts"; const k = new Kept<boolean | null>(); k.add(true); console.log(k.xs.length, k.xs[0] ? "yes" : "no");""", "1 yes")]
    [InlineData("""import { present } from "Made/made.ts"; function two<T>(xs: T[]): NonNullable<T>[] { return present(xs); } const r = two([1, undefined]); console.log(r.length, r[0] + 1);""", "1 2")]
    public async Task ReadsABoxedElementOfALibrarys(string source, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Made", [], ("made.ts", Made));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", source)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("""function present<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } const f: unknown = present; const r = present([1, undefined]); console.log(r.length, typeof f);""",
        "1 function")]
    [InlineData("""interface P { pick<T>(xs: T[]): NonNullable<T>[]; } class A implements P { pick<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } } const r = new A().pick([1, undefined]); console.log(r.length);""",
        "1")]
    [InlineData("""interface P { pick<T>(xs: T[]): NonNullable<T>[]; } class A implements P { pick<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } } const p: P = new A(); console.log(p.pick([1, undefined])[0] + 1);""",
        "2")]
    public async Task AGenericDefinitionPreservesThePresentElements(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source + "\nexport {};\n");
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }
}
