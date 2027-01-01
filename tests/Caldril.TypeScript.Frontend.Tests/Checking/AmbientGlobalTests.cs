namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class AmbientGlobalTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AmbientModuleGlobalProvidesJsxToBothItsOwnTypesAndTheConsumer(bool declarationsFirst)
    {
        TypeScriptSourceFile library = new("renderer.d.ts", """
            declare module "renderer" {
                type Tag = keyof JSX.IntrinsicElements;
                export function render(tag: Tag): JSX.Element;
                global {
                    namespace JSX {
                        interface Element { readonly view: true }
                        interface IntrinsicElements { box: { size: number } }
                    }
                }
            }
            """);
        TypeScriptSourceFile source = new("app.tsx", """
            import { render } from "renderer";
            const expected: JSX.Element = render("box");
            const actual = <box size={1} />;
            const ready = actual.view;
            """);
        var result = TypeScriptCompiler.Analyze(declarationsFirst ? [library, source] : [source, library], AnalysisFixtures.Jsx);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("true", result.TypeAt(source.Path, source.Text.IndexOf(".view", StringComparison.Ordinal) + 1)?.Display);
        Assert.Equal(library.Path, result.SymbolAt(source.Path, source.Text.IndexOf("size", StringComparison.Ordinal))?.Key.Path);
    }

    [Fact]
    public void AugmentationsUseTheGlobalArrayAndCanReferenceImportsOfTheirAmbientModule()
    {
        const string text = "import 'array'; const n = [1].getA().x;";
        var result = TypeScriptCompiler.Analyze([
            new("array.d.ts", """
                declare module "A" { class A { x: number; } }
                declare module "array" {
                    import { A } from "A";
                    global { interface Array<T> { getA(): A; } }
                }
                """),
            new("app.ts", text),
        ]);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("number", result.TypeAt("app.ts", text.IndexOf(".x", StringComparison.Ordinal) + 1)?.Display);
        Assert.Equal("array.d.ts", result.SymbolAt("app.ts", text.IndexOf("getA", StringComparison.Ordinal))?.Key.Path);
    }

    [Fact]
    public void GlobalWrapperBaseResolvesBeforeAmbientModulesAreMerged()
    {
        const string text = "import \"helpers\";\nconst n: number = \"hello\".source;";
        var result = TypeScriptCompiler.Analyze([
            new("augment.d.ts", """
                declare module "model" { export interface Extra { readonly source: number; } }
                declare module "helpers" {
                    import { Extra } from "model";
                    global { interface String extends Extra {} }
                }
                """),
            new("main.ts", text),
        ], AnalysisFixtures.Scripts);
        var error = Assert.Single(result.Diagnostics.Items, d => result.SourcePaths[d.Span.Source.Value - 1] == "main.ts");
        Assert.Equal("TS2339", error.ExternalCode);
        Assert.Equal("source", text[error.Span.Start..error.Span.End]);
    }
}
