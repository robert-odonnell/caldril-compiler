using System.Collections.Immutable;
using System.Text.Json;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // importAttributes2.ts and typeOnlyESMImportFromCJS.ts.
    // The analysis library lacks ImportAttributes. Ordinary compilation supplies it.
    [Theory]
    [InlineData("export {} from './lib.ts' with {}; export * from './lib.ts' with { type: 'json' };")]
    [InlineData("import type {} from './lib.ts' with { 'resolution-mode': 'import' };")]
    [InlineData("type T = typeof import('./lib.ts', { with: { 'resolution-mode': 'require' } });")]
    public async Task CompilationSuppliesImportAttributesEvenOnTypeOnlyImports(string text)
    {
        var files = new[] { new { path = "lib.ts", text = "export const x = 1;" }, new { path = "main.ts", text } };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.Equal("module", result.Outcome);
        Assert.Empty(result.CheckerErrors!);
        Assert.Empty(result.Diagnostics);

        var inputs = files.Select(f => new TypeScriptSourceFile(f.path, f.text)).ToImmutableArray();
        var missing = TypeScriptCompiler.Analyze(inputs);
        var error = Assert.Single(missing.Diagnostics.Items);
        Assert.Equal("TS2318", error.ExternalCode);
        Assert.Contains("ImportAttributes", error.Message);
        var options = new TypeScriptAnalysisOptions([new("lib.d.ts", ProfileLibrary.Text()),
            new("attributes.d.ts", "interface ImportAttributes { [key: string]: string }")]);
        Assert.Empty(TypeScriptCompiler.Analyze(inputs, options).Diagnostics.Items);
    }

    // importAttributes7.ts. Import options need a
    // global declaration even when the profile refuses dynamic import.
    [Fact]
    public async Task CompilationSuppliesImportOptionsBeforeTheLevelCheck()
    {
        const string text = "import('./a.ts', {}); import('./a.ts', {with:{}});";
        var files = new[] { new { path = "a.ts", text = "export const n = 1;" }, new { path = "main.ts", text } };
        var report = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.False(report.EnteredLowering);
        Assert.Equal("refused", report.Outcome);
        Assert.Empty(report.CheckerErrors!);
        Assert.Equal(2, report.Diagnostics.Count(d => d.Refusal == "OutOfProfile" &&
            d.Message == "Dynamic import with `import()` is not in Caldril at level 4. Use a static import declaration."));
        var sources = files.Select(f => new TypeScriptSourceFile(f.path, f.text)).ToImmutableArray();
        var error = Assert.Single(TypeScriptCompiler.Analyze(sources).Diagnostics.Items);
        Assert.Equal("TS2318", error.ExternalCode);
        var options = new TypeScriptAnalysisOptions([new("lib.d.ts", ProfileLibrary.Text()),
            new("options.d.ts", "interface ImportCallOptions { with?: {} }")]);
        Assert.Empty(TypeScriptCompiler.Analyze(sources, options).Diagnostics.Items);
    }
}
