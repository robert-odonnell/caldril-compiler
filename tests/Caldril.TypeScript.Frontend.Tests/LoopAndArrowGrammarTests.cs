using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LoopAndArrowGrammarTests
{
    private static Node Parse(string text, string? refusal = null, DiagnosticRefusal kind = DiagnosticRefusal.NotBuiltYet)
    {
        var source = new SourceId(1);
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(source, text, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        var file = AstBuilder.Build("input.ts", text, tree);
        if (refusal is not null)
        {
            var profile = new DiagnosticBag();
            ProfileFixture.CheckSyntax(source, text, tree, file, profile);
            Assert.Contains(profile.Freeze().Items, d => d.Refusal == kind &&
                d.Message.Contains(refusal, StringComparison.Ordinal));
        }
        return Assert.Single(file.Statements());
    }

    [Theory]
    [InlineData("for (var of = 0 in of) {}", 1)]
    [InlineData("for (var a = 1, b = 2 in x) {}", 2)]
    [InlineData("for (var a: number = 1, b: string = '' in x) {}", 2)]
    public void InEndsTheLastDeclarationInitializer(string text, int count)
    {
        var loop = Parse(text);
        Assert.Equal(Kind.ForInStatement, loop.Kind);
        Assert.Equal(count, loop.Initializer()!.DeclarationsList!.Count);
        Assert.Equal(Kind.Identifier, loop.Expression()!.Kind);
    }

    [Fact]
    public void InRemainsAnOperatorInsideTheInitializer()
    {
        var loop = Parse("for (a = (1 in b) in c) {}");
        Assert.Equal(Kind.ForInStatement, loop.Kind);
        Assert.Equal(Kind.EqualsToken, loop.Initializer()!.OperatorTokenSlot!.Kind);
        Assert.Equal(Kind.InKeyword, loop.Initializer()!.RightSlot!.Expression()!.OperatorTokenSlot!.Kind);
        Assert.Equal("c", loop.Expression()!.Text);
    }

    [Fact]
    public void OrdinaryForInitializersRemainOptional()
    {
        var empty = Parse("for (;;) break;");
        Assert.Equal(Kind.ForStatement, empty.Kind);
        Assert.Null(empty.Initializer());
        var classic = Parse("for (let i = 0; i < 3; i++) {}");
        Assert.Equal(Kind.ForStatement, classic.Kind);
        Assert.Equal("i", Assert.Single(classic.Initializer()!.DeclarationsList!).Name()!.Text);
    }

    [Theory]
    [InlineData("for (await using of of []) {}")]
    [InlineData("for await (await using of of of) {}")]
    public void AwaitUsingCanDeclareOf(string text)
    {
        var loop = Parse(text);
        Assert.Equal(Kind.ForOfStatement, loop.Kind);
        var list = loop.Initializer()!;
        Assert.Equal(NodeFlags.AwaitUsing, list.Flags & NodeFlags.BlockScoped);
        Assert.Equal("of", Assert.Single(list.DeclarationsList!).Name()!.Text);
    }

    [Theory]
    [InlineData("for (await using of xs) {}")]
    [InlineData("for await (await using of xs) {}")]
    public void AwaitUsingFollowedByOfAndOneNameHasAnEmptyDeclarationList(string text)
    {
        var loop = Parse(text, "Variable declaration list cannot be empty", DiagnosticRefusal.OutOfProfile);
        Assert.Empty(loop.Initializer()!.DeclarationsList!);
        Assert.Equal("xs", loop.Expression()!.Text);
        var program = "async function f(xs: number[]) { " + text + " }";
        var result = TypeScriptCompiler.Analyze([new("input.ts", program)]);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS1123");
        Assert.Equal(program.IndexOf(" of xs", StringComparison.Ordinal), diagnostic.Span.Start);
        Assert.Equal(0, diagnostic.Span.Length);
    }

    [Fact]
    public void BareUsingCanStillBeAnAssignmentTarget()
    {
        var loop = Parse("for (using of xs) {}");
        Assert.Equal(Kind.Identifier, loop.Initializer()!.Kind);
        Assert.Equal("using", loop.Initializer()!.Text);
        var declared = Parse("declare await using x: null;");
        Assert.Equal(NodeFlags.AwaitUsing, declared.DeclarationListSlot!.Flags & NodeFlags.BlockScoped);
    }

    [Theory]
    [InlineData("for await (const x in y) {}")]
    [InlineData("for await (x in y) {}")]
    public void ForAwaitRequiresOf(string text)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        Assert.Contains(diagnostics.Freeze().Items, d => d.IsError);
    }

    [Fact]
    public void SecondColonEndsTheTypedArrowInTheTrueBranch()
    {
        var conditional = Parse("a ? (b) : c => (d) : e => f;").Expression()!;
        Assert.Equal(Kind.ConditionalExpression, conditional.Kind);
        Assert.Equal(Kind.ArrowFunction, conditional.WhenTrueSlot!.Kind);
        Assert.NotNull(conditional.WhenTrueSlot.Type());
        Assert.Equal(Kind.ParenthesizedExpression, conditional.WhenTrueSlot.Body()!.Kind);
        Assert.Equal(Kind.ArrowFunction, conditional.WhenFalseSlot!.Kind);
        Assert.Equal("e", Assert.Single(conditional.WhenFalseSlot.Parameters()).Name()!.Text);
    }
}
