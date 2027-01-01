// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/relater.go:
// SignatureCheckMode, IntersectionState, RecursionFlags, RelationComparisonResult, ErrorReporter,
// Relation, isTypeIdenticalTo, compareTypesIdentical, compareTypesAssignableSimple,
// compareTypesAssignableWorker, compareTypesSubtypeOf, isTypeAssignableTo, isTypeSubtypeOf,
// isTypeStrictSubtypeOf, isTypeComparableTo, areTypesComparable, isTypeRelatedTo,
// isSimpleTypeRelatedTo, isEnumTypeRelatedTo, checkTypeAssignableTo, checkTypeAssignableToEx,
// checkTypeComparableTo, checkTypeRelatedTo, checkTypeRelatedToEx,
// createDiagnosticChainFromErrorChain, reportDiagnostic, checkTypeAssignableToAndOptionallyElaborate,
// checkTypeRelatedToAndOptionallyElaborate, elaborateError, isOrHasGenericConditional,
// elaborateDidYouMeanToCallOrConstruct, elaborateObjectLiteral, elaborateArrayLiteral,
// elaborateElement, getBestMatchIndexedAccessTypeOrUndefined,
// checkExpressionForMutableLocationWithContextualType, elaborateArrowFunction, isWeakType,
// hasCommonProperties, isKnownProperty, isExcessPropertyCheckTarget, isDeeplyNestedType,
// hasMatchingRecursionIdentity, getBestMatchingType, findMatchingTypeReferenceOrTypeAliasReference,
// findBestTypeForInvokable, findMostOverlappyType, findBestTypeForObjectLiteral,
// shouldReportUnmatchedPropertyError, getUnmatchedProperty, getUnmatchedProperties,
// getUnmatchedPropertiesWorker, excludeProperties, TypeDiscriminator, findMatchingDiscriminantType,
// findDiscriminantProperties, isDiscriminantProperty, getMatchingUnionConstituentForType,
// getKeyPropertyName, getConstituentTypeForKeyType, computeKeyPropertyNameAndMap,
// isObjectOrInstantiableNonPrimitive, getKeyPropertyCandidateName, mapTypesByKeyProperty,
// Discriminator, discriminateTypeByDiscriminableItems, filterPrimitivesIfContainsNonPrimitive,
// isNonPrimitiveType, getTypeNamesForErrorDisplay, getTypeNameForErrorDisplay,
// symbolValueDeclarationIsContextSensitive, typeCouldHaveTopLevelSingletonTypes, getVariances,
// getAliasVariances, getVariancesWorker, getVarianceStackIndex, createMarkerType, isMarkerType,
// getTypeParameterModifiers, hasCovariantVoidArgument, isSignatureAssignableTo,
// compareSignaturesRelated, compareTypePredicateRelatedTo, isTopSignature,
// isInstantiatedGenericParameter, compareSignaturesIdentical, isMatchingSignature,
// compareTypeParametersIdentical, compareTypePredicatesIdentical,
// getEffectiveConstraintOfIntersection, templateLiteralTypesDefinitelyUnrelated,
// isTypeMatchedByTemplateLiteralType, inferTypesFromTemplateLiteralType,
// inferFromLiteralPartsToTemplateLiteral, getStringLikeTypeForType,
// isValidTypeForTemplateLiteralPlaceholder, visibilityToString, errorState, ErrorChain, getRelater,
// putRelater, getTypeOfPropertyInTypes, getTypeOfPropertyInType, shouldCheckAsExcessProperty,
// isIgnoredJsxProperty, isTypeSubsetOf, isTypeSubsetOfUnion, isObjectTypeWithInferableIndex,
// addToDottedName, getPropertyNameArg, isConversionOrInterfaceImplementationMessage, chainDepth,
// isDistributionDependent (the Relater struct's methods are in Relater.Worker.cs). The signature
// helpers of relater.go (getParameterCount through getTupleElementLabelFromBindingElement,
// getTypePredicateOfSignature through isResolvingReturnTypeOfSignature) are in
// Checker.Signatures.cs; isTypeDerivedFrom, isMemberOfStringMapping, findMatchingSignatures and
// findMatchingSignature are in Checker.Seams.cs; getRecursionIdentity and its helpers are in
// Checker.TypeNodes.cs.
// Also from tsc/internal/checker/checker.go: getRelationKey, writeGenericTypeReferences,
// isTypeReferenceWithGenericArguments, isNonDeferredTypeReference, reportUnreliableWorker,
// reportUnmeasurableWorker, isUnknownLikeUnionType, typeHasCallOrConstructSignatures,
// getNormalizedType, getNormalizedUnionOrIntersectionType, shouldNormalizeIntersection,
// getNormalizedTupleType, getSingleBaseForNonAugmentingSubtype, instantiateSignatureInContextOf,
// forEachProperty, isValidOverrideOf, isPropertyInClassDerivedFrom,
// getTypeOfPropertyOrIndexSignatureOfType, getEffectiveCheckNode, getLayoutPropertiesOfType and
// getPropertyCountOfType (without the lazy member layout), isPartialMappedType,
// getExactOptionalUnassignableProperties, isExactOptionalPropertyMismatch, ObjectLiteralDiscriminator;
// utilities.go: isValidNumberString, isValidBigIntString, ValueToString; exports.go:
// IsDistributedTypeParameter; printer.go: signatureToString and typePredicateToString (through the
// printer's signature and predicate text); ast/diagnostic.go: the message chain and related
// information of a diagnostic (NewDiagnosticChain, AddRelatedInfo, SetRelatedInfo).
// Also ported: upstream 96ed74dfd2 "Fix issue related to canonicalization of type references in relation
// caches" (#65754) — getRelationKey, writeGenericTypeReferences, isTypeReferenceWithGenericArguments.
// Also ported: upstream ce2c30e3a5 "Fix discriminant maps for enums and literals with the same value"
// (#65914) — getConstituentTypeForKeyType, mapTypesByKeyProperty.
// Also ported: upstream 7fd47c1447 "Keep target type parameters when relating generic signatures"
// (#65777) — compareSignaturesRelated.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. A relation is chosen by RelationKind at the checker's API and kept
// as one Relation object per kind; the cache key is a value (RelationKey) rather than a hash of
// the key text. Deferred: JSX (elaborateJsxComponents, the JSX branches of hasExcessProperties
// and reportErrorResults), the spelling suggestions (getSuggestionForNonexistentProperty,
// getSuggestedTypeForNonexistentStringLiteralType: no suggestion is offered), the helpful retry
// for namespace-style imports in checkTypeRelatedToEx (no module resolution), tracing, and the
// lazy member layout (layout properties are the resolved properties).
// isSourceFileDefaultLibrary is decided by the file name (a lib.*.d.ts declaration file).


using System.Globalization;
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum SignatureCheckMode : uint
{
    None = 0,
    BivariantCallback = 1 << 0,
    StrictCallback = 1 << 1,
    IgnoreReturnTypes = 1 << 2,
    StrictArity = 1 << 3,
    StrictTopSignature = 1 << 4,
    Callback = BivariantCallback | StrictCallback,
}

[Flags]
internal enum IntersectionState : uint
{
    None = 0,
    Source = 1 << 0, // Source type is a constituent of an outer intersection
    Target = 1 << 1, // Target type is a constituent of an outer intersection
}

[Flags]
internal enum RecursionFlags : uint
{
    None = 0,
    Source = 1 << 0,
    Target = 1 << 1,
    Both = Source | Target,
}

[Flags]
internal enum RelationComparisonResult : uint
{
    None = 0,
    Succeeded = 1 << 0,
    Failed = 1 << 1,
    ReportsUnmeasurable = 1 << 3,
    ReportsUnreliable = 1 << 4,
    ComplexityOverflow = 1 << 5,
    ReportsMask = ReportsUnmeasurable | ReportsUnreliable,
    Overflow = ComplexityOverflow,
}

internal delegate void ErrorReporter(Diagnostic message, params object?[] args);

// The key of a relation cache entry (getRelationKey): the ids of the two types, or, for type
// references with generic arguments, the text that writeGenericTypeReferences builds.
internal readonly record struct RelationKey(TypeKey Types, IntersectionState IntersectionState);

// The discriminator of discriminateTypeByDiscriminableItems.
internal interface IDiscriminator
{
    int Len(); // Number of discriminant properties

    string Name(int index); // Property name of index-th discriminator

    bool Matches(int index, Type t); // True if index-th discriminator matches the given type
}

internal sealed partial class Checker
{
    // Marker comparisons, including a circular restart, must use the same relation's
    // answers and recursion stack. Allocate them only for relations that measure variance.
    private sealed class VarianceState
    {
        public Dictionary<Symbol, VarianceLinks> Links { get; } = [];
        public List<(Symbol Symbol, IReadOnlyList<Type> TypeParameters)> Stack { get; } = [];

        public int GetVarianceStackIndex(Symbol symbol)
        {
            for (var i = 0; i < Stack.Count; i++)
            {
                if (Stack[i].Symbol == symbol)
                    return i;
            }
            return -1;
        }
    }

    private sealed class Relation(RelationKind kind)
    {
        // One table for each combination of the source and target intersection bits.
        private readonly TypeKeyTable<RelationComparisonResult>[] results = [new(), new(), new(), new()];
        private VarianceState? varianceState;

        public VarianceState VarianceState => varianceState ??= new();
        public bool MeasuringVariance => varianceState?.Stack.Count > 0;

        public RelationKind Kind { get; } = kind;

        public bool IsAssignmentOrComparison => Kind is RelationKind.Assignable or RelationKind.Comparable;

        // Each relation owns its cache and comparison policies. The five built-in
        // relations use TypeScript defaults. A missing override continues the
        // ordinary structural comparison.
        public bool AllowNumberToEnum { get; init; } = true;
        public bool AllowAnySource { get; init; } = true;
        public bool CheckWrites { get; init; }
        public bool OrdersReadonly { get; init; }
        public Func<Signature, Signature, int?, bool>? StrictParameter { get; init; }
        public Func<Symbol, Relation, IReadOnlyList<VarianceFlags>>? AliasVariances { get; init; }
        public Func<Type, Relation, IReadOnlyList<VarianceFlags>>? Variances { get; init; }
        public Func<Relater, Type, Type, Ternary>? RelateArrayLiteral { get; init; }
        public Func<Relater, Type, Type, bool, Ternary?>? RelateArray { get; init; }
        public Func<Relater, Type, Type, Ternary>? RelateDictionary { get; init; }
        public Func<Type, Type, bool>? CompatibleTupleShape { get; init; }
        public Func<Type, bool>? CheckTupleWrites { get; init; }
        public Func<Type, Type, bool>? SameIdentity { get; init; }
        // Whether an object literal stays one against each member of a union.
        public Func<Type, bool>? KeepsFreshness { get; init; }

        // Whether an invariant position accepts what relates one way, because both types have the same values.
        public Func<Type, Type, bool>? SameValues { get; init; }
        public bool PreserveMethodKinds { get; init; }
        public Func<Type, Type>? Stored { get; init; }

        public RelationComparisonResult Get(RelationKey key) =>
            results[(int)key.IntersectionState].TryGetValue(key.Types, out var result) ? result : RelationComparisonResult.None;

        public void Set(RelationKey key, RelationComparisonResult result) => results[(int)key.IntersectionState][key.Types] = result;

        public int Size()
        {
            var size = 0;
            foreach (var table in results) size += table.Count;
            return size;
        }
    }

    internal readonly record struct AssignmentSite(Type Source, Type Target, Node ErrorNode, Node? Expression, Diagnostic? HeadMessage);

    private List<AssignmentSite>? assignmentSites;

    private void RecordAssignmentSite(Type source, Type target, Relation relation, Node? errorNode, Node? expression, Diagnostic? headMessage)
    {
        if (relation == assignableRelation && errorNode is not null)
            (assignmentSites ??= []).Add(new AssignmentSite(source, target, errorNode, expression, headMessage));
    }

    private readonly Relation identityRelation = new(RelationKind.Identity);
    private readonly Relation declarationIdentityRelation = new(RelationKind.Identity) { PreserveMethodKinds = true };
    private readonly Relation strictSubtypeRelation = new(RelationKind.StrictSubtype) { OrdersReadonly = true };
    private readonly Relation subtypeRelation = new(RelationKind.Subtype);
    private readonly Relation assignableRelation = new(RelationKind.Assignable);
    private readonly Relation comparableRelation = new(RelationKind.Comparable);
    private readonly Dictionary<(Symbol, Symbol), RelationComparisonResult> enumRelation = [];
    private readonly HashSet<Type> markerTypes = [];
    private readonly List<VarianceFlags> arrayVariances = [VarianceFlags.Covariant];
    private RelationComparisonResult reliabilityFlags;
    private Relater? freeRelater;
    private TypeMapper? reportUnreliableMapperField;
    private TypeMapper? reportUnmeasurableMapperField;

    private TypeMapper ReportUnreliableMapper => reportUnreliableMapperField ??= new FunctionTypeMapper(ReportUnreliableWorker);

    private TypeMapper ReportUnmeasurableMapper => reportUnmeasurableMapperField ??= new FunctionTypeMapper(ReportUnmeasurableWorker);

    private Relation GetRelation(RelationKind kind) => kind switch
    {
        RelationKind.Identity => identityRelation,
        RelationKind.StrictSubtype => strictSubtypeRelation,
        RelationKind.Subtype => subtypeRelation,
        RelationKind.Assignable => assignableRelation,
        _ => comparableRelation,
    };

    // checker.go reportUnreliableWorker, reportUnmeasurableWorker
    private Type ReportUnreliableWorker(Type t)
    {
        if (t == markerSuperType || t == markerSubType || t == markerOtherType)
            reliabilityFlags |= RelationComparisonResult.ReportsUnreliable;
        return t;
    }

    private Type ReportUnmeasurableWorker(Type t)
    {
        if (t == markerSuperType || t == markerSubType || t == markerOtherType)
            reliabilityFlags |= RelationComparisonResult.ReportsUnmeasurable;
        return t;
    }

    internal bool IsTypeIdenticalTo(Type source, Type target) => IsTypeRelatedTo(source, target, identityRelation);

    // Declaration round trips must keep the distinction between
    // methods and function-valued properties throughout the checked type.
    internal bool IsDeclarationTypeIdenticalTo(Type source, Type target) => IsTypeRelatedTo(source, target, declarationIdentityRelation);

    internal Ternary CompareTypesIdentical(Type source, Type target) => IsTypeRelatedTo(source, target, identityRelation) ? Ternary.True : Ternary.False;

    internal Ternary CompareTypesAssignableSimple(Type source, Type target) => IsTypeRelatedTo(source, target, assignableRelation) ? Ternary.True : Ternary.False;

    // compareTypesAssignableWorker (the checker's compareTypesAssignable)
    internal Ternary CompareTypesAssignable(Type source, Type target, bool reportErrors) =>
        IsTypeRelatedTo(source, target, assignableRelation) ? Ternary.True : Ternary.False;

    internal bool IsTypeAssignableTo(Type source, Type target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return IsTypeRelatedTo(source, target, assignableRelation);
    }

    internal bool IsTypeSubtypeOf(Type source, Type target) => IsTypeRelatedTo(source, target, subtypeRelation);

    internal bool IsTypeStrictSubtypeOf(Type source, Type target) => IsTypeRelatedTo(source, target, strictSubtypeRelation);

    internal bool IsTypeComparableTo(Type source, Type target) => IsTypeRelatedTo(source, target, comparableRelation);

    internal bool AreTypesComparable(Type type1, Type type2) => IsTypeComparableTo(type1, type2) || IsTypeComparableTo(type2, type1);

    internal bool IsTypeRelatedTo(Type source, Type target, RelationKind relation) => IsTypeRelatedTo(source, target, GetRelation(relation));

    private bool IsTypeRelatedTo(Type source, Type target, Relation relation)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsFreshLiteralType(source))
            source = source.AsLiteralType().RegularType!;
        if (IsFreshLiteralType(target))
            target = target.AsLiteralType().RegularType!;
        if (source == target)
            return true;
        if (KeepsNulls && TakesKept(source, target, relation))
            return true;
        if (relation.Kind != RelationKind.Identity)
        {
            if (relation == comparableRelation && (target.Flags & TypeFlags.Never) == 0 && IsSimpleTypeRelatedTo(target, source, relation, null) ||
                IsSimpleTypeRelatedTo(source, target, relation, null))
                return true;
        }
        else if (((source.Flags | target.Flags) & (TypeFlags.UnionOrIntersection | TypeFlags.IndexedAccess | TypeFlags.Conditional | TypeFlags.Substitution)) == 0)
        {
            // We have excluded types that may simplify to other forms, so types must have identical flags
            if (source.Flags != target.Flags)
                return false;
            if ((source.Flags & TypeFlags.Singleton) != 0)
                return true;
        }
        if ((source.Flags & TypeFlags.Object) != 0 && (target.Flags & TypeFlags.Object) != 0 &&
            // Fresh and regular array types share a generic cache key.
            (relation.RelateArrayLiteral is null || (source.ObjectFlags & ObjectFlags.ArrayLiteral) == 0))
        {
            var (id, _) = GetRelationKey(source, target, IntersectionState.None, relation.Kind == RelationKind.Identity, false);
            var related = relation.Get(id);
            if (related != RelationComparisonResult.None)
            {
                // Propagate the reliability flags recorded with the cached result so that variance measurement
                // doesn't lose `Unmeasurable`/`Unreliable` when a probe is answered from the cache.
                reliabilityFlags |= related & (RelationComparisonResult.ReportsUnmeasurable | RelationComparisonResult.ReportsUnreliable);
                return (related & RelationComparisonResult.Succeeded) != 0;
            }
        }
        if ((source.Flags & TypeFlags.StructuredOrInstantiable) != 0 || (target.Flags & TypeFlags.StructuredOrInstantiable) != 0)
            return CheckTypeRelatedTo(source, target, relation, null);
        return false;
    }

    private bool IsSimpleTypeRelatedTo(Type source, Type target, Relation relation, ErrorReporter? errorReporter)
    {
        var s = source.Flags;
        var t = target.Flags;
        if ((t & TypeFlags.Any) != 0 || (s & TypeFlags.Never) != 0 || source == wildcardType)
            return true;
        if ((t & TypeFlags.Unknown) != 0 && !(relation.Kind == RelationKind.StrictSubtype && (s & TypeFlags.Any) != 0))
            return true;
        if ((t & TypeFlags.Never) != 0)
            return false;
        if ((s & TypeFlags.StringLike) != 0 && (t & TypeFlags.String) != 0)
            return true;
        if ((s & TypeFlags.StringLiteral) != 0 && (s & TypeFlags.EnumLiteral) != 0 && (t & TypeFlags.StringLiteral) != 0 && (t & TypeFlags.EnumLiteral) == 0 &&
            Equals(source.AsLiteralType().Value, target.AsLiteralType().Value))
            return true;
        if ((s & TypeFlags.NumberLike) != 0 && (t & TypeFlags.Number) != 0)
            return true;
        if ((s & TypeFlags.NumberLiteral) != 0 && (s & TypeFlags.EnumLiteral) != 0 && (t & TypeFlags.NumberLiteral) != 0 && (t & TypeFlags.EnumLiteral) == 0 &&
            Equals(source.AsLiteralType().Value, target.AsLiteralType().Value))
            return true;
        if ((s & TypeFlags.BigIntLike) != 0 && (t & TypeFlags.BigInt) != 0)
            return true;
        if ((s & TypeFlags.BooleanLike) != 0 && (t & TypeFlags.Boolean) != 0)
            return true;
        if ((s & TypeFlags.ESSymbolLike) != 0 && (t & TypeFlags.ESSymbol) != 0)
            return true;
        if ((s & TypeFlags.Enum) != 0 && (t & TypeFlags.Enum) != 0 && source.Symbol!.Name == target.Symbol!.Name && IsEnumTypeRelatedTo(source.Symbol, target.Symbol, errorReporter))
            return true;
        if ((s & TypeFlags.EnumLiteral) != 0 && (t & TypeFlags.EnumLiteral) != 0)
        {
            if ((s & TypeFlags.Union) != 0 && (t & TypeFlags.Union) != 0 && IsEnumTypeRelatedTo(source.Symbol!, target.Symbol!, errorReporter))
                return true;
            if ((s & TypeFlags.Literal) != 0 && (t & TypeFlags.Literal) != 0 && Equals(source.AsLiteralType().Value, target.AsLiteralType().Value) &&
                IsEnumTypeRelatedTo(source.Symbol!, target.Symbol!, errorReporter))
                return true;
        }
        // In non-strictNullChecks mode, `undefined` and `null` are assignable to anything except `never`.
        // Since unions and intersections may reduce to `never`, we exclude them here.
        if ((s & TypeFlags.Undefined) != 0 && (!strictNullChecks && (t & TypeFlags.UnionOrIntersection) == 0 || (t & (TypeFlags.Undefined | TypeFlags.Void)) != 0))
            return true;
        if ((s & TypeFlags.Null) != 0 && (!strictNullChecks && (t & TypeFlags.UnionOrIntersection) == 0 || (t & TypeFlags.Null) != 0))
            return true;
        if ((s & TypeFlags.Object) != 0 && (t & TypeFlags.NonPrimitive) != 0 &&
            !(relation.Kind == RelationKind.StrictSubtype && IsEmptyAnonymousObjectType(source) && (source.ObjectFlags & ObjectFlags.FreshLiteral) == 0))
            return true;
        if (relation.IsAssignmentOrComparison)
        {
            if ((s & TypeFlags.Any) != 0 && (relation.AllowAnySource || IsErrorTypeOf(source)))
                return true;
            // Type number is assignable to any computed numeric enum type or any numeric enum literal type, and
            // a numeric literal type is assignable any computed numeric enum type or any numeric enum literal type
            // with a matching value. These rules exist such that enums can be used for bit-flag purposes.
            if ((s & TypeFlags.Number) != 0 && ((t & TypeFlags.Enum) != 0 || (t & TypeFlags.NumberLiteral) != 0 && (t & TypeFlags.EnumLiteral) != 0) &&
                relation.AllowNumberToEnum)
                return true;
            if ((s & TypeFlags.NumberLiteral) != 0 && (s & TypeFlags.EnumLiteral) == 0 && ((t & TypeFlags.Enum) != 0 ||
                (t & TypeFlags.NumberLiteral) != 0 && (t & TypeFlags.EnumLiteral) != 0 && Equals(source.AsLiteralType().Value, target.AsLiteralType().Value)))
                return true;
            // Anything is assignable to a union containing undefined, null, and {}
            if (IsUnknownLikeUnionType(target))
                return true;
        }
        return false;
    }

    private bool IsEnumTypeRelatedTo(Symbol source, Symbol target, ErrorReporter? errorReporter)
    {
        var sourceSymbol = (source.Flags & SymbolFlags.EnumMember) != 0 ? GetParentOfSymbol(source)! : source;
        var targetSymbol = (target.Flags & SymbolFlags.EnumMember) != 0 ? GetParentOfSymbol(target)! : target;
        if (sourceSymbol == targetSymbol)
            return true;
        if (sourceSymbol.Name != targetSymbol.Name || (sourceSymbol.Flags & SymbolFlags.RegularEnum) == 0 || (targetSymbol.Flags & SymbolFlags.RegularEnum) == 0)
            return false;
        var key = (sourceSymbol, targetSymbol);
        if (enumRelation.TryGetValue(key, out var entry) && entry != RelationComparisonResult.None &&
            !((entry & RelationComparisonResult.Failed) != 0 && errorReporter is not null))
            return (entry & RelationComparisonResult.Succeeded) != 0;
        var targetEnumType = GetTypeOfSymbol(targetSymbol);
        foreach (var sourceProperty in GetPropertiesOfType(GetTypeOfSymbol(sourceSymbol)))
        {
            if ((sourceProperty.Flags & SymbolFlags.EnumMember) != 0)
            {
                var targetProperty = GetPropertyOfType(targetEnumType, sourceProperty.Name);
                if (targetProperty is null || (targetProperty.Flags & SymbolFlags.EnumMember) == 0)
                {
                    errorReporter?.Invoke(Diagnostic.Property_0_is_missing_in_type_1, SymbolToString(sourceProperty),
                        TypeToStringEx(GetDeclaredTypeOfSymbol(targetSymbol), null, TypeFormatFlags.UseFullyQualifiedType));
                    enumRelation[key] = RelationComparisonResult.Failed;
                    return false;
                }
                var sourceValue = GetEnumMemberValue(GetDeclarationOfKind(sourceProperty, Kind.EnumMember)!).Value;
                var targetValue = GetEnumMemberValue(GetDeclarationOfKind(targetProperty, Kind.EnumMember)!).Value;
                if (!Equals(sourceValue, targetValue))
                {
                    // If we have 2 enums with *known* values that differ, they are incompatible.
                    if (sourceValue is not null && targetValue is not null)
                    {
                        errorReporter?.Invoke(Diagnostic.Each_declaration_of_0_1_differs_in_its_value_where_2_was_expected_but_3_was_given, SymbolToString(targetSymbol),
                            SymbolToString(targetProperty), ValueToString(targetValue), ValueToString(sourceValue));
                        enumRelation[key] = RelationComparisonResult.Failed;
                        return false;
                    }
                    // At this point we know that at least one of the values is 'undefined'.
                    // This may mean that we have an opaque member from an ambient enum declaration,
                    // or that we were not able to calculate it (which is basically an error).
                    //
                    // Either way, we can assume that it's numeric.
                    // If the other is a string, we have a mismatch in types.
                    if (sourceValue is string || targetValue is string)
                    {
                        var knownStringValue = sourceValue ?? targetValue;
                        errorReporter?.Invoke(Diagnostic.One_value_of_0_1_is_the_string_2_and_the_other_is_assumed_to_be_an_unknown_numeric_value, SymbolToString(targetSymbol),
                            SymbolToString(targetProperty), ValueToString(knownStringValue));
                        enumRelation[key] = RelationComparisonResult.Failed;
                        return false;
                    }
                }
            }
        }
        enumRelation[key] = RelationComparisonResult.Succeeded;
        return true;
    }

    internal bool CheckTypeAssignableTo(Type source, Type target, Node? errorNode, Diagnostic? headMessage) =>
        CheckTypeRelatedToEx(source, target, assignableRelation, errorNode, headMessage, null);

    internal bool CheckTypeAssignableToEx(Type source, Type target, Node? errorNode, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput) =>
        CheckTypeRelatedToEx(source, target, assignableRelation, errorNode, headMessage, diagnosticOutput);

    internal bool CheckTypeComparableTo(Type source, Type target, Node? errorNode, Diagnostic? headMessage) =>
        CheckTypeRelatedToEx(source, target, comparableRelation, errorNode, headMessage, null);

    private bool CheckTypeRelatedTo(Type source, Type target, Relation relation, Node? errorNode) =>
        CheckTypeRelatedToEx(source, target, relation, errorNode, null, null);

    internal bool CheckTypeRelatedToEx(Type source, Type target, RelationKind relation, Node? errorNode, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput) =>
        CheckTypeRelatedToEx(source, target, GetRelation(relation), errorNode, headMessage, diagnosticOutput);

    // Check that source is related to target according to the given relation. When errorNode is non-nil, errors are
    // reported to the checker's diagnostic collection or through diagnosticOutput when non-nil. Callers can assume that
    // this function only reports zero or one error to diagnosticOutput (unlike checkTypeRelatedToAndOptionallyElaborate).
    private bool CheckTypeRelatedToEx(Type source, Type target, Relation relation, Node? errorNode, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput)
    {
        RecordAssignmentSite(source, target, relation, errorNode, null, headMessage);
        var r = GetRelater();
        r.relation = relation;
        r.errorNode = errorNode;
        r.relationCount = (16_000_000 - relation.Size()) / 8;
        var result = r.IsRelatedToEx(source, target, RecursionFlags.Both, errorNode is not null, headMessage, IntersectionState.None);
        if (r.overflow)
        {
            // Record this relation as having failed such that we don't attempt the overflowing operation again.
            var (id, _) = GetRelationKey(source, target, IntersectionState.None, relation.Kind == RelationKind.Identity, false);
            relation.Set(id, RelationComparisonResult.Failed | RelationComparisonResult.ComplexityOverflow);
            errorNode ??= currentNode;
            ReportDiagnostic(NewDiagnosticForNode(errorNode, Diagnostic.Excessive_complexity_comparing_types_0_and_1, TypeToString(source), TypeToString(target)), diagnosticOutput);
        }
        else if (r.errorChain is not null)
        {
            // The quick fix for a namespace-style import (exportTypeLinks) is not translated: there is no module
            // resolution.
            ReportDiagnostic(CreateDiagnosticChainFromErrorChain(r.errorChain, r.errorNode, r.relatedInfo), diagnosticOutput);
        }
        PutRelater(r);
        return result != Ternary.False;
    }

    private static CheckerDiagnostic? CreateDiagnosticChainFromErrorChain(ErrorChain? chain, Node? errorNode, List<CheckerDiagnostic>? relatedInfo)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        while (chain is not null && Diagnostic.ElidedInCompatibilityPyramid.Contains(chain.Message))
            chain = chain.Next;
        if (chain is null)
            return null;
        var next = CreateDiagnosticChainFromErrorChain(chain.Next, errorNode, relatedInfo);
        if (next is null)
            return NewDiagnosticForNode(errorNode, chain.Message, chain.Args).SetRelatedInfo(relatedInfo ?? []);
        return NewDiagnosticChain(next, chain.Message, chain.Args);
    }

    internal static CheckerDiagnostic NewDiagnosticChain(CheckerDiagnostic? chain, Diagnostic message, params object?[] args)
    {
        if (chain is not null)
            return new CheckerDiagnostic(chain.Node, message.Code, message.Format(args)).AddMessageChain(chain).SetRelatedInfo(chain.RelatedInformation);
        return new CheckerDiagnostic(null, message.Code, message.Format(args));
    }

    private void ReportDiagnostic(CheckerDiagnostic? diagnostic, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if (diagnostic is not null)
        {
            if (diagnosticOutput is not null)
                diagnosticOutput.Add(diagnostic);
            else
                AddDiagnostic(diagnostic);
        }
    }

    internal bool CheckTypeAssignableToAndOptionallyElaborate(Type source, Type target, Node? errorNode, Node? expr, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput) =>
        CheckTypeRelatedToAndOptionallyElaborate(source, target, assignableRelation, errorNode, expr, headMessage, diagnosticOutput);

    internal bool CheckTypeRelatedToAndOptionallyElaborate(Type source, Type target, RelationKind relation, Node? errorNode, Node? expr, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput) =>
        CheckTypeRelatedToAndOptionallyElaborate(source, target, GetRelation(relation), errorNode, expr, headMessage, diagnosticOutput);

    private bool CheckTypeRelatedToAndOptionallyElaborate(Type source, Type target, Relation relation, Node? errorNode, Node? expr, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput)
    {
        RecordAssignmentSite(source, target, relation, errorNode, expr, headMessage);
        if (IsTypeRelatedTo(source, target, relation))
            return true;
        if (errorNode is not null && !ElaborateError(expr, source, target, relation, headMessage, diagnosticOutput))
            return CheckTypeRelatedToEx(source, target, relation, errorNode, headMessage, diagnosticOutput);
        return false;
    }

    private bool ElaborateError(Node? node, Type source, Type target, Relation relation, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node is null || IsOrHasGenericConditional(target))
            return false;
        if (ElaborateDidYouMeanToCallOrConstruct(node, source, target, relation, SignatureKind.Construct, headMessage, diagnosticOutput) ||
            ElaborateDidYouMeanToCallOrConstruct(node, source, target, relation, SignatureKind.Call, headMessage, diagnosticOutput))
            return true;
        switch (node.Kind)
        {
            case Kind.AsExpression:
                if (!IsConstAssertion(node))
                    break;
                return ElaborateError(node.Expression(), source, target, relation, headMessage, diagnosticOutput);
            case Kind.ParenthesizedExpression:
                return ElaborateError(node.Expression(), source, target, relation, headMessage, diagnosticOutput);
            case Kind.BinaryExpression:
                switch (node.OperatorTokenSlot?.Kind)
                {
                    case Kind.EqualsToken:
                    case Kind.CommaToken:
                        return ElaborateError(node.RightSlot, source, target, relation, headMessage, diagnosticOutput);
                }
                break;
            case Kind.JsxExpression:
                return ElaborateError(node.Expression(), source, target, relation, headMessage, diagnosticOutput);
            case Kind.JsxAttributes:
            case Kind.ObjectLiteralExpression:
                return ElaborateObjectLiteral(node, source, target, relation, diagnosticOutput);
            case Kind.ArrayLiteralExpression:
                return ElaborateArrayLiteral(node, source, target, relation, diagnosticOutput);
            case Kind.ArrowFunction:
                return ElaborateArrowFunction(node, source, target, relation, diagnosticOutput);
        }
        return false;
    }

    private static bool IsOrHasGenericConditional(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.Flags & TypeFlags.Conditional) != 0 || (t.Flags & TypeFlags.Intersection) != 0 && t.Types().Any(IsOrHasGenericConditional);
    }

    private bool ElaborateDidYouMeanToCallOrConstruct(Node node, Type source, Type target, Relation relation, SignatureKind kind, Diagnostic? headMessage, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if (GetSignaturesOfType(source, kind).Any(s =>
            {
                var returnType = GetReturnTypeOfSignature(s);
                return (returnType.Flags & (TypeFlags.Any | TypeFlags.Never)) == 0 && CheckTypeRelatedTo(returnType, target, relation, null);
            }))
        {
            var diags = new List<CheckerDiagnostic>();
            if (!CheckTypeRelatedToEx(source, target, relation, node, headMessage, diags))
            {
                var diagnostic = diags[0];
                var message = kind == SignatureKind.Construct ? Diagnostic.Did_you_mean_to_use_new_with_this_expression : Diagnostic.Did_you_mean_to_call_this_expression;
                ReportDiagnostic(diagnostic.AddRelatedInfo(NewDiagnosticForNode(node, message)), diagnosticOutput);
                return true;
            }
        }
        return false;
    }

    private bool ElaborateObjectLiteral(Node node, Type source, Type target, Relation relation, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if ((target.Flags & (TypeFlags.Primitive | TypeFlags.Never)) != 0)
            return false;
        var reportedError = false;
        foreach (var prop in node.PropertiesList ?? [])
        {
            if (prop.Kind is Kind.SpreadAssignment or Kind.JsxSpreadAttribute)
                continue;
            var nameType = GetLiteralTypeFromProperty(GetSymbolOfDeclaration(prop)!, TypeFlags.StringOrNumberLiteralOrUnique, false);
            if (nameType is null || (nameType.Flags & TypeFlags.Never) != 0)
                continue;
            switch (prop.Kind)
            {
                case Kind.SetAccessor:
                case Kind.GetAccessor:
                case Kind.MethodDeclaration:
                case Kind.ShorthandPropertyAssignment:
                    reportedError = ElaborateElement(source, target, relation, prop.Name()!, null, nameType, null, null, diagnosticOutput) || reportedError;
                    break;
                case Kind.JsxAttribute:
                case Kind.PropertyAssignment:
                    var message = IsComputedNonLiteralName(prop.Name()!) ? Diagnostic.Type_of_computed_property_s_value_is_0_which_is_not_assignable_to_type_1 : null;
                    reportedError = ElaborateElement(source, target, relation, prop.Name()!, prop.Initializer(), nameType, message, null, diagnosticOutput) || reportedError;
                    break;
            }
        }
        return reportedError;
    }

    private bool ElaborateArrayLiteral(Node node, Type source, Type target, Relation relation, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if ((target.Flags & (TypeFlags.Primitive | TypeFlags.Never)) != 0)
            return false;
        if (!IsTupleLikeType(source))
        {
            PushContextualType(node, target, false);
            source = CheckArrayLiteral(node, CheckMode.Contextual | CheckMode.ForceTuple);
            PopContextualType();
            if (!IsTupleLikeType(source))
                return false;
        }
        var reportedError = false;
        var elements = node.ElementsList ?? [];
        for (var i = 0; i < elements.Count; i++)
        {
            var element = elements[i];
            if (element.Kind == Kind.OmittedExpression || IsTupleLikeType(target) && GetPropertyOfType(target, JsNumber.ToString(i)) is null)
                continue;
            var nameType = GetNumberLiteralType(i);
            var checkNode = GetEffectiveCheckNode(element);
            reportedError = ElaborateElement(source, target, relation, checkNode, checkNode, nameType, null, null, diagnosticOutput) || reportedError;
        }
        return reportedError;
    }

    private bool ElaborateElement(Type source, Type target, Relation relation, Node prop, Node? next, Type nameType, Diagnostic? errorMessage,
        Func<Node, CheckerDiagnostic>? diagnosticFactory, List<CheckerDiagnostic>? diagnosticOutput)
    {
        var targetPropType = GetBestMatchIndexedAccessTypeOrUndefined(source, target, nameType);
        if (targetPropType is null || (targetPropType.Flags & TypeFlags.IndexedAccess) != 0)
        {
            // Don't elaborate on indexes on generic variables
            return false;
        }
        var sourcePropType = GetIndexedAccessTypeOrUndefined(source, nameType, AccessFlags.None, null, null);
        if (sourcePropType is null || CheckTypeRelatedTo(sourcePropType, targetPropType, relation, null))
        {
            // Don't elaborate on indexes on generic variables or when types match
            return false;
        }
        if (next is not null && ElaborateError(next, sourcePropType, targetPropType, relation, null, diagnosticOutput))
            return true;
        // Issue error on the prop itself, since the prop couldn't elaborate the error
        var diags = new List<CheckerDiagnostic>();
        // Use the expression type, if available
        var specificSource = next is not null ? CheckExpressionForMutableLocationWithContextualType(next, sourcePropType) : sourcePropType;
        if (diagnosticFactory is not null)
        {
            // Use the custom diagnostic factory if provided (e.g., for JSX text children with dynamic error messages)
            diags.Add(diagnosticFactory(prop));
        }
        else if (exactOptionalPropertyTypes && IsExactOptionalPropertyMismatch(specificSource, targetPropType))
        {
            diags.Add(NewDiagnosticForNode(prop, Diagnostic.Type_0_is_not_assignable_to_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_type_of_the_target,
                TypeToString(specificSource), TypeToString(targetPropType)));
        }
        else
        {
            var propName = GetPropertyNameFromIndex(nameType, null);
            var targetIsOptional = ((GetPropertyOfType(target, propName) ?? unknownSymbol).Flags & SymbolFlags.Optional) != 0;
            var sourceIsOptional = ((GetPropertyOfType(source, propName) ?? unknownSymbol).Flags & SymbolFlags.Optional) != 0;
            targetPropType = RemoveMissingType(targetPropType, targetIsOptional);
            sourcePropType = RemoveMissingType(sourcePropType, targetIsOptional && sourceIsOptional);
            var result = CheckTypeRelatedToEx(specificSource, targetPropType, relation, prop, errorMessage, diags);
            if (result && specificSource != sourcePropType)
            {
                // If for whatever reason the expression type doesn't yield an error, make sure we still issue an error on the sourcePropType
                CheckTypeRelatedToEx(sourcePropType, targetPropType, relation, prop, errorMessage, diags);
            }
        }
        if (diags.Count == 0)
            return false;
        var diagnostic = diags[0];
        var propertyName = "";
        Symbol? targetProp = null;
        if (IsTypeUsableAsPropertyName(nameType))
        {
            propertyName = GetPropertyNameFromType(nameType);
            targetProp = GetPropertyOfType(target, propertyName);
        }
        var issuedElaboration = false;
        if (targetProp is null)
        {
            var indexInfo = GetApplicableIndexInfo(target, nameType);
            if (indexInfo?.Declaration is not null && !IsSourceFileDefaultLibrary(GetSourceFileOfNode(indexInfo.Declaration)))
            {
                issuedElaboration = true;
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(indexInfo.Declaration, Diagnostic.The_expected_type_comes_from_this_index_signature));
            }
        }
        if (!issuedElaboration && (targetProp is { Declarations.Count: > 0 } || target.Symbol is { Declarations.Count: > 0 }))
        {
            var targetNode = targetProp is { Declarations.Count: > 0 } ? targetProp.Declarations[0] : target.Symbol!.Declarations![0];
            if (propertyName == "" || (nameType.Flags & TypeFlags.UniqueESSymbol) != 0)
                propertyName = TypeToString(nameType);
            if (!IsSourceFileDefaultLibrary(GetSourceFileOfNode(targetNode)))
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(targetNode, Diagnostic.The_expected_type_comes_from_property_0_which_is_declared_here_on_type_1, propertyName, TypeToString(target)));
        }
        ReportDiagnostic(diagnostic, diagnosticOutput);
        return true;
    }

    private Type? GetBestMatchIndexedAccessTypeOrUndefined(Type source, Type target, Type nameType)
    {
        var idx = GetIndexedAccessTypeOrUndefined(target, nameType, AccessFlags.None, null, null);
        if (idx is not null)
            return idx;
        if ((target.Flags & TypeFlags.Union) != 0)
        {
            var best = GetBestMatchingType(source, target, CompareTypesAssignableSimple);
            if (best is not null)
                return GetIndexedAccessTypeOrUndefined(best, nameType, AccessFlags.None, null, null);
        }
        return null;
    }

    private Type CheckExpressionForMutableLocationWithContextualType(Node next, Type sourcePropType)
    {
        PushContextualType(next, sourcePropType, false);
        var result = CheckExpressionForMutableLocation(next, CheckMode.Contextual);
        PopContextualType();
        return result;
    }

    private bool ElaborateArrowFunction(Node node, Type source, Type target, Relation relation, List<CheckerDiagnostic>? diagnosticOutput)
    {
        // Don't elaborate blocks or functions with annotated parameter types
        if (IsBlock(node.Body()) || node.Parameters().Any(static p => p.Type() is not null))
            return false;
        var sourceSig = GetSingleCallSignature(source);
        if (sourceSig is null)
            return false;
        var targetSignatures = GetSignaturesOfType(target, SignatureKind.Call);
        if (targetSignatures.Count == 0)
            return false;
        var returnExpression = node.Body();
        var sourceReturn = GetReturnTypeOfSignature(sourceSig);
        var targetReturn = GetUnionType([.. targetSignatures.Select(GetReturnTypeOfSignature)]);
        if (CheckTypeRelatedTo(sourceReturn, targetReturn, relation, null))
            return false;
        if (returnExpression is not null && ElaborateError(returnExpression, sourceReturn, targetReturn, relation, null, diagnosticOutput))
            return true;
        var diags = new List<CheckerDiagnostic>();
        CheckTypeRelatedToEx(sourceReturn, targetReturn, relation, returnExpression, null, diags);
        if (diags.Count != 0)
        {
            var diagnostic = diags[0];
            if (target.Symbol is { Declarations.Count: > 0 })
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(target.Symbol.Declarations[0], Diagnostic.The_expected_type_comes_from_the_return_type_of_this_signature));
            if ((GetFunctionFlags(node) & FunctionFlags.Async) == 0 && GetTypeOfPropertyOfType(sourceReturn, "then") is null &&
                CheckTypeRelatedTo(CreatePromiseType(sourceReturn), targetReturn, relation, null))
                diagnostic.AddRelatedInfo(NewDiagnosticForNode(node, Diagnostic.Did_you_mean_to_mark_this_function_as_async));
            ReportDiagnostic(diagnostic, diagnosticOutput);
            return true;
        }
        return false;
    }

    // A type is 'weak' if it is an object type with at least one optional property
    // and no required properties, call/construct signatures or index signatures
    private bool IsWeakType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Object) != 0)
        {
            var resolved = ResolveStructuredTypeMembers(t);
            return (resolved.Signatures?.Count ?? 0) == 0 && resolved.GetIndexInfos().Count == 0 && GetPropertyCountOfType(t) != 0 &&
                GetLayoutPropertiesOfType(t).All(static p => (p.Flags & SymbolFlags.Optional) != 0);
        }
        if ((t.Flags & TypeFlags.Substitution) != 0)
            return IsWeakType(t.AsSubstitutionType().BaseType);
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().All(IsWeakType);
        return false;
    }

    private bool HasCommonProperties(Type source, Type target, bool isComparingJsxAttributes)
    {
        foreach (var prop in GetPropertiesOfType(source))
        {
            if (IsKnownProperty(target, prop.Name, isComparingJsxAttributes))
                return true;
        }
        return false;
    }

    // Check if a property with the given name is known anywhere in the given type. In an object type, a property
    // is considered known if
    // 1. the object type is empty and the check is for assignability, or
    // 2. if the object type has index signatures, or
    // 3. if the property is actually declared in the object type
    //    (this means that 'toString', for example, is not usually a known property).
    // 4. In a union or intersection type,
    //    a property is considered known if it is known in any constituent type.
    private bool IsKnownProperty(Type targetType, string name, bool isComparingJsxAttributes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((targetType.Flags & TypeFlags.Object) != 0)
        {
            // For backwards compatibility a symbol-named property is satisfied by a string index signature. This
            // is incorrect and inconsistent with element access expressions, where it is an error, so eventually
            // we should remove this exception.
            if (GetPropertyOfObjectType(targetType, name) is not null ||
                GetApplicableIndexInfoForName(targetType, name) is not null ||
                IsLateBoundName(name) && GetIndexInfoOfType(targetType, StringType) is not null ||
                isComparingJsxAttributes && IsHyphenatedJsxName(name))
            {
                // For JSXAttributes, if the attribute has a hyphenated name, consider that the attribute to be known.
                return true;
            }
        }
        if ((targetType.Flags & TypeFlags.Substitution) != 0)
            return IsKnownProperty(targetType.AsSubstitutionType().BaseType, name, isComparingJsxAttributes);
        if ((targetType.Flags & TypeFlags.UnionOrIntersection) != 0 && IsExcessPropertyCheckTarget(targetType))
        {
            foreach (var t in targetType.Types())
            {
                if (IsKnownProperty(t, name, isComparingJsxAttributes))
                    return true;
            }
        }
        return false;
    }

    private static bool IsHyphenatedJsxName(string name) => name.Contains('-', StringComparison.Ordinal);

    private static bool IsExcessPropertyCheckTarget(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.Flags & TypeFlags.Object) != 0 && (t.ObjectFlags & ObjectFlags.ObjectLiteralPatternWithComputedProperties) == 0 ||
            (t.Flags & TypeFlags.NonPrimitive) != 0 ||
            (t.Flags & TypeFlags.Substitution) != 0 && IsExcessPropertyCheckTarget(t.AsSubstitutionType().BaseType) ||
            (t.Flags & TypeFlags.Union) != 0 && t.Types().Any(IsExcessPropertyCheckTarget) ||
            (t.Flags & TypeFlags.Intersection) != 0 && t.Types().All(IsExcessPropertyCheckTarget);
    }

    // Return true if the given type is deeply nested. We consider this to be the case when the given stack contains
    // maxDepth or more occurrences of types with the same recursion identity as the given type. The recursion identity
    // provides a shared identity for type instantiations that repeat in some (possibly infinite) pattern. For example,
    // in `type Deep<T> = { next: Deep<Deep<T>> }`, repeatedly referencing the `next` property leads to an infinite
    // sequence of ever deeper instantiations with the same recursion identity (in this case the symbol associated with
    // the object type literal).
    // A homomorphic mapped type is considered deeply nested if its target type is deeply nested, and an intersection is
    // considered deeply nested if any constituent of the intersection is deeply nested.
    // It is possible, though highly unlikely, for the deeply nested check to be true in a situation where a chain of
    // instantiations is not infinitely expanding. Effectively, we will generate a false positive when two types are
    // structurally equal to at least maxDepth levels, but unequal at some level beyond that.
    internal static bool IsDeeplyNestedType(Type t, List<Type> stack, int maxDepth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (stack.Count >= maxDepth)
        {
            var target = GetRecursionIdentityTarget(t);
            if ((target.Flags & TypeFlags.Intersection) != 0)
            {
                foreach (var u in target.Types())
                {
                    if (IsDeeplyNestedType(u, stack, maxDepth))
                        return true;
                }
            }
            else
            {
                var identity = GetRecursionIdentityFromTarget(target);
                var count = 0;
                var lastTypeId = 0;
                foreach (var u in stack)
                {
                    if (HasMatchingRecursionIdentity(u, identity))
                    {
                        // We only count occurrences with a higher type id than the previous occurrence, since higher
                        // type ids are an indicator of newer instantiations caused by recursion.
                        if (u.Id >= lastTypeId)
                        {
                            count++;
                            if (count >= maxDepth)
                                return true;
                        }
                        lastTypeId = u.Id;
                    }
                }
            }
        }
        return false;
    }

    private static bool HasMatchingRecursionIdentity(Type t, object identity)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var target = GetRecursionIdentityTarget(t);
        if ((target.Flags & TypeFlags.Intersection) != 0)
        {
            foreach (var u in target.Types())
            {
                if (HasMatchingRecursionIdentity(u, identity))
                    return true;
            }
            return false;
        }
        return GetRecursionIdentityFromTarget(target) == identity;
    }

    private Type? GetBestMatchingType(Type source, Type target, Func<Type, Type, Ternary> isRelatedTo) =>
        FindMatchingDiscriminantType(source, target, isRelatedTo) ??
        FindMatchingTypeReferenceOrTypeAliasReference(source, target) ??
        FindBestTypeForObjectLiteral(source, target) ??
        FindBestTypeForInvokable(source, target, SignatureKind.Call) ??
        FindBestTypeForInvokable(source, target, SignatureKind.Construct) ??
        FindMostOverlappyType(source, target);

    private static Type? FindMatchingTypeReferenceOrTypeAliasReference(Type source, Type unionTarget)
    {
        var sourceObjectFlags = source.ObjectFlags;
        if ((sourceObjectFlags & (ObjectFlags.Reference | ObjectFlags.Anonymous)) != 0 && (unionTarget.Flags & TypeFlags.Union) != 0)
        {
            foreach (var target in unionTarget.Types())
            {
                if ((target.Flags & TypeFlags.Object) != 0)
                {
                    var overlapObjFlags = sourceObjectFlags & target.ObjectFlags;
                    if ((overlapObjFlags & ObjectFlags.Reference) != 0 && source.Target() == target.Target())
                        return target;
                    if ((overlapObjFlags & ObjectFlags.Anonymous) != 0 && source.Alias is not null && target.Alias is not null && source.Alias.Symbol == target.Alias.Symbol)
                        return target;
                }
            }
        }
        return null;
    }

    private Type? FindBestTypeForInvokable(Type source, Type unionTarget, SignatureKind kind)
    {
        if (GetSignaturesOfType(source, kind).Count != 0)
            return unionTarget.Types().FirstOrDefault(t => GetSignaturesOfType(t, kind).Count != 0);
        return null;
    }

    private Type? FindMostOverlappyType(Type source, Type unionTarget)
    {
        Type? bestMatch = null;
        if ((source.Flags & (TypeFlags.Primitive | TypeFlags.InstantiablePrimitive)) == 0)
        {
            var matchingCount = 0;
            foreach (var target in unionTarget.Types())
            {
                if ((target.Flags & (TypeFlags.Primitive | TypeFlags.InstantiablePrimitive)) == 0)
                {
                    var overlap = GetIntersectionType([GetIndexType(source), GetIndexType(target)]);
                    if ((overlap.Flags & TypeFlags.Index) != 0)
                    {
                        // perfect overlap of keys
                        return target;
                    }
                    if (IsUnitType(overlap) || (overlap.Flags & TypeFlags.Union) != 0)
                    {
                        // We only want to account for literal types otherwise.
                        // If we have a union of index types, it seems likely that we
                        // needed to elaborate between two generic mapped types anyway.
                        var length = (overlap.Flags & TypeFlags.Union) != 0 ? overlap.Types().Count(IsUnitType) : 1;
                        if (length >= matchingCount)
                        {
                            bestMatch = target;
                            matchingCount = length;
                        }
                    }
                }
            }
        }
        return bestMatch;
    }

    private Type? FindBestTypeForObjectLiteral(Type source, Type unionTarget)
    {
        if ((source.ObjectFlags & ObjectFlags.ObjectLiteral) != 0 && SomeType(unionTarget, IsArrayLikeType))
            return unionTarget.Types().FirstOrDefault(t => !IsArrayLikeType(t));
        return null;
    }

    private bool ShouldReportUnmatchedPropertyError(Type source, Type target)
    {
        var typeCallSignatures = GetSignaturesOfStructuredType(source, SignatureKind.Call);
        var typeConstructSignatures = GetSignaturesOfStructuredType(source, SignatureKind.Construct);
        var typeProperties = GetPropertiesOfObjectType(source);
        if ((typeCallSignatures.Count != 0 || typeConstructSignatures.Count != 0) && typeProperties.Count == 0)
        {
            if (GetSignaturesOfType(target, SignatureKind.Call).Count != 0 && typeCallSignatures.Count != 0 ||
                GetSignaturesOfType(target, SignatureKind.Construct).Count != 0 && typeConstructSignatures.Count != 0)
            {
                // target has similar signature kinds to source, still focus on the unmatched property
                return true;
            }
            return false;
        }
        return true;
    }

    internal Symbol? GetUnmatchedProperty(Type source, Type target, bool requireOptionalProperties, bool matchDiscriminantProperties) =>
        GetUnmatchedPropertiesWorker(source, target, requireOptionalProperties, matchDiscriminantProperties, null);

    internal List<Symbol> GetUnmatchedProperties(Type source, Type target, bool requireOptionalProperties, bool matchDiscriminantProperties)
    {
        var props = new List<Symbol>();
        GetUnmatchedPropertiesWorker(source, target, requireOptionalProperties, matchDiscriminantProperties, props);
        return props;
    }

    private Symbol? GetUnmatchedPropertiesWorker(Type source, Type target, bool requireOptionalProperties, bool matchDiscriminantProperties, List<Symbol>? propsOut)
    {
        foreach (var layoutProp in GetLayoutPropertiesOfType(target))
        {
            var targetProp = layoutProp;
            // TODO: remove this when we support static private identifier fields and find other solutions to get privateNamesAndStaticFields test to pass
            if (IsStaticPrivateIdentifierProperty(targetProp))
                continue;
            if (requireOptionalProperties || (targetProp.Flags & SymbolFlags.Optional) == 0 && (GetCheckFlags(targetProp) & CheckFlags.Partial) == 0)
            {
                var sourceProp = GetPropertyOfType(source, targetProp.Name);
                if (sourceProp is null || matchDiscriminantProperties)
                    targetProp = GetPropertyOfType(target, targetProp.Name)!;
                if (sourceProp is null)
                {
                    if (propsOut is null)
                        return targetProp;
                    propsOut.Add(targetProp);
                }
                else if (matchDiscriminantProperties)
                {
                    var targetType = GetTypeOfSymbol(targetProp);
                    if ((targetType.Flags & TypeFlags.Unit) != 0)
                    {
                        var sourceType = GetTypeOfSymbol(sourceProp);
                        if (!((sourceType.Flags & TypeFlags.Any) != 0 || GetRegularTypeOfLiteralType(sourceType) == GetRegularTypeOfLiteralType(targetType)))
                        {
                            if (propsOut is null)
                                return targetProp;
                            propsOut.Add(targetProp);
                        }
                    }
                }
            }
        }
        return null;
    }

    private static IReadOnlyList<Symbol> ExcludeProperties(IReadOnlyList<Symbol> properties, HashSet<string>? excludedProperties)
    {
        if (excludedProperties is null || excludedProperties.Count == 0 || properties.Count == 0)
            return properties;
        List<Symbol>? reduced = null;
        for (var i = 0; i < properties.Count; i++)
        {
            var prop = properties[i];
            if (!excludedProperties.Contains(prop.Name))
            {
                reduced?.Add(prop);
            }
            else if (reduced is null)
            {
                reduced = [];
                for (var j = 0; j < i; j++)
                    reduced.Add(properties[j]);
            }
        }
        return reduced ?? properties;
    }

    private sealed class TypeDiscriminator(Checker c, List<Symbol> props, Func<Type, Type, Ternary> isRelatedTo) : IDiscriminator
    {
        public int Len() => props.Count;

        public string Name(int index) => props[index].Name;

        public bool Matches(int index, Type t)
        {
            var propType = c.GetTypeOfSymbol(props[index]);
            foreach (var s in propType.Distributed())
            {
                if (isRelatedTo(s, t) != Ternary.False)
                    return true;
            }
            return false;
        }
    }

    // checker.go ObjectLiteralDiscriminator
    private sealed class ObjectLiteralDiscriminator(Checker c, List<Node> props, List<Symbol> members) : IDiscriminator
    {
        public int Len() => props.Count + members.Count;

        public string Name(int index) => index < props.Count ? props[index].Symbol()!.Name : members[index - props.Count].Name;

        public bool Matches(int index, Type t)
        {
            Type propType;
            if (index < props.Count)
            {
                var prop = props[index];
                if (prop.Kind is Kind.PropertyAssignment or Kind.JsxAttribute)
                {
                    var initializer = prop.Initializer();
                    // A JSX attribute without an initializer is always true.
                    propType = initializer is not null ? c.GetContextFreeTypeOfExpression(initializer) : c.trueType;
                }
                else
                {
                    propType = c.GetContextFreeTypeOfExpression(prop.Name()!);
                }
            }
            else
            {
                propType = c.UndefinedType;
            }
            foreach (var s in propType.Distributed())
            {
                if (c.IsTypeAssignableTo(s, t))
                    return true;
            }
            return false;
        }
    }

    // Keep this up-to-date with the same logic within `getApparentTypeOfContextualType`, since they should behave similarly
    private Type? FindMatchingDiscriminantType(Type source, Type target, Func<Type, Type, Ternary> isRelatedTo)
    {
        if ((target.Flags & TypeFlags.Union) != 0 && (source.Flags & (TypeFlags.Intersection | TypeFlags.Object)) != 0)
        {
            var match = GetMatchingUnionConstituentForType(target, source);
            if (match is not null)
                return match;
            var discriminantProperties = FindDiscriminantProperties(GetPropertiesOfType(source), target);
            if (discriminantProperties.Count != 0)
            {
                var discriminator = new TypeDiscriminator(this, discriminantProperties, isRelatedTo);
                var discriminated = DiscriminateTypeByDiscriminableItems(target, discriminator);
                if (discriminated != target)
                    return discriminated;
            }
        }
        return null;
    }

    private List<Symbol> FindDiscriminantProperties(IReadOnlyList<Symbol> sourceProperties, Type target)
    {
        var result = new List<Symbol>();
        foreach (var sourceProperty in sourceProperties)
        {
            if (IsDiscriminantProperty(target, sourceProperty.Name))
                result.Add(sourceProperty);
        }
        return result;
    }

    internal bool IsDiscriminantProperty(Type? t, string name)
    {
        if (t is not null && (t.Flags & TypeFlags.Union) != 0)
        {
            var prop = GetUnionOrIntersectionProperty(t, name, false);
            if (prop is not null && (GetCheckFlags(prop) & CheckFlags.SyntheticProperty) != 0)
            {
                if ((GetCheckFlags(prop) & CheckFlags.IsDiscriminantComputed) == 0)
                {
                    SetCheckFlags(prop, GetCheckFlags(prop) | CheckFlags.IsDiscriminantComputed);
                    if ((GetCheckFlags(prop) & CheckFlags.NonUniformAndLiteral) == CheckFlags.NonUniformAndLiteral && !IsGenericType(GetTypeOfSymbol(prop)))
                        SetCheckFlags(prop, GetCheckFlags(prop) | CheckFlags.IsDiscriminant);
                }
                return (GetCheckFlags(prop) & CheckFlags.IsDiscriminant) != 0;
            }
        }
        return false;
    }

    internal Type? GetMatchingUnionConstituentForType(Type unionType, Type t)
    {
        var keyPropertyName = GetKeyPropertyName(unionType);
        if (keyPropertyName == "")
            return null;
        var propType = GetTypeOfPropertyOfType(t, keyPropertyName);
        if (propType is null)
            return null;
        return GetConstituentTypeForKeyType(unionType, propType);
    }

    // Return the name of a discriminant property for which it was possible and feasible to construct a map of
    // constituent types keyed by the literal types of the property by that name in each constituent type. Return
    // an empty string if no such discriminant property exists.
    internal string GetKeyPropertyName(Type t)
    {
        var u = t.AsUnionType();
        if (string.IsNullOrEmpty(u.KeyPropertyName))
            (u.KeyPropertyName, u.ConstituentMap) = ComputeKeyPropertyNameAndMap(t);
        if (u.KeyPropertyName == InternalSymbolName.Missing)
            return "";
        return u.KeyPropertyName;
    }

    // Given a union type for which getKeyPropertyName returned a non-empty string, return the constituent
    // that corresponds to the given key type for that property name.
    internal Type? GetConstituentTypeForKeyType(Type t, Type keyType)
    {
        var result = t.AsUnionType().ConstituentMap?.GetValueOrDefault(GetDiscriminantTypeForLiteralType(keyType));
        return result != UnknownType ? result : null;
    }

    private (string, Dictionary<Type, Type>?) ComputeKeyPropertyNameAndMap(Type t)
    {
        var types = t.Types();
        if (types.Count < 10 || (t.ObjectFlags & ObjectFlags.PrimitiveUnion) != 0 || types.Count(IsObjectOrInstantiableNonPrimitive) < 10)
            return (InternalSymbolName.Missing, null);
        var keyPropertyName = GetKeyPropertyCandidateName(types);
        if (keyPropertyName == "")
            return (InternalSymbolName.Missing, null);
        var mapByKeyProperty = MapTypesByKeyProperty(types, keyPropertyName);
        if (mapByKeyProperty is null)
            return (InternalSymbolName.Missing, null);
        return (keyPropertyName, mapByKeyProperty);
    }

    private static bool IsObjectOrInstantiableNonPrimitive(Type t) => (t.Flags & (TypeFlags.Object | TypeFlags.InstantiableNonPrimitive)) != 0;

    private string GetKeyPropertyCandidateName(IReadOnlyList<Type> types)
    {
        foreach (var t in types)
        {
            if ((t.Flags & (TypeFlags.Object | TypeFlags.InstantiableNonPrimitive)) != 0)
            {
                foreach (var p in GetPropertiesOfType(t))
                {
                    if (IsUnitType(GetTypeOfSymbol(p)))
                        return p.Name;
                }
            }
        }
        return "";
    }

    // Given a set of constituent types and a property name, create and return a map keyed by the literal
    // types of the property by that name in each constituent type. No map is returned if some key property
    // has a non-literal type or if less than 10 or less than 50% of the constituents have a unique key.
    // Entries with duplicate keys have unknownType as the value.
    private Dictionary<Type, Type>? MapTypesByKeyProperty(IReadOnlyList<Type> types, string keyPropertyName)
    {
        var typesByKey = new Dictionary<Type, Type>();
        var count = 0;
        foreach (var t in types)
        {
            if ((t.Flags & (TypeFlags.Object | TypeFlags.Intersection | TypeFlags.InstantiableNonPrimitive)) != 0)
            {
                var discriminant = GetTypeOfPropertyOfType(t, keyPropertyName);
                if (discriminant is null || !IsLiteralType(discriminant))
                    return null;
                var duplicate = false;
                foreach (var d in discriminant.Distributed())
                {
                    var key = GetDiscriminantTypeForLiteralType(d);
                    if (!typesByKey.TryGetValue(key, out var existing))
                    {
                        typesByKey[key] = t;
                    }
                    else if (existing != UnknownType)
                    {
                        typesByKey[key] = UnknownType;
                        duplicate = true;
                    }
                }
                if (!duplicate)
                    count++;
            }
        }
        if (count >= 10 && count * 2 >= types.Count)
            return typesByKey;
        return null;
    }

    internal Type DiscriminateTypeByDiscriminableItems(Type target, IDiscriminator discriminator)
    {
        var types = target.Types();
        var include = new Ternary[types.Count];
        for (var i = 0; i < types.Count; i++)
        {
            var t = types[i];
            include[i] = (t.Flags & TypeFlags.Primitive) == 0 && (GetReducedType(t).Flags & TypeFlags.Never) == 0 ? Ternary.True : Ternary.False;
        }
        for (var n = 0; n < discriminator.Len(); n++)
        {
            // If the remaining target types include at least one with a matching discriminant, eliminate those that
            // have non-matching discriminants. This ensures that we ignore erroneous discriminators and gradually
            // refine the target set without eliminating every constituent (which would lead to `never`).
            var matched = false;
            for (var i = 0; i < types.Count; i++)
            {
                if (include[i] != Ternary.False)
                {
                    var targetType = GetTypeOfPropertyOrIndexSignatureOfType(types[i], discriminator.Name(n));
                    if (targetType is not null)
                    {
                        if (discriminator.Matches(n, targetType))
                            matched = true;
                        else
                            include[i] = Ternary.Maybe;
                    }
                }
            }
            // Turn each Ternary.Maybe into Ternary.False if there was a match. Otherwise, revert to Ternary.True.
            for (var i = 0; i < types.Count; i++)
            {
                if (include[i] == Ternary.Maybe)
                    include[i] = matched ? Ternary.False : Ternary.True;
            }
        }
        if (include.Contains(Ternary.False))
        {
            var filteredTypes = new List<Type>();
            for (var i = 0; i < types.Count; i++)
            {
                if (include[i] == Ternary.True)
                    filteredTypes.Add(types[i]);
            }
            var filtered = GetUnionTypeEx(filteredTypes, UnionReduction.None, null, null);
            if ((filtered.Flags & TypeFlags.Never) == 0)
                return filtered;
        }
        return target;
    }

    private Type FilterPrimitivesIfContainsNonPrimitive(Type unionType)
    {
        if (MaybeTypeOfKind(unionType, TypeFlags.NonPrimitive))
        {
            var result = FilterType(unionType, IsNonPrimitiveType);
            if ((result.Flags & TypeFlags.Never) == 0)
                return result;
        }
        return unionType;
    }

    private static bool IsNonPrimitiveType(Type t) => (t.Flags & TypeFlags.Primitive) == 0;

    private (string, string) GetTypeNamesForErrorDisplay(Type left, Type right)
    {
        var leftStr = SymbolValueDeclarationIsContextSensitive(left.Symbol) ? TypeToStringEx(left, left.Symbol!.ValueDeclaration, TypeFormatFlags.AllowUniqueESSymbolType | TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) : TypeToString(left);
        var rightStr = SymbolValueDeclarationIsContextSensitive(right.Symbol) ? TypeToStringEx(right, right.Symbol!.ValueDeclaration, TypeFormatFlags.AllowUniqueESSymbolType | TypeFormatFlags.UseAliasDefinedOutsideCurrentScope) : TypeToString(right);
        if (leftStr == rightStr)
        {
            leftStr = GetTypeNameForErrorDisplay(left);
            rightStr = GetTypeNameForErrorDisplay(right);
        }
        return (leftStr, rightStr);
    }

    private string GetTypeNameForErrorDisplay(Type t) => TypeToStringEx(t, null, TypeFormatFlags.UseFullyQualifiedType);

    private bool SymbolValueDeclarationIsContextSensitive(Symbol? symbol) =>
        symbol?.ValueDeclaration is { } valueDeclaration && IsExpressionKind(valueDeclaration.Kind) && !IsContextSensitive(valueDeclaration);

    private bool TypeCouldHaveTopLevelSingletonTypes(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Okay, yes, 'boolean' is a union of 'true | false', but that's not useful
        // in error reporting scenarios. If you need to use this function but that detail matters,
        // feel free to add a flag.
        if ((t.Flags & TypeFlags.Boolean) != 0)
            return false;
        if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
            return t.Types().Any(TypeCouldHaveTopLevelSingletonTypes);
        if ((t.Flags & TypeFlags.Instantiable) != 0)
        {
            var constraint = GetConstraintOfType(t);
            if (constraint is not null && constraint != t)
                return TypeCouldHaveTopLevelSingletonTypes(constraint);
        }
        return IsUnitType(t) || (t.Flags & TypeFlags.TemplateLiteral) != 0 || (t.Flags & TypeFlags.StringMapping) != 0;
    }

    internal IReadOnlyList<VarianceFlags> GetVariances(Type t)
    {
        // Arrays and tuples are known to be covariant, no need to spend time computing this.
        if (t == globalArrayType || t == globalReadonlyArrayType || (t.ObjectFlags & ObjectFlags.Tuple) != 0)
            return arrayVariances;
        return GetVariancesWorker(t.Symbol!, t.AsInterfaceType()!.TypeParameters(), assignableRelation);
    }

    private List<VarianceFlags> GetAliasVariances(Symbol symbol) => GetAliasVariances(symbol, assignableRelation);

    private List<VarianceFlags> GetAliasVariances(Symbol symbol, Relation relation) =>
        GetVariancesWorker(symbol, TypeAliasLinksOf(symbol).TypeParameters ?? [], relation);

    // Return an array containing the variance of each type parameter. The variance is effectively
    // a digest of the type comparisons that occur for each type argument when instantiations of the
    // generic type are structurally compared. We infer the variance information by comparing
    // instantiations of the generic type for type arguments with known relations. The function
    // returns an empty slice when invoked recursively for the given generic type.
    private List<VarianceFlags> GetVariancesWorker(Symbol symbol, IReadOnlyList<Type> typeParameters, Relation relation)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var state = relation.VarianceState;
        var links = GetLinks(state.Links, symbol);
        if (links.Variances is null)
        {
            var varianceStack = state.Stack;
            var stackIndex = state.GetVarianceStackIndex(symbol);
            if (stackIndex < 0)
            {
                var saveResolutionStart = resolutionStart;
                if (varianceStack.Count == 0)
                    resolutionStart = typeResolutions.Count;
                varianceStack.Add((symbol, typeParameters));
                var variances = new List<VarianceFlags>(new VarianceFlags[typeParameters.Count]);
                for (var i = 0; i < typeParameters.Count; i++)
                {
                    var tp = typeParameters[i];
                    var modifiers = GetTypeParameterModifiers(tp);
                    VarianceFlags variance;
                    if ((modifiers & ModifierFlags.Out) != 0)
                    {
                        variance = (modifiers & ModifierFlags.In) != 0 ? VarianceFlags.Invariant : VarianceFlags.Covariant;
                    }
                    else if ((modifiers & ModifierFlags.In) != 0)
                    {
                        variance = VarianceFlags.Contravariant;
                    }
                    else
                    {
                        var saveReliabilityFlags = reliabilityFlags;
                        reliabilityFlags = 0;
                        // We first compare instantiations where the type parameter is replaced with
                        // marker types that have a known subtype relationship. From this we can infer
                        // invariance, covariance, contravariance or bivariance.
                        var typeWithSuper = CreateMarkerType(symbol, tp, markerSuperType);
                        var typeWithSub = CreateMarkerType(symbol, tp, markerSubType);
                        variance = (IsTypeRelatedTo(typeWithSub, typeWithSuper, relation) ? VarianceFlags.Covariant : 0) |
                            (IsTypeRelatedTo(typeWithSuper, typeWithSub, relation) ? VarianceFlags.Contravariant : 0);
                        // If the instantiations appear to be related bivariantly it may be because the
                        // type parameter is independent (i.e. it isn't witnessed anywhere in the generic
                        // type). To determine this we compare instantiations where the type parameter is
                        // replaced with marker types that are known to be unrelated.
                        if (variance == VarianceFlags.Bivariant && IsTypeRelatedTo(CreateMarkerType(symbol, tp, markerOtherType), typeWithSuper, relation))
                            variance = VarianceFlags.Independent;
                        if ((reliabilityFlags & RelationComparisonResult.ReportsUnmeasurable) != 0)
                            variance |= VarianceFlags.Unmeasurable;
                        if ((reliabilityFlags & RelationComparisonResult.ReportsUnreliable) != 0)
                            variance |= VarianceFlags.Unreliable;
                        reliabilityFlags = saveReliabilityFlags;
                    }
                    // If variance computation was restarted due to a circularity we may have already
                    // computed variances for this generic type. If so, we exit early.
                    if (links.Variances is { Count: > 0 })
                        break;
                    variances[i] = variance;
                }
                // Store the results unless a restarted computation has already stored them.
                if (links.Variances is not { Count: > 0 })
                    links.Variances = variances;
                varianceStack.RemoveAt(varianceStack.Count - 1);
                if (varianceStack.Count == 0)
                    resolutionStart = saveResolutionStart;
            }
            else
            {
                // We've detected a circularity. Since we may compute different variances depending on where
                // we enter a circularity, we find the generic type with the "smallest" symbol in the circular
                // region of the variance stack and restart the computation from there if necessary. This
                // ensures stable results for circular generic types.
                var minIndex = stackIndex;
                for (var i = stackIndex + 1; i < varianceStack.Count; i++)
                {
                    if (CompareSymbols(varianceStack[i].Symbol, varianceStack[minIndex].Symbol) < 0)
                        minIndex = i;
                }
                if (minIndex > stackIndex)
                {
                    var saveVarianceStack = varianceStack.ToList();
                    varianceStack.Clear();
                    GetVariancesWorker(saveVarianceStack[minIndex].Symbol, saveVarianceStack[minIndex].TypeParameters, relation);
                    varianceStack.AddRange(saveVarianceStack);
                }
                // Store an empty slice to mark that we can't compute variances for this type. We treat type
                // parameters as co-variant in this case.
                if (links.Variances is not { Count: > 0 })
                    links.Variances = [];
            }
        }
        return links.Variances;
    }

    private Type CreateMarkerType(Symbol symbol, Type source, Type target)
    {
        var mapper = new SimpleTypeMapper(source, target);
        var t = GetDeclaredTypeOfSymbol(symbol);
        if (IsErrorType(t))
            return t;
        Type result;
        if ((symbol.Flags & SymbolFlags.TypeAlias) != 0)
            result = GetTypeAliasInstantiation(symbol, [.. InstantiateTypes(TypeAliasLinksOf(symbol).TypeParameters, mapper) ?? []], null);
        else
            result = CreateTypeReference(t, [.. InstantiateTypes(t.AsInterfaceType()!.TypeParameters(), mapper) ?? []]);
        markerTypes.Add(result);
        return result;
    }

    private bool IsMarkerType(Type t) => markerTypes.Contains(t);

    private static ModifierFlags GetTypeParameterModifiers(Type tp)
    {
        var flags = ModifierFlags.None;
        if (tp.Symbol is not null)
        {
            foreach (var d in tp.Symbol.Declarations ?? [])
                flags |= d.ModifierFlags();
        }
        return flags & (ModifierFlags.In | ModifierFlags.Out | ModifierFlags.Const);
    }

    // Return true if the given type reference has a 'void' type argument for a covariant type parameter.
    // See comment at call in recursiveTypeRelatedTo for when this case matters.
    private static bool HasCovariantVoidArgument(IReadOnlyList<Type> typeArguments, IReadOnlyList<VarianceFlags> variances)
    {
        for (var i = 0; i < variances.Count; i++)
        {
            if ((variances[i] & VarianceFlags.VarianceMask) == VarianceFlags.Covariant && (typeArguments[i].Flags & TypeFlags.Void) != 0)
                return true;
        }
        return false;
    }

    internal bool IsSignatureAssignableTo(Signature source, Signature target, bool ignoreReturnTypes) =>
        CompareSignaturesRelated(source, target, ignoreReturnTypes ? SignatureCheckMode.IgnoreReturnTypes : SignatureCheckMode.None, false, null, CompareTypesAssignable, null) != Ternary.False;

    internal Ternary CompareSignaturesRelated(Signature source, Signature target, SignatureCheckMode checkMode, bool reportErrors, ErrorReporter? errorReporter,
        TypeComparerFn compareTypes, TypeMapper? reportUnreliableMarkers,
        Func<Signature, Signature, int?, bool>? strictParameter = null)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (source == target)
            return Ternary.True;
        if (!((checkMode & SignatureCheckMode.StrictTopSignature) != 0 && IsTopSignature(source)) && IsTopSignature(target))
            return Ternary.True;
        if ((checkMode & SignatureCheckMode.StrictTopSignature) != 0 && IsTopSignature(source) && !IsTopSignature(target))
            return Ternary.False;
        var targetCount = GetParameterCount(target);
        var sourceHasMoreParameters = false;
        if (!HasEffectiveRestParameter(target))
        {
            if ((checkMode & SignatureCheckMode.StrictArity) != 0)
                sourceHasMoreParameters = HasEffectiveRestParameter(source) || GetParameterCount(source) > targetCount;
            else
                sourceHasMoreParameters = GetMinArgumentCount(source) > targetCount;
        }
        if (sourceHasMoreParameters)
        {
            if (reportErrors && (checkMode & SignatureCheckMode.StrictArity) == 0)
            {
                // the second condition should be redundant, because there is no error reporting when comparing signatures by strict arity
                // since it is only done for subtype reduction
                errorReporter!(Diagnostic.Target_signature_provides_too_few_arguments_Expected_0_or_more_but_got_1, GetMinArgumentCount(source), targetCount);
            }
            return Ternary.False;
        }
        if (source.TypeParameters is { Count: > 0 } && source.TypeParameters != target.TypeParameters)
        {
            source = InstantiateSignatureInContextOf(source, target, null, compareTypes);
        }
        var sourceCount = GetParameterCount(source);
        var sourceRestType = GetNonArrayRestType(source);
        var targetRestType = GetNonArrayRestType(target);
        if (sourceRestType is not null || targetRestType is not null)
            InstantiateType(sourceRestType ?? targetRestType, reportUnreliableMarkers);
        var kind = target.Declaration?.Kind ?? Kind.Unknown;
        var strict = (checkMode & SignatureCheckMode.Callback) == 0 && strictFunctionTypes;
        var strictVariance = strict && kind != Kind.MethodDeclaration && kind != Kind.MethodSignature && kind != Kind.Constructor;
        // A null position denotes the explicit receiver.
        bool IsStrict(int? position) => strictVariance || strict && strictParameter?.Invoke(source, target, position) == true;
        var result = Ternary.True;
        var sourceThisType = GetThisTypeOfSignature(source);
        if (sourceThisType is not null && sourceThisType != VoidType)
        {
            var targetThisType = GetThisTypeOfSignature(target);
            if (targetThisType is not null)
            {
                // void sources are assignable to anything.
                var related = Ternary.False;
                if (!IsStrict(null))
                    related = compareTypes(sourceThisType, targetThisType, false);
                if (related == Ternary.False)
                    related = compareTypes(targetThisType, sourceThisType, reportErrors);
                if (related == Ternary.False)
                {
                    if (reportErrors)
                        errorReporter!(Diagnostic.The_this_types_of_each_signature_are_incompatible);
                    return Ternary.False;
                }
                result &= related;
            }
        }
        var paramCount = sourceRestType is not null || targetRestType is not null ? Math.Min(sourceCount, targetCount) : Math.Max(sourceCount, targetCount);
        var restIndex = sourceRestType is not null || targetRestType is not null ? paramCount - 1 : -1;
        for (var i = 0; i < paramCount; i++)
        {
            var sourceType = i == restIndex ? GetRestOrAnyTypeAtPosition(source, i) : TryGetTypeAtPosition(source, i);
            var targetType = i == restIndex ? GetRestOrAnyTypeAtPosition(target, i) : TryGetTypeAtPosition(target, i);
            if (sourceType is not null && targetType is not null && (sourceType != targetType || (checkMode & SignatureCheckMode.StrictArity) != 0))
            {
                var parameterStrictVariance = IsStrict(i);
                // In order to ensure that any generic type Foo<T> is at least co-variant with respect to T no matter
                // how Foo uses T, we need to relate parameters bi-variantly (given that parameters are input positions,
                // they naturally relate only contra-variantly). However, if the source and target parameters both have
                // function types with a single call signature, we know we are relating two callback parameters. In
                // that case it is sufficient to only relate the parameters of the signatures co-variantly because,
                // similar to return values, callback parameters are output positions. This means that a Promise<T>,
                // where T is used only in callback parameter positions, will be co-variant (as opposed to bi-variant)
                // with respect to T.
                Signature? sourceSig = null;
                Signature? targetSig = null;
                if ((checkMode & SignatureCheckMode.Callback) == 0 && !IsInstantiatedGenericParameter(source, i))
                    sourceSig = GetSingleCallSignature(GetNonNullableType(sourceType));
                if ((checkMode & SignatureCheckMode.Callback) == 0 && !IsInstantiatedGenericParameter(target, i))
                    targetSig = GetSingleCallSignature(GetNonNullableType(targetType));
                var callbacks = sourceSig is not null && targetSig is not null && GetTypePredicateOfSignature(sourceSig) is null && GetTypePredicateOfSignature(targetSig) is null &&
                    GetTypeFacts(sourceType, TypeFacts.IsUndefinedOrNull) == GetTypeFacts(targetType, TypeFacts.IsUndefinedOrNull);
                var related = Ternary.False;
                if (callbacks)
                {
                    related = CompareSignaturesRelated(targetSig!, sourceSig!, (checkMode & SignatureCheckMode.StrictArity) | (parameterStrictVariance ? SignatureCheckMode.StrictCallback : SignatureCheckMode.BivariantCallback),
                        reportErrors, errorReporter, compareTypes, reportUnreliableMarkers);
                }
                else
                {
                    if ((checkMode & SignatureCheckMode.Callback) == 0 && !parameterStrictVariance)
                        related = compareTypes(sourceType, targetType, false);
                    if (related == Ternary.False)
                        related = compareTypes(targetType, sourceType, reportErrors);
                }
                // With strict arity, (x: number | undefined) => void is a subtype of (x?: number | undefined) => void
                if (related != Ternary.False && (checkMode & SignatureCheckMode.StrictArity) != 0 && i >= GetMinArgumentCount(source) && i < GetMinArgumentCount(target) &&
                    compareTypes(sourceType, targetType, false) != Ternary.False)
                    related = Ternary.False;
                if (related == Ternary.False)
                {
                    if (reportErrors)
                        errorReporter!(Diagnostic.Types_of_parameters_0_and_1_are_incompatible, GetParameterNameAtPosition(source, i), GetParameterNameAtPosition(target, i));
                    return Ternary.False;
                }
                result &= related;
            }
        }
        if ((checkMode & SignatureCheckMode.IgnoreReturnTypes) == 0)
        {
            // If a signature resolution is already in-flight, skip issuing a circularity error
            // here and just use the `any` type directly
            var targetReturnType = GetNonCircularReturnTypeOfSignature(target);
            if (targetReturnType == VoidType || targetReturnType == AnyType)
                return result;
            var sourceReturnType = GetNonCircularReturnTypeOfSignature(source);
            // The following block preserves behavior forbidding boolean returning functions from being assignable to type guard returning functions
            var targetTypePredicate = GetTypePredicateOfSignature(target);
            if (targetTypePredicate is not null)
            {
                var sourceTypePredicate = GetTypePredicateOfSignature(source);
                if (sourceTypePredicate is not null)
                {
                    result &= CompareTypePredicateRelatedTo(sourceTypePredicate, targetTypePredicate, reportErrors, errorReporter, compareTypes);
                }
                else if (targetTypePredicate.Kind is TypePredicateKind.Identifier or TypePredicateKind.This)
                {
                    if (reportErrors)
                        errorReporter!(Diagnostic.Signature_0_must_be_a_type_predicate, SignatureToString(source));
                    return Ternary.False;
                }
            }
            else
            {
                // When relating callback signatures, we still need to relate return types bi-variantly as otherwise
                // the containing type wouldn't be co-variant. For example, interface Foo<T> { add(cb: () => T): void }
                // wouldn't be co-variant for T without this rule.
                var related = Ternary.False;
                if ((checkMode & SignatureCheckMode.BivariantCallback) != 0)
                    related = compareTypes(targetReturnType, sourceReturnType, false);
                if (related == Ternary.False)
                    related = compareTypes(sourceReturnType, targetReturnType, reportErrors);
                result &= related;
                if (result == Ternary.False && reportErrors)
                {
                    // The errors reported here serve as markers that trigger error chain reduction in the (*Relater).reportError
                    // method. The markers are elided in the final diagnostic chain and never actually reported.
                    Diagnostic message;
                    if (source.Parameters.Count == 0 && target.Parameters.Count == 0)
                    {
                        message = (source.Flags & SignatureFlags.Construct) != 0
                            ? Diagnostic.Construct_signatures_with_no_arguments_have_incompatible_return_types_0_and_1
                            : Diagnostic.Call_signatures_with_no_arguments_have_incompatible_return_types_0_and_1;
                    }
                    else
                    {
                        message = (source.Flags & SignatureFlags.Construct) != 0
                            ? Diagnostic.Construct_signature_return_types_0_and_1_are_incompatible
                            : Diagnostic.Call_signature_return_types_0_and_1_are_incompatible;
                    }
                    errorReporter!(message, TypeToString(sourceReturnType), TypeToString(targetReturnType));
                }
            }
        }
        return result;
    }

    private Ternary CompareTypePredicateRelatedTo(TypePredicate source, TypePredicate target, bool reportErrors, ErrorReporter? errorReporter, TypeComparerFn compareTypes)
    {
        if (source.Kind != target.Kind)
        {
            if (reportErrors)
            {
                errorReporter!(Diagnostic.A_this_based_type_guard_is_not_compatible_with_a_parameter_based_type_guard);
                errorReporter(Diagnostic.Type_predicate_0_is_not_assignable_to_1, TypePredicateToString(source), TypePredicateToString(target));
            }
            return Ternary.False;
        }
        if (source.Kind is TypePredicateKind.Identifier or TypePredicateKind.AssertsIdentifier)
        {
            if (source.ParameterIndex != target.ParameterIndex)
            {
                if (reportErrors)
                {
                    errorReporter!(Diagnostic.Parameter_0_is_not_in_the_same_position_as_parameter_1, source.ParameterName, target.ParameterName);
                    errorReporter(Diagnostic.Type_predicate_0_is_not_assignable_to_1, TypePredicateToString(source), TypePredicateToString(target));
                }
                return Ternary.False;
            }
        }
        Ternary related;
        if (source.Type == target.Type)
            related = Ternary.True;
        else if (source.Type is not null && target.Type is not null)
            related = compareTypes(source.Type, target.Type, reportErrors);
        else
            related = Ternary.False;
        if (related == Ternary.False && reportErrors)
            errorReporter!(Diagnostic.Type_predicate_0_is_not_assignable_to_1, TypePredicateToString(source), TypePredicateToString(target));
        return related;
    }

    // Returns true if `s` is `(...args: A) => R` where `A` is `any`, `any[]`, `never`, or `never[]`, and `R` is `any` or `unknown`.
    private bool IsTopSignature(Signature s)
    {
        if (s.TypeParameters is not { Count: > 0 } && (s.ThisParameter is null || IsTypeAny(GetTypeOfParameter(s.ThisParameter))) && s.Parameters.Count == 1 && SignatureHasRestParameter(s))
        {
            var paramType = GetTypeOfParameter(s.Parameters[0]);
            var restType = IsArrayType(paramType) ? GetTypeArguments(paramType)[0] : paramType;
            return (restType.Flags & (TypeFlags.Any | TypeFlags.Never)) != 0 && (GetReturnTypeOfSignature(s).Flags & TypeFlags.AnyOrUnknown) != 0;
        }
        return false;
    }

    private Type GetRestOrAnyTypeAtPosition(Signature source, int pos)
    {
        var restType = GetRestTypeAtPosition(source, pos, false);
        // A tuple like [any, ...T] still constrains arity and the remaining
        // parameters, even though its numeric index type can be any.
        if (GetElementTypeOfArrayType(restType) is { } elementType && IsTypeAny(elementType))
            return AnyType;
        return restType;
    }

    private bool IsInstantiatedGenericParameter(Signature signature, int pos)
    {
        if (signature.Target is null)
            return false;
        var t = TryGetTypeAtPosition(signature.Target, pos);
        return t is not null && IsGenericType(t);
    }

    // See signatureRelatedTo, compareSignaturesIdentical
    internal Ternary CompareSignaturesIdentical(Signature source, Signature target, bool partialMatch, bool ignoreThisTypes, bool ignoreReturnTypes, Func<Type, Type, Ternary> compareTypes)
    {
        if (source == target)
            return Ternary.True;
        if (!IsMatchingSignature(source, target, partialMatch))
            return Ternary.False;
        // Check that the two signatures have the same number of type parameters.
        if ((source.TypeParameters?.Count ?? 0) != (target.TypeParameters?.Count ?? 0))
            return Ternary.False;
        // Check that type parameter constraints and defaults match. If they do, instantiate the source
        // signature with the type parameters of the target signature and continue the comparison.
        if (target.TypeParameters is { Count: > 0 } targetTypeParameters)
        {
            var mapper = TypeMapper.NewTypeMapper(source.TypeParameters!, targetTypeParameters);
            for (var i = 0; i < targetTypeParameters.Count; i++)
            {
                var s = source.TypeParameters![i];
                var t = targetTypeParameters[i];
                if (!(s == t || compareTypes(InstantiateType(GetConstraintOrUnknownFromTypeParameter(s), mapper)!, GetConstraintOrUnknownFromTypeParameter(t)) != Ternary.False &&
                    compareTypes(InstantiateType(GetDefaultOrUnknownFromTypeParameter(s), mapper)!, GetDefaultOrUnknownFromTypeParameter(t)) != Ternary.False))
                    return Ternary.False;
            }
            source = InstantiateSignatureEx(source, mapper, true);
        }
        var result = Ternary.True;
        if (!ignoreThisTypes)
        {
            var sourceThisType = GetThisTypeOfSignature(source);
            if (sourceThisType is not null)
            {
                var targetThisType = GetThisTypeOfSignature(target);
                if (targetThisType is not null)
                {
                    var related = compareTypes(sourceThisType, targetThisType);
                    if (related == Ternary.False)
                        return Ternary.False;
                    result &= related;
                }
            }
        }
        for (var i = 0; i < GetParameterCount(target); i++)
        {
            var s = GetTypeAtPosition(source, i);
            var t = GetTypeAtPosition(target, i);
            var related = compareTypes(t, s);
            if (related == Ternary.False)
                return Ternary.False;
            result &= related;
        }
        if (!ignoreReturnTypes)
        {
            var sourceTypePredicate = GetTypePredicateOfSignature(source);
            var targetTypePredicate = GetTypePredicateOfSignature(target);
            if (sourceTypePredicate is not null || targetTypePredicate is not null)
                result &= CompareTypePredicatesIdentical(sourceTypePredicate, targetTypePredicate, compareTypes);
            else
                result &= compareTypes(GetReturnTypeOfSignature(source), GetReturnTypeOfSignature(target));
        }
        return result;
    }

    private bool IsMatchingSignature(Signature source, Signature target, bool partialMatch)
    {
        var sourceParameterCount = GetParameterCount(source);
        var targetParameterCount = GetParameterCount(target);
        var sourceMinArgumentCount = GetMinArgumentCount(source);
        var targetMinArgumentCount = GetMinArgumentCount(target);
        var sourceHasRestParameter = HasEffectiveRestParameter(source);
        var targetHasRestParameter = HasEffectiveRestParameter(target);
        // A source signature matches a target signature if the two signatures have the same number of required,
        // optional, and rest parameters.
        if (sourceParameterCount == targetParameterCount && sourceMinArgumentCount == targetMinArgumentCount && sourceHasRestParameter == targetHasRestParameter)
            return true;
        // A source signature partially matches a target signature if the target signature has no fewer required
        // parameters
        if (partialMatch && sourceMinArgumentCount <= targetMinArgumentCount)
            return true;
        return false;
    }

    internal bool CompareTypeParametersIdentical(IReadOnlyList<Type>? sourceParams, IReadOnlyList<Type>? targetParams)
    {
        sourceParams ??= [];
        targetParams ??= [];
        if (sourceParams.Count != targetParams.Count)
            return false;
        var mapper = TypeMapper.NewTypeMapper(targetParams, sourceParams);
        for (var i = 0; i < sourceParams.Count; i++)
        {
            var source = sourceParams[i];
            var target = targetParams[i];
            if (source == target)
                continue;
            // We instantiate the target type parameter constraints into the source types so we can recognize `<T, U extends T>` as the same as `<A, B extends A>`
            if (!IsTypeIdenticalTo(GetConstraintFromTypeParameter(source) ?? UnknownType, InstantiateType(GetConstraintFromTypeParameter(target) ?? UnknownType, mapper)!))
                return false;
            // We don't compare defaults - we just use the type parameter defaults from the first signature that seems to match.
            // It might make sense to combine these defaults in the future, but doing so intelligently requires knowing
            // if the parameter is used covariantly or contravariantly (so we intersect if it's used like a parameter or union if used like a return type)
            // and, since it's just an inference _default_, just picking one arbitrarily works OK.
        }
        return true;
    }

    private static Ternary CompareTypePredicatesIdentical(TypePredicate? source, TypePredicate? target, Func<Type, Type, Ternary> compareTypes)
    {
        if (source is null || target is null || !TypePredicateKindsMatch(source, target))
            return Ternary.False;
        if (source.Type == target.Type)
            return Ternary.True;
        if (source.Type is not null && target.Type is not null)
            return compareTypes(source.Type, target.Type);
        return Ternary.False;
    }

    private Type? GetEffectiveConstraintOfIntersection(IReadOnlyList<Type> types, bool targetIsUnion)
    {
        List<Type>? constraints = null;
        var hasDisjointDomainType = false;
        foreach (var t in types)
        {
            if ((t.Flags & TypeFlags.Instantiable) != 0)
            {
                // We keep following constraints as long as we have an instantiable type that is known
                // not to be circular or infinite (hence we stop on index access types).
                var constraint = GetConstraintOfType(t);
                while (constraint is not null && (constraint.Flags & (TypeFlags.TypeParameter | TypeFlags.Index | TypeFlags.Conditional)) != 0)
                    constraint = GetConstraintOfType(constraint);
                if (constraint is not null)
                {
                    constraints ??= [];
                    constraints.Add(constraint);
                    if (targetIsUnion)
                        constraints.Add(t);
                }
            }
            else if ((t.Flags & TypeFlags.DisjointDomains) != 0 || IsEmptyAnonymousObjectType(t))
            {
                hasDisjointDomainType = true;
            }
        }
        // If the target is a union type or if we are intersecting with types belonging to one of the
        // disjoint domains, we may end up producing a constraint that hasn't been examined before.
        if (constraints is not null && (targetIsUnion || hasDisjointDomainType))
        {
            if (hasDisjointDomainType)
            {
                // We add any types belong to one of the disjoint domains because they might cause the final
                // intersection operation to reduce the union constraints.
                foreach (var t in types)
                {
                    if ((t.Flags & TypeFlags.DisjointDomains) != 0 || IsEmptyAnonymousObjectType(t))
                        constraints.Add(t);
                }
            }
            // The source types were normalized; ensure the result is normalized too.
            return GetNormalizedType(GetIntersectionTypeEx(constraints, IntersectionFlags.NoConstraintReduction, null), false);
        }
        return null;
    }

    private static bool TemplateLiteralTypesDefinitelyUnrelated(TemplateLiteralType source, TemplateLiteralType target)
    {
        // Two template literal types with differences in their starting or ending text spans are definitely unrelated.
        var sourceStart = source.Texts[0];
        var targetStart = target.Texts[0];
        var sourceEnd = source.Texts[^1];
        var targetEnd = target.Texts[^1];
        var startLen = Math.Min(sourceStart.Length, targetStart.Length);
        var endLen = Math.Min(sourceEnd.Length, targetEnd.Length);
        return !string.Equals(sourceStart[..startLen], targetStart[..startLen], StringComparison.Ordinal) ||
            !string.Equals(sourceEnd[(sourceEnd.Length - endLen)..], targetEnd[(targetEnd.Length - endLen)..], StringComparison.Ordinal);
    }

    internal bool IsTypeMatchedByTemplateLiteralType(Type source, TemplateLiteralType target, TypeComparerFn? compareTypes = null)
    {
        compareTypes ??= CompareTypesAssignable;
        var inferences = InferTypesFromTemplateLiteralType(source, target, compareTypes);
        if (inferences is not null)
        {
            for (var i = 0; i < inferences.Count; i++)
            {
                if (!IsValidTypeForTemplateLiteralPlaceholder(inferences[i], target.TypeList[i], compareTypes))
                    return false;
            }
            return true;
        }
        return false;
    }

    internal List<Type>? InferTypesFromTemplateLiteralType(Type source, TemplateLiteralType target, TypeComparerFn compareTypes)
    {
        if ((source.Flags & TypeFlags.StringLiteral) != 0)
            return InferFromLiteralPartsToTemplateLiteral([GetStringLiteralValue(source)], [], target);
        if ((source.Flags & TypeFlags.TemplateLiteral) != 0)
        {
            var s = source.AsTemplateLiteralType();
            if (s.Texts.SequenceEqual(target.Texts, StringComparer.Ordinal))
            {
                return [.. s.TypeList.Select((u, i) =>
                    compareTypes(GetBaseConstraintOrType(u), GetBaseConstraintOrType(target.TypeList[i]), false) != Ternary.False ? u : GetStringLikeTypeForType(u))];
            }
            return InferFromLiteralPartsToTemplateLiteral(s.Texts, s.TypeList, target);
        }
        return null;
    }

    private Type GetStringLikeTypeForType(Type t)
    {
        if ((t.Flags & (TypeFlags.Any | TypeFlags.StringLike)) != 0)
            return t;
        return GetTemplateLiteralType(["", ""], [t]);
    }

    private bool IsValidTypeForTemplateLiteralPlaceholder(Type source, Type target, TypeComparerFn compareTypes)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((target.Flags & TypeFlags.Intersection) != 0)
            return target.Types().All(t => t == emptyTypeLiteralType || IsValidTypeForTemplateLiteralPlaceholder(source, t, compareTypes));
        if ((target.Flags & TypeFlags.String) != 0 || compareTypes(source, target, false) != Ternary.False)
            return true;
        if ((source.Flags & TypeFlags.StringLiteral) != 0)
        {
            var value = GetStringLiteralValue(source);
            return (target.Flags & TypeFlags.Number) != 0 && IsValidNumberString(value, false) ||
                (target.Flags & TypeFlags.BigInt) != 0 && IsValidBigIntString(value, false) ||
                (target.Flags & (TypeFlags.BooleanLiteral | TypeFlags.Nullable)) != 0 && value == IntrinsicNameOf(target) ||
                (target.Flags & TypeFlags.StringMapping) != 0 && IsMemberOfStringMapping(source, target) ||
                (target.Flags & TypeFlags.TemplateLiteral) != 0 && IsTypeMatchedByTemplateLiteralType(source, target.AsTemplateLiteralType(), compareTypes);
        }
        if ((source.Flags & TypeFlags.TemplateLiteral) != 0)
        {
            var texts = source.AsTemplateLiteralType().Texts;
            return texts.Count == 2 && texts[0] == "" && texts[1] == "" && compareTypes(source.AsTemplateLiteralType().TypeList[0], target, false) != Ternary.False;
        }
        return false;
    }

    // target.AsIntrinsicType().intrinsicName: the boolean literals are literal types here, named by their value.
    private static string IntrinsicNameOf(Type t) => t switch
    {
        IntrinsicType intrinsic => intrinsic.IntrinsicName,
        LiteralType { Value: bool b } => b ? "true" : "false",
        _ => "",
    };

    private static string VisibilityToString(ModifierFlags flags)
    {
        if (flags == ModifierFlags.Private)
            return "private";
        if (flags == ModifierFlags.Protected)
            return "protected";
        return "public";
    }

    internal readonly record struct ErrorState(ErrorChain? ErrorChain, List<CheckerDiagnostic>? RelatedInfo);

    internal sealed class ErrorChain(ErrorChain? next, Diagnostic message, object?[] args)
    {
        public ErrorChain? Next { get; } = next;

        public Diagnostic Message { get; } = message;

        public object?[] Args { get; } = args;
    }

    private Relater GetRelater()
    {
        var r = freeRelater ?? new Relater(this);
        freeRelater = r.next;
        return r;
    }

    private void PutRelater(Relater r)
    {
        r.Reset(freeRelater);
        freeRelater = r;
    }

    private Type GetTypeOfPropertyInTypes(IReadOnlyList<Type> types, string name) =>
        GetUnionType([.. types.Select(t => GetTypeOfPropertyInType(t, name))]);

    private Type GetTypeOfPropertyInType(Type t, string name)
    {
        t = GetApparentType(t);
        var prop = (t.Flags & TypeFlags.UnionOrIntersection) != 0 ? GetPropertyOfUnionOrIntersectionType(t, name, false) : GetPropertyOfObjectType(t, name);
        if (prop is not null)
            return GetTypeOfSymbol(prop);
        var indexInfo = GetApplicableIndexInfoForName(t, name);
        if (indexInfo is not null)
            return indexInfo.ValueType;
        return UndefinedType;
    }

    private static bool ShouldCheckAsExcessProperty(Symbol prop, Symbol? container) =>
        prop.ValueDeclaration is not null && container?.ValueDeclaration is not null && prop.ValueDeclaration.Parent == container.ValueDeclaration;

    private static bool IsIgnoredJsxProperty(Type source, Symbol sourceProp) =>
        (source.ObjectFlags & ObjectFlags.JsxAttributes) != 0 && IsHyphenatedJsxName(sourceProp.Name);

    private bool IsTypeSubsetOf(Type source, Type target) =>
        source == target || (source.Flags & TypeFlags.Never) != 0 || (target.Flags & TypeFlags.Union) != 0 && IsTypeSubsetOfUnion(source, target);

    private bool IsTypeSubsetOfUnion(Type source, Type target)
    {
        if ((source.Flags & TypeFlags.Union) != 0)
        {
            var sourceTypes = source.Types();
            var targetTypes = target.Types();
            if (sourceTypes.Count > targetTypes.Count)
                return false;
            // Union types are sorted by CompareTypes, so the next source type can only appear after the previous one.
            // (Upstream chooses between this scan and a binary search by cost; both give the same answer.)
            var start = 0;
            foreach (var t in sourceTypes)
            {
                var i = -1;
                for (var k = start; k < targetTypes.Count; k++)
                {
                    if (targetTypes[k] == t)
                    {
                        i = k;
                        break;
                    }
                }
                if (i < 0)
                    return false;
                start = i + 1;
            }
            return true;
        }
        if ((source.Flags & TypeFlags.EnumLike) != 0 && GetBaseTypeOfEnumLikeType(source) == target)
            return true;
        return ContainsType(target.Types(), source);
    }

    // Return true if the type was inferred from
    //   - an object literal, object type literal, enum type, or a value module and has no call or construct signatures, or
    //   - a JS expando object literal or a rest type, or
    //   - a reverse mapped type with a source for which one of the above is true.
    internal bool IsObjectTypeWithInferableIndex(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().All(IsObjectTypeWithInferableIndex);
        return t.Symbol is not null && (t.Symbol.Flags & (SymbolFlags.ObjectLiteral | SymbolFlags.TypeLiteral | SymbolFlags.Enum | SymbolFlags.ValueModule)) != 0 &&
            (t.Symbol.Flags & SymbolFlags.Class) == 0 && !TypeHasCallOrConstructSignatures(t) ||
            (t.ObjectFlags & (ObjectFlags.JSLiteral | ObjectFlags.ObjectRestType)) != 0 ||
            (t.ObjectFlags & ObjectFlags.ReverseMapped) != 0 && IsObjectTypeWithInferableIndex(t.AsReverseMappedType().Source);
    }

    private static string AddToDottedName(string head, string tail)
    {
        if (head.StartsWith("new ", StringComparison.Ordinal))
            head = "(" + head + ")";
        var pos = 0;
        while (true)
        {
            if (tail[pos..].StartsWith('('))
                pos++;
            else if (tail[pos..].StartsWith("new ", StringComparison.Ordinal))
                pos += 4;
            else
                break;
        }
        var prefix = tail[..pos];
        var suffix = tail[pos..];
        if (suffix.StartsWith('['))
            return prefix + head + suffix;
        return prefix + head + "." + suffix;
    }

    private static string GetPropertyNameArg(object? arg)
    {
        var s = (string)arg!;
        if (s.Length != 0 && (s[0] == '"' || s[0] == '\'' || s[0] == '`'))
            return "[" + s + "]";
        return s;
    }

    private static bool IsConversionOrInterfaceImplementationMessage(Diagnostic? message) =>
        message == Diagnostic.Class_0_incorrectly_implements_interface_1 ||
        message == Diagnostic.Class_0_incorrectly_implements_class_1_Did_you_mean_to_extend_1_and_inherit_its_members_as_a_subclass ||
        message == Diagnostic.Conversion_of_type_0_to_type_1_may_be_a_mistake_because_neither_type_sufficiently_overlaps_with_the_other_If_this_was_intentional_convert_the_expression_to_unknown_first ||
        message == Diagnostic.Its_instance_type_0_is_not_a_valid_JSX_element ||
        message == Diagnostic.Its_return_type_0_is_not_a_valid_JSX_element ||
        message == Diagnostic.Its_element_type_0_is_not_a_valid_JSX_element;

    private static int ChainDepth(ErrorChain? chain)
    {
        var depth = 0;
        while (chain is not null)
        {
            depth++;
            chain = chain.Next;
        }
        return depth;
    }

    private bool IsDistributionDependent(ConditionalRoot root) =>
        root.IsDistributive && (IsTypeParameterPossiblyReferenced(root.CheckType, root.Node.TrueTypeSlot!) || IsTypeParameterPossiblyReferenced(root.CheckType, root.Node.FalseTypeSlot!));

    // ---- checker.go ------------------------------------------------------------------------------------

    private static (RelationKey, bool) GetRelationKey(Type source, Type target, IntersectionState intersectionState, bool isIdentity, bool ignoreConstraints)
    {
        if (isIdentity && source.Id > target.Id)
            (source, target) = (target, source);
        var constrained = false;
        if (IsTypeReferenceWithGenericArguments(source, 4, ignoreConstraints, ref constrained) && IsTypeReferenceWithGenericArguments(target, 4, ignoreConstraints, ref constrained) && !constrained)
        {
            var b = new StringBuilder();
            WriteGenericTypeReferences(b, source, target);
            return (new RelationKey(new TypeKey(b.ToString()), intersectionState), constrained);
        }
        return (new RelationKey(new TypeKey(source.Id, target.Id), intersectionState), constrained);
    }

    private static void WriteGenericTypeReferences(StringBuilder b, Type source, Type target)
    {
        var typeParameters = new List<Type>(8);
        void WriteTypeReference(Type reference)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            b.Append(reference.Target()!.Id);
            foreach (var t in reference.AsTypeReference()!.ResolvedTypeArguments ?? [])
            {
                if ((t.Flags & TypeFlags.TypeParameter) != 0)
                {
                    var index = typeParameters.IndexOf(t);
                    if (index < 0)
                    {
                        index = typeParameters.Count;
                        typeParameters.Add(t);
                    }
                    b.Append('=').Append(index);
                }
                else if (!t.Checker.CouldContainTypeVariables(t))
                {
                    b.Append('-').Append(t.Id);
                }
                else
                {
                    b.Append('<');
                    WriteTypeReference(t);
                    b.Append('>');
                }
            }
        }
        WriteTypeReference(source);
        b.Append(',');
        WriteTypeReference(target);
    }

    // Return true if the given type is a non-deferred type reference for which every type argument is either
    // a type parameter, a type that doesn't contain type variables, or itself a non-deferred type reference
    // that satisfies these conditions. When ignoreConstraints is false, record in the constrained flag whether
    // any type argument has a constraint.
    private static bool IsTypeReferenceWithGenericArguments(Type t, int maxDepth, bool ignoreConstraints, ref bool constrained)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!IsNonDeferredTypeReference(t))
            return false;
        foreach (var u in t.Checker.GetTypeArguments(t))
        {
            if ((u.Flags & TypeFlags.TypeParameter) != 0)
            {
                if (!ignoreConstraints && u.Checker.GetConstraintOfTypeParameter(u) is not null)
                    constrained = true;
                continue;
            }
            if (!u.Checker.CouldContainTypeVariables(u) || (maxDepth > 0 && IsTypeReferenceWithGenericArguments(u, maxDepth - 1, ignoreConstraints, ref constrained)))
                continue;
            return false;
        }
        return true;
    }

    private static bool IsNonDeferredTypeReference(Type t) => (t.ObjectFlags & ObjectFlags.Reference) != 0 && t.AsTypeReference()!.Node is null;

    private bool IsUnknownLikeUnionType(Type t)
    {
        if (strictNullChecks && (t.Flags & TypeFlags.Union) != 0)
        {
            if ((t.ObjectFlags & ObjectFlags.IsUnknownLikeUnionComputed) == 0)
            {
                t.ObjectFlags |= ObjectFlags.IsUnknownLikeUnionComputed;
                var types = t.Types();
                if (types.Count >= 3 && (types[0].Flags & TypeFlags.Undefined) != 0 && (types[1].Flags & TypeFlags.Null) != 0 && types.Any(IsEmptyAnonymousObjectType))
                    t.ObjectFlags |= ObjectFlags.IsUnknownLikeUnion;
            }
            return (t.ObjectFlags & ObjectFlags.IsUnknownLikeUnion) != 0;
        }
        return false;
    }

    private bool TypeHasCallOrConstructSignatures(Type t) =>
        (t.Flags & TypeFlags.StructuredType) != 0 && (ResolveStructuredTypeMembers(t).Signatures?.Count ?? 0) != 0;

    internal Type GetNormalizedType(Type t, bool writing)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Most paths settle immediately. Defer to the error type if repeated
        // simplification manufactures a new reference at every step.
        for (var step = 0; step < 100; step++)
        {
            ThrowIfCancellationRequested();
            Type n;
            if (IsFreshLiteralType(t))
                n = t.AsLiteralType().RegularType!;
            else if (IsGenericTupleType(t))
                n = GetNormalizedTupleType(t, writing);
            else if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
                n = t.AsTypeReference()!.Node is not null ? CreateTypeReference(t.Target()!, [.. GetTypeArguments(t)]) : GetSingleBaseForNonAugmentingSubtype(t) ?? t;
            else if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
                n = GetNormalizedUnionOrIntersectionType(t, writing);
            else if ((t.Flags & TypeFlags.Substitution) != 0)
                n = writing ? t.AsSubstitutionType().BaseType : GetSubstitutionIntersection(t);
            else if ((t.Flags & TypeFlags.Simplifiable) != 0)
                n = GetSimplifiedType(t, writing);
            else
                return t;
            if (n == t)
                return n;
            t = n;
        }
        Error(currentNode, Diagnostic.Type_instantiation_is_excessively_deep_and_possibly_infinite);
        return ErrorType;
    }

    private Type GetNormalizedUnionOrIntersectionType(Type t, bool writing)
    {
        var reduced = GetReducedType(t);
        if (reduced != t)
            return reduced;
        if ((t.Flags & TypeFlags.Intersection) != 0 && ShouldNormalizeIntersection(t))
        {
            // Normalization handles cases like
            // Partial<T>[K] & ({} | null) ==>
            // Partial<T>[K] & {} | Partial<T>[K} & null ==>
            // (T[K] | undefined) & {} | (T[K] | undefined) & null ==>
            // T[K] & {} | undefined & {} | T[K] & null | undefined & null ==>
            // T[K] & {} | T[K] & null
            var types = t.Types();
            var normalizedTypes = SameMap(types, u => GetNormalizedType(u, writing));
            if (normalizedTypes != types)
                return GetIntersectionType(normalizedTypes);
        }
        return t;
    }

    private bool ShouldNormalizeIntersection(Type t)
    {
        var hasInstantiable = false;
        var hasNullableOrEmpty = false;
        foreach (var u in t.Types())
        {
            hasInstantiable = hasInstantiable || (u.Flags & TypeFlags.Instantiable) != 0;
            hasNullableOrEmpty = hasNullableOrEmpty || (u.Flags & TypeFlags.Nullable) != 0 || IsEmptyAnonymousObjectType(u);
            if (hasInstantiable && hasNullableOrEmpty)
                return true;
        }
        return false;
    }

    private Type GetNormalizedTupleType(Type t, bool writing)
    {
        var elements = GetElementTypes(t);
        var normalizedElements = SameMap(elements, u => (u.Flags & TypeFlags.Simplifiable) != 0 ? GetSimplifiedType(u, writing) : u);
        if (normalizedElements != elements)
            return CreateNormalizedTupleType(t.Target()!, [.. normalizedElements]);
        return t;
    }

    private Type? GetSingleBaseForNonAugmentingSubtype(Type t)
    {
        if ((t.ObjectFlags & ObjectFlags.Reference) == 0 || (t.Target()!.ObjectFlags & ObjectFlags.ClassOrInterface) == 0)
            return null;
        var key = (CachedTypeKind.EquivalentBaseType, t.Id);
        if ((t.ObjectFlags & ObjectFlags.IdenticalBaseTypeCalculated) != 0)
            return cachedTypes.GetValueOrDefault(key);
        t.ObjectFlags |= ObjectFlags.IdenticalBaseTypeCalculated;
        var target = t.Target()!;
        if ((target.ObjectFlags & ObjectFlags.Class) != 0)
        {
            var baseTypeNode = GetBaseTypeNodeOfClass(target);
            // A base type expression may circularly reference the class itself (e.g. as an argument to function call), so we only
            // check for base types specified as simple qualified names.
            if (baseTypeNode is not null && !IsIdentifier(baseTypeNode.Expression()) && !IsPropertyAccessExpression(baseTypeNode.Expression()))
                return null;
        }
        var bases = GetBaseTypes(target);
        if (bases.Count != 1)
            return null;
        if (GetMembersOfSymbol(t.Symbol!).Count != 0)
        {
            // If the interface has any members, they may subtype members in the base, so we should do a full structural comparison
            return null;
        }
        var typeParameters = target.AsInterfaceType()!.TypeParameters();
        var instantiatedBase = typeParameters.Count == 0
            ? bases[0]
            : InstantiateType(bases[0], TypeMapper.NewTypeMapper(typeParameters, [.. GetTypeArguments(t).Take(typeParameters.Count)]))!;
        if (GetTypeArguments(t).Count > typeParameters.Count)
            instantiatedBase = GetTypeWithThisArgument(instantiatedBase, GetTypeArguments(t)[^1], false);
        cachedTypes[key] = instantiatedBase;
        return instantiatedBase;
    }

    internal Signature InstantiateSignatureInContextOf(Signature signature, Signature contextualSignature, InferenceContext? inferenceContext = null, TypeComparerFn? compareTypes = null)
    {
        var context = NewInferenceContext(GetTypeParametersForMapper(signature), signature, InferenceFlags.None, compareTypes);
        // We clone the inferenceContext to avoid fixing. For example, when the source signature is <T>(x: T) => T[] and
        // the contextual signature is (...args: A) => B, we want to infer the element type of A's constraint (say 'any')
        // for T but leave it possible to later infer '[any]' back to A.
        var restType = GetEffectiveRestType(contextualSignature);
        TypeMapper? mapper = null;
        if (inferenceContext is not null)
            mapper = restType is not null && (restType.Flags & TypeFlags.TypeParameter) != 0 ? inferenceContext.NonFixingMapper : inferenceContext.Mapper;
        var sourceSignature = mapper is not null ? InstantiateSignature(contextualSignature, mapper) : contextualSignature;
        ApplyToParameterTypes(sourceSignature, signature, (source, target) =>
        {
            // Type parameters from outer context referenced by source type are fixed by instantiation of the source type
            InferTypes(context.Inferences, source, target, InferencePriority.None, false);
        });
        if (inferenceContext is null)
        {
            ApplyToReturnTypes(contextualSignature, signature, (source, target) =>
                InferTypes(context.Inferences, source, target, InferencePriority.ReturnType, false));
        }
        return GetSignatureInstantiation(signature, GetInferredTypes(context), false, null);
    }

    // Return true if source property is a valid override of protected parts of target property.
    private bool IsValidOverrideOf(Symbol sourceProp, Symbol targetProp) =>
        !ForEachProperty(targetProp, tp =>
            (GetDeclarationModifierFlagsFromSymbol(tp) & ModifierFlags.Protected) != 0 && !IsPropertyInClassDerivedFrom(sourceProp, GetDeclaringClass(tp)));

    // Return true if some underlying source property is declared in a class that derives
    // from the given base class.
    private bool IsPropertyInClassDerivedFrom(Symbol prop, Type? baseClass) =>
        ForEachProperty(prop, sp => GetDeclaringClass(sp) is { } sourceClass && HasBaseType(sourceClass, baseClass!));

    private Type? GetTypeOfPropertyOrIndexSignatureOfType(Type t, string name)
    {
        var propType = GetTypeOfPropertyOfType(t, name);
        if (propType is not null)
            return propType;
        var indexInfo = GetApplicableIndexInfoForName(t, name);
        if (indexInfo is not null)
            return AddOptionalityEx(indexInfo.ValueType, true, true);
        return null;
    }

    private static Node GetEffectiveCheckNode(Node argument) =>
        SkipOuterExpressions(argument, OuterExpressionKinds.Parentheses | OuterExpressionKinds.Satisfies);

    // getLayoutPropertiesOfType: the lazy member layout is not translated, so the layout properties are
    // the properties of the reduced apparent type.
    private IReadOnlyList<Symbol> GetLayoutPropertiesOfType(Type t) => GetPropertiesOfType(GetReducedApparentType(t));

    private int GetPropertyCountOfType(Type t) => GetPropertiesOfType(GetReducedApparentType(t)).Count;

    private static bool IsPartialMappedType(Type t) =>
        (t.ObjectFlags & ObjectFlags.Mapped) != 0 && (GetMappedTypeModifiers(t) & MappedTypeModifiers.IncludeOptional) != 0;

    private List<Symbol> GetExactOptionalUnassignableProperties(Type source, Type target)
    {
        if (IsTupleType(source) && IsTupleType(target))
            return [];
        return [.. GetPropertiesOfType(target).Where(targetProp => IsExactOptionalPropertyMismatch(GetTypeOfPropertyOfType(source, targetProp.Name), GetTypeOfSymbol(targetProp)))];
    }

    private bool IsExactOptionalPropertyMismatch(Type? source, Type? target) =>
        source is not null && target is not null && MaybeTypeOfKind(source, TypeFlags.Undefined) && ContainsMissingType(target);

    // utilities.go isValidNumberString
    private static bool IsValidNumberString(string s, bool roundTripOnly)
    {
        if (s == "")
            return false;
        var n = JsNumber.FromString(s);
        return !double.IsNaN(n) && !double.IsInfinity(n) && (!roundTripOnly || JsNumber.ToString(n) == s);
    }

    // utilities.go isValidBigIntString: upstream scans `s + "n"` as a bigint literal, with an optional
    // leading minus; the same grammar is checked here directly (decimal, or 0x, 0o, 0b, without separators).
    private static bool IsValidBigIntString(string s, bool roundTripOnly)
    {
        if (s == "")
            return false;
        var text = s;
        var negative = false;
        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
            i++;
        if (i < text.Length && text[i] == '-')
        {
            negative = true;
            i++;
            while (i < text.Length && char.IsWhiteSpace(text[i]))
                i++;
        }
        var digits = text[i..];
        if (digits.Length == 0)
            return false;
        bool valid;
        if (digits.Length > 2 && digits[0] == '0' && digits[1] is 'x' or 'X')
            valid = digits[2..].All(Uri.IsHexDigit);
        else if (digits.Length > 2 && digits[0] == '0' && digits[1] is 'o' or 'O')
            valid = digits[2..].All(static ch => ch is >= '0' and <= '7');
        else if (digits.Length > 2 && digits[0] == '0' && digits[1] is 'b' or 'B')
            valid = digits[2..].All(static ch => ch is '0' or '1');
        else
            valid = digits.All(char.IsAsciiDigit) && (digits.Length == 1 || digits[0] != '0');
        if (!valid)
            return false;
        if (!roundTripOnly)
            return true;
        if (!digits.All(char.IsAsciiDigit))
            return false;
        var trimmed = digits.TrimStart('0');
        return s == (negative && trimmed.Length != 0 ? "-" : "") + (trimmed.Length == 0 ? "0" : trimmed);
    }

    // exports.go IsDistributedTypeParameter
    internal static bool IsDistributedTypeParameter(Type t) => (t.Flags & TypeFlags.TypeParameter) != 0 && t.AsTypeParameter().IsDistributed;

    // utilities.go ValueToString
    private static string ValueToString(object? value) => value switch
    {
        string s => NodeBuilder.QuoteString(s),
        double n => JsNumber.ToString(n),
        bool b => b ? "true" : "false",
        PseudoBigInt big => big + "n",
        _ => throw new InvalidOperationException("unhandled value type in valueToString"),
    };

    // printer.go signatureToString and typePredicateToString, through the printer's signature and
    // predicate text.
    internal string SignatureToString(Signature signature)
    {
        var isConstructor = (signature.Flags & SignatureFlags.Construct) != 0;
        return new NodeBuilder(this, null, TypeFormatFlags.None).SignatureForDisplay(signature, isConstructor ? Kind.ConstructSignature : Kind.CallSignature);
    }

    internal string TypePredicateToString(TypePredicate typePredicate) =>
        new NodeBuilder(this, null, TypeFormatFlags.UseAliasDefinedOutsideCurrentScope).TypePredicateToText(typePredicate);

    // program.IsSourceFileDefaultLibrary: there is no program here; a default library file is a lib.*.d.ts
    // declaration file.
    private static bool IsSourceFileDefaultLibrary(SourceFile file)
    {
        var name = Path.GetFileName(file.FileName);
        return file.IsDeclarationFile && name.StartsWith("lib.", StringComparison.Ordinal) && name.EndsWith(".d.ts", StringComparison.Ordinal);
    }

    // ast.IsObjectLiteralElement
    private static bool IsObjectLiteralElement(Node node) => node.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment or Kind.SpreadAssignment or
        Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor or Kind.JsxAttribute or Kind.JsxSpreadAttribute;

    private static Type? GetSuggestedTypeForNonexistentStringLiteralType(Type source, Type target) => null;
}
