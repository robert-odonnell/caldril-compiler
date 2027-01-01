namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SideEffectImportTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void UncheckedImportOptionOnlyControlsBareImports(bool? noUncheckedSideEffectImports, bool checkBareImport)
    {
        const string source = "import './setup'; import { x } from './api';";
        var result = NativeProgramTests.Check(new { noLib = true, noUncheckedSideEffectImports }, ("/app.ts", source));
        var errors = result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/app.ts").Select(row => row[1].GetInt32()).ToArray();
        Assert.Equal<int>(checkBareImport ? [2882, 2307] : [2307], errors);
    }

    [Theory]
    [InlineData("setup.ts", "var initialized = true;")]
    [InlineData("setup.d.ts", "declare var initialized: boolean;")]
    public void BareImportCanLoadAGlobalScript(string path, string source)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new(path, source),
            new("main.ts", "import './setup'; const ready: boolean = initialized;")], AnalysisFixtures.Scripts);
        Assert.Empty(analysis.Diagnostics.Items);
    }

    [Theory]
    [InlineData("import {} from './setup';")]
    [InlineData("import { initialized } from './setup';")]
    [InlineData("type Setup = typeof import('./setup');")]
    public void RequestingAModuleFromAGlobalScriptStillReportsTheSpecifier(string source)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("setup.ts", "var initialized = true;"),
            new("main.ts", source)], AnalysisFixtures.Scripts);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2306", error.ExternalCode);
        var start = source.IndexOf("'./setup'", StringComparison.Ordinal);
        Assert.Equal(start, error.Span.Start);
        Assert.Equal(start + "'./setup'".Length, error.Span.End);
    }
}
