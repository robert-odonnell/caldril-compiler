namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // conformance/externalModules/typeOnly/allowsImportingTsExtension.ts.
    // Even an empty binding list loads a module.
    [Theory]
    [InlineData("import {} from './api.d.ts';")]
    [InlineData("import { type T } from './api.d.ts';")]
    [InlineData("export * from './api.d.ts';")]
    [InlineData("const load = import('./api.d.ts');")]
    public async Task DeclarationFileIsNeverARuntimeModule(string text)
    {
        var analysis = await AnalyzeNonProjectFilesAsync("api.d.ts", new("main.ts", text), new("api.d.ts", "export interface T {}"));
        var offset = text.IndexOf('\'', StringComparison.Ordinal);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2846");
        Assert.Equal((1, offset, offset + "'./api.d.ts'".Length), (error.Span.Source.Value, error.Span.Start, error.Span.End));
    }

    [Theory]
    [InlineData("import type { T } from './api.d.ts';")]
    [InlineData("type Public = import('./api.d.ts').T;")]
    [InlineData("export type * from './api.d.ts';")]
    [InlineData("export * from './api.ts';")]
    public void TypeImportsAndRillSourcePathsRemainLegal(string text)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("api.d.ts", "export interface T {}"), new("api.ts", "export const x = 1;"),
            new("main.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
    }

    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(true, false, 0)]
    [InlineData(false, true, 0)]
    public void ExplicitSourceExtensionsFollowTheProgramOptions(bool allowImportingTsExtensions,
        bool rewriteRelativeImportExtensions, int count)
    {
        const string source = "import type { A } from './a.ts'; import {} from './a.ts';";
        var result = NativeProgramTests.Check(new { module = "ESNext", allowImportingTsExtensions, rewriteRelativeImportExtensions },
            ("/a.ts", "export interface A {}"), ("/main.ts", source));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 5097);
        Assert.Equal(count == 0 ? Array.Empty<int>() : [source.LastIndexOf("'./a.ts'", StringComparison.Ordinal)],
            errors.Select(row => row[2].GetInt32()));
    }
}
