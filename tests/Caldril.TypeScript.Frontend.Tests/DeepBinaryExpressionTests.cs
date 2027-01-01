using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DeepBinaryExpressionTests
{
    // The numeric and multiline string forms of binderBinaryExpressionStress.ts.
    [Theory]
    [InlineData("1", "+")]
    [InlineData("''", "+\n")]
    public void BuildsEveryOperandAndParentInALongLeftChain(string literal, string separator)
    {
        const int count = 5000;
        var source = string.Join(separator, Enumerable.Repeat(literal, count)) + ";";
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.Empty(diagnostics.Freeze().Items);
        var file = AstBuilder.Build("chain.ts", source, tree);
        Binder.BindSourceFile(file);
        var node = Assert.Single(file.Statements()).Expression()!;
        for (var i = count - 1; i > 0; i--)
        {
            Assert.Equal(Kind.BinaryExpression, node.Kind);
            Assert.Equal(Kind.PlusToken, node.OperatorTokenSlot!.Kind);
            Assert.Equal(i * (literal.Length + separator.Length) + literal.Length, node.End);
            Assert.Same(node, node.OperatorTokenSlot.Parent);
            Assert.Same(node, node.RightSlot!.Parent);
            Assert.Same(node, node.LeftSlot!.Parent);
            Assert.Equal(node.End, node.RightSlot.End);
            Assert.Equal(node.LeftSlot.End, node.OperatorTokenSlot.Pos);
            node = node.LeftSlot;
        }
        Assert.Equal(literal.Length, node.End);
        Assert.Equal(0, node.Pos);
    }

    [Theory]
    [InlineData("&&")]
    [InlineData("||")]
    [InlineData("??")]
    public void LongLogicalChainsRetainEachShortCircuitEdge(string op)
    {
        const int count = 1200;
        var chain = string.Join(op, Enumerable.Repeat("x", count));
        var source = chain + "; throw 0; " + chain + ";";
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        var file = AstBuilder.Build("chain.ts", source, tree);
        Binder.BindSourceFile(file);
        var first = file.Statements()[0].Expression()!;
        var unreachable = file.Statements()[2].Expression()!;
        var expected = op == "&&" ? FlowFlags.TrueCondition : FlowFlags.FalseCondition;
        for (var i = 1; i < count; i++)
        {
            var right = first.RightSlot!;
            var left = first.LeftSlot!;
            Assert.Equal(expected, right.FlowNode!.Flags & FlowFlags.Condition);
            Assert.Same(left.RightSlot ?? left, right.FlowNode.Node);
            Assert.True((unreachable.RightSlot!.FlowNode!.Flags & FlowFlags.Unreachable) != 0);
            first = left;
            unreachable = unreachable.LeftSlot!;
        }
        Assert.True((first.FlowNode!.Flags & FlowFlags.Start) != 0);
    }

    [Fact]
    public void ChainedBooleanEqualityKeepsTheNarrowingCondition()
    {
        var condition = "x" + string.Concat(Enumerable.Repeat("===true", 5000));
        var source = $"if ({condition}) x;";
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        var file = AstBuilder.Build("chain.ts", source, tree);
        Binder.BindSourceFile(file);
        var statement = Assert.Single(file.Statements());
        var branch = statement.StatementSlot!.Expression()!.FlowNode!;
        Assert.Equal(FlowFlags.TrueCondition, branch.Flags & FlowFlags.Condition);
        Assert.Same(statement.Expression(), branch.Node);
    }

    [Fact]
    public async Task RecursiveConsumersKeepTheirBudget()
    {
        var source = "const x = " + string.Join("+", Enumerable.Repeat("1", 600)) + ";";
        TypeScriptSourceFile input = new("main.ts", source);
        var analysis = TypeScriptCompiler.Analyze([input]);
        Assert.True(analysis.LimitExceeded);
        Assert.Contains(analysis.Diagnostics.Items, d => d.Code == DiagnosticCode.ParserNestingLimit);
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "p", input.Path, [], (input.Path, input.Text));
        Assert.True(compilation.LimitExceeded);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Code == DiagnosticCode.ParserNestingLimit);
    }
}
