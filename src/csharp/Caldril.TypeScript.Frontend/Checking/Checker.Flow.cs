// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/flow.go: FlowType,
// newFlowType, SharedFlow, FlowState, getFlowState, putFlowState, getFlowNodeOfNode,
// getFlowTypeOfReference, getFlowTypeOfReferenceEx, getTypeAtFlowNode, getBranchLabelAntecedents,
// getTypeAtFlowAssignment, getInitialOrAssignedType, isEmptyArrayAssignment, getTypeAtFlowCall,
// narrowTypeByTypePredicate, narrowTypeByAssertion, getTypeAtFlowCondition, narrowType,
// narrowTypeByOptionality, narrowTypeByTruthiness, narrowTypeByCallExpression,
// narrowTypeByBinaryExpression, narrowTypeByEquality, narrowTypeByTypeof,
// narrowTypeByLiteralExpression, narrowTypeByTypeName, narrowTypeByTypeFacts,
// narrowTypeByDiscriminantProperty, narrowTypeByDiscriminant, isMatchingConstructorReference,
// narrowTypeByConstructor, isConstructedBy, narrowTypeByBooleanComparison, narrowTypeByInstanceof,
// getNarrowedType, getNarrowedTypeWorker, getInstanceType,
// narrowTypeByPrivateIdentifierInInExpression, narrowTypeByInKeyword, isTypePresencePossible,
// narrowTypeByOptionalChainContainment, getTypeAtSwitchClause, narrowTypeBySwitchOnDiscriminant,
// narrowTypeBySwitchOnTypeOf, narrowTypeBySwitchOnTrue, narrowTypeBySwitchOptionalChainContainment,
// narrowTypeBySwitchOnDiscriminantProperty, getTypeAtFlowBranchLabel, getUnionOrEvolvingArrayType,
// getTypeAtFlowLoopLabel, getTypeAtFlowArrayMutation, getDiscriminantPropertyAccess,
// getCandidateDiscriminantPropertyAccess, getCandidateVariableDeclarationInitializer,
// getEvolvingArrayType, getElementTypeOfEvolvingArrayType, isEvolvingArrayTypeList,
// isEvolvingArrayOperationTarget, addEvolvingArrayElementType, finalizeEvolvingArrayType,
// getFinalArrayType, createFinalArrayType, reportFlowControlError, isMatchingReference,
// getFlowReferenceKey, writeFlowCacheKey, getAccessedPropertyName, tryGetElementAccessExpressionName,
// tryGetNameFromEntityNameExpression, getDestructuringPropertyName, getLiteralPropertyNameText,
// isConstantReference, containsMatchingReference, optionalChainContainsReference,
// getReferenceCandidate, getReferenceRoot, hasMatchingArgument, isOrContainsMatchingReference,
// replacePrimitivesWithLiterals, isCoercibleUnderDoubleEquals, isExhaustiveSwitchStatement,
// computeExhaustiveSwitchStatement, eachTypeContainedIn, getSwitchClauseTypeOfWitnesses,
// getNotEqualFactsFromTypeofSwitch, getSwitchClauseTypes, getTypeOfSwitchClause,
// getEffectsSignature, getSymbolHasInstanceMethodOfObjectType, getTypeOfDottedName,
// getExplicitTypeOfSymbol, isDeclarationWithExplicitTypeAnnotation,
// isExpandoPropertyFunctionWithReturnTypeAnnotation, hasTypePredicateOrNeverReturnType,
// getExplicitThisType, getInitialType, getInitialTypeOfVariableDeclaration,
// getInitialTypeOfBindingElement, getAssignedType, getAssignedTypeOfBinaryExpression,
// getAssignedTypeOfArrayLiteralElement, getTypeOfDestructuredArrayElement,
// includeUndefinedInIndexSignature, getAssignedTypeOfSpreadExpression,
// getTypeOfDestructuredSpreadExpression, getAssignedTypeOfPropertyAssignment,
// getTypeOfDestructuredProperty, getAssignedTypeOfShorthandPropertyAssignment,
// isDestructuringAssignmentTarget, getTypeWithDefault, getAssignmentReducedType,
// getAssignmentReducedTypeWorker, typeMaybeAssignableTo, getTypePredicateArgument,
// getFlowTypeInConstructor, getFlowTypeInStaticBlocks, isReachableFlowNode,
// isReachableFlowNodeWorker, isFalseExpression, isPostSuperFlowNode, isPostSuperFlowNodeWorker,
// isSymbolAssignedDefinitely, isSymbolAssigned, isPastLastAssignment, ensureAssignmentsMarked,
// hasParentWithAssignmentsMarked, markNodeAssignmentsWorker, extendAssignmentPosition;
// tsc/internal/checker/types.go: ExhaustiveState, SwitchStatementLinks, FlowLoopKey, FlowLoopInfo.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The flow cache key is a string built in upstream's order rather
// than an xxh3 hash; the free list of flow states is kept. getTypeOfInitializer and the typeof
// facts table were translated in wave 1 (Checker.Seams.cs) and are used from there, as is
// getPropertyNameForKnownSymbolName, which there returns null where upstream returns an
// unmatchable internal name. Not translated: the JavaScript paths (expando assignments in
// getTypeAtFlowAssignment are reached only through JS binding, which the binder does not do),
// the tracer, and the related information getExplicitTypeOfSymbol attaches to a diagnostic
// (diagnostics here carry no related information). reportFlowControlError reports on the
// function or module block rather than on the span of its first token.
// Also ported: upstream 982f62e "Add flow path for a falsy, non-nullish left operand of `??` and
// `??=`" (#65409) — getTypeAtFlowCondition.

using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal readonly record struct FlowType(Type? Type, bool Incomplete)
{
    public bool IsNil() => Type is null;
}

internal sealed class FlowState
{
    public Node? Reference;
    public Type? DeclaredType;
    public Type? InitialType;
    public Node? FlowContainer;
    public string? RefKey;
    public int Depth;
    // Set to type a read by what may be held (Profile/Checker.HeldReads.cs).
    public Checker? Language;
    public bool IgnoresGuards;
    // Set to keep the type of every assignment, where a join would drop one for a type that takes it.
    public bool KeepsAll;
    public Node? Copy;
    // The upstream list is searched from the start of this invocation.
    // Use the same lifetime and first result, indexed by flow-node identity
    // so querying every reference in a long branch chain stays tractable.
    public Dictionary<FlowNode, FlowType>? SharedFlows;
    public List<FlowReduceLabelData> ReduceLabels = [];
    public FlowState? Next;
}

internal readonly record struct FlowLoopKey(FlowNode FlowNode, string RefKey);

internal readonly record struct FlowLoopInfo(FlowLoopKey Key, List<Type> Types);

internal enum ExhaustiveState : byte
{
    Unknown, // Exhaustive state not computed
    Computing, // Exhaustive state computation in progress
    False, // Switch statement is not exhaustive
    True, // Switch statement is exhaustive
}

internal sealed class SwitchStatementLinks
{
    public ExhaustiveState ExhaustiveState; // Switch statement exhaustiveness
    public bool SwitchTypesComputed;
    public bool WitnessesComputed;
    public List<Type>? SwitchTypes;
    public List<string>? Witnesses;
}

internal sealed partial class Checker
{
    private const string NonDottedNameCacheKey = "?";

    private FlowState? freeFlowState;
    private readonly Dictionary<FlowLoopKey, Type> flowLoopCache = [];
    private List<FlowLoopInfo> flowLoopStack = [];
    private readonly List<Type> antecedentTypes = [];
    private bool flowAnalysisDisabled;
    private Node? flowCutoffBlock;
    private int flowInvocationCount;
    private FlowNode? lastFlowNode;
    private bool lastFlowNodeReachable;
    private readonly Dictionary<FlowNode, bool> flowNodeReachable = [];
    private readonly Dictionary<FlowNode, bool> flowNodePostSuper = [];
    private int inlineLevel;
    private readonly Dictionary<(Type, Type, bool, bool), Type> narrowedTypes = [];
    private readonly Dictionary<(int, int), Type> assignmentReducedTypes = [];
    private readonly Dictionary<Node, SwitchStatementLinks> switchStatementLinks = [];

    private SwitchStatementLinks SwitchStatementLinksOf(Node node) => GetLinks(switchStatementLinks, node);

    private FlowType NewFlowType(Type t, bool incomplete)
    {
        if (incomplete && (t.Flags & TypeFlags.Never) != 0)
            t = silentNeverType;
        return new FlowType(t, incomplete);
    }

    private FlowState GetFlowState()
    {
        var f = freeFlowState ?? new FlowState();
        freeFlowState = f.Next;
        return f;
    }

    private void PutFlowState(FlowState f)
    {
        f.Reference = null;
        f.DeclaredType = null;
        f.InitialType = null;
        f.FlowContainer = null;
        f.RefKey = null;
        f.Language = null;
        f.IgnoresGuards = false;
        f.KeepsAll = false;
        f.Copy = null;
        f.Depth = 0;
        f.SharedFlows?.Clear();
        f.ReduceLabels.Clear();
        f.Next = freeFlowState;
        freeFlowState = f;
    }

    internal static FlowNode? GetFlowNodeOfNode(Node node) => node.FlowNodeData()?.FlowNode;

    // A captured name can carry facts from the enclosing function. Properties
    // and elements stop here, and only an arrow carries its enclosing this.
    // Both flow views use this boundary, but each follows its own entry edge.
    private static bool ContinuesInEnclosingFlow(Node container, Node? limit, Node reference) =>
        container != limit && !IsPropertyAccessExpression(reference) && !IsElementAccessExpression(reference) &&
        (reference.Kind != Kind.ThisKeyword || IsArrowFunction(container));

    internal Type GetFlowTypeOfReference(Node reference, Type declaredType) =>
        GetFlowTypeOfReferenceEx(reference, declaredType, declaredType, null, null);

    internal Type GetFlowTypeOfReferenceEx(Node reference, Type declaredType, Type? initialType, Node? flowContainer, FlowNode? flowNode = null)
    {
        if (flowAnalysisDisabled)
            return ErrorType;
        var flowNodeGiven = flowNode;
        if (flowNode is null)
        {
            flowNode = GetFlowNodeOfNode(reference);
            if (flowNode is null)
                return declaredType;
        }
        var f = GetFlowState();
        f.Reference = reference;
        f.DeclaredType = declaredType;
        f.InitialType = initialType ?? declaredType;
        f.FlowContainer = flowContainer;
        flowInvocationCount++;
        // The CLR can run out of stack before the checker's 2,000-node
        // limit, including inside a reference comparison. Report the same
        // flow diagnostic after unwinding, when there is room to build it.
        int loops = flowLoopStack.Count, antecedents = antecedentTypes.Count;
        var savedCache = flowTypeCache;
        Type evolvedType;
        try
        {
            evolvedType = GetTypeAtFlowNode(f, flowNode).Type!;
        }
        catch (InsufficientExecutionStackException) when (f.Depth > 1)
        {
            flowLoopStack.RemoveRange(loops, flowLoopStack.Count - loops);
            antecedentTypes.RemoveRange(antecedents, antecedentTypes.Count - antecedents);
            flowTypeCache = savedCache;
            flowAnalysisDisabled = true;
            ReportFlowControlError(reference);
            return ErrorType;
        }
        finally
        {
            PutFlowState(f);
        }
        // When the reference is 'x' in an 'x.length', 'x.push(value)', 'x.unshift(value)' or x[n] = value' operation,
        // we give type 'any[]' to 'x' instead of using the type determined by control flow analysis such that operations
        // on empty arrays are possible without implicit any errors and new element types can be inferred without
        // type mismatch errors.
        Type resultType;
        if ((evolvedType.ObjectFlags & ObjectFlags.EvolvingArray) != 0 && IsEvolvingArrayOperationTarget(reference))
            resultType = autoArrayType;
        else
            resultType = FinalizeEvolvingArrayType(evolvedType);
        if (flowNodeGiven is null && resultType != unreachableNeverType)
            resultType = HeldTypeOf(reference, declaredType, initialType ?? declaredType, flowContainer, resultType);   // Profile/Checker.HeldReads.cs
        if (resultType == unreachableNeverType || reference.Parent is not null && IsNonNullExpression(reference.Parent) && (resultType.Flags & TypeFlags.Never) == 0 &&
                (GetTypeWithFacts(resultType, TypeFacts.NEUndefinedOrNull).Flags & TypeFlags.Never) != 0)
            return declaredType;
        return resultType;
    }

    private FlowType GetTypeAtFlowNode(FlowState f, FlowNode flow)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (f.Depth == 2000)
        {
            // We have made 2000 recursive invocations. To avoid overflowing the call stack we report an error
            // and disable further control flow analysis in the containing function or module body.
            flowAnalysisDisabled = true;
            ReportFlowControlError(f.Reference!);
            return new FlowType(ErrorType, false);
        }
        f.Depth++;
        FlowNode? sharedFlow = null;
        while (true)
        {
            var flags = flow.Flags;
            if ((flags & FlowFlags.Shared) != 0)
            {
                // We cache results of flow type resolution for shared nodes that were previously visited in
                // the same getFlowTypeOfReference invocation. A node is considered shared when it is the
                // antecedent of more than one node.
                if (f.SharedFlows is not null && f.SharedFlows.TryGetValue(flow, out var known))
                {
                    f.Depth--;
                    return known;
                }
                sharedFlow = flow;
            }
            FlowType t;
            if (f.DeclaredType != autoType && IsStale(f, flow))
            {
                t = new FlowType(f.DeclaredType, false);
            }
            else if ((flags & FlowFlags.Assignment) != 0)
            {
                t = GetTypeAtFlowAssignment(f, flow);
                if (t.IsNil())
                {
                    flow = flow.Antecedent!;
                    continue;
                }
            }
            else if ((flags & FlowFlags.Call) != 0)
            {
                t = GetTypeAtFlowCall(f, flow);
                if (t.IsNil())
                {
                    flow = flow.Antecedent!;
                    continue;
                }
            }
            else if ((flags & FlowFlags.Condition) != 0)
            {
                t = GetTypeAtFlowCondition(f, flow);
            }
            else if ((flags & FlowFlags.SwitchClause) != 0)
            {
                t = GetTypeAtSwitchClause(f, flow);
            }
            else if ((flags & FlowFlags.BranchLabel) != 0)
            {
                var antecedents = GetBranchLabelAntecedents(flow, f.ReduceLabels);
                if (antecedents!.Next is null)
                {
                    flow = antecedents.Flow;
                    continue;
                }
                t = GetTypeAtFlowBranchLabel(f, flow, antecedents);
            }
            else if ((flags & FlowFlags.LoopLabel) != 0)
            {
                if (flow.Antecedents!.Next is null)
                {
                    flow = flow.Antecedents!.Flow;
                    continue;
                }
                t = GetTypeAtFlowLoopLabel(f, flow);
            }
            else if ((flags & FlowFlags.ArrayMutation) != 0)
            {
                t = GetTypeAtFlowArrayMutation(f, flow);
                if (t.IsNil())
                {
                    flow = flow.Antecedent!;
                    continue;
                }
            }
            else if ((flags & FlowFlags.ReduceLabel) != 0)
            {
                f.ReduceLabels.Add(flow.Node!.AsFlowReduceLabelData());
                t = GetTypeAtFlowNode(f, flow.Antecedent!);
                f.ReduceLabels.RemoveAt(f.ReduceLabels.Count - 1);
            }
            else if ((flags & FlowFlags.Start) != 0)
            {
                // Check if we should continue with the control flow of the containing function.
                var container = flow.Node;
                if (container is not null && ContinuesInEnclosingFlow(container, f.FlowContainer, f.Reference!))
                {
                    flow = GetFlowNodeOfNode(container)!;
                    continue;
                }
                // At the top of the flow we have the initial type.
                t = new FlowType(f.InitialType, false);
            }
            else
            {
                // Unreachable code errors are reported in the binding phase. Here we
                // simply return the non-auto declared type to reduce follow-on errors.
                t = new FlowType(ConvertAutoToAny(f.DeclaredType!), false);
            }
            if (sharedFlow is not null)
            {
                // Record visited node and the associated type in the cache.
                (f.SharedFlows ??= new(ReferenceEqualityComparer.Instance)).TryAdd(sharedFlow, t);
            }
            f.Depth--;
            return t;
        }
    }

    private static FlowList? GetBranchLabelAntecedents(FlowNode flow, List<FlowReduceLabelData> reduceLabels)
    {
        var i = reduceLabels.Count;
        while (i != 0)
        {
            i--;
            var data = reduceLabels[i];
            if (data.Target == flow)
                return data.Antecedents;
        }
        return flow.Antecedents;
    }

    private FlowType GetTypeAtFlowAssignment(FlowState f, FlowNode flow)
    {
        var node = flow.Node!;
        // Assignments only narrow the computed type if the declared type is a union type. Thus, we
        // only need to evaluate the assigned type if the declared type is a union type.
        if (IsMatchingReference(f.Reference!, node))
        {
            if (!IsReachableFlowNode(flow))
                return new FlowType(unreachableNeverType, false);
            if (GetAssignmentTargetKind(node) == AssignmentKind.Compound)
            {
                var flowType = GetTypeAtFlowNode(f, flow.Antecedent!);
                return NewFlowType(GetBaseTypeOfLiteralType(flowType.Type!), flowType.Incomplete);
            }
            if (f.DeclaredType == autoType || f.DeclaredType == autoArrayType)
            {
                if (IsEmptyArrayAssignment(node))
                    return new FlowType(GetEvolvingArrayType(NeverType), false);
                var assignedType = GetWidenedLiteralType(GetInitialOrAssignedType(f, flow));
                if (f.DeclaredType == autoType && !IsVariableDeclaration(node) && !IsBindingElement(node))
                    assignedType = StoredInEvolving(node, assignedType);   // Profile/Checker.EvolvingLets.cs
                if (IsTypeAssignableTo(assignedType, f.DeclaredType))
                    return new FlowType(assignedType, false);
                return new FlowType(anyArrayType, false);
            }
            var t = f.DeclaredType!;
            if (node == f.Copy)
                return new FlowType(t, false);   // Its initializer gives all of the held type (Profile/Checker.HeldReads.cs).
            if (IsInCompoundLikeAssignment(node))
                t = GetBaseTypeOfLiteralType(t);
            if ((t.Flags & TypeFlags.Union) != 0)
                return new FlowType(GetAssignmentReducedType(t, GetInitialOrAssignedType(f, flow)), false);
            return new FlowType(t, false);
        }
        // We didn't have a direct match. However, if the reference is a dotted name, this
        // may be an assignment to a left hand part of the reference. For example, for a
        // reference 'x.y.z', we may be at an assignment to 'x.y' or 'x'. In that case,
        // return the declared type.
        if (ContainsMatchingReference(f.Reference!, node))
        {
            if (!IsReachableFlowNode(flow))
                return new FlowType(unreachableNeverType, false);
            // A matching dotted name might also be an expando property on a function *expression*,
            // in which case we continue control flow analysis back to the function's declaration
            if (IsVariableDeclaration(node) && ((node.Flags & NodeFlags.JavaScriptFile) != 0 || IsVarConstLike(node)))
            {
                if (node.Initializer() is { } init && IsFunctionExpressionOrArrowFunction(init))
                    return GetTypeAtFlowNode(f, flow.Antecedent!);
            }
            return new FlowType(f.DeclaredType, false);
        }
        // for (const _ in ref) acts as a nonnull on ref
        if (IsVariableDeclaration(node) && node.Parent!.Parent!.Kind == Kind.ForInStatement &&
            (IsMatchingReference(f.Reference!, node.Parent.Parent.Expression()!) || OptionalChainContainsReference(node.Parent.Parent.Expression()!, f.Reference!)))
            return new FlowType(GetNonNullableTypeIfNeeded(FinalizeEvolvingArrayType(GetTypeAtFlowNode(f, flow.Antecedent!).Type!)), false);
        // Assignment doesn't affect reference
        return default;
    }

    private Type GetInitialOrAssignedType(FlowState f, FlowNode flow)
    {
        if (IsVariableDeclaration(flow.Node) || IsBindingElement(flow.Node))
            return GetNarrowableTypeForReference(GetInitialType(flow.Node!), f.Reference!, CheckMode.Normal);
        return GetNarrowableTypeForReference(GetAssignedType(flow.Node!), f.Reference!, CheckMode.Normal);
    }

    private static bool IsEmptyArrayAssignment(Node node) =>
        IsVariableDeclaration(node) && node.Initializer() is { } initializer && IsEmptyArrayLiteral(initializer) ||
        !IsBindingElement(node) && IsBinaryExpression(node.Parent) && IsEmptyArrayLiteral(node.Parent!.RightSlot!);

    private FlowType GetTypeAtFlowCall(FlowState f, FlowNode flow)
    {
        var signature = GetEffectsSignature(flow.Node!);
        if (signature is not null)
        {
            var predicate = GetTypePredicateOfSignature(signature);
            if (predicate is not null && predicate.Kind is TypePredicateKind.AssertsThis or TypePredicateKind.AssertsIdentifier)
            {
                var flowType = GetTypeAtFlowNode(f, flow.Antecedent!);
                var t = FinalizeEvolvingArrayType(flowType.Type!);
                var arguments = flow.Node!.ArgumentsList ?? [];
                Type narrowedType;
                if (IsUntakenGuard(f, signature))
                    narrowedType = t;
                else if (predicate.Type is not null)
                    narrowedType = NarrowTypeByTypePredicate(f, t, predicate, flow.Node, true);
                else if (predicate.Kind == TypePredicateKind.AssertsIdentifier && predicate.ParameterIndex >= 0 && predicate.ParameterIndex < arguments.Count)
                    narrowedType = NarrowTypeByAssertion(f, t, arguments[predicate.ParameterIndex]);
                else
                    narrowedType = t;
                if (narrowedType == t)
                    return flowType;
                return NewFlowType(narrowedType, flowType.Incomplete);
            }
            if ((GetReturnTypeOfSignature(signature).Flags & TypeFlags.Never) != 0)
                return new FlowType(unreachableNeverType, false);
        }
        return default;
    }

    private Type NarrowTypeByTypePredicate(FlowState f, Type t, TypePredicate predicate, Node callExpression, bool assumeTrue)
    {
        // Don't narrow from 'any' if the predicate type is exactly 'Object' or 'Function'
        if (predicate.Type is not null && !(IsTypeAny(t) && (predicate.Type == globalObjectType || predicate.Type == globalFunctionType)))
        {
            var predicateArgument = GetTypePredicateArgument(predicate, callExpression);
            if (predicateArgument is not null)
            {
                if (IsMatchingReference(f.Reference!, predicateArgument))
                {
                    // spec: INTRINSIC-CORE-015(3). Array.isArray tests the
                    // container, not permission to write. The standard
                    // library's any[] proves a readable array of unknowns.
                    // More specific array arms keep their declared type.
                    var tested = predicate.Type;
                    if (IsProfileWritableArrayType(tested) && (GetTypeArguments(tested)[0].Flags & TypeFlags.Any) != 0 &&
                        GetEffectsSignature(callExpression)?.Declaration is { NameSlot.Text: "isArray", Parent.NameSlot.Text: "ArrayConstructor" } guard &&
                        IsSourceFileDefaultLibrary(GetSourceFileOfNode(guard)))
                        tested = CreateArrayTypeEx(UnknownType, true);
                    return GetNarrowedType(t, tested, assumeTrue, false);
                }
                if (strictNullChecks && OptionalChainContainsReference(predicateArgument, f.Reference!) &&
                    (assumeTrue && !HasTypeFacts(predicate.Type, TypeFacts.EQUndefined) || !assumeTrue && EveryType(predicate.Type, IsNullableType)))
                    t = GetAdjustedTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
                var access = GetDiscriminantPropertyAccess(f, predicateArgument, t);
                if (access is not null)
                    return NarrowTypeByDiscriminant(t, access, u => GetNarrowedType(u, predicate.Type, assumeTrue, false));
            }
        }
        return t;
    }

    private Type NarrowTypeByAssertion(FlowState f, Type t, Node expr)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var node = SkipParentheses(expr);
        if (node.Kind == Kind.FalseKeyword)
            return unreachableNeverType;
        if (node.Kind == Kind.BinaryExpression)
        {
            if (node.OperatorTokenSlot!.Kind == Kind.AmpersandAmpersandToken)
                return NarrowTypeByAssertion(f, NarrowTypeByAssertion(f, t, node.LeftSlot!), node.RightSlot!);
            if (node.OperatorTokenSlot.Kind == Kind.BarBarToken)
                return GetUnionType([NarrowTypeByAssertion(f, t, node.LeftSlot!), NarrowTypeByAssertion(f, t, node.RightSlot!)]);
        }
        return NarrowType(f, t, node, true);
    }

    private FlowType GetTypeAtFlowCondition(FlowState f, FlowNode flow)
    {
        var flowType = GetTypeAtFlowNode(f, flow.Antecedent!);
        if ((flowType.Type!.Flags & TypeFlags.Never) != 0)
            return flowType;
        // If we have an antecedent type (meaning we're reachable in some way), we first
        // attempt to narrow the antecedent type. If that produces the never type, and if
        // the antecedent type is incomplete (i.e. a transient type in a loop), then we
        // take the type guard as an indication that control *could* reach here once we
        // have the complete type. We proceed by switching to the silent never type which
        // doesn't report errors when operators are applied to it. Note that this is the
        // *only* place a silent never type is ever generated.
        var assumeTrue = (flow.Flags & FlowFlags.TrueCondition) != 0;
        var nonEvolvingType = FinalizeEvolvingArrayType(flowType.Type);
        Type narrowedType;
        if ((flow.Flags & FlowFlags.NonNullish) != 0)
        {
            var node = SkipOuterExpressions(flow.Node!, OuterExpressionKinds.All);
            narrowedType = NarrowReference(() => NarrowTypeByTruthiness(f, NarrowTypeByOptionality(f, nonEvolvingType, node, true /*assumePresent*/), node, false /*assumeTrue*/));
        }
        else
        {
            narrowedType = NarrowReference(() => NarrowType(f, nonEvolvingType, flow.Node!, assumeTrue));
        }
        if (narrowedType == nonEvolvingType)
            return flowType;
        return NewFlowType(narrowedType, flowType.Incomplete);
    }

    // Narrow the given type based on the given expression having the assumed boolean value. The returned type
    // will be a subtype or the same type as the argument.
    private Type NarrowType(FlowState f, Type t, Node expr, bool assumeTrue)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // for `a?.b`, we emulate a synthetic `a !== null && a !== undefined` condition for `a`
        if (IsExpressionOfOptionalChainRoot(expr) || IsBinaryExpression(expr.Parent) &&
            expr.Parent!.OperatorTokenSlot!.Kind is Kind.QuestionQuestionToken or Kind.QuestionQuestionEqualsToken && expr.Parent.LeftSlot == expr)
            return NarrowTypeByOptionality(f, t, expr, assumeTrue);
        switch (expr.Kind)
        {
            case Kind.Identifier:
                // When narrowing a reference to a const variable, non-assigned parameter, or readonly property, we inline
                // up to five levels of aliased conditional expressions that are themselves declared as const variables.
                if (!IsMatchingReference(f.Reference!, expr) && inlineLevel < 5)
                {
                    var symbol = GetResolvedSymbol(expr);
                    if (IsConstantVariable(symbol))
                    {
                        var declaration = symbol.ValueDeclaration;
                        if (declaration is not null && IsVariableDeclaration(declaration) && declaration.Type() is null && declaration.Initializer() is not null &&
                            IsConstantReference(f.Reference!))
                        {
                            inlineLevel++;
                            var result = NarrowType(f, t, declaration.Initializer()!, assumeTrue);
                            inlineLevel--;
                            return result;
                        }
                    }
                }
                return NarrowTypeByTruthiness(f, t, expr, assumeTrue);
            case Kind.ThisKeyword:
            case Kind.SuperKeyword:
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
                return NarrowTypeByTruthiness(f, t, expr, assumeTrue);
            case Kind.CallExpression:
                return NarrowTypeByCallExpression(f, t, expr, assumeTrue);
            case Kind.ParenthesizedExpression:
            case Kind.NonNullExpression:
            case Kind.SatisfiesExpression:
                return NarrowType(f, t, expr.Expression()!, assumeTrue);
            case Kind.BinaryExpression:
                return NarrowTypeByBinaryExpression(f, t, expr, assumeTrue);
            case Kind.PrefixUnaryExpression:
                if (expr.OperatorKind == Kind.ExclamationToken)
                    return NarrowType(f, t, expr.Expression()!, !assumeTrue);
                break;
        }
        return t;
    }

    private Type NarrowTypeByOptionality(FlowState f, Type t, Node expr, bool assumePresent)
    {
        if (IsMatchingReference(f.Reference!, expr))
            return GetAdjustedTypeWithFacts(t, assumePresent ? TypeFacts.NEUndefinedOrNull : TypeFacts.EQUndefinedOrNull);
        var access = GetDiscriminantPropertyAccess(f, expr, t);
        if (access is not null)
            return NarrowTypeByDiscriminant(t, access, u => GetTypeWithFacts(u, assumePresent ? TypeFacts.NEUndefinedOrNull : TypeFacts.EQUndefinedOrNull));
        return t;
    }

    private Type NarrowTypeByTruthiness(FlowState f, Type t, Node expr, bool assumeTrue)
    {
        if (IsMatchingReference(f.Reference!, expr))
            return GetAdjustedTypeWithFacts(t, assumeTrue ? TypeFacts.Truthy : TypeFacts.Falsy);
        if (strictNullChecks && assumeTrue && OptionalChainContainsReference(expr, f.Reference!))
            t = GetAdjustedTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
        var access = GetDiscriminantPropertyAccess(f, expr, t);
        if (access is not null)
            return NarrowTypeByDiscriminant(t, access, u => GetTypeWithFacts(u, assumeTrue ? TypeFacts.Truthy : TypeFacts.Falsy));
        return t;
    }

    private Type NarrowTypeByCallExpression(FlowState f, Type t, Node callExpression, bool assumeTrue)
    {
        if (HasMatchingArgument(callExpression, f.Reference!))
        {
            TypePredicate? predicate = null;
            if (assumeTrue || !(IsCallExpression(callExpression) && (callExpression.Flags & NodeFlags.OptionalChain) != 0))
            {
                var signature = GetEffectsSignature(callExpression);
                if (signature is not null)
                    predicate = GetTypePredicateOfSignature(signature);
            }
            if (predicate is not null && predicate.Kind is TypePredicateKind.This or TypePredicateKind.Identifier)
                return IsUntakenGuard(f, GetEffectsSignature(callExpression)!) ? t : JoinWithUnknownArray(NarrowTypeByTypePredicate(f, t, predicate, callExpression, assumeTrue));
        }
        if (ContainsMissingType(t) && IsAccessExpression(f.Reference!) && IsPropertyAccessExpression(callExpression.Expression()))
        {
            var callAccess = callExpression.Expression()!;
            var arguments = callExpression.ArgumentsList ?? [];
            if (IsMatchingReference(f.Reference!.Expression()!, GetReferenceCandidate(callAccess.Expression()!)) && IsIdentifier(callAccess.Name()) &&
                callAccess.Name()!.Text == "hasOwnProperty" && arguments.Count == 1)
            {
                var argument = arguments[0];
                if (GetAccessedPropertyName(f.Reference) is { } accessedName && IsStringLiteralLike(argument) && accessedName == argument.Text)
                    return GetTypeWithFacts(t, assumeTrue ? TypeFacts.NEUndefined : TypeFacts.EQUndefined);
            }
        }
        return t;
    }

    // @caldril-difference TSD-041. spec: TS-ARRAY-015(9). `object | number[]` after Array.isArray is `number[] | readonly unknown[]`,
    // and each array is a `readonly unknown[]`.
    private Type JoinWithUnknownArray(Type narrowed) =>
        (narrowed.Flags & TypeFlags.Union) != 0 && narrowed.Types().All(IsArrayOrTupleType) &&
        narrowed.Types().FirstOrDefault(member => IsReadonlyArrayType(member) && GetTypeArguments(member)[0] == UnknownType) is { } unknown ? unknown : narrowed;

    private Type NarrowTypeByBinaryExpression(FlowState f, Type t, Node expr, bool assumeTrue)
    {
        switch (expr.OperatorTokenSlot!.Kind)
        {
            case Kind.EqualsToken:
            case Kind.BarBarEqualsToken:
            case Kind.AmpersandAmpersandEqualsToken:
            case Kind.QuestionQuestionEqualsToken:
                return NarrowTypeByTruthiness(f, NarrowType(f, t, expr.RightSlot!, assumeTrue), expr.LeftSlot!, assumeTrue);
            case Kind.EqualsEqualsToken:
            case Kind.ExclamationEqualsToken:
            case Kind.EqualsEqualsEqualsToken:
            case Kind.ExclamationEqualsEqualsToken:
            {
                var @operator = expr.OperatorTokenSlot.Kind;
                var left = GetReferenceCandidate(expr.LeftSlot!);
                var right = GetReferenceCandidate(expr.RightSlot!);
                if (left.Kind == Kind.TypeOfExpression && IsStringLiteralLike(right))
                    return NarrowTypeByTypeof(f, t, left, @operator, right, assumeTrue);
                if (right.Kind == Kind.TypeOfExpression && IsStringLiteralLike(left))
                    return NarrowTypeByTypeof(f, t, right, @operator, left, assumeTrue);
                if (IsMatchingReference(f.Reference!, left))
                    return NarrowTypeByEquality(t, @operator, right, assumeTrue);
                if (IsMatchingReference(f.Reference!, right))
                    return NarrowTypeByEquality(t, @operator, left, assumeTrue);
                if (strictNullChecks)
                {
                    if (OptionalChainContainsReference(left, f.Reference!))
                        t = NarrowTypeByOptionalChainContainment(f, t, @operator, right, assumeTrue);
                    else if (OptionalChainContainsReference(right, f.Reference!))
                        t = NarrowTypeByOptionalChainContainment(f, t, @operator, left, assumeTrue);
                }
                var leftAccess = GetDiscriminantPropertyAccess(f, left, t);
                if (leftAccess is not null)
                    return NarrowTypeByDiscriminantProperty(t, leftAccess, @operator, right, assumeTrue);
                var rightAccess = GetDiscriminantPropertyAccess(f, right, t);
                if (rightAccess is not null)
                    return NarrowTypeByDiscriminantProperty(t, rightAccess, @operator, left, assumeTrue);
                if (IsMatchingConstructorReference(f, left))
                    return NarrowTypeByConstructor(t, @operator, right, assumeTrue);
                if (IsMatchingConstructorReference(f, right))
                    return NarrowTypeByConstructor(t, @operator, left, assumeTrue);
                if (IsBooleanLiteral(right) && !IsAccessExpression(left))
                    return NarrowTypeByBooleanComparison(f, t, left, right, @operator, assumeTrue);
                if (IsBooleanLiteral(left) && !IsAccessExpression(right))
                    return NarrowTypeByBooleanComparison(f, t, right, left, @operator, assumeTrue);
                break;
            }
            case Kind.InstanceOfKeyword:
                return NarrowTypeByInstanceof(f, t, expr, assumeTrue);
            case Kind.InKeyword:
            {
                if (IsPrivateIdentifier(expr.LeftSlot))
                    return NarrowTypeByPrivateIdentifierInInExpression(f, t, expr, assumeTrue);
                var target = GetReferenceCandidate(expr.RightSlot!);
                if (ContainsMissingType(t) && IsAccessExpression(f.Reference!) && IsMatchingReference(f.Reference!.Expression()!, target))
                {
                    var leftType = GetTypeOfExpression(expr.LeftSlot!);
                    if (IsTypeUsableAsPropertyName(leftType) && GetAccessedPropertyName(f.Reference) is { } accessedName && accessedName == GetPropertyNameFromType(leftType))
                        return GetTypeWithFacts(t, assumeTrue ? TypeFacts.NEUndefined : TypeFacts.EQUndefined);
                }
                if (IsMatchingReference(f.Reference!, target))
                {
                    var leftType = GetTypeOfExpression(expr.LeftSlot!);
                    if (IsTypeUsableAsPropertyName(leftType))
                        return NarrowTypeByInKeyword(f, t, leftType, assumeTrue);
                }
                break;
            }
            case Kind.CommaToken:
                return NarrowType(f, t, expr.RightSlot!, assumeTrue);
            case Kind.AmpersandAmpersandToken:
                // Ordinarily we won't see && and || expressions in control flow analysis because the Binder breaks those
                // expressions down to individual conditional control flows. However, we may encounter them when analyzing
                // aliased conditional expressions.
                if (assumeTrue)
                    return NarrowType(f, NarrowType(f, t, expr.LeftSlot!, true), expr.RightSlot!, true);
                return GetUnionType([NarrowType(f, t, expr.LeftSlot!, false), NarrowType(f, t, expr.RightSlot!, false)]);
            case Kind.BarBarToken:
                if (assumeTrue)
                    return GetUnionType([NarrowType(f, t, expr.LeftSlot!, true), NarrowType(f, t, expr.RightSlot!, true)]);
                return NarrowType(f, NarrowType(f, t, expr.LeftSlot!, false), expr.RightSlot!, false);
        }
        return t;
    }

    private Type NarrowTypeByEquality(Type t, Kind @operator, Node value, bool assumeTrue)
    {
        if ((t.Flags & TypeFlags.Any) != 0)
            return t;
        if (@operator is Kind.ExclamationEqualsToken or Kind.ExclamationEqualsEqualsToken)
            assumeTrue = !assumeTrue;
        var valueType = GetTypeOfExpression(value);
        var doubleEquals = @operator is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken;
        if ((valueType.Flags & TypeFlags.Nullable) != 0)
        {
            if (!strictNullChecks)
                return t;
            TypeFacts facts;
            if (doubleEquals)
                facts = assumeTrue ? TypeFacts.EQUndefinedOrNull : TypeFacts.NEUndefinedOrNull;
            else if ((valueType.Flags & TypeFlags.Null) != 0)
                facts = assumeTrue ? TypeFacts.EQNull : TypeFacts.NENull;
            else
                facts = assumeTrue ? TypeFacts.EQUndefined : TypeFacts.NEUndefined;
            return GetAdjustedTypeWithFacts(t, facts);
        }
        if (assumeTrue)
        {
            if (!doubleEquals && ((t.Flags & TypeFlags.Unknown) != 0 || SomeType(t, IsEmptyAnonymousObjectType)))
            {
                if ((valueType.Flags & (TypeFlags.Primitive | TypeFlags.NonPrimitive)) != 0 || IsEmptyAnonymousObjectType(valueType))
                    return valueType;
                if ((valueType.Flags & TypeFlags.Object) != 0)
                    return nonPrimitiveType;
            }
            if (!doubleEquals && (valueType.Flags & TypeFlags.Primitive) != 0 && IsUniformUnionType(t))
            {
                var regularType = GetRegularTypeOfLiteralType(valueType);
                if (UnionContainsType(t, regularType, false))
                    return regularType;
            }
            var filteredType = FilterType(t, u => AreTypesComparable(u, valueType) || doubleEquals && IsCoercibleUnderDoubleEquals(u, valueType));
            return ReplacePrimitivesWithLiterals(filteredType, valueType);
        }
        if (IsUnitType(valueType))
        {
            if (IsUniformUnionType(t))
            {
                var filteredType = RemoveType(t, GetRegularTypeOfLiteralType(valueType));
                if (filteredType != t)
                    return filteredType;
            }
            return FilterType(t, u => !(IsUnitLikeType(u) && AreTypesComparable(u, valueType)));
        }
        return t;
    }

    private Type NarrowTypeByTypeof(FlowState f, Type t, Node typeOfExpr, Kind @operator, Node literal, bool assumeTrue)
    {
        // We have '==', '!=', '===', or !==' operator with 'typeof xxx' and string literal operands
        if (@operator is Kind.ExclamationEqualsToken or Kind.ExclamationEqualsEqualsToken)
            assumeTrue = !assumeTrue;
        var target = GetReferenceCandidate(typeOfExpr.Expression()!);
        if (!IsMatchingReference(f.Reference!, target))
        {
            if (strictNullChecks && OptionalChainContainsReference(target, f.Reference!) && assumeTrue == (literal.Text != "undefined"))
                t = GetAdjustedTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
            var propertyAccess = GetDiscriminantPropertyAccess(f, target, t);
            if (propertyAccess is not null)
                return NarrowTypeByDiscriminant(t, propertyAccess, u => NarrowTypeByLiteralExpression(u, literal, assumeTrue));
            return t;
        }
        return NarrowTypeByLiteralExpression(t, literal, assumeTrue);
    }

    private Type NarrowTypeByLiteralExpression(Type t, Node literal, bool assumeTrue)
    {
        if (assumeTrue)
            return NarrowTypeByTypeName(t, literal.Text);
        if (!TypeofNEFacts.TryGetValue(literal.Text, out var facts))
            facts = TypeFacts.TypeofNEHostObject;
        return GetAdjustedTypeWithFacts(t, facts);
    }

    private Type NarrowTypeByTypeName(Type t, string typeName)
    {
        switch (typeName)
        {
            case "string":
                return NarrowTypeByTypeFacts(t, StringType, TypeFacts.TypeofEQString);
            case "number":
                return NarrowTypeByTypeFacts(t, NumberType, TypeFacts.TypeofEQNumber);
            case "bigint":
                return NarrowTypeByTypeFacts(t, BigintType, TypeFacts.TypeofEQBigInt);
            case "boolean":
                return NarrowTypeByTypeFacts(t, BooleanType, TypeFacts.TypeofEQBoolean);
            case "symbol":
                return NarrowTypeByTypeFacts(t, EsSymbolType, TypeFacts.TypeofEQSymbol);
            case "object":
                if ((t.Flags & TypeFlags.Any) != 0)
                    return t;
                return GetUnionType([NarrowTypeByTypeFacts(t, nonPrimitiveType, TypeFacts.TypeofEQObject), NarrowTypeByTypeFacts(t, NullType, TypeFacts.EQNull)]);
            case "function":
                if ((t.Flags & TypeFlags.Any) != 0)
                    return t;
                return NarrowTypeByTypeFacts(t, globalFunctionType, TypeFacts.TypeofEQFunction);
            case "undefined":
                return NarrowTypeByTypeFacts(t, UndefinedType, TypeFacts.EQUndefined);
        }
        return NarrowTypeByTypeFacts(t, nonPrimitiveType, TypeFacts.TypeofEQHostObject);
    }

    private Type NarrowTypeByTypeFacts(Type t, Type impliedType, TypeFacts facts) =>
        MapType(t, u =>
        {
            if (IsTypeRelatedTo(u, impliedType, RelationKind.StrictSubtype))
                return HasTypeFacts(u, facts) ? u : NeverType;
            if (IsTypeSubtypeOf(impliedType, u))
                return impliedType;
            if (HasTypeFacts(u, facts))
                return GetIntersectionType([u, impliedType]);
            return NeverType;
        })!;

    private Type NarrowTypeByDiscriminantProperty(Type t, Node access, Kind @operator, Node value, bool assumeTrue)
    {
        if (@operator is Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken && (t.Flags & TypeFlags.Union) != 0)
        {
            var keyPropertyName = GetKeyPropertyName(t);
            if (keyPropertyName != "")
            {
                if (GetAccessedPropertyName(access) is { } accessedName && keyPropertyName == accessedName)
                {
                    if (KeepsNulls && GetTypeOfPropertyOfType(t, keyPropertyName) is { } keys) NeedNulls(keys);
                    var candidate = GetConstituentTypeForKeyType(t, GetTypeOfExpression(value));
                    if (candidate is not null)
                    {
                        if (assumeTrue && @operator == Kind.EqualsEqualsEqualsToken || !assumeTrue && @operator == Kind.ExclamationEqualsEqualsToken)
                            return candidate;
                        if (GetTypeOfPropertyOfType(candidate, keyPropertyName) is { } propType && IsUnitType(propType))
                            return RemoveType(t, candidate);
                        return t;
                    }
                }
            }
        }
        return NarrowTypeByDiscriminant(t, access, u => NarrowTypeByEquality(u, @operator, value, assumeTrue));
    }

    private Type NarrowTypeByDiscriminant(Type t, Node access, Func<Type, Type> narrowType)
    {
        var propName = GetAccessedPropertyName(access);
        if (propName is null)
            return t;
        var optionalChain = IsOptionalChain(access);
        var removeNullable = strictNullChecks && (optionalChain || IsAccessExpression(access) && IsNonNullExpression(access.Expression())) && MaybeTypeOfKind(t, TypeFlags.Nullable);
        var nonNullType = t;
        if (removeNullable)
            nonNullType = GetTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
        var propType = GetTypeOfPropertyOfType(nonNullType, propName);
        if (propType is null)
            return t;
        if (removeNullable && optionalChain)
            propType = GetOptionalType(propType, false);
        // Caldril: the test selects whole objects by it, which nothing checks again.
        NeedNulls(propType);
        var narrowedPropType = narrowType(propType);
        return FilterType(t, u =>
        {
            var discriminantType = GetTypeOfPropertyOrIndexSignatureOfType(u, propName) ?? UnknownType;
            return (discriminantType.Flags & TypeFlags.Never) == 0 && (narrowedPropType.Flags & TypeFlags.Never) == 0 && AreTypesComparable(narrowedPropType, discriminantType);
        });
    }

    private bool IsMatchingConstructorReference(FlowState f, Node expr)
    {
        Node? name = null;
        if (IsPropertyAccessExpression(expr))
            name = expr.Name();
        else if (IsElementAccessExpression(expr) && IsStringLiteralLike(expr.ArgumentExpression()!))
            name = expr.ArgumentExpression();
        return name is not null && name.Text == "constructor" && IsMatchingReference(f.Reference!, expr.Expression()!);
    }

    private Type NarrowTypeByConstructor(Type t, Kind @operator, Node identifier, bool assumeTrue)
    {
        // Do not narrow when checking inequality.
        if (assumeTrue && @operator != Kind.EqualsEqualsToken && @operator != Kind.EqualsEqualsEqualsToken ||
            !assumeTrue && @operator != Kind.ExclamationEqualsToken && @operator != Kind.ExclamationEqualsEqualsToken)
            return t;
        // Get the type of the constructor identifier expression, if it is not a function then do not narrow.
        var identifierType = GetTypeOfExpression(identifier);
        if (!IsFunctionType(identifierType) && !IsConstructorType(identifierType))
            return t;
        // Get the prototype property of the type identifier so we can find out its type.
        var prototypeProperty = GetPropertyOfType(identifierType, "prototype");
        if (prototypeProperty is null)
            return t;
        // Get the type of the prototype, if it is undefined, or the global `Object` or `Function` types then do not narrow.
        var prototypeType = GetTypeOfSymbol(prototypeProperty);
        var candidate = !IsTypeAny(prototypeType) ? prototypeType : null;
        if (candidate is null || candidate == globalObjectType || candidate == globalFunctionType)
            return t;
        // If the type that is being narrowed is `any` then just return the `candidate` type since every type is a subtype of `any`.
        if (IsTypeAny(t))
            return candidate;
        // Filter out types that are not considered to be "constructed by" the `candidate` type.
        return FilterType(t, u => IsConstructedBy(u, candidate));
    }

    private bool IsConstructedBy(Type source, Type target)
    {
        // If either the source or target type are a class type then we need to check that they are the same exact type.
        // This is because you may have a class `A` that defines some set of properties, and another class `B`
        // that defines the same set of properties as class `A`, in that case they are structurally the same
        // type, but when you do something like `instanceOfA.constructor === B` it will return false.
        if ((source.Flags & TypeFlags.Object) != 0 && (source.ObjectFlags & ObjectFlags.Class) != 0 ||
            (target.Flags & TypeFlags.Object) != 0 && (target.ObjectFlags & ObjectFlags.Class) != 0)
            return source.Symbol == target.Symbol;
        // For all other types just check that the `source` type is a subtype of the `target` type.
        return IsTypeSubtypeOf(source, target);
    }

    private Type NarrowTypeByBooleanComparison(FlowState f, Type t, Node expr, Node boolValue, Kind @operator, bool assumeTrue)
    {
        assumeTrue = (assumeTrue != (boolValue.Kind == Kind.TrueKeyword)) != (@operator != Kind.ExclamationEqualsEqualsToken && @operator != Kind.ExclamationEqualsToken);
        return NarrowType(f, t, expr, assumeTrue);
    }

    private Type NarrowTypeByInstanceof(FlowState f, Type t, Node expr, bool assumeTrue)
    {
        var left = GetReferenceCandidate(expr.LeftSlot!);
        if (!IsMatchingReference(f.Reference!, left))
        {
            if (assumeTrue && strictNullChecks && OptionalChainContainsReference(left, f.Reference!))
                return GetAdjustedTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
            return t;
        }
        var right = expr.RightSlot!;
        var rightType = GetTypeOfExpression(right);
        if (!IsTypeDerivedFrom(rightType, globalObjectType))
            return t;
        // if the right-hand side has an object type with a custom `[Symbol.hasInstance]` method, and that method
        // has a type predicate, use the type predicate to perform narrowing. This allows normal `object` types to
        // participate in `instanceof`, as per Step 2 of https://tc39.es/ecma262/#sec-instanceofoperator.
        TypePredicate? predicate = null;
        if (GetEffectsSignature(expr) is { } signature)
            predicate = GetTypePredicateOfSignature(signature);
        if (predicate is not null && predicate.Kind == TypePredicateKind.Identifier && predicate.ParameterIndex == 0)
            return GetNarrowedType(t, predicate.Type!, assumeTrue, true);
        if (!IsTypeDerivedFrom(rightType, globalFunctionType))
            return t;
        var instanceType = MapType(rightType, GetInstanceType)!;
        // Don't narrow from `any` if the target type is exactly `Object` or `Function`, and narrow
        // in the false branch only if the target is a non-empty object type.
        if (IsTypeAny(t) && (instanceType == globalObjectType || instanceType == globalFunctionType) ||
            !assumeTrue && !((instanceType.Flags & TypeFlags.Object) != 0 && !IsEmptyAnonymousObjectType(instanceType)))
            return t;
        return GetNarrowedType(t, instanceType, assumeTrue, true);
    }

    private Type GetNarrowedType(Type t, Type candidate, bool assumeTrue, bool checkDerived)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Union) == 0)
            return GetNarrowedTypeWorker(t, candidate, assumeTrue, checkDerived);
        var key = (t, candidate, assumeTrue, checkDerived);
        if (narrowedTypes.TryGetValue(key, out var cached))
            return cached;
        var narrowedType = GetNarrowedTypeWorker(t, candidate, assumeTrue, checkDerived);
        narrowedTypes[key] = narrowedType;
        return narrowedType;
    }

    private Type GetNarrowedTypeWorker(Type t, Type candidate, bool assumeTrue, bool checkDerived)
    {
        if (!assumeTrue)
        {
            if (t == candidate)
                return NeverType;
            if (checkDerived)
                return FilterType(t, u => !IsTypeDerivedFrom(u, candidate));
            if ((t.Flags & TypeFlags.Unknown) != 0)
                t = unknownUnionType;
            var trueType = GetNarrowedType(t, candidate, true, false);
            return RecombineUnknownType(FilterType(t, u => !IsTypeSubsetOf(u, trueType)));
        }
        if ((t.Flags & TypeFlags.AnyOrUnknown) != 0)
            return candidate;
        if (t == candidate)
            return candidate;
        // We first attempt to filter the current type, narrowing constituents as appropriate and removing
        // constituents that are unrelated to the candidate.
        var keyPropertyName = "";
        if ((t.Flags & TypeFlags.Union) != 0)
            keyPropertyName = GetKeyPropertyName(t);
        var narrowedType = MapType(candidate, n =>
        {
            // If a discriminant property is available, use that to reduce the type.
            var matching = t;
            if (keyPropertyName != "")
            {
                if (GetTypeOfPropertyOfType(n, keyPropertyName) is { } discriminant && GetConstituentTypeForKeyType(t, discriminant) is { } constituent)
                    matching = constituent;
            }
            // For each constituent t in the current type, if t and c are directly related, pick the most
            // specific of the two. When t and c are related in both directions, we prefer c for type predicates
            // because that is the asserted type, but t for `instanceof` because generics aren't reflected in
            // prototype object types.
            Func<Type, Type?> mapType = checkDerived
                ? u =>
                {
                    if (IsTypeDerivedFrom(u, n))
                        return u;
                    if (IsTypeDerivedFrom(n, u))
                        return n;
                    return NeverType;
                }
                : u =>
                {
                    if (IsApartFromMemberless(n, u))
                        return NeverType;   // Profile/Relater.Profile.cs
                    if (IsTypeStrictSubtypeOf(u, n))
                        return u;
                    if (IsTypeStrictSubtypeOf(n, u))
                        return n;
                    if (IsTypeSubtypeOf(u, n))
                        return u;
                    if (IsTypeSubtypeOf(n, u))
                        return n;
                    return NeverType;
                };
            var directlyRelated = MapType(matching, mapType)!;
            if ((directlyRelated.Flags & TypeFlags.Never) == 0)
                return directlyRelated;
            // If no constituents are directly related, create intersections for any generic constituents that
            // are related by constraint.
            Func<Type, Type, bool> isRelated = checkDerived ? IsTypeDerivedFrom : IsTypeSubtypeOf;
            return MapType(t, u =>
            {
                if (MaybeTypeOfKind(u, TypeFlags.Instantiable))
                {
                    var constraint = GetBaseConstraintOfType(u);
                    if (constraint is null || isRelated(n, constraint))
                        return GetIntersectionType([u, n]);
                }
                return NeverType;
            });
        })!;
        // If filtering produced a non-empty type, return that. Otherwise, pick the most specific of the two
        // based on assignability, or as a last resort produce an intersection.
        if ((narrowedType.Flags & TypeFlags.Never) == 0)
            return narrowedType;
        if (IsTypeSubtypeOf(candidate, t))
            return candidate;
        if (IsTypeAssignableTo(t, candidate))
            return t;
        if (IsTypeAssignableTo(candidate, t))
            return candidate;
        return GetIntersectionType([t, candidate]);
    }

    private Type? GetInstanceType(Type constructorType)
    {
        var prototypePropertyType = GetTypeOfPropertyOfType(constructorType, "prototype");
        if (prototypePropertyType is not null && !IsTypeAny(prototypePropertyType))
            return prototypePropertyType;
        var constructSignatures = GetSignaturesOfType(constructorType, SignatureKind.Construct);
        if (constructSignatures.Count != 0)
            return GetUnionType([.. constructSignatures.Select(signature => GetReturnTypeOfSignature(GetErasedSignature(signature)))]);
        // We use the empty object type to indicate we don't know the type of objects created by
        // this constructor function.
        return emptyObjectType;
    }

    private Type NarrowTypeByPrivateIdentifierInInExpression(FlowState f, Type t, Node expr, bool assumeTrue)
    {
        var target = GetReferenceCandidate(expr.RightSlot!);
        if (!IsMatchingReference(f.Reference!, target))
            return t;
        var symbol = GetSymbolForPrivateIdentifierExpression(expr.LeftSlot!);
        if (symbol is null)
            return t;
        var classSymbol = symbol.Parent!;
        var targetType = HasStaticModifier(symbol.ValueDeclaration!) ? GetTypeOfSymbol(classSymbol) : GetDeclaredTypeOfSymbol(classSymbol);
        return GetNarrowedType(t, targetType, assumeTrue, true);
    }

    private Type NarrowTypeByInKeyword(FlowState f, Type t, Type nameType, bool assumeTrue)
    {
        var name = GetPropertyNameFromType(nameType);
        var isOpen = assumeTrue && ReadsOpenLiterals(f.Reference!);   // Profile/Checker.EvolvingLets.cs
        var isKnownProperty = SomeType(t, u => IsTypePresencePossible(u, name, true) && !(isOpen && IsAddedByWidening(u, name)));
        if (isKnownProperty)
        {
            // If the check is for a known property (i.e. a property declared in some constituent of
            // the target type), we filter the target type by presence of absence of the property.
            return FilterType(t, u => IsTypePresencePossible(u, name, assumeTrue) && !(isOpen && IsAddedByWidening(u, name)));
        }
        if (assumeTrue)
        {
            // If the check is for an unknown property, we intersect the target type with `Record<X, unknown>`,
            // where X is the name of the property.
            var recordSymbol = getGlobalRecordSymbol();
            if (recordSymbol is not null)
                return GetIntersectionType([t, GetTypeAliasInstantiation(recordSymbol, [nameType, UnknownType], null)]);
        }
        return t;
    }

    private bool IsTypePresencePossible(Type t, string propName, bool assumeTrue)
    {
        var prop = GetPropertyOfType(t, propName);
        if (prop is not null)
            return (prop.Flags & SymbolFlags.Optional) != 0 || (GetCheckFlags(prop) & CheckFlags.Partial) != 0 || assumeTrue;
        return GetApplicableIndexInfoForName(t, propName) is not null || !assumeTrue;
    }

    private Type NarrowTypeByOptionalChainContainment(FlowState f, Type t, Kind @operator, Node value, bool assumeTrue)
    {
        // We are in a branch of obj?.foo === value (or any one of the other equality operators). We narrow obj as follows:
        // When operator is === and type of value excludes undefined, null and undefined is removed from type of obj in true branch.
        // When operator is !== and type of value excludes undefined, null and undefined is removed from type of obj in false branch.
        // When operator is == and type of value excludes null and undefined, null and undefined is removed from type of obj in true branch.
        // When operator is != and type of value excludes null and undefined, null and undefined is removed from type of obj in false branch.
        // When operator is === and type of value is undefined, null and undefined is removed from type of obj in false branch.
        // When operator is !== and type of value is undefined, null and undefined is removed from type of obj in true branch.
        // When operator is == and type of value is null or undefined, null and undefined is removed from type of obj in false branch.
        // When operator is != and type of value is null or undefined, null and undefined is removed from type of obj in true branch.
        var equalsOperator = @operator is Kind.EqualsEqualsToken or Kind.EqualsEqualsEqualsToken;
        var nullableFlags = @operator is Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken ? TypeFlags.Nullable : TypeFlags.Undefined;
        var valueType = GetTypeOfExpression(value);
        // Note that we include any and unknown in the exclusion test because their domain includes null and undefined.
        var removeNullable = equalsOperator != assumeTrue && EveryType(valueType, u => (u.Flags & nullableFlags) != 0) ||
            equalsOperator == assumeTrue && EveryType(valueType, u => (u.Flags & (TypeFlags.AnyOrUnknown | nullableFlags)) == 0);
        if (removeNullable)
            return GetAdjustedTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
        return t;
    }

    private FlowType GetTypeAtSwitchClause(FlowState f, FlowNode flow)
    {
        var data = flow.Node!.AsFlowSwitchClauseData();
        var expr = SkipParentheses(data.SwitchStatement.Expression()!);
        var flowType = GetTypeAtFlowNode(f, flow.Antecedent!);
        var t = flowType.Type!;
        if (IsMatchingReference(f.Reference!, expr))
        {
            t = NarrowTypeBySwitchOnDiscriminant(t, data);
        }
        else if (expr.Kind == Kind.TypeOfExpression && IsMatchingReference(f.Reference!, expr.Expression()!))
        {
            t = NarrowTypeBySwitchOnTypeOf(t, data);
        }
        else if (expr.Kind == Kind.TrueKeyword)
        {
            t = NarrowTypeBySwitchOnTrue(f, t, data);
        }
        else
        {
            if (strictNullChecks)
            {
                if (OptionalChainContainsReference(expr, f.Reference!))
                    t = NarrowTypeBySwitchOptionalChainContainment(t, data, u => (u.Flags & (TypeFlags.Undefined | TypeFlags.Never)) == 0);
                else if (IsTypeOfExpression(expr) && OptionalChainContainsReference(expr.Expression()!, f.Reference!))
                    t = NarrowTypeBySwitchOptionalChainContainment(t, data, u =>
                        !((u.Flags & TypeFlags.Never) != 0 || (u.Flags & TypeFlags.StringLiteral) != 0 && GetStringLiteralValue(u) == "undefined"));
            }
            var access = GetDiscriminantPropertyAccess(f, expr, t);
            if (access is not null)
                t = NarrowTypeBySwitchOnDiscriminantProperty(t, access, data);
        }
        return NewFlowType(t, flowType.Incomplete);
    }

    private Type NarrowTypeBySwitchOnDiscriminant(Type t, FlowSwitchClauseData data)
    {
        // We only narrow if all case expressions specify
        // values with unit types, except for the case where
        // `type` is unknown. In this instance we map object
        // types to the nonPrimitive type and narrow with that.
        var switchTypes = GetSwitchClauseTypes(data.SwitchStatement);
        if (switchTypes.Count == 0)
            return t;
        var clauseTypes = data.SelectRange(switchTypes);
        // Discriminants use the resolved type sentinel, including case
        // expressions of type never. A syntactic default check would lose those.
        var hasDefaultClause = data.IsEmpty() || clauseTypes.Contains(NeverType);
        if ((t.Flags & TypeFlags.Unknown) != 0 && !hasDefaultClause)
        {
            List<Type>? groundClauseTypes = null;
            for (var i = 0; i < clauseTypes.Count; i++)
            {
                var s = clauseTypes[i];
                if ((s.Flags & (TypeFlags.Primitive | TypeFlags.NonPrimitive)) != 0)
                {
                    groundClauseTypes?.Add(s);
                }
                else if ((s.Flags & TypeFlags.Object) != 0)
                {
                    groundClauseTypes ??= clauseTypes.GetRange(0, i);
                    groundClauseTypes.Add(nonPrimitiveType);
                }
                else
                {
                    return t;
                }
            }
            return GetUnionType(groundClauseTypes ?? clauseTypes);
        }
        var discriminantType = GetUnionType(clauseTypes);
        Type? caseType = null;
        if ((discriminantType.Flags & TypeFlags.Never) != 0)
        {
            caseType = NeverType;
        }
        else
        {
            if ((discriminantType.Flags & TypeFlags.Primitive) != 0 && IsUniformUnionType(t))
            {
                var regularType = GetRegularTypeOfLiteralType(discriminantType);
                if (UnionContainsType(t, regularType, false))
                    caseType = regularType;
            }
            if (caseType is null)
            {
                var filtered = FilterType(t, u => AreTypesComparable(discriminantType, u));
                caseType = ReplacePrimitivesWithLiterals(filtered, discriminantType);
            }
        }
        if (!hasDefaultClause)
            return caseType;
        var defaultType = FilterType(t, u =>
        {
            if (!IsUnitLikeType(u))
                return true;
            var unit = UndefinedType;
            if ((u.Flags & TypeFlags.Undefined) == 0)
                unit = GetRegularTypeOfLiteralType(ExtractUnitType(u));
            return !switchTypes.Any(st => IsUnitType(st) && AreTypesComparable(st, unit));
        });
        if ((caseType.Flags & TypeFlags.Never) != 0)
            return defaultType;
        return GetUnionType([caseType, defaultType]);
    }

    private Type NarrowTypeBySwitchOnTypeOf(Type t, FlowSwitchClauseData data)
    {
        var witnesses = GetSwitchClauseTypeOfWitnesses(data.SwitchStatement);
        if (witnesses is null)
            return t;
        if (data.IncludesDefault())
        {
            // In the default clause we filter constituents down to those that are not-equal to all handled cases.
            var notEqualFacts = GetNotEqualFactsFromTypeofSwitch(data.ClauseStart, data.ClauseEnd, witnesses);
            return FilterType(t, u => GetTypeFacts(u, notEqualFacts) == notEqualFacts);
        }
        // In the non-default cause we create a union of the type narrowed by each of the listed cases.
        var clauseWitnesses = data.SelectRange(witnesses);
        return GetUnionType([.. clauseWitnesses.Select(text => text != "" ? NarrowTypeByTypeName(t, text) : NeverType)]);
    }

    private Type NarrowTypeBySwitchOnTrue(FlowState f, Type t, FlowSwitchClauseData data)
    {
        var clauses = data.Clauses;
        // First, narrow away all of the cases that preceded this set of cases.
        for (var i = 0; i < data.ClauseStart; i++)
        {
            var clause = clauses[i];
            if (clause.Kind == Kind.CaseClause)
                t = NarrowType(f, t, clause.Expression()!, false);
        }
        // If our current set has a default, then none the other cases were hit either.
        // There's no point in narrowing by the other cases in the set, since we can
        // get here through other paths.
        if (data.IncludesDefault())
        {
            for (var i = data.ClauseEnd; i < clauses.Count; i++)
            {
                var clause = clauses[i];
                if (clause.Kind == Kind.CaseClause)
                    t = NarrowType(f, t, clause.Expression()!, false);
            }
            return t;
        }
        // Now, narrow based on the cases in this set.
        var narrowed = t;
        return GetUnionType([.. data.SelectRange(clauses).Select(clause =>
            clause.Kind == Kind.CaseClause ? NarrowType(f, narrowed, clause.Expression()!, true) : NeverType)]);
    }

    private Type NarrowTypeBySwitchOptionalChainContainment(Type t, FlowSwitchClauseData data, Func<Type, bool> clauseCheck)
    {
        var everyClauseChecks = !data.IsEmpty() &&
            data.SelectRange(GetSwitchClauseTypes(data.SwitchStatement)).All(clauseCheck);
        if (everyClauseChecks)
            return GetTypeWithFacts(t, TypeFacts.NEUndefinedOrNull);
        return t;
    }

    private Type NarrowTypeBySwitchOnDiscriminantProperty(Type t, Node access, FlowSwitchClauseData data)
    {
        if (data.ClauseStart < data.ClauseEnd && (t.Flags & TypeFlags.Union) != 0)
        {
            var accessedName = GetAccessedPropertyName(access) ?? "";
            if (accessedName != "" && GetKeyPropertyName(t) == accessedName)
            {
                var clauseTypes = data.SelectRange(GetSwitchClauseTypes(data.SwitchStatement));
                var candidate = GetUnionType([.. clauseTypes.Select(s => GetConstituentTypeForKeyType(t, s) ?? UnknownType)]);
                if (candidate != UnknownType)
                    return candidate;
            }
        }
        return NarrowTypeByDiscriminant(t, access, u => NarrowTypeBySwitchOnDiscriminant(u, data));
    }

    private FlowType GetTypeAtFlowBranchLabel(FlowState f, FlowNode flow, FlowList antecedents)
    {
        var antecedentStart = antecedentTypes.Count;
        var subtypeReduction = false;
        var seenIncomplete = false;
        FlowNode? bypassFlow = null;
        for (var list = antecedents; list is not null; list = list.Next)
        {
            var antecedent = list.Flow;
            if (bypassFlow is null && (antecedent.Flags & FlowFlags.SwitchClause) != 0 && antecedent.Node!.AsFlowSwitchClauseData().IsEmpty())
            {
                // The antecedent is the bypass branch of a potentially exhaustive switch statement.
                bypassFlow = antecedent;
                continue;
            }
            var flowType = GetTypeAtFlowNode(f, antecedent);
            // If the type at a particular antecedent path is the declared type and the
            // reference is known to always be assigned (i.e. when declared and initial types
            // are the same), there is no reason to process more antecedents since the only
            // possible outcome is subtypes that will be removed in the final union type anyway.
            if (flowType.Type == f.DeclaredType && f.DeclaredType == f.InitialType)
            {
                antecedentTypes.RemoveRange(antecedentStart, antecedentTypes.Count - antecedentStart);
                return new FlowType(flowType.Type, false);
            }
            if (antecedentTypes.IndexOf(flowType.Type!, antecedentStart) < 0)
                antecedentTypes.Add(flowType.Type!);
            // If an antecedent type is not a subset of the declared type, we need to perform
            // subtype reduction. This happens when a "foreign" type is injected into the control
            // flow using the instanceof operator or a user defined type predicate.
            if (!IsTypeSubsetOf(flowType.Type!, f.InitialType!))
                subtypeReduction = true;
            if (flowType.Incomplete)
                seenIncomplete = true;
        }
        if (bypassFlow is not null)
        {
            var flowType = GetTypeAtFlowNode(f, bypassFlow);
            // If the bypass flow contributes a type we haven't seen yet and the switch statement
            // isn't exhaustive, process the bypass flow type. Since exhaustiveness checks increase
            // the risk of circularities, we only want to perform them when they make a difference.
            if ((flowType.Type!.Flags & TypeFlags.Never) == 0 && antecedentTypes.IndexOf(flowType.Type, antecedentStart) < 0 &&
                !IsExhaustiveSwitchStatement(bypassFlow.Node!.AsFlowSwitchClauseData().SwitchStatement))
            {
                if (flowType.Type == f.DeclaredType && f.DeclaredType == f.InitialType)
                {
                    antecedentTypes.RemoveRange(antecedentStart, antecedentTypes.Count - antecedentStart);
                    return new FlowType(flowType.Type, false);
                }
                antecedentTypes.Add(flowType.Type);
                if (!IsTypeSubsetOf(flowType.Type, f.InitialType!))
                    subtypeReduction = true;
                if (flowType.Incomplete)
                    seenIncomplete = true;
            }
        }
        var result = NewFlowType(GetUnionOrEvolvingArrayType(f, antecedentTypes.GetRange(antecedentStart, antecedentTypes.Count - antecedentStart),
            subtypeReduction ? UnionReduction.Subtype : UnionReduction.Literal), seenIncomplete);
        antecedentTypes.RemoveRange(antecedentStart, antecedentTypes.Count - antecedentStart);
        return result;
    }

    // At flow control branch or loop junctions, if the type along every antecedent code path
    // is an evolving array type, we construct a combined evolving array type. Otherwise we
    // finalize all evolving array types.
    private Type GetUnionOrEvolvingArrayType(FlowState f, List<Type> types, UnionReduction subtypeReduction)
    {
        if (f.KeepsAll)
            subtypeReduction = UnionReduction.Literal;
        if (IsEvolvingArrayTypeList(types))
            return GetEvolvingArrayType(GetUnionType([.. types.Select(GetElementTypeOfEvolvingArrayType)]));
        var result = RecombineUnknownType(GetUnionTypeEx([.. types.Select(FinalizeEvolvingArrayType)], subtypeReduction, null, null));
        if (result != f.DeclaredType && (result.Flags & f.DeclaredType!.Flags & TypeFlags.Union) != 0 && result.Types().SequenceEqual(f.DeclaredType.Types()))
            return f.DeclaredType;
        return result;
    }

    private FlowType GetTypeAtFlowLoopLabel(FlowState f, FlowNode flow)
    {
        f.RefKey ??= GetFlowReferenceKey(f);
        if (f.RefKey == NonDottedNameCacheKey)
        {
            // No cache key is generated when binding patterns are in unnarrowable situations
            return new FlowType(f.DeclaredType, false);
        }
        var key = new FlowLoopKey(flow, f.RefKey);
        // If we have previously computed the control flow type for the reference at
        // this flow loop junction, return the cached type.
        if (flowLoopCache.TryGetValue(key, out var cached))
            return new FlowType(cached, false);
        // If this flow loop junction and reference are already being processed, return
        // the union of the types computed for each branch so far, marked as incomplete.
        // It is possible to see an empty array in cases where loops are nested and the
        // back edge of the outer loop reaches an inner loop that is already being analyzed.
        // In such cases we restart the analysis of the inner loop, which will then see
        // a non-empty in-process array for the outer loop and eventually terminate because
        // the first antecedent of a loop junction is always the non-looping control flow
        // path that leads to the top.
        foreach (var loopInfo in flowLoopStack)
        {
            if (loopInfo.Key == key && loopInfo.Types.Count != 0)
                return NewFlowType(GetUnionOrEvolvingArrayType(f, loopInfo.Types, UnionReduction.Literal), true);
        }
        // Add the flow loop junction and reference to the in-process stack and analyze
        // each antecedent code path.
        var antecedentTypes = new List<Type>(4);
        var subtypeReduction = false;
        FlowType firstAntecedentType = default;
        for (var list = flow.Antecedents; list is not null; list = list.Next)
        {
            FlowType flowType;
            if (firstAntecedentType.IsNil())
            {
                // The first antecedent of a loop junction is always the non-looping control
                // flow path that leads to the top.
                firstAntecedentType = GetTypeAtFlowNode(f, list.Flow);
                flowType = firstAntecedentType;
            }
            else
            {
                // All but the first antecedent are the looping control flow paths that lead
                // back to the loop junction. We track these on the flow loop stack.
                flowLoopStack.Add(new FlowLoopInfo(key, antecedentTypes));
                var saveFlowTypeCache = flowTypeCache;
                flowTypeCache = null;
                flowType = GetTypeAtFlowNode(f, list.Flow);
                flowTypeCache = saveFlowTypeCache;
                flowLoopStack.RemoveAt(flowLoopStack.Count - 1);
                // If we see a value appear in the cache it is a sign that control flow analysis
                // was restarted and completed by checkExpressionCached. We can simply pick up
                // the resulting type and bail out.
                if (flowLoopCache.TryGetValue(key, out var restarted))
                    return new FlowType(restarted, false);
            }
            if (!antecedentTypes.Contains(flowType.Type!))
                antecedentTypes.Add(flowType.Type!);
            // If an antecedent type is not a subset of the declared type, we need to perform
            // subtype reduction. This happens when a "foreign" type is injected into the control
            // flow using the instanceof operator or a user defined type predicate.
            if (!IsTypeSubsetOf(flowType.Type!, f.InitialType!))
                subtypeReduction = true;
            // If the type at a particular antecedent path is the declared type there is no
            // reason to process more antecedents since the only possible outcome is subtypes
            // that will be removed in the final union type anyway.
            if (flowType.Type == f.DeclaredType)
                break;
        }
        // The result is incomplete if the first antecedent (the non-looping control flow path)
        // is incomplete.
        var result = GetUnionOrEvolvingArrayType(f, antecedentTypes, subtypeReduction ? UnionReduction.Subtype : UnionReduction.Literal);
        if (firstAntecedentType.Incomplete)
            return NewFlowType(result, true);
        flowLoopCache[key] = result;
        return new FlowType(result, false);
    }

    private FlowType GetTypeAtFlowArrayMutation(FlowState f, FlowNode flow)
    {
        if (f.DeclaredType == autoType || f.DeclaredType == autoArrayType)
        {
            var node = flow.Node!;
            var expr = IsCallExpression(node) ? node.Expression()!.Expression()! : node.LeftSlot!.Expression()!;
            if (IsMatchingReference(f.Reference!, GetReferenceCandidate(expr)))
            {
                var flowType = GetTypeAtFlowNode(f, flow.Antecedent!);
                if ((flowType.Type!.ObjectFlags & ObjectFlags.EvolvingArray) != 0)
                {
                    var evolvedType = flowType.Type;
                    if (IsCallExpression(node))
                    {
                        foreach (var arg in node.ArgumentsList ?? [])
                            evolvedType = AddEvolvingArrayElementType(evolvedType, arg);
                    }
                    else
                    {
                        // We must get the context free expression type so as to not recur in an uncached fashion on the LHS (which causes exponential blowup in compile time)
                        var indexType = GetContextFreeTypeOfExpression(node.LeftSlot!.ArgumentExpression()!);
                        if (IsTypeAssignableToKind(indexType, TypeFlags.NumberLike))
                            evolvedType = AddEvolvingArrayElementType(evolvedType, node.RightSlot!);
                    }
                    return NewFlowType(evolvedType, flowType.Incomplete);
                }
                return flowType;
            }
        }
        return default;
    }

    private Node? GetDiscriminantPropertyAccess(FlowState f, Node expr, Type computedType)
    {
        // As long as the computed type is a subset of the declared type, we use the full declared type to detect
        // a discriminant property. In cases where the computed type isn't a subset, e.g because of a preceding type
        // predicate narrowing, we use the actual computed type.
        if ((f.DeclaredType!.Flags & TypeFlags.Union) != 0 || (computedType.Flags & TypeFlags.Union) != 0)
        {
            var access = GetCandidateDiscriminantPropertyAccess(f, expr);
            if (access is not null && GetAccessedPropertyName(access) is { } name)
            {
                var t = computedType;
                if ((f.DeclaredType.Flags & TypeFlags.Union) != 0 && IsTypeSubsetOf(computedType, f.DeclaredType))
                    t = f.DeclaredType;
                if (IsDiscriminantProperty(t, name))
                    return access;
            }
        }
        return null;
    }

    private Node? GetCandidateDiscriminantPropertyAccess(FlowState f, Node expr)
    {
        var reference = f.Reference!;
        if (IsBindingPattern(reference) || IsFunctionExpressionOrArrowFunction(reference) || IsObjectLiteralMethod(reference))
        {
            // When the reference is a binding pattern or function or arrow expression, we are narrowing a pseudo-reference in
            // getNarrowedTypeOfSymbol. An identifier for a destructuring variable declared in the same binding pattern or
            // parameter declared in the same parameter list is a candidate.
            if (IsIdentifier(expr))
            {
                var symbol = GetResolvedSymbol(expr);
                var declaration = GetExportSymbolOfValueSymbolIfExported(symbol)!.ValueDeclaration;
                if (declaration is not null && (IsBindingElement(declaration) || IsParameterDeclaration(declaration)) && reference == declaration.Parent &&
                    declaration.Initializer() is null && declaration.DotDotDotTokenSlot is null)
                    return declaration;
            }
        }
        else if (IsAccessExpression(expr))
        {
            // An access expression is a candidate if the reference matches the left hand expression.
            if (IsMatchingReference(reference, expr.Expression()!))
                return expr;
        }
        else if (IsIdentifier(expr))
        {
            var symbol = GetResolvedSymbol(expr);
            if (IsConstantVariable(symbol))
            {
                var declaration = symbol.ValueDeclaration!;
                var initializer = GetCandidateVariableDeclarationInitializer(declaration);
                // Given 'const x = obj.kind', allow 'x' as an alias for 'obj.kind'
                if (initializer is not null && IsAccessExpression(initializer) && IsMatchingReference(reference, initializer.Expression()!))
                    return initializer;
                // Given 'const { kind: x } = obj', allow 'x' as an alias for 'obj.kind'
                if (IsBindingElement(declaration) && declaration.Initializer() is null)
                {
                    initializer = GetCandidateVariableDeclarationInitializer(declaration.Parent!.Parent!);
                    if (initializer is not null && (IsIdentifier(initializer) || IsAccessExpression(initializer)) && IsMatchingReference(reference, initializer))
                        return declaration;
                }
            }
        }
        return null;
    }

    private static Node? GetCandidateVariableDeclarationInitializer(Node node)
    {
        if (IsVariableDeclaration(node) && node.Type() is null && node.Initializer() is { } initializer)
            return SkipParentheses(initializer);
        return null;
    }

    // An evolving array type tracks the element types that have so far been seen in an
    // 'x.push(value)' or 'x[n] = value' operation along the control flow graph. Evolving
    // array types are ultimately converted into manifest array types (using getFinalArrayType)
    // and never escape the getFlowTypeOfReference function.
    private Type GetEvolvingArrayType(Type elementType)
    {
        var key = (CachedTypeKind.EvolvingArrayType, elementType.Id);
        if (!cachedTypes.TryGetValue(key, out var result))
        {
            result = NewObjectType(ObjectFlags.EvolvingArray, null);
            result.AsEvolvingArrayType().ElementType = elementType;
            cachedTypes[key] = result;
        }
        return result;
    }

    private Type GetElementTypeOfEvolvingArrayType(Type t) =>
        (t.ObjectFlags & ObjectFlags.EvolvingArray) != 0 ? t.AsEvolvingArrayType().ElementType : NeverType;

    private static bool IsEvolvingArrayTypeList(List<Type> types)
    {
        var hasEvolvingArrayType = false;
        foreach (var t in types)
        {
            if ((t.Flags & TypeFlags.Never) == 0)
            {
                if ((t.ObjectFlags & ObjectFlags.EvolvingArray) == 0)
                    return false;
                hasEvolvingArrayType = true;
            }
        }
        return hasEvolvingArrayType;
    }

    // Return true if the given node is 'x' in an 'x.length', x.push(value)', 'x.unshift(value)' or
    // 'x[n] = value' operation, where 'n' is an expression of type any, undefined, or a number-like type.
    private bool IsEvolvingArrayOperationTarget(Node node)
    {
        var root = GetReferenceRoot(node);
        var parent = root.Parent!;
        var isLengthPushOrUnshift = IsPropertyAccessExpression(parent) && (parent.Name()!.Text == "length" ||
            IsCallExpression(parent.Parent) && IsIdentifier(parent.Name()) && IsPushOrUnshiftIdentifier(parent.Name()!));
        var isElementAssignment = IsElementAccessExpression(parent) && parent.Expression() == root &&
            IsBinaryExpression(parent.Parent) && parent.Parent!.OperatorTokenSlot!.Kind == Kind.EqualsToken &&
            parent.Parent.LeftSlot == parent && !IsAssignmentTarget(parent.Parent) &&
            IsTypeAssignableToKind(GetTypeOfExpression(parent.ArgumentExpression()!), TypeFlags.NumberLike);
        return isLengthPushOrUnshift || isElementAssignment;
    }

    // When adding evolving array element types we do not perform subtype reduction. Instead,
    // we defer subtype reduction until the evolving array type is finalized into a manifest
    // array type.
    private Type AddEvolvingArrayElementType(Type evolvingArrayType, Node node)
    {
        var newElementType = GetRegularTypeOfObjectLiteral(GetBaseTypeOfLiteralType(GetContextFreeTypeOfExpression(node)));
        var elementType = evolvingArrayType.AsEvolvingArrayType().ElementType;
        if (IsTypeSubsetOf(newElementType, elementType))
            return evolvingArrayType;
        return GetEvolvingArrayType(GetUnionType([elementType, newElementType]));
    }

    internal bool IsAutoArray(Type type) => type == autoArrayType;
    private Type FinalizeEvolvingArrayType(Type t) =>
        (t.ObjectFlags & ObjectFlags.EvolvingArray) != 0 ? GetFinalArrayType(t.AsEvolvingArrayType()) : t;

    private Type GetFinalArrayType(EvolvingArrayType t) =>
        t.FinalArrayType ??= CreateFinalArrayType(t.ElementType);

    private Type CreateFinalArrayType(Type elementType)
    {
        if ((elementType.Flags & TypeFlags.Never) != 0)
            return autoArrayType;
        // The objects of one array share a layout, as the elements of a literal do (Profile/Checker.EvolvingLets.cs).
        if ((elementType.Flags & TypeFlags.Union) != 0)
            return CreateArrayType(Opened(GetWidenedType(GetUnionTypeEx(elementType.Types(), UnionReduction.Subtype, null, null))));
        return CreateArrayType(elementType);
    }

    private void ReportFlowControlError(Node node)
    {
        var block = FindAncestor(node, IsFunctionOrModuleBlock);
        flowCutoffBlock = block;
        var file = GetSourceFileOfNode(node);
        var position = block?.Statements() is [var first, ..] ? first.Pos : node.Pos;
        var (start, end) = ErrorRanges.GetRangeOfTokenAtPosition(file, position);
        AddDiagnostic(CheckerDiagnostic.Create(file, start, end,
            Diagnostic.The_containing_function_or_module_body_is_too_large_for_control_flow_analysis));
    }

    private bool IsMatchingReference(Node source, Node target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (target.Kind)
        {
            case Kind.ParenthesizedExpression:
            case Kind.NonNullExpression:
                return IsMatchingReference(source, target.Expression()!);
            case Kind.BinaryExpression:
                return IsAssignmentExpression(target, false) && IsMatchingReference(source, target.LeftSlot!) ||
                    IsBinaryExpression(target) && target.OperatorTokenSlot!.Kind == Kind.CommaToken && IsMatchingReference(source, target.RightSlot!);
        }
        switch (source.Kind)
        {
            case Kind.MetaProperty:
                return target.Kind == Kind.MetaProperty && source.OperatorKind == target.OperatorKind && source.Name()!.Text == target.Name()!.Text;
            case Kind.Identifier:
            case Kind.PrivateIdentifier:
                if (IsThisInTypeQuery(source))
                    return target.Kind == Kind.ThisKeyword;
                if (IsIdentifier(target))
                    return GetResolvedSymbol(source) == GetResolvedSymbol(target);
                if (IsVariableDeclaration(target) || IsBindingElement(target))
                {
                    // A declaration's symbol is named by its identifier, so a reference with a
                    // different name cannot resolve to it. Checking names first avoids loading
                    // the symbols of every unrelated declaration seen while walking flow nodes.
                    if (target.Name() is { } name && IsIdentifier(name) && name.Text != source.Text)
                        return false;
                    return GetExportSymbolOfValueSymbolIfExported(GetResolvedSymbol(source)) == GetSymbolOfDeclaration(target);
                }
                return false;
            case Kind.ThisKeyword:
                return target.Kind == Kind.ThisKeyword;
            case Kind.SuperKeyword:
                return target.Kind == Kind.SuperKeyword;
            case Kind.NonNullExpression:
            case Kind.ParenthesizedExpression:
            case Kind.SatisfiesExpression:
                return IsMatchingReference(source.Expression()!, target);
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
                if (!IsAccessExpression(target))
                    return false;
                if (GetAccessedPropertyName(source) is { } sourcePropertyName && GetAccessedPropertyName(target) is { } targetPropertyName)
                    return targetPropertyName == sourcePropertyName && IsMatchingReference(source.Expression()!, target.Expression()!);
                if (IsElementAccessExpression(source) && IsElementAccessExpression(target))
                {
                    var sourceArg = source.ArgumentExpression()!;
                    var targetArg = target.ArgumentExpression()!;
                    if (IsIdentifier(sourceArg) && IsIdentifier(targetArg))
                    {
                        var symbol = GetResolvedSymbol(sourceArg);
                        if (symbol == GetResolvedSymbol(targetArg) && (IsConstantVariable(symbol) || IsParameterOrMutableLocalVariable(symbol) && !IsSymbolAssigned(symbol)))
                            return IsMatchingReference(source.Expression()!, target.Expression()!);
                    }
                }
                break;
            case Kind.QualifiedName:
                if (IsAccessExpression(target) && GetAccessedPropertyName(target) is { } targetName)
                    return source.RightSlot!.Text == targetName && IsMatchingReference(source.LeftSlot!, target.Expression()!);
                break;
            case Kind.BinaryExpression:
                return IsBinaryExpression(source) && source.OperatorTokenSlot!.Kind == Kind.CommaToken && IsMatchingReference(source.RightSlot!, target);
        }
        return false;
    }

    // Return the flow cache key for a "dotted name" (i.e. a sequence of identifiers
    // separated by dots). The key consists of the id of the symbol referenced by the
    // leftmost identifier followed by zero or more property names separated by dots.
    // The result is NonDottedNameCacheKey if the reference isn't a dotted name.
    private string GetFlowReferenceKey(FlowState f)
    {
        var b = new StringBuilder();
        if (WriteFlowCacheKey(b, f.Reference!, f.DeclaredType!, f.InitialType!, f.FlowContainer))
        {
            if (f.KeepsAll)
                b.Append("all ");
            return f.Language is null && !f.IgnoresGuards ? b.ToString() : b.Append(f.IgnoresGuards ? "proved n" : "held n").Append(f.Reference!.Id).ToString();
        }
        return NonDottedNameCacheKey; // Reference isn't a dotted name
    }

    // keyBuilder's writeSymbol, writeType and writeNode write ids; here each is a tag and a number.
    private bool WriteFlowCacheKey(StringBuilder b, Node node, Type declaredType, Type initialType, Node? flowContainer)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.Identifier:
            case Kind.ThisKeyword:
                if (node.Kind == Kind.Identifier && !IsThisInTypeQuery(node))
                {
                    var symbol = GetResolvedSymbol(node);
                    if (symbol == unknownSymbol)
                        return false;
                    b.Append('s').Append(symbol.Id).Append(' ');
                }
                b.Append(':');
                b.Append('t').Append(declaredType.Id).Append(' ');
                if (initialType != declaredType)
                {
                    b.Append('=');
                    b.Append('t').Append(initialType.Id).Append(' ');
                }
                if (flowContainer is not null)
                {
                    b.Append('@');
                    b.Append('n').Append(flowContainer.Id).Append(' ');
                }
                return true;
            case Kind.NonNullExpression:
            case Kind.ParenthesizedExpression:
                return WriteFlowCacheKey(b, node.Expression()!, declaredType, initialType, flowContainer);
            case Kind.QualifiedName:
                if (!WriteFlowCacheKey(b, node.LeftSlot!, declaredType, initialType, flowContainer))
                    return false;
                b.Append('.');
                b.Append(node.RightSlot!.Text);
                return true;
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
                if (GetAccessedPropertyName(node) is { } propName)
                {
                    if (!WriteFlowCacheKey(b, node.Expression()!, declaredType, initialType, flowContainer))
                        return false;
                    b.Append('.');
                    b.Append(propName);
                    return true;
                }
                if (IsElementAccessExpression(node) && IsIdentifier(node.ArgumentExpression()))
                {
                    var symbol = GetResolvedSymbol(node.ArgumentExpression()!);
                    if (IsConstantVariable(symbol) || IsParameterOrMutableLocalVariable(symbol) && !IsSymbolAssigned(symbol))
                    {
                        if (!WriteFlowCacheKey(b, node.Expression()!, declaredType, initialType, flowContainer))
                            return false;
                        b.Append(".@");
                        b.Append('s').Append(symbol.Id).Append(' ');
                        return true;
                    }
                }
                break;
            case Kind.ObjectBindingPattern:
            case Kind.ArrayBindingPattern:
            case Kind.FunctionDeclaration:
            case Kind.FunctionExpression:
            case Kind.ArrowFunction:
            case Kind.MethodDeclaration:
                b.Append('n').Append(node.Id).Append(' ');
                b.Append('#');
                b.Append('t').Append(declaredType.Id).Append(' ');
                return true;
        }
        return false;
    }

    // getAccessedPropertyName: the (name, ok) pair upstream returns is a string, or null when not ok.
    private string? GetAccessedPropertyName(Node access)
    {
        if (IsPropertyAccessExpression(access))
            return access.Name()!.Text;
        if (IsElementAccessExpression(access))
            return TryGetElementAccessExpressionName(access);
        if (IsBindingElement(access))
            return GetDestructuringPropertyName(access);
        if (IsParameterDeclaration(access))
            return JsNumber.ToString(IndexOfNode(access.Parent!.Parameters(), access));
        return null;
    }

    private static int IndexOfNode(IReadOnlyList<Node> nodes, Node node)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            if (nodes[i] == node)
                return i;
        }
        return -1;
    }

    private string? TryGetElementAccessExpressionName(Node node)
    {
        var argumentExpression = node.ArgumentExpression()!;
        if (IsStringOrNumericLiteralLike(argumentExpression))
            return argumentExpression.Text;
        if (IsEntityNameExpression(argumentExpression))
            return TryGetNameFromEntityNameExpression(argumentExpression);
        return null;
    }

    private string? TryGetNameFromEntityNameExpression(Node node)
    {
        var symbol = ResolveEntityName(node, SymbolFlags.Value, true, false, null);
        if (symbol is null || !(IsConstantVariable(symbol) || (symbol.Flags & SymbolFlags.EnumMember) != 0))
            return null;
        var declaration = symbol.ValueDeclaration;
        if (declaration is null)
            return null;
        var t = TryGetTypeFromTypeNode(declaration);
        if (t is not null && TryGetNameFromType(t, out var name))
            return name;
        // We exclude binding elements because their initializers don't solely determine their types and resolving
        // full types can cause circularities (see https://github.com/microsoft/TypeScript/issues/63192).
        if (HasOnlyExpressionInitializer(declaration) && !IsBindingElement(declaration) && IsBlockScopedNameDeclaredBeforeUse(declaration, node))
        {
            if (declaration.Initializer() is { } initializer)
                return TryGetNameFromType(GetTypeOfExpression(initializer), out var initializerName) ? initializerName : null;
            if (declaration.Kind == Kind.EnumMember)
                return TryGetTextOfPropertyName(declaration.Name()!);
        }
        return null;
    }

    private string? GetDestructuringPropertyName(Node node)
    {
        var parent = node.Parent!;
        if (IsBindingElement(node) && IsObjectBindingPattern(parent))
            return GetLiteralPropertyNameText(node.PropertyName() ?? node.Name()!);
        if (node.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment)
            return GetLiteralPropertyNameText(node.Name()!);
        if (parent.Kind is Kind.ArrayLiteralExpression or Kind.ArrayBindingPattern)
            return JsNumber.ToString(IndexOfNode(parent.ElementsList ?? [], node));
        return null;
    }

    private string? GetLiteralPropertyNameText(Node name)
    {
        var t = GetLiteralTypeFromPropertyName(name);
        if ((t.Flags & TypeFlags.StringLiteral) != 0)
            return GetStringLiteralValue(t);
        if ((t.Flags & TypeFlags.NumberLiteral) != 0)
            return JsNumber.ToString(GetNumberLiteralValue(t));
        return null;
    }

    private bool IsConstantReference(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ThisKeyword:
                return true;
            case Kind.Identifier:
                if (!IsThisInTypeQuery(node))
                {
                    var symbol = GetResolvedSymbol(node);
                    return IsConstantVariable(symbol) || IsParameterOrMutableLocalVariable(symbol) && !IsSymbolAssigned(symbol) ||
                        symbol.ValueDeclaration is not null && IsFunctionExpression(symbol.ValueDeclaration);
                }
                break;
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
                // The resolvedSymbol property is initialized by checkPropertyAccess or checkElementAccess before we get here.
                if (IsConstantReference(node.Expression()!))
                {
                    var symbol = GetResolvedSymbolOrNil(node);
                    if (symbol is not null)
                        return IsReadonlySymbol(symbol);
                }
                break;
            case Kind.ObjectBindingPattern:
            case Kind.ArrayBindingPattern:
                var rootDeclaration = GetRootDeclaration(node.Parent!);
                if (IsParameterDeclaration(rootDeclaration) || IsVariableDeclaration(rootDeclaration) && rootDeclaration.Parent!.Kind == Kind.CatchClause)
                    return !IsSomeSymbolAssigned(rootDeclaration);
                return IsVariableDeclaration(rootDeclaration) && IsVarConstLike(rootDeclaration);
        }
        return false;
    }

    private bool ContainsMatchingReference(Node source, Node target)
    {
        while (IsAccessExpression(source))
        {
            source = source.Expression()!;
            if (IsMatchingReference(source, target))
                return true;
        }
        return false;
    }

    private bool OptionalChainContainsReference(Node source, Node target)
    {
        while (IsOptionalChain(source))
        {
            source = source.Expression()!;
            if (IsMatchingReference(source, target))
                return true;
        }
        return false;
    }

    private static Node GetReferenceCandidate(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ParenthesizedExpression:
                return GetReferenceCandidate(node.Expression()!);
            case Kind.BinaryExpression:
                switch (node.OperatorTokenSlot!.Kind)
                {
                    case Kind.EqualsToken:
                    case Kind.BarBarEqualsToken:
                    case Kind.AmpersandAmpersandEqualsToken:
                    case Kind.QuestionQuestionEqualsToken:
                        return GetReferenceCandidate(node.LeftSlot!);
                    case Kind.CommaToken:
                        return GetReferenceCandidate(node.RightSlot!);
                }
                break;
        }
        return node;
    }

    private static Node GetReferenceRoot(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parent = node.Parent!;
        if (IsParenthesizedExpression(parent) ||
            IsBinaryExpression(parent) && parent.OperatorTokenSlot!.Kind == Kind.EqualsToken && parent.LeftSlot == node ||
            IsBinaryExpression(parent) && parent.OperatorTokenSlot!.Kind == Kind.CommaToken && parent.RightSlot == node)
            return GetReferenceRoot(parent);
        return node;
    }

    private bool HasMatchingArgument(Node expression, Node reference)
    {
        foreach (var argument in expression.ArgumentsList ?? [])
        {
            if (IsOrContainsMatchingReference(reference, argument) || OptionalChainContainsReference(argument, reference))
                return true;
        }
        if (IsPropertyAccessExpression(expression.Expression()) && IsOrContainsMatchingReference(reference, expression.Expression()!.Expression()!))
            return true;
        return false;
    }

    private bool IsOrContainsMatchingReference(Node source, Node target) =>
        IsMatchingReference(source, target) || ContainsMatchingReference(source, target);

    // Return a new type in which occurrences of the string, number and bigint primitives and placeholder template
    // literal types in typeWithPrimitives have been replaced with occurrences of compatible and more specific types
    // from typeWithLiterals. This is essentially a limited form of intersection between the two types. We avoid a
    // true intersection because it is more costly and, when applied to union types, generates a large number of
    // types we don't actually care about.
    private Type ReplacePrimitivesWithLiterals(Type typeWithPrimitives, Type typeWithLiterals)
    {
        if (MaybeTypeOfKind(typeWithPrimitives, TypeFlags.String | TypeFlags.TemplateLiteral | TypeFlags.Number | TypeFlags.BigInt) &&
            MaybeTypeOfKind(typeWithLiterals, TypeFlags.StringLiteral | TypeFlags.TemplateLiteral | TypeFlags.StringMapping | TypeFlags.NumberLiteral | TypeFlags.BigIntLiteral))
        {
            return MapType(typeWithPrimitives, t =>
            {
                if ((t.Flags & TypeFlags.String) != 0)
                    return ExtractTypesOfKind(typeWithLiterals, TypeFlags.String | TypeFlags.StringLiteral | TypeFlags.TemplateLiteral | TypeFlags.StringMapping);
                if (IsPatternLiteralType(t) && !MaybeTypeOfKind(typeWithLiterals, TypeFlags.String | TypeFlags.TemplateLiteral | TypeFlags.StringMapping))
                    return ExtractTypesOfKind(typeWithLiterals, TypeFlags.StringLiteral);
                if ((t.Flags & TypeFlags.Number) != 0)
                    return ExtractTypesOfKind(typeWithLiterals, TypeFlags.Number | TypeFlags.NumberLiteral);
                if ((t.Flags & TypeFlags.BigInt) != 0)
                    return ExtractTypesOfKind(typeWithLiterals, TypeFlags.BigInt | TypeFlags.BigIntLiteral);
                return t;
            })!;
        }
        return typeWithPrimitives;
    }

    private static bool IsCoercibleUnderDoubleEquals(Type source, Type target) =>
        (source.Flags & (TypeFlags.Number | TypeFlags.String | TypeFlags.BooleanLiteral)) != 0 &&
        (target.Flags & (TypeFlags.Number | TypeFlags.String | TypeFlags.Boolean)) != 0;

    private bool IsExhaustiveSwitchStatement(Node node)
    {
        var links = SwitchStatementLinksOf(node);
        if (links.ExhaustiveState == ExhaustiveState.Unknown)
        {
            // Indicate resolution is in process
            links.ExhaustiveState = ExhaustiveState.Computing;
            var isExhaustive = ComputeExhaustiveSwitchStatement(node);
            if (links.ExhaustiveState == ExhaustiveState.Computing)
                links.ExhaustiveState = isExhaustive ? ExhaustiveState.True : ExhaustiveState.False;
        }
        else if (links.ExhaustiveState == ExhaustiveState.Computing)
        {
            // Resolve circularity to false
            links.ExhaustiveState = ExhaustiveState.False;
        }
        return links.ExhaustiveState == ExhaustiveState.True;
    }

    private bool ComputeExhaustiveSwitchStatement(Node node)
    {
        if (IsTypeOfExpression(node.Expression()))
        {
            var witnesses = GetSwitchClauseTypeOfWitnesses(node);
            if (witnesses is null)
                return false;
            var operandConstraint = GetBaseConstraintOrType(CheckExpressionCached(node.Expression()!.Expression()!));
            // Get the not-equal flags for all handled cases.
            var notEqualFacts = GetNotEqualFactsFromTypeofSwitch(0, 0, witnesses);
            if ((operandConstraint.Flags & TypeFlags.AnyOrUnknown) != 0)
            {
                // We special case the top types to be exhaustive when all cases are handled.
                return (TypeFacts.AllTypeofNE & notEqualFacts) == TypeFacts.AllTypeofNE;
            }
            // A missing not-equal flag indicates that the type wasn't handled by some case.
            return !SomeType(operandConstraint, t => GetTypeFacts(t, notEqualFacts) == notEqualFacts);
        }
        var type = GetBaseConstraintOrType(CheckExpressionCached(node.Expression()!));
        if (!IsLiteralType(type))
            return false;
        var switchTypes = GetSwitchClauseTypes(node);
        if (switchTypes.Count == 0 || switchTypes.Any(IsNeitherUnitTypeNorNever))
            return false;
        return EachTypeContainedIn(MapType(type, GetRegularTypeOfLiteralType)!, switchTypes);
    }

    private static bool EachTypeContainedIn(Type source, List<Type> types)
    {
        if ((source.Flags & TypeFlags.Union) != 0)
            return !source.Types().Any(t => !types.Contains(t));
        return types.Contains(source);
    }

    // Get the type names from all cases in a switch on `typeof`. The default clause and/or duplicate type names are
    // represented as empty strings. Return null if one or more case clause expressions are not string literals.
    private List<string>? GetSwitchClauseTypeOfWitnesses(Node node)
    {
        var links = SwitchStatementLinksOf(node);
        if (!links.WitnessesComputed)
        {
            var clauses = node.BodySlot!.ClausesList ?? [];
            List<string>? witnesses = [.. Enumerable.Repeat("", clauses.Count)];
            for (var i = 0; i < clauses.Count; i++)
            {
                var clause = clauses[i];
                if (clause.Kind == Kind.CaseClause)
                {
                    if (!IsStringLiteralLike(clause.Expression()!))
                    {
                        witnesses = null;
                        break;
                    }
                    var text = clause.Expression()!.Text;
                    if (!witnesses.Contains(text))
                        witnesses[i] = text;
                }
            }
            links.Witnesses = witnesses;
            links.WitnessesComputed = true;
        }
        return links.Witnesses;
    }

    // Return the combined not-equal type facts for all cases except those between the start and end indices.
    private static TypeFacts GetNotEqualFactsFromTypeofSwitch(int start, int end, List<string> witnesses)
    {
        var facts = TypeFacts.None;
        for (var i = 0; i < witnesses.Count; i++)
        {
            var witness = witnesses[i];
            if ((i < start || i >= end) && witness != "")
            {
                if (!TypeofNEFacts.TryGetValue(witness, out var f))
                    f = TypeFacts.TypeofNEHostObject;
                facts |= f;
            }
        }
        return facts;
    }

    private List<Type> GetSwitchClauseTypes(Node node)
    {
        var links = SwitchStatementLinksOf(node);
        if (!links.SwitchTypesComputed)
        {
            var clauses = node.BodySlot!.ClausesList ?? [];
            var types = new List<Type>(clauses.Count);
            foreach (var clause in clauses)
                types.Add(GetTypeOfSwitchClause(clause));
            links.SwitchTypes = types;
            links.SwitchTypesComputed = true;
        }
        return links.SwitchTypes!;
    }

    private Type GetTypeOfSwitchClause(Node clause)
    {
        if (clause.Kind == Kind.CaseClause)
            return GetRegularTypeOfLiteralType(GetTypeOfExpression(clause.Expression()!));
        return NeverType;
    }

    private Signature? GetEffectsSignature(Node node)
    {
        var links = SignatureLinksOf(node);
        var signature = links.EffectsSignature;
        if (signature is null)
        {
            // A call expression parented by an expression statement is a potential assertion. Other call
            // expressions are potential type predicate function calls. In order to avoid triggering
            // circularities in control flow analysis, we use getTypeOfDottedName when resolving the call
            // target expression of an assertion.
            Type? funcType = null;
            if (IsBinaryExpression(node))
            {
                var rightType = CheckNonNullExpression(node.RightSlot!);
                funcType = GetSymbolHasInstanceMethodOfObjectType(rightType);
            }
            else if (node.Parent!.Kind == Kind.ExpressionStatement)
            {
                funcType = GetTypeOfDottedName(node.Expression()!, null);
            }
            else if (node.Expression()!.Kind != Kind.SuperKeyword)
            {
                if (IsOptionalChain(node))
                    funcType = CheckNonNullType(GetOptionalExpressionType(CheckExpression(node.Expression()!), node.Expression()!), node.Expression()!);
                else
                    funcType = CheckNonNullExpression(node.Expression()!);
            }
            var apparentType = funcType is not null ? GetApparentType(funcType) : null;
            var signatures = GetSignaturesOfType(apparentType ?? UnknownType, SignatureKind.Call);
            if (signatures.Count == 1 && signatures[0].TypeParameters is not { Count: > 0 })
                signature = signatures[0];
            else if (signatures.Any(HasTypePredicateOrNeverReturnType))
                signature = GetResolvedSignature(node, CheckMode.Normal);
            if (!(signature is not null && HasTypePredicateOrNeverReturnType(signature)))
                signature = unknownSignature;
            links.EffectsSignature = signature;
        }
        if (signature == unknownSignature)
            return null;
        return signature;
    }

    // Get the type of the `[Symbol.hasInstance]` method of an object type.
    private Type? GetSymbolHasInstanceMethodOfObjectType(Type t)
    {
        var hasInstancePropertyName = GetPropertyNameForKnownSymbolName("hasInstance");
        if (hasInstancePropertyName is not null && AllTypesAssignableToKind(t, TypeFlags.NonPrimitive))
        {
            var hasInstanceProperty = GetPropertyOfType(t, hasInstancePropertyName);
            if (hasInstanceProperty is not null)
            {
                var hasInstancePropertyType = GetTypeOfSymbol(hasInstanceProperty);
                if (GetSignaturesOfType(hasInstancePropertyType, SignatureKind.Call).Count != 0)
                    return hasInstancePropertyType;
            }
        }
        return null;
    }

    // We require the dotted function name in an assertion expression to be comprised of identifiers
    // that reference function, method, class or value module symbols; or variable, property or
    // parameter symbols with declarations that have explicit type annotations. Such references are
    // resolvable with no possibility of triggering circularities in control flow analysis.
    private Type? GetTypeOfDottedName(Node node, CheckerDiagnostic? diagnostic)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((node.Flags & NodeFlags.InWithStatement) == 0)
        {
            switch (node.Kind)
            {
                case Kind.Identifier:
                {
                    var symbol = GetExportSymbolOfValueSymbolIfExported(GetResolvedSymbol(node))!;
                    return GetExplicitTypeOfSymbol(symbol, diagnostic);
                }
                case Kind.ThisKeyword:
                    return GetExplicitThisType(node);
                case Kind.SuperKeyword:
                    return CheckSuperExpression(node);
                case Kind.PropertyAccessExpression:
                {
                    var t = GetTypeOfDottedName(node.Expression()!, diagnostic);
                    if (t is not null)
                    {
                        var name = node.Name()!;
                        Symbol? prop = null;
                        if (IsPrivateIdentifier(name))
                        {
                            if (t.Symbol is not null)
                                prop = GetPropertyOfType(t, Binding.Binder.GetSymbolNameForPrivateIdentifier(t.Symbol, name.Text));
                        }
                        else
                        {
                            prop = GetPropertyOfType(t, name.Text);
                        }
                        if (prop is not null)
                            return GetExplicitTypeOfSymbol(prop, diagnostic);
                    }
                    break;
                }
                case Kind.ParenthesizedExpression:
                    return GetTypeOfDottedName(node.Expression()!, diagnostic);
            }
        }
        return null;
    }

    private Type? GetExplicitTypeOfSymbol(Symbol symbol, CheckerDiagnostic? diagnostic)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        symbol = ResolveSymbol(symbol)!;
        if (!resolvingExplicitTypeOfSymbol.Add(symbol))
            return null;
        try
        {
            if ((symbol.Flags & (SymbolFlags.Function | SymbolFlags.Method | SymbolFlags.Class | SymbolFlags.ValueModule)) != 0)
                return GetTypeOfSymbol(symbol);
            if ((symbol.Flags & (SymbolFlags.Variable | SymbolFlags.Property)) != 0)
            {
                if ((GetCheckFlags(symbol) & CheckFlags.Mapped) != 0)
                {
                    var origin = MappedSymbolLinksOf(symbol).SyntheticOrigin;
                    if (origin is not null && GetExplicitTypeOfSymbol(origin, diagnostic) is not null)
                        return GetTypeOfSymbol(symbol);
                }
                var declaration = symbol.ValueDeclaration;
                if (declaration is not null)
                {
                    if (IsDeclarationWithExplicitTypeAnnotation(declaration))
                        return GetTypeOfSymbol(symbol);
                    if (IsVariableDeclaration(declaration) && declaration.Parent!.Parent!.Kind == Kind.ForOfStatement)
                    {
                        var statement = declaration.Parent.Parent;
                        var expressionType = GetTypeOfDottedName(statement.Expression()!, null);
                        if (expressionType is not null)
                        {
                            // The adapter keeps a for-await's `await` as the statement's first child.
                            var use = statement.Children.Count > 0 && statement.Children[0].Kind == Kind.AwaitKeyword ? IterationUse.ForAwaitOf : IterationUse.ForOf;
                            return CheckIteratedTypeOrElementType(use, expressionType, UndefinedType, null);
                        }
                    }
                    diagnostic?.AddRelatedInfo(NewDiagnosticForNode(declaration,
                        Diagnostic.X_0_needs_an_explicit_type_annotation, SymbolToString(symbol)));
                }
            }
            return null;
        }
        finally
        {
            resolvingExplicitTypeOfSymbol.Remove(symbol);
        }
    }

    private static bool IsDeclarationWithExplicitTypeAnnotation(Node node) =>
        node.Kind is Kind.VariableDeclaration or Kind.PropertyDeclaration or Kind.PropertySignature or Kind.Parameter && node.Type() is not null ||
        IsExpandoPropertyFunctionWithReturnTypeAnnotation(node);

    private static bool IsExpandoPropertyFunctionWithReturnTypeAnnotation(Node node) =>
        IsBinaryExpression(node) && node.RightSlot is { } expr && IsFunctionLike(expr) && expr.Type() is not null;

    private bool HasTypePredicateOrNeverReturnType(Signature sig) =>
        GetTypePredicateOfSignature(sig) is not null ||
        sig.Declaration is not null && ((GetReturnTypeFromAnnotation(sig.Declaration) ?? UnknownType).Flags & TypeFlags.Never) != 0;

    private Type? GetExplicitThisType(Node node)
    {
        var container = GetThisContainer(node, false, false);
        if (IsFunctionLike(container))
        {
            var signature = GetSignatureFromDeclaration(container);
            if (signature.ThisParameter is not null)
                return GetExplicitTypeOfSymbol(signature.ThisParameter, null);
        }
        if (container.Parent is not null && IsClassLike(container.Parent))
        {
            var symbol = GetSymbolOfDeclaration(container.Parent)!;
            if (IsStatic(container))
                return GetTypeOfSymbol(symbol);
            return GetDeclaredTypeOfSymbol(symbol).AsInterfaceType()!.ThisType;
        }
        return null;
    }

    private Type GetInitialType(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return node.Kind switch
        {
            Kind.VariableDeclaration => GetInitialTypeOfVariableDeclaration(node),
            Kind.BindingElement => GetInitialTypeOfBindingElement(node),
            _ => throw new InvalidOperationException("Unhandled case in getInitialType"),
        };
    }

    private Type GetInitialTypeOfVariableDeclaration(Node node)
    {
        if (node.Initializer() is { } initializer)
            return GetTypeOfInitializer(initializer);
        if (node.Parent!.Parent!.Kind == Kind.ForInStatement)
            return StringType;
        if (node.Parent.Parent.Kind == Kind.ForOfStatement)
            return CheckRightHandSideOfForOf(node.Parent.Parent);
        return ErrorType;
    }

    private Type GetInitialTypeOfBindingElement(Node node)
    {
        var pattern = node.Parent!;
        var parentType = GetInitialType(pattern.Parent!);
        Type t;
        if (IsObjectBindingPattern(pattern))
            t = GetTypeOfDestructuredProperty(parentType, node.PropertyName() ?? node.Name()!);
        else if (node.DotDotDotTokenSlot is null)
            t = GetTypeOfDestructuredArrayElement(parentType, IndexOfNode(pattern.ElementsList ?? [], node));
        else
            t = GetTypeOfDestructuredSpreadExpression(parentType);
        return GetTypeWithDefault(t, node.Initializer());
    }

    internal Type GetAssignedType(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parent = node.Parent!;
        switch (parent.Kind)
        {
            case Kind.ForInStatement:
                return StringType;
            case Kind.ForOfStatement:
                return CheckRightHandSideOfForOf(parent);
            case Kind.BinaryExpression:
                return GetAssignedTypeOfBinaryExpression(parent);
            case Kind.DeleteExpression:
                return UndefinedType;
            case Kind.ArrayLiteralExpression:
                return GetAssignedTypeOfArrayLiteralElement(parent, node);
            case Kind.SpreadElement:
                return GetAssignedTypeOfSpreadExpression(parent);
            case Kind.PropertyAssignment:
                return GetAssignedTypeOfPropertyAssignment(parent);
            case Kind.ShorthandPropertyAssignment:
                return GetAssignedTypeOfShorthandPropertyAssignment(parent);
        }
        return ErrorType;
    }

    private Type GetAssignedTypeOfBinaryExpression(Node node)
    {
        var isDestructuringDefaultAssignment = node.Parent!.Kind == Kind.ArrayLiteralExpression && IsDestructuringAssignmentTarget(node.Parent) ||
            node.Parent.Kind == Kind.PropertyAssignment && IsDestructuringAssignmentTarget(node.Parent.Parent!);
        if (isDestructuringDefaultAssignment)
            return GetTypeWithDefault(GetAssignedType(node), node.RightSlot);
        return GetTypeOfExpression(node.RightSlot!);
    }

    private Type GetAssignedTypeOfArrayLiteralElement(Node node, Node element) =>
        GetTypeOfDestructuredArrayElement(GetAssignedType(node), IndexOfNode(node.ElementsList ?? [], element));

    internal Type GetTypeOfDestructuredArrayElement(Type t, int index)
    {
        if (EveryType(t, IsTupleLikeType) && GetTupleElementType(t, index) is { } tupleElementType)
            return tupleElementType;
        if (CheckIteratedTypeOrElementType(IterationUse.Destructuring, t, UndefinedType, null) is { } elementType)
            return IncludeUndefinedInIndexSignature(elementType)!;
        return ErrorType;
    }

    private Type? IncludeUndefinedInIndexSignature(Type? t)
    {
        if (t is null)
            return null;
        if (compilerOptions.NoUncheckedIndexedAccess)
            return GetUnionType([t, missingType]);
        return t;
    }

    private Type GetAssignedTypeOfSpreadExpression(Node node) =>
        GetTypeOfDestructuredSpreadExpression(GetAssignedType(node.Parent!));

    private Type GetTypeOfDestructuredSpreadExpression(Type t) =>
        CreateArrayType(CheckIteratedTypeOrElementType(IterationUse.Destructuring, t, UndefinedType, null) ?? ErrorType);

    private Type GetAssignedTypeOfPropertyAssignment(Node node) =>
        GetTypeOfDestructuredProperty(GetAssignedType(node.Parent!), node.Name()!);

    internal Type GetTypeOfDestructuredProperty(Type t, Node name)
    {
        var nameType = GetLiteralTypeFromPropertyName(name);
        if (!IsTypeUsableAsPropertyName(nameType))
            return ErrorType;
        var text = GetPropertyNameFromType(nameType);
        if (GetTypeOfPropertyOfType(t, text) is { } propType)
            return propType;
        if (GetApplicableIndexInfoForName(t, text) is { } indexInfo)
            return IncludeUndefinedInIndexSignature(indexInfo.ValueType)!;
        return ErrorType;
    }

    private Type GetAssignedTypeOfShorthandPropertyAssignment(Node node) =>
        GetTypeWithDefault(GetAssignedTypeOfPropertyAssignment(node), node.ObjectAssignmentInitializerSlot);

    private static bool IsDestructuringAssignmentTarget(Node parent) =>
        IsBinaryExpression(parent.Parent) && parent.Parent!.LeftSlot == parent ||
        parent.Parent!.Kind == Kind.ForOfStatement && parent.Parent.Initializer() == parent;

    private Type GetTypeWithDefault(Type t, Node? defaultExpression)
    {
        if (defaultExpression is not null)
            return GetUnionType([GetNonUndefinedType(t), GetTypeOfExpression(defaultExpression)]);
        return t;
    }

    // Remove those constituent types of declaredType to which no constituent type of assignedType is assignable.
    // For example, when a variable of type number | string | boolean is assigned a value of type number | boolean,
    // we remove type string.
    private Type GetAssignmentReducedType(Type declaredType, Type assignedType)
    {
        if (declaredType == assignedType)
            return declaredType;
        if ((assignedType.Flags & TypeFlags.Never) != 0)
            return assignedType;
        // Caldril: the variable holds what the other place held.
        if (IsKept(assignedType) && IsTypeAssignableTo(Stored(assignedType), declaredType))
            return assignedType;
        var key = (declaredType.Id, assignedType.Id);
        if (!assignmentReducedTypes.TryGetValue(key, out var result))
        {
            result = GetAssignmentReducedTypeWorker(declaredType, assignedType);
            assignmentReducedTypes[key] = result;
        }
        return result;
    }

    private Type GetAssignmentReducedTypeWorker(Type declaredType, Type assignedType)
    {
        var filteredType = FilterType(declaredType, t => TypeMaybeAssignableTo(assignedType, t));
        // Ensure that we narrow to fresh types if the assignment is a fresh boolean literal type.
        var reducedType = filteredType;
        if ((assignedType.Flags & TypeFlags.BooleanLiteral) != 0 && IsFreshLiteralType(assignedType))
            reducedType = MapType(filteredType, GetFreshTypeOfLiteralType)!;
        // Our crude heuristic produces an invalid result in some cases: see GH#26130.
        // For now, when that happens, we give up and don't narrow at all.  (This also
        // means we'll never narrow for erroneous assignments where the assigned type
        // is not assignable to the declared type.)
        if (IsTypeAssignableTo(assignedType, reducedType))
            return reducedType;
        return declaredType;
    }

    private bool TypeMaybeAssignableTo(Type source, Type target)
    {
        if ((source.Flags & TypeFlags.Union) == 0)
            return IsTypeAssignableTo(source, target);
        // Quick exit when source union contains the target type
        if (ContainsType(source.Types(), target))
            return true;
        // Otherwise, check if any constituent type of the source union is assignable to the target type
        foreach (var t in source.Types())
        {
            if (IsTypeAssignableTo(t, target))
                return true;
        }
        return false;
    }

    private static Node? GetTypePredicateArgument(TypePredicate predicate, Node callExpression)
    {
        if (predicate.Kind is TypePredicateKind.Identifier or TypePredicateKind.AssertsIdentifier)
        {
            var arguments = callExpression.ArgumentsList ?? [];
            if (predicate.ParameterIndex >= 0 && predicate.ParameterIndex < arguments.Count)
                return arguments[predicate.ParameterIndex];
        }
        else
        {
            var invokedExpression = SkipParentheses(callExpression.Expression()!);
            if (IsAccessExpression(invokedExpression))
                return SkipParentheses(invokedExpression.Expression()!);
        }
        return null;
    }

    // The factory's `this.name` property access, with the name an identifier or, for a private
    // name, a private identifier.
    private static Node NewThisPropertyAccess(Symbol symbol)
    {
        Node accessName;
        if (symbol.Name.StartsWith(InternalSymbolName.Prefix + "#", StringComparison.Ordinal))
            accessName = new Node(Kind.PrivateIdentifier, -1, -1) { Text = symbol.Name[(symbol.Name.IndexOf('@', StringComparison.Ordinal) + 1)..] };
        else
            accessName = new Node(Kind.Identifier, -1, -1) { Text = symbol.Name };
        var thisKeyword = new Node(Kind.ThisKeyword, -1, -1);
        var reference = new Node(Kind.PropertyAccessExpression, -1, -1);
        reference.ExpressionSlot = thisKeyword;
        reference.NameSlot = accessName;
        reference.Children.Add(thisKeyword);
        reference.Children.Add(accessName);
        thisKeyword.Parent = reference;
        return reference;
    }

    private Type? GetFlowTypeInConstructor(Symbol symbol, Node constructor) =>
        GetPropertyTypeAtExit(symbol, constructor);

    private Type? GetPropertyTypeAtExit(Symbol symbol, Node container)
    {
        var reference = NewThisPropertyAccess(symbol);
        reference.Parent = container;
        reference.FlowNodeData()!.FlowNode = container.ReturnFlowNode;
        var flowType = GetFlowTypeOfProperty(reference, symbol);
        if (noImplicitAny && (flowType == autoType || flowType == autoArrayType))
            Error(symbol.ValueDeclaration, Diagnostic.Member_0_implicitly_has_an_1_type, SymbolToString(symbol), TypeToString(flowType));
        // We don't infer a type if assignments are only null or undefined.
        if (EveryType(flowType, IsNullableType))
            return null;
        return ConvertAutoToAny(flowType);
    }

    private Type? GetFlowTypeInStaticBlocks(Symbol symbol, List<Node> staticBlocks)
    {
        foreach (var staticBlock in staticBlocks)
        {
            if (GetPropertyTypeAtExit(symbol, staticBlock) is { } type)
                return type;
        }
        return null;
    }

    private bool IsReachableFlowNode(FlowNode flow)
    {
        var f = GetFlowState();
        var result = IsReachableFlowNodeWorker(f, flow, false);
        PutFlowState(f);
        lastFlowNode = flow;
        lastFlowNodeReachable = result;
        return result;
    }

    private bool IsReachableFlowNodeWorker(FlowState f, FlowNode flow, bool noCacheCheck)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        while (true)
        {
            if (flow == lastFlowNode)
                return lastFlowNodeReachable;
            var flags = flow.Flags;
            if ((flags & FlowFlags.Shared) != 0)
            {
                if (!noCacheCheck && f.ReduceLabels.Count == 0)
                {
                    if (flowNodeReachable.TryGetValue(flow, out var cached))
                        return cached;
                    var reachable = IsReachableFlowNodeWorker(f, flow, true);
                    flowNodeReachable[flow] = reachable;
                    return reachable;
                }
                noCacheCheck = false;
            }
            if ((flags & (FlowFlags.Assignment | FlowFlags.Condition | FlowFlags.ArrayMutation)) != 0)
            {
                flow = flow.Antecedent!;
            }
            else if ((flags & FlowFlags.Call) != 0)
            {
                if (GetEffectsSignature(flow.Node!) is { } signature)
                {
                    if (GetTypePredicateOfSignature(signature) is { Kind: TypePredicateKind.AssertsIdentifier, Type: null } predicate)
                    {
                        var arguments = flow.Node!.ArgumentsList ?? [];
                        if (predicate.ParameterIndex >= 0 && predicate.ParameterIndex < arguments.Count && IsFalseExpression(arguments[predicate.ParameterIndex]))
                            return false;
                    }
                    if ((GetReturnTypeOfSignature(signature).Flags & TypeFlags.Never) != 0)
                        return false;
                }
                flow = flow.Antecedent!;
            }
            else if ((flags & FlowFlags.BranchLabel) != 0)
            {
                // A branching point is reachable if any branch is reachable.
                for (var list = GetBranchLabelAntecedents(flow, f.ReduceLabels); list is not null; list = list.Next)
                {
                    if (IsReachableFlowNodeWorker(f, list.Flow, false))
                        return true;
                }
                return false;
            }
            else if ((flags & FlowFlags.LoopLabel) != 0)
            {
                if (flow.Antecedents is null)
                    return false;
                // A loop is reachable if the control flow path that leads to the top is reachable.
                flow = flow.Antecedents!.Flow;
            }
            else if ((flags & FlowFlags.SwitchClause) != 0)
            {
                // The control flow path representing an unmatched value in a switch statement with
                // no default clause is unreachable if the switch statement is exhaustive.
                var data = flow.Node!.AsFlowSwitchClauseData();
                if (data.IsEmpty() && IsExhaustiveSwitchStatement(data.SwitchStatement))
                    return false;
                flow = flow.Antecedent!;
            }
            else if ((flags & FlowFlags.ReduceLabel) != 0)
            {
                // Cache is unreliable once we start adjusting labels
                lastFlowNode = null;
                f.ReduceLabels.Add(flow.Node!.AsFlowReduceLabelData());
                var result = IsReachableFlowNodeWorker(f, flow.Antecedent!, false);
                f.ReduceLabels.RemoveAt(f.ReduceLabels.Count - 1);
                return result;
            }
            else
            {
                return (flags & FlowFlags.Unreachable) == 0;
            }
        }
    }

    private static bool IsFalseExpression(Node expr)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var node = SkipParentheses(expr);
        if (node.Kind == Kind.FalseKeyword)
            return true;
        if (IsBinaryExpression(node))
        {
            var operatorKind = node.OperatorTokenSlot!.Kind;
            return operatorKind == Kind.AmpersandAmpersandToken && (IsFalseExpression(node.LeftSlot!) || IsFalseExpression(node.RightSlot!)) ||
                operatorKind == Kind.BarBarToken && IsFalseExpression(node.LeftSlot!) && IsFalseExpression(node.RightSlot!);
        }
        return false;
    }

    // Return true if the given flow node is preceded by a 'super(...)' call in every possible code path
    // leading to the node.
    internal bool IsPostSuperFlowNode(FlowNode flow, bool noCacheCheck)
    {
        var f = GetFlowState();
        var result = IsPostSuperFlowNodeWorker(f, flow, noCacheCheck);
        PutFlowState(f);
        return result;
    }

    private bool IsPostSuperFlowNodeWorker(FlowState f, FlowNode flow, bool noCacheCheck)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        while (true)
        {
            var flags = flow.Flags;
            if ((flags & FlowFlags.Shared) != 0)
            {
                if (!noCacheCheck)
                {
                    if (flowNodePostSuper.TryGetValue(flow, out var cached))
                        return cached;
                    var postSuper = IsPostSuperFlowNodeWorker(f, flow, true);
                    flowNodePostSuper[flow] = postSuper;
                    return postSuper;
                }
                noCacheCheck = false;
            }
            if ((flags & (FlowFlags.Assignment | FlowFlags.Condition | FlowFlags.ArrayMutation | FlowFlags.SwitchClause)) != 0)
            {
                flow = flow.Antecedent!;
            }
            else if ((flags & FlowFlags.Call) != 0)
            {
                if (flow.Node!.Expression()!.Kind == Kind.SuperKeyword)
                    return true;
                flow = flow.Antecedent!;
            }
            else if ((flags & FlowFlags.BranchLabel) != 0)
            {
                for (var list = GetBranchLabelAntecedents(flow, f.ReduceLabels); list is not null; list = list.Next)
                {
                    if (!IsPostSuperFlowNodeWorker(f, list.Flow, false))
                        return false;
                }
                return true;
            }
            else if ((flags & FlowFlags.LoopLabel) != 0)
            {
                // A loop is post-super if the control flow path that leads to the top is post-super.
                flow = flow.Antecedents!.Flow;
            }
            else if ((flags & FlowFlags.ReduceLabel) != 0)
            {
                f.ReduceLabels.Add(flow.Node!.AsFlowReduceLabelData());
                var result = IsPostSuperFlowNodeWorker(f, flow.Antecedent!, false);
                f.ReduceLabels.RemoveAt(f.ReduceLabels.Count - 1);
                return result;
            }
            else
            {
                // Unreachable nodes are considered post-super to silence errors
                return (flags & FlowFlags.Unreachable) != 0;
            }
        }
    }

    // Check if a parameter, catch variable, or mutable local variable is definitely assigned anywhere
    private bool IsSymbolAssignedDefinitely(Symbol symbol)
    {
        EnsureAssignmentsMarked(symbol);
        return MarkedAssignmentSymbolLinksOf(symbol).HasDefiniteAssignment;
    }

    // Check if a parameter, catch variable, or mutable local variable is assigned anywhere
    internal bool IsSymbolAssigned(Symbol symbol)
    {
        EnsureAssignmentsMarked(symbol);
        return MarkedAssignmentSymbolLinksOf(symbol).LastAssignmentPos != 0;
    }

    // Return true if there are no assignments to the given symbol or if the given location
    // is past the last assignment to the symbol.
    private bool IsPastLastAssignment(Symbol symbol, Node? location)
    {
        EnsureAssignmentsMarked(symbol);
        var lastAssignmentPos = MarkedAssignmentSymbolLinksOf(symbol).LastAssignmentPos;
        return lastAssignmentPos == 0 || location is not null && lastAssignmentPos < location.Pos;
    }

    private MarkedAssignmentSymbolLinks MarkedAssignmentSymbolLinksOf(Symbol symbol) => GetLinks(markedAssignmentSymbolLinks, symbol);

    private void EnsureAssignmentsMarked(Symbol symbol)
    {
        var parent = FindAncestor(symbol.ValueDeclaration, IsFunctionOrSourceFile);
        if (parent is null)
            return;
        var links = NodeLinksOf(parent);
        if ((links.Flags & NodeCheckFlags.AssignmentsMarked) == 0)
        {
            links.Flags |= NodeCheckFlags.AssignmentsMarked;
            if (!HasParentWithAssignmentsMarked(parent))
                MarkNodeAssignments(parent);
        }
    }

    private bool HasParentWithAssignmentsMarked(Node node) =>
        FindAncestor(node.Parent, n => IsFunctionOrSourceFile(n) && (NodeLinksOf(n).Flags & NodeCheckFlags.AssignmentsMarked) != 0) is not null;

    // markNodeAssignments: upstream's field holding markNodeAssignmentsWorker, for ForEachChild.
    private bool MarkNodeAssignments(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return MarkNodeAssignmentsWorker(node);
    }

    // For all assignments within the given root node, record the last assignment source position for all
    // referenced parameters and mutable local variables. When assignments occur in nested functions  or
    // references occur in export specifiers, record int.MaxValue as the assignment position. When
    // assignments occur in compound statements, record the ending source position of the compound statement
    // as the assignment position (this is more conservative than full control flow analysis, but requires
    // only a single walk over the AST).
    private bool MarkNodeAssignmentsWorker(Node node)
    {
        switch (node.Kind)
        {
            case Kind.Identifier:
            {
                var assignmentKind = GetAssignmentTargetKind(node);
                if (assignmentKind != AssignmentKind.None)
                {
                    var symbol = GetResolvedSymbol(node);
                    if (IsParameterOrMutableLocalVariable(symbol))
                    {
                        var links = MarkedAssignmentSymbolLinksOf(symbol);
                        var pos = links.LastAssignmentPos;
                        if (pos == 0 || pos != int.MaxValue)
                        {
                            var referencingFunction = FindAncestor(node, IsFunctionOrSourceFile);
                            var declaringFunction = FindAncestor(symbol.ValueDeclaration, IsFunctionOrSourceFile);
                            links.LastAssignmentPos = referencingFunction == declaringFunction ? ExtendAssignmentPosition(node, symbol.ValueDeclaration!) : int.MaxValue;
                        }
                        if (assignmentKind == AssignmentKind.Definite)
                            links.HasDefiniteAssignment = true;
                    }
                }
                return false;
            }
            case Kind.ExportSpecifier:
            {
                var exportDeclaration = node.Parent!.Parent!;
                var name = node.PropertyName() ?? node.Name()!;
                if (!node.IsTypeOnly && !exportDeclaration.IsTypeOnly && exportDeclaration.ModuleSpecifierSlot is null && !IsStringLiteral(name))
                {
                    var symbol = ResolveEntityName(name, SymbolFlags.Value, true, true, null);
                    if (symbol is not null && IsParameterOrMutableLocalVariable(symbol))
                        MarkedAssignmentSymbolLinksOf(symbol).LastAssignmentPos = int.MaxValue;
                }
                return false;
            }
            case Kind.InterfaceDeclaration:
            case Kind.TypeAliasDeclaration:
            case Kind.JSTypeAliasDeclaration:
            case Kind.EnumDeclaration:
                return false;
        }
        if (IsTypeNode(node))
            return false;
        foreach (var child in node.Children)
        {
            if (MarkNodeAssignments(child))
                return true;
        }
        return false;
    }

    // Extend the position of the given assignment target node to the end of any intervening variable statement,
    // expression statement, compound statement, or class declaration occurring between the node and the given
    // declaration node.
    private static int ExtendAssignmentPosition(Node node, Node declaration)
    {
        var pos = node.Pos;
        for (Node? n = node; n is not null && n.Pos > declaration.Pos; n = n.Parent)
        {
            switch (n.Kind)
            {
                case Kind.VariableStatement:
                case Kind.ExpressionStatement:
                case Kind.IfStatement:
                case Kind.DoStatement:
                case Kind.WhileStatement:
                case Kind.ForStatement:
                case Kind.ForInStatement:
                case Kind.ForOfStatement:
                case Kind.WithStatement:
                case Kind.SwitchStatement:
                case Kind.TryStatement:
                case Kind.ClassDeclaration:
                    pos = n.End;
                    break;
            }
        }
        return pos;
    }
}
