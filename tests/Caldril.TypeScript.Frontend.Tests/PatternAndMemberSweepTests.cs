namespace Caldril.TypeScript.Frontend.Tests;

// The smallest programs behind the faults that a sweep of generated programs found in destructuring patterns,
// optional chains and assignments to members: each printed a wrong value, trapped wrongly or was not compiled.
public sealed class PatternAndMemberSweepTests
{
    // `[f().x] = it` calls f before it asks `it` for the next value, and its default runs after.
    [Theory]
    [InlineData("""[t("a", o).x, t("b", o).l[t("i", 1)]] = g(1, 2);""", "a,y1,b,i,y2,end 1 0,2 0")]
    [InlineData("""[t("a", o).x, ...t("b", o).r] = g(1, 2, 3);""", "a,y1,b,y2,y3,end 1 0,0 2,3")]
    [InlineData("""[t("a", o).y, (t("b", o).x) = t("d", 5)] = g(6);""", "a,y6,b,end,d 5 0,0 0")]
    [InlineData("""for ([t("a", o).x] of [g(3)]) log.push("body");""", "a,y3,end,body 3 0,0 0")]
    public async Task AnIteratorStepsAfterTheTargetIsEvaluated(string assignment, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            const log: string[] = [];
            function* g(...values: number[]): Generator<number, void, undefined> { try { for (const v of values) { log.push("y" + v); yield v; } } finally { log.push("end"); } }
            const o: { x: number; y: number; l: number[]; r: number[] } = { x: 0, y: 0, l: [0, 0], r: [0] };
            const t = <A>(name: string, value: A): A => { log.push(name); return value; };
            {{assignment}}
            console.log(log.join(), o.x, o.l.join(), o.r.join());
            """);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    // The call's own `?.` tests a property that holds a function.
    [InlineData("interface R { g?: (a: number) => number } const f = (r: R | undefined) => r?.g?.(1); console.log(f({ g: a => a }), f({}), f(undefined));", "1 undefined undefined")]
    [InlineData("class R { h: ((a: number) => number) | null = null; } const f = (r?: R) => r?.h?.(1); const r = new R(); console.log(f(r)); r.h = a => a * 2; console.log(f(r));", "undefined\n2")]
    [InlineData("interface R { g?: (a: number) => void } const f = (r: R | undefined, n: () => number) => { r?.g?.(n()); }; let k = 0; f({}, () => ++k); f({ g: a => { console.log(a); } }, () => ++k); console.log(k);", "1\n1")]
    [InlineData("class A { g?: () => number; } class B { g?: () => number; } const f = (r: A | B | undefined) => r?.g?.(); const b = new B(); b.g = () => 4; console.log(f(new A()), f(b), f(undefined));", "undefined 4 undefined")]
    [InlineData("interface R { g?: (a: number) => { x: number[] } } const f = (r: R | undefined) => r?.g?.(1).x[0]; console.log(f({ g: a => ({ x: [a] }) }), f({}));", "1 undefined")]
    // A quoted name in a chain is the member itself.
    [InlineData("interface N { m: number } interface R { n: N } const f = (r: R | undefined) => [r?.[\"n\"][\"m\"], r?.[\"n\"].m, r?.n[\"m\"]].join(); console.log(f({ n: { m: 1 } }), f(undefined));", "1,1,1 ,,")]
    [InlineData("interface N { m: number } interface R { n: N; o: N } const f = (r: R | undefined, k: \"n\" | \"o\") => r?.[k].m; console.log(f({ n: { m: 1 }, o: { m: 2 } }, \"o\"), f(undefined, \"n\"));", "2 undefined")]
    [InlineData("interface R { s: string; o?: number; z: number | null } const f = (r: R | undefined) => console.log(r?.[\"s\"].length, r?.[\"o\"], r?.[\"z\"]); f({ s: \"ab\", z: null }); f(undefined);", "2 undefined null\nundefined undefined undefined")]
    // The receiver has a type parameter's type.
    [InlineData("interface N { m: number } interface R { n: N } function f<Q extends R>(r: Q) { return [r?.n.m, r?.[\"n\"].m]; } console.log(f({ n: { m: 1 } }).join());", "1,1")]
    [InlineData("interface N { m: number } interface R { n: N } function f<Q extends R>(r: Q | undefined) { return r?.[\"n\"].m; } console.log(f({ n: { m: 2 } }), f<R>(undefined));", "2 undefined")]
    public async Task AnOptionalChainReadsEachLink(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const o = { m: 1n };", "o[\"m\"]")]
    [InlineData("class C { static m = 1n; }", "C.m")]
    [InlineData("namespace N { export let m = 1n; }", "N.m")]
    [InlineData("class C { m = 1n; } const c = new C();", "c.m")]
    [InlineData("class C { #m = 1n; get m() { return this.#m; } set m(v) { this.#m = v; } } const c = new C();", "c.m")]
    [InlineData("const l = [1n];", "l[0]")]
    [InlineData("const r: Record<string, bigint> = { m: 1n };", "r.m")]
    public async Task ABigintMemberCountsUpAndDown(string declaration, string member)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"{declaration} {member}++; ++{member}; {member}--; --{member}; {member}++; console.log(String({member}), String({member}++), String(--{member}));");
        Assert.Equal("2 2 2\n", run.StandardOutput);
    }

    // spec: TS-OBJECT-009(8). A pattern and a date have their own text, also where the static type hides it.
    [Theory]
    [InlineData("const r = /a+b/gi; console.log(r.toString(), `${/x/.toString()}!`); const l = [/a/g, /b/]; console.log(l.map(x => x.toString()).join(' '), l.at(0)?.toString());", "/a+b/gi /x/!\n/a/g /b/ /a/g")]
    [InlineData("const o: object = /a/g; console.log(o.toString());", "/a/g")]
    [InlineData("const d = new Date(0); const o: object = d; console.log(o.toString() === d.toString(), o.toString().includes('19'));", "true true")]
    public async Task APatternAndADateHaveTheirOwnText(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // spec: TS-LINK-015(1). A generic class gives its generic base a container of its own parameter. The base knows it only as T.
    [Theory]
    [InlineData("class Box<T> { constructor(public v: T) {} set(x: T): void { this.v = x; } } class Rows<V> extends Box<V[]> { constructor(v: V) { super([v]); } } class Nums extends Rows<number> { sum(): number { let n = 0; for (const x of this.v) n += x; this.v.push(4); return n + this.v.length; } } console.log(new Nums(3).sum()); const r = new Rows<number>(1); r.set([5, 6]); r.v.push(7); console.log(r.v.join());", "5\n5,6,7")]
    [InlineData("class Box<T> { constructor(public v: T) {} set(x: T): void { this.v = x; } } class Pair<K, V> extends Box<Map<K, V>> { constructor(k: K, v: V) { super(new Map<K, V>([[k, v]])); } } class Ages extends Pair<string, number> { age(): number | undefined { return this.v.get(\"a\"); } } console.log(new Ages(\"a\", 3).age(), new Pair<string, number>(\"b\", 4).v.get(\"b\"));", "3 4")]
    [InlineData("class Box<T> { constructor(public v: T) {} set(x: T): void { this.v = x; } } class Items<V> extends Box<Set<V>> { constructor(v: V) { super(new Set<V>([v])); } } class Nums extends Items<number> { has(n: number): boolean { return this.v.has(n); } } console.log(new Nums(3).has(3), new Nums(3).has(4));", "true false")]
    [InlineData("class Box<T> { constructor(public v: T) {} set(x: T): void { this.v = x; } } class Named<V> extends Box<Record<string, V>> { constructor(v: V) { super({ a: v }); } } class Nums extends Named<number> { get(): number { return (this.v[\"a\"] ?? 0) + 1; } } console.log(new Nums(3).get());", "4")]
    [InlineData("abstract class Store<T> { protected state: T; constructor(initial: T) { this.state = initial; } get(): T { return this.state; } } class MapStore<V> extends Store<Map<string, V>> { constructor() { super(new Map<string, V>()); } set(k: string, v: V): void { this.state.set(k, v); } } class Counts extends MapStore<number> { bump(k: string): number { const n = (this.state.get(k) ?? 0) + 1; this.set(k, n); return n; } } const c = new Counts(); c.bump(\"a\"); console.log(c.bump(\"a\"), c.get().size, c.get().get(\"a\"));", "2 1 2")]
    public async Task AGenericBaseHoldsAContainerOfTheDerivedParameter(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal(expected + "\n", run.StandardOutput + run.StandardError);
    }

    // spec: CMP-HIL-011(3). A union of protocols that only give items takes what one of them takes.
    [Theory]
    [InlineData("function f(x: Iterable<number> | Iterable<string>): number { let n = 0; for (const _ of x) n++; return n; } console.log(f([1, 2]), f(new Set([\"a\"])));", "2 1")]
    [InlineData("function c(it?: string): number { return new Set(it).size; } console.log(c(\"aab\"), c());", "2 0")]
    [InlineData("async function* all(xs: AsyncIterable<number> | Iterable<number>): AsyncGenerator<number, void, unknown> { yield* xs; } async function* two(): AsyncGenerator<number> { yield 1; yield 2; } for await (const v of all(two())) console.log(v); for await (const v of all(new Set([6]))) console.log(v);", "1\n2\n6")]
    public async Task AUnionOfIterablesTakesEachSource(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal(expected + "\n", run.StandardOutput + run.StandardError);
    }

    // spec: CMP-HIL-011(3). Its items are still the source's own objects.
    [Fact]
    public async Task AnItemOfAnIterableIsNotWrittenAsAnotherType()
    {
        var result = await Toolchain.CompileAsync("interface C { v: number | string } const n: { v: number } = { v: 1 }; function f(x: Iterable<C> | undefined): void { if (x) for (const c of x) c.v = \"s\"; } f(new Set([n])); console.log(n.v * 2);");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("incompatible type"));
    }

    // A nested or a loop's assignment pattern has the type of what it takes apart, not of the variables in it.
    [Theory]
    [InlineData("const o = { a: \"q\", l: [1, 2] }; let x = \"\"; let y = 0; ({ a: x, l: [, y] } = o); console.log(x, y);", "q 2")]
    [InlineData("const o = [[1, 2], [3, 4]]; let z = 0; let w = 0; [[, z], [w]] = o; console.log(z, w);", "2 3")]
    [InlineData("const o: [string, [number, boolean]][] = [[\"a\", [1, true]]]; let k = \"\"; let b = false; for ([k, [, b]] of o) console.log(k, b);", "a true")]
    [InlineData("const o: { t: [number, number?, ...number[]] } = { t: [1] }; let a: number | undefined; let r: number[] = []; ({ t: [, a, ...r] } = o); console.log(a, r.length);", "undefined 0")]
    [InlineData("function* g() { yield 1; yield 2; } for (const [a, b] of [g()]) console.log(a, b); let c = 0; let d = 0; for ([c, d] of [g()]) console.log(c, d);", "1 2\n1 2")]
    [InlineData("const l: Iterable<number>[] = [[1, 2], new Set([3, 4])]; for (const [a, b] of l) console.log(a, b);", "1 2\n3 4")]
    [InlineData("interface B { l: number[] } const o: B = { l: [1, 2] }; const p: B = { l: [3, 4] }; let z = 0; ({ l: [, z] } = (z > 3 ? p : o)); console.log(z);", "2")]
    [InlineData("interface B { l: number[] } const o: B | undefined = [{ l: [1, 2] }].at(0); let z = 0; ({ l: [, z] } = o ?? { l: [5, 6] }); console.log(z);", "2")]
    [InlineData("let a = 0; const l = [4, 5]; ({ s: [a] } = { s: new Set([3]) }); console.log(a); ({ s: [, a] } = { s: l }); console.log(a);", "3\n5")]
    [InlineData("let a = 0; let r: number[] = []; ({ q: [a, ...r] } = { q: [7, 8, 9] }); [a, r] = [a, []]; console.log(a, r.length);", "7 0")]
    public async Task ANestedPatternTakesItsSourceApart(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const [a, b, c = 5] = new Set([1, 2]); console.log(a, b, c);", "1 2 5")]
    [InlineData("const m = new Map([[\"a\", 1], [\"b\", 2], [\"c\", 3]]); const [, [k, v], ...r] = m; console.log(k, v, r.length, r[0][0]);", "b 2 1 c")]
    [InlineData("function f([a = \"none\"]: ReadonlySet<string>) { return a; } console.log(f(new Set()), f(new Set([\"x\"])));", "none x")]
    [InlineData("function f<K, V>(m: Map<K, V>): V { const [[, v]] = m; return v; } console.log(f(new Map([[\"x\", true]])));", "true")]
    [InlineData("const { s: [{ n }] } = { s: new Set([{ n: 1 }]) }; for (const [a] of [new Set([2])]) console.log(n, a);", "1 2")]
    [InlineData("class C { x = 0; s = new Set([3]); f() { [this.x] = this.s; } } const c = new C(); c.f(); console.log(c.x);", "3")]
    [InlineData("const s = new Set([1]); let a = 0; const w = ([a] = s); let b = 0; const o = { s }; const v = ({ s: [b] } = o); console.log(a, w.size, b, v === o);", "1 1 1 true")]
    // The cursor is live: a target that adds to the set is seen by the next element.
    [InlineData("const s = new Set([1]); const l = [0, 0]; [l[(s.add(5), 0)], l[1]] = s; console.log(l.join());", "1,5")]
    public async Task AnArrayPatternTakesASetOrAMapApart(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // `[]` in a function without an annotation holds what its context, or its other returns, say.
    [Theory]
    [InlineData("interface R { f(a: number): string[] } const r: R = { f(a) { return []; } }; const l = r.f(1); l.push(\"a\"); console.log(l.join());", "a")]
    [InlineData("interface R { f(): { l: number[] } } const r: R = { f() { return { l: [] }; } }; const o = r.f(); o.l.push(1); console.log(o.l.length);", "1")]
    [InlineData("interface R { f(): Promise<number[]> } const r: R = { async f() { return []; } }; void r.f().then(l => console.log(l.length));", "0")]
    [InlineData("interface R<T> { f(a: T): T[] } function mk<T>(): R<T> { return { f(a) { return []; } }; } console.log(mk<number>().f(1).length);", "0")]
    [InlineData("function f(a: number) { if (a > 0) return [a]; return []; } const l = f(0); l.push(4); console.log(l.join(), f(1).join());", "4 1")]
    [InlineData("function f(a: number) { if (a === 1) return null; if (a > 0) return [{ a }]; return []; } console.log(f(0)?.length, f(1) === null, f(2)?.[0].a);", "0 true 2")]
    [InlineData("const f = async (a: boolean) => { if (a) { return [\"x\"]; } return []; }; void f(false).then(l => { l.push(\"y\"); console.log(l.join()); });", "y")]
    [InlineData("class C { n = 0; get f() { if (this.n > 0) return [\"a\"]; return []; } } const l = new C().f; l.push(\"b\"); console.log(l.join());", "b")]
    // spec: CMP-HIL-009(3). An async function promises the list that its place asks for.
    [InlineData("type F = () => Promise<string[]>; const f: F = async () => []; const l = await f(); l.push(\"a\"); console.log(l.join());", "a")]
    [InlineData("class K { load: () => Promise<string[] | null> = async () => []; } const l = await new K().load(); l?.push(\"z\"); console.log(l?.join());", "z")]
    [InlineData("function run<T>(f: () => Promise<T[]>): Promise<T[]> { return f(); } const l = await run<number>(async () => []); l.push(1); console.log(l.length);", "1")]
    public async Task AnEmptyArrayTakesTheTypeOfTheResult(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function f() { return []; } console.log(f().length);", "0")]
    [InlineData("const f = () => []; console.log(f().length);", "0")]
    [InlineData("class C { items = []; } console.log(new C().items.length);", "0")]
    [InlineData("function f(items = []) { return items.length; } console.log(f());", "0")]
    [InlineData("class C { \"\"() { return 3; } } console.log(new C()[\"\"]());", "3")]
    [InlineData("const items = [1, 2]; const { length, 0: first = 0 } = items; console.log(length, first);", "2 1")]
    public async Task EmptyNamesAndInferredArraysKeepTheirValues(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("(number | string)[]", "[1, \"a\"]", "join(\"-\")", "1-a")]
    [InlineData("number[][]", "[[1], [2, 3]]", "flat().join()", "1,2,3")]
    [InlineData("number[]", "[1, 2, 3]", "filter(v => v !== 2).join()", "1,3")]
    [InlineData("number[]", "[1, 2]", "flatMap(v => [v, v]).join()", "1,1,2,2")]
    [InlineData("number[]", "[1, 2]", "flatMap(v => v + 1).join()", "2,3")]
    [InlineData("string[]", "[\"b\", \"a\"]", "toSorted().join()", "a,b")]
    [InlineData("[number, string]", "[1, \"a\"]", "length", "2")]
    public async Task AMethodRunsAfterAnOptionalLink(string type, string value, string member, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"interface H {{ xs: {type} }} function f(h?: H) {{ return h?.xs.{member}; }} " +
            $"function g(h: {{ xs?: {type} }}) {{ return h.xs?.{member}; }} console.log(f({{ xs: {value} }}), f(), g({{ xs: {value} }}), g({{}}));");
        Assert.Equal($"{expected} undefined {expected} undefined\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("number[]", "[2, 10]", "sort().join()", "10,2")]
    [InlineData("(number | string)[]", "[2, '10']", "toSorted().join()", "10,2")]
    [InlineData("number[][]", "[[1], [2]]", "flat(Infinity).join()", "1,2")]
    [InlineData("{ k: number }[]", "[{ k: 1 }]", "join()", "[object Object]")]
    public async Task AnOptionalLinkPreservesTheMethodResult(string type, string values, string call, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface H { xs: {{type}} }
            function direct(h: H) { return h.xs.{{call}}; }
            function optional(h?: H) { return h?.xs.{{call}}; }
            const h: H = { xs: {{values}} };
            console.log(direct(h), optional(h), optional());
            """);
        Assert.Equal((0, $"{expected} {expected} undefined\n"), (run.ExitCode, run.StandardOutput));
    }

    // A literal in a literal that is spread as its own type is made as its own type too.
    [Theory]
    [InlineData("b: number | string", "b: 1, ...{ ...(c ? { b: \"r\" } : {}) }", "o.b", "r")]
    [InlineData("b: number | string", "b: 1, ...{ ...(c && { b: \"r\" }) }", "o.b", "r")]
    [InlineData("b: number | string", "b: 1, ...{ ...{ ...(c ? { b: \"r\" } : {}) } }", "o.b", "r")]
    [InlineData("b: number | string; d?: number", "b: 1, ...{ d: 2, ...(c ? { b: \"r\" } : {}) }", "o.b, o.d", "r 2")]
    [InlineData("b: number | string", "b: 1, ...{ ...(!c ? { b: \"r\" } : {}) }", "o.b", "1")]
    [InlineData("b: string | null", "b: \"a\", ...{ ...(c ? { b: null } : {}) }", "o.b", "null")]
    [InlineData("b: \"x\" | \"y\"", "b: \"x\", ...{ ...(c ? { b: \"y\" } : {}) }", "o.b", "y")]
    public async Task ASpreadInASpreadLiteralKeepsItsOwnType(string members, string literal, string read, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"const c = [1].length > 0; const o: {{ {members} }} = {{ {literal} }}; console.log({read});");
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // The right side of an object assignment pattern that is a choice is an object of its own type, not the targets'.
    [Theory]
    [InlineData("({ k, s } = v ?? mk());", "1 undefined")]
    [InlineData("({ k, s } = k === 0 ? mk() : mk());", "1 undefined")]
    [InlineData("({ k, s } = v ?? { k: 3 });", "3 undefined")]
    [InlineData("({ k, s } = k === 0 ? { k: 4, s: \"a\" } : { k: 2, s: undefined });", "4 a")]
    [InlineData("({ k, s = \"d\" } = v ?? mk());", "1 d")]
    [InlineData("({ i: { k, s } } = w ?? { i: mk() });", "1 undefined")]
    public async Task AnObjectPatternTakesAChosenObjectApart(string statement, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, "interface O { k: number; s?: string } function mk(): O { return { k: 1 }; } let v: O | undefined; let w: { i: O } | undefined; " +
            $"let k = 0; let s: string | undefined; {statement} console.log(k, s);");
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    // A default takes the place of an element that is undefined, whatever the annotation says of the elements.
    [Theory]
    [InlineData("const [z = 3]: (number | undefined)[] = [undefined]; console.log(z);", "3")]
    [InlineData("const u: (number | undefined)[] = [undefined, 5]; const [z = 3, y = 4]: (number | undefined)[] = u; console.log(z, y);", "3 5")]
    [InlineData("const [z = 3]: [number | undefined] = [undefined]; console.log(z);", "3")]
    [InlineData("const [z = \"d\"]: (string | null | undefined)[] = [null]; console.log(z);", "null")]
    public async Task AnAnnotatedPatternsDefaultReplacesUndefined(string source, string expected) =>
        Assert.Equal(expected + "\n", (await Toolchain.CompileAndRunAsync(source)).StandardOutput);

    // A variable that was just made undefined has no elements to read or to copy.
    [Theory]
    [InlineData("let v: number[] | undefined = [7]; v = undefined; console.log(v?.[0]);", "undefined")]
    [InlineData("let v: string | undefined = \"a\"; v = undefined; console.log(v?.[0]);", "undefined")]
    [InlineData("let v: number[] | undefined = [7]; v = undefined; console.log([0, ...(v ?? [])].join());", "0")]
    [InlineData("let v: number[] | undefined = [7]; v = undefined; const f = (...n: number[]) => n.length; console.log(f(...(v ?? [])));", "0")]
    [InlineData("const h: { v: number[] | undefined } = { v: undefined }; h.v = undefined; if (h.v == null) { console.log(\"n\"); } else { console.log([0, ...(h.v ?? [])].join()); }", "n")]
    [InlineData("const h: { v: number[] | undefined } = { v: undefined }; h.v = undefined; if (h.v != null) { console.log([0, ...h.v].length); } console.log(\"e\");", "e")]
    [InlineData("console.log([...[]].length, [1, ...[]].length);", "0 1")]
    public async Task AnUndefinedVariableHasNoElements(string source, string expected) =>
        Assert.Equal(expected + "\n", (await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source)).StandardOutput);

    // TypeScript gives `never` to a member that a test before the read rules out. Code there compiles.
    [Theory]
    [InlineData("string", "\"a\"", "console.log(show(h.v ?? \"n\"));")]
    [InlineData("string", "\"a\"", "console.log(show(h.v != null ? h.v : \"n\"));")]
    [InlineData("string", "\"a\"", "const f = (x: string | undefined) => x; console.log(f(h.v), [h.v].length);")]
    [InlineData("number[]", "[1]", "const f = (x: number[] | undefined) => x; f(h.v); console.log(typeof h.v);")]
    [InlineData("{ k: number }", "{ k: 1 }", "const { k } = h.v ?? { k: 2 }; console.log(k);")]
    [InlineData("{ k: number }", "{ k: 1 }", "let k = 0; ({ k } = h.v ?? { k: 2 }); console.log(k);")]
    public async Task AReadThatATestRulesOutCompiles(string type, string value, string statement)
    {
        foreach (var (declared, written) in ((string, string)[])[("{ v: T }", "h.v"), ("Record<string, T>", "h[\"a\"]")])
        {
            var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $"type T = {type} | undefined; function show(x: string | undefined): string {{ return x ?? \"u\"; }} " +
                $"const h: {declared} = {(written == "h.v" ? $"{{ v: {value} }}" : "{}")}; {written} = {value}; if ({written} == null) {{ {statement.Replace("h.v", written, StringComparison.Ordinal)} }} console.log(\"end\");");
            Assert.Equal("end\n", run.StandardOutput);
        }
    }
}
