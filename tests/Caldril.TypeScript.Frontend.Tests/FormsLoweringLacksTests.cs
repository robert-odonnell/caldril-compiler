namespace Caldril.TypeScript.Frontend.Tests;

public sealed class FormsLoweringLacksTests
{
    [Theory]
    [InlineData("interface A { readonly a: number } class B { b = 2; } function f(x: A): number { return x instanceof B ? x.b : x.a; } console.log(f({a:1}));", "1")]
    [InlineData("interface A { readonly a: number; readonly b?: string } interface B { readonly a: number; readonly c?: string } function f<T extends A | B>(x: T): number { return x.a; } class C { readonly a = 1; } console.log(f(new C()));", "1")]
    [InlineData("const fs: (() => number[])[] = [() => [1]]; function call(f: () => readonly (number | string)[]): string { return String(f()[0]); } console.log(fs.map(call).join());", "1")]
    [InlineData("function f(xs: Map<string, number>[] | string[]): boolean { return xs[0] === \"a\"; } console.log(f([\"a\"]));", "true")]
    [InlineData("class C { constructor(n: number) {} static create(): new (n: number) => C { return this; } } class D extends C { constructor(readonly v: number | string) { super(0); } } console.log(new (D.create())(2) instanceof D);", "true")]
    [InlineData("const d: Record<string, () => number> = { other: () => 2, size: function () { return this.other(); } }; console.log(d.size());", "2")]
    [InlineData("function f(): void {} const e = f() ?? 5; console.log(e);", "5")]
    [InlineData("const d: Record<string, void> = {}; const { x = 4 } = d; console.log(x);", "4")]
    [InlineData("function f(d?: Record<string, void>): string { return typeof d?.x; } console.log(f({}));", "undefined")]
    public async Task AFormerRefusalRuns(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("function f<T extends string | (() => void)>(x: T): string { return `${x}`; }", "Implicitly converting an object to text or a number is not in Caldril at level 3. Read a field or call a conversion method explicitly.")]
    [InlineData("const inner = Promise.resolve(1); class Cursor { async next(): Promise<IteratorResult<Promise<number>, undefined>> { return { done: false, value: inner }; } } class Source { [Symbol.asyncIterator](): Cursor { return new Cursor(); } } async function* all(): AsyncGenerator<number, void, unknown> { yield* new Source(); } console.log((await all().next()).value);", "Delegating with yield* to an async iterator that yields promises is not in Caldril at level 3. Await the value before next() returns it.")]
    [InlineData("function f(): number { class B { static accessor n = 1; } return B.n; }", "Defining a class inside a function is not in Caldril at level 3. Move the class declaration to module scope.")]
    public async Task AnExclusionPreventsLowering(string source, string reason)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile &&
            d.Message == reason);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Code == Caldril.Diagnostics.DiagnosticCode.InternalCompilerError);
    }

    [Theory]
    [InlineData("class T { then(f: (x: number) => void): void { f(1); } } async function f(): Promise<T> { return new T(); } const t = await f(); console.log(t);", "converting between these source and destination types")]
    [InlineData("function f(key: \"min\" | \"max\"): number { return Math[key](1, 2); } console.log(f(\"min\"),f(\"max\"));", "using this global as a value")]
    public async Task MissingLoweringNamesTheOperation(string source, string operation)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.Contains("cannot yet compile " + operation, error.Message);
    }

    [Fact]
    public async Task AClassConstructorIsNotAnArrayLikeValue()
    {
        var result = await Toolchain.CompileAsync("class Source { static length = 2; } Array.from(Source, (_, i) => i);");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2769");
    }

    // An object has one class, so the branch for an object of both never runs.
    [Fact]
    public async Task AnInstanceOfOneClassIsNoInstanceOfAnother()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", """
            class A { a = 1; }
            class B { b = 2; }
            function f(x: A): number { return x instanceof B ? x.b : x.a; }
            console.log(f(new A()));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1\n", run.StandardOutput);
    }

    [Fact]
    public async Task FormsThatWereMissing()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [("app.ts", """
            import * as m from "./a.ts";
            class C extends m.A { static ["double"](x: number): number { return x * 2; } }
            const f = C["double"];
            function text<T extends object>(x: T): number { return x instanceof Error ? x.message.length : 0; }
            const none: number[] | null = f(1) > 5 ? [1] : null;
            const a: unknown[] = [["x"], [["y"]]];
            const d: Record<string, void> = {};
            const layers = a;
            console.log(new C().n, f(3), text(new Error("abc")), (none ?? ["a"]).length, layers.length, typeof d.x);
            """), ("a.ts", "export class A { n = 1; }")]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 6 3 1 2 undefined\n", run.StandardOutput);
    }

    [Fact]
    public async Task MembersOfAnImportedClassByKey()
    {
        var lib = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Keys", [], ("keys.ts", """
            export const act = Symbol("act");
            export class Part {
                static ["made"] = 6;
                static ["count"](): number { return 5; }
                ["a b"](x: number): number { return x + 1; }
                [act](): void { console.log("acted"); }
            }
            export class Two { constructor(n: number); constructor(s: string); constructor(x: number | string) {} }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [lib], [("app.ts", """
            import { act, Part } from "Keys/keys.ts";
            class Sub extends Part { override ["a b"](x: number): number { return x * 10; } }
            function call(p?: Part): number | undefined { return p?.["a b"](2); }
            const key = "a b";
            new Part()[act]();
            console.log(new Part()["a b"](2), call(new Sub()), call(), new Sub()[key](3), Part["count"](), Part["made"]);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("acted\n3 20 undefined 30 5 6\n", run.StandardOutput);
        foreach (var (source, message) in new[]
        {
            ("import { Part } from \"Keys/keys.ts\";\nPart[\"made\"] = 7;", "Write 'Part.made'"),
            ("import { Part } from \"Keys/keys.ts\";\nconst f = (p: Part, k: \"a b\") => p[((): \"a b\" => k)()](1);", "by this key"),
            ("import { Two } from \"Keys/keys.ts\";\nconst make = [Two];", "publishes no constructor value for 'Two'"),
        })
        {
            var refused = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "App", "app.ts", [lib.Module], ("app.ts", source));
            Assert.Contains(refused.Diagnostics.Items, item => item.Message.Contains(message, StringComparison.Ordinal));
        }
    }
}
