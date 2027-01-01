using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// The standard Array.isArray predicate narrows an open value to any[].
// A readonly predicate can retain a narrower element type.
public sealed class ArrayIsArrayTests
{
    // Each alternative of a closed union has an exact test, and a
    // writable array stays writable in the true arm.
    [Fact]
    public async Task ClosedUnionsNarrowBothArms()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function sum(x: number | number[]): number { return Array.isArray(x) ? x[0] + x.length : x; }
            function add<T>(x: T | T[], y: T): T[] { if (Array.isArray(x)) { x.push(y); return x; } return [x, y]; }
            function kind(x: number[] | string[] | null | undefined): string { return Array.isArray(x) ? "array " + x.length : "none"; }
            interface Box { v: number | number[] }
            function read(b: Box): number { if (Array.isArray(b.v)) return b.v[0]; return b.v; }
            const flag = (x: number | number[]): number => { const is = Array.isArray(x); return is ? x[0] : x; };
            console.log(sum([5]), sum(3), add<number>([1], 2).join(), add<string>("a", "b").join());
            console.log(kind([1]), kind(["a", "b"]), kind(null), kind(undefined));
            console.log(read({ v: [4] }), read({ v: 2 }), flag([8]), flag(9));
            console.log(Array.isArray([1]), Array.isArray("x"), Array.isArray(null), Array.isArray(3));
            """);
        Assert.Equal("6 3 1,2 a,b\narray 1 array 2 none none\n4 2 8 9\ntrue false false false\n", run.StandardOutput);
    }

    [Fact]
    public async Task TheFalseArmKeepsTheOtherAlternatives()
    {
        var result = await Toolchain.CompileAsync(
            "function f<T>(x: T | T[]): number { if (Array.isArray(x)) { const n: number = x; return n; } return 0; } console.log(f(1));");
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, static d => d.ExternalCode == "TS2322");
    }

    // The operand's type joins an open type with array types.
    [Theory]
    [InlineData("function f(x: object | number[]): boolean { return Array.isArray(x); } console.log(f([\"a\"]), f({}));")]
    [InlineData("function f<T extends number | number[]>(x: T): boolean { return Array.isArray(x); } console.log(f([1]), f(1));")]
    [InlineData("function f<T extends number | number[]>(xs: T[]): boolean { return Array.isArray(xs[0]); } console.log(f([[1]]), f([1]));")]
    public async Task AnOpenTypeBesideArraysFindsEveryArray(string source) =>
        Assert.Equal("true false\n", (await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source)).StandardOutput.Replace("\r\n", "\n"));

    // An array of any element type, a tuple and a readonly array are
    // arrays; a collection, a buffer view, an object with a length and a primitive are not. An
    // element is what the array holds, as an unknown value.
    [Fact]
    public async Task AnUnknownValueIsReadAsTheArrayItIs()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class P { constructor(public n: number) {} }
            function text(e: unknown): string {
              if (typeof e === "number") return "n" + e;
              if (typeof e === "string") return "s" + e;
              if (typeof e === "boolean") return "b" + e;
              if (e === undefined) return "undefined";
              if (e === null) return "null";
              if (e instanceof P) return "P" + e.n;
              if (Array.isArray(e)) { let t = "["; for (let i = 0; i < e.length; i++) t += (i > 0 ? "," : "") + text(e[i]); return t + "]"; }
              return typeof e;
            }
            const ro: readonly number[] = [7, 8];
            const tuple: [string, number] = ["q", 1];
            const maybe: (number | undefined)[] = [1, undefined];
            const nulls: (string | null)[] = ["a", null];
            console.log(text([1, 2.5]), text(["a"]), text([true]), text([new P(3)]), text([[1], [2, 3]]), text(ro), text(tuple), text(maybe), text(nulls), text([]));
            console.log(text(new Map<string, number>()), text(new Set<number>()), text(new Uint8Array(2)), text(new ArrayBuffer(2)), text("abc"), text({ length: 1 }), text(() => 1), text(1n));
            function match(m: unknown): string { return Array.isArray(m) ? m.length + text(m[0]) : "none"; }
            console.log(match("abc".match(/b/)), match("abc".match(/z/)));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("""
            [n1,n2.5] [sa] [btrue] [P3] [[n1],[n2,n3]] [n7,n8] [sq,n1] [n1,undefined] [sa,null] []
            object object object object sabc object function bigint
            1sb none

            """.ReplaceLineEndings("\n"), run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // The test makes no copy: a write through the array's own type is seen, also by a running loop.
    // `[...x]` is a new array.
    [Fact]
    public async Task AnOpenArrayIsTheSameArray()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function live(xs: number[]): string {
              const u: unknown = xs;
              if (!Array.isArray(u)) return "no";
              let t = "" + u.length;
              xs.push(9);
              t += " " + u.length + " " + (u[2] === 9) + " ";
              for (const e of u) { if (xs.length < 6) xs.push(0); t += typeof e === "number" ? e : "?"; }
              const c = [...u];
              xs.push(1);
              const d: unknown[] = ["a", ...u, "z"];
              return t + " " + c.length + " " + u.length + " " + d.length + " " + (u === xs);
            }
            function keep(x: unknown): unknown {
              if (!Array.isArray(x)) return 0;
              const u: unknown = x;
              const o: { v: unknown } = { v: x };
              o.v = x;
              const xs: unknown[] = [x, 1];
              if (u !== o.v || xs[0] !== x) return 1;
              return x;
            }
            const a = [1, 2];
            console.log(live([1, 2]), keep(a) === a);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 3 true 129000 6 7 9 true true\n", run.StandardOutput);
    }

    // Every open type, and every kind of reference that control flow narrows.
    [Fact]
    public async Task EachOpenTypeAndReferenceNarrows()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function o(x: object): number { return Array.isArray(x) ? x.length : -1; }
            function ne(x: {}): number { return Array.isArray(x) ? x.length : -1; }
            function so(x: string | object): number { return Array.isArray(x) ? x.length : -1; }
            function g<T>(x: T): number { return Array.isArray(x) ? x.length : -1; }
            function gn<T>(x: T | null): number { return x !== null && Array.isArray(x) ? x.length : -1; }
            function gu<T>(x: T | number): boolean { return Array.isArray(x); }
            function each<T>(x: T): string { let t = ""; if (Array.isArray(x)) for (const y of x) t += typeof y + typeof x[0]; return t; }
            console.log(o([1, 2]), o({}), ne([1]), ne(4), so(["a"]), so("a"), g([1, 2]), g("a"), gn([1]), gn<number>(null), gu<string[]>(["a"]), gu<string>("a"), each([1]));
            interface Box { v: unknown }
            class C { v: unknown = [1, "a"]; n(): number { return Array.isArray(this.v) ? this.v.length : 0; } }
            const b: Box = { v: ["q"] };
            const xs: unknown[] = [[1], 2];
            const r: Record<string, unknown> = { a: [1, 2, 3] };
            const k: unknown = [5];
            const is = Array.isArray(k);
            if (Array.isArray(b.v)) console.log(b.v.length, b.v[0] === "q");
            if (Array.isArray(xs[0])) console.log(xs[0].length, Array.isArray(xs[1]));
            if (Array.isArray(r["a"]) && Array.isArray(r.a)) console.log(r["a"].length, r.a.length);
            if (is && typeof k === "object" && Array.isArray(k)) { const f = () => k.length; console.log(f(), typeof k, new C().n()); }
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 -1 1 -1 1 -1 2 -1 1 -1 true false numbernumber\n1 true\n1 false\n3 3\n1 object 2\n", run.StandardOutput);
    }

    // A loop that suspends keeps the array across the suspension, and a loop can assign its element.
    [Fact]
    public async Task LoopsOverAnOpenArraySuspendAndAssign()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function* kinds(x: unknown): Generator<string> { if (Array.isArray(x)) for (const y of x) yield typeof y; }
            async function sum(x: unknown): Promise<number> {
              let n = 0;
              if (Array.isArray(x)) for (const y of x) { await Promise.resolve(); if (typeof y === "number") n += y; }
              return n;
            }
            function last(x: unknown): string { let e: unknown; if (Array.isArray(x)) for (e of x) {} return typeof e; }
            console.log([...kinds([1, "a"])].join(), last([1, "a"]));
            await sum([1, 2, "a"]).then(n => console.log(n));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("number,string string\n3\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("x[1]")]
    [InlineData("x[-1]")]
    [InlineData("x[0.5]")]
    public async Task AnOpenElementCanBeMissing(string read)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            $"const x: unknown = [1]; if (Array.isArray(x)) {{ const y = {read}; console.log(y === undefined); }}");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    // An array of another project's elements, and one that the other project tests.
    [Fact]
    public async Task ArraysCrossProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("lib.ts", """
            export class Item { constructor(public n: number) {} }
            export function made(): unknown { return [new Item(4)]; }
            export function size(x: unknown): number { return Array.isArray(x) ? x.length : -1; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Item, made, size } from "Lib/lib.ts";
            class Own { a = 1; }
            const m = made();
            if (Array.isArray(m)) { const e = m[0]; console.log(m.length, e instanceof Item ? e.n : "other"); }
            console.log(size([new Own(), new Own()]), size(new Own()));
            """)]);
        Assert.Equal("1 4\n2 -1\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const [p] = x; console.log(p === 1);")]
    [InlineData("const ys = [x]; console.log(ys[0] === x);")]
    [InlineData("const y = x?.length; console.log(y === 1);")]
    [InlineData("const y = u ? x : []; console.log(y === x);")]
    [InlineData("const y = (() => x)(); console.log(y === x);")]
    public async Task AnOpenArrayCanBeReadAndStored(string use)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            $"function f(x: unknown, u: boolean): void {{ if (Array.isArray(x)) {{ {use} }} }} f([1], true);");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnOpenArrayHasNoProofOfNumericElements()
    {
        var result = await Toolchain.CompileAsync("function f(x: unknown) { if (Array.isArray(x)) { const y = x as readonly number[]; } }");
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.", error.Message);
    }

    // A readonly array has its declared elements after the test, also beside
    // a writable array or a type parameter, and the false arm has neither array.
    [Fact]
    public async Task ReadonlyArraysKeepTheirDeclaredElements()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function readonlyArray(x: unknown): x is readonly unknown[] { return Array.isArray(x); }
            function text(x: string | readonly string[]): string {
              if (!readonlyArray(x)) return x.toUpperCase();
              const [first, ...rest] = x;
              return first.toUpperCase() + rest.length + x.slice(1).join("-") + x.concat("z").length;
            }
            function total(x: number | readonly number[]): number {
              return readonlyArray(x) ? x.map((y, i, all) => y + all.length).reduce((a, b) => a + b, 0) : x;
            }
            function list<T>(x: T | readonly T[]): T[] { return readonlyArray(x) ? [...x] : [x]; }
            function mixed(x: number | number[] | readonly string[]): string {
              if (readonlyArray(x)) { const y = x[0]; return typeof y === "string" ? y : "n" + y; }
              return "num" + (x + 1);
            }
            function only(x: readonly string[]): string { return readonlyArray(x) ? x[0] : "none"; }
            console.log(text(["a", "b"]), text("q"), total([4, 5]), total(1));
            console.log(list<number>([1, 2]).join(), list<string>("q").join(), mixed([1]), mixed(["s"]), mixed(4), only(["o"]));
            """);
        Assert.Equal("A1b3 Q 13 1\n1,2 q n1 s num5 o\n", run.StandardOutput);
    }

    // A readonly predicate leaves writes to the TypeScript checker.
    [Theory]
    [InlineData("string | readonly string[]", "x.push('a');", "TS2339")]
    [InlineData("string | readonly string[]", "x[0] = 'a';", "TS2542")]
    [InlineData("string | readonly string[]", "const y: unknown[] = x;", "TS4104")]
    [InlineData("string | readonly unknown[]", "x.push(1);", "TS2339")]
    [InlineData("number | number[] | readonly string[]", "x.push(1);", "TS2339")]
    [InlineData("T | readonly T[]", "x.push(y);", "TS2339")]
    [InlineData("unknown", "x[0] = 1;", "TS2542")]
    [InlineData("unknown", "x.push(1);", "TS2339")]
    [InlineData("unknown", "x.length = 0;", "TS2540")]
    [InlineData("object", "x[0] = 1;", "TS2542")]
    public async Task AReadonlyArrayStaysReadonly(string type, string body, string code)
    {
        var result = await Toolchain.CompileAsync("function readonlyArray(x: unknown): x is readonly unknown[] { return Array.isArray(x); } " +
            $"function f<T>(x: {type}, y: T): void {{ if (readonlyArray(x)) {{ {body} }} }}");
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code);
    }

    // JSON values, whose objects' members may be missing, and a readonly array passed to a tag.
    [Fact]
    public async Task JsonValuesAndMembersNarrow()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function depth(v: JsonValue | undefined): number {
              if (v == null) return -1;
              if (Array.isArray(v)) return 1 + Math.max(0, ...v.map(depth));
              if (typeof v === "object") return Array.isArray(v["list"]) ? v["list"].length : depth(v["next"]);
              return 0;
            }
            console.log(depth([[1], [[2]]]), depth({ list: [1, 2] }), depth({ next: [] }), depth({}), depth("s"));
            const o: JsonObject = { list: [1, null] };
            const { list, missing } = o;
            console.log(Array.isArray(list) ? list.length : -1, Array.isArray(missing));
            o.list = undefined;
            console.log(Array.isArray(o.list), JSON.stringify(o));
            function count(s: TemplateStringsArray, xs: readonly string[]): number { return s.length + xs.length; }
            function f(x: string | readonly string[]): number { return Array.isArray(x) ? count`a${x}b` : 0; }
            console.log(f(["p", "q", "r"]), f("p"));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 2 1 -1 0\n2 false\nfalse {}\n5 0\n", run.StandardOutput);
    }

    // An empty array literal whose context is unknown is an empty array of unknown.
    [Fact]
    public async Task AnEmptyArrayIsAnUnknownValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function kind(x: unknown): string { return typeof x + (x == null ? "?" : "!"); }
            function made(): unknown { return []; }
            const u: unknown = [];
            const o: { v: unknown } = { v: [] };
            const xs: unknown[] = [[], 1];
            console.log(kind([]), kind(made()), kind(u), kind(o.v), kind(xs[0]), u === o.v, u === u);
            o.v = ([]);
            console.log(kind(o.v));
            const deep: unknown = [[[]], [1], "a"];
            const ys: unknown[] = [[[]], [[], 2]];
            console.log(kind([[]]), kind([[], 1]), kind(deep), kind(ys[1]), ys.length);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("object! object! object! object! object! false true\nobject!\nobject! object! object! object! 2\n", run.StandardOutput);
    }
}
