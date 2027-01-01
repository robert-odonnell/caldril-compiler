using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ExtendsContinuationTests
{
    private static (SyntaxTree Tree, SourceFile File, Node Base) Parse(string text)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.NotNull(tree);
        var file = AstBuilder.Build("base.ts", text, tree);
        Assert.DoesNotContain(SymbolLocator.Preorder(file), n => n.Kind is Kind.Unknown or >= Kind.TemplateStringsArgument);
        var clause = Assert.Single(file.Statements()[^1].HeritageClausesList!);
        return (tree, file, Assert.Single(clause.TypesList!));
    }

    [Theory]
    [InlineData(".Base", nameof(Kind.PropertyAccessExpression))]
    [InlineData("[key]", nameof(Kind.ElementAccessExpression))]
    [InlineData("(value)", nameof(Kind.CallExpression))]
    [InlineData("!", nameof(Kind.NonNullExpression))]
    [InlineData("`tag`", nameof(Kind.TaggedTemplateExpression))]
    [InlineData("?.Base", nameof(Kind.PropertyAccessExpression))]
    [InlineData("?.[key]", nameof(Kind.ElementAccessExpression))]
    [InlineData("?.(value)", nameof(Kind.CallExpression))]
    public void OrdinarySuffixNodesRetainTheOriginalProfileLocation(string suffix, string kind)
    {
        var text = $"class D extends getBase(){suffix} {{}}";
        var (tree, file, heritage) = Parse(text);
        var expression = heritage.ExpressionSlot!;
        Assert.Equal(kind, expression.Kind.ToString());
        Assert.Equal(Kind.CallExpression, expression.ExpressionSlot!.Kind);
        Assert.Equal(suffix.StartsWith("?.", StringComparison.Ordinal), (expression.Flags & NodeFlags.OptionalChain) != 0);

        var diagnostics = new DiagnosticBag();
        ProfileFixture.CheckSyntax(new SourceId(1), text, tree, file, diagnostics);
        var error = Assert.Single(diagnostics.Freeze().Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("A class extends another class by its name", error.Message, StringComparison.Ordinal);
        Assert.Equal(suffix, text.Substring(error.Span.Start, error.Span.Length));
    }

    [Fact]
    public void GenericArgumentsBelongToTheirOwnCallOrBase()
    {
        var (_, _, heritage) = Parse("class D extends make()<number>(arg)[key].Base<string> {}");
        Assert.Equal(Kind.StringKeyword, Assert.Single(heritage.TypeArgumentsList!).Kind);
        var member = heritage.ExpressionSlot!;
        Assert.Equal("Base", member.NameSlot!.Text);
        var index = member.ExpressionSlot!;
        Assert.Equal("key", index.ArgumentExpression()!.Text);
        var call = index.ExpressionSlot!;
        Assert.Equal(Kind.NumberKeyword, Assert.Single(call.TypeArgumentsList!).Kind);
        Assert.Equal("arg", Assert.Single(call.ArgumentsList!).Text);
        Assert.Equal("make", call.ExpressionSlot!.ExpressionSlot!.Text);
    }

    [Fact]
    public async Task CheckedBaseRetainsItsTypeAndOneProfileRefusal()
    {
        const string text = "class Base {} function make() { return { Base }; } class D extends make().Base {}";
        var (_, file, heritage) = Parse(text);
        Binder.BindSourceFile(file);
        var checker = new Checker([file], new CompilerOptions { Strict = true });
        checker.GetDiagnostics(file);
        Assert.False(checker.IsErrorTypeOf(checker.GetTypeAtLocation(heritage.ExpressionSlot!)));

        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, text);
        Assert.Null(result.Image);
        var refusal = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("Choosing a base class at run time is not in Caldril at level 2. Extend a named class or a const alias of it.", refusal.Message);
        Assert.Equal("class D extends make().Base {}", text.Substring(refusal.Span.Start, refusal.Span.Length));
    }
}
