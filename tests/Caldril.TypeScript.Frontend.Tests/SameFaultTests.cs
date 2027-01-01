using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// TypeScript can issue multiple diagnostics. The profile must not add a refusal of the same thing.
public sealed class SameFaultTests
{
    // spec: CMP-SOURCE-009(1)
    [Theory]
    [InlineData("export {}; const await = 1;", "TS1262")]
    [InlineData("export {}; with ({}) {}", "TS1101 TS2410")]
    [InlineData("class C { value; }", "TS7008")]
    [InlineData("module M { export const value = 1; }", "TS1540")]
    [InlineData("class C { static async count: number = 1; }", "TS1042")]
    [InlineData("const text: string | null = 'a'; const n = JSON.parse(text ?? '', 1);", "TS2769")]
    [InlineData("class C { constructor(public [a]: [number]) {} }", "TS1187")]
    [InlineData("export {}; const f = 2; export = f;", "TS1203")]
    [InlineData("const f = () => { break; };", "TS1107")]
    [InlineData("break;", "TS1105")]
    [InlineData("function f(c: boolean): number { if (c) { return 1; } }", "TS2366")]
    [InlineData("class G { get v(): number { } }", "TS2378 TS2355")]
    [InlineData("import { kebab } from './missing.ts'; console.log(kebab('a')); console.log(kebab('b'));", "ReferenceReadFailed TS2307")]
    [InlineData("for (const x: string in { a: 1 }) { console.log(x); }", "TS2404")]
    [InlineData("for (const x = 1 in { a: 1 }) { console.log(x); }", "TS1189")]
    [InlineData("for (const [x] in { a: 1 }) { console.log(1); }", "TS2491")]
    [InlineData("for (const x in 5) { console.log(1); }", "TS2407")]
    [InlineData("class A { x = 1; } class B extends A { constructor() { console.log(this.x); super(); } }", "TS17009")]
    [InlineData("class A { m() {} } class B extends A { constructor() { super.m(); super(); } }", "TS17011")]
    [InlineData("class A { x = 1; } class B extends A { constructor() { console.log(1); } }", "TS2377")]
    [InlineData("const n = 1; n();", "TS2349")]
    [InlineData("const o: { a?: number } = {}; o.a?.();", "TS2349")]
    public async Task NoProfileRefusalDuplicatesTypeScriptErrors(string source, string code)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Equal(code.Split(' '), result.Diagnostics.Items.Select(d => d.ExternalCode ?? d.Code.ToString()));
        Assert.All(result.Diagnostics.Items, error => Assert.Equal(DiagnosticRefusal.None, error.Refusal));
    }

    // spec: CMP-SOURCE-009(1)
    [Theory]
    [InlineData("class A { x = 1; } class B extends A { constructor() { console.log(1); { super(); } } }")]
    [InlineData("class A { x = 1; } class B extends A { constructor() { super(); super(); } }")]
    [InlineData("function f() {} const g = f.bind; console.log(typeof g);")]
    public async Task OneRefusalStandsAlone(string source) =>
        Assert.NotEqual(DiagnosticRefusal.None, Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items).Refusal);

    // An import that is wrong is not also called unused.
    // spec: CMP-SOURCE-009(1)
    [Theory]
    [InlineData("import { missing } from './part.ts';", "TS2305")]
    [InlineData("import { x } from './part.ts'; const x = 1; console.log(x);", "TS2440")]
    [InlineData("import defer * as part from './part.ts';", null)]
    public async Task AWrongImportIsNotCalledUnused(string source, string? code)
    {
        var project = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Wrong", null, [], ("main.ts", source), ("part.ts", "export const x = 1;"));
        Assert.Equal(code, Assert.Single(project.Diagnostics.Items).ExternalCode);
    }

    // A loop inside a refused one has its own mistake.
    // spec: CMP-SOURCE-009(1)
    [Fact]
    public async Task ANestedLoopsErrorIsNotTheOuterLoops()
    {
        var items = (await CompileDiagnostics.CheckAsync("for (const x in [1]) { for (const y: string in { a: 1 }) { console.log(y); } }")).Items;
        Assert.Equal([null, "TS2404"], items.OrderBy(d => d.Span.Start).Select(static d => d.ExternalCode));
    }

    // A refusal of its own is still made beside an error about something else.
    // spec: CMP-SOURCE-009(1)
    [Fact]
    public async Task AnotherMistakeInTheSameStatementIsReported()
    {
        var items = (await CompileDiagnostics.CheckAsync("const pair: [boolean, string] = [1 == (2 as number | string), 2];")).Items;
        Assert.Contains(items, static d => d.ExternalCode == "TS2322");
        Assert.Contains(items, static d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }

    // spec: CMP-SOURCE-006(4). TypeScript accepts each of these, so none carries its code.
    [Theory]
    [InlineData("const d = new Date(0); console.log(+d);", DiagnosticRefusal.OutOfProfile)]
    [InlineData("const d = new Date(0); console.log(d + 'x');", DiagnosticRefusal.OutOfProfile)]
    [InlineData("const xs = []; xs.push(1); const ints: number[] = xs; xs.push('x');", DiagnosticRefusal.OutOfProfile)]
    [InlineData("class A { constructor(f: () => void) {} } class B extends A { m(): void {} constructor() { super(() => this.m()); } }", DiagnosticRefusal.OutOfProfile)]
    [InlineData("class console { }", DiagnosticRefusal.NotBuiltYet)]
    public async Task WhatTypeScriptAcceptsIsRefusedAsRills(string source, DiagnosticRefusal kind)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("a.ts", source)]).Diagnostics.Items);
        var error = Assert.Single((await CompileDiagnostics.CheckAsync(source)).Items);
        Assert.Equal((null, kind), (error.ExternalCode, error.Refusal));
    }
}
