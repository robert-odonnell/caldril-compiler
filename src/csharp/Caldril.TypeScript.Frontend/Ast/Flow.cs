// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/flow.go: FlowFlags,
// FlowNode, FlowList, FlowLabel, FlowSwitchClauseData (NewFlowSwitchClauseData, IsEmpty) and
// FlowReduceLabelData (NewFlowReduceLabelData).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Upstream allocates flow nodes from arenas; here they are
// ordinary objects. FlowLabel is upstream's alias of FlowNode, kept as a global using alias
// so that the binder and the checker translate literally. The two synthetic node kinds
// upstream numbers after KindCount are FlowKinds.SwitchClauseData and FlowKinds.ReduceLabelData.
// Also ported: upstream 982f62e "Add flow path for a falsy, non-nullish left operand of `??` and
// `??=`" (#65409) — FlowFlags.NonNullish.

global using FlowLabel = Caldril.TypeScript.Frontend.Ast.FlowNode;

namespace Caldril.TypeScript.Frontend.Ast;

// Upstream defines combined members with values equal to other members on purpose.
#pragma warning disable CA1069

[Flags]
internal enum FlowFlags : uint
{
    None = 0,
    Unreachable = 1 << 0, // Unreachable code
    Start = 1 << 1, // Start of flow graph
    BranchLabel = 1 << 2, // Non-looping junction
    LoopLabel = 1 << 3, // Looping junction
    Assignment = 1 << 4, // Assignment
    TrueCondition = 1 << 5, // Condition known to be true
    FalseCondition = 1 << 6, // Condition known to be false
    SwitchClause = 1 << 7, // Switch statement clause
    ArrayMutation = 1 << 8, // Potential array mutation
    Call = 1 << 9, // Potential assertion call
    ReduceLabel = 1 << 10, // Temporarily reduce antecedents of label
    Referenced = 1 << 11, // Referenced as antecedent once
    Shared = 1 << 12, // Referenced as antecedent more than once
    NonNullish = 1 << 13, // With FalseCondition, falsy but not nullish left operand of ?? or ??=
    Label = BranchLabel | LoopLabel,
    Condition = TrueCondition | FalseCondition,
}

internal sealed class FlowNode(FlowFlags flags)
{
    public FlowFlags Flags = flags;
    public Node? Node;                  // Associated AST node
    // A branch with a distinct short-circuit path still collapses in
    // the pinned graph. Preserve that branch at the use, never on its
    // (possibly shared) single antecedent or on the unreachable singleton.
    internal FlowNode? CollapsedTo;
    internal FlowNode Canonical => CollapsedTo ?? this;
    internal FlowNode? Incoming;
    public FlowNode? Antecedent
    {
        get => Incoming?.Canonical;
        set => Incoming = value;
    }
    public FlowList? Antecedents;       // Linked list of antecedents for FlowLabel
    public FlowList? ShortCircuitPaths; // Paths TypeScript leaves out, where ?? or a pattern skips a value (Profile/SkippedOperands.cs)

    public override string ToString() => Node is null ? Flags.ToString() : $"{Flags} {Node}";
}

internal sealed class FlowList(FlowNode flow, FlowList? next)
{
    internal FlowNode Incoming { get; } = flow;
    public FlowNode Flow => Incoming.Canonical;
    public FlowList? Next = next;
    internal Node? Left;                // On a path that begins at a `??`: its left side; where a pattern's default does not run: the default
}

internal static class FlowKinds
{
    // Upstream kindFlowSwitchClauseData and kindFlowReduceLabelData: KindCount + 1 + iota.
    public const Kind SwitchClauseData = Kind.Count + 1;
    public const Kind ReduceLabelData = Kind.Count + 2;
}

// FlowSwitchClauseData (synthetic AST node for FlowFlags.SwitchClause)
internal sealed class FlowSwitchClauseData(Node switchStatement, int clauseStart, int clauseEnd) : Node(FlowKinds.SwitchClauseData, -1, -1)
{
    public Node SwitchStatement { get; } = switchStatement;

    public int ClauseStart { get; } = clauseStart; // Start index of case/default clause range

    public int ClauseEnd { get; } = clauseEnd; // End index of case/default clause range

    public bool IsEmpty() => ClauseStart == ClauseEnd;

    public List<Node> Clauses => SwitchStatement.BodySlot!.ClausesList ?? [];

    // The binder uses a half-open range for grouped clauses. The same offsets
    // select the corresponding entries in the checker's parallel lists.
    public List<T> SelectRange<T>(List<T> entries) => entries.GetRange(ClauseStart, ClauseEnd - ClauseStart);

    // An empty range denotes the implicit fallthrough path. Use the first
    // default even while checking an ill-formed switch with several defaults.
    public bool IncludesDefault()
    {
        if (IsEmpty())
            return true;
        var index = Clauses.FindIndex(static clause => clause.Kind == Kind.DefaultClause);
        return index >= ClauseStart && index < ClauseEnd;
    }
}

// FlowReduceLabelData (synthetic AST node for FlowFlags.ReduceLabel)
internal sealed class FlowReduceLabelData(FlowLabel target, FlowList? antecedents) : Node(FlowKinds.ReduceLabelData, -1, -1)
{
    public FlowLabel Target { get; } = target; // Target label

    public FlowList? Antecedents { get; } = antecedents; // Temporary antecedent list
}
