// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/inference.go:
// InferenceState, inferTypes, inferFromTypes, inferFromAliasTypeArguments,
// inferFromReferenceTypeArguments, inferFromTypeArguments, inferWithPriority,
// inferFromContravariantTypesWithPriority, inferFromContravariantTypes,
// inferFromContravariantTypesIfStrictFunctionTypes, invokeOnce, inferFromMatchingTypes,
// compareTypesAndDepth, getTypeDepth, getTypeListDepth, inferToMultipleTypes,
// getSingleTypeVariableFromIntersectionTypes, inferToMultipleTypesWithPriority,
// inferToConditionalType, inferToTemplateLiteralType, inferFromGenericMappedTypes,
// inferFromObjectTypes, inferFromProperties, inferFromSignatures, inferFromSignature,
// applyToParameterTypes, applyToReturnTypes, inferFromIndexTypes, inferToMappedType,
// inferTypeForHomomorphicMappedType, createReverseMappedType, isPartiallyInferableType,
// inferReverseMappedType, inferReverseMappedTypeWorker, resolveReverseMappedTypeMembers,
// getTypeOfReverseMappedSymbol, getLimitedConstraint, replaceIndexedAccess,
// typesDefinitelyUnrelated, tupleTypesDefinitelyUnrelated, isTupleTypeStructureMatching,
// isTypeOrBaseIdenticalTo, isTypeCloselyMatchedBy, createEmptyObjectTypeFromStringLiteral,
// newInferenceContext, cloneInferenceContext, cloneInferredPartOfContext,
// newInferenceContextWorker, addIntraExpressionInferenceSite, inferFromIntraExpressionSites,
// getInferredType, getInferredTypes, getMapperFromContext, createOuterReturnMapper,
// getCovariantInference, getContravariantInference, unionObjectAndArrayLiteralCandidates,
// hasPrimitiveConstraint, isTypeParameterAtTopLevel, isTypeParameterAtTopLevelInReturnType,
// getTypeFromInference, getInferenceInfoForType, getCommonSupertype, getSingleCommonSupertype,
// findLeftmostType, getCommonSubtype, getCombinedTypeFlags, literalTypesWithSameBaseType,
// isFromInferenceBlockedSource, newInferenceInfo, cloneInferenceInfo, clearCachedInferences,
// hasInferenceCandidates, hasInferenceCandidatesOrDefault, hasTypeParameterDefault,
// hasOverlappingInferences, mergeInferences; mapper.go: newBackreferenceMapper,
// InferenceTypeMapper.Map; checker.go: the InferenceFlags, InferencePriority, InferenceContext,
// InferenceInfo, IntraExpressionInferenceSite and ReverseMappedTypeKey declarations,
// instantiateReverseMappedType, instantiateTypeWithSingleGenericCallSignature,
// getUniqueTypeParameters, hasTypeParameterByName, getUniqueTypeParameterName,
// instantiateSignatureInContextOf.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The relater.go parts inference to template literal types
// needs are in Relater.TemplateLiterals.cs.
// The intra-expression sites are collected by checkArrayLiteral and checkObjectLiteral
// (Checker.Expressions.cs) and consumed when the fixing mapper fixes a type parameter.

using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum InferenceFlags : uint
{
    None = 0,
    NoDefault = 1 << 0,
    AnyDefault = 1 << 1,
    SkippedGenericFunction = 1 << 2,
    NoConstraintChecks = 1 << 3,
}

[Flags]
internal enum InferencePriority
{
    None = 0,
    NakedTypeVariable = 1 << 0,
    SpeculativeTuple = 1 << 1,
    SubstituteSource = 1 << 2,
    HomomorphicMappedType = 1 << 3,
    PartialHomomorphicMappedType = 1 << 4,
    MappedTypeConstraint = 1 << 5,
    ContravariantConditional = 1 << 6,
    ReturnType = 1 << 7,
    LiteralKeyof = 1 << 8,
    NoConstraints = 1 << 9,
    AlwaysStrict = 1 << 10,
    MaxValue = 1 << 11,
    Circularity = -1,
    PriorityImpliesCombination = ReturnType | MappedTypeConstraint | LiteralKeyof,
}

internal delegate Ternary TypeComparerFn(Type s, Type t, bool reportErrors);

internal sealed class InferenceInfo(Type typeParameter)
{
    public Type TypeParameter = typeParameter;
    public List<Type> Candidates = [];
    public List<Type> ContraCandidates = [];
    public Type? InferredType;
    public InferencePriority Priority = InferencePriority.MaxValue;
    public bool TopLevel = true;
    public bool IsFixed;
    public int ImpliedArity = -1;

    public InferenceInfo Clone() => new(TypeParameter)
    {
        Candidates = [.. Candidates],
        ContraCandidates = [.. ContraCandidates],
        InferredType = InferredType,
        Priority = Priority,
        TopLevel = TopLevel,
        IsFixed = IsFixed,
        ImpliedArity = ImpliedArity,
    };
}

internal sealed class InferenceContext
{
    public List<InferenceInfo> Inferences = [];
    public Signature? Signature;
    public InferenceFlags Flags;
    public TypeComparerFn CompareTypes = null!;
    public TypeMapper Mapper = null!;
    public TypeMapper NonFixingMapper = null!;
    public TypeMapper? ReturnMapper;
    public TypeMapper? OuterReturnMapper;
    public List<Type>? InferredTypeParameters;
    public List<IntraExpressionInferenceSite>? IntraExpressionInferenceSites;
}

internal readonly record struct IntraExpressionInferenceSite(Node Node, Type Type);

[Flags]
internal enum ExpandingFlags
{
    None = 0,
    Source = 1,
    Target = 2,
    Both = Source | Target,
}

internal sealed class InferenceState
{
    public List<InferenceInfo> Inferences = [];
    public Type OriginalSource = null!;
    public Type OriginalTarget = null!;
    public InferencePriority Priority;
    public InferencePriority InferencePriority;
    public bool Contravariant;
    public bool Bivariant;
    public ExpandingFlags ExpandingFlags;
    public Type? PropagationType;
    public readonly Dictionary<(int, int, InferencePriority, bool, bool), InferencePriority> Visited = [];
    public readonly List<Type> SourceStack = [];
    public readonly List<Type> TargetStack = [];
}

internal sealed partial class Checker
{
    private readonly HashSet<Node> skipDirectInferenceNodes = [];

    internal void InferTypes(List<InferenceInfo> inferences, Type originalSource, Type originalTarget, InferencePriority priority, bool contravariant)
    {
        var n = new InferenceState
        {
            Inferences = inferences,
            OriginalSource = originalSource,
            OriginalTarget = originalTarget,
            Priority = priority,
            InferencePriority = InferencePriority.MaxValue,
            Contravariant = contravariant,
        };
        InferFromTypes(n, originalSource, originalTarget);
    }

    private void InferFromTypes(InferenceState n, Type source, Type target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ThrowIfCancellationRequested();
        if (!CouldContainTypeVariables(target) || IsNoInferType(target))
            return;
        if (source == wildcardType || source == blockedStringType)
        {
            var savePropagationType = n.PropagationType;
            n.PropagationType = source;
            InferFromTypes(n, target, target);
            n.PropagationType = savePropagationType;
            return;
        }
        if (source.Alias is not null && target.Alias is not null && source.Alias.Symbol == target.Alias.Symbol)
        {
            if (source.Alias.TypeArguments is { Count: > 0 } || target.Alias.TypeArguments is { Count: > 0 })
                InvokeOnce(n, source, target, InferFromAliasTypeArguments);
            return;
        }
        if (source == target && (source.Flags & TypeFlags.UnionOrIntersection) != 0)
        {
            foreach (var t in source.Types())
                InferFromTypes(n, t, t);
            return;
        }
        if ((target.Flags & TypeFlags.Union) != 0)
        {
            IReadOnlyList<Type> sourceTypes = (source.Flags & TypeFlags.Union) != 0 ? source.Types() : [source];
            var (tempSources, tempTargets) = InferFromMatchingTypes(n, sourceTypes, target.Types(), IsTypeOrBaseIdenticalTo, false);
            var (sources, targets) = InferFromMatchingTypes(n, tempSources, tempTargets, IsTypeCloselyMatchedBy, true);
            if (targets.Count == 0)
                return;
            target = GetUnionType(targets);
            if (sources.Count == 0)
            {
                InferWithPriority(n, source, target, InferencePriority.NakedTypeVariable);
                return;
            }
            source = GetUnionType(sources);
        }
        else if ((target.Flags & TypeFlags.Intersection) != 0 && !target.Types().All(IsNonGenericObjectType))
        {
            if ((source.Flags & TypeFlags.Union) == 0)
            {
                IReadOnlyList<Type> sourceTypes = (source.Flags & TypeFlags.Intersection) != 0 ? source.Types() : [source];
                var (sources, targets) = InferFromMatchingTypes(n, sourceTypes, target.Types(), IsTypeIdenticalTo, false);
                if (sources.Count == 0 || targets.Count == 0)
                    return;
                source = GetIntersectionType(sources);
                target = GetIntersectionType(targets);
            }
        }
        if ((target.Flags & (TypeFlags.IndexedAccess | TypeFlags.Substitution)) != 0)
        {
            if (IsNoInferType(target))
                return;
            target = GetActualTypeVariable(target);
        }
        if ((target.Flags & TypeFlags.TypeVariable) != 0)
        {
            if (IsFromInferenceBlockedSource(source))
                return;
            var inference = GetInferenceInfoForType(n, target);
            if (inference is not null)
            {
                if ((source.ObjectFlags & ObjectFlags.NonInferrableType) != 0 || source == nonInferrableAnyType)
                    return;
                if (!inference.IsFixed)
                {
                    var candidate = n.PropagationType ?? source;
                    if (candidate == blockedStringType)
                        return;
                    if (n.Priority < inference.Priority)
                    {
                        inference.Candidates = [];
                        inference.ContraCandidates = [];
                        inference.TopLevel = true;
                        inference.Priority = n.Priority;
                    }
                    if (n.Priority == inference.Priority)
                    {
                        if (n.Contravariant && !n.Bivariant)
                        {
                            if (!inference.ContraCandidates.Contains(candidate))
                            {
                                inference.ContraCandidates.Add(candidate);
                                ClearCachedInferences(n.Inferences);
                            }
                        }
                        else if (!inference.Candidates.Contains(candidate))
                        {
                            inference.Candidates.Add(candidate);
                            ClearCachedInferences(n.Inferences);
                        }
                    }
                    if ((n.Priority & InferencePriority.ReturnType) == 0 && (target.Flags & TypeFlags.TypeParameter) != 0 && inference.TopLevel &&
                        !IsTypeParameterAtTopLevel(n.OriginalTarget, target, 0))
                    {
                        inference.TopLevel = false;
                        ClearCachedInferences(n.Inferences);
                    }
                }
                n.InferencePriority = (InferencePriority)Math.Min((int)n.InferencePriority, (int)n.Priority);
                return;
            }
            var simplified = GetSimplifiedType(target, false);
            if (simplified != target)
            {
                InferFromTypes(n, source, simplified);
            }
            else if ((target.Flags & TypeFlags.IndexedAccess) != 0)
            {
                var indexType = GetSimplifiedType(target.AsIndexedAccessType().IndexType, false);
                if ((indexType.Flags & TypeFlags.Instantiable) != 0)
                {
                    var distributed = DistributeIndexOverObjectType(GetSimplifiedType(target.AsIndexedAccessType().ObjectType, false), indexType, false);
                    if (distributed is not null && distributed != target)
                        InferFromTypes(n, source, distributed);
                }
            }
        }
        if ((source.ObjectFlags & ObjectFlags.Reference) != 0 && (target.ObjectFlags & ObjectFlags.Reference) != 0 &&
            (source.AsTypeReference()!.TargetType == target.AsTypeReference()!.TargetType || IsArrayType(source) && IsArrayType(target)) &&
            !(source.AsTypeReference()!.Node is not null && target.AsTypeReference()!.Node is not null))
        {
            InvokeOnce(n, source, target, InferFromReferenceTypeArguments);
        }
        else if ((source.Flags & TypeFlags.Index) != 0 && (target.Flags & TypeFlags.Index) != 0)
        {
            InferFromContravariantTypes(n, source.AsIndexType().TargetType, target.AsIndexType().TargetType);
        }
        else if ((IsLiteralType(source) || (source.Flags & TypeFlags.String) != 0) && (target.Flags & TypeFlags.Index) != 0)
        {
            var empty = CreateEmptyObjectTypeFromStringLiteral(source);
            InferFromContravariantTypesWithPriority(n, empty, target.AsIndexType().TargetType, InferencePriority.LiteralKeyof);
        }
        else if ((source.Flags & TypeFlags.IndexedAccess) != 0 && (target.Flags & TypeFlags.IndexedAccess) != 0)
        {
            InferFromTypes(n, source.AsIndexedAccessType().ObjectType, target.AsIndexedAccessType().ObjectType);
            InferFromTypes(n, source.AsIndexedAccessType().IndexType, target.AsIndexedAccessType().IndexType);
        }
        else if ((source.Flags & TypeFlags.StringMapping) != 0 && (target.Flags & TypeFlags.StringMapping) != 0)
        {
            if (source.Symbol == target.Symbol)
                InferFromTypes(n, source.AsStringMappingType().TargetType, target.AsStringMappingType().TargetType);
        }
        else if ((source.Flags & TypeFlags.Substitution) != 0)
        {
            InferFromTypes(n, source.AsSubstitutionType().BaseType, target);
            InferWithPriority(n, GetSubstitutionIntersection(source), target, InferencePriority.SubstituteSource);
        }
        else if ((target.Flags & TypeFlags.Conditional) != 0)
        {
            InvokeOnce(n, source, target, InferToConditionalType);
        }
        else if ((target.Flags & TypeFlags.UnionOrIntersection) != 0)
        {
            InferToMultipleTypes(n, source, target.Types(), target.Flags);
        }
        else if ((source.Flags & TypeFlags.Union) != 0)
        {
            foreach (var sourceType in source.Types())
                InferFromTypes(n, sourceType, target);
        }
        else if ((target.Flags & TypeFlags.TemplateLiteral) != 0)
        {
            InferToTemplateLiteralType(n, source, target.AsTemplateLiteralType());
        }
        else
        {
            source = GetReducedType(source);
            if (IsGenericMappedType(source) && IsGenericMappedType(target))
                InvokeOnce(n, source, target, InferFromGenericMappedTypes);
            if (!((n.Priority & InferencePriority.NoConstraints) != 0 && (source.Flags & (TypeFlags.Intersection | TypeFlags.Instantiable)) != 0))
            {
                var apparentSource = GetApparentType(source);
                if (apparentSource != source && (apparentSource.Flags & (TypeFlags.Object | TypeFlags.Intersection)) == 0)
                {
                    InferFromTypes(n, apparentSource, target);
                    return;
                }
                source = apparentSource;
            }
            if ((source.Flags & (TypeFlags.Object | TypeFlags.Intersection)) != 0)
                InvokeOnce(n, source, target, InferFromObjectTypes);
        }
    }

    private void InferFromAliasTypeArguments(InferenceState n, Type source, Type target)
    {
        var (sourceTypes, targetTypes) = GetAliasArgumentPair(source.Alias!, target.Alias!);
        InferFromTypeArguments(n, sourceTypes, targetTypes, GetAliasVariances(source.Alias!.Symbol));
    }

    private void InferFromReferenceTypeArguments(InferenceState n, Type source, Type target) =>
        InferFromTypeArguments(n, GetTypeArguments(source), GetTypeArguments(target), GetVariances(source.AsTypeReference()!.TargetType!));

    private void InferFromTypeArguments(InferenceState n, IReadOnlyList<Type> sourceTypes, IReadOnlyList<Type> targetTypes, IReadOnlyList<VarianceFlags>? variances)
    {
        for (var i = 0; i < Math.Min(sourceTypes.Count, targetTypes.Count); i++)
        {
            if (variances is not null && i < variances.Count && (variances[i] & VarianceFlags.VarianceMask) == VarianceFlags.Contravariant)
                InferFromContravariantTypes(n, sourceTypes[i], targetTypes[i]);
            else
                InferFromTypes(n, sourceTypes[i], targetTypes[i]);
        }
    }

    private void InferWithPriority(InferenceState n, Type source, Type target, InferencePriority newPriority)
    {
        var savePriority = n.Priority;
        n.Priority |= newPriority;
        InferFromTypes(n, source, target);
        n.Priority = savePriority;
    }

    private void InferFromContravariantTypesWithPriority(InferenceState n, Type source, Type target, InferencePriority newPriority)
    {
        var savePriority = n.Priority;
        n.Priority |= newPriority;
        InferFromContravariantTypes(n, source, target);
        n.Priority = savePriority;
    }

    private void InferFromContravariantTypes(InferenceState n, Type source, Type target)
    {
        n.Contravariant = !n.Contravariant;
        InferFromTypes(n, source, target);
        n.Contravariant = !n.Contravariant;
    }

    private void InferFromContravariantTypesIfStrictFunctionTypes(InferenceState n, Type source, Type target)
    {
        if (strictFunctionTypes || (n.Priority & InferencePriority.AlwaysStrict) != 0)
            InferFromContravariantTypes(n, source, target);
        else
            InferFromTypes(n, source, target);
    }

    private static void InvokeOnce(InferenceState n, Type source, Type target, Action<InferenceState, Type, Type> action)
    {
        var key = (source.Id, target.Id, n.Priority, n.Contravariant, n.Bivariant);
        if (n.Visited.TryGetValue(key, out var status))
        {
            n.InferencePriority = (InferencePriority)Math.Min((int)n.InferencePriority, (int)status);
            return;
        }
        n.Visited[key] = InferencePriority.Circularity;
        var saveInferencePriority = n.InferencePriority;
        n.InferencePriority = InferencePriority.MaxValue;
        var saveExpandingFlags = n.ExpandingFlags;
        n.SourceStack.Add(source);
        n.TargetStack.Add(target);
        if (IsDeeplyNestedType(source, n.SourceStack, 2))
            n.ExpandingFlags |= ExpandingFlags.Source;
        if (IsDeeplyNestedType(target, n.TargetStack, 2))
            n.ExpandingFlags |= ExpandingFlags.Target;
        if (n.ExpandingFlags != ExpandingFlags.Both)
            action(n, source, target);
        else
            n.InferencePriority = InferencePriority.Circularity;
        n.TargetStack.RemoveAt(n.TargetStack.Count - 1);
        n.SourceStack.RemoveAt(n.SourceStack.Count - 1);
        n.ExpandingFlags = saveExpandingFlags;
        n.Visited[key] = n.InferencePriority;
        n.InferencePriority = (InferencePriority)Math.Min((int)n.InferencePriority, (int)saveInferencePriority);
    }

    private (List<Type> Sources, List<Type> Targets) InferFromMatchingTypes(InferenceState n, IReadOnlyList<Type> sources, IReadOnlyList<Type> targets, Func<Type, Type, bool> matches, bool sort)
    {
        var matchedSources = new List<Type>();
        var matchedTargets = new List<Type>();
        foreach (var t in targets)
        {
            foreach (var s in sources)
            {
                if (matches(s, t))
                {
                    if (!sort)
                        InferFromTypes(n, s, t);
                    if (!matchedSources.Contains(s))
                        matchedSources.Add(s);
                    if (!matchedTargets.Contains(t))
                        matchedTargets.Add(t);
                }
            }
        }
        if (sort)
        {
            matchedTargets.Sort(CompareTypesAndDepth);
            foreach (var t in matchedTargets)
            {
                foreach (var s in matchedSources)
                {
                    if (matches(s, t))
                        InferFromTypes(n, s, t);
                }
            }
        }
        var remainingSources = matchedSources.Count != 0 ? sources.Where(t => !matchedSources.Contains(t)).ToList() : [.. sources];
        var remainingTargets = matchedTargets.Count != 0 ? targets.Where(t => !matchedTargets.Contains(t)).ToList() : [.. targets];
        return (remainingSources, remainingTargets);
    }

    private int CompareTypesAndDepth(Type t1, Type t2)
    {
        var d1 = GetTypeDepth(t1, 3);
        var d2 = GetTypeDepth(t2, 3);
        if (d1 != d2)
            return d2 - d1;
        return CompareTypes(t1, t2);
    }

    private int GetTypeDepth(Type t, int maxDepth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (maxDepth != 0)
        {
            if (t.Alias?.TypeArguments is { Count: > 0 } aliasArguments)
                return GetTypeListDepth(aliasArguments, maxDepth - 1) + 1;
            if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
            {
                var typeArguments = GetTypeArguments(t);
                if (typeArguments.Count != 0)
                    return GetTypeListDepth(typeArguments, maxDepth - 1) + 1;
            }
            if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
                return GetTypeListDepth(t.Types(), maxDepth);
        }
        return 0;
    }

    private int GetTypeListDepth(IReadOnlyList<Type> types, int maxDepth)
    {
        var depth = 0;
        foreach (var t in types)
            depth = Math.Max(depth, GetTypeDepth(t, maxDepth));
        return depth;
    }

    private void InferToMultipleTypes(InferenceState n, Type source, IReadOnlyList<Type> targets, TypeFlags targetFlags)
    {
        var typeVariableCount = 0;
        if ((targetFlags & TypeFlags.Union) != 0)
        {
            Type? nakedTypeVariable = null;
            IReadOnlyList<Type> sources = (source.Flags & TypeFlags.Union) != 0 ? source.Types() : [source];
            var matched = new bool[sources.Count];
            var inferenceCircularity = false;
            foreach (var t in targets)
            {
                if (GetInferenceInfoForType(n, t) is not null)
                {
                    nakedTypeVariable = t;
                    typeVariableCount++;
                }
                else
                {
                    for (var i = 0; i < sources.Count; i++)
                    {
                        var saveInferencePriority = n.InferencePriority;
                        n.InferencePriority = InferencePriority.MaxValue;
                        InferFromTypes(n, sources[i], t);
                        if (n.InferencePriority == n.Priority)
                            matched[i] = true;
                        inferenceCircularity = inferenceCircularity || n.InferencePriority == InferencePriority.Circularity;
                        n.InferencePriority = (InferencePriority)Math.Min((int)n.InferencePriority, (int)saveInferencePriority);
                    }
                }
            }
            if (typeVariableCount == 0)
            {
                var intersectionTypeVariable = GetSingleTypeVariableFromIntersectionTypes(n, targets);
                if (intersectionTypeVariable is not null)
                    InferWithPriority(n, source, intersectionTypeVariable, InferencePriority.NakedTypeVariable);
                return;
            }
            if (typeVariableCount == 1 && !inferenceCircularity)
            {
                var unmatched = sources.Where((_, i) => !matched[i]).ToList();
                if (unmatched.Count != 0)
                {
                    InferFromTypes(n, GetUnionType(unmatched), nakedTypeVariable!);
                    return;
                }
            }
        }
        else
        {
            foreach (var t in targets)
            {
                if (GetInferenceInfoForType(n, t) is not null)
                    typeVariableCount++;
                else
                    InferFromTypes(n, source, t);
            }
        }
        if ((targetFlags & TypeFlags.Intersection) != 0 && typeVariableCount == 1 || (targetFlags & TypeFlags.Intersection) == 0 && typeVariableCount > 0)
        {
            foreach (var t in targets)
            {
                if (GetInferenceInfoForType(n, t) is not null)
                    InferWithPriority(n, source, t, InferencePriority.NakedTypeVariable);
            }
        }
    }

    private static Type? GetSingleTypeVariableFromIntersectionTypes(InferenceState n, IReadOnlyList<Type> types)
    {
        Type? typeVariable = null;
        foreach (var t in types)
        {
            if ((t.Flags & TypeFlags.Intersection) == 0)
                return null;
            var v = t.Types().FirstOrDefault(u => GetInferenceInfoForType(n, u) is not null);
            if (v is null || typeVariable is not null && v != typeVariable)
                return null;
            typeVariable = v;
        }
        return typeVariable;
    }

    private void InferToMultipleTypesWithPriority(InferenceState n, Type source, IReadOnlyList<Type> targets, TypeFlags targetFlags, InferencePriority newPriority)
    {
        var savePriority = n.Priority;
        n.Priority |= newPriority;
        InferToMultipleTypes(n, source, targets, targetFlags);
        n.Priority = savePriority;
    }

    private void InferToConditionalType(InferenceState n, Type source, Type target)
    {
        if ((source.Flags & TypeFlags.Conditional) != 0)
        {
            var s = GetNonDistributedConditionalType(source);
            InferFromTypes(n, s.AsConditionalType().CheckType, target.AsConditionalType().CheckType);
            InferFromTypes(n, s.AsConditionalType().ExtendsType, target.AsConditionalType().ExtendsType);
            InferFromTypes(n, GetTrueTypeFromConditionalType(s), GetTrueTypeFromConditionalType(target));
            InferFromTypes(n, GetFalseTypeFromConditionalType(s), GetFalseTypeFromConditionalType(target));
        }
        else
        {
            Type[] targetTypes = [GetTrueTypeFromConditionalType(target), GetFalseTypeFromConditionalType(target)];
            InferToMultipleTypesWithPriority(n, source, targetTypes, target.Flags, n.Contravariant ? InferencePriority.ContravariantConditional : 0);
        }
    }

    private void InferFromGenericMappedTypes(InferenceState n, Type source, Type target)
    {
        InferFromTypes(n, GetConstraintTypeFromMappedType(source), GetConstraintTypeFromMappedType(target));
        InferFromTypes(n, GetTemplateTypeFromMappedType(source), GetTemplateTypeFromMappedType(target));
        var sourceNameType = GetNameTypeFromMappedType(source);
        var targetNameType = GetNameTypeFromMappedType(target);
        if (sourceNameType is not null && targetNameType is not null)
            InferFromTypes(n, sourceNameType, targetNameType);
    }

    private void InferFromObjectTypes(InferenceState n, Type source, Type target)
    {
        if ((source.ObjectFlags & ObjectFlags.Reference) != 0 && (target.ObjectFlags & ObjectFlags.Reference) != 0 &&
            (source.Target() == target.Target() || IsArrayType(source) && IsArrayType(target)))
        {
            InferFromReferenceTypeArguments(n, source, target);
            return;
        }
        if (IsGenericMappedType(source) && IsGenericMappedType(target))
            InferFromGenericMappedTypes(n, source, target);
        if ((target.ObjectFlags & ObjectFlags.Mapped) != 0 && target.AsMappedType().Declaration.NameTypeSlot is null)
        {
            var constraintType = GetConstraintTypeFromMappedType(target);
            if (InferToMappedType(n, source, target, constraintType))
                return;
        }
        if (TypesDefinitelyUnrelated(source, target))
            return;
        if (IsArrayOrTupleType(source))
        {
            if (IsTupleType(target))
            {
                var sourceArity = GetTypeReferenceArity(source);
                var targetArity = GetTypeReferenceArity(target);
                var elementTypes = GetTypeArguments(target);
                var elementInfos = target.TargetTupleType().ElementInfos;
                if (IsTupleType(source) && IsTupleTypeStructureMatching(source, target))
                {
                    for (var i = 0; i < targetArity; i++)
                        InferFromTypes(n, GetTypeArguments(source)[i], elementTypes[i]);
                    return;
                }
                var startLength = 0;
                var endLength = 0;
                if (IsTupleType(source))
                {
                    startLength = Math.Min(source.TargetTupleType().FixedLength, target.TargetTupleType().FixedLength);
                    if ((target.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0)
                        endLength = Math.Min(GetEndElementCount(source.TargetTupleType(), ElementFlags.Fixed), GetEndElementCount(target.TargetTupleType(), ElementFlags.Fixed));
                }
                for (var i = 0; i < startLength; i++)
                    InferFromTypes(n, GetTypeArguments(source)[i], elementTypes[i]);
                if (!IsTupleType(source) || sourceArity - startLength - endLength == 1 && (source.TargetTupleType().ElementInfos[startLength].Flags & ElementFlags.Rest) != 0)
                {
                    var restType = GetTypeArguments(source)[startLength];
                    for (var i = startLength; i < targetArity - endLength; i++)
                        InferFromTypes(n, (elementInfos[i].Flags & ElementFlags.Variadic) != 0 ? CreateArrayType(restType) : restType, elementTypes[i]);
                }
                else
                {
                    var middleLength = targetArity - startLength - endLength;
                    if (middleLength == 2)
                    {
                        if ((elementInfos[startLength].Flags & elementInfos[startLength + 1].Flags & ElementFlags.Variadic) != 0)
                        {
                            // Middle of target is [...T, ...U] and source is tuple type
                            var targetInfo = GetInferenceInfoForType(n, elementTypes[startLength]);
                            if (targetInfo is not null && targetInfo.ImpliedArity >= 0)
                            {
                                // Infer slices from source based on implied arity of T.
                                InferFromTypes(n, SliceTupleType(source, startLength, endLength + sourceArity - targetInfo.ImpliedArity), elementTypes[startLength]);
                                InferFromTypes(n, SliceTupleType(source, startLength + targetInfo.ImpliedArity, endLength), elementTypes[startLength + 1]);
                            }
                        }
                        else if ((elementInfos[startLength].Flags & ElementFlags.Variadic) != 0 && (elementInfos[startLength + 1].Flags & ElementFlags.Rest) != 0)
                        {
                            // Middle of target is [...T, ...rest] and source is tuple type
                            // if T is constrained by a fixed-size tuple we might be able to use its arity to infer T
                            if (GetInferenceInfoForType(n, elementTypes[startLength]) is { } info)
                            {
                                var constraint = GetBaseConstraintOfType(info.TypeParameter);
                                if (constraint is not null && IsTupleType(constraint) && (constraint.TargetTupleType().CombinedFlags & ElementFlags.Variable) == 0)
                                {
                                    var impliedArity = constraint.TargetTupleType().FixedLength;
                                    InferFromTypes(n, SliceTupleType(source, startLength, sourceArity - (startLength + impliedArity)), elementTypes[startLength]);
                                    if (GetElementTypeOfSliceOfTupleType(source, startLength + impliedArity, endLength, false, false) is { } restType)
                                        InferFromTypes(n, restType, elementTypes[startLength + 1]);
                                }
                            }
                        }
                        else if ((elementInfos[startLength].Flags & ElementFlags.Rest) != 0 && (elementInfos[startLength + 1].Flags & ElementFlags.Variadic) != 0)
                        {
                            // Middle of target is [...rest, ...T] and source is tuple type
                            // if T is constrained by a fixed-size tuple we might be able to use its arity to infer T
                            if (GetInferenceInfoForType(n, elementTypes[startLength + 1]) is { } info)
                            {
                                var constraint = GetBaseConstraintOfType(info.TypeParameter);
                                if (constraint is not null && IsTupleType(constraint) && (constraint.TargetTupleType().CombinedFlags & ElementFlags.Variable) == 0)
                                {
                                    var impliedArity = constraint.TargetTupleType().FixedLength;
                                    var endIndex = sourceArity - GetEndElementCount(target.TargetTupleType(), ElementFlags.Fixed);
                                    var startIndex = endIndex - impliedArity;
                                    if (startIndex >= startLength)
                                    {
                                        var trailingSlice = CreateTupleTypeEx([.. GetTypeArguments(source).Skip(startIndex).Take(endIndex - startIndex)],
                                            [.. source.TargetTupleType().ElementInfos.Skip(startIndex).Take(endIndex - startIndex)], false);
                                        if (GetElementTypeOfSliceOfTupleType(source, startLength, endLength + impliedArity, false, false) is { } restType)
                                            InferFromTypes(n, restType, elementTypes[startLength]);
                                        InferFromTypes(n, trailingSlice, elementTypes[startLength + 1]);
                                    }
                                }
                            }
                        }
                    }
                    else if (middleLength == 1 && (elementInfos[startLength].Flags & ElementFlags.Variadic) != 0)
                    {
                        var priority = (elementInfos[targetArity - 1].Flags & ElementFlags.Optional) != 0 ? InferencePriority.SpeculativeTuple : 0;
                        InferWithPriority(n, SliceTupleType(source, startLength, endLength), elementTypes[startLength], priority);
                    }
                    else if (middleLength == 1 && (elementInfos[startLength].Flags & ElementFlags.Rest) != 0)
                    {
                        var restType = GetElementTypeOfSliceOfTupleType(source, startLength, endLength, false, false);
                        if (restType is not null)
                            InferFromTypes(n, restType, elementTypes[startLength]);
                    }
                }
                for (var i = 0; i < endLength; i++)
                    InferFromTypes(n, GetTypeArguments(source)[sourceArity - i - 1], elementTypes[targetArity - i - 1]);
                return;
            }
            if (IsArrayType(target))
            {
                InferFromIndexTypes(n, source, target);
                return;
            }
        }
        InferFromProperties(n, source, target);
        InferFromSignatures(n, source, target, SignatureKind.Call);
        InferFromSignatures(n, source, target, SignatureKind.Construct);
        InferFromIndexTypes(n, source, target);
    }

    private void InferFromProperties(InferenceState n, Type source, Type target)
    {
        foreach (var targetProp in GetPropertiesOfObjectType(target))
        {
            var sourceProp = GetPropertyOfType(source, targetProp.Name);
            if (sourceProp is not null && !(sourceProp.Declarations ?? []).Any(skipDirectInferenceNodes.Contains))
            {
                InferFromTypes(n, RemoveMissingType(GetTypeOfSymbol(sourceProp), (sourceProp.Flags & SymbolFlags.Optional) != 0),
                    RemoveMissingType(GetTypeOfSymbol(targetProp), (targetProp.Flags & SymbolFlags.Optional) != 0));
            }
        }
    }

    private void InferFromSignatures(InferenceState n, Type source, Type target, SignatureKind kind)
    {
        var sourceSignatures = GetSignaturesOfType(source, kind);
        var sourceLen = sourceSignatures.Count;
        if (sourceLen > 0)
        {
            var targetSignatures = GetSignaturesOfType(target, kind);
            var targetLen = targetSignatures.Count;
            for (var i = 0; i < targetLen; i++)
            {
                var sourceIndex = Math.Max(sourceLen - targetLen + i, 0);
                InferFromSignature(n, GetBaseSignature(sourceSignatures[sourceIndex]), GetErasedSignature(targetSignatures[i]));
            }
        }
    }

    private void InferFromSignature(InferenceState n, Signature source, Signature target)
    {
        if ((source.Flags & SignatureFlags.IsNonInferrable) == 0)
        {
            var saveBivariant = n.Bivariant;
            var kind = target.Declaration?.Kind ?? Kind.Unknown;
            n.Bivariant = n.Bivariant || kind is Kind.MethodDeclaration or Kind.MethodSignature or Kind.Constructor;
            ApplyToParameterTypes(source, target, (s, t) => InferFromContravariantTypesIfStrictFunctionTypes(n, s, t));
            n.Bivariant = saveBivariant;
        }
        ApplyToReturnTypes(source, target, (s, t) => InferFromTypes(n, s, t));
    }

    internal void ApplyToParameterTypes(Signature source, Signature target, Action<Type, Type> callback)
    {
        var sourceCount = GetParameterCount(source);
        var targetCount = GetParameterCount(target);
        var sourceRestType = GetEffectiveRestType(source);
        var targetRestType = GetEffectiveRestType(target);
        var targetNonRestCount = targetRestType is not null ? targetCount - 1 : targetCount;
        var paramCount = sourceRestType is not null ? targetNonRestCount : Math.Min(sourceCount, targetNonRestCount);
        var sourceThisType = GetThisTypeOfSignature(source);
        if (sourceThisType is not null)
        {
            var targetThisType = GetThisTypeOfSignature(target);
            if (targetThisType is not null)
                callback(sourceThisType, targetThisType);
        }
        for (var i = 0; i < paramCount; i++)
            callback(GetTypeAtPosition(source, i), GetTypeAtPosition(target, i));
        if (targetRestType is not null)
            callback(GetRestTypeAtPosition(source, paramCount, IsConstTypeVariable(targetRestType, 0) && !SomeType(targetRestType, IsMutableArrayLikeType)), targetRestType);
    }

    internal void ApplyToReturnTypes(Signature source, Signature target, Action<Type, Type> callback)
    {
        var targetTypePredicate = GetTypePredicateOfSignature(target);
        if (targetTypePredicate is not null)
        {
            var sourceTypePredicate = GetTypePredicateOfSignature(source);
            if (sourceTypePredicate is not null && TypePredicateKindsMatch(sourceTypePredicate, targetTypePredicate) && sourceTypePredicate.Type is not null && targetTypePredicate.Type is not null)
            {
                callback(sourceTypePredicate.Type, targetTypePredicate.Type);
                return;
            }
        }
        var targetReturnType = GetReturnTypeOfSignature(target);
        if (CouldContainTypeVariables(targetReturnType))
            callback(GetReturnTypeOfSignature(source), targetReturnType);
    }

    private void InferFromIndexTypes(InferenceState n, Type source, Type target)
    {
        var priority = (source.ObjectFlags & target.ObjectFlags & ObjectFlags.Mapped) != 0 ? InferencePriority.HomomorphicMappedType : InferencePriority.None;
        var indexInfos = GetIndexInfosOfType(target);
        // Profile: a dictionary holds all its values as one type, undefined included where a key of it takes that.
        if (indexInfos is [{ KeyType: var taken }] && taken == StringType && GetDictionaryIndex(source) is { } held)
        {
            InferWithPriority(n, held.ValueType, indexInfos[0].ValueType, priority);
            return;
        }
        if (IsObjectTypeWithInferableIndex(source))
        {
            foreach (var targetInfo in indexInfos)
            {
                var propTypes = new List<Type>();
                foreach (var prop in GetPropertiesOfType(source))
                {
                    if (IsApplicableIndexType(GetLiteralTypeFromProperty(prop, TypeFlags.StringOrNumberLiteralOrUnique, false), targetInfo.KeyType))
                    {
                        var propType = GetTypeOfSymbol(prop);
                        propTypes.Add((prop.Flags & SymbolFlags.Optional) != 0 ? RemoveMissingOrUndefinedType(propType) : propType);
                    }
                }
                foreach (var info in GetIndexInfosOfType(source))
                {
                    if (IsApplicableIndexType(info.KeyType, targetInfo.KeyType))
                        propTypes.Add(info.ValueType);
                }
                if (propTypes.Count != 0)
                    InferWithPriority(n, GetUnionType(propTypes), targetInfo.ValueType, priority);
            }
        }
        foreach (var targetInfo in indexInfos)
        {
            var sourceInfo = GetApplicableIndexInfo(source, targetInfo.KeyType);
            if (sourceInfo is not null)
                InferWithPriority(n, sourceInfo.ValueType, targetInfo.ValueType, priority);
        }
    }

    private bool InferToMappedType(InferenceState n, Type source, Type target, Type constraintType)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((constraintType.Flags & TypeFlags.UnionOrIntersection) != 0)
        {
            var result = false;
            foreach (var t in constraintType.Types())
                result = InferToMappedType(n, source, target, t) || result;
            return result;
        }
        if ((constraintType.Flags & TypeFlags.Index) != 0)
        {
            // We're inferring from some source type S to a homomorphic mapped type { [P in keyof T]: X },
            // where T is a type variable. Use inferTypeForHomomorphicMappedType to infer a suitable source
            // type and then make a secondary inference from that type to T. We make a secondary inference
            // such that direct inferences to T get priority over inferences to Partial<T>, for example.
            var inference = GetInferenceInfoForType(n, constraintType.AsIndexType().TargetType);
            if (inference is not null && !inference.IsFixed && !IsFromInferenceBlockedSource(source))
            {
                var inferredType = InferTypeForHomomorphicMappedType(source, target, constraintType);
                if (inferredType is not null)
                {
                    // We assign a lower priority to inferences made from types containing non-inferrable
                    // types because we may only have a partial result (i.e. we may have failed to make
                    // reverse inferences for some properties).
                    InferWithPriority(n, inferredType, inference.TypeParameter,
                        (source.ObjectFlags & ObjectFlags.NonInferrableType) != 0 ? InferencePriority.PartialHomomorphicMappedType : InferencePriority.HomomorphicMappedType);
                }
            }
            return true;
        }
        if ((constraintType.Flags & TypeFlags.TypeParameter) != 0)
        {
            InferWithPriority(n, GetIndexTypeEx(source, patternForType.ContainsKey(source) ? IndexFlags.NoIndexSignatures : IndexFlags.None), constraintType, InferencePriority.MappedTypeConstraint);
            var extendedConstraint = GetConstraintOfType(constraintType);
            if (extendedConstraint is not null && InferToMappedType(n, source, target, extendedConstraint))
                return true;
            var propTypes = GetPropertiesOfType(source).Select(GetTypeOfSymbol);
            var indexTypes = GetIndexInfosOfType(source).Select(info => info != enumNumberIndexInfo ? info.ValueType : NeverType);
            InferFromTypes(n, GetUnionType([.. propTypes, .. indexTypes]), GetTemplateTypeFromMappedType(target));
            return true;
        }
        return false;
    }

    private bool TypesDefinitelyUnrelated(Type source, Type target)
    {
        if (IsTupleType(source) && IsTupleType(target))
            return TupleTypesDefinitelyUnrelated(source, target);
        return GetUnmatchedProperty(source, target, false, true) is not null && GetUnmatchedProperty(target, source, false, false) is not null;
    }

    private static bool TupleTypesDefinitelyUnrelated(Type source, Type target)
    {
        var s = source.TargetTupleType();
        var t = target.TargetTupleType();
        return (t.CombinedFlags & ElementFlags.Variadic) == 0 && t.MinLength > s.MinLength ||
            (t.CombinedFlags & ElementFlags.Variable) == 0 && ((s.CombinedFlags & ElementFlags.Variable) != 0 || t.FixedLength < s.FixedLength);
    }

    private static bool IsTupleTypeStructureMatching(Type t1, Type t2)
    {
        if (GetTypeReferenceArity(t1) != GetTypeReferenceArity(t2))
            return false;
        var infos1 = t1.TargetTupleType().ElementInfos;
        var infos2 = t2.TargetTupleType().ElementInfos;
        for (var i = 0; i < infos1.Count; i++)
        {
            if ((infos1[i].Flags & ElementFlags.Variable) != (infos2[i].Flags & ElementFlags.Variable))
                return false;
        }
        return true;
    }

    private bool IsTypeOrBaseIdenticalTo(Type s, Type t)
    {
        if (t == missingType)
            return s == t;
        return IsTypeIdenticalTo(s, t) ||
            (t.Flags & TypeFlags.String) != 0 && (s.Flags & TypeFlags.StringLiteral) != 0 ||
            (t.Flags & TypeFlags.Number) != 0 && (s.Flags & TypeFlags.NumberLiteral) != 0;
    }

    // A generator's steps are declared as interfaces of the profile's own that extend the iterator's
    // (lib.profile.d.ts), where TypeScript uses the iterator's: they match as those do, so that an
    // Iterable<T> infers T from what the generator yields and not from its completion.
    private bool IsTypeCloselyMatchedBy(Type s, Type t) =>
        t.Symbol?.Name is "IteratorYieldResult" or "IteratorReturnResult" && s.Symbol is { Name: "GeneratorYieldResult" or "GeneratorReturnResult" } step &&
            step == GetGlobalType(step.Name, 1, false).Symbol && t.Symbol == GetGlobalType(t.Symbol.Name, 1, false).Symbol &&
            (step.Name, t.Symbol.Name) is ("GeneratorYieldResult", "IteratorYieldResult") or ("GeneratorReturnResult", "IteratorReturnResult") ||
        (s.Flags & TypeFlags.Object) != 0 && (t.Flags & TypeFlags.Object) != 0 && s.Symbol is not null && s.Symbol == t.Symbol ||
        s.Alias is not null && t.Alias is not null && s.Alias.TypeArguments is { Count: > 0 } && s.Alias.Symbol == t.Alias.Symbol;

    private Type CreateEmptyObjectTypeFromStringLiteral(Type t)
    {
        var members = new SymbolTable();
        foreach (var u in t.Distributed())
        {
            if ((u.Flags & TypeFlags.StringLiteral) == 0)
                continue;
            var name = GetStringLiteralValue(u);
            var literalProp = NewSymbol(SymbolFlags.Property, name);
            ValueSymbolLinksOf(literalProp).ResolvedType = AnyType;
            if (u.Symbol is not null)
            {
                literalProp.Declarations = u.Symbol.Declarations;
                literalProp.ValueDeclaration = u.Symbol.ValueDeclaration;
            }
            members.Set(name, literalProp);
        }
        List<IndexInfo>? indexInfos = (t.Flags & TypeFlags.String) != 0 ? [NewIndexInfo(StringType, emptyObjectType, false, null, null)] : null;
        return NewAnonymousType(null, members, null, null, indexInfos);
    }

    internal InferenceContext NewInferenceContext(IReadOnlyList<Type> typeParameters, Signature? signature, InferenceFlags flags, TypeComparerFn? compareTypes) =>
        NewInferenceContextWorker([.. typeParameters.Select(tp => new InferenceInfo(tp))], signature, flags, compareTypes ?? CompareTypesAssignable);

    internal InferenceContext? CloneInferenceContext(InferenceContext? n, InferenceFlags extraFlags) =>
        n is null ? null : NewInferenceContextWorker([.. n.Inferences.Select(i => i.Clone())], n.Signature, n.Flags | extraFlags, n.CompareTypes);

    private InferenceContext? CloneInferredPartOfContext(InferenceContext n)
    {
        var inferences = n.Inferences.Where(HasInferenceCandidates).ToList();
        if (inferences.Count == 0)
            return null;
        return NewInferenceContextWorker([.. inferences.Select(i => i.Clone())], n.Signature, n.Flags, n.CompareTypes);
    }

    private InferenceContext NewInferenceContextWorker(List<InferenceInfo> inferences, Signature? signature, InferenceFlags flags, TypeComparerFn compareTypes)
    {
        var n = new InferenceContext { Inferences = inferences, Signature = signature, Flags = flags, CompareTypes = compareTypes };
        var typeParameters = inferences.Select(i => i.TypeParameter).ToList();
        n.Mapper = new InferenceTypeMapper(typeParameters, (i, fixing) => MapInference(n, i, fixing), true);
        n.NonFixingMapper = new InferenceTypeMapper(typeParameters, (i, fixing) => MapInference(n, i, fixing), false);
        return n;
    }

    private Type MapInference(InferenceContext n, int index, bool fixing)
    {
        var inference = n.Inferences[index];
        if (fixing && !inference.IsFixed)
        {
            // Before we commit to a particular inference (and thus lock out any further inferences),
            // we infer from any intra-expression inference sites we have collected.
            InferFromIntraExpressionSites(n);
            ClearCachedInferences(n.Inferences);
            inference.IsFixed = true;
        }
        return GetInferredType(n, index);
    }

    private ArrayToSingleTypeMapper NewBackreferenceMapper(InferenceContext context, int index) =>
        new ArrayToSingleTypeMapper([.. context.Inferences.Skip(index).Select(i => i.TypeParameter)], UnknownType);

    internal Type GetInferredType(InferenceContext n, int index)
    {
        var inference = n.Inferences[index];
        if (inference.InferredType is null)
        {
            if (inference.TypeParameter == ErrorType)
                return inference.TypeParameter;
            Type? inferredType = null;
            Type? fallbackType = null;
            if (n.Signature is not null)
            {
                var inferredCovariantType = inference.Candidates.Count != 0 ? GetCovariantInference(inference, n.Signature) : null;
                var inferredContravariantType = inference.ContraCandidates.Count != 0 ? GetContravariantInference(inference) : null;
                if (inferredCovariantType is not null || inferredContravariantType is not null)
                {
                    var preferCovariantType = inferredCovariantType is not null && (inferredContravariantType is null ||
                        (inferredCovariantType.Flags & (TypeFlags.Never | TypeFlags.Any)) == 0 &&
                        inference.ContraCandidates.Any(t => IsTypeAssignableTo(inferredCovariantType, t)) &&
                        n.Inferences.All(other => other != inference && GetConstraintOfTypeParameter(other.TypeParameter) != inference.TypeParameter ||
                            other.Candidates.All(t => IsTypeAssignableTo(t, inferredCovariantType))));
                    if (preferCovariantType)
                    {
                        inferredType = inferredCovariantType;
                        fallbackType = inferredContravariantType;
                    }
                    else
                    {
                        inferredType = inferredContravariantType;
                        fallbackType = inferredCovariantType;
                    }
                }
                else if ((n.Flags & InferenceFlags.NoDefault) != 0)
                {
                    inferredType = silentNeverType;
                }
                else
                {
                    var defaultType = GetDefaultFromTypeParameter(inference.TypeParameter);
                    if (defaultType is not null)
                        inferredType = InstantiateType(defaultType, TypeMapper.MergeTypeMappers(NewBackreferenceMapper(n, index), n.NonFixingMapper));
                }
            }
            else
            {
                inferredType = GetTypeFromInference(inference);
            }
            inference.InferredType = inferredType ?? ((n.Flags & InferenceFlags.AnyDefault) != 0 ? AnyType : UnknownType);
            var constraint = GetConstraintOfTypeParameter(inference.TypeParameter);
            if (constraint is not null)
            {
                var instantiatedConstraint = InstantiateType(constraint, n.NonFixingMapper)!;
                if (inferredType is not null && ((n.Flags & InferenceFlags.NoConstraintChecks) == 0 || inference.Priority == InferencePriority.ReturnType))
                {
                    var constraintWithThis = GetTypeWithThisArgument(instantiatedConstraint, inferredType, false);
                    if (n.CompareTypes(inferredType, constraintWithThis, false) == Ternary.False)
                    {
                        Type? filteredByConstraint = null;
                        if (inference.Priority == InferencePriority.ReturnType)
                            filteredByConstraint = MapType(inferredType, t => n.CompareTypes(t, constraintWithThis, false) != Ternary.False ? t : NeverType);
                        inferredType = filteredByConstraint is not null && (filteredByConstraint.Flags & TypeFlags.Never) == 0 ? filteredByConstraint : null;
                    }
                }
                inferredType ??= fallbackType is not null && n.CompareTypes(fallbackType, GetTypeWithThisArgument(instantiatedConstraint, fallbackType, false), false) != Ternary.False
                    ? fallbackType
                    : instantiatedConstraint;
                inference.InferredType = inferredType;
            }
            ClearActiveMapperCaches();
        }
        return inference.InferredType;
    }

    private void ClearActiveMapperCaches()
    {
        foreach (var cache in activeTypeMappersCaches)
            cache.Clear();
    }

    internal List<Type> GetInferredTypes(InferenceContext n)
    {
        var result = new List<Type>(n.Inferences.Count);
        for (var i = 0; i < n.Inferences.Count; i++)
            result.Add(GetInferredType(n, i));
        return result;
    }

    internal static TypeMapper? GetMapperFromContext(InferenceContext? n) => n?.Mapper;

    private TypeMapper CreateOuterReturnMapper(InferenceContext context)
    {
        if (context.OuterReturnMapper is null)
        {
            var mapper = CloneInferenceContext(context, InferenceFlags.None)!.Mapper;
            if (context.ReturnMapper is not null)
                mapper = new MergedTypeMapper(context.ReturnMapper, mapper);
            context.OuterReturnMapper = mapper;
        }
        return context.OuterReturnMapper;
    }

    private Type GetCovariantInference(InferenceInfo inference, Signature signature)
    {
        var candidates = UnionObjectAndArrayLiteralCandidates(inference.Candidates);
        var primitiveConstraint = HasPrimitiveConstraint(inference.TypeParameter) || IsConstTypeVariable(inference.TypeParameter, 0);
        var widenLiteralTypes = !primitiveConstraint && inference.TopLevel && (inference.IsFixed || !IsTypeParameterAtTopLevelInReturnType(signature, inference.TypeParameter));
        List<Type> baseCandidates;
        if (primitiveConstraint)
            baseCandidates = [.. candidates.Select(GetRegularTypeOfLiteralType)];
        else if (widenLiteralTypes)
            baseCandidates = [.. candidates.Select(GetWidenedLiteralType)];
        else
            baseCandidates = candidates;
        var unwidenedType = (inference.Priority & InferencePriority.PriorityImpliesCombination) != 0
            ? GetUnionTypeEx(baseCandidates, UnionReduction.Subtype, null, null)
            : GetCommonSupertype(baseCandidates);
        return GetWidenedType(unwidenedType);
    }

    private Type GetContravariantInference(InferenceInfo inference) =>
        (inference.Priority & InferencePriority.PriorityImpliesCombination) != 0
            ? GetIntersectionType(inference.ContraCandidates)
            : GetCommonSubtype(inference.ContraCandidates);

    private List<Type> UnionObjectAndArrayLiteralCandidates(List<Type> candidates)
    {
        if (candidates.Count > 1)
        {
            var objectLiterals = candidates.Where(IsObjectOrArrayLiteralType).ToList();
            if (objectLiterals.Count != 0)
            {
                var literalsType = GetUnionTypeEx(objectLiterals, UnionReduction.Subtype, null, null);
                return [.. candidates.Where(t => !IsObjectOrArrayLiteralType(t)), literalsType];
            }
        }
        return candidates;
    }

    private bool HasPrimitiveConstraint(Type t)
    {
        var constraint = GetConstraintOfTypeParameter(t);
        if (constraint is not null)
        {
            if ((constraint.Flags & TypeFlags.Conditional) != 0)
                constraint = GetDefaultConstraintOfConditionalType(constraint);
            return MaybeTypeOfKind(constraint, TypeFlags.Primitive | TypeFlags.Index | TypeFlags.TemplateLiteral | TypeFlags.StringMapping);
        }
        return false;
    }

    private bool IsTypeParameterAtTopLevel(Type t, Type tp, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return t == tp ||
            (t.Flags & TypeFlags.UnionOrIntersection) != 0 && t.Types().Any(u => IsTypeParameterAtTopLevel(u, tp, depth)) ||
            depth < 3 && (t.Flags & TypeFlags.Conditional) != 0 &&
            (IsTypeParameterAtTopLevel(GetTrueTypeFromConditionalType(t), tp, depth + 1) || IsTypeParameterAtTopLevel(GetFalseTypeFromConditionalType(t), tp, depth + 1));
    }

    private bool IsTypeParameterAtTopLevelInReturnType(Signature signature, Type typeParameter)
    {
        var typePredicate = GetTypePredicateOfSignature(signature);
        if (typePredicate is not null)
            return typePredicate.Type is not null && IsTypeParameterAtTopLevel(typePredicate.Type, typeParameter, 0);
        return IsTypeParameterAtTopLevel(GetReturnTypeOfSignature(signature), typeParameter, 0);
    }

    private Type? GetTypeFromInference(InferenceInfo inference)
    {
        if (inference.Candidates.Count != 0)
            return GetUnionTypeEx(inference.Candidates, UnionReduction.Subtype, null, null);
        if (inference.ContraCandidates.Count != 0)
            return GetIntersectionType(inference.ContraCandidates);
        return null;
    }

    private static InferenceInfo? GetInferenceInfoForType(InferenceState n, Type t)
    {
        if ((t.Flags & TypeFlags.TypeVariable) != 0)
        {
            t = GetNonDistributedTypeParameter(t);
            foreach (var inference in n.Inferences)
            {
                if (t == inference.TypeParameter)
                    return inference;
            }
        }
        return null;
    }

    internal Type GetCommonSupertype(List<Type> types)
    {
        if (types.Count == 1)
            return types[0];
        var primaryTypes = strictNullChecks ? types.Select(t => FilterType(t, u => (u.Flags & TypeFlags.Nullable) == 0)).ToList() : types;
        var supertype = LiteralTypesWithSameBaseType(primaryTypes) ? GetUnionType(primaryTypes) : GetSingleCommonSupertype(primaryTypes);
        if (primaryTypes.SequenceEqual(types))
            return supertype;
        return GetNullableType(supertype, GetCombinedTypeFlags(types) & TypeFlags.Nullable);
    }

    private Type GetSingleCommonSupertype(List<Type> types)
    {
        var candidate = FindLeftmostType(types, IsTypeStrictSubtypeOf);
        if (types.All(t => t == candidate || IsTypeStrictSubtypeOf(t, candidate)))
            return candidate;
        return FindLeftmostType(types, IsTypeSubtypeOf);
    }

    private static Type FindLeftmostType(List<Type> types, Func<Type, Type, bool> f)
    {
        Type? candidate = null;
        foreach (var t in types)
        {
            if (candidate is null || f(candidate, t))
                candidate = t;
        }
        return candidate!;
    }

    private Type GetCommonSubtype(List<Type> types)
    {
        Type? subtype = null;
        foreach (var t in types)
        {
            if (subtype is null || IsTypeSubtypeOf(t, subtype))
                subtype = t;
        }
        return subtype!;
    }

    private static TypeFlags GetCombinedTypeFlags(IReadOnlyList<Type> types)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var flags = TypeFlags.None;
        foreach (var t in types)
            flags |= (t.Flags & TypeFlags.Union) != 0 ? GetCombinedTypeFlags(t.Types()) : t.Flags;
        return flags;
    }

    private bool LiteralTypesWithSameBaseType(List<Type> types)
    {
        Type? commonBaseType = null;
        foreach (var t in types)
        {
            if ((t.Flags & TypeFlags.Never) == 0)
            {
                var baseType = GetBaseTypeOfLiteralType(t);
                commonBaseType ??= baseType;
                if (baseType == t || baseType != commonBaseType)
                    return false;
            }
        }
        return true;
    }

    private bool IsFromInferenceBlockedSource(Type t) =>
        t.Symbol is not null && (t.Symbol.Declarations ?? []).Any(skipDirectInferenceNodes.Contains);

    private static void ClearCachedInferences(List<InferenceInfo> inferences)
    {
        foreach (var inference in inferences)
        {
            if (!inference.IsFixed)
                inference.InferredType = null;
        }
    }

    internal static bool HasInferenceCandidates(InferenceInfo info) => info.Candidates.Count != 0 || info.ContraCandidates.Count != 0;

    internal static bool HasInferenceCandidatesOrDefault(InferenceInfo info) => HasInferenceCandidates(info) || HasTypeParameterDefault(info.TypeParameter);

    private void InferToTemplateLiteralType(InferenceState n, Type source, TemplateLiteralType target)
    {
        var matches = InferTypesFromTemplateLiteralType(source, target, CompareTypesAssignable);
        var types = target.TypeList;
        // When the target template literal contains only placeholders (meaning that inference is intended to extract
        // single characters and remainder strings) and inference fails to produce matches, we want to infer 'never' for
        // each placeholder such that instantiation with the inferred value(s) produces 'never', a type for which an
        // assignment check will fail. If we make no inferences, we'll likely end up with the constraint 'string' which,
        // upon instantiation, would collapse all the placeholders to just 'string', and an assignment check might
        // succeed. That would be a pointless and confusing outcome.
        if (matches is { Count: > 0 } || target.Texts.All(static s => s == ""))
        {
            for (var i = 0; i < types.Count; i++)
            {
                var t = types[i];
                var s = matches is { Count: > 0 } ? matches[i] : NeverType;
                // If we are inferring from a string literal type to a type variable whose constraint includes one of the
                // allowed template literal placeholder types, infer from a literal type corresponding to the constraint.
                if ((s.Flags & TypeFlags.StringLiteral) != 0 && (t.Flags & TypeFlags.TypeVariable) != 0)
                {
                    if (GetInferenceInfoForType(n, t) is { } inferenceContext)
                    {
                        var constraint = GetBaseConstraintOfType(inferenceContext.TypeParameter);
                        if (constraint is not null && !IsTypeAny(constraint))
                        {
                            var allTypeFlags = TypeFlags.None;
                            foreach (var u in constraint.Distributed())
                                allTypeFlags |= u.Flags;
                            // If the constraint contains `string`, we don't need to look for a more preferred type
                            if ((allTypeFlags & TypeFlags.String) == 0)
                            {
                                var str = GetStringLiteralValue(s);
                                // If the type contains `number` or a number literal and the string isn't a valid number, exclude numbers
                                if ((allTypeFlags & TypeFlags.NumberLike) != 0 && !IsValidNumberString(str, true))
                                    allTypeFlags &= ~TypeFlags.NumberLike;
                                // If the type contains `bigint` or a bigint literal and the string isn't a valid bigint, exclude bigints
                                if ((allTypeFlags & TypeFlags.BigIntLike) != 0 && !IsValidBigIntString(str, true))
                                    allTypeFlags &= ~TypeFlags.BigIntLike;
                                Type Choose(Type left, Type right)
                                {
                                    if ((right.Flags & allTypeFlags) == 0)
                                        return left;
                                    if ((left.Flags & TypeFlags.String) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.String) != 0)
                                        return s;
                                    if ((left.Flags & TypeFlags.TemplateLiteral) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.TemplateLiteral) != 0 && IsTypeMatchedByTemplateLiteralType(s, right.AsTemplateLiteralType(), CompareTypesAssignable))
                                        return s;
                                    if ((left.Flags & TypeFlags.StringMapping) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.StringMapping) != 0 && str == ApplyStringMapping(right.Symbol!, str))
                                        return s;
                                    if ((left.Flags & TypeFlags.StringLiteral) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.StringLiteral) != 0 && GetStringLiteralValue(right) == str)
                                        return right;
                                    if ((left.Flags & TypeFlags.Number) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.Number) != 0)
                                        return GetNumberLiteralType(JsNumber.FromString(str));
                                    if ((left.Flags & TypeFlags.Enum) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.Enum) != 0)
                                        return GetNumberLiteralType(JsNumber.FromString(str));
                                    if ((left.Flags & TypeFlags.NumberLiteral) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.NumberLiteral) != 0 && GetNumberLiteralValue(right) == JsNumber.FromString(str))
                                        return right;
                                    if ((left.Flags & TypeFlags.BigInt) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.BigInt) != 0)
                                        return ParseBigIntLiteralType(str);
                                    if ((left.Flags & TypeFlags.BigIntLiteral) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.BigIntLiteral) != 0 && GetBigIntLiteralValue(right).ToString() == str)
                                        return right;
                                    if ((left.Flags & TypeFlags.Boolean) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.Boolean) != 0)
                                        return str switch { "true" => trueType, "false" => falseType, _ => BooleanType };
                                    if ((left.Flags & TypeFlags.BooleanLiteral) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.BooleanLiteral) != 0 && (GetBooleanLiteralValue(right) ? "true" : "false") == str)
                                        return right;
                                    if ((left.Flags & TypeFlags.Undefined) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.Undefined) != 0 && right.AsIntrinsicType().IntrinsicName == str)
                                        return right;
                                    if ((left.Flags & TypeFlags.Null) != 0)
                                        return left;
                                    if ((right.Flags & TypeFlags.Null) != 0 && right.AsIntrinsicType().IntrinsicName == str)
                                        return right;
                                    return left;
                                }
                                var matchingType = NeverType;
                                foreach (var u in constraint.Distributed())
                                    matchingType = Choose(matchingType, u);
                                if ((matchingType.Flags & TypeFlags.Never) == 0)
                                {
                                    InferFromTypes(n, matchingType, t);
                                    continue;
                                }
                            }
                        }
                    }
                }
                InferFromTypes(n, s, t);
            }
        }
    }

    // ---- reverse mapped types ----------------------------------------------------------------------------

    private readonly Dictionary<(int SourceId, int TargetId, int ConstraintId), Type?> reverseMappedCache = [];
    private readonly Dictionary<(int SourceId, int TargetId, int ConstraintId), Type?> reverseHomomorphicMappedCache = [];
    private readonly List<Type> reverseMappedSourceStack = [];
    private readonly List<Type> reverseMappedTargetStack = [];
    private ExpandingFlags reverseExpandingFlags;

    // Infer a suitable input type for a homomorphic mapped type { [P in keyof T]: X }. We construct
    // an object type with the same set of properties as the source type, where the type of each
    // property is computed by inferring from the source property type to X for the type
    // variable T[P] (i.e. we treat the type T[P] as the type variable we're inferring for).
    internal Type? InferTypeForHomomorphicMappedType(Type source, Type target, Type constraint)
    {
        var key = (source.Id, target.Id, constraint.Id);
        if (reverseHomomorphicMappedCache.TryGetValue(key, out var cached) && cached is not null)
            return cached;
        var t = CreateReverseMappedType(source, target, constraint);
        reverseHomomorphicMappedCache[key] = t;
        return t;
    }

    private Type? CreateReverseMappedType(Type source, Type target, Type constraint)
    {
        // We consider a source type reverse mappable if it has a string index signature or if
        // it has one or more properties and is of a partially inferable type.
        if (!(GetIndexInfoOfType(source, StringType) is not null || GetPropertiesOfType(source).Count != 0 && IsPartiallyInferableType(source)))
            return null;
        // For arrays and tuples we infer new arrays and tuples where the reverse mapping has been
        // applied to the element type(s).
        if (IsArrayType(source))
        {
            var elementType = InferReverseMappedType(GetTypeArguments(source)[0], target, constraint);
            if (elementType is null)
                return null;
            return CreateArrayTypeEx(elementType, IsReadonlyArrayType(source));
        }
        if (IsTupleType(source))
        {
            var elementTypes = GetElementTypes(source).Select(t => InferReverseMappedType(t, target, constraint)).ToList();
            if (!elementTypes.All(static t => t is not null))
                return null;
            IReadOnlyList<TupleElementInfo> elementInfos = source.TargetTupleType().ElementInfos;
            if ((GetMappedTypeModifiers(target) & MappedTypeModifiers.IncludeOptional) != 0)
            {
                elementInfos = [.. elementInfos.Select(static info => (info.Flags & ElementFlags.Optional) != 0
                    ? new TupleElementInfo(ElementFlags.Required, info.LabeledDeclaration)
                    : info)];
            }
            return CreateTupleTypeEx([.. elementTypes.Select(static t => t!)], [.. elementInfos], source.TargetTupleType().Readonly);
        }
        // For all other object types we infer a new object type where the reverse mapping has been
        // applied to the type of each property.
        var reversed = NewObjectType(ObjectFlags.ReverseMapped | ObjectFlags.Anonymous, null);
        reversed.AsReverseMappedType().Source = source;
        reversed.AsReverseMappedType().MappedType = target;
        reversed.AsReverseMappedType().ConstraintType = constraint;
        return reversed;
    }

    // We consider a type to be partially inferable if it isn't marked non-inferable or if it is
    // an object literal type with at least one property of an inferable type. For example, an object
    // literal { a: 123, b: x => true } is marked non-inferable because it contains a context sensitive
    // arrow function, but is considered partially inferable because property 'a' has an inferable type.
    private bool IsPartiallyInferableType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.ObjectFlags & ObjectFlags.NonInferrableType) == 0 ||
            IsObjectLiteralType(t) && GetPropertiesOfType(t).Any(prop => IsPartiallyInferableType(GetTypeOfSymbol(prop))) ||
            IsTupleType(t) && GetElementTypes(t).Any(IsPartiallyInferableType);
    }

    private Type? InferReverseMappedType(Type source, Type target, Type constraint)
    {
        var key = (source.Id, target.Id, constraint.Id);
        if (reverseMappedCache.TryGetValue(key, out var cached))
            return cached ?? UnknownType;
        reverseMappedSourceStack.Add(source);
        reverseMappedTargetStack.Add(target);
        var saveExpandingFlags = reverseExpandingFlags;
        if (IsDeeplyNestedType(source, reverseMappedSourceStack, 2))
            reverseExpandingFlags |= ExpandingFlags.Source;
        if (IsDeeplyNestedType(target, reverseMappedTargetStack, 2))
            reverseExpandingFlags |= ExpandingFlags.Target;
        Type? t = null;
        if (reverseExpandingFlags != ExpandingFlags.Both)
            t = InferReverseMappedTypeWorker(source, target, constraint);
        reverseMappedSourceStack.RemoveAt(reverseMappedSourceStack.Count - 1);
        reverseMappedTargetStack.RemoveAt(reverseMappedTargetStack.Count - 1);
        reverseExpandingFlags = saveExpandingFlags;
        reverseMappedCache[key] = t;
        return t;
    }

    private Type InferReverseMappedTypeWorker(Type source, Type target, Type constraint)
    {
        var typeParameter = GetIndexedAccessType(constraint.AsIndexType().TargetType, GetTypeParameterFromMappedType(target));
        var templateType = GetTemplateTypeFromMappedType(target);
        var inference = new InferenceInfo(typeParameter);
        InferTypes([inference], source, templateType, InferencePriority.None, false);
        return GetWidenedType(GetTypeFromInference(inference) ?? UnknownType);
    }

    private void ResolveReverseMappedTypeMembers(Type t)
    {
        var r = t.AsReverseMappedType();
        var indexInfo = GetIndexInfoOfType(r.Source, StringType);
        var modifiers = GetMappedTypeModifiers(r.MappedType);
        var readonlyMask = (modifiers & MappedTypeModifiers.IncludeReadonly) == 0;
        var optionalMask = (modifiers & MappedTypeModifiers.IncludeOptional) != 0 ? SymbolFlags.None : SymbolFlags.Optional;
        List<IndexInfo>? indexInfos = null;
        if (indexInfo is not null)
            indexInfos = [NewIndexInfo(StringType, InferReverseMappedType(indexInfo.ValueType, r.MappedType, r.ConstraintType) ?? UnknownType, readonlyMask && indexInfo.IsReadonly, null, null)];
        var members = new SymbolTable();
        var limitedConstraint = GetLimitedConstraint(t);
        foreach (var prop in GetPropertiesOfType(r.Source))
        {
            // Private and protected properties are never produced by keyof, so they have no counterpart in a
            // reverse mapped type. Copying them would surface them as public properties of the inferred type.
            if ((GetDeclarationModifierFlagsFromSymbol(prop) & ModifierFlags.NonPublicAccessibilityModifier) != 0)
                continue;
            // In case of a reverse mapped type with an intersection constraint, if we were able to
            // extract the filtering type literals we skip those properties that are not assignable to them,
            // because the extra properties wouldn't get through the application of the mapped type anyway
            if (limitedConstraint is not null)
            {
                var propertyNameType = GetLiteralTypeFromProperty(prop, TypeFlags.StringOrNumberLiteralOrUnique, false);
                if (!IsTypeAssignableTo(propertyNameType, limitedConstraint))
                    continue;
            }
            var checkFlags = CheckFlags.ReverseMapped | (readonlyMask && IsReadonlySymbol(prop) ? CheckFlags.Readonly : CheckFlags.None);
            var inferredProp = NewSymbolEx(SymbolFlags.Property | prop.Flags & optionalMask, prop.Name, checkFlags);
            inferredProp.Declarations = prop.Declarations;
            ValueSymbolLinksOf(inferredProp).NameType = ValueSymbolLinksOf(prop).NameType;
            var links = ReverseMappedSymbolLinksOf(inferredProp);
            links.PropertyType = GetTypeOfSymbol(prop);
            var constraintTarget = r.ConstraintType.AsIndexType().TargetType;
            if ((constraintTarget.Flags & TypeFlags.IndexedAccess) != 0 && (constraintTarget.AsIndexedAccessType().ObjectType.Flags & TypeFlags.TypeParameter) != 0 &&
                (constraintTarget.AsIndexedAccessType().IndexType.Flags & TypeFlags.TypeParameter) != 0)
            {
                // A reverse mapping of `{[K in keyof T[K_1]]: T[K_1]}` is the same as that of `{[K in keyof T]: T}`, since all we care about is
                // inferring to the "type parameter" (or indexed access) shared by the constraint and template. So, to reduce the number of
                // type identities produced, we simplify such indexed access occurrences
                var newTypeParam = constraintTarget.AsIndexedAccessType().ObjectType;
                var newMappedType = ReplaceIndexedAccess(r.MappedType, constraintTarget, newTypeParam);
                links.MappedType = newMappedType;
                links.ConstraintType = GetIndexType(newTypeParam);
            }
            else
            {
                links.MappedType = r.MappedType;
                links.ConstraintType = r.ConstraintType;
            }
            members.Set(prop.Name, inferredProp);
        }
        SetStructuredTypeMembers(t, members, null, null, indexInfos);
    }

    private Type GetTypeOfReverseMappedSymbol(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.ResolvedType is null)
        {
            var reverseLinks = ReverseMappedSymbolLinksOf(symbol);
            links.ResolvedType = InferReverseMappedType(reverseLinks.PropertyType!, reverseLinks.MappedType!, reverseLinks.ConstraintType!) ?? UnknownType;
        }
        return links.ResolvedType;
    }

    // If the original mapped type had an intersection constraint we extract its components,
    // and we make an attempt to do so even if the intersection has been reduced to a union.
    // This entire process allows us to possibly retrieve the filtering type literals.
    // e.g. { [K in keyof U & ("a" | "b") ] } -> "a" | "b"
    private Type? GetLimitedConstraint(Type t)
    {
        var constraint = GetConstraintTypeFromMappedType(t.AsReverseMappedType().MappedType);
        if ((constraint.Flags & (TypeFlags.Union | TypeFlags.Intersection)) == 0)
            return null;
        var origin = (constraint.Flags & TypeFlags.Union) != 0 ? constraint.AsUnionType().Origin : constraint;
        if (origin is null || (origin.Flags & TypeFlags.Intersection) == 0)
            return null;
        var constraintType = t.AsReverseMappedType().ConstraintType;
        var limitedConstraint = GetIntersectionType([.. origin.Types().Where(u => u != constraintType)]);
        return limitedConstraint != NeverType ? limitedConstraint : null;
    }

    private Type ReplaceIndexedAccess(Type instantiable, Type t, Type replacement) =>
        // map type.indexType to 0
        // map type.objectType to `[TReplacement]`
        // thus making the indexed access `[TReplacement][0]` or `TReplacement`
        InstantiateType(instantiable, TypeMapper.NewTypeMapper([t.AsIndexedAccessType().IndexType, t.AsIndexedAccessType().ObjectType], [GetNumberLiteralType(0), CreateTupleType([replacement])]))!;

    // checker.go
    private Type InstantiateReverseMappedType(Type t, TypeMapper m)
    {
        var r = t.AsReverseMappedType();
        var innerMappedType = InstantiateType(r.MappedType, m)!;
        if ((innerMappedType.ObjectFlags & ObjectFlags.Mapped) == 0)
            return t;
        var innerIndexType = InstantiateType(r.ConstraintType, m)!;
        if ((innerIndexType.Flags & TypeFlags.Index) == 0)
            return t;
        // Nested invocation of `inferTypeForHomomorphicMappedType` or the `source` instantiated into something unmappable
        return InferTypeForHomomorphicMappedType(InstantiateType(r.Source, m)!, innerMappedType, innerIndexType) ?? t;
    }

    // ---- intra-expression inference sites -------------------------------------------------------------------

    internal static void AddIntraExpressionInferenceSite(InferenceContext n, Node node, Type t) =>
        (n.IntraExpressionInferenceSites ??= []).Add(new IntraExpressionInferenceSite(node, t));

    // We collect intra-expression inference sites within object and array literals to handle cases where
    // inferred types flow between context sensitive element expressions. For example:
    //
    //	declare function foo<T>(arg: [(n: number) => T, (x: T) => void]): void;
    //	foo([_a => 0, n => n.toFixed()]);
    //
    // Above, both arrow functions in the tuple argument are context sensitive, thus both are omitted from the
    // pass that collects inferences from the non-context sensitive parts of the arguments. In the subsequent
    // pass where nothing is omitted, we need to commit to an inference for T in order to contextually type the
    // parameter in the second arrow function, but we want to first infer from the return type of the first
    // arrow function. This happens automatically when the arrow functions are discrete arguments (because we
    // infer from each argument before processing the next), but when the arrow functions are elements of an
    // object or array literal, we need to perform intra-expression inferences early.
    private void InferFromIntraExpressionSites(InferenceContext n)
    {
        if (n.IntraExpressionInferenceSites is { } sites)
        {
            foreach (var site in sites)
            {
                var contextualType = site.Node.Kind == Kind.MethodDeclaration
                    ? GetContextualTypeForObjectLiteralMethod(site.Node, ContextFlags.NoConstraints)
                    : GetContextualType(site.Node, ContextFlags.NoConstraints);
                if (contextualType is not null)
                    InferTypes(n.Inferences, site.Type, contextualType, InferencePriority.None, false);
            }
        }
        n.IntraExpressionInferenceSites = null;
    }

    // ---- generic function arguments (checker.go) ------------------------------------------------------------

    private static bool HasOverlappingInferences(List<InferenceInfo> a, List<InferenceInfo> b)
    {
        for (var i = 0; i < a.Count; i++)
        {
            if (HasInferenceCandidates(a[i]) && HasInferenceCandidates(b[i]))
                return true;
        }
        return false;
    }

    private static void MergeInferences(List<InferenceInfo> target, List<InferenceInfo> source)
    {
        for (var i = 0; i < target.Count; i++)
        {
            if (!HasInferenceCandidates(target[i]) && HasInferenceCandidates(source[i]))
                target[i] = source[i];
        }
    }

    private Type InstantiateTypeWithSingleGenericCallSignature(Node node, Type t, CheckMode checkMode) =>
        (checkMode & (CheckMode.Inferential | CheckMode.SkipGenericFunctions)) == 0 ? t : InstantiateTypeWithSingleGenericCallSignatureWorker(node, t, checkMode);

    // Apart, for the closures that it makes on entry: nearly every expression is asked for.
    private Type InstantiateTypeWithSingleGenericCallSignatureWorker(Node node, Type t, CheckMode checkMode)
    {
        var callSignature = GetSingleSignature(t, SignatureKind.Call, true);
        var constructSignature = GetSingleSignature(t, SignatureKind.Construct, true);
        var signature = callSignature ?? constructSignature;
        if (signature is null || signature.TypeParameters is not { Count: > 0 })
            return t;
        var contextualType = GetApparentTypeOfContextualType(node, ContextFlags.NoConstraints);
        if (contextualType is null)
            return t;
        var contextualSignature = GetSingleSignature(GetNonNullableType(contextualType), callSignature is not null ? SignatureKind.Call : SignatureKind.Construct, false);
        if (contextualSignature is null || contextualSignature.TypeParameters is { Count: > 0 })
            return t;
        if ((checkMode & CheckMode.SkipGenericFunctions) != 0)
        {
            SkippedGenericFunction(node, checkMode);
            return anyFunctionType;
        }
        var context = GetInferenceContext(node)!;
        // We have an expression that is an argument of a generic function for which we are performing
        // type argument inference. The expression is of a function type with a single generic call
        // signature and a contextual function type with a single non-generic call signature. Now check
        // if the outer function returns a function type with a single non-generic call signature and
        // if some of the outer function type parameters have no inferences so far. If so, we can
        // potentially add inferred type parameters to the outer function return type.
        Signature? returnSignature = null;
        if (context.Signature is not null)
        {
            var returnType = GetReturnTypeOfSignature(context.Signature);
            returnSignature = GetSingleCallOrConstructSignature(returnType);
        }
        if (returnSignature is not null && returnSignature.TypeParameters is not { Count: > 0 } && !context.Inferences.All(HasInferenceCandidates))
        {
            // Instantiate the signature with its own type parameters as type arguments, possibly
            // renaming the type parameters to ensure they have unique names.
            var uniqueTypeParameters = GetUniqueTypeParameters(context, signature.TypeParameters);
            var instantiatedSignature = GetSignatureInstantiationWithoutFillingInTypeArguments(signature, uniqueTypeParameters);
            // Infer from the parameters of the instantiated signature to the parameters of the
            // contextual signature starting with an empty set of inference candidates.
            var inferences = context.Inferences.Select(static info => new InferenceInfo(info.TypeParameter)).ToList();
            ApplyToParameterTypes(instantiatedSignature, contextualSignature, (source, target) => InferTypes(inferences, source, target, InferencePriority.None, true));
            if (inferences.Any(HasInferenceCandidates))
            {
                // We have inference candidates, indicating that one or more type parameters are referenced
                // in the parameter types of the contextual signature. Now also infer from the return type.
                ApplyToReturnTypes(instantiatedSignature, contextualSignature, (source, target) => InferTypes(inferences, source, target, InferencePriority.None, false));
                // If the type parameters for which we produced candidates do not have any inferences yet,
                // we adopt the new inference candidates and add the type parameters of the expression type
                // to the set of inferred type parameters for the outer function return type.
                if (!HasOverlappingInferences(context.Inferences, inferences))
                {
                    MergeInferences(context.Inferences, inferences);
                    context.InferredTypeParameters = [.. context.InferredTypeParameters ?? [], .. uniqueTypeParameters];
                    return GetOrCreateTypeFromSignature(instantiatedSignature);
                }
            }
        }
        // TODO: The signature may reference any outer inference contexts, but we map pop off and then apply new inference contexts,
        // and thus get different inferred types. That this is cached on the *first* such attempt is not currently an issue, since expression
        // types *also* get cached on the first pass. If we ever properly speculate, though, the cached "isolatedSignatureType" signature
        // field absolutely needs to be included in the list of speculative caches.
        return GetOrCreateTypeFromSignature(InstantiateSignatureInContextOf(signature, contextualSignature, context, null));
    }

    private List<Type> GetUniqueTypeParameters(InferenceContext context, List<Type> typeParameters)
    {
        var oldTypeParameters = new List<Type>();
        var newTypeParameters = new List<Type>();
        var result = new List<Type>(typeParameters.Count);
        var inferredTypeParameters = context.InferredTypeParameters ?? [];
        foreach (var tp in typeParameters)
        {
            var name = tp.Symbol!.Name;
            if (HasTypeParameterByName(inferredTypeParameters, name) || HasTypeParameterByName(result, name))
            {
                var newName = GetUniqueTypeParameterName([.. inferredTypeParameters, .. result], name);
                var symbol = NewSymbol(SymbolFlags.TypeParameter, newName);
                var newTypeParameter = NewTypeParameter(symbol);
                newTypeParameter.AsTypeParameter().TargetType = tp;
                oldTypeParameters.Add(tp);
                newTypeParameters.Add(newTypeParameter);
                result.Add(newTypeParameter);
            }
            else
            {
                result.Add(tp);
            }
        }
        if (newTypeParameters.Count != 0)
        {
            var mapper = TypeMapper.NewTypeMapper(oldTypeParameters, newTypeParameters);
            foreach (var tp in newTypeParameters)
                tp.AsTypeParameter().MapperField = mapper;
        }
        return result;
    }

    private static bool HasTypeParameterByName(IReadOnlyList<Type> typeParameters, string name) =>
        typeParameters.Any(tp => tp.Symbol!.Name == name);

    private static string GetUniqueTypeParameterName(IReadOnlyList<Type> typeParameters, string baseName)
    {
        while (baseName.Length > 1 && baseName[^1] is >= '0' and <= '9')
            baseName = baseName[..^1];
        var index = 1;
        while (true)
        {
            var augmentedName = baseName + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!HasTypeParameterByName(typeParameters, augmentedName))
                return augmentedName;
            index++;
        }
    }
}
