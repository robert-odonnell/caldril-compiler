using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SlashContextTests
{
    [Theory]
    [InlineData("if (ok) /regexp/a.foo();", "/regexp/a")]
    [InlineData("if (a) / (\\\\ ? | & ) rct = j / .test(c.href);", "/ (\\\\ ? | & ) rct = j /")]
    [InlineData("if (f((n / 2))) /* gap */ /=/.test(s);", "/=/")]
    [InlineData("if (a) !/x/.test(s);", "/x/")]
    [InlineData("while (ok) /x/.exec(s);", "/x/")]
    [InlineData("for (let i = 0; i < 3; ++i) /x/.test(s);", "/x/")]
    [InlineData("for (const c of /x/.exec(s)) use(c);", "/x/")]
    [InlineData("for (const c of xs) /x/.test(c);", "/x/")]
    [InlineData("if (ok) { if (f()) {} }\n/[{}\\/]/gu.test(s);", "/[{}\\/]/gu")]
    [InlineData("{ const n = x / y; } /x/.test(s);", "/x/")]
    [InlineData("function f() {} /x/.test(s);", "/x/")]
    [InlineData("class C {} /x/.test(s);", "/x/")]
    [InlineData("const f = () => {}\n/re/.test(s)", "/re/")]
    [InlineData("const t = `a${(() => { if (ok) /[}]/.test(s); return s; })()}b`;", "/[}]/")]
    public void StatementAndOperandPositionsScanARegularExpression(string text, string literal)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.NotNull(tree);
        var token = Assert.Single(tree.Tokens, token => token.Kind == TokenKind.RegularExpressionLiteral);
        Assert.Equal(literal, token.Text);
        Assert.Equal((text.IndexOf(literal, StringComparison.Ordinal), literal.Length), (token.Span.Start, token.Span.Length));
    }

    [Theory]
    [InlineData("(1) /notregexp/a.foo();", 2)]
    [InlineData("1\n/notregexp/a.foo();", 2)]
    [InlineData("if (ok) f(x) / y / z;", 2)]
    [InlineData("obj.if(x) / y;", 1)]
    [InlineData("obj.return / x;", 1)]
    [InlineData("const a = { x: 1 } / y / z;", 2)]
    [InlineData("const a = function () {} / y;", 1)]
    [InlineData("const a = class {} / y;", 1)]
    [InlineData("const a = (() => {}) / y;", 1)]
    [InlineData("const a = x! / y;", 1)]
    [InlineData("if (flag) x /= y;", 1)]
    public void ExpressionEndsStillDivide(string text, int count)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.NotNull(tree);
        Assert.DoesNotContain(tree.Tokens, token => token.Kind == TokenKind.RegularExpressionLiteral);
        Assert.Equal(count, tree.Tokens.Count(token => token.Kind is TokenKind.Divide or TokenKind.DivideAssign));
    }

    [Fact]
    public async Task StatementPositionStillAppliesTheRegexProfile()
    {
        const string text = "function check(ok: boolean, s: string) { if (ok) /(a)\\1/.test(s); }";
        var diagnostics = await CompileDiagnostics.CheckAsync(text);
        Assert.True(diagnostics.HasErrors);
        var refusal = Assert.Single(diagnostics.Items, item => item.Refusal == DiagnosticRefusal.OutOfProfile &&
            item.Message.StartsWith("This regular expression is not in Caldril at level 4.", StringComparison.Ordinal));
        Assert.Equal("/(a)\\1/", text.Substring(refusal.Span.Start, refusal.Span.Length));
    }

    [Fact]
    public void UnterminatedLiteralAfterAHeaderPreservesTriviaAndRecovery()
    {
        const string text = "if (a) /*\n*/ /open\nnext();";
        var diagnostics = new DiagnosticBag();
        var tokens = SyntaxParser.Lex(new SourceId(1), text, diagnostics);
        var literal = Assert.Single(tokens, token => token.Kind == TokenKind.RegularExpressionLiteral);
        Assert.Equal("/open", literal.Text);
        Assert.True(literal.NewlineBefore);
        Assert.True(Assert.Single(tokens, token => token.Text == "next").NewlineBefore);
        var error = Assert.Single(diagnostics.Freeze().Items);
        Assert.Equal("TS1161", error.ExternalCode);
        Assert.Equal(literal.Span, error.Span);
    }
}
