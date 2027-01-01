using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// The control flow half of the ported binder on small programs, independent of the upstream
// checkout: the shape of the flow graph (the node kinds, conditions and antecedents
// upstream's binder builds), reachability flags, HasImplicitReturn and HasExplicitReturn,
// EndFlowNode, ReturnFlowNode and FallthroughFlowNode.
public sealed class FlowBinderTests
{
    private static SourceFile Bind(string source)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.False(diagnostics.HasErrors, string.Join("\n", diagnostics.Freeze().Items.Select(static d => d.Message)));
        var file = AstBuilder.Build("flow.ts", source, tree!);
        Binder.BindSourceFile(file);
        return file;
    }

    private static IEnumerable<Node> All(Node root) => SymbolLocator.Preorder(root);

    // The occurrence-th identifier (0-based) with this text.
    private static Node Identifier(Node root, string text, int occurrence = 0) =>
        All(root).Where(node => node.Kind == Kind.Identifier && node.Text == text).ElementAt(occurrence);

    private static Node First(Node root, Kind kind, string? name = null) =>
        All(root).First(node => node.Kind == kind && (name is null || node.Name()?.Text == name));

    private static Node Statement(Node root, string expressionText) =>
        All(root).First(node => node.Kind == Kind.ExpressionStatement && node.Expression() is { Kind: Kind.Identifier } e && e.Text == expressionText);

    private static List<FlowNode> Antecedents(FlowNode label)
    {
        var result = new List<FlowNode>();
        for (var list = label.Antecedents; list is not null; list = list.Next)
            result.Add(list.Flow);
        return result;
    }

    private static string ConditionText(FlowNode flow) => flow.Node is { Kind: Kind.Identifier } identifier ? identifier.Text : flow.Node?.Kind.ToString() ?? "";

    [Fact]
    public void AnIfStatementJoinsItsBranchesInABranchLabel()
    {
        var file = Bind("declare let x: boolean;\nif (x) { a; } else { b; }\nc;");
        var a = Identifier(file, "a").FlowNode!;
        Assert.Equal(FlowFlags.TrueCondition, a.Flags & ~(FlowFlags.Referenced | FlowFlags.Shared));
        Assert.Same(Identifier(file, "x", 1), a.Node);
        Assert.True((a.Antecedent!.Flags & FlowFlags.Start) != 0);
        var b = Identifier(file, "b").FlowNode!;
        Assert.True((b.Flags & FlowFlags.FalseCondition) != 0);
        var c = Identifier(file, "c").FlowNode!;
        Assert.True((c.Flags & FlowFlags.BranchLabel) != 0);
        Assert.Equal([a, b], Antecedents(c));
        // The statement carries the flow before it, as upstream's bindChildren sets it.
        Assert.Same(c, Statement(file, "c").FlowNode);
    }

    [Fact]
    public void CoalescingKeepsThePinnedBranchIdentityAndReferenceCounts()
    {
        var file = Bind("if (a ?? b) { yes; } else { no; } after;");
        var no = Identifier(file, "no").FlowNode!;
        Assert.Equal(FlowFlags.FalseCondition | FlowFlags.Referenced | FlowFlags.Shared, no.Flags);
        Assert.Same(Identifier(file, "b"), no.Node);
        Assert.Same(Identifier(file, "b").FlowNode, no.Antecedent);
        Assert.Same(no, Antecedents(Identifier(file, "after").FlowNode!)[1]);

        // A false target without any ordinary predecessors disappears.
        var empty = Bind("function f(a: boolean | undefined) { if (a ?? (b || true)) return; else { dead; } }");
        Assert.Null(Statement(empty, "dead").FlowNode);
        Assert.NotEqual(NodeFlags.None, Statement(empty, "dead").Flags & NodeFlags.Unreachable);
        Assert.Null(First(empty, Kind.FunctionDeclaration).EndFlowNode);

        var nested = Bind("function f(a: boolean | undefined) { if (a ?? (b || true)) {} else { while (b) return; } }");
        Assert.Null(First(nested, Kind.WhileStatement).FlowNode);
        Assert.Null(First(nested, Kind.ReturnStatement).FlowNode);
        Assert.Equal(NodeFlags.None, First(nested, Kind.FunctionDeclaration).Flags & NodeFlags.HasExplicitReturn);
    }

    [Fact]
    public void ANonNarrowingConditionAddsNoConditionNode()
    {
        var file = Bind("if (f() > 1) { a; }\nb;");
        var a = Identifier(file, "a").FlowNode!;
        // `f() > 1` is not a narrowing expression, so both branches keep the antecedent.
        Assert.True((a.Flags & FlowFlags.Start) != 0);
        Assert.Same(a, Identifier(file, "b").FlowNode);
    }

    [Fact]
    public void CodeAfterReturnIsUnreachableAndHasNoFlowNode()
    {
        var file = Bind("function f() {\n  return;\n  x;\n  let y = 1;\n  var z;\n}");
        var unreachable = Statement(file, "x");
        Assert.True((unreachable.Flags & NodeFlags.Unreachable) != 0);
        Assert.Null(unreachable.FlowNode);
        Assert.True((First(file, Kind.VariableStatement).Flags & NodeFlags.Unreachable) != 0);
        // `var z;` without an initializer is not potentially executable.
        Assert.Equal(NodeFlags.None, All(file).Where(static node => node.Kind == Kind.VariableStatement).Last().Flags & NodeFlags.Unreachable);
        var function = First(file, Kind.FunctionDeclaration);
        Assert.Equal(NodeFlags.None, function.Flags & NodeFlags.ReachabilityCheckFlags);
        Assert.Null(function.EndFlowNode);
    }

    [Fact]
    public void CapturePointsAreSeparateFromTypeScriptFlowAttachments()
    {
        var file = Bind("function f(x: number) { let y = 1; const C = class {}; switch (x) { case 0: z; break; default: d; } }");
        var body = First(file, Kind.Block);
        var list = First(file, Kind.VariableDeclarationList);
        var expression = First(file, Kind.ClassExpression);
        var clause = First(file, Kind.CaseClause);
        var otherwise = First(file, Kind.DefaultClause);
        foreach (var node in new[] { body, list, expression, clause, otherwise })
        {
            Assert.Null(node.FlowNode);
            Assert.NotNull(node.CreationFlow);
        }
        Assert.Same(Identifier(file, "y").FlowNode, body.CreationFlow);
        Assert.Same(Identifier(file, "C").FlowNode, list.CreationFlow);
        Assert.Same(list.CreationFlow, expression.CreationFlow);
        Assert.Same(Identifier(file, "z").FlowNode, clause.CreationFlow);
        Assert.Same(Identifier(file, "d").FlowNode, otherwise.CreationFlow);
    }

    [Fact]
    public void AnImplicitReturnIsFlaggedWithTheEndFlow()
    {
        var file = Bind("function f(a: boolean): number {\n  if (a) return 1;\n}\nfunction g() { }\nfunction h() { throw 0; }");
        var f = First(file, Kind.FunctionDeclaration, "f");
        Assert.Equal(NodeFlags.HasImplicitReturn | NodeFlags.HasExplicitReturn, f.Flags & NodeFlags.ReachabilityCheckFlags);
        Assert.True((f.EndFlowNode!.Flags & FlowFlags.FalseCondition) != 0);
        Assert.Equal("a", ConditionText(f.EndFlowNode));
        var g = First(file, Kind.FunctionDeclaration, "g");
        Assert.Equal(NodeFlags.HasImplicitReturn, g.Flags & NodeFlags.ReachabilityCheckFlags);
        Assert.True((g.EndFlowNode!.Flags & FlowFlags.Start) != 0);
        var h = First(file, Kind.FunctionDeclaration, "h");
        Assert.Equal(NodeFlags.None, h.Flags & NodeFlags.ReachabilityCheckFlags);
    }

    [Fact]
    public void LoopsBuildALoopLabelWithTheBackEdge()
    {
        var file = Bind("declare let c: boolean, d: boolean;\nwhile (c) {\n  if (d) break;\n  e;\n}\nf;");
        var e = Identifier(file, "e").FlowNode!;
        Assert.True((e.Flags & FlowFlags.FalseCondition) != 0);
        Assert.Equal("d", ConditionText(e));
        var cCondition = e.Antecedent!;
        Assert.True((cCondition.Flags & FlowFlags.TrueCondition) != 0);
        var loop = cCondition.Antecedent!;
        Assert.True((loop.Flags & FlowFlags.LoopLabel) != 0);
        // The entry and the back edge from the end of the body.
        var entries = Antecedents(loop);
        Assert.Equal(2, entries.Count);
        Assert.True((entries[0].Flags & FlowFlags.Start) != 0);
        Assert.Same(e, entries[1]);
        // After the loop: the false condition of `c` and the break.
        var after = Identifier(file, "f").FlowNode!;
        Assert.True((after.Flags & FlowFlags.BranchLabel) != 0);
        Assert.Equal(2, Antecedents(after).Count);
    }

    [Fact]
    public void AnInfiniteLoopWithoutBreakMakesTheRestUnreachable()
    {
        var file = Bind("function f(): number {\n  for (;;) { g(); }\n  x;\n}");
        Assert.True((Statement(file, "x").Flags & NodeFlags.Unreachable) != 0);
        Assert.Equal(NodeFlags.None, First(file, Kind.FunctionDeclaration).Flags & NodeFlags.ReachabilityCheckFlags);
    }

    [Fact]
    public void LabelsAreBreakAndContinueTargetsAndUnusedOnesAreFlagged()
    {
        var file = Bind("unused: { y; }\nouter: for (;;) {\n  inner: for (;;) { continue outer; }\n}\nx;\nlate: { z; }");
        var labels = All(file).Where(static node => node.Kind == Kind.LabeledStatement).Select(static node => node.LabelSlot!).ToList();
        Assert.Equal(["unused", "outer", "inner", "late"], labels.Select(static label => label.Text));
        Assert.NotEqual(NodeFlags.None, labels[0].Flags & NodeFlags.Unreachable);
        Assert.Equal(NodeFlags.None, labels[1].Flags & NodeFlags.Unreachable);
        Assert.NotEqual(NodeFlags.None, labels[2].Flags & NodeFlags.Unreachable);
        // Neither loop can exit, so what follows is unreachable, and a label in unreachable
        // code is not judged (bindChildren binds it without bindLabeledStatement).
        Assert.NotEqual(NodeFlags.None, Statement(file, "x").Flags & NodeFlags.Unreachable);
        Assert.Equal(NodeFlags.None, labels[3].Flags & NodeFlags.Unreachable);
    }

    [Fact]
    public void TryFinallyRoutesReturnsThroughTheFinallyBlock()
    {
        var file = Bind("function f() {\n  try { return 1; } finally { g; }\n  x;\n}\nfunction h() {\n  try { a = 1; } catch { b = 2; } finally { c; }\n  y;\n}");
        // The finally block is reachable from the return; the end of the try statement is not.
        Assert.Equal(NodeFlags.None, Statement(file, "g").Flags & NodeFlags.Unreachable);
        Assert.NotEqual(NodeFlags.None, Statement(file, "x").Flags & NodeFlags.Unreachable);
        var finallyFlow = Identifier(file, "c").FlowNode!;
        Assert.True((finallyFlow.Flags & FlowFlags.BranchLabel) != 0);
        // The normal exits of try and catch, then the exception sources.
        Assert.True(Antecedents(finallyFlow).Count >= 3);
        var after = Identifier(file, "y").FlowNode!;
        Assert.True((after.Flags & FlowFlags.ReduceLabel) != 0);
        var reduce = after.Node!.AsFlowReduceLabelData();
        Assert.Same(finallyFlow, reduce.Target);
        Assert.Equal(2, CountList(reduce.Antecedents));
    }

    private static int CountList(FlowList? list)
    {
        var count = 0;
        for (; list is not null; list = list.Next)
            count++;
        return count;
    }

    [Fact]
    public void SwitchClausesNarrowAndRecordFallthrough()
    {
        var file = Bind("declare let k: number;\nswitch (k) {\n  case 1: a;\n  case 2: b; break;\n  default: c;\n}\nd;");
        var clauses = First(file, Kind.CaseBlock).ClausesList!;
        Assert.NotNull(clauses[0].FallthroughFlowNode);
        Assert.Null(clauses[1].FallthroughFlowNode);
        Assert.Null(clauses[2].FallthroughFlowNode);
        var a = Identifier(file, "a").FlowNode!;
        Assert.True((a.Flags & FlowFlags.SwitchClause) != 0);
        var data = a.Node!.AsFlowSwitchClauseData();
        Assert.Equal((0, 1), (data.ClauseStart, data.ClauseEnd));
        // `b` is reached from its clause test and from the fallthrough of `case 1`.
        var b = Identifier(file, "b").FlowNode!;
        Assert.True((b.Flags & FlowFlags.BranchLabel) != 0);
        Assert.Equal(2, Antecedents(b).Count);
        // With a default clause there is no implicit unmatched path.
        var d = Identifier(file, "d").FlowNode!;
        Assert.All(Antecedents(d), static flow => Assert.False(flow.Node is FlowSwitchClauseData { ClauseStart: 0, ClauseEnd: 0 }));
    }

    [Fact]
    public void ASwitchWithoutDefaultHasAnEmptyClauseForTheUnmatchedValue()
    {
        var file = Bind("declare let k: number;\nswitch (k) { case 1: break; }\nd;");
        var d = Identifier(file, "d").FlowNode!;
        Assert.Contains(Antecedents(d), static flow => flow.Node is FlowSwitchClauseData data && data.IsEmpty());
    }

    [Fact]
    public void LogicalOperatorsChainConditions()
    {
        var file = Bind("declare let a: boolean, b: boolean;\nif (a && b) { x; }\nif (a || b) { y; }\nif (!a) { z; }");
        var x = Identifier(file, "x").FlowNode!;
        Assert.True((x.Flags & FlowFlags.TrueCondition) != 0);
        Assert.Equal("b", ConditionText(x));
        Assert.True((x.Antecedent!.Flags & FlowFlags.TrueCondition) != 0);
        Assert.Equal("a", ConditionText(x.Antecedent));
        var y = Identifier(file, "y").FlowNode!;
        Assert.True((y.Flags & FlowFlags.BranchLabel) != 0);
        var yAntecedents = Antecedents(y);
        Assert.Equal(["a", "b"], yAntecedents.Select(ConditionText));
        Assert.True((yAntecedents[1].Antecedent!.Flags & FlowFlags.FalseCondition) != 0);
        // `!a` swaps the targets for its operand; the condition node is the negation itself.
        var z = Identifier(file, "z").FlowNode!;
        Assert.True((z.Flags & FlowFlags.TrueCondition) != 0);
        Assert.Equal(Kind.PrefixUnaryExpression, z.Node!.Kind);
    }

    [Fact]
    public void AConditionalExpressionWithoutFlowEffectsKeepsTheFlow()
    {
        var file = Bind("declare let a: boolean;\nlet v = a ? p : q;\nw;");
        Assert.True((Identifier(file, "p").FlowNode!.Flags & FlowFlags.TrueCondition) != 0);
        Assert.True((Identifier(file, "q").FlowNode!.Flags & FlowFlags.FalseCondition) != 0);
        // After the declaration: its assignment, then directly the flow before the condition.
        var w = Identifier(file, "w").FlowNode!;
        Assert.True((w.Flags & FlowFlags.Assignment) != 0);
        Assert.Equal(Kind.VariableDeclaration, w.Node!.Kind);
    }

    [Fact]
    public void AssignmentsCallsAndArrayMutationsAreFlowNodes()
    {
        var file = Bind("let y = 1;\ny = 2;\nassert(y);\nconst arr: number[] = [];\narr.push(1);\narr[0] = 2;\nz;");
        // Walking back from `z`: each flow node and the AST node it records.
        var chain = new List<(FlowFlags, Kind)>();
        for (var flow = Identifier(file, "z").FlowNode; flow is not null; flow = flow.Antecedent)
            chain.Add((flow.Flags & ~(FlowFlags.Referenced | FlowFlags.Shared), flow.Node?.Kind ?? Kind.Unknown));
        Assert.Equal(
        [
            (FlowFlags.ArrayMutation, Kind.BinaryExpression),           // arr[0] = 2
            (FlowFlags.Assignment, Kind.ElementAccessExpression),       // its target arr[0]
            (FlowFlags.Call, Kind.CallExpression),                      // arr.push(1): a dotted call statement
            (FlowFlags.ArrayMutation, Kind.CallExpression),             // arr.push(1): push mutates arr
            (FlowFlags.Assignment, Kind.VariableDeclaration),           // const arr = []
            (FlowFlags.Call, Kind.CallExpression),                      // assert(y): a potential assertion
            (FlowFlags.Assignment, Kind.Identifier),                    // y = 2
            (FlowFlags.Assignment, Kind.VariableDeclaration),           // let y = 1
            (FlowFlags.Start, Kind.Unknown),
        ], chain);
    }

    [Fact]
    public void AnImmediatelyInvokedFunctionIsPartOfTheContainingFlow()
    {
        var file = Bind("(() => { if (q) return; r; })();\nafter;\n(async () => { return; })();\nlater;");
        var r = Identifier(file, "r").FlowNode!;
        Assert.True((r.Flags & FlowFlags.FalseCondition) != 0);
        // The IIFE's returns go to a label that becomes the flow after the call.
        var after = Identifier(file, "after").FlowNode!;
        Assert.True((after.Flags & FlowFlags.BranchLabel) != 0);
        Assert.Equal(2, Antecedents(after).Count);
        // An async arrow function is not inlined: it has its own start.
        var asyncArrow = All(file).Where(static node => node.Kind == Kind.ArrowFunction).Last();
        Assert.True((asyncArrow.Body()!.Statements()[0].FlowNode!.Flags & FlowFlags.Start) != 0);
    }

    [Fact]
    public void OptionalChainsActLikeLogicalAnd()
    {
        var file = Bind("declare let a: { b?: { c: boolean } } | undefined;\nif (a?.b?.c) { x; }\ny;");
        var x = Identifier(file, "x").FlowNode!;
        Assert.True((x.Flags & FlowFlags.TrueCondition) != 0);
        Assert.Equal(Kind.PropertyAccessExpression, x.Node!.Kind);       // a?.b?.c
        // `a?.b` is an outermost chain of its own (case 4), and upstream adds its true
        // condition both from bindOptionalChain and from bindOptionalExpression.
        var preChain = x.Antecedent!;
        Assert.True((preChain.Flags & FlowFlags.BranchLabel) != 0);
        var inner = Antecedents(preChain);
        Assert.Equal(2, inner.Count);
        Assert.All(inner, static flow => Assert.True((flow.Flags & FlowFlags.TrueCondition) != 0 && flow.Node!.Kind == Kind.PropertyAccessExpression));
        Assert.True((inner[0].Antecedent!.Flags & FlowFlags.TrueCondition) != 0);
        Assert.Equal("a", ConditionText(inner[0].Antecedent!));
        Assert.NotNull(All(file).First(static node => node.Kind == Kind.PropertyAccessExpression && node.QuestionDotToken() is not null));
    }

    [Fact]
    public void ConstructorsAndStaticBlocksGetAReturnFlowNode()
    {
        var file = Bind("class C {\n  p: number;\n  constructor(a: boolean) { if (a) { this.p = 1; return; } this.p = 2; }\n  static { s; }\n}");
        var constructor = First(file, Kind.Constructor);
        var returnFlow = constructor.ReturnFlowNode!;
        Assert.True((returnFlow.Flags & FlowFlags.BranchLabel) != 0);
        Assert.Equal(2, Antecedents(returnFlow).Count);
        Assert.NotNull(First(file, Kind.ClassStaticBlockDeclaration).ReturnFlowNode);
        // A function expression's start records the function.
        var expressionFile = Bind("const f = function () { x; };");
        var start = Identifier(expressionFile, "x").FlowNode!;
        Assert.True((start.Flags & FlowFlags.Start) != 0);
        Assert.Equal(Kind.FunctionExpression, start.Node!.Kind);
    }

    [Fact]
    public void ParameterInitializersJoinTheFlowWhenTheyHaveEffects()
    {
        var file = Bind("function f(a = g(), b = (h = 1)) { x; }");
        var x = Identifier(file, "x").FlowNode!;
        // The second initializer assigns, so its flow joins the flow that skips it.
        Assert.True((x.Flags & FlowFlags.BranchLabel) != 0);
        Assert.Equal(2, Antecedents(x).Count);
    }
}
