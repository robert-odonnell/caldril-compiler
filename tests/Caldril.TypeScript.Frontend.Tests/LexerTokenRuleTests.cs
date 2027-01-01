using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LexerTokenRuleTests
{
    // scanner.go at 502a981. The generated lexer reports these even when
    // no parser is run. Positions count UTF-16 code units.
    [Theory]
    [InlineData("017", 0, 3, 1121, "Octal literals are not allowed. Use the syntax '0o17'.")]
    [InlineData("07n", 0, 2, 1121, "Octal literals are not allowed. Use the syntax '0o7'.")]
    [InlineData("012.5", 0, 3, 1121, "Octal literals are not allowed. Use the syntax '0o12'.")]
    [InlineData("-000", 0, 4, 1121, "Octal literals are not allowed. Use the syntax '-0o0'.")]
    [InlineData("09.5e3", 0, 6, 1489, "Decimals with leading zeros are not allowed.")]
    [InlineData("0078", 0, 4, 1489, "Decimals with leading zeros are not allowed.")]
    [InlineData("08.1e", 5, 0, 1124, "Digit expected.")]
    [InlineData("08.1__2", 5, 1, 6189, "Multiple consecutive numeric separators are not permitted.")]
    [InlineData("08.e_2", 4, 1, 6188, "Numeric separators are not allowed here.")]
    [InlineData("0_1n", 1, 1, 6188, "Numeric separators are not allowed here.")]
    [InlineData("0_8.8e5", 1, 1, 6188, "Numeric separators are not allowed here.")]
    [InlineData(@"const \u0031a = 0", 6, 1, 1127, "Invalid character.")]
    [InlineData(@"x\u{110000}", 1, 1, 1127, "Invalid character.")]
    [InlineData(@"x\u0020y", 1, 1, 1127, "Invalid character.")]
    [InlineData(@"'\377'", 1, 4, 1487, @"Octal escape sequences are not allowed. Use the syntax '\xff'.")]
    [InlineData(@"'\08'", 1, 2, 1487, @"Octal escape sequences are not allowed. Use the syntax '\x00'.")]
    [InlineData(@"'🐟\8'", 3, 2, 1488, @"Escape sequence '\8' is not allowed.")]
    [InlineData("\"\\x4\"", 4, 0, 1125, "Hexadecimal digit expected.")]
    [InlineData(@"'\u12z'", 5, 0, 1125, "Hexadecimal digit expected.")]
    [InlineData(@"'\u{ab'", 6, 0, 1199, "Unterminated Unicode escape sequence.")]
    [InlineData(@"'\u{110000}'", 4, 6, 1198, "An extended Unicode escape value must be between 0x0 and 0x10FFFF inclusive.")]
    [InlineData(@"'\u{12", 6, 0, 1126, "Unexpected end of text.")]
    public void TokenReportsThePinnedError(string text, int start, int length, int code, string message)
    {
        var diagnostics = new DiagnosticBag();
        var tokens = SyntaxParser.Lex(new SourceId(1), text, diagnostics);
        var error = Assert.Single(diagnostics.Freeze().Items);
        Assert.Equal(($"TS{code}", start, length, message),
            (error.ExternalCode, error.Span.Start, error.Span.Length, error.Message));
        if (code == 1121)
            Assert.Contains(tokens, token => token.Kind == TokenKind.OctalIntegerLiteral);
    }

    [Theory]
    [InlineData(@"x\u0031 \u005f \u{10400}z x\u{200c} \u0069f")]
    [InlineData(@"'\0' '\u{10ffff}' '\xA0' '\\8' '\uD800\uDEA7'")]
    [InlineData("0.8 0e1 0o77 0x01 0b111 1_2.3_4 1_2n")]
    public void ValidSpellingNeedsNoParserCorrection(string text)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Lex(new SourceId(1), text, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
    }
}
