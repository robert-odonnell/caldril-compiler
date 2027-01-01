using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// CMP-HIL-005(3,8) and CMP-HIL-006(1,9). Primitive claims can be checked at level 3.
// Using unchecked objects through any or unknown is refused from level 2.
public sealed class ValuesOfAnyTests
{
    private const string ObjectView = "Accessing an object through `any` or `unknown`";
    private const string ObjectViewAdvice = "Check the fields and construct a typed object.";
    private const string UncheckedUse = "Using a value of type `any` without narrowing it";
    private const string UncheckedUseAdvice = "Give the value a concrete type or narrow it from unknown before use.";
    private const string Declarations = """
        interface P { x: number; name?: string }
        class C { constructor(public n: number) {} }
        class Node<T> { constructor(readonly value: T) {} }
        class Leaf<T> extends Node<T> { leaf(): T { return this.value; } }

        """;

    [Theory]
    [InlineData("const [a, , [b] = [1], ...rest] = [1, 2, [3], [4]] as const; console.log(a + b, rest.length);", "4 1")]
    [InlineData("const { x, y: [z] } = { x: 1, y: [2] }; console.log(x + z);", "3")]
    [InlineData("const a: any = \"text\"; if (typeof a === \"string\") console.log(a.length); if (a === \"text\") console.log(\"same\");", "4\nsame")]
    [InlineData("try { throw new Error(\"b\"); } catch (e: any) { if (e instanceof Error) console.log(e.message); }", "b")]
    [InlineData("function isLeaf<T>(n: Node<T>): n is Leaf<T> { return n instanceof Leaf; } const n: Node<number> = new Leaf<number>(1); if (isLeaf(n)) console.log(n.leaf() + 1);", "2")]
    [InlineData("const n: Node<number> = new Leaf<number>(1); if (n instanceof Leaf) console.log(n.leaf());", "1")]
    [InlineData("const o: { k?: \"a\" | 2 } = {}; const f = (): \"a\" | 2 | undefined => o.k; console.log(f() === undefined); o.k = 2; console.log(f() === 2);", "true\ntrue")]
    [InlineData("function pick(v: \"a\" | { n: number } | null): number { if (v === \"a\") return 0; return v === null ? 1 : v.n; } console.log(pick(\"a\") + pick(null) + pick({ n: 5 }));", "6")]
    public async Task ANarrowedValueIsRead(string source, string printed)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, Declarations + source);
        Assert.Equal((0, printed + "\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    [Theory]
    [InlineData("const a: any = 1; const n: number = a; console.log(n + 1);", "2")]
    [InlineData("function pair<T, U>(a: T, b: U): [T, U] { return [a, b]; } const [, b] = pair(1, 2); const [c, , d] = [1, 2, 3], [...s] = [0, 0], { e, ...r } = { e: 1, f: 2, g: 3 }; console.log(b + c + d + e + r.g + s.length);", "12")]
    [InlineData("const a: any = null; const n: string | null = a; console.log(n === null);", "true")]
    [InlineData("const a: any = \"on\"; const s: \"on\" | \"off\" = a; console.log(s);", "on")]
    [InlineData("const a: any = 1; const xs: number[] = [a, 2]; const o: { p: { q: number }[] } = { p: [{ q: a }] }; console.log(xs.length + o.p.length);", "3")]
    [InlineData("function f(a: any): number { return a; } async function g(a: any): Promise<number> { return a; } console.log(f(1)); void g(2).then(n => { console.log(n); });", "1\n2")]
    [InlineData("function f(s: string): string; function f(n: number): number; function f(v: any): any { return v; } console.log(f(1) + 1); console.log(f(\"s\"));", "2\ns")]
    [InlineData("const m = new Map<string, any>(); m.set(\"a\", 1); const n: number = m.get(\"a\"); console.log(n);", "1")]
    [InlineData("console.log([3, 1].sort((a: any, b: any): number => { const l: number = a; const r: number = b; return l - r; })[0]);", "1")]
    [InlineData("const u: unknown = \"s\"; console.log(u as number | string);", "s")]
    [InlineData("enum E { A, B = 5 } const n: number = 5; const e = n as E; console.log(e === E.B);", "true")]
    public async Task ACheckedValueFitsItsPlace(string source, string printed)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Declarations + source);
        Assert.Equal((0, printed + "\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    [Theory]
    [InlineData("const a: any = \"s\"; const n: number = a;", "expected a value of type number")]
    [InlineData("const a: any = true; const n: number | string = a;", "expected a value of type string | number")]
    [InlineData("const a: any = undefined; const n: string | null = a;", "expected a value of type string | null")]
    [InlineData("const a: any = \"up\"; const s: \"on\" | \"off\" = a;", "expected a value of type \"off\" | \"on\"")]
    [InlineData("const a: any = \"s\"; const xs: number[] = []; xs.push(a);", "expected a value of type number")]
    [InlineData("const a: any = \"s\"; const o: { p: { q: number }[] } = { p: [{ q: a }] };", "expected a value of type number")]
    [InlineData("const a: any = \"s\"; const c = new C(1); c.n = a;", "expected a value of type number")]
    [InlineData("function f(s: string): string; function f(n: number): number; function f(v: any): any { return true; } f(1);", "OverloadHolds for number")]
    [InlineData("const u: unknown = true; const n = u as number | string;", "expected a value of type string | number")]
    [InlineData("const o: { k: 1 | \"b\" | null } = { k: 1 }; function flip(): void { o.k = \"b\"; } if (o.k !== \"b\") { flip(); const k: 1 | null = o.k; }", "Unchanged for 1 | null")]
    [InlineData("interface A { k: \"a\" } interface K { k: string } function isA(v: K): v is A { return true; } const v: K = { k: \"b\" }; if (isA(v)) { const a: A = v; }", "PredicateHolds")]
    [InlineData("const s: string = \"b\"; const k = s as \"a\" | \"c\";", "expected a value of type \"a\" | \"c\"")]
    public async Task AFailedCheckStopsAtTheUse(string source, string reason)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            $"{Declarations}console.log('before');\n{source}\nconsole.log('after');", expectedTrap: "TypeMismatch");
        Assert.Equal((1, "before\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
        Assert.Matches($@"^trap TypeMismatch: main\.ts:\d+:\d+: {System.Text.RegularExpressions.Regex.Escape(reason)}\r?\n", run.StandardError);
    }

    [Theory]
    [InlineData("const a: any = { x: 1 }; const p: P = a; console.log(p.x);", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = new C(3); const c: C = a; console.log(c.n);", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = [1, 2]; const xs: number[] = a; console.log(xs.length);", ObjectView, ObjectViewAdvice)]
    [InlineData("const xs: any[] = [1, \"s\"]; const a: any = xs; const t: [number, string] = a; console.log(t[1]);", ObjectView, ObjectViewAdvice)]
    [InlineData("const n: Node<number> = new Leaf<number>(1); if (n instanceof Leaf) { const l: Leaf<number> = n; console.log(l.leaf() + 1); }", "Accessing an object through `any` or `unknown`", "The source type is 'Leaf<any>' and the destination is 'Leaf<number>' at 'leaf()'. Check the fields and construct a typed object.")]
    [InlineData("const a: any = { x: \"s\" }; const p: P = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = { b: { c: \"s\" } }; const o: { b: { c: number } } = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = new Leaf<number>(1); const c: C = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = [\"s\"]; const xs: number[] = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const xs: any[] = [1, 2]; const a: any = xs; const t: [number, string] = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const n: Node<number> = new Leaf<number>(1); if (n instanceof Leaf) { const l: Leaf<string> = n as unknown as Leaf<string>; }", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = [{ c: \"s\" }]; const o: { c: number }[] = a; console.log(\"in\"); console.log(o[0].c);", ObjectView, ObjectViewAdvice)]
    [InlineData("const s: { b: (string | number)[] } = { b: [\"s\"] }; const a: any = s; const o: { b: (boolean | number)[] } = a; console.log(\"in\"); const c = o.b[0]; console.log(typeof c === \"boolean\" ? 1 : c * 2);", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = 1; a.b;", UncheckedUse, UncheckedUseAdvice)]
    [InlineData("const a: any = 1; a();", UncheckedUse, UncheckedUseAdvice)]
    [InlineData("const a: any = 1; const n = a + 1;", "Arithmetic on an unchecked `any`", "Narrow the value first. Convert strings explicitly and handle bigint separately.")]
    [InlineData("const a: any = [1]; for (const x of a) { }", UncheckedUse, UncheckedUseAdvice)]
    [InlineData("const a: any = { x: 1 }; const { x } = a;", UncheckedUse, UncheckedUseAdvice)]
    [InlineData("const a: any = 1; const f: () => number = a;", "Asserting that a value is callable", "Pass a function with a declared signature.")]
    [InlineData("const a: any = { p: [{ k: \"z\" }] }; const o: { p: { k: \"a\" | \"b\" }[] } = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: any = { p: new Map<string, string>() }; const o: { p: Map<string, \"a\"> } = a;", ObjectView, ObjectViewAdvice)]
    [InlineData("const a: unknown = { f: () => \"z\" }; const o = a as { f: () => \"a\" };", ObjectView, ObjectViewAdvice)]
    [InlineData("const xs: any[] = [1]; const ns: number[] = xs;", "Accessing an object through `any` or `unknown`", "The source type is 'any[]' and the destination is 'number[]' at '[]'. Check the fields and construct a typed object.")]
    [InlineData("const o: { k: \"a\" | \"b\" } = { k: \"a\" }; function flip(): void { o.k = \"b\"; } if (o.k === \"a\") { flip(); const k: \"a\" = o.k; }", "Relying on a previous type check across a possible change", "Check the value again after the call.")]
    public async Task AUseWithoutACheckIsRefused(string source, string form, string rewrite)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, Declarations + source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message == $"{form} is not in Caldril at level 2. {rewrite}");
    }
}
