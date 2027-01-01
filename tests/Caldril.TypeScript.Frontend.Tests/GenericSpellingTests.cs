namespace Caldril.TypeScript.Frontend.Tests;

// `{ v: string }` and `{ v: T }` at T = string are one type, and so is what holds them.
public sealed class GenericSpellingTests
{
    private const string Id = "function id<T>(o: { v: T }[]) { return o[0]; } const s: { v: string } = { v: \"pq\" }; ";

    [Theory]
    // A new array, however it is written.
    [InlineData(Id + "console.log(id([s]).v, id([{ v: \"a\" }, s]).v, id([...[s]]).v, id([{ v: 1 }]).v);", "pq a pq 1")]
    [InlineData("function id<T>(...o: { v: T }[]) { return o[0]; } const s: { v: string } = { v: \"pq\" }; console.log(id(s).v, id(...[s, s]).v);", "pq pq")]
    [InlineData("class K { id<T>(o: readonly { v: T }[]) { return o[0].v; } } const f = <T,>(o: { v: T }[]) => o[0].v; const s: { v: number } = { v: 3 }; console.log(new K().id([s]) + 1, f([s]));", "4 3")]
    // One that exists: the same array, with its writes seen on both sides.
    [InlineData(Id + "const xs = [s]; console.log(id(xs).v); xs[0].v = \"z\"; console.log(id(xs) === s, id(xs).v);", "pq\ntrue z")]
    [InlineData("function g<T>(o: { v: T }[], t: T) { o[0].v = t; o.push({ v: t }); } const s: { v: number } = { v: 1 }; const xs = [s]; g(xs, 9); s.v += xs[1].v; console.log(s.v, xs.length, ++s.v);", "18 2 19")]
    [InlineData("interface S { v: string } function id<T>(o: { v: T }[]) { o.push(o[0]); return o; } const s: S = { v: \"pq\" }; const q: S[] = id([s]); console.log(q.length, q[1].v);", "2 pq")]
    [InlineData("interface Cell<T> { v: T } const s: { v: string } = { v: \"a\" }; const xs: { v: string }[] = [s]; function f<T>(c: Cell<T>[]) { return c.length; } const ys: Cell<string>[] = xs; console.log(f(ys), f(xs), s.v);", "1 1 a")]
    [InlineData("function f<T>(o: { v: T }[] | null) { return o === null ? 0 : o.length; } const a: { v: string }[] | null = [{ v: \"x\" }]; console.log(f(a), f(null));", "1 0")]
    [InlineData("function g<U>(o: { v: U }[]) { return o.length; } function f<T>(o: { v: T }[]) { return g(o) + g([o[0]]); } const c: { v: string } = { v: \"x\" }; console.log(f([c, c]));", "3")]
    // Other members, and methods.
    [InlineData("const m = { a: 1, b: \"x\" }; const l = [m, { a: 2, b: \"y\" }]; function g<A, B>(o: { a: A; b: B }[]) { return o.map(q => [q.a, q.b] as const); } for (const [a, b] of g(l)) console.log(a, b);", "1 x\n2 y")]
    [InlineData("const s: { v?: number } = {}; function g<T>(o: { v?: T }[]) { return o[0].v; } s.v ??= 3; console.log(g([s]), g([{}]) === undefined);", "3 true")]
    [InlineData("const s: { v: { w: number } } = { v: { w: 2 } }; function g<T>(o: { v: { w: T } }[]) { return o[0].v.w; } console.log(g([s]), s.v.w * 2);", "2 4")]
    [InlineData("const s: { f(x: number): number } = { f(x) { return x + 1; } }; function g<T>(o: { f(x: T): T }[], t: T) { return o[0].f(t); } console.log(g([s], 4), s.f(1));", "5 2")]
    [InlineData("class C { v = 3; } const c = new C(); const p: { v: number } = c; p.v += 2; function g<T>(o: { v: T }[]) { return o[0]; } const r = g([p]); r.v++; console.log(c.v, p === r);", "6 true")]
    // Other holders.
    [InlineData("function f<T>(o: { x: { v: T }[] }) { return o.x[0].v; } const s: { v: string } = { v: \"pq\" }; console.log(f({ x: [s] }));", "pq")]
    [InlineData("function f<T>(o: { v: T }[][]) { return o[0][0].v; } const s: { v: string } = { v: \"pq\" }; console.log(f([[s]]));", "pq")]
    [InlineData("function f<T>(o: [{ v: T }, number]) { return o[0].v; } const s: { v: string } = { v: \"pq\" }; console.log(f([s, 1]));", "pq")]
    [InlineData("function f<T>(m: Map<string, { v: T }>) { return m.get(\"a\")!.v; } const s: { v: string } = { v: \"x\" }; console.log(f(new Map([[\"a\", s]])));", "x")]
    [InlineData("interface Cell<T> { v: T } function f<T>(m: Set<Cell<T>>) { for (const x of m) return x.v; return undefined; } const c: Cell<string> = { v: \"x\" }; console.log(f(new Set([c])));", "x")]
    [InlineData("class Box<T> { constructor(public i: T) {} } function f<T>(m: Box<{ v: T }>) { return m.i.v; } const c: { v: string } = { v: \"x\" }; console.log(f(new Box(c)));", "x")]
    [InlineData("const xs: { v: number }[] = [{ v: 1 }]; const f = <T,>(p: Promise<{ v: T }[]>) => p.then(q => q.length); await f(Promise.resolve(xs)).then(n => console.log(n));", "1")]
    public async Task APlainSpellingIsAGenericOneAtItsArguments(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // The nearest wrong case: the element types differ.
    [Fact]
    public async Task AnotherTypeIsStillRefused()
    {
        var result = await Toolchain.CompileAsync("function id<T extends number>(o: { v: T }[]) { return o[0]; } const s: { v: string } = { v: \"pq\" }; console.log(id([s]).v);");
        Assert.Contains(result.Diagnostics.Items, item => item.Message.Contains("not assignable", StringComparison.Ordinal));
    }

    // A library carries the view it exports as it is written there, whatever its importer or its own code writes generically.
    [Theory]
    [InlineData("P")]
    [InlineData("{ v: string }")]
    public async Task ALibraryKeepsTheViewItExports(string written)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Cells", [], ("cells.ts", """
            export interface P { v: string }
            export interface Q<T> { w: T }
            export function make(v: string): P[] { return [{ v }]; }
            export function read(ps: P[]): string { return ps.map(p => p.v).join(); }
            export function first<T>(o: { v: T }[]): T { return o[0].v; }
            interface Own { n: number }
            function last<T>(o: { n: T }[]): T { return o[o.length - 1].n; }
            const own: Own[] = [{ n: 1 }, { n: 2 }];
            export function inside(): string { const p: P = { v: "in" }; return first([p]) + last(own); }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", $$"""
            import { make, read, first, inside, type P } from "Cells/cells.ts";
            function id<T>(o: { v: T }[]): T { return o[0].v; }
            const p: {{written}} = { v: "b" };
            const ps = make("a");
            ps.push(p);
            console.log(read(ps), read([p, { v: "c" }]), first([p]), id([p]), inside(), ps[0].v, id([ps[0]]));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("a,b b,c b b in2 a a\n", run.StandardOutput);
    }
}
