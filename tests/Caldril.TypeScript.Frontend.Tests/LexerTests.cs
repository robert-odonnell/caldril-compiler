using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;
using TsTokenKind = Caldril.TypeScript.Frontend.Syntax.Generated.TokenKind;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LexerTests
{
    private const char Backslash = '\\';

    [Fact]
    public void AnUnterminatedStringEndsBeforeItsLineBreak()
    {
        var (tokens, diagnostics) = Lex("let s = \"open\nnext");

        Assert.Equal(
            [TsTokenKind.Let, TsTokenKind.Identifier, TsTokenKind.Assign, TsTokenKind.StringLiteral, TsTokenKind.Identifier, TsTokenKind.EndOfInput],
            tokens.Select(static token => token.Kind));
        Assert.Equal("\"open", tokens[3].Text);
        Assert.True(tokens[4].NewlineBefore);
        var diagnostic = Assert.Single(diagnostics.Items);
        Assert.Equal(("TS1002", "Unterminated string literal."), (diagnostic.ExternalCode, diagnostic.Message));
    }

    [Fact]
    public void ALineContinuationCoversAWholeCrlf()
    {
        var text = "\"a" + Backslash + "\r\nb\"";
        var (tokens, diagnostics) = Lex(text);

        Assert.Equal([TsTokenKind.StringLiteral, TsTokenKind.EndOfInput], tokens.Select(static token => token.Kind));
        Assert.Equal(text, tokens[0].Text);
        Assert.Empty(diagnostics.Items);
    }

    [Fact]
    public void AnUnterminatedRegularExpressionEndsBeforeItsLineBreakAndFlagsAreIdentifierParts()
    {
        var (tokens, diagnostics) = Lex("x = /ab[/]c/gu" + U(0x00E9) + ".y\nz = /open\nw");

        Assert.Equal("/ab[/]c/gu" + U(0x00E9), tokens[2].Text);
        var open = Assert.Single(tokens, static token => token.Text == "/open");
        Assert.Equal(TsTokenKind.RegularExpressionLiteral, open.Kind);
        Assert.Equal("w", tokens[^2].Text);
        Assert.True(tokens[^2].NewlineBefore);
        var diagnostic = Assert.Single(diagnostics.Items);
        Assert.Equal(("TS1161", "Unterminated regular expression literal."), (diagnostic.ExternalCode, diagnostic.Message));
    }

    [Theory]
    [InlineData("0x", "HexIntegerLiteral")]
    [InlineData("0o19", "OctalIntegerLiteral2")]
    [InlineData("0b102", "BinaryIntegerLiteral")]
    [InlineData("1__000", "DecimalLiteral")]
    [InlineData("1_", "DecimalLiteral")]
    [InlineData("1e", "DecimalLiteral")]
    [InlineData("1.5e+", "DecimalLiteral")]
    public void AMalformedNumberIsOneTokenCarryingMalformedNumber(string text, string kindName)
    {
        var kind = Enum.Parse<TsTokenKind>(kindName);
        var (tokens, diagnostics) = Lex(text);

        var token = Assert.Single(tokens[..^1]);
        Assert.Equal((kind, text), (token.Kind, token.Text));
        var diagnostic = Assert.Single(diagnostics.Items);
        Assert.Equal((DiagnosticCode.MalformedNumber, "Malformed numeric literal."), (diagnostic.Code, diagnostic.Message));
    }

    [Theory]
    [InlineData("0x1F_FF", "HexIntegerLiteral")]
    [InlineData("0o17", "OctalIntegerLiteral2")]
    [InlineData("0b1_0", "BinaryIntegerLiteral")]
    [InlineData("1_000.25e-3", "DecimalLiteral")]
    [InlineData(".5", "DecimalLiteral")]
    [InlineData("12n", "BigDecimalIntegerLiteral")]
    public void AWellFormedNumberIsOneTokenWithoutAnError(string text, string kindName)
    {
        var kind = Enum.Parse<TsTokenKind>(kindName);
        var (tokens, diagnostics) = Lex(text);

        var token = Assert.Single(tokens[..^1]);
        Assert.Equal((kind, text), (token.Kind, token.Text));
        Assert.Empty(diagnostics.Items);
    }

    [Fact]
    public void NumbersUseOnlyAsciiDigits()
    {
        var (tokens, diagnostics) = Lex("1" + U(0x0663));

        Assert.Equal([TsTokenKind.DecimalLiteral, TsTokenKind.Error, TsTokenKind.EndOfInput], tokens.Select(static token => token.Kind));
        Assert.Equal("1", tokens[0].Text);
        Assert.Equal("TS1127", Assert.Single(diagnostics.Items).ExternalCode);
    }

    [Fact]
    public void IdentifiersFollowIdStartAndIdContinue()
    {
        var escaped = Backslash + "u0061b" + Backslash + "u{63}";
        var (tokens, diagnostics) = Lex(
            "caf" + U(0x00E9) + " a" + U(0x200D) + "b $x _y " + U(0x2167) + "z " + escaped + " i" + Backslash + "f");

        Assert.Equal(
            ["caf" + U(0x00E9), "a" + U(0x200D) + "b", "$x", "_y", U(0x2167) + "z", escaped, "i"],
            tokens.Take(7).Select(static token => token.Text));
        Assert.All(tokens.Take(7), static token => Assert.Equal(TsTokenKind.Identifier, token.Kind));

        // Only a \u escape continues a name: `\f` is not part of `i`.
        Assert.Equal([TsTokenKind.Error, TsTokenKind.Identifier], tokens.Skip(7).Take(2).Select(static token => token.Kind));
        Assert.Equal("TS1127", Assert.Single(diagnostics.Items).ExternalCode);
    }

    [Fact]
    public void AnEscapedKeywordSpellingIsAnIdentifier()
    {
        var (tokens, _) = Lex(Backslash + "u0069f if");

        Assert.Equal([TsTokenKind.Identifier, TsTokenKind.If], tokens.Take(2).Select(static token => token.Kind));
    }

    [Fact]
    public void WhitespaceFollowsTheTypeScriptScanner()
    {
        var (spaced, spacedDiagnostics) = Lex(
            "a" + U(0x00A0) + "b" + U(0xFEFF) + "c" + U(0x3000) + "d" + U(0x000B) + "e" + U(0x000C) + "f");
        Assert.Equal(["a", "b", "c", "d", "e", "f"], spaced.Take(6).Select(static token => token.Text));
        Assert.Empty(spacedDiagnostics.Items);
        Assert.All(spaced.Take(6), static token => Assert.False(token.NewlineBefore));

        // The TypeScript scanner skips NEL. The profile independently refuses it.
        var (nel, diagnostics) = Lex("a" + U(0x0085) + "b");
        Assert.Equal([TsTokenKind.Identifier, TsTokenKind.Identifier, TsTokenKind.EndOfInput], nel.Select(static token => token.Kind));
        Assert.False(nel[1].NewlineBefore);
        Assert.Empty(diagnostics.Items);
    }

    [Theory]
    [InlineData(0x000A)]
    [InlineData(0x000D)]
    public void ALineCommentEndsAtAnyLineTerminator(int terminator)
    {
        var (tokens, diagnostics) = Lex("a // note" + U(terminator) + "b");

        Assert.Equal(["a", "b", ""], tokens.Select(static token => token.Text));
        Assert.True(tokens[1].NewlineBefore);
        Assert.Empty(diagnostics.Items);
    }

    [Fact]
    public void AnyLineTerminatorInABlockCommentSetsNewlineBeforeAndAnOpenOneIsReported()
    {
        foreach (var terminator in new[] { 0x000D, 0x000A })
        {
            var (tokens, _) = Lex("a /*" + U(terminator) + "*/ b");
            Assert.True(tokens[1].NewlineBefore);
        }

        var (open, diagnostics) = Lex("a /* open");
        Assert.Equal([TsTokenKind.Identifier, TsTokenKind.EndOfInput], open.Select(static token => token.Kind));
        var diagnostic = Assert.Single(diagnostics.Items);
        Assert.Equal(("TS1010", "'*/' expected."), (diagnostic.ExternalCode, diagnostic.Message));
        Assert.Equal((2, 7), (diagnostic.Span.Start, diagnostic.Span.Length));
    }

    [Fact]
    public void ATemplateStillOpenAtTheEndIsReported()
    {
        var (tokens, diagnostics) = Lex("`a${ `b");

        Assert.Equal(
            [TsTokenKind.BackTick, TsTokenKind.TemplateStringAtom, TsTokenKind.TemplateStringStartExpression, TsTokenKind.BackTick, TsTokenKind.TemplateStringAtom, TsTokenKind.EndOfInput],
            tokens.Select(static token => token.Kind));
        Assert.Equal(2, diagnostics.Items.Length);
        Assert.All(diagnostics.Items, static diagnostic =>
        {
            Assert.Equal(("TS1160", "Unterminated template literal."), (diagnostic.ExternalCode, diagnostic.Message));
            Assert.Equal((7, 0), (diagnostic.Span.Start, diagnostic.Span.Length));
        });
    }

    [Fact]
    public void AnInvalidCodePointIsOneErrorToken()
    {
        var (tokens, diagnostics) = Lex("a " + U(0x1F600) + " b");

        Assert.Equal([TsTokenKind.Identifier, TsTokenKind.Error, TsTokenKind.Identifier, TsTokenKind.EndOfInput], tokens.Select(static token => token.Kind));
        Assert.Equal(2, tokens[1].Span.Length);
        var diagnostic = Assert.Single(diagnostics.Items);
        Assert.Equal(("TS1127", "Invalid character."), (diagnostic.ExternalCode, diagnostic.Message));
    }

    [Theory]
    [InlineData("a / b", "Divide")]
    [InlineData("x = /b/", "RegularExpressionLiteral")]
    [InlineData("f(a) / 2", "Divide")]
    [InlineData("return /b/", "RegularExpressionLiteral")]
    [InlineData("type / 2", "Divide")]
    public void ASlashDividesOnlyAfterATokenThatCanEndAnExpression(string text, string kindName)
    {
        var (tokens, _) = Lex(text);

        Assert.Equal(Enum.Parse<TsTokenKind>(kindName), Assert.Single(tokens, static token => token.Text.StartsWith('/')).Kind);
    }

    [Fact]
    public void AMalformedLiteralIsReportedOnceAndNotElaborated()
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), "export const x = 0x;\nexport const y = \"open\n", diagnostics);
        var errors = diagnostics.Freeze().Items;
        Assert.Collection(errors,
            error => Assert.Equal(DiagnosticCode.MalformedNumber, error.Code),
            error => Assert.Equal("TS1002", error.ExternalCode));
    }

    private static string U(int codePoint) => char.ConvertFromUtf32(codePoint);

    private static (ImmutableArray<SyntaxToken> Tokens, DiagnosticSnapshot Diagnostics) Lex(string text)
    {
        var diagnostics = new DiagnosticBag();
        var tokens = SyntaxParser.Lex(new SourceId(1), text, diagnostics);
        return (tokens, diagnostics.Freeze());
    }
}
