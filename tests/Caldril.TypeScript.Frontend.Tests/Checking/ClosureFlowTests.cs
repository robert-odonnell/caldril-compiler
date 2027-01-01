using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

[Trait("Area", "FrontendRecipes")]
public sealed class ClosureFlowTests
{
    private readonly Checker checker = new([], new CompilerOptions { Strict = true });
    private readonly Node name = new(Kind.Identifier, 20, 21);
    private readonly Node value = new(Kind.NumericLiteral, 10, 11) { Parent = new Node(Kind.ShorthandPropertyAssignment, 5, 12) };
    private readonly FlowNode before = new(FlowFlags.Start);

    private FlowNode Inside(Kind kind)
    {
        var join = new FlowNode(FlowFlags.BranchLabel)
        {
            CollapsedTo = before,
            ShortCircuitPaths = new FlowList(before, null) { Left = value },
        };
        return new FlowNode(FlowFlags.Start) { Node = new Node(kind, 15, 22) { EntryFlow = join } };
    }

    [Fact]
    public void AClosureRetainsTheSkippedEdgeAcrossASecondClosure()
    {
        var outer = Inside(Kind.FunctionExpression);
        var inner = new FlowNode(FlowFlags.Start) { Node = new Node(Kind.ArrowFunction, 17, 22) { EntryFlow = outer } };
        Assert.Same(before, outer.Node!.FlowNode);
        Assert.Equal((before, value), Assert.Single(checker.SkippedPaths(name, null, inner, 0)));
        Assert.Empty(checker.SkippedPaths(name, outer.Node, inner, 0));
        Assert.Empty(checker.SkippedPaths(name, null, inner, value.End));
    }

    [Fact]
    public void OnlyLexicalThisCrossesTheFunctionBoundary()
    {
        var self = new Node(Kind.ThisKeyword, 20, 24);
        Assert.Single(checker.SkippedPaths(self, null, Inside(Kind.ArrowFunction), 0));
        Assert.Empty(checker.SkippedPaths(self, null, Inside(Kind.FunctionExpression), 0));
    }

    [Fact]
    public void PropertyAndElementFactsStayInsideTheClosure()
    {
        var arrow = Inside(Kind.ArrowFunction);
        foreach (var kind in new[] { Kind.PropertyAccessExpression, Kind.ElementAccessExpression })
            Assert.Empty(checker.SkippedPaths(new Node(kind, 20, 24), null, arrow, 0));
    }
}
