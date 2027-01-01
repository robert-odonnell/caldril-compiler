// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/binder/binder.go: the
// control flow half of the binder. The flow state of Binder, ActiveLabel, newFlowNode,
// newFlowNodeEx, createLoopLabel, createBranchLabel, createReduceLabel, createFlowCondition,
// createFlowMutation, createFlowSwitchClause, createFlowCall, newFlowList, combineFlowLists,
// setFlowNodeReferenced, addAntecedent, finishFlowLabel, bindNodeList, bindModifiers,
// setContinueTarget, doWithConditionalBranches, bindCondition, bindIterativeStatement,
// isLogicalAssignmentExpression, bindAssignmentTargetFlow, bindDestructuringTargetFlow,
// bindWhileStatement, bindDoStatement, bindForStatement, bindForInOrForOfStatement,
// bindIfStatement, bindReturnStatement, bindThrowStatement, bindBreakStatement,
// bindContinueStatement, bindBreakOrContinueStatement, findActiveLabel,
// bindBreakOrContinueFlow, bindTryStatement, bindSwitchStatement, bindCaseBlock,
// bindCaseOrDefaultClause, bindExpressionStatement, maybeBindExpressionFlowIfCall,
// bindLabeledStatement, bindPrefixUnaryExpressionFlow, bindPostfixUnaryExpressionFlow,
// bindDestructuringAssignmentFlow, bindBinaryExpressionFlow, bindLogicalLikeExpression,
// bindDeleteExpressionFlow, bindConditionalExpressionFlow, bindVariableDeclarationFlow,
// bindInitializedVariableFlow, bindAccessExpressionFlow, bindOptionalChainFlow,
// bindOptionalChain, bindOptionalExpression, bindOptionalChainRest, bindCallExpressionFlow,
// bindNonNullExpressionFlow, bindBindingElementFlow, bindParameterFlow, bindInitializer,
// setFlowNode, setReturnFlowNode, isGeneratorFunctionExpression, isNarrowingExpression,
// containsNarrowableReference, isNarrowableReference, hasNarrowableArgument,
// isNarrowingBinaryExpression, isNarrowableOperand, isNarrowingTypeOfOperands,
// isStatementCondition, isTopLevelLogicalExpression. The flow parts of bind, bindContainer
// and bindChildren are in Binder.cs, where upstream has them.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Flow nodes are ordinary objects rather than arena entries.
// Record the extra paths from upstream 982f62e (#65409) alongside the graph.
// The pinned antecedents are unchanged. A derived view can include those edges.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Binding;

internal sealed class ActiveLabel
{
    internal ActiveLabel? next;
    internal FlowLabel? breakTarget;
    internal FlowLabel? continueTarget;
    internal string name = "";
    internal bool referenced;

    public FlowNode? BreakTarget() => breakTarget;

    public FlowNode? ContinueTarget() => continueTarget;
}

internal sealed partial class Binder
{
    private readonly FlowNode unreachableFlow = NewFlowNode(FlowFlags.Unreachable);
    private FlowNode? currentFlow;
    private FlowLabel? currentBreakTarget;
    private FlowLabel? currentContinueTarget;
    private FlowLabel? currentReturnTarget;
    private FlowLabel? currentTrueTarget;
    private FlowLabel? currentFalseTarget;
    private FlowLabel? currentNullishTarget; // Target of a nullish left operand of the ?? or ??= whose left operand is being bound
    private FlowLabel? currentFalsyTarget; // Target of a falsy, non-nullish left operand of that ?? or ??=
    private FlowLabel? currentExceptionTarget;
    private FlowNode? preSwitchCaseFlow;
    private ActiveLabel? activeLabelList;
    private bool hasExplicitReturn;
    private FlowEffects flowEffects;
    private bool inAssignmentPattern;

    private static FlowNode NewFlowNode(FlowFlags flags) => new(flags);

    private static FlowNode NewFlowNodeEx(FlowFlags flags, Node? node, FlowNode? antecedent)
    {
        var result = NewFlowNode(flags);
        result.Node = node;
        result.Antecedent = antecedent;
        // A branch reachable only via an additional edge stays absent
        // from the pinned graph through each subsequent operation.
        if (antecedent?.CollapsedTo is { } target && (target.Flags & FlowFlags.Unreachable) != 0)
            result.CollapsedTo = target;
        return result;
    }

    private static FlowLabel CreateLoopLabel() => NewFlowNode(FlowFlags.LoopLabel);

    private static FlowLabel CreateBranchLabel() => NewFlowNode(FlowFlags.BranchLabel);

    private static FlowNode CreateReduceLabel(FlowLabel target, FlowList? antecedents, FlowNode antecedent) =>
        NewFlowNodeEx(FlowFlags.ReduceLabel, new FlowReduceLabelData(target, antecedents), antecedent);

    private FlowNode CreateFlowCondition(FlowFlags flags, FlowNode antecedent, Node? expression)
    {
        if ((antecedent.Flags & FlowFlags.Unreachable) != 0)
            return antecedent;
        if (expression is null)
            return (flags & FlowFlags.TrueCondition) != 0 ? antecedent : unreachableFlow;
        if ((flags & FlowFlags.NonNullish) != 0)
        {
            var kind = SkipParentheses(expression).Kind;
            if (kind is Kind.TrueKeyword or Kind.NullKeyword)
                return unreachableFlow;
        }
        if ((expression.Kind == Kind.TrueKeyword && (flags & FlowFlags.FalseCondition) != 0 ||
                expression.Kind == Kind.FalseKeyword && (flags & FlowFlags.TrueCondition) != 0) &&
            !IsExpressionOfOptionalChainRoot(expression) && !IsNullishCoalesce(expression.Parent!))
        {
            return unreachableFlow;
        }
        if (!IsNarrowingExpression(expression))
            return antecedent;
        if ((flags & FlowFlags.NonNullish) == 0)
            SetFlowNodeReferenced(antecedent);
        return NewFlowNodeEx(flags, expression, antecedent);
    }

    private FlowNode CreateFlowMutation(FlowFlags flags, FlowNode antecedent, Node node)
    {
        SetFlowNodeReferenced(antecedent);
        MarkFlowEffects(antecedent);
        var result = NewFlowNodeEx(flags, node, antecedent);
        if (currentExceptionTarget is not null)
            AddAntecedent(currentExceptionTarget, result);
        return result;
    }

    private static FlowNode CreateFlowSwitchClause(FlowNode antecedent, Node switchStatement, int clauseStart, int clauseEnd)
    {
        SetFlowNodeReferenced(antecedent);
        return NewFlowNodeEx(FlowFlags.SwitchClause, new FlowSwitchClauseData(switchStatement, clauseStart, clauseEnd), antecedent);
    }

    private FlowNode CreateFlowCall(FlowNode antecedent, Node node)
    {
        SetFlowNodeReferenced(antecedent);
        MarkFlowEffects(antecedent);
        return NewFlowNodeEx(FlowFlags.Call, node, antecedent);
    }

    private static FlowList NewFlowList(FlowNode head, FlowList? tail) => new(head, tail);

    private static FlowList? CombineFlowLists(FlowList? head, FlowList? tail)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return head is null ? tail : NewFlowList(head.Incoming, CombineFlowLists(head.Next, tail));
    }

    private static void SetFlowNodeReferenced(FlowNode flow)
    {
        if (flow.CollapsedTo is { } target)
        {
            if ((target.Flags & FlowFlags.Unreachable) != 0)
                return;
            flow = target;
        }
        // On first reference we set the Referenced flag, thereafter we set the Shared flag
        if ((flow.Flags & FlowFlags.Referenced) == 0)
            flow.Flags |= FlowFlags.Referenced;
        else
            flow.Flags |= FlowFlags.Shared;
    }

    private static void AddAntecedent(FlowLabel label, FlowNode antecedent)
    {
        if ((antecedent.Flags & FlowFlags.Unreachable) != 0)
            return;
        // Deduplicate by the pinned identity, retaining any different edge
        // at this use for a view that follows short-circuit paths.
        var target = antecedent.Canonical;
        if ((target.Flags & FlowFlags.Unreachable) != 0)
        {
            // A loop header is used before its back edges are known and
            // never goes through FinishFlowLabel. Its entry still decides
            // whether the loop is present in the ordinary graph.
            if ((label.Flags & FlowFlags.LoopLabel) != 0 && label.Antecedents is null)
                label.CollapsedTo = target;
            AddShortCircuitPath(label, antecedent);
            return;
        }
        // If antecedent isn't already on the Antecedents list, add it to the end of the list
        FlowList? last = null;
        for (var list = label.Antecedents; list is not null; list = list.Next)
        {
            if (list.Flow == target)
            {
                if (list.Incoming != antecedent)
                    AddShortCircuitPath(label, antecedent);
                return;
            }
            last = list;
        }
        if (last is null)
            label.Antecedents = NewFlowList(antecedent, null);
        else
            last.Next = NewFlowList(antecedent, null);
        SetFlowNodeReferenced(antecedent);
    }

    private static void AddShortCircuitPath(FlowLabel label, FlowNode edge)
    {
        if ((edge.Flags & FlowFlags.Unreachable) == 0)
            label.ShortCircuitPaths = NewFlowList(edge, label.ShortCircuitPaths);
    }

    private void AddSkippedOperand(FlowLabel label, FlowNode edge, Node left)
    {
        if ((edge.Flags & FlowFlags.Unreachable) != 0)
            return;
        label.ShortCircuitPaths = new(edge, label.ShortCircuitPaths) { Left = left };
        file.HasSkippedOperands = true;
    }

    [Flags]
    internal enum FlowEffects
    {
        None = 0,
        Pinned = 1,
        ShortCircuit = 2,
    }

    // An effect at a flow only a short-circuit path reaches is invisible to the
    // pin: checkUnreachable binds no flow there (as for the singleton itself).
    private void MarkFlowEffects(FlowNode? flow) =>
        flowEffects |= flow is not null && flow != unreachableFlow && flow.Canonical == unreachableFlow
            ? FlowEffects.ShortCircuit : FlowEffects.Pinned;

    // The pinned binder starts logical and conditional expressions with fresh
    // effects. An optional chain inherits the enclosing effects. In either case
    // choose the join before merging the effects back into the enclosing region.
    internal readonly struct ExpressionRegion
    {
        private readonly FlowNode? before;
        private readonly FlowEffects outer;
        internal FlowLabel Join { get; }

        internal ExpressionRegion(FlowNode? before, ref FlowEffects effects, bool optionalChain)
        {
            this.before = before;
            outer = effects;
            Join = CreateBranchLabel();
            if (!optionalChain)
                effects = FlowEffects.None;
        }

        internal FlowNode? Finish(ref FlowEffects effects, FlowNode unreachable)
        {
            var inner = effects;
            effects |= outer;
            if ((inner & FlowEffects.Pinned) != 0)
                return FinishFlowLabel(Join, unreachable);
            // The ordinary graph keeps its incoming flow. Only the additional
            // view gets a join for effects specific to a skipped operand.
            if ((inner & FlowEffects.ShortCircuit) == 0 || before is null || Join.Antecedents is null && Join.ShortCircuitPaths is null)
                return before;
            Join.CollapsedTo = before.Canonical;
            return Join;
        }
    }

    private FlowNode FinishFlowLabel(FlowLabel label) => FinishFlowLabel(label, unreachableFlow);

    private static FlowNode FinishFlowLabel(FlowLabel label, FlowNode unreachableFlow)
    {
        if (label.Antecedents?.Next is not null)
            return label;
        var target = label.Antecedents?.Incoming ?? unreachableFlow;
        if (label.ShortCircuitPaths is null)
            return target;
        label.CollapsedTo = target.Canonical;
        return label;
    }

    private void BindNodeList(IReadOnlyList<Node>? nodeList)
    {
        if (nodeList is not null)
            BindEach(nodeList);
    }

    private void BindModifiers(IReadOnlyList<Node>? modifiers)
    {
        if (modifiers is not null)
            BindEach(modifiers);
    }

    private void SetContinueTarget(Node node, FlowLabel target)
    {
        var label = activeLabelList;
        while (label is not null && node.Parent!.Kind == Kind.LabeledStatement)
        {
            label.continueTarget = target;
            label = label.next;
            node = node.Parent;
        }
    }

    private void DoWithConditionalBranches(Action<Node?> action, Node? value, FlowLabel? trueTarget, FlowLabel? falseTarget)
    {
        var savedTrueTarget = currentTrueTarget;
        var savedFalseTarget = currentFalseTarget;
        currentTrueTarget = trueTarget;
        currentFalseTarget = falseTarget;
        action(value);
        currentTrueTarget = savedTrueTarget;
        currentFalseTarget = savedFalseTarget;
    }

    private void BindCondition(Node? node, FlowLabel trueTarget, FlowLabel falseTarget)
    {
        DoWithConditionalBranches(Bind, node, trueTarget, falseTarget);
        if (node is null || !IsLogicalAssignmentExpression(node) && !IsLogicalExpression(node) && !(IsOptionalChain(node) && IsOutermostOptionalChain(node)))
            AddConditionEdges(node, trueTarget, falseTarget);
    }

    private void AddConditionEdges(Node? node, FlowLabel trueTarget, FlowLabel falseTarget)
    {
        AddAntecedent(trueTarget, CreateFlowCondition(FlowFlags.TrueCondition, currentFlow!, node));
        AddAntecedent(falseTarget, CreateFlowCondition(FlowFlags.FalseCondition, currentFlow!, node));
    }

    private void BindIterativeStatement(Node? node, FlowLabel breakTarget, FlowLabel continueTarget)
    {
        var saveBreakTarget = currentBreakTarget;
        var saveContinueTarget = currentContinueTarget;
        currentBreakTarget = breakTarget;
        currentContinueTarget = continueTarget;
        Bind(node);
        currentBreakTarget = saveBreakTarget;
        currentContinueTarget = saveContinueTarget;
    }

    private static bool IsLogicalAssignmentExpression(Node node) => IsLogicalOrCoalescingAssignmentExpression(SkipParentheses(node));

    private void BindAssignmentTargetFlow(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ArrayLiteralExpression:
                foreach (var e in node.ElementsList ?? [])
                {
                    if (e.Kind == Kind.SpreadElement)
                        BindAssignmentTargetFlow(e.Expression()!);
                    else
                        BindDestructuringTargetFlow(e);
                }
                break;
            case Kind.ObjectLiteralExpression:
                foreach (var p in node.PropertiesList ?? [])
                {
                    switch (p.Kind)
                    {
                        case Kind.PropertyAssignment:
                            BindDestructuringTargetFlow(p.Initializer()!);
                            break;
                        case Kind.ShorthandPropertyAssignment:
                            BindAssignmentTargetFlow(p.Name()!);
                            break;
                        case Kind.SpreadAssignment:
                            BindAssignmentTargetFlow(p.Expression()!);
                            break;
                    }
                }
                break;
            default:
                if (IsNarrowableReference(node))
                    currentFlow = CreateFlowMutation(FlowFlags.Assignment, currentFlow!, node);
                break;
        }
    }

    private void BindDestructuringTargetFlow(Node node)
    {
        if (IsBinaryExpression(node) && node.OperatorTokenSlot!.Kind == Kind.EqualsToken)
            BindAssignmentTargetFlow(node.LeftSlot!);
        else
            BindAssignmentTargetFlow(node);
    }

    private FlowLabel EnterLoop(Node node, FlowLabel? continueTarget = null)
    {
        var header = CreateLoopLabel();
        SetContinueTarget(node, continueTarget ?? header);
        AddAntecedent(header, currentFlow!);
        currentFlow = header;
        return header;
    }

    private void BindWhileStatement(Node node)
    {
        var preWhileLabel = EnterLoop(node);
        var preBodyLabel = CreateBranchLabel();
        var postWhileLabel = CreateBranchLabel();
        BindCondition(node.Expression(), preBodyLabel, postWhileLabel);
        currentFlow = FinishFlowLabel(preBodyLabel);
        BindIterativeStatement(node.StatementSlot, postWhileLabel, preWhileLabel);
        AddAntecedent(preWhileLabel, currentFlow!);
        currentFlow = FinishFlowLabel(postWhileLabel);
    }

    private void BindDoStatement(Node node)
    {
        var preConditionLabel = CreateBranchLabel();
        var preDoLabel = EnterLoop(node, preConditionLabel);
        var postDoLabel = CreateBranchLabel();
        BindIterativeStatement(node.StatementSlot, postDoLabel, preConditionLabel);
        AddAntecedent(preConditionLabel, currentFlow!);
        currentFlow = FinishFlowLabel(preConditionLabel);
        BindCondition(node.Expression(), preDoLabel, postDoLabel);
        currentFlow = FinishFlowLabel(postDoLabel);
    }

    private FlowLabel? EnterForLoop(Node node)
    {
        var counted = node.Kind == Kind.ForStatement;
        Bind(counted ? node.Initializer() : node.Expression());
        // A throwing initializer or iterable leaves no entry edge. AddAntecedent
        // would discard it, leaving a cycle of back edges with no way to reach
        // the start. A short-circuit-only entry still has an edge in that view.
        if (currentFlow != unreachableFlow)
            return EnterLoop(node);
        Bind(counted ? node.ConditionSlot : node.Initializer());
        Bind(node.StatementSlot);
        if (counted)
            Bind(node.IncrementorSlot);
        return null;
    }

    private void BindForStatement(Node node)
    {
        if (EnterForLoop(node) is not { } preLoopLabel)
            return;
        var preBodyLabel = CreateBranchLabel();
        var preIncrementorLabel = CreateBranchLabel();
        var postLoopLabel = CreateBranchLabel();
        BindCondition(node.ConditionSlot, preBodyLabel, postLoopLabel);
        currentFlow = FinishFlowLabel(preBodyLabel);
        // The pinned graph targets the incrementor for an unlabelled continue
        // and the loop header for a labelled continue.
        BindIterativeStatement(node.StatementSlot, postLoopLabel, preIncrementorLabel);
        AddAntecedent(preIncrementorLabel, currentFlow!);
        currentFlow = FinishFlowLabel(preIncrementorLabel);
        Bind(node.IncrementorSlot);
        AddAntecedent(preLoopLabel, currentFlow!);
        currentFlow = FinishFlowLabel(postLoopLabel);
    }

    private void BindForInOrForOfStatement(Node node)
    {
        if (EnterForLoop(node) is not { } preLoopLabel)
            return;
        var postLoopLabel = CreateBranchLabel();
        if (node.Kind == Kind.ForOfStatement && node.Children is [{ Kind: Kind.AwaitKeyword } modifier, ..])
            Bind(modifier);
        AddAntecedent(postLoopLabel, currentFlow!);
        var initializer = node.Initializer()!;
        Bind(initializer);
        if (initializer.Kind != Kind.VariableDeclarationList)
            BindAssignmentTargetFlow(initializer);
        BindIterativeStatement(node.StatementSlot, postLoopLabel, preLoopLabel);
        AddAntecedent(preLoopLabel, currentFlow!);
        currentFlow = FinishFlowLabel(postLoopLabel);
    }

    private void BindIfStatement(Node node)
    {
        var thenLabel = CreateBranchLabel();
        var elseLabel = CreateBranchLabel();
        var postIfLabel = CreateBranchLabel();
        BindCondition(node.Expression(), thenLabel, elseLabel);
        currentFlow = FinishFlowLabel(thenLabel);
        Bind(node.StatementSlot);       // ThenStatement
        AddAntecedent(postIfLabel, currentFlow!);
        currentFlow = FinishFlowLabel(elseLabel);
        Bind(node.ElseStatementSlot);
        AddAntecedent(postIfLabel, currentFlow!);
        currentFlow = FinishFlowLabel(postIfLabel);
    }

    private void BindReturnStatement(Node node)
    {
        var ordinaryReturn = currentFlow?.CollapsedTo != unreachableFlow;
        Bind(node.Expression());
        if (currentReturnTarget is not null)
            AddAntecedent(currentReturnTarget, currentFlow!);
        MarkFlowEffects(currentFlow);
        currentFlow = unreachableFlow;
        hasExplicitReturn |= ordinaryReturn;
    }

    private void BindThrowStatement(Node node)
    {
        Bind(node.Expression());
        MarkFlowEffects(currentFlow);
        currentFlow = unreachableFlow;
    }

    private void BindBreakStatement(Node node) =>
        BindBreakOrContinueStatement(node.LabelSlot, currentBreakTarget, static label => label.BreakTarget());

    private void BindContinueStatement(Node node) =>
        BindBreakOrContinueStatement(node.LabelSlot, currentContinueTarget, static label => label.ContinueTarget());

    private void BindBreakOrContinueStatement(Node? label, FlowNode? currentTarget, Func<ActiveLabel, FlowNode?> getTarget)
    {
        Bind(label);
        if (label is not null)
        {
            var activeLabel = FindActiveLabel(label.Text);
            if (activeLabel is not null)
            {
                if (currentFlow?.CollapsedTo != unreachableFlow)
                    activeLabel.referenced = true;
                BindBreakOrContinueFlow(getTarget(activeLabel));
            }
        }
        else
        {
            BindBreakOrContinueFlow(currentTarget);
        }
    }

    private ActiveLabel? FindActiveLabel(string name)
    {
        for (var label = activeLabelList; label is not null; label = label.next)
        {
            if (label.name == name)
                return label;
        }
        return null;
    }

    private void BindBreakOrContinueFlow(FlowLabel? flowLabel)
    {
        if (flowLabel is not null)
        {
            AddAntecedent(flowLabel, currentFlow!);
            MarkFlowEffects(currentFlow);
            currentFlow = unreachableFlow;
        }
    }

    private void BindTryStatement(Node node)
    {
        // We conservatively assume that *any* code in the try block can cause an exception, but we only need
        // to track code that causes mutations (because only mutations widen the possible control flow type of
        // a variable). The exceptionLabel is the target label for control flows that result from exceptions.
        // We add all mutation flow nodes as antecedents of this label such that we can analyze them as possible
        // antecedents of the start of catch or finally blocks. Furthermore, we add the current control flow to
        // represent exceptions that occur before any mutations.
        var tryBlock = node.BodySlot;
        var catchClause = node.CatchClauseSlot;
        var finallyBlock = node.FinallyBlockSlot;
        var saveReturnTarget = currentReturnTarget;
        var saveExceptionTarget = currentExceptionTarget;
        var normalExitLabel = CreateBranchLabel();
        var returnLabel = CreateBranchLabel();
        var exceptionLabel = CreateBranchLabel();
        if (finallyBlock is not null)
            currentReturnTarget = returnLabel;
        AddAntecedent(exceptionLabel, currentFlow!);
        currentExceptionTarget = exceptionLabel;
        Bind(tryBlock);
        AddAntecedent(normalExitLabel, currentFlow!);
        if (catchClause is not null)
        {
            // Start of catch clause is the target of exceptions from try block.
            currentFlow = FinishFlowLabel(exceptionLabel);
            // The currentExceptionTarget now represents control flows from exceptions in the catch clause.
            // Effectively, in a try-catch-finally, if an exception occurs in the try block, the catch block
            // acts like a second try block.
            exceptionLabel = CreateBranchLabel();
            AddAntecedent(exceptionLabel, currentFlow);
            currentExceptionTarget = exceptionLabel;
            Bind(catchClause);
            AddAntecedent(normalExitLabel, currentFlow!);
        }
        currentReturnTarget = saveReturnTarget;
        currentExceptionTarget = saveExceptionTarget;
        if (finallyBlock is not null)
        {
            // Possible ways control can reach the finally block:
            // 1) Normal completion of try block of a try-finally or try-catch-finally
            // 2) Normal completion of catch block (following exception in try block) of a try-catch-finally
            // 3) Return in try or catch block of a try-finally or try-catch-finally
            // 4) Exception in try block of a try-finally
            // 5) Exception in catch block of a try-catch-finally
            // When analyzing a control flow graph that starts inside a finally block we want to consider all
            // five possibilities above. However, when analyzing a control flow graph that starts outside (past)
            // the finally block, we only want to consider the first two (if we're past a finally block then it
            // must have completed normally). Likewise, when analyzing a control flow graph from return statements
            // in try or catch blocks in an IIFE, we only want to consider the third. To make this possible, we
            // inject a ReduceLabel node into the control flow graph. This node contains an alternate reduced
            // set of antecedents for the pre-finally label. As control flow analysis passes by a ReduceLabel
            // node, the pre-finally label is temporarily switched to the reduced antecedent set.
            var finallyLabel = CreateBranchLabel();
            finallyLabel.Antecedents = CombineFlowLists(normalExitLabel.Antecedents, CombineFlowLists(exceptionLabel.Antecedents, returnLabel.Antecedents));
            currentFlow = finallyLabel;
            Bind(finallyBlock);
            if ((currentFlow!.Flags & FlowFlags.Unreachable) != 0)
            {
                // If the end of the finally block is unreachable, the end of the entire try statement is unreachable.
                currentFlow = unreachableFlow;
            }
            else
            {
                // If we have an IIFE return target and return statements in the try or catch blocks, add a control
                // flow that goes back through the finally block and back through only the return statements.
                if (currentReturnTarget is not null && returnLabel.Antecedents is not null)
                    AddAntecedent(currentReturnTarget, CreateReduceLabel(finallyLabel, returnLabel.Antecedents, currentFlow));
                // If we have an outer exception target (i.e. a containing try-finally or try-catch-finally), add a
                // control flow that goes back through the finally block and back through each possible exception source.
                if (currentExceptionTarget is not null && exceptionLabel.Antecedents is not null)
                    AddAntecedent(currentExceptionTarget, CreateReduceLabel(finallyLabel, exceptionLabel.Antecedents, currentFlow));
                // If the end of the finally block is reachable, but the end of the try and catch blocks are not,
                // convert the current flow to unreachable. For example, 'try { return 1; } finally { ... }' should
                // result in an unreachable current control flow.
                currentFlow = normalExitLabel.Antecedents is not null
                    ? CreateReduceLabel(finallyLabel, normalExitLabel.Antecedents, currentFlow)
                    : unreachableFlow;
            }
        }
        else
        {
            currentFlow = FinishFlowLabel(normalExitLabel);
        }
    }

    private void BindSwitchStatement(Node node)
    {
        var caseBlock = node.BodySlot!;
        var postSwitchLabel = CreateBranchLabel();
        Bind(node.Expression());
        var saveBreakTarget = currentBreakTarget;
        var savePreSwitchCaseFlow = preSwitchCaseFlow;
        currentBreakTarget = postSwitchLabel;
        preSwitchCaseFlow = currentFlow;
        Bind(caseBlock);
        AddAntecedent(postSwitchLabel, currentFlow!);
        var hasDefault = (caseBlock.ClausesList ?? []).Any(static c => c.Kind == Kind.DefaultClause);
        if (!hasDefault)
            AddAntecedent(postSwitchLabel, CreateFlowSwitchClause(preSwitchCaseFlow!, node, 0, 0));
        currentBreakTarget = saveBreakTarget;
        preSwitchCaseFlow = savePreSwitchCaseFlow;
        currentFlow = FinishFlowLabel(postSwitchLabel);
    }

    private void BindCaseBlock(Node node)
    {
        var switchStatement = node.Parent!;
        var clauses = node.ClausesList ?? [];
        var isNarrowingSwitch = switchStatement.Expression()!.Kind == Kind.TrueKeyword || IsNarrowingExpression(switchStatement.Expression()!);
        FlowNode fallthroughFlow = unreachableFlow;
        for (var i = 0; i < clauses.Count; i++)
        {
            var clauseStart = i;
            while (clauses[i].Statements().Count == 0 && i + 1 < clauses.Count)
            {
                if (fallthroughFlow == unreachableFlow)
                    currentFlow = preSwitchCaseFlow;
                Bind(clauses[i]);
                i++;
            }
            var preCaseLabel = CreateBranchLabel();
            var preCaseFlow = preSwitchCaseFlow!;
            if (isNarrowingSwitch)
                preCaseFlow = CreateFlowSwitchClause(preSwitchCaseFlow!, switchStatement, clauseStart, i + 1);
            AddAntecedent(preCaseLabel, preCaseFlow);
            AddAntecedent(preCaseLabel, fallthroughFlow);
            currentFlow = FinishFlowLabel(preCaseLabel);
            var clause = clauses[i];
            Bind(clause);
            fallthroughFlow = currentFlow!;
            if ((currentFlow!.Flags & FlowFlags.Unreachable) == 0 && i != clauses.Count - 1)
                clause.CaseOrDefaultClauseData()!.FallthroughFlowNode = currentFlow;
        }
    }

    private void BindCaseOrDefaultClause(Node node)
    {
        if (node.Kind == Kind.CaseClause)
        {
            var saveCurrentFlow = currentFlow;
            currentFlow = preSwitchCaseFlow;
            Bind(node.Expression());
            currentFlow = saveCurrentFlow;
        }
        BindEach(node.Statements());
    }

    private void BindExpressionStatement(Node node)
    {
        Bind(node.Expression());
        MaybeBindExpressionFlowIfCall(node.Expression()!);
    }

    private void MaybeBindExpressionFlowIfCall(Node node)
    {
        // A top level or comma expression call expression with a dotted function name and at least one argument
        // is potentially an assertion and is therefore included in the control flow.
        if (IsCallExpression(node))
        {
            if (node.Expression()!.Kind != Kind.SuperKeyword && IsDottedName(node.Expression()!))
                currentFlow = CreateFlowCall(currentFlow!, node);
        }
    }

    private void BindLabeledStatement(Node node)
    {
        var label = node.LabelSlot!;
        var postStatementLabel = CreateBranchLabel();
        activeLabelList = new ActiveLabel
        {
            next = activeLabelList,
            name = label.Text,
            breakTarget = postStatementLabel,
            continueTarget = null,
            referenced = false,
        };
        Bind(label);
        Bind(node.StatementSlot);
        if (!activeLabelList.referenced)
        {
            // Mark the label as unused; the checker will decide whether to report it
            label.Flags |= NodeFlags.Unreachable;
        }
        activeLabelList = activeLabelList.next;
        AddAntecedent(postStatementLabel, currentFlow!);
        currentFlow = FinishFlowLabel(postStatementLabel);
    }

    private void BindUnaryExpressionFlow(Node node)
    {
        if (node.OperatorKind == Kind.ExclamationToken)
        {
            DoWithConditionalBranches(n => BindEachChild(n!), node, currentFalseTarget, currentTrueTarget);
            return;
        }
        BindEachChild(node);
        if (node.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken)
            BindAssignmentTargetFlow(node.Expression()!);   // Operand
    }

    private void BindDestructuringAssignmentFlow(Node node)
    {
        // expr.Type (a JSDoc type on the binary expression) is never present.
        if (inAssignmentPattern)
        {
            inAssignmentPattern = false;
            Bind(node.OperatorTokenSlot);
            BindInitializer(node.RightSlot!, assignmentTarget: true);
            inAssignmentPattern = true;
            Bind(node.LeftSlot);
        }
        else
        {
            inAssignmentPattern = true;
            Bind(node.LeftSlot);
            inAssignmentPattern = false;
            Bind(node.OperatorTokenSlot);
            Bind(node.RightSlot);
        }
        BindAssignmentTargetFlow(node.LeftSlot!);
    }

    private void BindBinaryExpressionFlow(Node node)
    {
        var operatorKind = node.OperatorTokenSlot!.Kind;
        if (IsLogicalOrCoalescingBinaryOperator(operatorKind) || IsLogicalOrCoalescingAssignmentOperator(operatorKind))
            BindShortCircuitExpression(node, optionalChain: false);
        else
            BindBinaryOperands(node, unreachable: false);
    }

    private void BindShortCircuitExpression(Node node, bool optionalChain)
    {
        if (!IsTopLevelLogicalExpression(node))
        {
            BindBranches(currentTrueTarget!, currentFalseTarget!);
            return;
        }
        var region = new ExpressionRegion(currentFlow, ref flowEffects, optionalChain);
        BindBranches(region.Join, region.Join);
        currentFlow = region.Finish(ref flowEffects, unreachableFlow);

        void BindBranches(FlowLabel trueTarget, FlowLabel falseTarget)
        {
            if (optionalChain)
                BindOptionalChain(node, trueTarget, falseTarget);
            else
                BindLogicalLikeExpression(node, trueTarget, falseTarget);
        }
    }

    // The parser and adapter allow long left-associated binary chains. Visit
    // declarations on the way down, then follow Parent back to each operator
    // and right operand, preserving the normal evaluation and assignment order.
    private void BindBinaryOperands(Node root, bool unreachable)
    {
        var node = root;
        while (node.LeftSlot is { Kind: Kind.BinaryExpression } left &&
            (unreachable || !IsLogicalOrCoalescingBinaryExpression(left) &&
                !IsLogicalOrCoalescingAssignmentExpression(left) && !IsDestructuringAssignment(left)))
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            BindDeclaration(left);
            node = left;
        }
        Bind(node.LeftSlot);
        while (true)
        {
            var operatorKind = node.OperatorTokenSlot!.Kind;
            if (!unreachable && operatorKind == Kind.CommaToken)
                MaybeBindExpressionFlowIfCall(node.LeftSlot!);
            Bind(node.OperatorTokenSlot);
            if (!unreachable && operatorKind == Kind.EqualsToken && IsAssignmentTarget(node))
                BindInitializer(node.RightSlot!, assignmentTarget: true);
            else
                Bind(node.RightSlot);
            if (!unreachable && operatorKind == Kind.CommaToken)
                MaybeBindExpressionFlowIfCall(node.RightSlot!);
            if (!unreachable && IsAssignmentOperator(operatorKind) && !IsAssignmentTarget(node))
            {
                BindAssignmentTargetFlow(node.LeftSlot!);
                if (operatorKind == Kind.EqualsToken && node.LeftSlot!.Kind == Kind.ElementAccessExpression)
                {
                    var elementAccess = node.LeftSlot;
                    if (IsNarrowableOperand(elementAccess.Expression()!))
                        currentFlow = CreateFlowMutation(FlowFlags.ArrayMutation, currentFlow!, node);
                }
            }
            if (node == root)
                return;
            node = node.Parent!;
        }
    }

    // The recursive Go binder keeps each short-circuit branch on its stack.
    // Only logical left operands need an explicit stack here. BindCondition
    // already adds no extra antecedents for these operands.
    private readonly record struct LogicalBranch(FlowLabel True, FlowLabel False, FlowLabel BeforeRight,
        FlowLabel? SavedTrue, FlowLabel? SavedFalse, FlowLabel? SavedNullish, FlowLabel? SavedFalsy);

    private void BindLogicalLikeExpression(Node node, FlowLabel trueTarget, FlowLabel falseTarget)
    {
        Stack<LogicalBranch>? pending = null;
        LogicalBranch branch;
        while (true)
        {
            var operatorKind = node.OperatorTokenSlot!.Kind;
            var preRightLabel = CreateBranchLabel();
            branch = new LogicalBranch(trueTarget, falseTarget, preRightLabel,
                currentTrueTarget, currentFalseTarget, currentNullishTarget, currentFalsyTarget);
            // Record the additional edge from #65409 separately. The pinned
            // graph's antecedents are exactly those before that change.
            if (operatorKind is Kind.QuestionQuestionToken or Kind.QuestionQuestionEqualsToken)
                BeginNullishCoalescingLeft(node, trueTarget, falseTarget, preRightLabel);
            if (operatorKind is Kind.AmpersandAmpersandToken or Kind.AmpersandAmpersandEqualsToken)
                trueTarget = preRightLabel;
            else
                falseTarget = preRightLabel;
            var left = node.LeftSlot!;
            if (!IsLogicalOrCoalescingBinaryOperator(operatorKind) || !IsLogicalOrCoalescingBinaryExpression(left))
            {
                BindCondition(left, trueTarget, falseTarget);
                break;
            }
            Caldril.Core.CompilationBudget.Checkpoint();
            (pending ??= new()).Push(branch);
            currentTrueTarget = trueTarget;
            currentFalseTarget = falseTarget;
            BindDeclaration(left);
            node = left;
        }

        while (true)
        {
            currentTrueTarget = branch.SavedTrue;
            currentFalseTarget = branch.SavedFalse;
            if (currentNullishTarget == branch.BeforeRight)
            {
                var falsyTarget = currentFalsyTarget!;
                currentNullishTarget = branch.SavedNullish;
                currentFalsyTarget = branch.SavedFalsy;
                FinishNullishCoalescingLeft(node.LeftSlot!, branch.True, falsyTarget, branch.BeforeRight);
            }
            BindLogicalRight(node, branch.True, branch.False, branch.BeforeRight);
            if (pending is null || !pending.TryPop(out branch))
                return;
            node = node.Parent!;
        }
    }

    private void BindLogicalRight(Node node, FlowLabel trueTarget, FlowLabel falseTarget, FlowLabel preRightLabel)
    {
        var operatorKind = node.OperatorTokenSlot!.Kind;
        currentFlow = FinishFlowLabel(preRightLabel);
        Bind(node.OperatorTokenSlot);
        if (IsLogicalOrCoalescingAssignmentOperator(operatorKind))
        {
            DoWithConditionalBranches(Bind, node.RightSlot, trueTarget, falseTarget);
            BindAssignmentTargetFlow(node.LeftSlot!);
            AddConditionEdges(node, trueTarget, falseTarget);
        }
        else
        {
            BindCondition(node.RightSlot, trueTarget, falseTarget);
        }
    }

    // A left operand of ?? or ??= that is falsy but not nullish makes the whole expression falsy without
    // evaluating the right operand, so we add a path from such a left operand to the false target.
    private void BeginNullishCoalescingLeft(Node node, FlowLabel trueTarget, FlowLabel falseTarget, FlowLabel preRightLabel)
    {
        var falsyTarget = falseTarget;
        var parent = WalkUpParenthesizedExpressions(node.Parent);
        if (IsOptionalChainRoot(parent) && SkipParentheses(parent!.Expression()!) == node)
        {
            // In (a ?? b)?.c, a falsy, non-nullish a continues the chain
            falsyTarget = trueTarget;
        }
        else if (falseTarget == currentNullishTarget)
        {
            // In (a ?? b) ?? c, a falsy, non-nullish a makes the left operand of the outer ?? falsy and non-nullish
            falsyTarget = currentFalsyTarget!;
        }
        currentNullishTarget = preRightLabel;
        currentFalsyTarget = falsyTarget;
    }

    private void FinishNullishCoalescingLeft(Node left, FlowLabel trueTarget, FlowLabel falsyTarget, FlowLabel preRightLabel)
    {
        if (IsLogicalAssignmentExpression(left) || IsLogicalExpression(left))
        {
            // Conservatively assume that any falsy outcome of a logical left operand may be non-nullish
            AddSkippedOperand(falsyTarget, FinishFlowLabel(preRightLabel), left);
        }
        else if (falsyTarget != trueTarget)
        {
            // When the targets are the same, the true condition of a non-nullish left operand already applies
            AddSkippedOperand(falsyTarget, CreateFlowCondition(FlowFlags.FalseCondition | FlowFlags.NonNullish, currentFlow!, left), left);
        }
    }

    private void BindDeleteExpressionFlow(Node node)
    {
        BindEachChild(node);
        if (node.Expression()!.Kind == Kind.PropertyAccessExpression)
            BindAssignmentTargetFlow(node.Expression()!);
    }

    private void BindConditionalExpressionFlow(Node node)
    {
        var trueLabel = CreateBranchLabel();
        var falseLabel = CreateBranchLabel();
        var region = new ExpressionRegion(currentFlow, ref flowEffects, optionalChain: false);
        BindCondition(node.ConditionSlot, trueLabel, falseLabel);
        currentFlow = FinishFlowLabel(trueLabel);
        Bind(node.QuestionTokenSlot);
        Bind(node.WhenTrueSlot);
        AddAntecedent(region.Join, currentFlow!);
        currentFlow = FinishFlowLabel(falseLabel);
        Bind(node.ColonTokenSlot);
        Bind(node.WhenFalseSlot);
        AddAntecedent(region.Join, currentFlow!);
        currentFlow = region.Finish(ref flowEffects, unreachableFlow);
    }

    private void BindVariableDeclarationFlow(Node node)
    {
        BindEachChild(node);
        if (node.Initializer() is not null || IsForInOrOfStatement(node.Parent!.Parent))
            BindInitializedVariableFlow(node);
    }

    private void BindInitializedVariableFlow(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Node? name = node.Kind is Kind.VariableDeclaration or Kind.BindingElement ? node.Name() : null;
        if (name is not null && IsBindingPattern(name))
        {
            foreach (var child in name.ElementsList ?? [])
                BindInitializedVariableFlow(child);
        }
        else
        {
            currentFlow = CreateFlowMutation(FlowFlags.Assignment, currentFlow!, node);
        }
    }

    private void BindAccessExpressionFlow(Node node)
    {
        if (IsOptionalChain(node))
            BindShortCircuitExpression(node, optionalChain: true);
        else
            BindEachChild(node);
    }

    private void BindOptionalChain(Node node, FlowLabel trueTarget, FlowLabel falseTarget)
    {
        // For an optional chain, we emulate the behavior of a logical expression:
        //
        // a?.b         -> a && a.b
        // a?.b.c       -> a && a.b.c
        // a?.b?.c      -> a && a.b && a.b.c
        // a?.[x = 1]   -> a && a[x = 1]
        //
        // To do this we descend through the chain until we reach the root of a chain (the expression with a `?.`)
        // and build it's CFA graph as if it were the first condition (`a && ...`). Then we bind the rest
        // of the node as part of the "true" branch, and continue to do so as we ascend back up to the outermost
        // chain node. We then treat the entire node as the right side of the expression.
        FlowLabel? preChainLabel = null;
        if (IsOptionalChainRoot(node))
            preChainLabel = CreateBranchLabel();
        BindOptionalExpression(node.Expression()!, preChainLabel ?? trueTarget, falseTarget);
        if (preChainLabel is not null)
            currentFlow = FinishFlowLabel(preChainLabel);
        DoWithConditionalBranches(n => BindOptionalChainRest(n!), node, trueTarget, falseTarget);
        if (IsOutermostOptionalChain(node))
            AddConditionEdges(node, trueTarget, falseTarget);
    }

    private void BindOptionalExpression(Node node, FlowLabel trueTarget, FlowLabel falseTarget)
    {
        DoWithConditionalBranches(Bind, node, trueTarget, falseTarget);
        if (!IsOptionalChain(node) || IsOutermostOptionalChain(node))
            AddConditionEdges(node, trueTarget, falseTarget);
    }

    private bool BindOptionalChainRest(Node node)
    {
        switch (node.Kind)
        {
            case Kind.PropertyAccessExpression:
                Bind(node.QuestionDotToken());
                Bind(node.Name());
                break;
            case Kind.ElementAccessExpression:
                Bind(node.QuestionDotToken());
                Bind(node.ArgumentExpression());
                break;
            case Kind.CallExpression:
                Bind(node.QuestionDotToken());
                BindNodeList(node.TypeArgumentsList);
                BindEach(node.ArgumentsList ?? []);
                break;
        }
        return false;
    }

    private void BindCallExpressionFlow(Node node)
    {
        if (IsOptionalChain(node))
        {
            BindShortCircuitExpression(node, optionalChain: true);
        }
        else
        {
            // If the target of the call expression is a function expression or arrow function we have
            // an immediately invoked function expression (IIFE). Initialize the flowNode property to
            // the current control flow (which includes evaluation of the IIFE arguments).
            var expr = SkipParentheses(node.Expression()!);
            if (expr.Kind is Kind.FunctionExpression or Kind.ArrowFunction)
            {
                BindNodeList(node.TypeArgumentsList);
                BindEach(node.ArgumentsList ?? []);
                Bind(node.Expression());
            }
            else
            {
                BindEachChild(node);
                if (node.Expression()!.Kind == Kind.SuperKeyword)
                    currentFlow = CreateFlowCall(currentFlow!, node);
            }
        }
        if (IsPropertyAccessExpression(node.Expression()))
        {
            var access = node.Expression()!;
            if (IsIdentifier(access.Name()) && IsNarrowableOperand(access.Expression()!) && IsPushOrUnshiftIdentifier(access.Name()!))
                currentFlow = CreateFlowMutation(FlowFlags.ArrayMutation, currentFlow!, node);
        }
    }

    private void BindBindingElementFlow(Node node)
    {
        // When evaluating a binding pattern, the initializer is evaluated before the binding pattern, per:
        // - https://tc39.es/ecma262/#sec-destructuring-binding-patterns-runtime-semantics-iteratorbindinginitialization
        //   - `BindingElement: BindingPattern Initializer?`
        // - https://tc39.es/ecma262/#sec-runtime-semantics-keyedbindinginitialization
        //   - `BindingElement: BindingPattern Initializer?`
        Bind(node.DotDotDotTokenSlot);
        Bind(node.PropertyNameSlot);
        BindInitializer(node.Initializer());
        Bind(node.Name());
    }

    private void BindParameterFlow(Node node)
    {
        BindModifiers(node.Modifiers());
        Bind(node.DotDotDotTokenSlot);
        Bind(node.QuestionTokenSlot);
        Bind(node.Type());
        BindInitializer(node.Initializer());
        Bind(node.Name());
    }

    // A declaration or parameter default can be skipped in the pinned graph
    // (GH#49759). A destructuring assignment default only has this extra edge
    // in the skipped-operand view. Preserve the order of ordinary antecedents.
    private void BindInitializer(Node? node, bool assignmentTarget = false)
    {
        if (node is null)
            return;
        var entry = currentFlow!;
        Bind(node);
        if (entry == unreachableFlow || entry == currentFlow)
            return;
        var exit = CreateBranchLabel();
        if (!assignmentTarget)
            AddAntecedent(exit, entry);
        AddAntecedent(exit, currentFlow!);
        if (assignmentTarget)
            AddSkippedOperand(exit, entry, node);
        currentFlow = FinishFlowLabel(exit);
    }

    private static void SetFlowNode(Node node, FlowNode? flowNode)
    {
        if (node.FlowNodeData() is { } data)
            data.FlowNode = flowNode;
    }

    private static void SetReturnFlowNode(Node node, FlowNode? returnFlowNode)
    {
        switch (node.Kind)
        {
            case Kind.Constructor:
            case Kind.FunctionDeclaration:
            case Kind.FunctionExpression:
            case Kind.ClassStaticBlockDeclaration:
                node.ReturnFlowNode = returnFlowNode;
                break;
        }
    }

    private static bool IsGeneratorFunctionExpression(Node node) => IsFunctionExpression(node) && node.AsteriskTokenSlot is not null;

    internal static bool IsNarrowingExpression(Node expr)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return expr.Kind switch
        {
            Kind.Identifier or Kind.ThisKeyword => true,
            Kind.PropertyAccessExpression or Kind.ElementAccessExpression => ContainsNarrowableReference(expr),
            Kind.CallExpression => HasNarrowableArgument(expr),
            Kind.ParenthesizedExpression or Kind.NonNullExpression or Kind.TypeOfExpression => IsNarrowingExpression(expr.Expression()!),
            Kind.BinaryExpression => IsNarrowingBinaryExpression(expr),
            Kind.PrefixUnaryExpression => expr.OperatorKind == Kind.ExclamationToken && IsNarrowingExpression(expr.Expression()!),
            _ => false,
        };
    }

    internal static bool ContainsNarrowableReference(Node expr)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsNarrowableReference(expr))
            return true;
        if ((expr.Flags & NodeFlags.OptionalChain) != 0)
        {
            switch (expr.Kind)
            {
                case Kind.PropertyAccessExpression:
                case Kind.ElementAccessExpression:
                case Kind.CallExpression:
                case Kind.NonNullExpression:
                    return ContainsNarrowableReference(expr.Expression()!);
            }
        }
        return false;
    }

    internal static bool IsNarrowableReference(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.Identifier:
            case Kind.ThisKeyword:
            case Kind.SuperKeyword:
            case Kind.MetaProperty:
                return true;
            case Kind.PropertyAccessExpression:
            case Kind.ParenthesizedExpression:
            case Kind.NonNullExpression:
                return IsNarrowableReference(node.Expression()!);
            case Kind.ElementAccessExpression:
            {
                var argumentExpression = node.ArgumentExpression()!;
                return IsStringOrNumericLiteralLike(argumentExpression) ||
                    IsEntityNameExpression(argumentExpression) && IsNarrowableReference(node.Expression()!);
            }
            case Kind.BinaryExpression:
                return node.OperatorTokenSlot!.Kind == Kind.CommaToken && IsNarrowableReference(node.RightSlot!) ||
                    IsAssignmentOperator(node.OperatorTokenSlot.Kind) && IsLeftHandSideExpression(node.LeftSlot!);
        }
        return false;
    }

    private static bool HasNarrowableArgument(Node expr)
    {
        foreach (var argument in expr.ArgumentsList ?? [])
        {
            if (ContainsNarrowableReference(argument))
                return true;
        }
        if (IsPropertyAccessExpression(expr.Expression()))
        {
            if (ContainsNarrowableReference(expr.Expression()!.Expression()!))
                return true;
        }
        return false;
    }

    private static bool IsNarrowingBinaryExpression(Node expr)
    {
        while (expr.OperatorTokenSlot!.Kind is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken or
            Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken)
        {
            var left = SkipParentheses(expr.LeftSlot!);
            var right = SkipParentheses(expr.RightSlot!);
            if (IsNarrowableOperand(left) || IsNarrowableOperand(right) ||
                IsNarrowingTypeOfOperands(right, left) || IsNarrowingTypeOfOperands(left, right))
                return true;
            if (!IsBooleanLiteral(right))
                return IsBooleanLiteral(left) && IsNarrowingExpression(right);
            if (left.Kind != Kind.BinaryExpression)
                return IsNarrowingExpression(left);
            // x === true === true ... narrows through the entire left chain.
            Caldril.Core.CompilationBudget.Checkpoint();
            expr = left;
        }
        return expr.OperatorTokenSlot.Kind switch
        {
            Kind.EqualsToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken or Kind.QuestionQuestionEqualsToken =>
                ContainsNarrowableReference(expr.LeftSlot!),
            Kind.InstanceOfKeyword => IsNarrowableOperand(expr.LeftSlot!),
            Kind.InKeyword or Kind.CommaToken => IsNarrowingExpression(expr.RightSlot!),
            _ => false,
        };
    }

    internal static bool IsNarrowableOperand(Node expr)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (expr.Kind)
        {
            case Kind.ParenthesizedExpression:
                return IsNarrowableOperand(expr.Expression()!);
            case Kind.BinaryExpression:
                switch (expr.OperatorTokenSlot!.Kind)
                {
                    case Kind.EqualsToken:
                        return IsNarrowableOperand(expr.LeftSlot!);
                    case Kind.CommaToken:
                        return IsNarrowableOperand(expr.RightSlot!);
                }
                break;
        }
        return ContainsNarrowableReference(expr);
    }

    private static bool IsNarrowingTypeOfOperands(Node expr1, Node expr2) =>
        IsTypeOfExpression(expr1) && IsNarrowableOperand(expr1.Expression()!) && IsStringLiteralLike(expr2);

    private static bool IsStatementCondition(Node node)
    {
        var parent = node.Parent!;
        return parent.Kind switch
        {
            Kind.IfStatement or Kind.WhileStatement or Kind.DoStatement => parent.Expression() == node,
            Kind.ForStatement => parent.ConditionSlot == node,
            Kind.ConditionalExpression => parent.ConditionSlot == node,
            _ => false,
        };
    }

    private static bool IsTopLevelLogicalExpression(Node node)
    {
        while (IsParenthesizedExpression(node.Parent) || IsPrefixUnaryExpression(node.Parent) && node.Parent!.OperatorKind == Kind.ExclamationToken)
            node = node.Parent!;
        return !IsStatementCondition(node) && !IsLogicalExpression(node.Parent!) && !(IsOptionalChain(node.Parent!) && node.Parent!.Expression() == node);
    }
}
