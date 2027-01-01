using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

// Escape validity is lexical. The diagnostic for a valid escape that
// spells a keyword depends on how the parser uses that identifier.
public sealed class EscapedKeywordTests
{
    [Fact]
    public void OctalTokensDoNotHideLaterUntaggedTemplateErrors()
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), @"017; `\5`; tag`\5`; `\00`;", diagnostics);
        Assert.Equal([("TS1121", 0, 3), ("TS1487", 6, 8), ("TS1487", 21, 24)],
            diagnostics.Freeze().Items.Select(d => (d.ExternalCode, d.Span.Start, d.Span.End)));
    }

    [Theory]
    [InlineData(@"`\u`; 017;", "TS1125", 3, 3, "Hexadecimal digit expected.")]
    [InlineData(@"const \u0069f = 0; 017;", "TS1389", 6, 13, "'if' is not allowed as a variable declaration name.")]
    [InlineData("function () {} 017;", "TS1003", 9, 10, "Identifier expected.")]
    public void LaterScannerErrorsCannotHideTheFirstSyntaxError(string source, string code, int start, int end, string message)
    {
        var diagnostics = new DiagnosticBag(1);
        SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        var first = diagnostics.Freeze().Items[0];
        Assert.Equal((code, start, end, message), (first.ExternalCode, first.Span.Start, first.Span.End, first.Message));
        Assert.True(diagnostics.IsTruncated);
    }

    [Theory]
    [InlineData(@"const \u0069f = 1;", "TS1389", 6, 13, "'if' is not allowed as a variable declaration name.")]
    [InlineData(@"let \u0069f = 1;", "TS1440", 0, 3, "Variable declaration not allowed at this location.")]
    [InlineData(@"function f(\u0069f) {}", "TS1390", 11, 18, "'if' is not allowed as a parameter name.")]
    [InlineData(@"function \u0069f() {}", "TS1359", 9, 16, @"Identifier expected. '\u0069f' is a reserved word that cannot be used here.")]
    [InlineData(@"const x = \u0074rue;", "TS1260", 10, 19, "Keywords cannot contain escape characters.")]
    public void BindingSiteDeterminesTheFirstError(string text, string code, int start, int end, string message)
    {
        var diagnostics = new DiagnosticBag();
        ParsedSources.Parse([new("main.ts", text)], diagnostics);
        var error = Assert.Single(diagnostics.Freeze().Items);
        Assert.Equal((code, start, end, message), (error.ExternalCode, error.Span.Start, error.Span.End, error.Message));
    }

    [Theory]
    [InlineData(@"const o = { \u0069f: 0 }; o.\u0069f;")]
    [InlineData(@"type T = { \u0069f: string };")]
    [InlineData(@"const \u0061 = 1;")]
    public void NamesAndOrdinaryBindingsMayUseEscapes(string text)
    {
        var diagnostics = new DiagnosticBag();
        ParsedSources.Parse([new("main.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
    }
}
