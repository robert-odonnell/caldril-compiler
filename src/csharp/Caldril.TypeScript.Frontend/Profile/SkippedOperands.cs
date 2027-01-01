using System.Collections.Immutable;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// Where the left side of a `??` in a condition is false, "", 0 or NaN, the right side does not run and the condition
// fails. TypeScript (before its change #65409) takes a failed condition to have run the right side. What it narrows
// there, the type a read is proven to have leaves out (UnprovenRead). What it takes to be assigned there would be read as
// zero, so these questions follow the path it leaves out. The same goes for a default in an assignment pattern,
// `[a = (y = 5)] = xs`, which TypeScript takes to run always. They change no type, and answer with the left side
// or the default that begins such a path, or null.
internal sealed partial class Checker
{
    // Whether a read of a `let x: T` can come before every assignment, although TypeScript reports none.
    internal Node? MayBeUnassigned(Node read, Node declaration)
    {
        if (!GetSourceFileOfNode(read)!.HasSkippedOperands || GetControlFlowContainer(read) != GetControlFlowContainer(declaration) ||
            GetAssignmentTargetKind(read) == AssignmentKind.Definite)
            return null;
        var declared = GetTypeOfSymbol(declaration.Symbol()!);
        return HidesUnassigned(declared) ? null : SkipsAssignment(read, declared, GetControlFlowContainer(declaration), read.FlowNodeData()?.EntryFlow, declaration.Pos);
    }

    // The skipped value on a path that reaches the place and has not assigned the reference. From: the position
    // of the variable's declaration, before which nothing counts.
    private Node? SkipsAssignment(Node reference, Type declared, Node? container, FlowNode? place, int from)
    {
        var unassigned = GetOptionalType(declared, false);
        return SkippedPaths(reference, container, place, from).FirstOrDefault(path => ContainsUndefinedType(GetFlowTypeOfReferenceEx(reference, unassigned, unassigned, container, path.Start))).Skipped;
    }

    // Where each path through a skipped right side or default begins that reaches the place without assigning the
    // reference, and the left side or the default that begins it.
    internal IEnumerable<(FlowNode Start, Node Skipped)> SkippedPaths(Node reference, Node? container, FlowNode? place, int from)
    {
        if (place is null)
            yield break;
        var visited = new HashSet<(FlowNode, ImmutableList<FlowReduceLabelData>)>();
        var pending = new Stack<(FlowNode Flow, ImmutableList<FlowReduceLabelData> Reduced)>([(place, [])]);
        while (pending.TryPop(out var next))
        {
            CompilationBudget.Checkpoint();
            var (flow, reduced) = next;
            if (!visited.Add(next) || flow.CollapsedTo is null && !IsReachableFlowNode(flow) ||
                (flow.Flags & FlowFlags.Assignment) != 0 && IsMatchingReference(reference, flow.Node!))
                continue;
            // At a closure boundary use the original edge. The canonical edge
            // may already have discarded the branch that skips the assignment.
            if ((flow.Flags & FlowFlags.Start) != 0 && flow.Node is { } closure &&
                ContinuesInEnclosingFlow(closure, container, reference) && closure.FlowNodeData()?.EntryFlow is { } outer)
                pending.Push((outer, reduced));
            for (var path = flow.ShortCircuitPaths; path is not null; path = path.Next)
            {
                if (path.Left is { } left && left.Pos >= from && (IsTargetDefault(left) || CanBeFalsyAndPresent(left)))
                    yield return (path.Incoming.Canonical, left);
                pending.Push((path.Incoming, reduced));
            }
            if ((flow.Flags & FlowFlags.ReduceLabel) != 0)
            {
                var label = flow.Node!.AsFlowReduceLabelData();
                reduced = reduced.Contains(label) ? reduced : reduced.Add(label);
            }
            if (flow.Incoming is { } incoming)
                pending.Push((incoming, reduced));
            for (var path = reduced.FindLast(label => label.Target == flow) is { } only ? only.Antecedents : flow.Antecedents; path is not null; path = path.Next)
                pending.Push((path.Incoming, reduced));
        }
    }

    internal static bool IsTargetDefault(Node skipped) => skipped.Parent is { } parent &&
        (parent.Kind == Kind.ShorthandPropertyAssignment || parent.Kind == Kind.BinaryExpression && parent.RightSlot == skipped);

    // A logical left side is falsy in more ways than its type shows.
    private bool CanBeFalsyAndPresent(Node left) => IsLogicalExpression(left) || IsLogicalOrCoalescingAssignmentExpression(SkipParentheses(left)) ||
        (GetTypeFacts(GetNonNullableType(GetTypeOfExpression(left)), TypeFacts.Falsy) & TypeFacts.Falsy) != 0;
}
