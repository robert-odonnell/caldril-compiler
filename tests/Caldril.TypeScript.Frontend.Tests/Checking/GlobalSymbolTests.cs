using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class GlobalSymbolTests
{
    [Fact]
    public void FirstUmdGlobalWinsAndReportsTheOriginalMember()
    {
        const string script = "const result = Alpha.value;";
        var analysis = TypeScriptCompiler.Analyze([
            new("v1/index.d.ts", "export as namespace Alpha; export var value: string;"),
            new("v2/index.d.ts", "export as namespace Alpha; export var value: number;"),
            new("app.ts", script),
        ], AnalysisFixtures.Scripts);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("string", analysis.TypeAt("app.ts", script.IndexOf("result", StringComparison.Ordinal))?.Display);
        Assert.Equal("v1/index.d.ts", analysis.SymbolAt("app.ts", script.IndexOf("value", StringComparison.Ordinal))?.Key.Path);
    }

    [Fact]
    public void UmdAliasCanTargetAnExportAssignment()
    {
        const string script = "const result = convert();";
        var analysis = TypeScriptCompiler.Analyze([
            new("api.d.ts", "declare function run(): number; export = run; export as namespace convert;"),
            new("app.ts", script),
        ], AnalysisFixtures.Scripts);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("number", analysis.TypeAt("app.ts", script.IndexOf("result", StringComparison.Ordinal))?.Display);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InAModuleOnlyUmdValueUsesRequireAnImport(bool allowUmdGlobalAccess)
    {
        const string text = "export {}; declare const item: API.Item; const y = API.value;";
        var diagnostics = new DiagnosticBag();
        var program = ParsedSources.ParseForAnalysis([
            new("lib.d.ts", "export interface Item {} export var value: number; export as namespace API;"),
            new("main.ts", text),
        ], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        var checker = new Checker(program.Files, new CompilerOptions { AllowUmdGlobalAccess = allowUmdGlobalAccess },
            moduleHost: new(static _ => null));
        var errors = checker.GetDiagnostics(program.Files[1]);
        if (allowUmdGlobalAccess)
            Assert.Empty(errors);
        var error = Assert.Single(allowUmdGlobalAccess ? checker.GetSuggestionDiagnostics(program.Files[1]) : errors,
            d => d.Code == 2686);
        Assert.Equal(text.LastIndexOf("API", StringComparison.Ordinal), error.Pos);
        Assert.Equal(error.Pos + 3, error.End);
    }

    [Theory]
    [InlineData("var globalThis: number;")]
    [InlineData("namespace globalThis { export const n = 1; }")]
    public void ScriptDeclarationsConflictWithBuiltInGlobalThis(string text)
    {
        var result = TypeScriptCompiler.Analyze([new("app.ts", text)], AnalysisFixtures.Scripts);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2397");
        Assert.Equal(text.IndexOf("globalThis", StringComparison.Ordinal), error.Span.Start);
        Assert.Equal("globalThis".Length, error.Span.Length);

        var local = TypeScriptCompiler.Analyze([new("app.ts", "export {}; " + text)]);
        Assert.DoesNotContain(local.Diagnostics.Items, d => d.ExternalCode == "TS2397");
    }
}
