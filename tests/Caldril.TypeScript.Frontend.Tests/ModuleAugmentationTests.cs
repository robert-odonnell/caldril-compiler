using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ModuleAugmentationTests
{
    private static readonly string[] AugmentationErrors = ["TS2671", "TS2667", "TS2666"];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NamedInterfaceDeclarationsAreMergedBeforeAnyFileIsChecked(bool patchFirst)
    {
        TypeScriptSourceFile library = new("lib.ts", "export interface Data { id: number } export declare const data: Data;");
        TypeScriptSourceFile patch = new("patch.ts", """
            import './lib';
            declare module './lib' { interface Data { title: string } }
            declare module './lib' { interface Data { enabled: boolean } }
            """);
        TypeScriptSourceFile use = new("app.ts", """
            import { data } from './lib';
            const title: string = data.title;
            const active: boolean = data.enabled;
            """);
        var analysis = TypeScriptCompiler.Analyze(patchFirst ? [patch, use, library] : [use, library, patch]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal(3, Assert.Single(analysis.Symbols, s => s.Name == "Data").Declarations.Length);
        var title = analysis.SymbolAt("patch.ts", patch.Text.IndexOf("title", StringComparison.Ordinal));
        Assert.NotNull(title);
        var reference = use.Text.LastIndexOf("title", StringComparison.Ordinal);
        Assert.Same(title, analysis.SymbolAt("app.ts", reference));
        Assert.Equal("string", analysis.TypeAt("app.ts", reference)?.Display);
    }

    [Fact]
    public void ReopeningAStarExportAlsoUpdatesItsOriginalDeclaration()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("lib.ts", "export interface Data { id: number } export declare const data: Data;"),
            new("api.ts", "export * from './lib';"),
            new("app.ts", "import { data } from './lib'; const title: string = data.title;"),
            new("patch.ts", "import './api'; declare module './api' { interface Data { title: string } }")]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Single(Assert.Single(analysis.Symbols, s => s.Name == "title" && s.Kind == TypeScriptSymbolKind.Property).References);
    }

    [Fact]
    public void AmbientModuleCanBeReopenedFromASeparateModule()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("lib.d.ts", "declare module 'lib' { export interface Shape { id: number } export const shape: Shape; }"),
            new("app.ts", """
                import { shape } from 'lib';
                declare module 'lib' { interface Shape { title: string } }
                const title: string = shape.title;
                """)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal(2, Assert.Single(analysis.Symbols, s => s.Name == "Shape").Declarations.Length);
    }

    [Fact]
    public void PatternAugmentationAppliesOnlyToTheMatchingNameAndAttributeSet()
    {
        const string source = """
            import * as item from 'typed/file.asset';
            import * as other from 'typed/other.asset';
            import * as css from 'typed/file.asset' with { type: 'css' };
            const original: number = item.base;
            const extra: string = item.added;
            const plain: number = other.base;
            const sheet: string = css.css;
            other.added;
            css.added;
            """;
        var result = TypeScriptCompiler.Analyze([
            new("defs.d.ts", """
                declare module '*.asset' { export const base: number; }
                declare module 'typed/*.asset' with { type: 'css' } { export const css: string; }
                """),
            ModuleAttributeTypeTests.AttributeDeclarations,
            new("app.ts", source),
            new("patch.ts", "export {}; declare module 'typed/file.asset' { export const added: string; }")]);
        Assert.Equal(2, result.Diagnostics.Items.Length);
        Assert.All(result.Diagnostics.Items, d => Assert.Equal("TS2339", d.ExternalCode));
        Assert.Equal(source.IndexOf("other.added", StringComparison.Ordinal) + "other.".Length, result.Diagnostics.Items[0].Span.Start);
        Assert.Equal(source.LastIndexOf("added", StringComparison.Ordinal), result.Diagnostics.Items[1].Span.Start);
        Assert.Single(Assert.Single(result.Symbols, s => s.Name == "added").References);
    }

    [Fact]
    public void MissingTargetsAreReportedOnlyOutsideDeclarationContexts()
    {
        const string text = "export {}; declare module './absent' { export const invalid: number; }";
        var analysis = TypeScriptCompiler.Analyze([new("optional.d.ts", text), new("patch.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2664", error.ExternalCode);
        Assert.Equal(2, error.Span.Source.Value);
        Assert.Equal(text.IndexOf("'./absent'", StringComparison.Ordinal), error.Span.Start);
    }

    [Fact]
    public void AValueOnlyExportAssignmentAndIllegalModuleElementsAreDiagnosed()
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("defs.d.ts", """
                declare module 'thing' { const x: string; export = x; }
                declare module 'lib' { export interface Data { a: number } }
                """),
            new("patch.ts", """
                export {};
                declare module 'thing' { export const value: number; }
                declare module 'lib' {
                    import value from 'thing';
                    export {};
                }
                """)]);
        Assert.Equal(AugmentationErrors, analysis.Diagnostics.Items.Select(d => d.ExternalCode));
    }

    [Fact]
    public async Task AnalysisOnlyExportsCannotReachCompilation()
    {
        TypeScriptSourceFile patch = new("app.ts", "import './lib'; declare module './lib' { export const extra: number; }");
        TypeScriptSourceFile library = new("lib.ts", "export const id = 1;");
        var analysis = TypeScriptCompiler.Analyze([patch, library]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.True(Assert.Single(analysis.Symbols, s => s.Name == "extra").IsExported);
        var compilation = await Toolchain.CompileWithRuntimeAsync(new("p", [patch, library], patch.Path, []));
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile);
    }
}
