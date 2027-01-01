using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ImportAnalysisTests
{
    [Fact]
    public void ImportTypesResolveExportedSymbolsAndApplyTypeArguments()
    {
        const string library = "export interface Box<T> { value: T } export const answer: number = 42;";
        const string use = """
            declare const box: import("./lib").Box<string>;
            const result = box.value;
            const number: typeof import("./lib").answer = 4;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", use), new("lib.ts", library)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        foreach (var name in new[] { "Box", "answer", "value" })
        {
            var symbol = Assert.Single(analysis.Symbols, item => item.Name == name);
            Assert.Same(symbol, analysis.SymbolAt("use.ts", use.IndexOf(name, StringComparison.Ordinal)));
            Assert.Single(symbol.References);
        }
        Assert.Equal("string", analysis.TypeAt("use.ts", use.IndexOf("result", StringComparison.Ordinal))?.Display);
        Assert.Equal("number", analysis.TypeAt("use.ts", use.IndexOf("answer", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void ImportExpressionsExposeTheModuleThroughAwaitAndTypeof()
    {
        const string library = "export const colour: string = 'blue';";
        const string use = """
            async function load() {
                const module: typeof import("./lib") = await import("./lib");
                return module.colour;
            }
            """;
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", use), new("lib.ts", library)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        var position = use.LastIndexOf("colour", StringComparison.Ordinal);
        Assert.Same(analysis.SymbolAt("lib.ts", library.IndexOf("colour", StringComparison.Ordinal)),
            Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt("use.ts", position)));
        Assert.Equal("string", analysis.TypeAt("use.ts", position)?.Display);
        Assert.StartsWith("Promise<", analysis.TypeAt("use.ts", use.LastIndexOf("import", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void MetaUsesTheAmbientInterfaceAndMarksItsFileAsAModule()
    {
        const string library = "interface ImportMeta { url: string } const path = 1;";
        const string use = "const path = import.meta.url;";
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", use), new("globals.ts", library)], AnalysisFixtures.Scripts);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal("string", analysis.TypeAt("use.ts", use.IndexOf("path", StringComparison.Ordinal))?.Display);
        Assert.Single(Assert.Single(analysis.Symbols, symbol => symbol.Name == "url").References);
    }

    [Fact]
    public void AmbientModulesUseOnlySuppliedDeclarations()
    {
        const string library = """
            declare module "device" { export const port: number; }
            declare module "*.css" { export const style: string; }
            """;
        const string use = """
            import { port } from "device";
            declare const theme: typeof import("./theme.css");
            const line = theme.style + port;
            """;
        var analysis = TypeScriptCompiler.Analyze([new("use.ts", use), new("ambient.d.ts", library)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal("string", analysis.TypeAt("use.ts", use.IndexOf("line", StringComparison.Ordinal))?.Display);
        Assert.Equal("number", analysis.TypeAt("use.ts", use.LastIndexOf("port", StringComparison.Ordinal))?.Display);
        var isolated = TypeScriptCompiler.Analyze([new("use.ts", use)]);
        Assert.Equal(2, isolated.Diagnostics.Items.Count(d => d.ExternalCode == "TS2307"));
    }

    [Theory]
    [InlineData("import('./missing');", "TS2307")]
    [InlineData("import(3);", "TS7036")]
    [InlineData("import './lib' with { type: 3 };", "TS2858")]
    [InlineData("import();", "TS1450")]
    [InlineData("type T = import('./lib').Missing;", "TS2694")]
    [InlineData("type T = import('./lib');", "TS1340")]
    [InlineData("type T = import(number);", "TS1141")]
    [InlineData("type T = import('./lib').Box<string>;", "TS2344")]
    public void ImportErrorsAreTypeScriptDiagnosticsAndKeepLaterNames(string expression, string code)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("use.ts", expression + " const later = 1;"),
            new("lib.ts", "export interface Box<T extends number> { value: T }")]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.All(analysis.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
        Assert.Contains(analysis.Symbols, s => s.Name == "later");
    }
}
