namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class UnusedDeclarationSafetyTests
{
    // CMP-HIL-001(1). A TypeScript error in any declaration
    // refuses the program, whether or not anything uses that declaration.
    [Fact]
    public async Task CircularMappedPropertyInUnusedTypeAliasPreventsEmission()
    {
        // compiler/recursivelyExpandingUnionNoStackoverflow.ts
        const string text = """
            type N<T, K extends string> = T | { [P in K]: N<T, K> }[K];

            type M = N<number, "M">;
            """;
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2615");
        Assert.Equal("N<number, \"M\">", text[error.Span.Start..error.Span.End]);
        Assert.Contains("Type of property 'M' circularly references itself in mapped type", error.Message, StringComparison.Ordinal);

        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        var actual = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2615");
        Assert.Equal((error.Span.Start, error.Span.End), (actual.Span.Start, actual.Span.End));
    }

    [Fact]
    public void RecursionThroughAnObjectMemberDoesNotForceAnInfiniteLookup()
    {
        const string text = """
            type Branch<K extends string> = { [P in K]?: Branch<K> };
            type Tree = Branch<"left" | "right">;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("tree.ts", text)]);
        Assert.DoesNotContain(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2615");
    }

    [Fact]
    public async Task ASetterWithNoInferredTypeKeepsBothCheckerSitesWithoutASecondRefusal()
    {
        const string text = "class C { set x(n) {} }";
        var source = new TypeScriptSourceFile("main.ts", text);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Equal([("TS7032", "x"), ("TS7006", "n")],
            result.Diagnostics.Items.Where(d => d.IsError).Select(d => (d.ExternalCode ?? "", text[d.Span.Start..d.Span.End])));

        // CMP-SOURCE-009(1). The older remedy covers the entire setter declaration.
        var older = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(older.Image);
        Assert.Equal([("TS7032", "x"), ("TS7006", "n")],
            older.Diagnostics.Items.Where(d => d.IsError).Select(d => (d.ExternalCode ?? "", text[d.Span.Start..d.Span.End])));
    }

    [Fact]
    public async Task DocumentationLinksAreNotValueExpressionsWhenCompiling()
    {
        // compiler/jsdocLinkToTypeCheckOrder.ts only reports TS2693 and TS2708
        // after the native editor-first probe. Ordinary compilation is clean.
        const string text = """
            interface TextDocument { uri: string; getText(): string }
            namespace NS { export interface Inner { a: number } }
            /** Uses {@link TextDocument} and {@link TextDocument.getText}. Also {@link NS.Inner}. */
            export function f(doc: TextDocument): string { return doc.getText(); }
            """;
        var source = new TypeScriptSourceFile("main.ts", text);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode is "TS2693" or "TS2708");
        Assert.NotNull(result.Image);
    }
}
