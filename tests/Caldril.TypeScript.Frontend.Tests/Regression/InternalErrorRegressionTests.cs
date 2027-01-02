using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests.Regression;

// Programs that ended in an internal error of the compiler. Ordinary code works; the rest is refused before lowering.
public sealed class InternalErrorRegressionTests
{
    [Theory]
    [InlineData("export class A { m<T>(x: T): T { return x; } } class B extends A { override m<T>(x: T): T { return x; } } export function make(): A { return new B(); }")]
    [InlineData("export class A { m<T>(x: T): T { return x; } } export class B extends A {}")]
    [InlineData("export class A { static m<T>(x: T): T { return x; } } export class B extends A { static override m<T>(x: T): T { return x; } }")]
    // A method with more type parameters of its own than a generic function value has, overridden in an exported class.
    [InlineData("export class A<K> { k: K | undefined; m<T, U, V, W, X, A1, B1, C1, D1, E1, F1, G1, H1, I1, J1, K1, L1>(x: T): T { return x; } } class B<K> extends A<K> { override m<T, U, V, W, X, A1, B1, C1, D1, E1, F1, G1, H1, I1, J1, K1, L1>(x: T): T { return x; } }")]
    public async Task AnExportedGenericMethodCompiles(string source)
    {
        var compilation = Toolchain.CompileProject(new("project", [new("main.ts", source)], null, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() });
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static item => item.Message)));
    }

    [Theory]
    [InlineData("function f<T extends Record<string, number>>(x: T): number | undefined { const { a } = x; return a; } console.log(f({ a: 7 }));", "Destructuring a property that might be absent is not in Caldril at level 4. Give the binding a default value, as in const { price = 0 } = prices.")]
    [InlineData("function f(x: Map<string, number>[] | string[]): void { const [y] = x; }", "Destructuring an item that might be absent is not in Caldril at level 4. Give the binding a default value, as in const [first = 0] = items.")]
    [InlineData("class T { then(r: (x: number) => void): void { r(1); } } async function f(): Promise<T> { return new T(); } console.log(await f());", "Passing a thenable without the PromiseLike signature from an async function is not in Caldril at level 4. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.")]
    [InlineData("class T { then(r: (x: number) => void): void { r(1); } } const f = async () => new T(); console.log(await f());", "Passing a thenable without the PromiseLike signature from an async function is not in Caldril at level 4. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.")]
    [InlineData("class T { then(r: (x: number) => void): void { r(1); } } Promise.resolve(new T());", "Passing a thenable without the PromiseLike signature to Promise.resolve is not in Caldril at level 4. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.")]
    [InlineData("class T { then(): number { return 1; } } function f(t: T | number): void { Promise.resolve(t); } f(1);", "Passing a thenable without the PromiseLike signature to Promise.resolve is not in Caldril at level 4. Implement PromiseLike<T> with both callbacks or wrap the operation in a Promise.")]
    public async Task ALevelExclusionStopsTheProgram(string source, string message)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile && d.Message == message);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Code == DiagnosticCode.InternalCompilerError);
    }

    [Theory]
    [InlineData("class A { [Symbol.dispose](): void {} } class B { [Symbol.dispose](): void {} } function f(r: A | B): void { r[Symbol.dispose](); }")]
    [InlineData("class A { [Symbol.dispose](): void {} } { using a: A | (() => void) = new A(); }")]
    [InlineData("class A { [Symbol.dispose](): void {} } { using a: A | { x: number } | null = new A(); }")]
    [InlineData("class A { x: number = 1; } class B extends A { static t(): string { return super.toString?.() ?? \"\"; } }")]
    [InlineData("class A { x: number = 1; } class B extends A { static t(): string { return super.toString(); } }")]
    [InlineData("class A { x: number = 1; } class B extends A { static t(): string { return super.name; } }")]
    [InlineData("function f(x: Map<string, number>[] | string[]): void { for (const y of x) { } }")]
    [InlineData("function f(x: Map<string, number>[] | string[]): void { x[0]; }")]
    public async Task AFormerLoweringFailureCompiles(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
        Assert.NotNull(result.Image);
    }

    [Theory]
    [InlineData("function f<T extends Record<string, number>>(x: T): number | undefined { return x[\"a\"]; } console.log(f({ a: 7 }));", "7\n")]
    [InlineData("function f<T extends Record<string, number>>(x: T): number | undefined { let a: number | undefined; ({ a } = x); return a; } console.log(f({ a: 7 }));", "7\n")]
    [InlineData("function f<T extends Record<string, number>>(x: T): number | undefined { return (x as Record<string, number>)[\"a\"]; } console.log(f({ a: 7 }));", "7\n")]
    [InlineData("function f<T extends Record<string, number>>(x: T | undefined): number | undefined { return x?.[\"a\"]; } console.log(f({ a: 7 }));", "7\n")]
    [InlineData("function f<T extends Record<string, number> | null>(x: T): number | undefined { return x === null ? 1 : x[\"a\"]; } console.log(f({ a: 7 }));", "7\n")]
    [InlineData("const xs: never[] = []; const r = Object.fromEntries(xs); console.log(Object.keys(r).length);", "0\n")]
    [InlineData("class A { async [Symbol.asyncDispose](x?: number): Promise<void> { console.log(x); } } const g = new A()[Symbol.asyncDispose]; await g();", "undefined\n")]
    public async Task AFormerRefusalRuns(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    // A union of classes that inherit one disposal method.
    [InlineData("class R { constructor(readonly n: string) {} [Symbol.dispose](): void { console.log(\"d\" + this.n); } } class R1 extends R { a: number = 1; } class R2 extends R { b: string = \"\"; } function f(r: R1 | R2): void { r[Symbol.dispose](); } f(new R1(\"1\")); f(new R2(\"2\"));", "d1\nd2\n")]
    [InlineData("class R { constructor(readonly n: string) {} [Symbol.dispose](): void { console.log(\"d\" + this.n); } } class R1 extends R { a: number = 1; override [Symbol.dispose](): void { console.log(\"own\"); } } class R2 extends R { b: string = \"\"; } function f(r: R1 | R2): void { r[Symbol.dispose](); using x = r; const g = () => r[Symbol.dispose](); g(); } f(new R1(\"1\")); f(new R2(\"2\"));", "own\nown\nown\nd2\nd2\nd2\n")]
    // A member of a value of 'T | undefined' that is read by its key.
    [InlineData("class A { a: number = 7; m(): number { return 8; } } function f<T extends A>(x: T | undefined): void { console.log(x?.[\"m\"](), x?.[\"a\"].toFixed(1)); } f(new A()); f(undefined);", "8 7.0\nundefined undefined\n")]
    [InlineData("function f<T extends string>(x: T | undefined): string | undefined { return x?.[0]; } console.log(f(\"abc\"));", "a\n")]
    [InlineData("function f<T extends { a: number }>(x: T | undefined): number | undefined { return x?.[\"a\"]; } console.log(f({ a: 7 }));", "7\n")]
    [InlineData("function f<T extends number[]>(x: T | undefined): number | undefined { return x?.[0]; } console.log(f([5]));", "5\n")]
    // An object pattern at a position of a tuple whose positions have different types.
    [InlineData("const xs: [number, { b: number }][] = [[1, { b: 2 }], [3, { b: 4 }]]; const fs: (() => number)[] = []; for (const [a, { b }] of xs) { fs.push(() => a + b); } console.log(fs[0]!(), fs[1]!());", "3 7\n")]
    [InlineData("function f([a, { b }]: [number, { b: number }]): number { return a + b; } const t: [number, { b: number }] = [1, { b: 2 }]; const [a, { b }] = t; console.log(a, b, f(t));", "1 2 3\n")]
    // A rest of a literal taken by a pattern.
    [InlineData("const [a, ...{ length }] = [1, \"x\", true]; const [c, ...[d, ...e]] = [1, 2, 3, 4]; const [g, ...[{ x }]] = [1, { x: 4 }]; console.log(a, length, c, d, e.length, g, x);", "1 2 1 2 2 1 4\n")]
    // 'readonly T[] | T[]' has the methods of one array.
    [InlineData("function f(x: readonly number[] | number[]): string { return x.join(\"-\") + x.indexOf(2) + x.map(y => y + 1).join() + x.filter(y => y > 1).length + x.includes(2); } console.log(f([1, 2]));", "1-212,31true\n")]
    [InlineData("function f(x: readonly string[] | string[] | undefined): string | undefined { return x?.join(\"-\"); } console.log(f([\"a\", \"b\"]), f(undefined));", "a-b undefined\n")]
    [InlineData("function f(x: readonly string[] | string[]): (s: string) => string { return s => x.join(s); } console.log(f([\"a\", \"b\"])(\"+\"));", "a+b\n")]
    // A base class that is named by an alias.
    [InlineData("class A { static s(): string { return \"A\"; } m(): string { return \"m\"; } } const K = A; class B extends K { static t(): string { return super.s() + this.s(); } override m(): string { return super.m() + \"B\"; } } const b = new B(); console.log(B.t(), b.m(), b instanceof A);", "AA mB true\n")]
    [InlineData("class A<T> { constructor(readonly n: T) { } } const K = A; class B<U> extends K<U> { } console.log(new B(3).n);", "3\n")]
    // Pairs whose value position holds null, undefined or nothing.
    [InlineData("const n: [string, never][] = []; const v: [string, void][] = [[\"a\", undefined]]; const u: [string, undefined][] = [[\"b\", undefined]]; const r = Object.fromEntries(u); console.log(Object.keys(Object.fromEntries(n)).length, new Map(n).size, Object.keys(Object.fromEntries(v)).length, new Map(v).size, Object.keys(r)[0], r[\"b\"] === undefined);", "0 0 1 1 b true\n")]
    [InlineData("const xs: [string, null | undefined][] = [[\"a\", null], [\"b\", undefined]]; const r = Object.fromEntries(xs); const m = new Map(xs); console.log(r[\"a\"] === null, r[\"b\"] === null, m.get(\"a\") === null, m.get(\"b\") === null);", "true false true false\n")]
    [InlineData("function f(n: Iterable<[string, never]>, v: Iterable<[string, void]>, u: Iterable<[string, null]>): void { console.log(Object.keys(Object.fromEntries(n)).length, new Map(v).size, Object.fromEntries(u)[\"a\"] === null); } f([], [[\"a\", undefined]], [[\"a\", null]]);", "0 1 true\n")]
    [InlineData("function v(): void { console.log(\"v\"); } const x: [string, void] = [\"a\", v()]; console.log(x.length);", "v\n2\n")]
    public async Task OrdinaryCodeWorks(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Theory]
    // An object of another project's class is written as text by its toString, every argument absent.
    [InlineData("export class A { toString<T>(x?: T): string { return \"A\" + String(x === undefined); } }", "console.log(new A().toString(), String(new A()), [new A()].join());", "Atrue Atrue Atrue\n")]
    [InlineData("export class A { toString(x: number = 3): string { return \"A\" + x; } }", "console.log(new A().toString(), String(new A()), new A().toString(4));", "A3 A3 A4\n")]
    [InlineData("export class A { toString(...x: number[]): string { return \"A\" + x.length; } }", "class B extends A { y: number = 1; } class C<T> extends A { constructor(readonly y: T) { super(); } } console.log(new A().toString(), new B().toString(), new C(1).toString());", "A0 A0 A0\n")]
    [InlineData("export class A<T> { constructor(readonly n: T) {} toString(x?: T): string { return \"A\" + String(x === undefined); } }", "console.log(new A(1).toString(), new A(\"s\").toString());", "Atrue Atrue\n")]
    [InlineData("export class A { toString(x?: number): string { return \"A\" + String(x); } } class Own extends A { override toString(x?: number): string { return \"Own\" + String(x); } } export function make(): A { return new Own(); }", "console.log(make().toString());", "Ownundefined\n")]
    [InlineData("export class A { [Symbol.dispose](): void { console.log(\"d\"); } }", "const g = new A()[Symbol.dispose]; g(); { using a = new A(); }", "d\nd\n")]
    public async Task AnotherProjectsClassWorks(string library, string source, string expected)
    {
        var linked = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "L", [], ("a.ts", library));
        var names = library.Contains("make()", StringComparison.Ordinal) ? "make" : "A";
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [linked], [("app.ts", $"import {{ {names} }} from \"L/a.ts\"; {source}")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
    }

    [Fact]
    public async Task AnImportedDisposerReceivesNoArgument()
    {
        const string library = "export class A { [Symbol.dispose](x?: number): void { console.log(x); } }";
        var linked = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "L", [], ("a.ts", library));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [linked], [("app.ts", "import { A } from \"L/a.ts\"; { using a = new A(); }")]);
        Assert.Equal((0, "undefined\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("async function f(): Promise<void> { await using a = new A(); } await f();", "TS2851")]
    [InlineData("const g = new A()[Symbol.asyncDispose]; await g();", "TS2554")]
    public async Task ImportedAsyncDisposersMustAcceptTheEmptyArgumentList(string source, string diagnostic)
    {
        const string library = "export class A { async [Symbol.asyncDispose](x?: number): Promise<void> { console.log(x); } }";
        var linked = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "L", [], ("a.ts", library));
        var app = ("app.ts", $"import {{ A }} from \"L/a.ts\"; {source}");
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [linked], [app]);
        Assert.Equal((0, "undefined\n"), (run.ExitCode, run.StandardOutput));
        var required = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "L", [],
            ("a.ts", library.Replace("x?: number", "x: number", StringComparison.Ordinal)));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [required.Module], app);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, item => item.ExternalCode == diagnostic);
        Assert.DoesNotContain(compilation.Diagnostics.Items, static item => item.Code == DiagnosticCode.InternalCompilerError);
    }

    // spec: VM-GEN-010(7)
    // A class without type parameters binds its generic method for an interface, and a generic class below it inherits that.
    [Theory]
    [InlineData("const a: A = new B<number>(); const i: I = a; console.log(i.m(1), i.n(), i.p);")]
    [InlineData("const i: I = new B<string>(); console.log(i.m(1), i.n(), i.p);")]
    [InlineData("class C<Q> extends B<Q> {} class D extends C<string> {} const i: I = new D(); console.log(i.m(1), i.n(), i.p);")]
    public async Task AGenericClassInheritsAGenericMethodForAnInterface(string use)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, GenericMethodBase + use);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2 7\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALibraryExportsAGenericClassThatInheritsAGenericMethod()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "L", [], ("l.ts", GenericMethodBase.Replace("interface I", "export interface I", StringComparison.Ordinal)
            .Replace("class A", "export class A", StringComparison.Ordinal).Replace("class B", "export class B", StringComparison.Ordinal) +
            "export function view(a: A): I { return a; }"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", "import { B, view } from \"L/l.ts\"; const i = view(new B<number>()); console.log(i.m(1), i.n(), i.p);")]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1 2 7\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // A method of another project's class, called through a generic class derived from it.
    [Theory]
    [InlineData("export class A { m(): number { return 1; } } export class B<K> extends A { k: K | undefined; }")]
    [InlineData("export class A<K> { k: K | undefined; m(): number { return 1; } } export class B<K> extends A<K> { }")]
    public async Task ACallThroughADerivedGenericClassRuns(string library)
    {
        var linked = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "L", [], ("l.ts", library));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [linked], [("app.ts", "import { B } from \"L/l.ts\"; console.log(new B<number>().m());")]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1\n", run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    private const string GenericMethodBase = """
        interface I { m<T>(x: T): T; n(): number; readonly p: number }
        class A implements I { p: number = 4; m<T>(x: T): T { return x; } n(): number { return 1; } }
        class B<K> extends A { k: K | undefined; constructor() { super(); this.p = 7; } override n(): number { return 2; } }

        """;
}
