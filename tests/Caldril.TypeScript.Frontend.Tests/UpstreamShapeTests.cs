using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class UpstreamShapeTests
{
    [Fact]
    public void TemplateSpansOwnTheirFollowingLiteralThroughBinding()
    {
        const string text = "tag`a\\n${ x /* gap */ }b${ y }c`;";
        var file = ParseAndBind(text);
        var tag = Assert.Single(file.Statements()).Expression()!;
        Assert.Equal(Kind.TaggedTemplateExpression, tag.Kind);
        Assert.Null(tag.ArgumentsList);
        var template = tag.TemplateSlotNode!;
        Assert.Equal(Kind.TemplateExpression, template.Kind);
        Assert.Equal([Kind.TemplateHead, Kind.TemplateSpan, Kind.TemplateSpan], template.Children.Select(n => n.Kind));
        Assert.Equal("a\n", template.Children[0].Text);
        var first = template.Children[1];
        Assert.Equal(" x /* gap */ }b${", text[first.Pos..first.End]);
        Assert.Equal(Kind.TemplateMiddle, first.Children[1].Kind);
        Assert.Equal(" /* gap */ }b${", text[first.Children[1].Pos..first.Children[1].End]);
        Assert.Equal(Kind.TemplateTail, template.Children[2].Children[1].Kind);
        Assert.Equal("c", template.Children[2].Children[1].Text);
        Assert.DoesNotContain(SymbolLocator.Preorder(file), n => n.Kind >= Kind.TemplateStringsArgument);
    }

    [Theory]
    [InlineData(@"\1\012\8\9", @"\1\012\8\9")]
    [InlineData(@"\0a", "\0a")]
    [InlineData(@"\u{000000000061}", "a")]
    [InlineData(@"\u{110000}", @"\u{110000}")]
    public void TaggedEscapeValuesMatchTheScanner(string raw, string value)
    {
        var tag = Assert.Single(ParseAndBind($"tag`{raw}`;").Statements()).Expression()!;
        Assert.Equal(value, tag.TemplateSlotNode!.Text);
        Assert.Equal(raw, Assert.Single(tag.TemplateSlotNode.TemplatePieces!));
    }

    [Fact]
    public void TypeTemplateUsesTypeSpansAndCookedText()
    {
        var file = ParseAndBind("type S<T extends string> = `a${T}\\n`;");
        var type = Assert.Single(file.Statements()).Type()!;
        Assert.Equal(Kind.TemplateLiteralType, type.Kind);
        Assert.Equal(Kind.TemplateHead, type.Children[0].Kind);
        var span = type.Children[1];
        Assert.Equal(Kind.TemplateLiteralTypeSpan, span.Kind);
        Assert.Same(span.Children[0], span.Type());
        Assert.Equal("\n", span.Children[1].Text);
    }

    [Fact]
    public void ConditionalOptionalAndShorthandTokensParticipateInTraversal()
    {
        var file = ParseAndBind("const y = obj?.p ? obj?.[0] : fn?.(); ({ v = 0 } = y);");
        var nodes = SymbolLocator.Preorder(file).ToList();
        var condition = Assert.Single(nodes, n => n.Kind == Kind.ConditionalExpression);
        Assert.Same(condition.QuestionTokenSlot, condition.Children[1]);
        Assert.Same(condition.ColonTokenSlot, condition.Children[3]);
        Assert.Equal(3, nodes.Count(n => n.Kind == Kind.QuestionDotToken));
        foreach (var op in nodes.Where(n => n.Kind == Kind.QuestionDotToken))
            Assert.Same(op, op.Parent!.Children[1]);
        var shorthand = Assert.Single(nodes, n => n.Kind == Kind.ShorthandPropertyAssignment);
        Assert.Equal(Kind.EqualsToken, shorthand.Children[1].Kind);
        Assert.Same(shorthand.EqualsTokenSlot, shorthand.Children[1]);
    }

    [Fact]
    public void LiteralValuesFollowTheScanner()
    {
        var file = ParseAndBind("1e-9; 8.14e-5; 0xA_Fn; 0b1_01n; 0o12n; 12_345n; `a\\nb`;");
        Assert.Equal(["1e-9", "0.0000814", "0xafn", "5n", "10n", "12345n", "a\nb"],
            file.Statements().Select(statement => statement.Expression()!.Text));
    }

    [Fact]
    public void InterfaceRequiresNameOnSameLine()
    {
        var statements = ParseAndBind("interface // break\nI\n{ x: number; }").Statements();
        Assert.Equal([Kind.ExpressionStatement, Kind.ExpressionStatement, Kind.Block], statements.Select(node => node.Kind));
    }

    // spec: TypeScript profile section 5 (tagged calls). In ``new A<number>`x`.C()`` the
    // callee is the tagged template, with its type arguments, and the access after it.
    [Fact]
    public void ATypedTaggedTemplateHeadsANewExpressionsCallee()
    {
        const string text = "new A<number>`x`.C();";
        var expression = Assert.Single(ParseAndBind(text).Statements()).Expression()!;
        Assert.Equal(Kind.NewExpression, expression.Kind);
        Assert.Empty(expression.ArgumentsList!);
        var access = expression.Expression()!;
        Assert.Equal(Kind.PropertyAccessExpression, access.Kind);
        Assert.Equal("C", access.Name()!.Text);
        var tagged = access.Expression()!;
        Assert.Equal(Kind.TaggedTemplateExpression, tagged.Kind);
        Assert.Equal("A", tagged.Expression()!.Text);
        Assert.Equal("number", text[Assert.Single(tagged.TypeArguments()).Pos..Assert.Single(tagged.TypeArguments()).End]);
        Assert.Equal((3, 16), (tagged.Pos, tagged.End));
    }

    private static SourceFile ParseAndBind(string text)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([new("tree.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        parsed.Bind();
        return Assert.Single(parsed.Files);
    }
}
