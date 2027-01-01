namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ExternalModuleMemberTests
{
    private const string Api = """
        declare const api: { readonly version: string; "do-work"(id: number): boolean; };
        export = api;
        """;

    [Theory]
    [InlineData("export default format;")]
    [InlineData("export = format;")]
    public void ExportAssignmentsRetainTheReferencedFunctionAndItsType(string assignment)
    {
        var source = "function format(input: string): string { return input; } " + assignment;
        var analysis = TypeScriptCompiler.Analyze([new("api.cts", source)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var function = Assert.Single(analysis.Symbols, s => s.Name == "format");
        var use = source.LastIndexOf("format", StringComparison.Ordinal);
        Assert.Same(function, analysis.SymbolAt("api.cts", use));
        Assert.Equal("(input: string) => string", analysis.TypeAt("api.cts", use)?.Display);
    }

    [Fact]
    public void NamedImportsAndReExportsFollowPropertiesOfTheAssignedObject()
    {
        const string source = """
            import { version, "do-work" as execute } from "./api.cjs";
            import { run } from "./barrel.js";
            const name = version.toUpperCase();
            const ok = execute(1);
            const viaBarrel = run(2);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("entry.ts", source), new("api.d.cts", Api),
            new("barrel.ts", "export { \"do-work\" as run } from './api.cjs';")]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("string", analysis.TypeAt("entry.ts", source.IndexOf("name", StringComparison.Ordinal))?.Display);
        var method = Assert.Single(analysis.Symbols, s => s.Name == "do-work");
        foreach (var call in new[] { "execute(1)", "run(2)" })
            Assert.Same(method, analysis.SymbolAt("entry.ts", source.IndexOf(call, StringComparison.Ordinal)));
        foreach (var name in new[] { "ok", "viaBarrel" })
            Assert.Equal("boolean", analysis.TypeAt("entry.ts", source.IndexOf(name, StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void SupplementalTypesCanShareANamedImportWithAConstructorProperty()
    {
        const string source = """
            import { Point, Other } from "./graphics.cjs";
            const pt: Point = new Point(1);
            const val = pt.x;
            const prop: Other = { y: "yes" };
            const inline: import("./graphics.cjs").Other = prop;
            const text = inline.y;
            """;
        const string graphics = """
            declare const graphics: { Point: new (x: number) => Point; };
            export interface Point { x: number; }
            export interface Other { y: string; }
            export = graphics;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("entry.ts", source), new("graphics.d.cts", graphics)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("number", analysis.TypeAt("entry.ts", source.IndexOf("val", StringComparison.Ordinal))?.Display);
        Assert.Equal("string", analysis.TypeAt("entry.ts", source.IndexOf("text", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void ImportingTheSameDualNameTwiceDoesNotCreateSymbolsWithoutDeclarations()
    {
        const string library = """
            declare const api: { Point: new () => Point };
            export interface Point { x: number }
            export = api;
            """;
        const string use = """
            import { Point } from "./api.cjs";
            const p: Point = new Point();
            type Constructor = typeof Point;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", use), new("b.ts", use), new("api.d.cts", library)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var points = analysis.Symbols.Where(s => s.Name == "Point").ToArray();
        Assert.Equal(2, points.Length);
        var value = Assert.Single(points, s => s.Kind == TypeScriptSymbolKind.Property);
        var type = Assert.Single(points, s => s.Kind == TypeScriptSymbolKind.Interface);
        Assert.All(points, s => Assert.Single(s.Declarations));
        foreach (var path in new[] { "a.ts", "b.ts" })
        {
            Assert.Same(type, analysis.SymbolAt(path, use.IndexOf(": Point", StringComparison.Ordinal) + 2));
            Assert.Same(value, analysis.SymbolAt(path, use.IndexOf("Point()", StringComparison.Ordinal)));
            Assert.Same(value, analysis.SymbolAt(path, use.LastIndexOf("Point", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void InheritedObjectMembersAreNotExportsAndCallsCheckArguments()
    {
        const string source = """
            import { toString, missing, "do-work" as execute } from "./api.cjs";
            execute(false);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("entry.ts", source), new("api.d.cts", Api)]);
        Assert.Equal(["TS2305", "TS2305", "TS2345"], analysis.Diagnostics.Items.Select(d => d.ExternalCode));
    }
}
