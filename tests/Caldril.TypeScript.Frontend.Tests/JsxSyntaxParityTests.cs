using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class JsxSyntaxParityTests
{
    private static Node[] Parse(string text)
    {
        var id = new SourceId(1);
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(id, text, diagnostics, path: "view.tsx");
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        var file = AstBuilder.Build("view.tsx", text, tree);
        return SymbolLocator.Preorder(file).ToArray();
    }

    // conformance/jsx/inline/inlineJsxFactoryDeclarations.tsx
    [Theory]
    [InlineData("import { dom } from './renderer'")]
    [InlineData("import './renderer'")]
    [InlineData("export * from './renderer'")]
    public void ElementAfterAModuleSpecifierBeginsANewStatement(string declaration)
    {
        var text = declaration + "\n<h></h>";
        var element = Assert.Single(Parse(text), n => n.Kind == Kind.JsxElement);
        Assert.Equal((declaration.Length, text.Length), (element.Pos, element.End));
        Assert.Equal(Kind.ExpressionStatement, element.Parent!.Kind);
    }

    // spec: index-format.md (TypeScript index 1.1), .tsx sources. TypeScript takes type
    // arguments on a call in a .tsx file. A contextual word used as a name (get, of, set,
    // type) is an operand, so its `<` starts type arguments, never an element. `of` in a
    // for-of head is still followed by an element.
    [Fact]
    public void AContextualWordUsedAsANameTakesTypeArguments()
    {
        var nodes = Parse("""
            export const q = () => get<View>("/x");
            const r = api.get<View[]>(`/a${b}`).then(f);
            const s = of<number>(1);
            class Store { set<T>(value: T) {} }
            for (const x of <div/>) {}
            """);
        Assert.Equal(["get", "get", "of"], nodes
            .Where(n => n.Kind == Kind.CallExpression && n.TypeArgumentsList is { Count: 1 })
            .Select(n => n.Expression()!.Kind == Kind.PropertyAccessExpression ? n.Expression()!.Name()!.Text : n.Expression()!.Text));
        Assert.Single(nodes, n => n.Kind == Kind.MethodDeclaration && n.TypeParameters() is { Count: 1 });
        Assert.Single(nodes, n => n.Kind == Kind.JsxSelfClosingElement);
    }

    [Fact]
    public void AStringExpressionStillContinuesWithAComparison()
    {
        var nodes = Parse("const order = 'a'\n< other;");
        Assert.Single(nodes, n => n.Kind == Kind.BinaryExpression && n.OperatorTokenSlot!.Kind == Kind.LessThanToken);
    }

    // compiler/parseJsxExtends1.ts, parseJsxExtends2.ts and tsxParseTests2.tsx
    [Fact]
    public void IntrinsicConstAndExtendsAttributesDoNotStartATypeParameterList()
    {
        var nodes = Parse("""
            const id = <T extends object>(x: T) => x;
            const a = <const T extends/>;
            const b = <T extends/>;
            const c = </**/div></div>;
            """);
        Assert.Single(nodes, n => n.Kind == Kind.ArrowFunction);
        Assert.Equal(["const", "T"], nodes.Where(n => n.Kind == Kind.JsxSelfClosingElement).Select(n => n.Expression()!.Text));
        Assert.Equal(["T", "extends", "extends"], nodes.Where(n => n.Kind == Kind.JsxAttribute).Select(n => n.Name()!.Text));
        Assert.Single(nodes, n => n.Kind == Kind.JsxElement);
    }

    // The full starts include trivia after the colon and after the tag name.
    [Fact]
    public void NamespacePartsAndAttributesRetainTheirOwnChildrenAndRanges()
    {
        const string text = "const a = <svg : path a : b={1}></svg:path>;";
        var nodes = Parse(text);
        var names = nodes.Where(n => n.Kind == Kind.JsxNamespacedName).ToArray();
        Assert.Equal(["svg:path", "a:b", "svg:path"], names.Select(n => n.Text));
        Assert.Equal([(11, 21), (21, 27), (34, 42)], names.Select(n => (n.Pos, n.End)));
        Assert.Equal([(11, 14), (16, 21), (21, 23), (25, 27), (34, 37), (38, 42)],
            names.SelectMany(n => n.Children).Select(n => (n.Pos, n.End)));
        Assert.All(names, n => Assert.All(n.Children, child =>
        {
            Assert.Equal(Kind.Identifier, child.Kind);
            Assert.Same(n, child.Parent);
        }));
        var attributes = Assert.Single(nodes, n => n.Kind == Kind.JsxAttributes);
        Assert.Equal((21, 31), (attributes.Pos, attributes.End));
    }

    [Fact]
    public void GenericAttributeListStartsAfterTheClosingAngleBracket()
    {
        const string text = "const a = <this.Item<T>/>;";
        var nodes = Parse(text);
        Assert.Single(nodes, n => n.Kind == Kind.ThisKeyword);
        var start = text.IndexOf("/>", StringComparison.Ordinal);
        var attributes = Assert.Single(nodes, n => n.Kind == Kind.JsxAttributes);
        Assert.Equal((start, start), (attributes.Pos, attributes.End));
    }

    [Fact]
    public void KeywordPrefixesOfNamespacedTagsAreIdentifiers()
    {
        var nodes = Parse("const x = <const:tag/>; const y = <this:tag/>;");
        var names = nodes.Where(n => n.Kind == Kind.JsxNamespacedName);
        Assert.Equal(["const", "this"], names.Select(n => n.LeftSlot!.Text));
        Assert.All(names, n => Assert.Equal(Kind.Identifier, n.LeftSlot!.Kind));
    }

    [Fact]
    public void QuotedJsxValuesKeepTheirSourceSpelling()
    {
        const string text = """const e = <tag label="a&amp;b\n" />;""";
        var value = Assert.Single(Parse(text), n => n.Kind == Kind.StringLiteral);
        Assert.Equal(@"a&amp;b\n", value.Text);
    }

    [Fact]
    public void NamespacedTagsAndAttributesResolveAsIntrinsicProperties()
    {
        const string text = """
            declare namespace JSX {
                interface Element {}
                interface IntrinsicElements { 'svg:path': { 'x:y': string } }
            }
            const a = <svg : path x : y="a"/>;
            const b = <svg:path x:y={false}/>;
            """;
        var result = TypeScriptCompiler.Analyze([new("view.tsx", text)], AnalysisFixtures.Jsx);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS2322", error.ExternalCode);
        Assert.True(error.Span.Start > text.IndexOf("const b", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<a:b.c></a:b.c>;", "TS1003", 4, 1)]
    [InlineData("<a.b:c></a.b:c>;", "TS1003", 4, 1)]
    [InlineData("<p/>\n<p/>;", "TS2657", 0, 9)]
    [InlineData("<p/><p/><p/>;", "TS2657", 0, 12)]
    public void InvalidJsxReportsItsSourceRange(string text, string code, int start, int length)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics, path: "view.tsx");
        var error = Assert.Single(diagnostics.Freeze().Items, d => d.ExternalCode == code);
        Assert.Equal((start, length), (error.Span.Start, error.Span.Length));
    }
}
