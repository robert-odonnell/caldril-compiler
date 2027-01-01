namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ImportAttributeGrammarTests
{
    private static (int Code, string Span)[] Errors(string source, string module, string path)
    {
        var result = NativeProgramTests.Check(new { noLib = true, module, target = "es2022" },
            ("/lib.d.ts", "interface ImportAttributes { [key: string]: string }"),
            ("/mod.ts", "export const a = 1;"), (path, source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == path)
            .Select(row => (row[1].GetInt32(), source[row[2].GetInt32()..row[3].GetInt32()])).ToArray();
    }

    // importAttributes2.ts and nodeModulesImportAttributes.ts
    [Theory]
    [InlineData("ES2015", "/main.ts", 2823)]
    [InlineData("CommonJS", "/main.ts", 2823)]
    [InlineData("Node16", "/main.cts", 2823)]
    [InlineData("Node18", "/main.cts", 2856)]
    [InlineData("NodeNext", "/main.mts", 0)]
    [InlineData("Preserve", "/main.ts", 0)]
    [InlineData("ESNext", "/main.ts", 0)]
    public void ModuleKindPrecedesEmitFormat(string module, string path, int code)
    {
        const string attributes = "with { type: 'json' }";
        var errors = Errors($"export * as ns from './mod.js' {attributes};", module, path);
        if (code == 0)
            Assert.Empty(errors);
        else
            Assert.Equal((code, attributes), Assert.Single(errors));
    }

    [Theory]
    [InlineData("import type {} from './mod' with { 'resolution-mode': 'bad' };", 1453, "'bad'")]
    [InlineData("export type {} from './mod' with { 'resolution-mode': 'bad' };", 1453, "'bad'")]
    [InlineData("type T = typeof import('./mod', { with: { 'resolution-mode': 'bad' } });", 1453, "'bad'")]
    [InlineData("import './mod' with { 'resolution-mode': 'require' };", 1454, "with { 'resolution-mode': 'require' }")]
    public void ResolutionModeBlamesTheValueOrTheWholeList(string source, int code, string span) =>
        Assert.Equal((code, span), Assert.Single(Errors(source, "ESNext", "/main.ts")));

    [Fact]
    public void TypeOnlyImportsSkipTheEmitRestriction() =>
        Assert.Empty(Errors("import type {} from './mod' with { 'resolution-mode': 'import' };", "CommonJS", "/main.ts"));

    [Fact]
    public void AmbientDeclarationsConstrainValues()
    {
        const string text = "export * from './mod' with { type: 'json' };";
        var analysis = TypeScriptCompiler.Analyze([
            new("lib.d.ts", "interface ImportAttributes { type: 'text' }"), new("mod.ts", "export const a = 1;"), new("main.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2322", error.ExternalCode);
        Assert.Equal("with { type: 'json' }", text[error.Span.Start..error.Span.End]);
    }
}
