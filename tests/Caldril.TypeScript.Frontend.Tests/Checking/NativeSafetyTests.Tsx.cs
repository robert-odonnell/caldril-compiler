using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // conformance/moduleResolution/allowImportingTsExtensions.ts.
    // Analysis without a JSX option checks the link. Even a TSX
    // target containing no JSX triggers TS6142 on the module specifier.
    [Theory]
    [InlineData("import {} from './tsx.tsx';", "", 15, 26)]
    [InlineData("import {} from './tsx.tsx';", "export {};", 15, 26)]
    [InlineData("import './tsx.tsx';", "export {};", 7, 18)]
    [InlineData("import type {} from './tsx.tsx';", "export {};", 20, 31)]
    [InlineData("import { value } from './tsx.tsx';", "export const value = 1;", 22, 33)]
    [InlineData("import type { T } from './tsx.tsx';", "export type T = number;", 23, 34)]
    [InlineData("export * from './tsx.tsx';", "export const value = 1;", 14, 25)]
    [InlineData("export { value } from './tsx.tsx';", "export const value = 1;", 22, 33)]
    [InlineData("export type { T } from './tsx.tsx';", "export type T = number;", 23, 34)]
    [InlineData("import {} from './tsx.ts';", "export {};", 15, 25)]
    [InlineData("import type {} from './tsx.d.ts';", "export {};", 20, 32)]
    public async Task TsxLinksRequireJsxInAnalysisAndAreInvalidProjectInputs(string text, string target, int start, int end)
    {
        var analysis = await AnalyzeNonProjectFilesAsync("tsx.tsx", new("main.ts", text), new("tsx.tsx", target));
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal(("TS6142", 1, start, end), (error.ExternalCode, error.Span.Source.Value, error.Span.Start, error.Span.End));
    }

    [Theory]
    [InlineData("export {} from './tsx.tsx';", "tsx.tsx", "rejected")]
    [InlineData("import {} from './tsx.ts';", "tsx.ts", "module")]
    public async Task OnlyManifestSourceKindsCanCompileEvenOnCleanLinks(string text, string target, string expected)
    {
        var files = new[] { new { path = "main.ts", text }, new { path = target, text = "export {};" } };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.Equal(expected, result.Outcome);
        if (expected == "module")
            Assert.Empty(result.CheckerErrors!);
        else
        {
            Assert.Null(result.CheckerErrors);
            Assert.False(result.EnteredLowering);
            Assert.Contains(result.Diagnostics, d => d.Path == target && d.Code == "InputReadFailed");
        }
    }

    [Theory]
    [InlineData("tsx.tsx", "./tsx.tsx")]
    [InlineData("tsx.tsx", "./tsx.ts")]
    [InlineData("tsx.tsx", "./tsx.d.ts")]
    [InlineData("tsx.ts", "./tsx.tsx")]
    [InlineData("tsx.d.ts", "./tsx.tsx")]
    public void AnalysisPreservesJsxAndResolvesTypeImports(string target, string specifier)
    {
        var text = $"import type {{ T }} from '{specifier}'; const value: T = 1;";
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text), new(target, "export type T = number;")], AnalysisFixtures.Jsx);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("number", analysis.TypeAt("main.ts", text.IndexOf("value", StringComparison.Ordinal))?.Display);
    }

    [Theory]
    [InlineData("import {} from './tsx.tsx';", "preserve", true)]
    [InlineData("import './tsx.tsx';", null, false)]
    public void FixtureOptionsCanAllowTsxImports(string text, string? jsx, bool noUncheckedSideEffectImports)
    {
        var result = NativeProgramTests.Check(new { module = "ESNext", allowImportingTsExtensions = true, jsx, noUncheckedSideEffectImports },
            ("/tsx.tsx", "export {};"), ("/main.ts", text));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
    }
}
