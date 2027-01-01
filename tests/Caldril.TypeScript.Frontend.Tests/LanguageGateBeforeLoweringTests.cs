using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// The original LB ids identify regressions in the language gate. Each source must
// still stop at its TypeScript error before HIL is built.
public sealed class LanguageGateBeforeLoweringTests
{
    // spec: CMP-SOURCE-006(4)
    [Theory]
    [InlineData("LB-001", "TS1024", "class A { readonly get x(): number { return 1; } }")]
    [InlineData("LB-001", "TS1042", "class A { async get x(): number { return 1; } }")]
    [InlineData("LB-003", "TS2611", "class A { x = 1; } class B extends A { override get x(): number { return 2; } }")]
    [InlineData("LB-003", "TS2423", "class A { x(): number { return 1; } } class B extends A { override get x(): number { return 2; } }")]
    [InlineData("LB-005", "TS2540", "class A { get x(): number { return 1; } } const a = new A(); a.x = 2;")]
    [InlineData("LB-013", "TS2365", "const a = 1n; const b = 2n; console.log((a >>> b).toString());")]
    [InlineData("LB-019", "TS1107", "outer: for (;;) { const f = () => { break outer; }; f(); break; }")]
    [InlineData("LB-020", "TS1115", "outer: { for (;;) { continue outer; } }")]
    [InlineData("LB-027", "TS18004", "const o = { zz }; console.log(o.zz);")]
    [InlineData("LB-034", "TS2558", "const e = new Error<number>(\"x\");")]
    [InlineData("LB-043", "Unexpected 'super'", "class A {} class B extends A { f(): void { const x = super; } }")]
    [InlineData("LB-047", "TS2304", "console.log(zzz);")]
    [InlineData("LB-056", "TS2683", "function f(): void { console.log(this); } f();")]
    [InlineData("LB-067", "TS2558", "const f = (x: number): number => x; f<number>(1);")]
    [InlineData("LB-074", "TS2394", "function f(): void; function f(x: number): void; function f(x: number): void { console.log(x); } f();")]
    [InlineData("LB-082", "TS2335", "class A { f(): void { super.g(); } }")]
    [InlineData("LB-083", "TS2855", "class A { f = (): void => {}; } class B extends A { g(): void { super.f(); } }")]
    [InlineData("LB-083", "TS2339", "class A { f(): void {} } class B extends A { g(): void { super.h(); } }")]
    [InlineData("LB-085", "TS2556", "function f(a: number, b: number): void {} const xs = [1, 2]; f(...xs);")]
    [InlineData("LB-088", "TS2554", "function f(a: number): void {} f();")]
    [InlineData("LB-089", "TS2554", "function f(a: number): void {} f(1, 2);")]
    [InlineData("LB-091", "TS2558", "class A {} new A<number>();")]
    [InlineData("LB-103", "TS7006", "const f = (x) => x;")]
    [InlineData("LB-142", "TS7015", "const m = \"a\".match(/a/); if (m) { console.log(m[\"b\"]); }")]
    [InlineData("LB-149", "TS2630", "function f(): void {} f = () => {};")]
    [InlineData("LB-175", "TS2554", "const f = (a: number): void => {}; f(1, 2);")]
    [InlineData("LB-176", "TS2554", "const f = (a: number, b: number): void => {}; f(1);")]
    [InlineData("LB-188", "TS18048", "type A = { k: \"a\"; x: number } | { k: \"b\"; x: number }; function g(o?: A): void { o.x = 2; } g();")]
    [InlineData("LB-197", "TS1155", "{ using x; }")]
    [InlineData("LB-197", "TS1492", "{ using { a } = null; }")]
    [InlineData("LB-249", "TS2779", "const xs: number[] | undefined = [1]; function f(ys?: number[]): void { ys?.[0] = 1; } f(xs);")]
    [InlineData("LB-250", "TS2542", "const s = \"ab\"; s[0] = \"c\";")]
    [InlineData("LB-253", "TS1188", "for (const a, b of [1]) { console.log(a); }")]
    [InlineData("LB-257", "TS1182", "let [a, b];")]
    [InlineData("LB-259", "TS2493", "const [a, b, c] = [1, 2]; console.log(a, b, c);")]
    [InlineData("LB-264", "TS2493", "let a = 0; let b = 0; let c = 0; [a, b, c] = [1, 2];")]
    [InlineData("LB-267", "TS2540", "interface P { readonly m: number; } const o: P = { m: 1 }; [o.m] = [2];")]
    [InlineData("LB-280", "TS2493", "const m = new Map<string, number>(); for (const [k, v, x] of m) { console.log(k); }")]
    [InlineData("LB-301", "TS2554", "const o: Record<string, number> = {}; const ks = Object.keys();")]
    [InlineData("LB-301", "TS2554", "const o: Record<string, number> = {}; const ks = Object.keys(o, o);")]
    [InlineData("LB-309", "TS2554", "const m = new Map<string, number>([], []);")]
    [InlineData("LB-318", "TS1188", "async function* g(): AsyncGenerator<number> { yield 1; } async function f(): Promise<void> { for await (const a, b of g()) { console.log(a); } } f();")]
    [InlineData("LB-341", "TS2488", "async function* g(): AsyncGenerator<number> { yield 1; } function* h(): Generator<number> { yield* g(); }")]
    [InlineData("LB-370", "TS2345", "console.log(\"a\".concat(1));")]
    [InlineData("LB-370", "TS2345", "const n: \"a\" | 1 = \"a\" as \"a\" | 1; console.log(\"abc\".indexOf(n));")]
    [InlineData("LB-409", "TS2345", "[1].forEach((a, b, c, d) => {});")]
    [InlineData("LB-410", "TS2345", "function f(x: number | string): void { console.log(isNaN(x)); } f(1);")]
    [InlineData("LB-410", "TS2345", "function f(x: number | undefined): void { console.log(Math.abs(x)); } f(1);")]
    [InlineData("LB-410", "TS2345", "function f(x: number | string): void { console.log(parseFloat(x)); } f(1);")]
    [InlineData("LB-411", "TS2554", "console.log(Math.pow(1));")]
    [InlineData("LB-411", "TS2554", "console.log(Math.abs());")]
    [InlineData("LB-411", "TS2345", "const t: [number, number?] = [2]; console.log(Math.pow(...t));")]
    [InlineData("LB-415", "TS2554", "const a = Array.from([1], (x: number): number => x, 1, 2);")]
    [InlineData("LB-415", "TS2551", "const a = Array.isArray2([1]);")]
    [InlineData("LB-443", "TS2554", "const p = Promise.all();")]
    [InlineData("LB-461", "TS2345", "const p = new Promise<number>((a, b, c) => { a(1); });")]
    [InlineData("LB-467", "TS2554", "const p = Promise.resolve(1).then((x) => x, (e) => 1, 3);")]
    [InlineData("LB-467", "TS2554", "const p = Promise.resolve(1).catch((e) => 1, 3);")]
    [InlineData("LB-478", "TS2611", "class A { x = 1; } class B extends A { override accessor x = 2; }")]
    [InlineData("LB-478", "TS2423", "class A { x(): number { return 1; } } class B extends A { override accessor x = 2; }")]
    [InlineData("LB-488", "TS1187", "class A { constructor(public { a }: { a: number }) {} }")]
    [InlineData("LB-492", "TS2322", "class A { #x = 1; static f(v: number): boolean { return #x in v; } }")]
    [InlineData("LB-492", "TS2322", "class A { #x = 1; static f<T>(v: T): boolean { return #x in v; } }")]
    [InlineData("LB-502", "TS2391", "class A { f(): void; }")]
    [InlineData("LB-502", "TS2390", "class A { constructor(); }")]
    [InlineData("LB-503", "TS1024", "class A { readonly constructor() {} }")]
    [InlineData("LB-503", "TS1089", "class A { override constructor() {} }")]
    [InlineData("LB-529", "TS2391", "class A { static f<T>(x: T): T; }")]
    [InlineData("LB-555", "TS2391", "function f<T>(x: T): T;")]
    [InlineData("LB-606", "TS1182", "let { a };")]
    [InlineData("LB-622", "TS2353", "const o: { a: number } = { a: 1, b: 2 };")]
    [InlineData("LB-650", "TS2391", "class A { static f(): void; }")]
    [InlineData("LB-651", "TS1005", "class A { static get x(): number; }")]
    [InlineData("LB-667", "TS2394", "export function f(): void; export function f(x: number): void { console.log(x); }")]
    public async Task AProgramThatWouldBreakAnInvariantIsRefusedFirst(string branch, string expected, string source) =>
        AssertRefused(branch, expected, await Toolchain.CompileAsync(source));

    // spec: CMP-SOURCE-006(4)
    [Theory]
    [InlineData("LB-663", "TS2416", "export class A { m(a: number): void { console.log(a); } }", "import { A } from \"lib/index.ts\"; class B extends A { override m(a: number, b: number): void { console.log(b); } } new B().m(1, 2);")]
    [InlineData("LB-709", "TS18048", "export class A { m(): void { console.log(1); } }", "import { A } from \"lib/index.ts\"; function f(a?: A): void { a.m(); } f();")]
    [InlineData("LB-723", "TS2540", "export class A { readonly x: number = 1; get y(): number { return 1; } }", "import { A } from \"lib/index.ts\"; const a = new A(); a.x = 2;")]
    [InlineData("LB-723", "TS2540", "export class A { readonly x: number = 1; get y(): number { return 1; } }", "import { A } from \"lib/index.ts\"; const a = new A(); a.y = 2;")]
    [InlineData("LB-749", "TS2554", "export function f(a: number): void { console.log(a); }", "import { f } from \"lib/index.ts\"; f(1, 2);")]
    [InlineData("LB-749", "TS2554", "export function f(a: number): void { console.log(a); }", "import { f } from \"lib/index.ts\"; f();")]
    [InlineData("LB-760", "TS2540", "export class A { static readonly x: number[] = [1]; } export const c = 1;", "import { A, c } from \"lib/index.ts\"; A.x = [2]; c = 3;")]
    [InlineData("LB-764", "TS18048", "export class A { x: number = 1; }", "import { A } from \"lib/index.ts\"; function f(a?: A): void { a.x = 2; } f();")]
    public async Task SoIsOneThatUsesALibrary(string branch, string expected, string library, string source)
    {
        var built = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "lib", [], ("index.ts", library));
        AssertRefused(branch, expected, await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "main.ts", [built.Module], ("main.ts", source)));
    }

    // spec: CMP-SOURCE-006(4)
    [Theory]
    [InlineData("const e = new Error(\"x\"); e.valueOf();", "`Object.valueOf`")]
    [InlineData("class E extends Error { f(): void { super.valueOf(); } }", "`Object.valueOf`")]
    [InlineData("const parts = [\"b\", \"c\"]; console.log(\"a\".concat(...parts));", "spreading a variable number of arguments into a fixed parameter list")]
    [InlineData("const o: [number?] = [1]; console.log((1.5).toFixed(...o));", "spreading a variable number of arguments into a fixed parameter list")]
    [InlineData("const p = new Promise<number>((a, b, c?: number) => { a(1); }); await p.then((x) => { console.log(x); });", "a promise executor without a fixed signature")]
    public async Task WhatTypeScriptAcceptsAndLoweringCannotBuildHasARefusal(string source, string operation)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, error => error.Refusal == DiagnosticRefusal.NotBuiltYet &&
            error.Message.Contains("cannot yet compile " + operation, StringComparison.Ordinal));
        Assert.DoesNotContain(result.Diagnostics.Items, static error => error.Code == DiagnosticCode.InternalCompilerError);
    }

    [Theory]
    [InlineData("console.log(\"a\".concat());", "a")]
    [InlineData("console.log(\"a\".concat(\"b\", \"c\", \"d\"));", "abcd")]
    [InlineData("const parts: [string, string] = [\"b\", \"c\"]; console.log(\"a\".concat(...parts));", "abc")]
    [InlineData("const o: [Record<string, number>] = [{ a: 1 }]; console.log(Object.values(...o).length);", "1")]
    [InlineData("const o: [[string, number][]] = [[[\"a\", 1]]]; console.log(Object.keys(Object.fromEntries(...o)).length);", "1")]
    [InlineData("const o: [Record<string, number>] = [{}]; const ks = Object.keys(...o); console.log(ks.length);", "0")]
    [InlineData("const o: [number[]] = [[1]]; console.log(Array.isArray(...o));", "true")]
    [InlineData("const o: [(x: number) => number] = [(x) => x]; console.log(Array.from([1], ...o).length);", "1")]
    [InlineData("const o: [{ [k: string]: number }] = [{ a: 1 }]; console.log(Object.keys(...o).length);", "1")]
    [InlineData("const e: [] = []; console.log([\"b\", \"a\"].join(...e));", "b,a")]
    [InlineData("const o: [] = []; const xs = [1]; console.log(xs.pop(...o));", "1")]
    [InlineData("const o: [] = []; console.log(\"a\".toUpperCase(...o));", "A")]
    [InlineData("const o: [] = []; await Promise.resolve(...o).then(() => { console.log(\"x\"); });", "x")]
    [InlineData("const m = \"a\".match(/(?<q>a)/); if (m) { const k: \"index\" = \"index\"; console.log(m[k], m.groups?.q, m.groups?.[\"q\"]); }", "0 a a")]
    [InlineData("const m = \"a\".match(/a/); console.log(m?.[\"index\"]); if (m) { const i = 0; console.log(m[i], m?.[0]); }", "0\na a")]
    public async Task BuiltCallsRunWithTheirArguments(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-SOURCE-006(4)
    [Theory]
    [InlineData("1 1\n", "const o: { a?: number } = { a: 1, ...{ b: 2 } }; const p: { a?: number } = { ...{ b: 2 }, a: 1 }; console.log(o.a, p.a);")]
    [InlineData("x\n1\n", "function f(): number { console.log(\"x\"); return 2; } const o: { a?: number } = { a: 1, ...{ b: f() } }; console.log(o.a);")]
    [InlineData("true 1\n", "const x = { undefined, one: 1 }; console.log(x.undefined === undefined, x.one);")]
    [InlineData("true false\n", "class A { #x = 1; static has<T extends object>(v: T): boolean { return #x in v; } } class B {} console.log(A.has(new A()), A.has(new B()));")]
    [InlineData("2 3 3\n", "type A = { k: \"a\"; x: number } | { k: \"b\"; x: number }; function h(): A | undefined { return { k: \"a\", x: 1 }; } function g(o?: A): number { if (o) { o.x = 2; } return o!.x; } const m = h()!; m.x = 3; const xs: A[] = [m]; xs[0]!.x = 3; console.log(g(h()), m.x, xs[0]!.x);")]
    [InlineData("ab 1 2\n", "enum E { A = -1 } const parts: [string] = [\"b\"]; console.log(\"a\".concat(...parts), Math.abs(E.A), (1.5).toFixed());")]
    public async Task AndTheseAreBuilt(string output, string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(output, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private static void AssertRefused(string branch, string expected, TypeScriptCompilation result)
    {
        var described = branch + ": " + TypeScriptProjects.Describe(result);
        Assert.True(result.Image is null, described);
        Assert.True(result.Diagnostics.Items.Any(error => error.Matches(expected)), described);
        Assert.True(result.Diagnostics.Items.All(static error => error.Code != DiagnosticCode.InternalCompilerError), described);
    }
}
