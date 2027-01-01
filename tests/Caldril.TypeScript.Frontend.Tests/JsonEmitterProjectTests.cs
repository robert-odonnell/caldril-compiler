using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class JsonEmitterProjectTests
{
    private const string Import = "import { emit, emitAny, Edge, Labeled, Vertex, Wire, Arc } from 'Output/lib.ts';\n";
    private static Task<TypeScriptLibrary> Library() => TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Output", [], ("lib.ts", """
        export function emit(data: JsonValue): void { console.log(JSON.stringify(data)); }
        export class Edge { constructor(readonly from: string, readonly to: string) {} }
        export class Labeled extends Edge { constructor(from: string, to: string, readonly label: string) { super(from, to); } }
        export class Vertex { constructor(readonly key: string) {} }
        export class Wire { constructor(readonly src: Vertex, readonly dst: Vertex | null, readonly w: number) {} }
        export class Arc { constructor(readonly from: Edge, readonly w: number) {} }
        export function emitAny(data: JsonValue | Edge): void { if (data instanceof Edge) console.log(data.from); else console.log(JSON.stringify(data)); }
        """));

    private static async Task<TypeScriptCompilation> Compile(string program)
    {
        var library = await Library();
        return await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", Import + program));
    }

    private static async Task<Diagnostic> Error(string program) =>
        Assert.Single((await Compile(program)).Diagnostics.Items);

    // Advice about copying fields is supplied by the typed layout.
    private static async Task<DiagnosticSnapshot> LayoutAsync(string program)
    {
        var library = await Library();
        var project = new TypeScriptProject("app", [new("app.ts", Import + program)], "app.ts", [library.Module])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        return CompileDiagnostics.Check(project).Diagnostics;
    }

    [Fact]
    public async Task ClassArgumentHasAdviceOnTypeScriptError()
    {
        var error = Assert.Single((await LayoutAsync("const rel = new Edge('a','b'); emit(rel);")).Items);
        Assert.Equal("TS2345", error.ExternalCode);
        Assert.Contains(error.Notes, note => note.Message.Contains("{ from: rel.from, to: rel.to }", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("const rel = new Edge('a','b'); emit({ rel });", "{ from: rel.from, to: rel.to }")]
    [InlineData("class Link { private hidden = 1; start = 2; end = 3; f() {} } const link = new Link(); emit({ x: link });", "{ start: link.start, end: link.end }")]
    [InlineData("class Empty { f() {} } const empty = new Empty(); emit({ empty });", "from its fields.")]
    [InlineData("emit({ rel: new Edge('a','b') });", "'{ from: edge.from, to: edge.to }', with the instance bound to 'edge'.")]
    [InlineData("const l = new Labeled('a','b','c'); emit({ l });", "'{ label: l.label, from: l.from, to: l.to }'")]
    [InlineData("const wire = new Wire(new Vertex('a'), null, 1); emit({ wire });", "'{ src: wire.src.key, dst: wire.dst?.key ?? null, w: wire.w }'")]
    [InlineData("const arc = new Arc(new Edge('a','b'), 1); emit({ arc });", "'{ w: arc.w }'. 'from' holds a class instance too. Build it from its fields the same way.")]
    public async Task ClassFields(string program, string advice)
    {
        // CMP-SOURCE-009(1). A field remedy belongs with the TypeScript error.
        var error = Assert.Single((await LayoutAsync(program)).Items);
        Assert.Equal("TS2345", error.ExternalCode);
        Assert.Equal(DiagnosticRefusal.None, error.Refusal);
        var note = Assert.Single(error.Notes, n => n.Message.Contains(advice, StringComparison.Ordinal));
        Assert.True(note.Span.IsValid);
        Assert.NotEqual(error.Span, note.Span);
    }

    [Fact]
    public async Task FreshOuterDictionaryDoesNotCopyArrayValues()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await Library()], [("app.ts", Import + """
            const values = ["one"];
            const m = new Map<string, string[]>([["a", values]]);
            const dict = Object.fromEntries([...m]);
            values.push("two");
            emit(dict);
            """)]);
        Assert.Equal((0, "{\"a\":[\"one\",\"two\"]}\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task FreshDictionary()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await Library()], [("app.ts", Import + """
            const m = new Map<string, number>();
            m.set("x", 2);
            emit({ data: Object.fromEntries([["x", 1]]) });
            emit({ d: Object.fromEntries([...m]) });
            emit(Object.fromEntries([...m]));
            emitAny(Object.fromEntries([...m]));
            """)]);
        Assert.Equal("""
            {"data":{"x":1}}
            {"d":{"x":2}}
            {"x":2}
            {"x":2}
            """.ReplaceLineEndings("\n") + "\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnImportedClassFitsItsOwnUnionArm()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await Library()],
            [("app.ts", Import + "emitAny(new Edge('e', 'f'));")]);
        Assert.Equal((0, "e\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("emit(r);", """{"a":["x"]}""")]
    [InlineData("emit({ groups: r });", """{"groups":{"a":["x"]}}""")]
    public async Task DictionaryOfArrays(string call, string expected)
    {
        var program = "const r: Record<string, string[]> = { a: ['x'] }; " + call;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await Library()], [("app.ts", Import + program)]);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("emit('x' as number);", "'x' as number", "TS2352", "Conversion of type 'string' to type 'number' may be a mistake because neither type sufficiently overlaps with the other. If this was intentional, convert the expression to 'unknown' first.")]
    [InlineData("class A { m(): void; } emit(1);", "m", "TS2391", "Function implementation is missing or not immediately following the declaration.")]
    [InlineData("function missing(): void; emit(1);", "missing", "TS2391", "Function implementation is missing or not immediately following the declaration.")]
    [InlineData("class A { constructor(); } emit(1);", "constructor", "TS2390", "Constructor implementation is missing.")]
    public async Task CheckerError(string program, string site, string code, string message)
    {
        var error = await Error(program);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(message, error.Message);
        Assert.Equal(Import.Length + program.IndexOf(site, StringComparison.Ordinal), error.Span.Start);
        Assert.Equal(site.Length, error.Span.Length);
    }

    [Fact]
    public async Task CheckedAssertion()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [await Library()], [("app.ts", Import + "emit('x' as unknown as number);")], expectedTrap: "TypeMismatch");
        Assert.NotEqual(0, run.ExitCode);
    }
}
