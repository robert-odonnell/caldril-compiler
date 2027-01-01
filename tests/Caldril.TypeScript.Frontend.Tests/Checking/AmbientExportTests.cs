namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class AmbientExportTests
{
    // compiler/mixedExports.ts. Export modifiers alone leave implicit exports enabled.
    [Fact]
    public void AmbientOverloadsAndMergedInterfacesShareImplicitExports()
    {
        const string source = """
            declare namespace N {
                function f(): void;
                export function f(x: number): void;
                function f(x: string): void;
                export interface X { a: number }
                interface X { b: string }
            }
            """;
        var result = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Empty(result.Diagnostics.Items);
    }

    [Fact]
    public void ExplicitExportListDisablesImplicitExportsInTheAmbientNamespace()
    {
        const string source = """
            declare namespace N {
                export {};
                function f(): void;
                export function f(x: string): void;
                export interface X {}
                interface X {}
            }
            """;
        var result = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Equal([("TS2383", "f"), ("TS2395", "X"), ("TS2395", "X")],
            result.Diagnostics.Items.Select(d => (d.ExternalCode ?? "", source[d.Span.Start..d.Span.End])));
    }
}
