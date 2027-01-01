namespace Caldril.TypeScript.Frontend.Tests;

// Members named by a number, a result of `void | undefined`, and `[]` where several array types are expected.
public sealed class NumberNamesAndEmptyValuesTests
{
    // `{ 1: number }` and `{ "1": number }` are one type.
    [Theory]
    [InlineData("""interface S { "1": number } const s: S = { "1": 2 }; console.log(s["1"], s[1]);""",
        "2 2")]
    [InlineData("""interface S { 1: number; 0x10?: string; 2.50: boolean } const s: S = { 1: 2, 2.5: true }; s[16] = "h"; console.log(s[1], s["16"], s[2.5], 16 in s); s[1]++; s["1"] += 2; console.log(s[1]);""",
        "2 h true true\n5")]
    [InlineData("""const s = { 2: "b", 1: "a" }; const t: { 1: string } = s; const u = { ...s, 3: 4 }; console.log(t[1], u[3], u[2]); const k: 1 | 2 = [0].length === 1 ? 2 : 1; console.log(s[k]);""",
        "a 4 b\nb")]
    [InlineData("""interface S { 200: string; 404: string } const names: S = { 200: "ok", 404: "none" }; function f(c: keyof S) { return names[c]; } console.log(f(404), f(200));""",
        "none ok")]
    [InlineData("""interface M { 1(): number } const m: M = { 1() { return 4; } }; console.log(m[1]()); class C implements M { 1() { return 5; } } const n: M = new C(); console.log(n[1]());""",
        "4\n5")]
    [InlineData("""enum E { A, B } const s = { [E.A]: "a", [E.B]: "b" }; console.log(s[E.B], s[0]); type R = Record<1 | 2, string>; const r: R = { 1: "x", 2: "y" }; console.log(r[2]);""",
        "b a\ny")]
    [InlineData("""function f<T extends { 1: number }>(t: T) { return t[1]; } console.log(f({ 1: 3 })); const xs: { 1: number }[] = [{ 1: 8 }]; console.log(xs[0][1]); const o: { 1: number } | null = xs.length > 0 ? xs[0] : null; console.log(o?.[1]);""",
        "3\n8\n8")]
    public async Task AMemberIsNamedByANumber(string source, string expected) => await Prints(source, expected);

    // A pattern takes such a member, and its rest is without it.
    [Theory]
    [InlineData("const { 1: y, ...r } = o; console.log(y, r.b);", "5 2")]
    [InlineData("let y = 0; let r: { b: number }; ({ 1: y, ...r } = o); console.log(y, r.b);", "5 2")]
    [InlineData("const { b, ...r } = o; console.log(b, r[1]);", "2 5")]
    [InlineData("const { 1: y } = o; const { \"1\": z } = o; const { 0x1: w = 9 } = o; console.log(y, z, w);", "5 5 5")]
    [InlineData("function f({ 1: y, ...r }: { 1: number; b: number }) { return y + r.b; } console.log(f(o)); [o].forEach(({ 1: y }) => console.log(y));", "7\n5")]
    [InlineData("const s: { \"1\": number; b: number } = { \"1\": 5, b: 2 }; const { \"1\": y, ...r } = s; console.log(y, r.b);", "5 2")]
    [InlineData("const s: { 1?: number; b: number } = { b: 2 }; const { 1: y = 7, ...r } = s; console.log(y, r.b); const { 1: n } = s; console.log(n);", "7 2\nundefined")]
    [InlineData("const n: { 1: { 2: string; c: string } } = { 1: { 2: \"x\", c: \"y\" } }; const { 1: { 2: x, ...r } } = n; console.log(x, r.c);", "x y")]
    [InlineData("class C { 1 = 5; b = 2; } const { 1: y, ...r } = new C(); console.log(y, r.b); class D { static 1 = 6; } const { 1: z } = D; console.log(z);", "5 2\n6")]
    [InlineData("type U = { k: \"a\"; 1: number; b: number } | { k: \"b\"; 1: number; c: string }; const us: U[] = [{ k: \"a\", 1: 3, b: 4 }, { k: \"b\", 1: 5, c: \"z\" }]; for (const u of us) { const { 1: y, ...r } = u; console.log(y, r.k === \"a\" ? r.b : r.c); }", "3 4\n5 z")]
    [InlineData("const m: { 1: () => number } = { 1: () => 4 }; const { 1: f } = m; console.log(f()); const a: { 1: number[] } = { 1: [] }; const { 1: xs } = a; xs.push(3); console.log(a[1].length, a[1][0]);", "4\n1 3")]
    [InlineData("enum E { A, B } const s = { [E.A]: \"a\", [E.B]: \"b\" }; const { 0: a, ...r } = s; console.log(a, r[E.B]);", "a b")]
    public async Task APatternTakesAMemberNamedByANumber(string use, string expected) =>
        await Prints("const o: { 1: number; b: number } = { 1: 5, b: 2 }; " + use, expected);

    // TypeScript compares the names as they are written, and JavaScript as strings: the rest never has the member.
    [Theory]
    [InlineData("const o: { 1: number; b: number } = { 1: 5, b: 2 }; const { \"1\": y, ...r } = o; console.log(y, r.b);", "5 2")]
    [InlineData("const o: { 1: number; b: number } = { 1: 5, b: 2 }; let y = 0; let r: { b: number }; ({ \"1\": y, ...r } = o); console.log(y, r.b);", "5 2")]
    [InlineData("const o: { \"1\": number; b: number } = { \"1\": 5, b: 2 }; const { 1: y, ...r } = o; console.log(y, r.b);", "5 2")]
    [InlineData("type U = { k: \"a\"; 1: number; b: number } | { k: \"b\"; 1: number; c: string }; function f(u: U) { const { \"1\": y, ...r } = u; return y + (r.k === \"a\" ? r.b : r.c.length); } console.log(f({ k: \"b\", 1: 3, c: \"xy\" }));", "5")]
    public async Task ARestLeavesOutAMemberWhoseNameThePatternSpellsOtherwise(string source, string expected) =>
        await Prints(source, expected);

    [Fact]
    public async Task ARestHasNoTypeForAMemberThatThePatternTook()
    {
        var compilation = await Toolchain.CompileAsync("const o: { 1: number; b: number } = { 1: 5, b: 2 }; const { \"1\": y, ...r } = o; console.log(r[1]);");
        Assert.Null(compilation.Image);
    }

    [Theory]
    [InlineData("const xs = [1, 2]; const { 0: x } = xs; console.log(x);", 3)]
    [InlineData("const xs: [number, string] = [1, \"a\"]; const { 0: x } = xs; console.log(x);", 4)]
    public async Task APropertyPatternReadsAnArrayPosition(string source, int level)
    {
        var run = await Toolchain.RunAtLevelAsync(level == 3 ? Toolchain.Level3.Value : Toolchain.Level4.Value, source);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    // A function without a result may return `h?.f()`, whose type is `void | undefined`.
    [Theory]
    [InlineData("""const h: { f(): void } | undefined = [1].length === 1 ? { f() { console.log("f"); } } : undefined; [1].forEach(() => h?.f());""",
        "f")]
    [InlineData("""const h: { f(): void } | undefined = [1].length === 1 ? { f() { console.log("f"); } } : undefined; const k = () => h?.f(); k();""",
        "f")]
    [InlineData("""const h: { f(): void } | undefined = [1].length === 1 ? { f() { console.log("f"); } } : undefined; const k = (): void => h?.f(); k(); function g(): void { return h?.f(); } g();""",
        "f\nf")]
    [InlineData("""class A { m() { console.log("A"); } } class B { m() { console.log("B"); } } const xs: (A | B)[] = [new A(), new B()]; xs.forEach(x => x.m()); function f(x: A | B) { return x.m(); } f(xs[1]);""",
        "A\nB\nB")]
    [InlineData("""const h: { f(): void } | undefined = [1].length === 1 ? { f() { console.log("f"); } } : undefined; const k = async () => h?.f(); async function g() { return h?.f(); } async function m(): Promise<void> { return h?.f(); } await (async () => { await k(); await g(); await m(); console.log("end"); })();""",
        "f\nf\nf\nend")]
    [InlineData("""function each<T>(xs: T[], f: (x: T) => void) { for (const x of xs) f(x); } const h: { f(n: number): void } | null = [1].length === 1 ? { f(n) { console.log(n); } } : null; each([1, 2], x => h?.f(x)); each([3], x => { return h?.f(x); }); each([4], function (x) { return (h?.f(x)); });""",
        "1\n2\n3\n4")]
    [InlineData("""interface H { on?: (n: number) => void; next?: H } const h: H = { next: { on: n => console.log(n) } }; const fire = (x: H, n: number) => x.next?.on?.(n); fire(h, 3); fire({}, 4); const m = new Map<string, () => void>([["a", () => console.log("a")]]); ["a", "b"].forEach(k => m.get(k)?.()); class E { l?: () => void; fire() { return this.l?.(); } } const e = new E(); e.fire(); e.l = () => console.log("l"); e.fire();""",
        "3\na\nl")]
    [InlineData("""const h: { xs: number[] } | undefined = [1].length === 1 ? { xs: [1, 2] } : undefined; const each = (f: (n: number) => void) => h?.xs.forEach(f); each(x => console.log(x)); const id = <T>(t: T, f: ((t: T) => void) | undefined) => f?.(t); id(3, x => console.log(x)); id(3, undefined);""",
        "1\n2\n3")]
    [InlineData("""function v(): void {} const ys = [1, 2].map(() => v()); console.log(ys.length); const h: { f(): void } | undefined = [1].length === 1 ? { f() {} } : undefined; const zs = [1, 2].map(() => h?.f()); console.log(zs.length);""",
        "2\n2")]
    public async Task AnOptionalCallOfNothingIsDiscarded(string source, string expected) => await Prints(source, expected);

    // The same chain in each place that discards it, in an arrow that the program only calls (Lowerer.CalledArrows.cs), in one
    // it also uses as a value, in a generic one and in a function.
    [Theory]
    [InlineData("const go = (x: H, n: number) => CHAIN;")]
    [InlineData("const go = (x: H, n: number): void => (CHAIN);")]
    [InlineData("const go = (x: H, n: number) => void CHAIN;")]
    [InlineData("const go = (x: H, n: number) => { CHAIN; };")]
    [InlineData("const go = (x: H, n: number) => { void CHAIN; };")]
    [InlineData("const go = (x: H, n: number) => { return CHAIN; };")]
    [InlineData("const go = (x: H, n: number): void => { if (n > 0) return CHAIN; };")]
    [InlineData("const go = (x: H, n: number) => CHAIN; const held = [go]; held[0](one, 0);")]
    [InlineData("const go = <T extends H>(x: T, n: number) => CHAIN;")]
    [InlineData("function go(x: H, n: number): void { return CHAIN; }")]
    [InlineData("function go(x: H, n: number) { CHAIN; }")]
    public async Task AChainOfNothingIsDiscardedInEveryForm(string declaration)
    {
        foreach (var (chain, expected) in new[] { ("x.on?.(n)", "1"), ("x.next?.on?.(n)", "2"), ("x.next?.next?.on?.(n)", "3"), ("x.next?.next?.m(n)", "m3") })
        {
            var held = declaration.Contains("held", StringComparison.Ordinal) ? expected + " 0\n" : "";
            await Prints($$"""
                interface H { on?: (n: number) => void; next?: H; m(n: number): void }
                const make = (name: string, next?: H): H => ({ on: n => console.log(name, n), next, m(n) { console.log("m" + name, n); } });
                const one = make("1", make("2", make("3")));
                {{declaration.Replace("CHAIN", chain, StringComparison.Ordinal)}}
                go(one, 7);
                go({ m() { } }, 8);
                console.log("end");
                """, held + expected + " 7\nend");
        }
    }

    // A method that returns nothing, of a union of classes that do not share it.
    [Fact]
    public async Task ACalledArrowDiscardsAUnionMethodsResult() => await Prints(
        """class A { m() { console.log("A"); } } class B { m() { console.log("B"); } } const xs: (A | B)[] = [new A(), new B()]; const run = (x: A | B) => x.m(); run(xs[0]); run(xs[1]);""",
        "A\nB");

    // `[]` is made as one of the arrays its place takes.
    [Theory]
    [InlineData("""function f(k: number) { if (k === 0) return [1]; if (k === 1) return ["a"]; return []; } console.log(f(2).length);""",
        "0")]
    [InlineData("""const f = (k: number) => k === 0 ? [1] : k === 1 ? ["a"] : []; console.log(f(2).length);""",
        "0")]
    [InlineData("""function f(k: number): number[] | string[] { if (k === 0) return [1]; if (k === 1) return ["a"]; return []; } console.log(f(2).length);""",
        "0")]
    [InlineData("""const f = (k: number) => { if (k === 0) return [1]; if (k === 1) return ["a"]; return ([]); }; console.log(f(2).length);""",
        "0")]
    [InlineData("""const xs: number[] | string[] = []; const o: { a: number[] | string[]; b?: boolean[] | string[] | null } = { a: [], b: [] }; o.a = []; o.b = null; console.log(xs.length, o.a.length, o.b === null); function g(x: number[] | string[] = []) { return x.length; } console.log(g(), g([]), g(["a"]));""",
        "0 0 true\n0 0 1")]
    [InlineData("""class C { items: number[] | { n: number }[] = []; m(k: number) { return k > 0 ? this.items : []; } } const c = new C(); console.log(c.m(0).length, c.m(1).length); c.items = [{ n: 1 }]; console.log(c.m(1).length);""",
        "0 0\n1")]
    [InlineData("""async function f(k: number) { if (k === 0) return [1]; if (k === 1) return ["a"]; return []; } void f(2).then(r => console.log(r.length)); const m = new Map<string, number[] | string[]>([["a", []]]); m.set("b", []); console.log((m.get("b") ?? []).length, m.get("a")?.length);""",
        "0 0\n0")]
    [InlineData("""const f = (k: number): number[] | string => k === 0 ? [] : "a"; const g = (k: number): string | number[] | string[] | undefined => k === 0 ? undefined : []; const r = g(1); console.log(f(0).length, Array.isArray(r), r === undefined ? 0 : r.length);""",
        "0 true 0")]
    public async Task AnEmptyArrayIsOneOfTheArraysItsPlaceTakes(string source, string expected) => await Prints(source, expected);

    [Fact]
    public async Task AVoidResultCanBeComparedWithUndefined()
    {
        var run = await Toolchain.RunLevel4Async("""
            function f(r: void | undefined) { return r === undefined; }
            function empty(): void {}
            console.log(f(empty()), f(undefined));
            """);
        Assert.Equal((0, "true true\n"), (run.ExitCode, run.StandardOutput));
    }

    private static async Task Prints(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }
}
