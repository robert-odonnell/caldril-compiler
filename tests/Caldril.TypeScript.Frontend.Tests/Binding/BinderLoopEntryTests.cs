using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

[Trait("Area", "FrontendRecipes")]
public sealed class BinderLoopEntryTests
{
    private static List<Node> Bind(string source)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([new("loop.ts", source)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        parsed.Bind();
        return [.. SymbolLocator.Preorder(Assert.Single(parsed.Files))];
    }

    [Theory]
    [InlineData("for ((() => { throw 0; })(); test; i++)")]
    [InlineData("for (x of (() => { throw 0; })())")]
    [InlineData("for (x in (() => { throw 0; })())")]
    public void ThrowBeforeEntryLeavesNoLoopOrReachableExit(string loop)
    {
        var nodes = Bind($"function f() {{ outer: {loop} {{ body; continue outer; }} after; }}");
        var statements = nodes.Where(n => n.Kind == Kind.ExpressionStatement).ToList();
        Assert.Equal(["body", "after"], statements.Select(s => s.Expression()!.Text));
        Assert.All(statements, s =>
        {
            Assert.NotEqual(NodeFlags.None, s.Flags & NodeFlags.Unreachable);
            Assert.Null(s.EntryFlow);
        });
        Assert.Null(Assert.Single(nodes, n => n.Kind == Kind.FunctionDeclaration).EndFlowNode);
    }

    [Theory]
    [InlineData("for (; test; i++)", "continue", true)]
    [InlineData("for (; test; i++)", "continue outer", false)]
    [InlineData("for (x in xs)", "continue outer", false)]
    [InlineData("for (x of xs)", "continue outer", false)]
    [InlineData("while (test)", "continue outer", false)]
    public void ContinueReachesThePinnedBackEdge(string loop, string jump, bool viaIncrementor)
    {
        var nodes = Bind($"outer: {loop} {{ body; {jump}; }} after;");
        var body = Assert.Single(nodes, n => n.Kind == Kind.Identifier && n.Text == "body").FlowNode!;
        var header = body.Antecedent!;
        Assert.NotEqual(FlowFlags.None, header.Flags & FlowFlags.LoopLabel);
        var entry = header.Antecedents!;
        Assert.NotEqual(FlowFlags.None, entry.Flow.Flags & FlowFlags.Start);
        var back = entry.Next!;
        Assert.Null(back.Next);
        if (viaIncrementor)
        {
            Assert.Equal("i", back.Flow.Node!.Text);
            Assert.Same(body, back.Flow.Antecedent);
        }
        else
            Assert.Same(body, back.Flow);
    }

    [Fact]
    public void DoContinueChecksTheConditionBeforeReturningToTheBody()
    {
        var nodes = Bind("outer: do { body; continue outer; } while (test); after;");
        var header = Assert.Single(nodes, n => n.Kind == Kind.Identifier && n.Text == "body").FlowNode!;
        Assert.NotEqual(FlowFlags.None, header.Flags & FlowFlags.LoopLabel);
        var back = header.Antecedents!.Next!.Flow;
        Assert.NotEqual(FlowFlags.None, back.Flags & FlowFlags.TrueCondition);
        Assert.Equal("test", back.Node!.Text);
        Assert.Same(header, back.Antecedent);
    }

    [Fact]
    public void AnEntryReachableOnlyThroughASkippedOperandKeepsItsLoop()
    {
        var nodes = Bind("if (a ?? (b || true)) {} else { for (x of xs) { body; } }");
        var body = Assert.Single(nodes, n => n.Kind == Kind.ExpressionStatement);
        Assert.Null(body.FlowNode);
        var header = body.EntryFlow!.Incoming!;
        Assert.NotEqual(FlowFlags.None, header.Flags & FlowFlags.LoopLabel);
        Assert.NotNull(header.ShortCircuitPaths);
        Assert.NotEqual(FlowFlags.None, header.Canonical.Flags & FlowFlags.Unreachable);
    }
}
