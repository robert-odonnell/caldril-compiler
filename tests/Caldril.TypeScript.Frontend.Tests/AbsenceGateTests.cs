using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Comparisons with null and undefined (Profiling/Detectors/AbsentComparisons.cs), and the operations that
// tell the two apart.
public sealed class AbsenceGateTests
{
    private static async Task<Diagnostic[]> ErrorsAsync(string source) =>
        [.. (await Toolchain.CompileAsync(source)).Diagnostics.Items.Where(static d => d.IsError)];

    [Theory]
    [InlineData("function f(x: string): boolean { return x === undefined; } console.log(f('a'));", "false")]
    [InlineData("function f(x: string): boolean { return x !== null; } console.log(f('x'));", "true")]
    [InlineData("function f(x: string | null): boolean { return x === undefined; } console.log(f(null));", "false")]
    [InlineData("function f(x: string | undefined): boolean { return null !== x; } console.log(f(undefined));", "true")]
    [InlineData("function f(x: { a?: number }): boolean { return x.a === null; } console.log(f({}));", "false")]
    [InlineData("function f(d: Record<string, number>, k: string): boolean { return d[k] === null; } console.log(f({},'a'));", "false")]
    [InlineData("function f(d: Record<string, string>): boolean { const v = d.a?.trim(); return v === undefined; } console.log(f({}));", "true")]
    [InlineData("function f(d: Record<string, number>, k: string): boolean { const v = d[k]; return v === undefined; } console.log(f({a: 1},'a'));", "false")]
    [InlineData("function f(a: number[]): boolean { return a[3] === null; } console.log(f([]));", "false")]
    [InlineData("function f(a: number[]): boolean { return a.pop() === null; } console.log(f([]));", "false")]
    [InlineData("function f(m: RegExpMatchArray): boolean { return m[1] === null; } const m = 'a'.match(/a/); if (m) console.log(f(m));", "false")]
    [InlineData("function f(m: RegExpMatchArray): boolean { return (m[1] ?? null) === undefined; } const m = 'a'.match(/a/); if (m) console.log(f(m));", "false")]
    [InlineData("function f(x: number): number { switch (x) { case undefined: return 1; default: return 2; } } console.log(f(0));", "2")]
    public async Task AStrictComparisonWithAnAbsentValueTestsTheOperand(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // null and undefined are told apart: each line prints what JavaScript prints.
    [Theory]
    [InlineData("""
        function a(x: string | null | undefined): boolean { return x === null; }
        function b(x: unknown): boolean { return x === undefined; }
        function c(x: unknown, log: () => boolean): boolean { return x === null || log() || x === undefined; }
        let logged = 0;
        const log = () => { logged++; return false; };
        console.log(a(null), a(undefined), a("null"), b(null), b(undefined), b(0));
        console.log(c(null, log), logged, c(undefined, log), logged, c(1, log));
        """, "true false false false true false\ntrue 0 true 1 false")]
    [InlineData("""
        const d: Record<string, number | null | undefined> = { a: null, b: undefined, c: 1 };
        function there(k: string): boolean { return d[k] !== undefined; }
        console.log(there("a"), there("b"), there("c"), there("d"), d["a"] === null, d["d"] === null);
        const e: Record<string, number | null> = { a: null };
        const xs: (number | null)[] = [null];
        console.log(e["a"] === undefined, e["b"] === undefined, e["a"] !== undefined, xs[0] === undefined, xs[1] === undefined);
        """, "true false true false true false\nfalse true true false true")]
    [InlineData("""
        function a(x: string | null, y: string | undefined): boolean { return x === y; }
        function b(x: unknown, y: string | undefined): boolean { return x !== y; }
        console.log(a(null, undefined), a("s", "s"), a("s", undefined), b(null, undefined), b(undefined, undefined), b("s", "s"));
        """, "false true false true false false")]
    [InlineData("""
        function f(x: string | null | undefined): number { switch (x) { case null: return 1; case undefined: return 2; case "a": return 3; default: return 4; } }
        function g(x: unknown): number { switch (x) { case undefined: return 1; case 0: return 2; case null: return 3; default: return 4; } }
        console.log(f(null), f(undefined), f("a"), f("b"), g(null), g(undefined), g(0), g([1]));
        """, "1 2 3 4 3 1 2 4")]
    // Through a type parameter, a field, a call and a stored null.
    [InlineData("""
        function isNull<T>(x: T): boolean { return x === null; }
        function isMissing<T>(x: T): boolean { return undefined === x; }
        console.log(isNull(null), isNull(undefined), isNull(0), isMissing(null), isMissing(undefined), isMissing(""));
        const m = new Map<string, number | null>([["a", null]]);
        console.log(m.get("a") === undefined, m.get("a") === null, m.get("b") === undefined, m.get("b") === null);
        const o: { a?: { b: number | null } | null } = { a: { b: null } };
        console.log(o.a?.b === null, o.a?.b === undefined, o.a === null, /b/.exec("a") === null);
        """, "true false false false true false\nfalse true true false\ntrue false false true")]
    [InlineData("""
        function narrow(x: number | null | undefined): string {
          if (x === null) return "null";
          if (x === undefined) return "undefined";
          return (x + 1).toFixed(0);
        }
        console.log(narrow(null), narrow(undefined), narrow(1));
        """, "null undefined 2")]
    // typeof null is "object", whatever else the type has.
    [InlineData("""
        function isObject(x: unknown): boolean { return typeof x === "object"; }
        function notObject(x: unknown): boolean { return "object" !== typeof x; }
        function kind(x: unknown): number { switch (typeof x) { case "object": return 1; case "undefined": return 2; default: return 3; } }
        function text(x: unknown): string { return "a " + typeof x; }
        function wide<T>(x: T | null): string { return typeof x; }
        function both(x: { a: number } | string | null | undefined): string { return [typeof x, typeof x === "object", typeof x === "undefined"].join(); }
        console.log(isObject(null), isObject(undefined), isObject([1]), isObject(1), notObject(null), notObject(undefined));
        console.log(kind(null), kind(undefined), kind([1]), kind(""), text(null), text(undefined));
        console.log(wide(null), wide<number | undefined>(undefined), wide(1), both(null), both(undefined), both("s"), both({ a: 1 }));
        """, "true false true false false true\n1 2 1 3 a object a undefined\nobject undefined number object,true,false undefined,false,true string,false,false object,true,false")]
    [InlineData("""
        function first(j: JsonObject): string { const t = typeof j["a"]; return t; }
        function known(j: JsonObject): boolean { let t = typeof j["a"]; return t === "string" || t === "object"; }
        function keyed(j: JsonObject, k: string): boolean { return typeof j[k + "1"] === "object"; }
        console.log(first({ a: null }), first({}), first({ a: 1 }), known({ a: null }), known({}), keyed({ b1: null }, "b"), keyed({}, "b"));
        """, "object undefined number true false true false")]
    // A default stands for undefined and not for null.
    [InlineData("""
        interface O { a?: number | null }
        function a(x: number | null = 3): number | null { return x; }
        function b({ a = 3 }: O): number | null { return a; }
        function c(o: O): number | null { const { a: b = 3 } = o; return b; }
        function d(o: (number | null)[]): number | null { const [b = 3] = o; return b; }
        function e(o: O): number | null { let a: number | null = 1; ({ a = 3 } = o); return a; }
        function f(o: O): number | null { let b: number | null = 1; ({ a: b = 3 } = o); return b; }
        function g(o: (number | null)[]): number | null { let b: number | null = 1; [b = 3] = o; return b; }
        console.log(a(null), a(undefined), a(), a(1), d([null]), d([]), d([1]), g([null]), g([]), g([1]));
        for (const h of [b, c, e, f]) console.log(h({ a: null }), h({ a: undefined }), h({}), h({ a: 1 }));
        """, "null 3 3 1 null 3 1 null 3 1\nnull 3 3 1\nnull 3 3 1\nnull 3 3 1\nnull 3 3 1")]
    [InlineData("""
        class P { constructor(readonly x: string | null = "d", readonly y: number | null | undefined = 2) { } }
        const f = (x: string | null = "d", ...rest: number[]) => `${x} ${rest.length}`;
        function* g(x: string | null = "d") { yield x; }
        async function h({ x = "d" }: { x?: string | null } = {}): Promise<string | null> { return x; }
        function t<T>(x: T | null, y: T | null = x): T | null { return y; }
        const p = new P(null, null), q = new P(undefined), [m = 5, [n = 6] = [7]]: [(number | null)?, (number | null)[]?] = [null];
        console.log(p.x, p.y === null, q.x, q.y ?? 0, f(null, 1), f(), [...g(null)][0], [...g()][0], t(1, null), t(1), m, n);
        await h({ x: null }).then(x => { console.log(x); return h(); }).then(x => { console.log(x); });
        """, "null true d 2 null 1 d 0 null d null 1 null 7\nnull\nd")]
    // The text of a value is its own, whatever else its type has.
    [InlineData("""
        class P { toString(): string { return "p"; } }
        function texts(x: number | null | undefined): string { let s = "a"; s += x; return `${x} ${String(x)} ${"b" + x} ${x + "c"} ${s}`; }
        function object(x: P | string | null | undefined): string { return `${x instanceof P ? x.toString() : x} ${String(x)}`; }
        function bound<T extends string | null | undefined>(x: T): string { return `${x instanceof P ? x.toString() : x} ${String(x)}`; }
        function g(f: (x: number | null) => string): string { return f(null) + f(1); }
        function h(f: (x: number | null | undefined) => string): string { return f(null) + f(undefined); }
        const text = String;
        console.log(texts(null)); console.log(texts(undefined)); console.log(texts(2));
        console.log(object(null), object(undefined), object(new P()), bound(null), bound(undefined), bound("t"));
        console.log(g(String), h(String), h(text), text(null), text(undefined));
        """, "null null bnull nullc anull\nundefined undefined bundefined undefinedc aundefined\n2 2 b2 2c a2\nnull null undefined undefined p p null null undefined undefined t t\nnull1 nullundefined nullundefined null undefined")]
    [InlineData("""
        class P { toString(): string { return "p"; } }
        class Q<T> { constructor(readonly v: T) {} toString(): string { return "q"; } }
        const xs: (number | null | undefined)[] = [1, null, undefined];
        const ps: (P | null | undefined)[] = [null, new P(), undefined], qs: (Q<number> | null | undefined)[] = [undefined, null, new Q(1)];
        const pair: [number | null | undefined, string | null | undefined] = [null, undefined];
        const d: Record<string, number | null | undefined> = { a: null };
        console.log(...xs, "|", ...pair, null, undefined, d.a, d.b, void 0);
        console.log(null, ...pair); console.error("x", ...new Set<number | null | undefined>([undefined, null]));
        console.log(xs.map(String).join(), ps.map(String).join(), qs.map(String).join(), xs.join());
        console.log(xs.map(x => `${x}`).join(), `${null} ${undefined}`, "" + null + undefined);
        """, "1 null undefined | null undefined null undefined null undefined undefined\nnull null undefined\n1,null,undefined null,p,undefined undefined,null,q 1,,\n1,null,undefined null undefined nullundefined")]
    // Keys and elements.
    [InlineData("""
        type Key = string | null | undefined;
        const m = new Map<Key, number>([[undefined, 1]]);
        function has(k: string | null): boolean { return m.has(k); }
        console.log(has(null), m.has(undefined), m.get(null) ?? 0, m.size);
        m.set(null, 2); m.set(null, 3);
        console.log(has(null), m.get(null), m.get(undefined), m.size, m.delete(undefined), m.size, m.has(null), [...m.keys()][0] === null);
        const s = new Set<number | null | undefined>([1, null, undefined, null]);
        console.log(s.size, s.has(null), s.has(undefined), s.delete(null), s.has(null), s.has(undefined), new Set<number | null | undefined>([1, null]).has(undefined));
        """, "false true 0 1\ntrue 3 1 2 true 1 true true\n3 true true true false true false")]
    [InlineData("""
        type Item = number | null | undefined;
        function includes(a: Item[], k: number | null): boolean { return a.includes(k); }
        function index(a: Item[], k: number | undefined): number { return a.indexOf(k); }
        function last(a: Item[], k: number | undefined): number { return a.lastIndexOf(k); }
        const a: Item[] = [undefined, null, 1, undefined, null];
        console.log(includes([undefined], null), includes(a, null), index([null], undefined), index(a, undefined), last([null], undefined), last(a, undefined));
        console.log(a.indexOf(null), a.lastIndexOf(null), index(a, 1), includes(a, 2));
        const u: unknown[] = [null, "x"];
        const w: (string | null | undefined)[] = [null, "x"];
        console.log(u.includes(undefined), u.indexOf(null), w.includes(undefined), w.indexOf(null), w.indexOf("x"));
        """, "false true -1 0 -1 3\n1 4 2 false\nfalse 0 false 0 1")]
    [InlineData("""
        class Index<K, V> {
          private readonly map = new Map<K, V>();
          private readonly seen = new Set<K>();
          add(k: K, v: V): void { this.map.set(k, v); this.seen.add(k); }
          find(k: K): V | undefined { return this.map.get(k); }
          count(): number { return this.seen.size; }
        }
        const i = new Index<string | null | undefined, string | null>();
        i.add(null, "null"); i.add(undefined, null); i.add("a", "a"); i.add(null, "again");
        console.log(i.find(null), i.find(undefined) === null, i.find("b") === undefined, i.count());
        """, "again true true 3")]
    public async Task NullAndUndefinedAreToldApart(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.TrimEnd().ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task OtherCoercingComparisonsStayRefused()
    {
        var error = Assert.Single(await ErrorsAsync("function f(x: number | string): boolean { return x == 1; }"));
        Assert.Contains("Loose equality (`==` or `!=`) is not in Caldril at level 4. Use === or !==.", error.Message, StringComparison.Ordinal);
    }

    // The checker narrows as TypeScript does: a strict comparison removes one absent value.
    [Fact]
    public async Task ACrossedComparisonDoesNotNarrow() =>
        Assert.Contains(await ErrorsAsync("function f(x: number | null): number { if (x !== undefined) return x + 1; return 0; }"),
            static e => e.Code == DiagnosticCode.TypeCheckError);

    // Every line prints what JavaScript prints.
    [Theory]
    [InlineData("""
        function f(x: number | null | undefined): string { return x == null ? "none" : `has ${x}`; }
        function g(x: string | undefined): number { if (x != undefined) return x.length; return -1; }
        console.log(f(0), f(null), f(undefined), g(""), g(undefined));
        """, "has 0 none none 0 -1")]
    [InlineData("""
        function f(x: number, y: string | null): boolean { return x == null || null != y; }
        function id<T>(x: T): boolean { return x == null; }
        console.log(f(1, "a"), f(1, null), id(1), id("a"), id(null), id(undefined));
        """, "true false false false true true")]
    [InlineData("""
        let calls = 0;
        function next(): number { calls++; return calls; }
        console.log(next() == null, next() != null, calls);
        """, "false true 2")]
    [InlineData("""
        let held: string | null = "a";
        function clear(): void { held = null; }
        function f(): boolean { held = "b"; clear(); return held == null; }
        console.log(f());
        """, "true")]
    [InlineData("""
        function a(x: unknown): boolean { return x === null || x === undefined; }
        function b(x: unknown): boolean { return x !== undefined && x !== null; }
        function c(x: number | null | undefined): boolean { return typeof x === "undefined" || x === null; }
        console.log(a(null), a(undefined), a(1), b(null), b(undefined), b(1), c(null), c(undefined), c(1));
        """, "true true false false false true true true false")]
    [InlineData("""
        function a(x: unknown): boolean { return typeof x === "object" && x !== null; }
        function b(x: unknown): boolean { return typeof x !== "object" || x === null; }
        function c(x: unknown): boolean { return x === null || typeof x !== "object"; }
        console.log(a(null), a(undefined), a([1]), b(null), b(undefined), b([1]), c(null), c(undefined), c([1]));
        """, "false false true true true false true true false")]
    [InlineData("""
        function kind(x: unknown): string {
          switch (typeof x) { case "string": return "s"; case "number": return "n"; default: return "other"; }
        }
        console.log(kind("a"), kind(1), kind(null), kind(undefined));
        """, "s n other other")]
    // An object remembers which optional members it has, so a null one is not a missing one.
    [InlineData("""
        interface O { v?: number | null }
        function merge(a: { v: number | null }, b: O): number | null { return { ...a, ...b }.v ?? null; }
        function has(o: O): boolean { return "v" in o; }
        console.log(merge({ v: 1 }, { v: null }) == null, merge({ v: 1 }, {}) == null, has({ v: null }), has({}));
        """, "true false true false")]
    // A match's group that took no part is undefined where the read tests for it.
    [InlineData("""
        const m = "a".match(/(a)(b)?/)!;
        console.log(m[2] === undefined, m[2] !== undefined, m[1] === undefined, m[2] == null, m[1] != null, m[2] != undefined);
        console.log(m[2]?.length === undefined, m[2]?.length == null, m[1]?.length == null, m[2] ?? "none");
        """, "true false false true true false\ntrue true false none")]
    // A spread writes each absent value as its own type says, and so does a group's default of null.
    [InlineData("""
        const xs: (number | null)[] = [1, null], ys: (string | undefined)[] = ["a", undefined], pair: [string | null, number | undefined] = [null, undefined];
        const m = "a".match(/(a)(b)?/)!;
        console.log("x", ...xs, null, ...ys);
        console.log(...new Set<number | null>([null, 2]), ...pair);
        console.log(m[2] ?? null, m[2]?.length);
        """, "x 1 null null a undefined\nnull 2 null undefined\nnull undefined")]
    // A value narrowed by an assignment keeps the absent value that its declaration has.
    [InlineData("""
        const points: Record<string, number | undefined> = {};
        points.a = 1;
        const a = points.a;
        const row: (number | undefined)[] = [undefined];
        row[0] = 2;
        let n: number | null = null;
        n = 3;
        console.log(a === undefined, points.a !== undefined, row[0] === undefined, n === null);
        """, "false true false false")]
    // A type parameter keeps its own values after a test of one absent value.
    [InlineData("""
        function or<A>(a: A | undefined, x: A): A { return a === undefined ? x : a; }
        function rest<T>(x: T): T | string { if (x === null) return "none"; return x; }
        function kind(x: unknown): string { return "a " + typeof x; }
        console.log(or<number>(undefined, 5), or<number>(3, 5), rest(1), rest<string | null | undefined>(null), kind(1), kind([1]));
        """, "5 3 1 none a number a object")]
    // pop and shift give undefined for an empty array.
    [InlineData("""
        const numbers = [1, 2, 3];
        const words = ["a", "b"];
        const loose: (string | undefined)[] = [undefined, "x"];
        const none: string[] = [];
        numbers.pop();
        console.log(numbers.pop(), numbers.shift(), numbers.pop(), numbers.shift(), numbers.length);
        console.log(words.shift()!, (words.pop())!, words.pop() ?? "empty", words.shift()?.length);
        console.log(loose.pop(), loose.pop() === undefined, loose.length, none.pop() === undefined);
        const pairs: [string, number][] = [["k", 1]];
        const [key, value] = pairs.pop()!;
        console.log(key, value, pairs.shift() === undefined);
        """, "2 1 undefined undefined 0\na b empty undefined\nx true 0 true\nk 1 true")]
    [InlineData("""
        class Stack<T> {
          private readonly items: T[] = [];
          push(x: T): void { this.items.push(x); }
          pop(): T | undefined { return this.items.pop(); }
          first(): T { return this.items.shift()!; }
        }
        const s = new Stack<number>();
        s.push(1); s.push(2); s.push(3);
        const maybe: number[] | undefined = [7];
        console.log(s.pop(), s.first(), s.pop(), s.pop(), maybe?.pop()!, maybe?.pop());
        """, "3 1 2 undefined 7 undefined")]
    [InlineData("""
        const queue = [1, 2];
        let sum = 0;
        while (queue.length > 0) { const n = queue.shift(); if (n === undefined) break; sum += n; }
        console.log(sum);
        """, "3")]
    [InlineData("""
        function same(actual: number | null | undefined, expected: number | null | undefined): string {
          return actual === expected ? "ok" : `expected ${expected}, got ${actual}`;
        }
        console.log(same(1, 1), same(1, 2), same(undefined, 3));
        """, "ok expected 2, got 1 expected 3, got undefined")]
    [InlineData("""
        function f(x: number | null): string { return `${x ?? "null"} ${String(x ?? "null")}`; }
        const xs: (number | null)[] = [1, null, 2];
        console.log(f(null), f(1), xs.join("-"), xs.includes(null), xs.indexOf(null));
        """, "null null 1 1 1--2 true 1")]
    [InlineData("""
        function f(x: number | null = null, y: number = 4): number { return (x ?? 10) + y; }
        const { a = 7 }: { a?: number } = {};
        console.log(f(), f(1), f(null, 1), a);
        """, "14 5 11 7")]
    // The text and typeof of a value whose type has null and not undefined.
    [InlineData("""
        class P { toString(): string { return "p"; } }
        const text = String;
        function texts(x: number | null): string { let s = "a"; s += x; return `${x} ${String(x)} ${text(x)} ${"b" + x} ${x + "c"} ${s}`; }
        function object(x: P | string | null): string { return `${x instanceof P ? x.toString() : x} ${String(x)}`; }
        function bound<T extends string | null>(x: T): string { return `${x}`; }
        function both(x: number | null | undefined): string { return `${x}`; }
        console.log(texts(null)); console.log(texts(2));
        console.log(object(null), object(new P()), bound(null), bound("t"), both(undefined), null, `${null}`);
        const xs: (number | null)[] = [1, null];
        const ps: (P | null)[] = [null, new P()];
        const pair: [number, number | null] = [1, null];
        console.log(xs.map(String).join(), ps.map(String).join(), xs[1], ...pair);
        """, "null null null bnull nullc anull\n2 2 2 b2 2c a2\nnull null p p null t undefined null null\n1,null null,p null 1 null")]
    [InlineData("""
        function kind(x: number | string | null): string { return typeof x; }
        function tests(x: { a: number } | string | null): string {
          return [typeof x === "object", typeof x !== "object", typeof x === "undefined", "undefined" !== typeof x, typeof x === "string"].join();
        }
        function pick(x: { a: number } | string | null): string {
          if (typeof x === "object") return x === null ? "null" : `a${x.a}`;
          return x.toUpperCase();
        }
        function choose(x: number | null): string {
          switch (typeof x) { case "object": return "absent"; case "number": return "n" + x; default: return "?"; }
        }
        function bound<T extends string | null>(x: T): boolean { return typeof x === "object"; }
        let calls = 0;
        function next(): number | null { calls++; return null; }
        console.log(kind(null), kind(1), kind("s"), typeof null);
        console.log(tests(null), tests({ a: 1 }), tests("s"));
        console.log(pick(null), pick({ a: 2 }), pick("s"), choose(null), choose(3), bound(null), bound("s"));
        console.log(typeof next() === "object", typeof next() === "undefined", typeof next(), calls);
        """, "object number string object\ntrue,false,false,true,false true,false,false,true,false false,true,false,true,true\nnull a2 S absent n3 true false\ntrue false object 3")]
    [InlineData("""
        const seen = new Set<unknown>();
        const key = [1];
        seen.add(key); seen.add("a");
        const m = new Map<string | null, number>([[null, 1], ["b", 2]]);
        console.log(seen.has(key), seen.has("b"), m.get(null) ?? 0, m.size);
        """, "true false 1 2")]
    [InlineData("""
        function f(a: { v: number | null; w: number }, b: { v?: number | null }, v: number | null): number { const r = { ...a, ...b, v }; return (r.v ?? 0) + r.w; }
        console.log(f({ v: 1, w: 2 }, { v: null }, 9));
        console.log(JSON.stringify({ a: null, b: [1, null] }));
        """, "11\n{\"a\":null,\"b\":[1,null]}")]
    public async Task AnAcceptedOperationAnswersAsJavaScriptDoes(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.TrimEnd().ReplaceLineEndings("\n"));
    }

    // `pop()!` and `shift()!` trap on an empty array, and on a removed element that is absent.
    [Theory]
    [InlineData("const a: number[] = []; a.pop()!;", "25: expected a value of type number")]
    [InlineData("const a: string[] = []; console.log(a.shift()!);", "37: expected a value of type string")]
    [InlineData("const a: (string | undefined)[] = [\"a\", undefined]; console.log(a.pop()!);", "65: expected a value of type string")]
    public async Task ARequiredElementThatIsNotThereTraps(string body, string error)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            "console.log(\"before\");\n" + body + "\nconsole.log(\"after\");", expectedTrap: "TypeMismatch");
        Assert.Equal("before\n", run.StandardOutput);
        Assert.NotEqual(0, run.ExitCode);
        Assert.DoesNotContain("after", run.StandardOutput, StringComparison.Ordinal);
        Assert.Contains(error, run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("function f(a: number[]): number { return a.pop(); }")]
    [InlineData("function f(a: string[]): number { return a.shift().length; }")]
    public async Task ATakenElementMayBeUndefined(string source) =>
        Assert.Contains("undefined", Assert.Single(await ErrorsAsync(source)).Message, StringComparison.Ordinal);

    // The kind of a value that may be null: directly, through a constant, in a switch and in a list.
    [Fact]
    public async Task TheKindOfAValueThatMayBeNullIsComparedWithOtherKinds()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const j: Record<string, string | object | null | undefined> = { a: null, s: "x", o: { k: 1 } };
            if (j !== null && typeof j === "object" && !Array.isArray(j)) {
                console.log(typeof j["a"] === "string", typeof j["s"] === "string", typeof j.a !== "number", typeof j["z"] === "boolean");
                const a = typeof j["a"], s = typeof j["s"];
                console.log(a === "string", a !== "number");
                switch (s) { case "string": console.log("text"); break; default: console.log("other"); }
                console.log(["string", "number"].includes(typeof j["a"]), ["string", "number"].includes(s));
                if (typeof j["o"] === "object" && j["o"] !== null) console.log("object");
                if (typeof j["a"] === "object" && j["a"] !== null) console.log("never");
                if (j["s"] != null) console.log(typeof j["s"]);
            }
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("false true true false\nfalse true\ntext\nfalse true\nobject\nstring\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }
}
