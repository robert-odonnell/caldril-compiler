using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// Whether something may write a storage after a test or an assignment proved what it holds, and before a read of it.
// The code between the two in the text counts, but for what no path from the proof to the read runs: the other
// arm of a condition, and a part that leaves the function or goes past the read. The flow graph alone cannot say which,
// since it has no nodes for most calls and joins the arms of a condition that narrows nothing.
internal sealed partial class Checker
{
    // Whether something between the proof and the read may write what the read reads: a call,
    // a suspension, an accessor, or a write through another reference. A loop around the read alone runs all of
    // its body in between. The flow node is the proof's, where it has one: of a condition, one outcome.
    private bool MayChangeBetween(Node proof, Node read, FlowNode? proven = null)
    {
        var isMember = read.Kind != Kind.Identifier;
        for (var part = read; part.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression; part = SkipParentheses(part.Expression()!))
            if (IsAccessor(part))
                return true;
        if (proof.End > read.Pos)
            return true;
        var scope = read;
        while ((scope.Pos > proof.Pos || scope.End < proof.End) && scope.Parent is { } parent)
        {
            if (IsFunctionLike(scope) && GetImmediatelyInvokedFunctionExpression(scope) is null || IsIterationStatement(scope, false) && Changes(scope, 0, int.MaxValue) ||
                RunsBehindTheText(scope, parent))
                return true;
            scope = parent;
        }
        // What a loop does once, before its first round, is not proven again in the next ones.
        if (scope.Kind == Kind.ForStatement && scope.InitializerSlot is { } start && Contains(start, proof) ||
            scope.Kind is Kind.ForOfStatement or Kind.ForInStatement && Contains(scope.Expression()!, proof))
            return Changes(scope, proof.End, int.MaxValue);
        if (!Changes(scope, proof.End, read.Pos))
            return false;
        return !IsProvenAgain(scope, read, proven) || ChangesOnTheWay(scope);

        bool Changes(Node node, int from, int to)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.End <= from || node.Pos >= to || IsTypeNode(node))
                return false;
            if (node.End <= to && node != scope && IsFunctionLike(node))
                return false;   // Running it is a call.
            return node.End <= to && MayWrite(node, isMember) || node.Children.Any(child => Changes(child, from, to));
        }

        // What stands behind a part and runs before it: the body before the step of a `for`, and every label of a `switch` before `default`.
        bool RunsBehindTheText(Node part, Node parent) =>
            parent.Kind == Kind.ForStatement && parent.IncrementorSlot == part && Changes(parent.StatementSlot!, 0, int.MaxValue) ||
            part.Kind == Kind.DefaultClause && parent.Children.Any(clause => clause.Kind == Kind.CaseClause && clause.Pos > part.Pos && Changes(clause.Expression()!, 0, int.MaxValue));

        // The same for the text between the two in a node that contains the read, or stands before it: only what runs.
        bool ChangesOnTheWay(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.End <= proof.End || node.Pos >= read.Pos || IsTypeNode(node))
                return false;
            var isBefore = node.End <= read.Pos;
            // A write in a `try` may run and still reach what follows it, however the block ends.
            if (node.Kind == Kind.TryStatement && (isBefore || !Contains(node.Children[0], read)))
                return Changes(node, proof.End, read.Pos);
            if (isBefore && (IsFunctionLike(node) || node.Kind == Kind.CallExpression && Leaves(node, read)))
                return false;
            if (isBefore && MayWrite(node, isMember))
                return true;
            switch (node.Kind)
            {
                case Kind.IfStatement:
                    return Arms(node, node.Expression()!, node.StatementSlot!, node.ElseStatementSlot);
                case Kind.ConditionalExpression:
                    return Arms(node, node.ConditionSlot!, node.WhenTrueSlot!, node.WhenFalseSlot);
                case Kind.ForStatement when node.IncrementorSlot is { } step && Contains(node.StatementSlot!, read):
                    return node.Children.Any(child => child != step && ChangesOnTheWay(child));
                case Kind.CaseBlock when !isBefore:
                    return ClausesBefore(node);
                default:
                    return node.Children.Any(ChangesOnTheWay);
            }
        }

        bool Arms(Node whole, Node condition, Node whenTrue, Node? whenFalse)
        {
            var outcome = OutcomeOf(whole, condition, proven);
            return ChangesOnTheWay(condition) || Arm(whenTrue, whenFalse, true) || whenFalse is not null && Arm(whenFalse, whenTrue, false);

            bool Arm(Node arm, Node? other, bool isTrue) =>
                outcome != !isTrue && !(other is not null && Contains(other, read)) && !(arm.End <= read.Pos && Leaves(arm, read)) && ChangesOnTheWay(arm);
        }

        // The clauses before the read's own have run as far as they fall through to it.
        bool ClausesBefore(Node block)
        {
            var clauses = block.Children;
            var own = clauses.FindIndex(clause => Contains(clause, read));
            if (own < 0 || ChangesOnTheWay(clauses[own]))
                return true;
            var fallsThrough = true;
            for (var index = own - 1; index >= 0; index--)
            {
                var parts = clauses[index].Children;
                var label = clauses[index].Kind == Kind.CaseClause ? clauses[index].Expression() : null;
                fallsThrough &= !(parts.Any(part => part != label && Ends(part, read)) && !JumpsElsewhere(clauses[index], clauses[index], read));
                if (label is not null && ChangesOnTheWay(label) || fallsThrough && parts.Any(part => part != label && ChangesOnTheWay(part)))
                    return true;
            }
            return false;
        }
    }

    private static bool Contains(Node node, Node part) => node.Pos <= part.Pos && part.End <= node.End;

    // Whether every way from what goes past the read back to it proves the read again: no loop holds both, or no path
    // from the start of the function reaches the read without the proof.
    private static bool IsProvenAgain(Node scope, Node read, FlowNode? proven)
    {
        var loop = FindAncestor(scope, static node => IsIterationStatement(node, false) || IsFunctionOrSourceFile(node));
        if (loop is null || !IsIterationStatement(loop, false))
            return true;
        if (proven?.Node is not { } proof || read.FlowNodeData()?.EntryFlow is not { } place)
            return false;
        var visited = new HashSet<FlowNode>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<FlowNode>([place]);
        while (pending.TryPop(out var flow))
        {
            if (!visited.Add(flow) || flow.Node is { } node && IsSameProof(node, proof))
                continue;
            if ((flow.Flags & FlowFlags.Start) != 0)
                return false;
            if (flow.CollapsedTo is { } canonical)
                pending.Push(canonical);
            if (flow.Incoming is { } incoming)
                pending.Push(incoming);
            for (var path = flow.Antecedents; path is not null; path = path.Next)
                pending.Push(path.Incoming);
            for (var path = flow.ShortCircuitPaths; path is not null; path = path.Next)
                pending.Push(path.Incoming);
        }
        return true;
    }

    private static bool IsSameProof(Node node, Node proof) => node == proof ||
        node is FlowSwitchClauseData clause && proof is FlowSwitchClauseData other && clause.SwitchStatement == other.SwitchStatement;

    // What the condition of an `if` or a `? :` gave where one of its parts had the outcome that the flow node says, or null.
    private static bool? OutcomeOf(Node whole, Node condition, FlowNode? proven)
    {
        if (proven?.Node is not { } part || (proven.Flags & FlowFlags.Condition) == 0 || !Contains(condition, part))
            return null;
        var outcome = (proven.Flags & FlowFlags.TrueCondition) != 0;
        while (part != condition)
        {
            var parent = part.Parent;
            if (parent is null || parent == whole)
                return null;
            switch (parent.Kind)
            {
                case Kind.ParenthesizedExpression:
                    break;
                case Kind.PrefixUnaryExpression when parent.OperatorKind == Kind.ExclamationToken:
                    outcome = !outcome;
                    break;
                case Kind.BinaryExpression when parent.OperatorTokenSlot!.Kind == Kind.AmpersandAmpersandToken && !outcome:
                case Kind.BinaryExpression when parent.OperatorTokenSlot!.Kind == Kind.BarBarToken && outcome:
                    break;
                default:
                    return null;
            }
            part = parent;
        }
        return outcome;
    }

    // Whether what runs a part goes elsewhere than to the read behind it: out of the function, or past the read.
    private bool Leaves(Node part, Node read) => Ends(part, read) && !JumpsElsewhere(part, part, read);

    // Whether nothing behind a statement, or behind a call, runs after it. False where it is not certain.
    private bool Ends(Node node, Node read) => node.Kind switch
    {
        Kind.ReturnStatement or Kind.ThrowStatement => true,
        Kind.BreakStatement or Kind.ContinueStatement => TargetOf(node) is { } target && Contains(target, read),
        Kind.Block => node.Children.Any(child => Ends(child, read)),
        Kind.IfStatement => node.ElseStatementSlot is { } other && Ends(node.StatementSlot!, read) && Ends(other, read),
        Kind.ExpressionStatement or Kind.ParenthesizedExpression => Ends(node.Expression()!, read),
        Kind.CallExpression => node.QuestionDotTokenSlot is null && (GetTypeOfExpression(node).Flags & TypeFlags.Never) != 0,
        _ => false,
    };

    // Whether a part has a `break` or `continue` to a place behind the part and before the read.
    private static bool JumpsElsewhere(Node node, Node part, Node read)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsFunctionLike(node))
            return false;
        if (node.Kind is Kind.BreakStatement or Kind.ContinueStatement)
            return TargetOf(node) is not { } target || !Contains(target, read) && !Contains(part, target);
        return node.Children.Any(child => JumpsElsewhere(child, part, read));
    }

    // The statement that a `break` or `continue` names or stands in.
    private static Node? TargetOf(Node jump)
    {
        var label = jump.LabelSlot?.Text;
        for (var node = jump.Parent; node is not null && !IsFunctionLike(node); node = node.Parent)
            if (label is null ? IsIterationStatement(node, false) || jump.Kind == Kind.BreakStatement && node.Kind == Kind.SwitchStatement : node.Kind == Kind.LabeledStatement && node.LabelSlot!.Text == label)
                return node;
        return null;
    }

    private bool MayWrite(Node node, bool isMember) => node.Kind switch
    {
        Kind.CallExpression or Kind.TaggedTemplateExpression or Kind.NewExpression or Kind.AwaitExpression or Kind.YieldExpression or
            Kind.ForOfStatement or Kind.SpreadElement => true,
        Kind.VariableDeclarationList => (node.Flags & NodeFlags.Using) != 0,
        Kind.PropertyAccessExpression or Kind.ElementAccessExpression => IsAccessor(node),
        Kind.TemplateSpan => MaybeTypeOfKind(GetTypeOfExpression(node.Expression()!), TypeFlags.Object),
        Kind.PostfixUnaryExpression => isMember && SkipParentheses(node.Expression()!).Kind != Kind.Identifier,
        Kind.PrefixUnaryExpression => isMember && node.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken && SkipParentheses(node.Expression()!).Kind != Kind.Identifier,
        Kind.BinaryExpression => isMember && IsAssignmentExpression(node, false) && SkipParentheses(node.LeftSlot!).Kind != Kind.Identifier,
        _ => false,
    };

    private bool IsAccessor(Node access) => access.Kind == Kind.PropertyAccessExpression && GetSymbolAtLocationOf(access.Name()!) is { } symbol && (symbol.Flags & SymbolFlags.Accessor) != 0;
}
