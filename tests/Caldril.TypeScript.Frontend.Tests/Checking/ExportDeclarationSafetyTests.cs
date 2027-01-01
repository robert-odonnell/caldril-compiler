namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ExportDeclarationSafetyTests
{
    // TypeScript profile §1, rule 4. An error in an unused declaration
    // refuses compilation. Covers externalModules/exportNonLocalDeclarations.ts.
    [Fact]
    public async Task UnusedPrimitiveExportsAreErrorsEvenWithoutAnImporter()
    {
        var source = new TypeScriptSourceFile("main.ts", "export { string };\nexport type { number };\n");
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Equal([(9, 15), (33, 39)], result.Diagnostics.Items
            .Where(error => error.ExternalCode == "TS2661")
            .Select(error => (error.Span.Start, error.Span.End)));
        Assert.DoesNotContain(result.Diagnostics.Items, error => error.Message.Contains("Internal error", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("CommonJS")]
    [InlineData("ESNext")]
    public void PrimitiveExportErrorsAreIndependentOfModuleFormat(string module)
    {
        var result = NativeProgramTests.Check(new { noLib = true, module },
            ("/main.ts", "export type { number as Count };"));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(),
            row => row[0].GetString() == "/main.ts");
        Assert.Equal((2661, 14, 20), (error[1].GetInt32(), error[2].GetInt32(), error[3].GetInt32()));
    }

    [Fact]
    public void LocalBindingsAndReExportsCanUseTheSameSpelling()
    {
        var result = TypeScriptCompiler.Analyze([
            new("a.ts", "const string = 1; export { string };"),
            new("b.ts", "export { string as number } from './a.ts';"),
        ]);
        Assert.Empty(result.Diagnostics.Items);
    }

    [Theory]
    [InlineData("export function exports() { return 1; } export function require() { return 'require'; }")]
    [InlineData("let Object = 0; export const x = 1;")]
    public async Task CommonJsGeneratedNamesAreNotReservedByDefault(string text)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", "main.ts", [], ("main.ts", text));
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode == "TS2441");
    }
}
