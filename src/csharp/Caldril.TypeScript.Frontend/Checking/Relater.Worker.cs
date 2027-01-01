// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/relater.go: the Relater
// struct and its methods: isRelatedToSimple, isRelatedToWorker, isRelatedTo, isRelatedToEx,
// hasExcessProperties, unionOrIntersectionRelatedTo, someTypeRelatedToType, eachTypeRelatedToType,
// getUndefinedStrippedTargetIfNeeded, typeRelatedToSomeType, typeRelatedToEachType,
// eachTypeRelatedToSomeType, recursiveTypeRelatedTo, resetMaybeStack, getErrorState,
// restoreErrorState, structuredTypeRelatedTo, isSourceIntersectionNeedingExtraCheck,
// relateVariances, structuredTypeRelatedToWorker, typeArgumentsRelatedTo, mappedTypeRelatedTo,
// typeRelatedToDiscriminatedType, propertiesRelatedTo, propertyRelatedTo,
// isPropertySymbolTypeRelated, reportUnmatchedProperty, tryElaborateArrayLikeErrors,
// tryElaborateErrorsForPrimitivesAndObjects, propertiesIdenticalTo, signaturesRelatedTo,
// constructorVisibilitiesAreCompatible, signatureRelatedTo, signaturesIdenticalTo,
// indexSignaturesRelatedTo, typeRelatedToIndexInfo, membersRelatedToIndexInfo, indexInfoRelatedTo,
// indexSignaturesIdenticalTo, reportErrorResults, reportRelationError, reportError,
// getChainMessage, chainArgsMatch.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The Relater is a class nested in the checker (so that it reads the
// checker's members as upstream's r.c does). Deferred: JSX (the JSX attribute messages of
// hasExcessProperties and the IntrinsicAttributes case of reportErrorResults), the spelling
// suggestions, and tracing (traceUnionsOrIntersectionsTooLarge).

using System.Globalization;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private sealed class Relater(Checker c)
    {
        internal Relation relation = null!;
        internal Node? errorNode;
        internal ErrorChain? errorChain;
        internal List<CheckerDiagnostic>? relatedInfo;
        private readonly List<RelationKey> maybeKeys = [];
        private readonly HashSet<RelationKey> maybeKeysSet = [];
        private readonly List<Type> sourceStack = [];
        private readonly List<Type> targetStack = [];
        private ExpandingFlags expandingFlags;
        internal bool overflow;
        internal int relationCount;
        internal Relater? next;

        // putRelater: reset to the zero state, keeping the allocated stacks.
        internal void Reset(Relater? nextFree)
        {
            relation = null!;
            errorNode = null;
            errorChain = null;
            relatedInfo = null;
            maybeKeys.Clear();
            maybeKeysSet.Clear();
            sourceStack.Clear();
            targetStack.Clear();
            expandingFlags = ExpandingFlags.None;
            overflow = false;
            relationCount = 0;
            next = nextFree;
        }

        internal Ternary IsRelatedToSimple(Type source, Type target) =>
            IsRelatedToEx(source, target, RecursionFlags.Both, false, null, IntersectionState.None);

        internal Ternary IsRelatedToWorker(Type source, Type target, bool reportErrors) =>
            IsRelatedToEx(source, target, RecursionFlags.Both, reportErrors, null, IntersectionState.None);

        internal Ternary IsRelatedTo(Type source, Type target, RecursionFlags recursionFlags, bool reportErrors) =>
            IsRelatedToEx(source, target, recursionFlags, reportErrors, null, IntersectionState.None);

        internal Ternary IsRelatedToEx(Type originalSource, Type originalTarget, RecursionFlags recursionFlags, bool reportErrors, Diagnostic? headMessage, IntersectionState intersectionState)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (originalSource == originalTarget)
                return Ternary.True;
            // Before normalization: if `source` is type an object type, and `target` is primitive,
            // skip all the checks we don't need and just return `isSimpleTypeRelatedTo` result
            if ((originalSource.Flags & TypeFlags.Object) != 0 && (originalTarget.Flags & TypeFlags.Primitive) != 0)
            {
                if (relation == c.comparableRelation && (originalTarget.Flags & TypeFlags.Never) == 0 && c.IsSimpleTypeRelatedTo(originalTarget, originalSource, relation, null) ||
                    c.IsSimpleTypeRelatedTo(originalSource, originalTarget, relation, reportErrors ? ReportError : null))
                    return Ternary.True;
                if (reportErrors)
                    ReportErrorResults(originalSource, originalTarget, originalSource, originalTarget, headMessage);
                return Ternary.False;
            }
            // Normalize the source and target types: Turn fresh literal types into regular literal types,
            // turn deferred type references into regular type references, simplify indexed access and
            // conditional types, and resolve substitution types to either the substitution (on the source
            // side) or the type variable (on the target side).
            var source = c.GetNormalizedType(originalSource, false);
            var target = c.GetNormalizedType(originalTarget, true);
            if (relation.Stored is { } stored)
                (source, target) = (stored(source), stored(target));
            if (source == target || c.KeepsNulls && c.TakesKept(source, target, relation))
                return Ternary.True;
            if (relation.Kind == RelationKind.Identity)
            {
                if (source.Flags != target.Flags)
                    return Ternary.False;
                if ((source.Flags & TypeFlags.Singleton) != 0)
                    return Ternary.True;
                return RecursiveTypeRelatedTo(source, target, false, IntersectionState.None, recursionFlags);
            }
            // We fastpath comparing a type parameter to exactly its constraint, as this is _super_ common,
            // and otherwise, for type parameters in large unions, causes us to need to compare the union to itself,
            // as we break down the _target_ union first, _then_ get the source constraint - so for every
            // member of the target, we attempt to find a match in the source. This avoids that in cases where
            // the target is exactly the constraint.
            if ((source.Flags & TypeFlags.TypeParameter) != 0 && c.GetConstraintOfType(source) == target)
                return Ternary.True;
            // See if we're relating a definitely non-nullable type to a union that includes null and/or undefined
            // plus a single non-nullable type. If so, remove null and/or undefined from the target type.
            if ((source.Flags & TypeFlags.DefinitelyNonNullable) != 0 && (target.Flags & TypeFlags.Union) != 0)
            {
                var types = target.Types();
                Type? candidate = null;
                if (types.Count == 2 && (types[0].Flags & TypeFlags.Nullable) != 0)
                    candidate = types[1];
                else if (types.Count == 3 && (types[0].Flags & TypeFlags.Nullable) != 0 && (types[1].Flags & TypeFlags.Nullable) != 0)
                    candidate = types[2];
                if (candidate is not null && (candidate.Flags & TypeFlags.Nullable) == 0)
                {
                    target = c.GetNormalizedType(candidate, true);
                    if (source == target)
                        return Ternary.True;
                }
            }
            if (relation == c.comparableRelation && (target.Flags & TypeFlags.Never) == 0 && c.IsSimpleTypeRelatedTo(target, source, relation, null) ||
                c.IsSimpleTypeRelatedTo(source, target, relation, reportErrors ? ReportError : null))
                return Ternary.True;
            if ((source.ObjectFlags & ObjectFlags.ArrayLiteral) != 0 &&
                relation.RelateArrayLiteral?.Invoke(this, source, target) is { } fresh && fresh != Ternary.False)
                return fresh;
            if ((source.Flags & TypeFlags.StructuredOrInstantiable) != 0 || (target.Flags & TypeFlags.StructuredOrInstantiable) != 0)
            {
                var isPerformingExcessPropertyChecks = (intersectionState & IntersectionState.Target) == 0 && IsObjectLiteralType(source) && (source.ObjectFlags & ObjectFlags.FreshLiteral) != 0;
                if (isPerformingExcessPropertyChecks)
                {
                    if (HasExcessProperties(source, target, reportErrors))
                    {
                        if (reportErrors)
                            ReportRelationError(headMessage, source, originalTarget.Alias is not null ? originalTarget : target);
                        return Ternary.False;
                    }
                }
                var isPerformingCommonPropertyChecks = (relation != c.comparableRelation || IsUnitType(source)) &&
                    (intersectionState & IntersectionState.Target) == 0 &&
                    (source.Flags & (TypeFlags.Primitive | TypeFlags.Object | TypeFlags.Intersection)) != 0 && source != c.globalObjectType &&
                    (target.Flags & (TypeFlags.Object | TypeFlags.Intersection)) != 0 && c.IsWeakType(target) &&
                    (c.GetPropertiesOfType(source).Count > 0 || c.TypeHasCallOrConstructSignatures(source));
                var isComparingJsxAttributes = (source.ObjectFlags & ObjectFlags.JsxAttributes) != 0;
                if (isPerformingCommonPropertyChecks && !c.HasCommonProperties(source, target, isComparingJsxAttributes))
                {
                    if (reportErrors)
                    {
                        var sourceString = c.TypeToString(originalSource.Alias is not null ? originalSource : source);
                        var targetString = c.TypeToString(originalTarget.Alias is not null ? originalTarget : target);
                        var calls = c.GetSignaturesOfType(source, SignatureKind.Call);
                        var constructs = c.GetSignaturesOfType(source, SignatureKind.Construct);
                        if (calls.Count > 0 && IsRelatedTo(c.GetReturnTypeOfSignature(calls[0]), target, RecursionFlags.Source, false) != Ternary.False ||
                            constructs.Count > 0 && IsRelatedTo(c.GetReturnTypeOfSignature(constructs[0]), target, RecursionFlags.Source, false) != Ternary.False)
                            ReportError(Diagnostic.Value_of_type_0_has_no_properties_in_common_with_type_1_Did_you_mean_to_call_it, sourceString, targetString);
                        else
                            ReportError(Diagnostic.Type_0_has_no_properties_in_common_with_type_1, sourceString, targetString);
                    }
                    return Ternary.False;
                }
                var skipCaching = (source.Flags & TypeFlags.Union) != 0 && source.Types().Count < 4 && (target.Flags & TypeFlags.Union) == 0 ||
                    (target.Flags & TypeFlags.Union) != 0 && target.Types().Count < 4 && (source.Flags & TypeFlags.StructuredOrInstantiable) == 0;
                var result = skipCaching
                    ? UnionOrIntersectionRelatedTo(source, target, reportErrors, intersectionState)
                    : RecursiveTypeRelatedTo(source, target, reportErrors, intersectionState, recursionFlags);
                if (result != Ternary.False)
                    return result;
            }
            if (reportErrors)
                ReportErrorResults(originalSource, originalTarget, source, target, headMessage);
            return Ternary.False;
        }

        private bool HasExcessProperties(Type source, Type target, bool reportErrors)
        {
            if (!IsExcessPropertyCheckTarget(target) || !c.noImplicitAny && (target.ObjectFlags & ObjectFlags.JSLiteral) != 0)
            {
                // Disable excess property checks on JS literals to simulate having an implicit "index signature" - but only outside of noImplicitAny
                return false;
            }
            var isComparingJsxAttributes = (source.ObjectFlags & ObjectFlags.JsxAttributes) != 0;
            if (relation.IsAssignmentOrComparison &&
                (c.IsTypeSubsetOf(c.globalObjectType, target) || !isComparingJsxAttributes && c.IsEmptyObjectType(target)))
                return false;
            var reducedTarget = target;
            IReadOnlyList<Type>? checkTypes = null;
            if ((target.Flags & TypeFlags.Union) != 0)
            {
                reducedTarget = c.FindMatchingDiscriminantType(source, target, IsRelatedToSimple) ?? c.FilterPrimitivesIfContainsNonPrimitive(target);
                checkTypes = reducedTarget.Distributed();
            }
            foreach (var prop in c.GetPropertiesOfType(source))
            {
                if (ShouldCheckAsExcessProperty(prop, source.Symbol) && !IsIgnoredJsxProperty(source, prop))
                {
                    if (!c.IsKnownProperty(reducedTarget, prop.Name, isComparingJsxAttributes))
                    {
                        if (reportErrors)
                        {
                            // Report error in terms of object types in the target as those are the only ones
                            // we check in isKnownProperty.
                            var errorTarget = c.FilterType(reducedTarget, IsExcessPropertyCheckTarget);
                            // We know *exactly* where things went wrong when comparing the types.
                            // Use this property as the error node as this will be more helpful in
                            // reasoning about what went wrong.
                            if (errorNode is null)
                                throw new InvalidOperationException("No errorNode in hasExcessProperties");
                            // The JSX attribute messages are not translated (JSX is not translated).
                            // use the property's value declaration if the property is assigned inside the literal itself
                            var objectLiteralDeclaration = source.Symbol?.Declarations?.FirstOrDefault();
                            var suggestion = "";
                            if (prop.ValueDeclaration is not null && IsObjectLiteralElement(prop.ValueDeclaration) &&
                                FindAncestor(prop.ValueDeclaration, d => d == objectLiteralDeclaration) is not null &&
                                GetSourceFileOfNode(objectLiteralDeclaration!) == GetSourceFileOfNode(errorNode))
                            {
                                var name = prop.ValueDeclaration.Name()!;
                                errorNode = name;
                                if (IsIdentifier(name))
                                    suggestion = c.GetSuggestionForNonexistentProperty(name.Text, errorTarget);
                            }
                            if (suggestion != "")
                                ReportError(Diagnostic.Object_literal_may_only_specify_known_properties_but_0_does_not_exist_in_type_1_Did_you_mean_to_write_2, c.SymbolToString(prop), c.TypeToString(errorTarget), suggestion);
                            else
                                ReportError(Diagnostic.Object_literal_may_only_specify_known_properties_and_0_does_not_exist_in_type_1, c.SymbolToString(prop), c.TypeToString(errorTarget));
                        }
                        return true;
                    }
                    if (checkTypes is not null && IsRelatedTo(c.GetTypeOfSymbol(prop), c.GetTypeOfPropertyInTypes(checkTypes, prop.Name), RecursionFlags.Both, reportErrors) == Ternary.False)
                    {
                        if (reportErrors)
                            ReportError(Diagnostic.Types_of_property_0_are_incompatible, c.SymbolToString(prop));
                        return true;
                    }
                }
            }
            return false;
        }

        private Ternary UnionOrIntersectionRelatedTo(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            // Note that these checks are specifically ordered to produce correct results. In particular,
            // we need to deconstruct unions before intersections (because unions are always at the top),
            // and we need to handle "each" relations before "some" relations for the same kind of type.
            if ((source.Flags & TypeFlags.Union) != 0)
            {
                if ((target.Flags & TypeFlags.Union) != 0)
                {
                    // Intersections of union types are normalized into unions of intersection types, and such normalized
                    // unions can get very large and expensive to relate. The following fast path checks if the source union
                    // originated in an intersection. If so, and if that intersection contains the target type, then we know
                    // the result to be true (for any two types A and B, A & B is related to both A and B).
                    var sourceOrigin = source.AsUnionType().Origin;
                    if (sourceOrigin is not null && (sourceOrigin.Flags & TypeFlags.Intersection) != 0 && target.Alias is not null && sourceOrigin.Types().Contains(target))
                        return Ternary.True;
                    // Similarly, in unions of unions the we preserve the original list of unions. This original list is often
                    // much shorter than the normalized result, so we scan it in the following fast path.
                    var targetOrigin = target.AsUnionType().Origin;
                    if (targetOrigin is not null && (targetOrigin.Flags & TypeFlags.Union) != 0 && source.Alias is not null && targetOrigin.Types().Contains(source))
                        return Ternary.True;
                }
                if (relation == c.comparableRelation)
                    return SomeTypeRelatedToType(source, target, reportErrors && (source.Flags & TypeFlags.Primitive) == 0, intersectionState);
                return EachTypeRelatedToType(source, target, reportErrors && (source.Flags & TypeFlags.Primitive) == 0, intersectionState);
            }
            if ((target.Flags & TypeFlags.Union) != 0)
                return TypeRelatedToSomeType(relation.KeepsFreshness?.Invoke(target) == true
                    ? source : c.GetRegularTypeOfObjectLiteral(source), target, reportErrors && (source.Flags & TypeFlags.Primitive) == 0 && (target.Flags & TypeFlags.Primitive) == 0, intersectionState);
            if ((target.Flags & TypeFlags.Intersection) != 0)
                return TypeRelatedToEachType(source, target, reportErrors, IntersectionState.Target);
            // Source is an intersection. For the comparable relation, if the target is a primitive type we hoist the
            // constraints of all non-primitive types in the source into a new intersection. We do this because the
            // intersection may further constrain the constraints of the non-primitive types. For example, given a type
            // parameter 'T extends 1 | 2', the intersection 'T & 1' should be reduced to '1' such that it doesn't
            // appear to be comparable to '2'.
            if (relation == c.comparableRelation && (target.Flags & TypeFlags.Primitive) != 0)
            {
                var constraints = SameMap(source.Types(), t => (t.Flags & TypeFlags.Instantiable) != 0 ? c.GetBaseConstraintOfType(t) ?? c.UnknownType : t);
                if (constraints != source.Types())
                {
                    source = c.GetIntersectionType(constraints);
                    if ((source.Flags & TypeFlags.Never) != 0)
                        return Ternary.False;
                    if ((source.Flags & TypeFlags.Intersection) == 0)
                    {
                        var result = IsRelatedTo(source, target, RecursionFlags.Source, false);
                        if (result != Ternary.False)
                            return result;
                        return IsRelatedTo(target, source, RecursionFlags.Source, false);
                    }
                }
            }
            // Check to see if any constituents of the intersection are immediately related to the target.
            // Don't report errors though. Elaborating on whether a source constituent is related to the target is
            // not actually useful and leads to some confusing error messages. Instead, we rely on the caller
            // checking whether the full intersection viewed as an object is related to the target.
            return SomeTypeRelatedToType(source, target, false, IntersectionState.Source);
        }

        private Ternary SomeTypeRelatedToType(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            var sourceTypes = source.Types();
            if ((source.Flags & TypeFlags.Union) != 0 && ContainsType(sourceTypes, target))
                return Ternary.True;
            for (var i = 0; i < sourceTypes.Count; i++)
            {
                var related = IsRelatedToEx(sourceTypes[i], target, RecursionFlags.Source, reportErrors && i == sourceTypes.Count - 1, null, intersectionState);
                if (related != Ternary.False)
                    return related;
            }
            return Ternary.False;
        }

        private Ternary EachTypeRelatedToType(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            var result = Ternary.True;
            var sourceTypes = source.Types();
            // We strip `undefined` from the target if the `source` trivially doesn't contain it for our correspondence-checking fastpath
            // since `undefined` is frequently added by optionality and would otherwise spoil a potentially useful correspondence
            var strippedTarget = GetUndefinedStrippedTargetIfNeeded(source, target);
            var strippedTypes = (strippedTarget.Flags & TypeFlags.Union) != 0 ? strippedTarget.Types() : null;
            for (var i = 0; i < sourceTypes.Count; i++)
            {
                var sourceType = sourceTypes[i];
                if (strippedTypes is not null && sourceTypes.Count >= strippedTypes.Count && sourceTypes.Count % strippedTypes.Count == 0)
                {
                    // many unions are mappings of one another; in such cases, simply comparing members at the same index can shortcut the comparison
                    // such unions will have identical lengths, and their corresponding elements will match up. Another common scenario is where a large
                    // union has a union of objects intersected with it. In such cases, if the input was, eg `("a" | "b" | "c") & (string | boolean | {} | {whatever})`,
                    // the result will have the structure `"a" | "b" | "c" | "a" & {} | "b" & {} | "c" & {} | "a" & {whatever} | "b" & {whatever} | "c" & {whatever}`
                    // - the resulting union has a length which is a multiple of the original union, and the elements correspond modulo the length of the original union
                    var related = IsRelatedToEx(sourceType, strippedTypes[i % strippedTypes.Count], RecursionFlags.Both, false, null, intersectionState);
                    if (related != Ternary.False)
                    {
                        result &= related;
                        continue;
                    }
                }
                var related2 = IsRelatedToEx(sourceType, target, RecursionFlags.Source, reportErrors, null, intersectionState);
                if (related2 == Ternary.False)
                    return Ternary.False;
                result &= related2;
            }
            return result;
        }

        private Type GetUndefinedStrippedTargetIfNeeded(Type source, Type target)
        {
            if ((source.Flags & TypeFlags.Union) != 0 && (target.Flags & TypeFlags.Union) != 0 && (source.Types()[0].Flags & TypeFlags.Undefined) == 0 &&
                (target.Types()[0].Flags & TypeFlags.Undefined) != 0)
                return c.ExtractTypesOfKind(target, ~TypeFlags.Undefined);
            return target;
        }

        private Ternary TypeRelatedToSomeType(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            var targetTypes = target.Types();
            if ((target.Flags & TypeFlags.Union) != 0)
            {
                if (ContainsType(targetTypes, source))
                    return Ternary.True;
                if (relation != c.comparableRelation && (target.ObjectFlags & ObjectFlags.PrimitiveUnion) != 0 && (source.Flags & TypeFlags.EnumLiteral) == 0 &&
                    ((source.Flags & (TypeFlags.StringLiteral | TypeFlags.BooleanLiteral | TypeFlags.BigIntLiteral)) != 0 ||
                     (relation == c.subtypeRelation || relation.Kind == RelationKind.StrictSubtype) && (source.Flags & TypeFlags.NumberLiteral) != 0))
                {
                    // When relating a literal type to a union of primitive types, we know the relation is false unless
                    // the union contains the base primitive type or the literal type in one of its fresh/regular forms.
                    // We exclude numeric literals for non-subtype relations because numeric literals are assignable to
                    // numeric enum literals with the same value. Similarly, we exclude enum literal types because
                    // identically named enum types are related (see isEnumTypeRelatedTo). We exclude the comparable
                    // relation in entirety because it needs to be checked in both directions.
                    var alternateForm = source == source.AsLiteralType().RegularType ? source.AsLiteralType().FreshType : source.AsLiteralType().RegularType;
                    Type? primitive = null;
                    if ((source.Flags & TypeFlags.StringLiteral) != 0)
                        primitive = c.StringType;
                    else if ((source.Flags & TypeFlags.NumberLiteral) != 0)
                        primitive = c.NumberType;
                    else if ((source.Flags & TypeFlags.BigIntLiteral) != 0)
                        primitive = c.BigintType;
                    if (primitive is not null && ContainsType(targetTypes, primitive) || alternateForm is not null && ContainsType(targetTypes, alternateForm))
                        return Ternary.True;
                    return Ternary.False;
                }
                var match = c.GetMatchingUnionConstituentForType(target, source);
                if (match is not null)
                {
                    var related = IsRelatedToEx(source, match, RecursionFlags.Target, false, null, intersectionState);
                    if (related != Ternary.False)
                        return related;
                }
            }
            foreach (var t in targetTypes)
            {
                var related = IsRelatedToEx(source, t, RecursionFlags.Target, false, null, intersectionState);
                if (related != Ternary.False)
                    return related;
            }
            if (reportErrors)
            {
                // Elaborate only if we can find a best matching type in the target union
                var bestMatchingType = c.GetBestMatchingType(source, target, IsRelatedToSimple);
                if (bestMatchingType is not null)
                    IsRelatedToEx(source, bestMatchingType, RecursionFlags.Target, true, null, intersectionState);
            }
            return Ternary.False;
        }

        private Ternary TypeRelatedToEachType(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            var result = Ternary.True;
            foreach (var targetType in target.Types())
            {
                var related = IsRelatedToEx(source, targetType, RecursionFlags.Target, reportErrors, null, intersectionState);
                if (related == Ternary.False)
                    return Ternary.False;
                result &= related;
            }
            return result;
        }

        private Ternary EachTypeRelatedToSomeType(Type source, Type target)
        {
            var result = Ternary.True;
            foreach (var sourceType in source.Types())
            {
                var related = TypeRelatedToSomeType(sourceType, target, false, IntersectionState.None);
                if (related == Ternary.False)
                    return Ternary.False;
                result &= related;
            }
            return result;
        }

        // Determine if possibly recursive types are related. First, check if the result is already available in the global cache.
        // Second, check if we have already started a comparison of the given two types in which case we assume the result to be true.
        // Third, check if both types are part of deeply nested chains of generic type instantiations and if so assume the types are
        // equal and infinitely expanding. Fourth, if we have reached a depth of 100 nested comparisons, assume we have runaway recursion
        // and issue an error. Otherwise, actually compare the structure of the two types.
        private Ternary RecursiveTypeRelatedTo(Type source, Type target, bool reportErrors, IntersectionState intersectionState, RecursionFlags recursionFlags)
        {
            if (overflow)
            {
                // Note that stack depth overflows can cause _any_ relation involving structured types to become false, so it is
                // important to have well-defined behavior even in cases that shouldn't normally occur.
                return Ternary.False;
            }
            c.ThrowIfCancellationRequested();
            var (id, constrained) = GetRelationKey(source, target, intersectionState, relation.Kind == RelationKind.Identity, false);
            var entry = relation.Get(id);
            if (entry != RelationComparisonResult.None)
            {
                if (reportErrors && (entry & RelationComparisonResult.Failed) != 0 && (entry & RelationComparisonResult.Overflow) == 0)
                {
                    // We are elaborating errors and the cached result is a failure not due to a comparison overflow,
                    // so we will do the comparison again to generate an error message.
                }
                else
                {
                    c.reliabilityFlags |= entry & (RelationComparisonResult.ReportsUnmeasurable | RelationComparisonResult.ReportsUnreliable);
                    if (reportErrors && (entry & RelationComparisonResult.Overflow) != 0)
                        ReportError(Diagnostic.Excessive_complexity_comparing_types_0_and_1, c.TypeToString(source), c.TypeToString(target));
                    return (entry & RelationComparisonResult.Succeeded) != 0 ? Ternary.True : Ternary.False;
                }
            }
            if (relationCount <= 0)
            {
                overflow = true;
                return Ternary.False;
            }
            // If source and target are already being compared, consider them related with assumptions
            if (maybeKeysSet.Contains(id))
                return Ternary.Maybe;
            // A constrained key indicates that we have type references that reference constrained
            // type parameters. For such keys we also check against the key we would have gotten if all type parameters
            // were unconstrained.
            if (constrained)
            {
                var (broadestEquivalentId, _) = GetRelationKey(source, target, intersectionState, relation.Kind == RelationKind.Identity, true);
                if (maybeKeysSet.Contains(broadestEquivalentId))
                    return Ternary.Maybe;
            }
            if (sourceStack.Count == 100 || targetStack.Count == 100)
            {
                // We stop relating if we reach 100 levels of nesting. This is a backstop to catch infinite recursion
                // that wasn't caught by isDeeplyNestedType. It will also stop relating types that truly are over 100
                // levels deep, but those are exceedingly rare.
                return Ternary.Maybe;
            }
            var maybeStart = maybeKeys.Count;
            maybeKeys.Add(id);
            maybeKeysSet.Add(id);
            var saveExpandingFlags = expandingFlags;
            if ((recursionFlags & RecursionFlags.Source) != 0)
            {
                sourceStack.Add(source);
                if ((expandingFlags & ExpandingFlags.Source) == 0 && IsDeeplyNestedType(source, sourceStack, 3))
                    expandingFlags |= ExpandingFlags.Source;
            }
            if ((recursionFlags & RecursionFlags.Target) != 0)
            {
                targetStack.Add(target);
                if ((expandingFlags & ExpandingFlags.Target) == 0 && IsDeeplyNestedType(target, targetStack, 3))
                    expandingFlags |= ExpandingFlags.Target;
            }
            var saveReliabilityFlags = c.reliabilityFlags;
            c.reliabilityFlags = 0;
            Ternary result;
            if (expandingFlags == ExpandingFlags.Both)
                result = Ternary.Maybe;
            else
                result = StructuredTypeRelatedTo(source, target, reportErrors, intersectionState);
            var propagatingVarianceFlags = c.reliabilityFlags;
            c.reliabilityFlags |= saveReliabilityFlags;
            if ((recursionFlags & RecursionFlags.Source) != 0)
                sourceStack.RemoveAt(sourceStack.Count - 1);
            if ((recursionFlags & RecursionFlags.Target) != 0)
                targetStack.RemoveAt(targetStack.Count - 1);
            expandingFlags = saveExpandingFlags;
            if (result != Ternary.False)
            {
                if (result == Ternary.True || sourceStack.Count == 0 && targetStack.Count == 0)
                {
                    if (result is Ternary.True or Ternary.Maybe)
                    {
                        // If result is definitely true, record all maybe keys as having succeeded. Also, record Ternary.Maybe
                        // results as having succeeded once we reach depth 0, but never record Ternary.Unknown results.
                        ResetMaybeStack(maybeStart, propagatingVarianceFlags, true);
                    }
                    else
                    {
                        ResetMaybeStack(maybeStart, propagatingVarianceFlags, false);
                    }
                }
                // Note: it's intentional that we don't reset in the else case;
                // we leave them on the stack such that when we hit depth zero
                // above, we can report all of them as successful.
            }
            else
            {
                // A false result goes straight into global cache (when something is false under
                // assumptions it will also be false without assumptions)
                relation.Set(id, RelationComparisonResult.Failed | propagatingVarianceFlags);
                relationCount--;
                ResetMaybeStack(maybeStart, propagatingVarianceFlags, false);
            }
            return result;
        }

        private void ResetMaybeStack(int maybeStart, RelationComparisonResult propagatingVarianceFlags, bool markAllAsSucceeded)
        {
            for (var i = maybeStart; i < maybeKeys.Count; i++)
            {
                maybeKeysSet.Remove(maybeKeys[i]);
                if (markAllAsSucceeded)
                {
                    relation.Set(maybeKeys[i], RelationComparisonResult.Succeeded | propagatingVarianceFlags);
                    relationCount--;
                }
            }
            maybeKeys.RemoveRange(maybeStart, maybeKeys.Count - maybeStart);
        }

        private ErrorState GetErrorState() => new(errorChain, relatedInfo);

        private void RestoreErrorState(ErrorState e)
        {
            errorChain = e.ErrorChain;
            relatedInfo = e.RelatedInfo;
        }

        private Ternary StructuredTypeRelatedTo(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            var saveErrorState = GetErrorState();
            var result = StructuredTypeRelatedToWorker(source, target, reportErrors, intersectionState);
            if (relation.Kind != RelationKind.Identity)
            {
                // The combined constraint of an intersection type is the intersection of the constraints of
                // the constituents. When an intersection type contains instantiable types with union type
                // constraints, there are situations where we need to examine the combined constraint. One is
                // when the target is a union type. Another is when the intersection contains types belonging
                // to one of the disjoint domains. For example, given type variables T and U, each with the
                // constraint 'string | number', the combined constraint of 'T & U' is 'string | number' and
                // we need to check this constraint against a union on the target side. Also, given a type
                // variable V constrained to 'string | number', 'V & number' has a combined constraint of
                // 'string & number | number & number' which reduces to just 'number'.
                // This also handles type parameters, as a type parameter with a union constraint compared against a union
                // needs to have its constraint hoisted into an intersection with said type parameter, this way
                // the type param can be compared with itself in the target (with the influence of its constraint to match other parts)
                // For example, if `T extends 1 | 2` and `U extends 2 | 3` and we compare `T & U` to `T & U & (1 | 2 | 3)`
                if (result == Ternary.False && ((source.Flags & TypeFlags.Intersection) != 0 || (source.Flags & TypeFlags.TypeParameter) != 0 && (target.Flags & TypeFlags.Union) != 0))
                {
                    IReadOnlyList<Type> sourceTypes = (source.Flags & TypeFlags.Intersection) != 0 ? source.Types() : [source];
                    var constraint = c.GetEffectiveConstraintOfIntersection(sourceTypes, (target.Flags & TypeFlags.Union) != 0);
                    if (constraint is not null && EveryType(constraint, u => u != source))
                    {
                        // TODO: Stack errors so we get a pyramid for the "normal" comparison above, _and_ a second for this
                        result = IsRelatedToEx(constraint, target, RecursionFlags.Source, false, null, intersectionState);
                    }
                }
                // When the target is an intersection we need an extra property check in order to detect nested excess
                // properties and nested weak types. The following are motivating examples that all should be errors, but
                // aren't without this extra property check:
                //
                //   let obj: { a: { x: string } } & { c: number } = { a: { x: 'hello', y: 2 }, c: 5 };  // Nested excess property
                //
                //   declare let wrong: { a: { y: string } };
                //   let weak: { a?: { x?: number } } & { c?: string } = wrong;  // Nested weak object type
                //
                if (result != Ternary.False && (intersectionState & IntersectionState.Target) == 0 && (target.Flags & TypeFlags.Intersection) != 0 && !c.IsGenericObjectType(target) &&
                    (source.Flags & (TypeFlags.Object | TypeFlags.Intersection)) != 0)
                {
                    result &= PropertiesRelatedTo(source, target, reportErrors, null, false, IntersectionState.None);
                    if (result != Ternary.False && IsObjectLiteralType(source) && (source.ObjectFlags & ObjectFlags.FreshLiteral) != 0)
                        result &= IndexSignaturesRelatedTo(source, target, false, reportErrors, IntersectionState.None);
                }
                // When the source is an intersection we need an extra check of any optional properties in the target to
                // detect possible mismatched property types. For example:
                //
                //   function foo<T extends object>(x: { a?: string }, y: T & { a: boolean }) {
                //     x = y;  // Mismatched property in source intersection
                //   }
                //
                else if (result != Ternary.False && c.IsNonGenericObjectType(target) && !c.IsArrayOrTupleType(target) && IsSourceIntersectionNeedingExtraCheck(source, target))
                {
                    result &= PropertiesRelatedTo(source, target, reportErrors, null, true, intersectionState);
                }
            }
            if (result != Ternary.False)
                RestoreErrorState(saveErrorState);
            return result;
        }

        private bool IsSourceIntersectionNeedingExtraCheck(Type source, Type target) =>
            (source.Flags & TypeFlags.Intersection) != 0 && (c.GetApparentType(source).Flags & TypeFlags.StructuredType) != 0 &&
            !source.Types().Any(t => t == target || (t.ObjectFlags & ObjectFlags.NonInferrableType) != 0);

        // relateVariances relates type arguments according to the given variances. The boolean result
        // reports whether the returned Ternary is final; otherwise a structural comparison should follow.
        private (Ternary, bool) RelateVariances(IReadOnlyList<Type> sourceTypeArguments, IReadOnlyList<Type> targetTypeArguments, IReadOnlyList<VarianceFlags> variances,
            bool reportErrors, IntersectionState intersectionState, ErrorState saveErrorState, ref bool varianceCheckFailed, ref ErrorChain? originalErrorChain)
        {
            var result = TypeArgumentsRelatedTo(sourceTypeArguments, targetTypeArguments, variances, reportErrors, intersectionState);
            if (result != Ternary.False)
                return (result, true);
            if (variances.Any(static v => (v & VarianceFlags.AllowsStructuralFallback) != 0))
            {
                // If some type parameter was `Unmeasurable` or `Unreliable`, and we couldn't pass by assuming it was identical, then we
                // have to allow a structural fallback check
                // We elide the variance-based error elaborations, since those might not be too helpful, since we'll potentially
                // be assuming identity of the type parameter.
                originalErrorChain = null;
                RestoreErrorState(saveErrorState);
                return (Ternary.False, false);
            }
            var allowStructuralFallback = HasCovariantVoidArgument(targetTypeArguments, variances);
            varianceCheckFailed = !allowStructuralFallback;
            // The type arguments did not relate appropriately, but it may be because we have no variance
            // information (in which case typeArgumentsRelatedTo defaulted to covariance for all type
            // arguments). It might also be the case that the target type has a 'void' type argument for
            // a covariant type parameter that is only used in return positions within the generic type
            // (in which case any type argument is permitted on the source side). In those cases we proceed
            // with a structural comparison. Otherwise, we know for certain the instantiations aren't
            // related and we can return here.
            if (variances.Count != 0 && !allowStructuralFallback)
            {
                // In some cases generic types that are covariant in regular type checking mode become
                // invariant in --strictFunctionTypes mode because one or more type parameters are used in
                // both co- and contravariant positions. In order to make it easier to diagnose *why* such
                // types are invariant, if any of the type parameters are invariant we reset the reported
                // errors and instead force a structural comparison (which will include elaborations that
                // reveal the reason).
                // We can switch on `reportErrors` here, since varianceCheckFailed guarantees we return `False`,
                // we can return `False` early here to skip calculating the structural error message we don't need.
                if (varianceCheckFailed && !(reportErrors && variances.Any(static v => (v & VarianceFlags.VarianceMask) == VarianceFlags.Invariant)))
                    return (Ternary.False, true);
                // We remember the original error information so we can restore it in case the structural
                // comparison unexpectedly succeeds. This can happen when the structural comparison result
                // is a Ternary.Maybe for example caused by the recursion depth limiter.
                originalErrorChain = errorChain;
                RestoreErrorState(saveErrorState);
            }
            return (Ternary.False, false);
        }

        private Ternary StructuredTypeRelatedToWorker(Type source, Type target, bool reportErrors, IntersectionState intersectionState)
        {
            var result = Ternary.False;
            var varianceCheckFailed = false;
            ErrorChain? originalErrorChain = null;
            var saveErrorState = GetErrorState();
            if (relation.Kind == RelationKind.Identity)
            {
                // We've already checked that source.flags and target.flags are identical
                if ((source.Flags & TypeFlags.UnionOrIntersection) != 0)
                {
                    var r = EachTypeRelatedToSomeType(source, target);
                    if (r != Ternary.False)
                        r &= EachTypeRelatedToSomeType(target, source);
                    return r;
                }
                if ((source.Flags & TypeFlags.Index) != 0)
                    return IsRelatedTo(source.Target()!, target.Target()!, RecursionFlags.Both, false);
                if ((source.Flags & TypeFlags.IndexedAccess) != 0)
                {
                    result = IsRelatedTo(source.AsIndexedAccessType().ObjectType, target.AsIndexedAccessType().ObjectType, RecursionFlags.Both, false);
                    if (result != Ternary.False)
                    {
                        result &= IsRelatedTo(source.AsIndexedAccessType().IndexType, target.AsIndexedAccessType().IndexType, RecursionFlags.Both, false);
                        if (result != Ternary.False)
                            return result;
                    }
                }
                else if ((source.Flags & TypeFlags.Conditional) != 0)
                {
                    if (source.AsConditionalType().Root.IsDistributive == target.AsConditionalType().Root.IsDistributive)
                    {
                        var s = c.GetNonDistributedConditionalType(source);
                        var t = c.GetNonDistributedConditionalType(target);
                        result = IsRelatedTo(s.AsConditionalType().CheckType, t.AsConditionalType().CheckType, RecursionFlags.Both, false);
                        if (result != Ternary.False)
                        {
                            result &= IsRelatedTo(s.AsConditionalType().ExtendsType, t.AsConditionalType().ExtendsType, RecursionFlags.Both, false);
                            if (result != Ternary.False)
                            {
                                result &= IsRelatedTo(c.GetTrueTypeFromConditionalType(s), c.GetTrueTypeFromConditionalType(t), RecursionFlags.Both, false);
                                if (result != Ternary.False)
                                {
                                    result &= IsRelatedTo(c.GetFalseTypeFromConditionalType(s), c.GetFalseTypeFromConditionalType(t), RecursionFlags.Both, false);
                                    if (result != Ternary.False)
                                        return result;
                                }
                            }
                        }
                    }
                }
                else if ((source.Flags & TypeFlags.Substitution) != 0)
                {
                    result = IsRelatedTo(source.AsSubstitutionType().BaseType, target.AsSubstitutionType().BaseType, RecursionFlags.Both, false);
                    if (result != Ternary.False)
                    {
                        result &= IsRelatedTo(source.AsSubstitutionType().SubstConstraint, target.AsSubstitutionType().SubstConstraint, RecursionFlags.Both, false);
                        if (result != Ternary.False)
                            return result;
                    }
                }
                else if ((source.Flags & TypeFlags.TemplateLiteral) != 0)
                {
                    if (source.AsTemplateLiteralType().Texts.SequenceEqual(target.AsTemplateLiteralType().Texts, StringComparer.Ordinal))
                    {
                        result = Ternary.True;
                        var sourceTypes = source.AsTemplateLiteralType().TypeList;
                        for (var i = 0; i < sourceTypes.Count; i++)
                        {
                            result &= IsRelatedTo(sourceTypes[i], target.AsTemplateLiteralType().TypeList[i], RecursionFlags.Both, false);
                            if (result == Ternary.False)
                                return result;
                        }
                        return result;
                    }
                }
                else if ((source.Flags & TypeFlags.StringMapping) != 0)
                {
                    if (source.Symbol == target.Symbol)
                        return IsRelatedTo(source.AsStringMappingType().TargetType, target.AsStringMappingType().TargetType, RecursionFlags.Both, false);
                }
                if ((source.Flags & TypeFlags.Object) == 0)
                    return Ternary.False;
            }
            else if ((source.Flags & TypeFlags.UnionOrIntersection) != 0 || (target.Flags & TypeFlags.UnionOrIntersection) != 0)
            {
                result = UnionOrIntersectionRelatedTo(source, target, reportErrors, intersectionState);
                if (result != Ternary.False)
                    return result;
                // The ordered decomposition above doesn't handle all cases. Specifically, we also need to handle:
                // Source is instantiable (e.g. source has union or intersection constraint).
                // Source is an object, target is a union (e.g. { a, b: boolean } <=> { a, b: true } | { a, b: false }).
                // Source is an intersection, target is an object (e.g. { a } & { b } <=> { a, b }).
                // Source is an intersection, target is a union (e.g. { a } & { b: boolean } <=> { a, b: true } | { a, b: false }).
                // Source is an intersection, target instantiable (e.g. string & { tag } <=> T["a"] constrained to string & { tag }).
                if (!((source.Flags & TypeFlags.Instantiable) != 0 ||
                    (source.Flags & TypeFlags.Object) != 0 && (target.Flags & TypeFlags.Union) != 0 ||
                    (source.Flags & TypeFlags.Intersection) != 0 && (target.Flags & (TypeFlags.Object | TypeFlags.Union | TypeFlags.Instantiable)) != 0))
                    return Ternary.False;
            }
            // We limit alias variance probing to only object and conditional types since their alias behavior
            // is more predictable than other, interned types, which may or may not have an alias depending on
            // the order in which things were checked.
            if ((source.Flags & (TypeFlags.Object | TypeFlags.Conditional)) != 0 && source.Alias is { TypeArguments.Count: > 0 } &&
                target.Alias is not null && source.Alias.Symbol == target.Alias.Symbol && !(c.IsMarkerType(source) || c.IsMarkerType(target)))
            {
                var variances = relation.AliasVariances?.Invoke(source.Alias.Symbol, relation) ?? c.GetAliasVariances(source.Alias.Symbol);
                if (variances.Count == 0)
                    return Ternary.Unknown;
                var (sourceTypes, targetTypes) = c.GetAliasArgumentPair(source.Alias, target.Alias);
                var (varianceResult, ok) = RelateVariances(sourceTypes, targetTypes, variances, reportErrors, intersectionState, saveErrorState, ref varianceCheckFailed, ref originalErrorChain);
                if (ok)
                    return varianceResult;
            }
            // For a generic type T and a type U that is assignable to T, [...U] is assignable to T, U is assignable to readonly [...T],
            // and U is assignable to [...T] when U is constrained to a mutable array or tuple type.
            if (IsSingleElementGenericTupleType(source) && !source.TargetTupleType().Readonly)
            {
                result = IsRelatedTo(c.GetTypeArguments(source)[0], target, RecursionFlags.Source, false);
                if (result != Ternary.False)
                    return result;
            }
            if (IsSingleElementGenericTupleType(target) && (target.TargetTupleType().Readonly || c.IsMutableArrayOrTuple(c.GetBaseConstraintOrType(source))))
            {
                result = IsRelatedTo(source, c.GetTypeArguments(target)[0], RecursionFlags.Target, false);
                if (result != Ternary.False)
                    return result;
            }
            if ((target.Flags & TypeFlags.TypeParameter) != 0)
            {
                // A source type { [P in Q]: X } is related to a target type T if keyof T is related to Q and X is related to T[Q].
                if ((source.ObjectFlags & ObjectFlags.Mapped) != 0 && source.AsMappedType().Declaration.NameTypeSlot is null &&
                    IsRelatedTo(c.GetIndexType(target), c.GetConstraintTypeFromMappedType(source), RecursionFlags.Both, false) != Ternary.False)
                {
                    if ((GetMappedTypeModifiers(source) & MappedTypeModifiers.IncludeOptional) == 0)
                    {
                        var templateType = c.GetTemplateTypeFromMappedType(source);
                        var indexedAccessType = c.GetIndexedAccessType(target, c.GetTypeParameterFromMappedType(source));
                        result = IsRelatedTo(templateType, indexedAccessType, RecursionFlags.Both, reportErrors);
                        if (result != Ternary.False)
                            return result;
                    }
                }
                if (relation == c.comparableRelation && (source.Flags & TypeFlags.TypeParameter) != 0)
                {
                    // This is a carve-out in comparability to essentially forbid comparing a type parameter with another type parameter
                    // unless one extends the other. (Remember: comparability is mostly bidirectional!)
                    var constraint = c.GetConstraintOfTypeParameter(source);
                    if (constraint is not null && SomeType(constraint, static u => (u.Flags & TypeFlags.TypeParameter) != 0))
                        return IsRelatedTo(constraint, target, RecursionFlags.Source, false);
                    return Ternary.False;
                }
            }
            else if ((target.Flags & TypeFlags.IndexedAccess) != 0)
            {
                if ((source.Flags & TypeFlags.IndexedAccess) != 0)
                {
                    // Relate components directly before falling back to constraint relationships
                    // A type S[K] is related to a type T[J] if S is related to T and K is related to J.
                    result = IsRelatedTo(source.AsIndexedAccessType().ObjectType, target.AsIndexedAccessType().ObjectType, RecursionFlags.Both, reportErrors);
                    if (result != Ternary.False)
                        result &= IsRelatedTo(source.AsIndexedAccessType().IndexType, target.AsIndexedAccessType().IndexType, RecursionFlags.Both, reportErrors);
                    if (result != Ternary.False)
                        return result;
                    if (reportErrors)
                        originalErrorChain = errorChain;
                }
                // A type S is related to a type T[K] if S is related to C, where C is the base
                // constraint of T[K] for writing.
                if (relation.IsAssignmentOrComparison)
                {
                    var objectType = target.AsIndexedAccessType().ObjectType;
                    var indexType = target.AsIndexedAccessType().IndexType;
                    var baseObjectType = c.GetBaseConstraintOrType(objectType);
                    var baseIndexType = c.GetBaseConstraintOrType(indexType);
                    if (!c.IsGenericObjectType(baseObjectType) && !c.IsGenericIndexType(baseIndexType))
                    {
                        var accessFlags = AccessFlags.Writing | (baseObjectType != objectType ? AccessFlags.NoIndexSignatures : 0);
                        var constraint = c.GetIndexedAccessTypeOrUndefined(baseObjectType, baseIndexType, accessFlags, null, null);
                        if (constraint is not null)
                        {
                            if (reportErrors && originalErrorChain is not null)
                            {
                                // create a new chain for the constraint error
                                RestoreErrorState(saveErrorState);
                            }
                            result = IsRelatedToEx(source, constraint, RecursionFlags.Target, reportErrors, null, intersectionState);
                            if (result != Ternary.False)
                                return result;
                            // prefer the shorter chain of the constraint comparison chain, and the direct comparison chain
                            if (reportErrors && originalErrorChain is not null && errorChain is not null)
                            {
                                if (ChainDepth(originalErrorChain) <= ChainDepth(errorChain))
                                    errorChain = originalErrorChain;
                            }
                        }
                    }
                }
                if (reportErrors)
                    originalErrorChain = null;
            }
            else if ((target.Flags & TypeFlags.Index) != 0)
            {
                var targetType = target.AsIndexType().TargetType;
                // A keyof S is related to a keyof T if T is related to S.
                if ((source.Flags & TypeFlags.Index) != 0)
                {
                    result = IsRelatedTo(targetType, source.AsIndexType().TargetType, RecursionFlags.Both, false);
                    if (result != Ternary.False)
                        return result;
                }
                if (IsTupleType(targetType))
                {
                    // An index type can have a tuple type target when the tuple type contains variadic elements.
                    // Check if the source is related to the known keys of the tuple type.
                    result = IsRelatedTo(source, c.GetKnownKeysOfTupleType(targetType), RecursionFlags.Target, reportErrors);
                    if (result != Ternary.False)
                        return result;
                }
                else
                {
                    // A type S is assignable to keyof T if S is assignable to keyof C, where C is the
                    // simplified form of T or, if T doesn't simplify, the constraint of T.
                    var constraint = c.GetSimplifiedTypeOrConstraint(targetType);
                    if (constraint is not null)
                    {
                        // We require Ternary.True here such that circular constraints don't cause
                        // false positives. For example, given 'T extends { [K in keyof T]: string }',
                        // 'keyof T' has itself as its constraint and produces a Ternary.Maybe when
                        // related to other types.
                        if (IsRelatedTo(source, c.GetIndexTypeEx(constraint, target.AsIndexType().IndexFlags | IndexFlags.NoReducibleCheck), RecursionFlags.Target, reportErrors) == Ternary.True)
                            return Ternary.True;
                    }
                    else if (c.IsGenericMappedType(targetType))
                    {
                        // generic mapped types that don't simplify or have a constraint still have a very simple set of keys we can compare against
                        // - their nameType or constraintType.
                        // In many ways, this comparison is a deferred version of what `getIndexTypeForMappedType` does to actually resolve the keys for _non_-generic types
                        var nameType = c.GetNameTypeFromMappedType(targetType);
                        var constraintType = c.GetConstraintTypeFromMappedType(targetType);
                        Type targetKeys;
                        if (nameType is not null && IsMappedTypeWithKeyofConstraintDeclaration(targetType))
                        {
                            // we need to get the apparent mappings and union them with the generic mappings, since some properties may be
                            // missing from the `constraintType` which will otherwise be mapped in the object
                            var mappedKeys = c.GetApparentMappedTypeKeys(nameType, targetType);
                            // We still need to include the non-apparent (and thus still generic) keys in the target side of the comparison (in case they're in the source side)
                            targetKeys = c.GetUnionType([mappedKeys, nameType]);
                        }
                        else
                        {
                            targetKeys = nameType ?? constraintType;
                        }
                        if (IsRelatedTo(source, targetKeys, RecursionFlags.Target, reportErrors) == Ternary.True)
                            return Ternary.True;
                    }
                }
            }
            else if ((target.Flags & TypeFlags.Conditional) != 0)
            {
                // If we reach 10 levels of nesting for the same conditional type, assume it is an infinitely expanding recursive
                // conditional type and bail out with a Ternary.Maybe result.
                if (IsDeeplyNestedType(target, targetStack, 10))
                    return Ternary.Maybe;
                var ct = target.AsConditionalType();
                // We check for a relationship to a conditional type target only when the conditional type has no
                // 'infer' positions, is not distributive or is distributive but doesn't reference the check type
                // parameter in either of the result types, and the source isn't an instantiation of the same
                // conditional type (as happens when computing variance).
                if (ct.Root.InferTypeParameters is not { Count: > 0 } && !c.IsDistributionDependent(ct.Root) &&
                    !((source.Flags & TypeFlags.Conditional) != 0 && source.AsConditionalType().Root == ct.Root))
                {
                    // Check if the conditional is always true or always false but still deferred for distribution purposes.
                    var skipTrue = !c.IsTypeAssignableTo(c.GetPermissiveInstantiation(ct.CheckType), c.GetPermissiveInstantiation(ct.ExtendsType));
                    var skipFalse = !skipTrue && c.IsTypeAssignableTo(c.GetRestrictiveInstantiation(ct.CheckType), c.GetRestrictiveInstantiation(ct.ExtendsType));
                    // TODO: Find a nice way to include potential conditional type breakdowns in error output, if they seem good (they usually don't)
                    result = skipTrue ? Ternary.True : IsRelatedToEx(source, c.GetTrueTypeFromConditionalType(target), RecursionFlags.Target, false, null, intersectionState);
                    if (result != Ternary.False)
                    {
                        result &= skipFalse ? Ternary.True : IsRelatedToEx(source, c.GetFalseTypeFromConditionalType(target), RecursionFlags.Target, false, null, intersectionState);
                        if (result != Ternary.False)
                            return result;
                    }
                }
            }
            else if ((target.Flags & TypeFlags.TemplateLiteral) != 0)
            {
                if ((source.Flags & TypeFlags.TemplateLiteral) != 0)
                {
                    if (relation == c.comparableRelation)
                        return TemplateLiteralTypesDefinitelyUnrelated(source.AsTemplateLiteralType(), target.AsTemplateLiteralType()) ? Ternary.False : Ternary.True;
                    // Report unreliable variance for type variables referenced in template literal type placeholders.
                    // For example, `foo-${number}` is related to `foo-${string}` even though number isn't related to string.
                    c.InstantiateType(source, c.ReportUnreliableMapper);
                }
                if (c.IsTypeMatchedByTemplateLiteralType(source, target.AsTemplateLiteralType(), IsRelatedToWorker))
                    return Ternary.True;
            }
            else if ((target.Flags & TypeFlags.StringMapping) != 0)
            {
                if ((source.Flags & TypeFlags.StringMapping) == 0)
                {
                    if (c.IsMemberOfStringMapping(source, target))
                        return Ternary.True;
                }
            }
            else if (c.IsGenericMappedType(target) && relation.Kind != RelationKind.Identity)
            {
                // Check if source type `S` is related to target type `{ [P in Q]: T }` or `{ [P in Q as R]: T}`.
                var keysRemapped = target.AsMappedType().Declaration.NameTypeSlot is not null;
                var templateType = c.GetTemplateTypeFromMappedType(target);
                var modifiers = GetMappedTypeModifiers(target);
                if ((modifiers & MappedTypeModifiers.ExcludeOptional) == 0)
                {
                    // If the mapped type has shape `{ [P in Q]: T[P] }`,
                    // source `S` is related to target if `T` = `S`, i.e. `S` is related to `{ [P in Q]: S[P] }`.
                    if (!keysRemapped && (templateType.Flags & TypeFlags.IndexedAccess) != 0 && templateType.AsIndexedAccessType().ObjectType == source &&
                        templateType.AsIndexedAccessType().IndexType == c.GetTypeParameterFromMappedType(target))
                        return Ternary.True;
                    if (!c.IsGenericMappedType(source))
                    {
                        // If target has shape `{ [P in Q as R]: T}`, then its keys have type `R`.
                        // If target has shape `{ [P in Q]: T }`, then its keys have type `Q`.
                        var targetKeys = keysRemapped ? c.GetNameTypeFromMappedType(target)! : c.GetConstraintTypeFromMappedType(target);
                        // Type of the keys of source type `S`, i.e. `keyof S`.
                        var sourceKeys = c.GetIndexTypeEx(source, IndexFlags.NoIndexSignatures);
                        var includeOptional = (modifiers & MappedTypeModifiers.IncludeOptional) != 0;
                        var filteredByApplicability = includeOptional ? c.IntersectTypes(targetKeys, sourceKeys) : null;
                        // A source type `S` is related to a target type `{ [P in Q]: T }` if `Q` is related to `keyof S` and `S[Q]` is related to `T`.
                        // A source type `S` is related to a target type `{ [P in Q as R]: T }` if `R` is related to `keyof S` and `S[R]` is related to `T.
                        // A source type `S` is related to a target type `{ [P in Q]?: T }` if some constituent `Q'` of `Q` is related to `keyof S` and `S[Q']` is related to `T`.
                        // A source type `S` is related to a target type `{ [P in Q as R]?: T }` if some constituent `R'` of `R` is related to `keyof S` and `S[R']` is related to `T`.
                        if (includeOptional && (filteredByApplicability!.Flags & TypeFlags.Never) == 0 ||
                            !includeOptional && IsRelatedTo(targetKeys, sourceKeys, RecursionFlags.Both, false) != Ternary.False)
                        {
                            var templateType2 = c.GetTemplateTypeFromMappedType(target);
                            var typeParameter = c.GetTypeParameterFromMappedType(target);
                            // Fastpath: When the template type has the form `Obj[P]` where `P` is the mapped type parameter, directly compare source `S` with `Obj`
                            // to avoid creating the (potentially very large) number of new intermediate types made by manufacturing `S[P]`.
                            var nonNullComponent = c.ExtractTypesOfKind(templateType2, ~TypeFlags.Nullable);
                            if (!keysRemapped && (nonNullComponent.Flags & TypeFlags.IndexedAccess) != 0 && nonNullComponent.AsIndexedAccessType().IndexType == typeParameter)
                            {
                                result = IsRelatedTo(source, nonNullComponent.AsIndexedAccessType().ObjectType, RecursionFlags.Target, reportErrors);
                                if (result != Ternary.False)
                                    return result;
                            }
                            else
                            {
                                // We need to compare the type of a property on the source type `S` to the type of the same property on the target type,
                                // so we need to construct an indexing type representing a property, and then use indexing type to index the source type for comparison.
                                // If the target type has shape `{ [P in Q]: T }`, then a property of the target has type `P`.
                                // If the target type has shape `{ [P in Q]?: T }`, then a property of the target has type `P`,
                                // but the property is optional, so we only want to compare properties `P` that are common between `keyof S` and `Q`.
                                // If the target type has shape `{ [P in Q as R]: T }`, then a property of the target has type `R`.
                                // If the target type has shape `{ [P in Q as R]?: T }`, then a property of the target has type `R`,
                                // but the property is optional, so we only want to compare properties `R` that are common between `keyof S` and `R`.
                                var indexingType = typeParameter;
                                if (keysRemapped)
                                    indexingType = filteredByApplicability ?? targetKeys;
                                else if (filteredByApplicability is not null)
                                    indexingType = c.GetIntersectionType([filteredByApplicability, typeParameter]);
                                var indexedAccessType = c.GetIndexedAccessType(source, indexingType);
                                // Compare `S[indexingType]` to `T`, where `T` is the type of a property of the target type.
                                result = IsRelatedTo(indexedAccessType, templateType2, RecursionFlags.Both, reportErrors);
                                if (result != Ternary.False)
                                    return result;
                            }
                        }
                        originalErrorChain = errorChain;
                        RestoreErrorState(saveErrorState);
                    }
                }
            }
            if ((source.Flags & TypeFlags.TypeVariable) != 0)
            {
                // IndexedAccess comparisons are handled above in the `target.flags&TypeFlagsIndexedAccess` branch
                if ((source.Flags & TypeFlags.IndexedAccess) == 0 || (target.Flags & TypeFlags.IndexedAccess) == 0)
                {
                    var constraint = c.GetConstraintOfType(source) ?? c.UnknownType;
                    // hi-speed no-this-instantiation check (less accurate, but avoids costly `this`-instantiation when the constraint will suffice), see #28231 for report on why this is needed
                    result = IsRelatedToEx(constraint, target, RecursionFlags.Source, false, null, intersectionState);
                    if (result != Ternary.False)
                        return result;
                    var constraintWithThis = c.GetTypeWithThisArgument(constraint, source, false);
                    result = IsRelatedToEx(constraintWithThis, target, RecursionFlags.Source, reportErrors && constraint != c.UnknownType && (target.Flags & source.Flags & TypeFlags.TypeParameter) == 0, null, intersectionState);
                    if (result != Ternary.False)
                        return result;
                    if (c.IsMappedTypeGenericIndexedAccess(source))
                    {
                        // For an indexed access type { [P in K]: E}[X], above we have already explored an instantiation of E with X
                        // substituted for P. We also want to explore type { [P in K]: E }[C], where C is the constraint of X.
                        var indexConstraint = c.GetConstraintOfType(source.AsIndexedAccessType().IndexType);
                        if (indexConstraint is not null)
                        {
                            result = IsRelatedTo(c.GetIndexedAccessType(source.AsIndexedAccessType().ObjectType, indexConstraint), target, RecursionFlags.Source, reportErrors);
                            if (result != Ternary.False)
                                return result;
                        }
                    }
                }
            }
            else if ((source.Flags & TypeFlags.Index) != 0)
            {
                var isDeferredMappedIndex = c.ShouldDeferIndexType(source.AsIndexType().TargetType, source.AsIndexType().IndexFlags) && (source.AsIndexType().TargetType.ObjectFlags & ObjectFlags.Mapped) != 0;
                result = IsRelatedTo(c.stringNumberSymbolType, target, RecursionFlags.Source, reportErrors && !isDeferredMappedIndex);
                if (result != Ternary.False)
                    return result;
                if (isDeferredMappedIndex)
                {
                    var mappedType = source.AsIndexType().TargetType;
                    var nameType = c.GetNameTypeFromMappedType(mappedType);
                    // Unlike on the target side, on the source side we do *not* include the generic part of the `nameType`, since that comes from a
                    // (potentially anonymous) mapped type local type parameter, so that'd never assign outside the mapped type body, but we still want to
                    // allow assignments of index types of identical (or similar enough) mapped types.
                    // eg, `keyof {[X in keyof A]: Obj[X]}` should be assignable to `keyof {[Y in keyof A]: Tup[Y]}` because both map over the same set of keys (`keyof A`).
                    // Without this source-side breakdown, a `keyof {[X in keyof A]: Obj[X]}` style type won't be assignable to anything except itself, which is much too strict.
                    Type sourceMappedKeys;
                    if (nameType is not null && IsMappedTypeWithKeyofConstraintDeclaration(mappedType))
                        sourceMappedKeys = c.GetApparentMappedTypeKeys(nameType, mappedType);
                    else
                        sourceMappedKeys = nameType ?? c.GetConstraintTypeFromMappedType(mappedType);
                    result = IsRelatedTo(sourceMappedKeys, target, RecursionFlags.Source, reportErrors);
                    if (result != Ternary.False)
                        return result;
                }
            }
            else if ((source.Flags & TypeFlags.Conditional) != 0)
            {
                // If we reach 10 levels of nesting for the same conditional type, assume it is an infinitely expanding recursive
                // conditional type and bail out with a Ternary.Maybe result.
                if (IsDeeplyNestedType(source, sourceStack, 10))
                    return Ternary.Maybe;
                if ((target.Flags & TypeFlags.Conditional) != 0)
                {
                    // The constituent types of an uninstantiated distributive conditional type reference the distributed
                    // form of the check type parameter. Normalize both sides to their non-distributed form such that the
                    // comparison doesn't depend on whether either side has been instantiated.
                    var s = c.GetNonDistributedConditionalType(source);
                    var t = c.GetNonDistributedConditionalType(target);
                    // Two conditional types 'T1 extends U1 ? X1 : Y1' and 'T2 extends U2 ? X2 : Y2' are related if
                    // one of T1 and T2 is related to the other, U1 and U2 are identical types, X1 is related to X2,
                    // and Y1 is related to Y2.
                    var sourceParams = s.AsConditionalType().Root.InferTypeParameters;
                    var sourceExtends = s.AsConditionalType().ExtendsType;
                    TypeMapper? mapper = null;
                    if (sourceParams is { Count: > 0 })
                    {
                        // If the source has infer type parameters, we instantiate them in the context of the target
                        var ctx = c.NewInferenceContext(sourceParams, null, InferenceFlags.None, IsRelatedToWorker);
                        c.InferTypes(ctx.Inferences, t.AsConditionalType().ExtendsType, sourceExtends, InferencePriority.NoConstraints | InferencePriority.AlwaysStrict, false);
                        sourceExtends = c.InstantiateType(sourceExtends, ctx.Mapper)!;
                        mapper = ctx.Mapper;
                    }
                    if (c.IsTypeIdenticalTo(sourceExtends, t.AsConditionalType().ExtendsType) &&
                        (IsRelatedTo(s.AsConditionalType().CheckType, t.AsConditionalType().CheckType, RecursionFlags.Both, false) != Ternary.False ||
                         IsRelatedTo(t.AsConditionalType().CheckType, s.AsConditionalType().CheckType, RecursionFlags.Both, false) != Ternary.False))
                    {
                        result = IsRelatedTo(c.InstantiateType(c.GetTrueTypeFromConditionalType(s), mapper)!, c.GetTrueTypeFromConditionalType(t), RecursionFlags.Both, reportErrors);
                        if (result != Ternary.False)
                            result &= IsRelatedTo(c.GetFalseTypeFromConditionalType(s), c.GetFalseTypeFromConditionalType(t), RecursionFlags.Both, reportErrors);
                        if (result != Ternary.False)
                            return result;
                    }
                }
                // conditionals can be related to one another via normal constraint, as, eg, `A extends B ? O : never` should be assignable to `O`
                // when `O` is a conditional (`never` is trivially assignable to `O`, as is `O`!).
                var defaultConstraint = c.GetDefaultConstraintOfConditionalType(source);
                if (defaultConstraint is not null)
                {
                    result = IsRelatedTo(defaultConstraint, target, RecursionFlags.Source, reportErrors);
                    if (result != Ternary.False)
                        return result;
                }
                // conditionals aren't related to one another via distributive constraint as it is much too inaccurate and allows way
                // more assignments than are desirable (since it maps the source check type to its constraint, it loses information).
                if ((target.Flags & TypeFlags.Conditional) == 0 && c.HasNonCircularBaseConstraint(source))
                {
                    var distributiveConstraint = c.GetConstraintOfDistributiveConditionalType(source);
                    if (distributiveConstraint is not null)
                    {
                        RestoreErrorState(saveErrorState);
                        result = IsRelatedTo(distributiveConstraint, target, RecursionFlags.Source, reportErrors);
                        if (result != Ternary.False)
                            return result;
                    }
                }
            }
            else if ((source.Flags & TypeFlags.TemplateLiteral) != 0 && (target.Flags & TypeFlags.Object) == 0)
            {
                if ((target.Flags & TypeFlags.TemplateLiteral) == 0)
                {
                    var constraint = c.GetBaseConstraintOfType(source);
                    if (constraint is not null && constraint != source)
                    {
                        result = IsRelatedTo(constraint, target, RecursionFlags.Source, reportErrors);
                        if (result != Ternary.False)
                            return result;
                    }
                }
            }
            else if ((source.Flags & TypeFlags.StringMapping) != 0)
            {
                if ((target.Flags & TypeFlags.StringMapping) != 0)
                {
                    if (source.Symbol != target.Symbol)
                        return Ternary.False;
                    result = IsRelatedTo(source.AsStringMappingType().TargetType, target.AsStringMappingType().TargetType, RecursionFlags.Both, reportErrors);
                    if (result != Ternary.False)
                        return result;
                }
                else
                {
                    var constraint = c.GetBaseConstraintOfType(source);
                    if (constraint is not null)
                    {
                        result = IsRelatedTo(constraint, target, RecursionFlags.Source, reportErrors);
                        if (result != Ternary.False)
                            return result;
                    }
                }
            }
            else
            {
                // An empty object type is related to any mapped type that includes a '?' modifier.
                if (relation != c.subtypeRelation && relation.Kind != RelationKind.StrictSubtype && IsPartialMappedType(target) && c.IsEmptyObjectType(source))
                    return Ternary.True;
                if (c.IsGenericMappedType(target))
                {
                    if (c.IsGenericMappedType(source))
                    {
                        result = MappedTypeRelatedTo(source, target, reportErrors);
                        if (result != Ternary.False)
                            return result;
                    }
                    return Ternary.False;
                }
                var sourceIsPrimitive = (source.Flags & TypeFlags.Primitive) != 0;
                if (relation.Kind != RelationKind.Identity)
                    source = c.GetApparentType(source);
                else if (c.IsGenericMappedType(source))
                    return Ternary.False;
                if ((source.ObjectFlags & ObjectFlags.Reference) != 0 && (target.ObjectFlags & ObjectFlags.Reference) != 0 && source.Target() == target.Target() &&
                    !IsTupleType(source) && !c.IsMarkerType(source) && !c.IsMarkerType(target))
                {
                    // When strictNullChecks is disabled, the element type of the empty array literal is undefinedWideningType,
                    // and an empty array literal wouldn't be assignable to a `never[]` without this check.
                    if (c.IsEmptyArrayLiteralType(source))
                        return Ternary.True;
                    // We have type references to the same generic type, and the type references are not marker
                    // type references (which are intended by be compared structurally). Obtain the variance
                    // information for the type parameters and relate the type arguments accordingly.
                    var variances = relation.Variances?.Invoke(source.Target()!, relation) ?? c.GetVariances(source.Target()!);
                    // We return Ternary.Maybe for a recursive invocation of getVariances (signaled by emptyArray). This
                    // effectively means we measure variance only from type parameter occurrences that aren't nested in
                    // recursive instantiations of the generic type.
                    if (variances.Count == 0)
                        return Ternary.Unknown;
                    var (varianceResult, ok) = RelateVariances(c.GetTypeArguments(source), c.GetTypeArguments(target), variances, reportErrors, intersectionState, saveErrorState,
                        ref varianceCheckFailed, ref originalErrorChain);
                    if (ok)
                        return varianceResult;
                }
                else if (c.IsArrayType(target) && (c.IsReadonlyArrayType(target) && EveryType(source, c.IsArrayOrTupleType) || EveryType(source, IsMutableTupleType)))
                {
                    if (relation.RelateArray?.Invoke(this, source, target, reportErrors) is { } arrayResult)
                        return arrayResult;
                    if (relation.Kind != RelationKind.Identity)
                        return IsRelatedTo(c.GetIndexTypeOfTypeEx(source, c.NumberType, c.AnyType), c.GetIndexTypeOfTypeEx(target, c.NumberType, c.AnyType), RecursionFlags.Both, reportErrors);
                    // By flags alone, we know that the `target` is a readonly array while the source is a normal array or tuple
                    // or `target` is an array and source is a tuple - in both cases the types cannot be identical, by construction
                    return Ternary.False;
                }
                else if (IsGenericTupleType(source) && IsTupleType(target) && !IsGenericTupleType(target))
                {
                    var constraint = c.GetBaseConstraintOrType(source);
                    if (constraint != source)
                        return IsRelatedTo(constraint, target, RecursionFlags.Source, reportErrors);
                }
                else if ((relation == c.subtypeRelation || relation.Kind == RelationKind.StrictSubtype) && c.IsEmptyObjectType(target) && (target.ObjectFlags & ObjectFlags.FreshLiteral) != 0 &&
                    !c.IsEmptyObjectType(source))
                {
                    return Ternary.False;
                }
                // Even if relationship doesn't hold for unions, intersections, or generic type references,
                // it may hold in a structural comparison.
                // In a check of the form X = A & B, we will have previously checked if A relates to X or B relates
                // to X. Failing both of those we want to check if the aggregation of A and B's members structurally
                // relates to X. Thus, we include intersection types on the source side here.
                if ((source.Flags & (TypeFlags.Object | TypeFlags.Intersection)) != 0 && (target.Flags & TypeFlags.Object) != 0)
                {
                    // Report structural errors only if we haven't reported any errors yet
                    var reportStructuralErrors = reportErrors && errorChain == saveErrorState.ErrorChain && !sourceIsPrimitive;
                    result = PropertiesRelatedTo(source, target, reportStructuralErrors, null, false, intersectionState);
                    if (result != Ternary.False)
                    {
                        result &= SignaturesRelatedTo(source, target, SignatureKind.Call, reportStructuralErrors, intersectionState);
                        if (result != Ternary.False)
                        {
                            result &= SignaturesRelatedTo(source, target, SignatureKind.Construct, reportStructuralErrors, intersectionState);
                            if (result != Ternary.False)
                                result &= IndexSignaturesRelatedTo(source, target, sourceIsPrimitive, reportStructuralErrors, intersectionState);
                        }
                    }
                    if (result != Ternary.False)
                    {
                        if (!varianceCheckFailed)
                            return result;
                        if (originalErrorChain is not null)
                            errorChain = originalErrorChain;
                        else if (errorChain is null)
                            errorChain = saveErrorState.ErrorChain;
                        // Use variance error (there is no structural one) and return false
                    }
                }
                // If S is an object type and T is a discriminated union, S may be related to T if
                // there exists a constituent of T for every combination of the discriminants of S
                // with respect to T. We do not report errors here, as we will use the existing
                // error result from checking each constituent of the union.
                if ((source.Flags & (TypeFlags.Object | TypeFlags.Intersection)) != 0 && (target.Flags & TypeFlags.Union) != 0)
                {
                    var objectOnlyTarget = c.ExtractTypesOfKind(target, TypeFlags.Object | TypeFlags.Intersection | TypeFlags.Substitution);
                    if ((objectOnlyTarget.Flags & TypeFlags.Union) != 0)
                    {
                        var r = TypeRelatedToDiscriminatedType(source, objectOnlyTarget);
                        if (r != Ternary.False)
                            return r;
                    }
                }
            }
            return Ternary.False;
        }

        private Ternary TypeArgumentsRelatedTo(IReadOnlyList<Type> sources, IReadOnlyList<Type> targets, IReadOnlyList<VarianceFlags> variances, bool reportErrors, IntersectionState intersectionState)
        {
            if (sources.Count != targets.Count && relation.Kind == RelationKind.Identity)
                return Ternary.False;
            var length = Math.Min(sources.Count, targets.Count);
            var result = Ternary.True;
            for (var i = 0; i < length; i++)
            {
                // When variance information isn't available we default to covariance. This happens
                // in the process of computing variance information for recursive types and when
                // comparing 'this' type arguments.
                var varianceFlags = i < variances.Count ? variances[i] : VarianceFlags.Covariant;
                var variance = varianceFlags & VarianceFlags.VarianceMask;
                // We ignore arguments for independent type parameters (because they're never witnessed).
                if (variance != VarianceFlags.Independent)
                {
                    var s = sources[i];
                    var t = targets[i];
                    var related = Ternary.False;
                    if ((varianceFlags & VarianceFlags.Unmeasurable) != 0)
                    {
                        // Even an `Unmeasurable` variance works out without a structural check if the source and target are _identical_.
                        // We can't simply assume invariance, because `Unmeasurable` marks nonlinear relations, for example, a relation tainted by
                        // the `-?` modifier in a mapped type (where, no matter how the inputs are related, the outputs still might not be)
                        related = relation.Kind == RelationKind.Identity ? IsRelatedTo(s, t, RecursionFlags.Both, false) : c.CompareTypesIdentical(s, t);
                    }
                    else
                    {
                        // Propagate unreliable variance flag in variance computations
                        if (c.assignableRelation.MeasuringVariance && (varianceFlags & VarianceFlags.Unreliable) != 0)
                            c.InstantiateType(s, c.ReportUnreliableMapper);
                        if (variance == VarianceFlags.Covariant)
                        {
                            related = IsRelatedToEx(s, t, RecursionFlags.Both, reportErrors, null, intersectionState);
                        }
                        else if (variance == VarianceFlags.Contravariant)
                        {
                            related = IsRelatedToEx(t, s, RecursionFlags.Both, reportErrors, null, intersectionState);
                        }
                        else if (variance == VarianceFlags.Bivariant)
                        {
                            // In the bivariant case we first compare contravariantly without reporting
                            // errors. Then, if that doesn't succeed, we compare covariantly with error
                            // reporting. Thus, error elaboration will be based on the covariant check,
                            // which is generally easier to reason about.
                            related = IsRelatedTo(t, s, RecursionFlags.Both, false);
                            if (related == Ternary.False)
                                related = IsRelatedToEx(s, t, RecursionFlags.Both, reportErrors, null, intersectionState);
                        }
                        else
                        {
                            // In the invariant case we first compare covariantly, and only when that
                            // succeeds do we proceed to compare contravariantly. Thus, error elaboration
                            // will typically be based on the covariant check.
                            related = IsRelatedToEx(s, t, RecursionFlags.Both, reportErrors, null, intersectionState);
                            if (related != Ternary.False && relation.SameValues?.Invoke(s, t) != true)
                                related &= IsRelatedToEx(t, s, RecursionFlags.Both, reportErrors, null, intersectionState);
                        }
                    }
                    if (related == Ternary.False)
                        return Ternary.False;
                    result &= related;
                }
            }
            return result;
        }

        // A type [P in S]: X is related to a type [Q in T]: Y if T is related to S and X' is
        // related to Y, where X' is an instantiation of X in which P is replaced with Q. Notice
        // that S and T are contra-variant whereas X and Y are co-variant.
        private Ternary MappedTypeRelatedTo(Type source, Type target, bool reportErrors)
        {
            var modifiersRelated = relation == c.comparableRelation ||
                relation.Kind == RelationKind.Identity && GetMappedTypeModifiers(source) == GetMappedTypeModifiers(target) ||
                relation.Kind != RelationKind.Identity && c.GetCombinedMappedTypeOptionality(source) <= c.GetCombinedMappedTypeOptionality(target);
            if (modifiersRelated)
            {
                var targetConstraint = c.GetConstraintTypeFromMappedType(target);
                var sourceConstraint = c.InstantiateType(c.GetConstraintTypeFromMappedType(source), c.GetCombinedMappedTypeOptionality(source) < 0 ? c.ReportUnmeasurableMapper : c.ReportUnreliableMapper)!;
                var result = IsRelatedTo(targetConstraint, sourceConstraint, RecursionFlags.Both, reportErrors);
                if (result != Ternary.False)
                {
                    var mapper = new SimpleTypeMapper(c.GetTypeParameterFromMappedType(source), c.GetTypeParameterFromMappedType(target));
                    if (c.InstantiateType(c.GetNameTypeFromMappedType(source), mapper) == c.InstantiateType(c.GetNameTypeFromMappedType(target), mapper))
                        return result & IsRelatedTo(c.InstantiateType(c.GetTemplateTypeFromMappedType(source), mapper)!, c.GetTemplateTypeFromMappedType(target), RecursionFlags.Both, reportErrors);
                }
            }
            return Ternary.False;
        }

        private Ternary TypeRelatedToDiscriminatedType(Type source, Type target)
        {
            // 1. Generate the combinations of discriminant properties & types 'source' can satisfy.
            //    a. If the number of combinations is above a set limit, the comparison is too complex.
            // 2. Filter 'target' to the subset of types whose discriminants exist in the matrix.
            //    a. If 'target' does not satisfy all discriminants in the matrix, 'source' is not related.
            // 3. For each type in the filtered 'target', determine if all non-discriminant properties of
            //    'target' are related to a property in 'source'.
            //
            // NOTE: See ~/tests/cases/conformance/types/typeRelationships/assignmentCompatibility/assignmentCompatWithDiscriminatedUnion.ts
            //       for examples.
            var sourceProperties = c.GetPropertiesOfType(source);
            var sourcePropertiesFiltered = c.FindDiscriminantProperties(sourceProperties, target);
            if (sourcePropertiesFiltered.Count == 0)
                return Ternary.False;
            // Though we could compute the number of combinations as we generate
            // the matrix, this would incur additional memory overhead due to
            // array allocations. To reduce this overhead, we first compute
            // the number of combinations to ensure we will not surpass our
            // fixed limit before incurring the cost of any allocations:
            var numCombinations = 1;
            foreach (var sourceProperty in sourcePropertiesFiltered)
            {
                var count = CountTypes(c.GetNonMissingTypeOfSymbol(sourceProperty));
                if (count == 0 || count > 25 / numCombinations)
                    return Ternary.False;
                numCombinations *= count;
            }
            // Compute the set of types for each discriminant property.
            var sourceDiscriminantTypes = new IReadOnlyList<Type>[sourcePropertiesFiltered.Count];
            var excludedProperties = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < sourcePropertiesFiltered.Count; i++)
            {
                var sourceProperty = sourcePropertiesFiltered[i];
                var sourcePropertyType = c.GetNonMissingTypeOfSymbol(sourceProperty);
                sourceDiscriminantTypes[i] = sourcePropertyType.Distributed();
                excludedProperties.Add(sourceProperty.Name);
            }
            // Build the cartesian product
            var discriminantCombinations = new Type[numCombinations][];
            for (var i = 0; i < numCombinations; i++)
            {
                var combination = new Type[sourceDiscriminantTypes.Length];
                var n = i;
                for (var j = sourceDiscriminantTypes.Length - 1; j >= 0; j--)
                {
                    var sourceTypes = sourceDiscriminantTypes[j];
                    var length = sourceTypes.Count;
                    combination[j] = sourceTypes[n % length];
                    n /= length;
                }
                discriminantCombinations[i] = combination;
            }
            // Match each combination of the cartesian product of discriminant properties to one or more
            // constituents of 'target'. If any combination does not have a match then 'source' is not relatable.
            var matchingTypes = new List<Type>();
            foreach (var combination in discriminantCombinations)
            {
                var hasMatch = false;
                foreach (var t in target.Types())
                {
                    var isMatch = true;
                    for (var i = 0; i < sourcePropertiesFiltered.Count; i++)
                    {
                        var sourceProperty = sourcePropertiesFiltered[i];
                        var targetProperty = c.GetPropertyOfType(t, sourceProperty.Name);
                        if (targetProperty is null)
                        {
                            isMatch = false;
                            break;
                        }
                        if (sourceProperty == targetProperty)
                            continue;
                        // We compare the source property to the target in the context of a single discriminant type.
                        var discriminantType = combination[i];
                        var related = PropertyRelatedTo(source, target, sourceProperty, targetProperty, _ => discriminantType, false, IntersectionState.None,
                            c.strictNullChecks || relation == c.comparableRelation);
                        // If the target property could not be found, or if the properties were not related,
                        // then this constituent is not a match.
                        if (related == Ternary.False)
                        {
                            isMatch = false;
                            break;
                        }
                    }
                    if (!isMatch)
                        continue;
                    if (!matchingTypes.Contains(t))
                        matchingTypes.Add(t);
                    hasMatch = true;
                }
                if (!hasMatch)
                {
                    // We failed to match any type for this combination.
                    return Ternary.False;
                }
            }
            // Compare the remaining non-discriminant properties of each match.
            var result = Ternary.True;
            foreach (var t in matchingTypes)
            {
                result &= PropertiesRelatedTo(source, t, false, excludedProperties, false, IntersectionState.None);
                if (result != Ternary.False)
                {
                    result &= SignaturesRelatedTo(source, t, SignatureKind.Call, false, IntersectionState.None);
                    if (result != Ternary.False)
                    {
                        result &= SignaturesRelatedTo(source, t, SignatureKind.Construct, false, IntersectionState.None);
                        if (result != Ternary.False && !(IsTupleType(source) && IsTupleType(t)))
                        {
                            // Comparing numeric index types when both `source` and `type` are tuples is unnecessary as the
                            // element types should be sufficiently covered by `propertiesRelatedTo`. It also causes problems
                            // with index type assignability as the types for the excluded discriminants are still included
                            // in the index type.
                            result &= IndexSignaturesRelatedTo(source, t, false, false, IntersectionState.None);
                        }
                    }
                }
                if (result == Ternary.False)
                    return result;
            }
            return result;
        }

        private Ternary PropertiesRelatedTo(Type source, Type target, bool reportErrors, HashSet<string>? excludedProperties, bool optionalsOnly, IntersectionState intersectionState)
        {
            if (relation.Kind == RelationKind.Identity)
                return PropertiesIdenticalTo(source, target, excludedProperties);
            if (relation.SameIdentity?.Invoke(source, target) == false)
                return Ternary.False;
            var result = Ternary.True;
            if (IsTupleType(target))
            {
                if (c.IsArrayOrTupleType(source))
                {
                    if (!target.TargetTupleType().Readonly && (c.IsReadonlyArrayType(source) || IsTupleType(source) && source.TargetTupleType().Readonly))
                        return Ternary.False;
                    if (relation.CompatibleTupleShape?.Invoke(source, target) == false)
                        return Ternary.False;
                    var sourceArity = GetTypeReferenceArity(source);
                    var targetArity = GetTypeReferenceArity(target);
                    var sourceRest = !IsTupleType(source) || (source.TargetTupleType().CombinedFlags & ElementFlags.Rest) != 0;
                    var targetHasRestElement = (target.TargetTupleType().CombinedFlags & ElementFlags.Rest) != 0;
                    var targetHasVariableElement = (target.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0;
                    var sourceMinLength = IsTupleType(source) ? source.TargetTupleType().MinLength : 0;
                    var targetMinLength = target.TargetTupleType().MinLength;
                    if (!sourceRest && sourceArity < targetMinLength)
                    {
                        if (reportErrors)
                            ReportError(Diagnostic.Source_has_0_element_s_but_target_requires_1, sourceArity, targetMinLength);
                        return Ternary.False;
                    }
                    if (!targetHasVariableElement && targetArity < sourceMinLength)
                    {
                        if (reportErrors)
                            ReportError(Diagnostic.Source_has_0_element_s_but_target_allows_only_1, sourceMinLength, targetArity);
                        return Ternary.False;
                    }
                    if (!targetHasVariableElement && (sourceRest || targetArity < sourceArity))
                    {
                        if (reportErrors)
                        {
                            if (sourceMinLength < targetMinLength)
                                ReportError(Diagnostic.Target_requires_0_element_s_but_source_may_have_fewer, targetMinLength);
                            else
                                ReportError(Diagnostic.Target_allows_only_0_element_s_but_source_may_have_more, targetArity);
                        }
                        return Ternary.False;
                    }
                    var sourceTypeArguments = c.GetTypeArguments(source);
                    var targetTypeArguments = c.GetTypeArguments(target);
                    var targetStartCount = GetStartElementCount(target.TargetTupleType(), ElementFlags.NonRest);
                    var targetEndCount = GetEndElementCount(target.TargetTupleType(), ElementFlags.NonRest);
                    var canExcludeDiscriminants = excludedProperties is { Count: > 0 };
                    for (var sourcePosition = 0; sourcePosition < sourceArity; sourcePosition++)
                    {
                        var sourceFlags = IsTupleType(source) ? source.TargetTupleType().ElementInfos[sourcePosition].Flags : ElementFlags.Rest;
                        var sourcePositionFromEnd = sourceArity - 1 - sourcePosition;
                        int targetPosition;
                        if (targetHasRestElement && sourcePosition >= targetStartCount)
                        {
                            targetPosition = targetArity - 1 - Math.Min(sourcePositionFromEnd, targetEndCount);
                        }
                        else
                        {
                            if (sourcePosition >= targetArity)
                            {
                                if (reportErrors)
                                    ReportError(Diagnostic.Target_allows_only_0_element_s_but_source_may_have_more, targetArity);
                                return Ternary.False;
                            }
                            targetPosition = sourcePosition;
                        }
                        var targetFlags = targetPosition >= 0 ? target.TargetTupleType().ElementInfos[targetPosition].Flags : ElementFlags.None;
                        if ((targetFlags & ElementFlags.Variadic) != 0 && (sourceFlags & ElementFlags.Variadic) == 0)
                        {
                            if (reportErrors)
                                ReportError(Diagnostic.Source_provides_no_match_for_variadic_element_at_position_0_in_target, targetPosition);
                            return Ternary.False;
                        }
                        if ((sourceFlags & ElementFlags.Variadic) != 0 && (targetFlags & ElementFlags.Variable) == 0)
                        {
                            if (reportErrors)
                                ReportError(Diagnostic.Variadic_element_at_position_0_in_source_does_not_match_element_at_position_1_in_target, sourcePosition, targetPosition);
                            return Ternary.False;
                        }
                        if ((targetFlags & ElementFlags.Required) != 0 && (sourceFlags & ElementFlags.Required) == 0)
                        {
                            if (reportErrors)
                                ReportError(Diagnostic.Source_provides_no_match_for_required_element_at_position_0_in_target, targetPosition);
                            return Ternary.False;
                        }
                        // We can only exclude discriminant properties if we have not yet encountered a variable-length element.
                        if (canExcludeDiscriminants)
                        {
                            if ((sourceFlags & ElementFlags.Variable) != 0 || (targetFlags & ElementFlags.Variable) != 0)
                                canExcludeDiscriminants = false;
                            if (canExcludeDiscriminants && excludedProperties!.Contains(sourcePosition.ToString(CultureInfo.InvariantCulture)))
                                continue;
                        }
                        var sourceType = c.RemoveMissingType(sourceTypeArguments[sourcePosition], (sourceFlags & targetFlags & ElementFlags.Optional) != 0);
                        var targetType = targetTypeArguments[targetPosition];
                        var targetCheckType = (sourceFlags & ElementFlags.Variadic) != 0 && (targetFlags & ElementFlags.Rest) != 0
                            ? c.CreateArrayType(targetType)
                            : c.RemoveMissingType(targetType, (targetFlags & ElementFlags.Optional) != 0);
                        var related = IsRelatedToEx(sourceType, targetCheckType, RecursionFlags.Both, reportErrors, null, intersectionState);
                        if (related != Ternary.False && relation.CheckTupleWrites?.Invoke(target) == true)
                            related &= IsRelatedToEx(targetCheckType, sourceType, RecursionFlags.Both, reportErrors, null, intersectionState);
                        if (related == Ternary.False)
                        {
                            if (reportErrors && (targetArity > 1 || sourceArity > 1))
                            {
                                if (targetHasRestElement && sourcePosition >= targetStartCount && sourcePositionFromEnd >= targetEndCount && targetStartCount != sourceArity - targetEndCount - 1)
                                    ReportError(Diagnostic.Type_at_positions_0_through_1_in_source_is_not_compatible_with_type_at_position_2_in_target, targetStartCount, sourceArity - targetEndCount - 1, targetPosition);
                                else
                                    ReportError(Diagnostic.Type_at_position_0_in_source_is_not_compatible_with_type_at_position_1_in_target, sourcePosition, targetPosition);
                            }
                            return Ternary.False;
                        }
                        result &= related;
                    }
                    return result;
                }
                if ((target.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0)
                    return Ternary.False;
            }
            var requireOptionalProperties = (relation == c.subtypeRelation || relation.Kind == RelationKind.StrictSubtype) && !IsObjectLiteralType(source) && !c.IsEmptyArrayLiteralType(source) && !IsTupleType(source);
            var unmatchedProperty = c.GetUnmatchedProperty(source, target, requireOptionalProperties, false);
            if (unmatchedProperty is not null)
            {
                if (reportErrors && c.ShouldReportUnmatchedPropertyError(source, target))
                    ReportUnmatchedProperty(source, target, unmatchedProperty, requireOptionalProperties);
                return Ternary.False;
            }
            if (IsObjectLiteralType(target) || c.IsOpenLiteral(target))
            {
                foreach (var sourceProp in ExcludeProperties(c.GetPropertiesOfType(source), excludedProperties))
                {
                    if (c.GetPropertyOfObjectType(target, sourceProp.Name) is null)
                    {
                        if (reportErrors)
                            ReportError(Diagnostic.Property_0_does_not_exist_on_type_1, c.SymbolToString(sourceProp), c.TypeToString(target));
                        return Ternary.False;
                    }
                }
            }
            // We only call this for union target types when we're attempting to do excess property checking - in those cases, we want to get _all possible props_
            // from the target union, across all members
            var properties = c.GetPropertiesOfType(target);
            var numericNamesOnly = IsTupleType(source) && IsTupleType(target);
            foreach (var targetProp in ExcludeProperties(properties, excludedProperties))
            {
                var name = targetProp.Name;
                if ((targetProp.Flags & SymbolFlags.Prototype) == 0 && (!numericNamesOnly || JsNumber.IsNumericLiteralName(name) || name == "length") &&
                    (!optionalsOnly || (targetProp.Flags & SymbolFlags.Optional) != 0))
                {
                    var sourceProp = c.GetPropertyOfType(source, name);
                    if (sourceProp is not null && sourceProp != targetProp)
                    {
                        var related = PropertyRelatedTo(source, target, sourceProp, targetProp, c.GetNonMissingTypeOfSymbol, reportErrors, intersectionState, relation == c.comparableRelation);
                        if (related == Ternary.False)
                            return Ternary.False;
                        result &= related;
                    }
                }
            }
            return result;
        }

        private Ternary PropertyRelatedTo(Type source, Type target, Symbol sourceProp, Symbol targetProp, Func<Symbol, Type> getTypeOfSourceProperty, bool reportErrors,
            IntersectionState intersectionState, bool skipOptional)
        {
            var sourcePropFlags = c.GetDeclarationModifierFlagsFromSymbol(sourceProp);
            var targetPropFlags = c.GetDeclarationModifierFlagsFromSymbol(targetProp);
            if ((sourcePropFlags & ModifierFlags.Private) != 0 || (targetPropFlags & ModifierFlags.Private) != 0)
            {
                if (sourceProp.ValueDeclaration != targetProp.ValueDeclaration)
                {
                    if (reportErrors)
                    {
                        if ((sourcePropFlags & ModifierFlags.Private) != 0 && (targetPropFlags & ModifierFlags.Private) != 0)
                        {
                            ReportError(Diagnostic.Types_have_separate_declarations_of_a_private_property_0, c.SymbolToString(targetProp));
                        }
                        else
                        {
                            ReportError(Diagnostic.Property_0_is_private_in_type_1_but_not_in_type_2, c.SymbolToString(targetProp),
                                c.TypeToString((sourcePropFlags & ModifierFlags.Private) != 0 ? source : target), c.TypeToString((sourcePropFlags & ModifierFlags.Private) != 0 ? target : source));
                        }
                    }
                    return Ternary.False;
                }
            }
            else if ((targetPropFlags & ModifierFlags.Protected) != 0)
            {
                if (!c.IsValidOverrideOf(sourceProp, targetProp))
                {
                    if (reportErrors)
                    {
                        var sourceType = c.GetDeclaringClass(sourceProp) ?? source;
                        var targetType = c.GetDeclaringClass(targetProp) ?? target;
                        ReportError(Diagnostic.Property_0_is_protected_but_type_1_is_not_a_class_derived_from_2, c.SymbolToString(targetProp), c.TypeToString(sourceType), c.TypeToString(targetType));
                    }
                    return Ternary.False;
                }
            }
            else if ((sourcePropFlags & ModifierFlags.Protected) != 0)
            {
                if (reportErrors)
                    ReportError(Diagnostic.Property_0_is_protected_in_type_1_but_public_in_type_2, c.SymbolToString(targetProp), c.TypeToString(source), c.TypeToString(target));
                return Ternary.False;
            }
            // Ensure {readonly a: whatever} is not a subtype of {a: whatever},
            // while {a: whatever} is a subtype of {readonly a: whatever}.
            // This ensures the subtype relationship is ordered, and preventing declaration order
            // from deciding which type "wins" in union subtype reduction.
            // They're still assignable to one another, since `readonly` doesn't affect assignability.
            // This is only applied during the strictSubtypeRelation -- currently used in subtype reduction
            if (relation.OrdersReadonly && c.IsReadonlySymbol(sourceProp) && !c.IsReadonlySymbol(targetProp))
                return Ternary.False;
            // If the target comes from a partial union prop, allow `undefined` in the target type
            var related = IsPropertySymbolTypeRelated(sourceProp, targetProp, getTypeOfSourceProperty, reportErrors, intersectionState);
            if (related != Ternary.False && relation.CheckWrites &&
                (targetProp.Flags & SymbolFlags.Method) == 0 && !c.IsReadonlySymbol(targetProp))
                related &= IsRelatedToEx(c.GetWriteTypeOfSymbol(targetProp), c.GetWriteTypeOfSymbol(sourceProp),
                    RecursionFlags.Both, reportErrors, null, intersectionState);
            if (related == Ternary.False)
            {
                if (reportErrors)
                    ReportError(Diagnostic.Types_of_property_0_are_incompatible, c.SymbolToString(targetProp));
                return Ternary.False;
            }
            // When checking for comparability, be more lenient with optional properties.
            if (!skipOptional && (sourceProp.Flags & SymbolFlags.Optional) != 0 && (targetProp.Flags & SymbolFlags.ClassMember) != 0 && (targetProp.Flags & SymbolFlags.Optional) == 0)
            {
                // TypeScript 1.0 spec (April 2014): 3.8.3
                // S is a subtype of a type T, and T is a supertype of S if ...
                // S' and T are object types and, for each member M in T..
                // M is a property and S' contains a property N where
                // if M is a required property, N is also a required property
                // (M - property in T)
                // (N - property in S)
                if (reportErrors)
                    ReportError(Diagnostic.Property_0_is_optional_in_type_1_but_required_in_type_2, c.SymbolToString(targetProp), c.TypeToString(source), c.TypeToString(target));
                return Ternary.False;
            }
            return related;
        }

        private Ternary IsPropertySymbolTypeRelated(Symbol sourceProp, Symbol targetProp, Func<Symbol, Type> getTypeOfSourceProperty, bool reportErrors, IntersectionState intersectionState)
        {
            var targetIsOptional = c.strictNullChecks && (c.GetCheckFlags(targetProp) & CheckFlags.Partial) != 0;
            var effectiveTarget = c.AddOptionalityEx(c.GetNonMissingTypeOfSymbol(targetProp), false, targetIsOptional);
            // source could resolve to `any` and that's not related to `unknown` target under strict subtype relation
            if ((effectiveTarget.Flags & (relation.Kind == RelationKind.StrictSubtype ? TypeFlags.Any : TypeFlags.AnyOrUnknown)) != 0)
                return Ternary.True;
            var effectiveSource = getTypeOfSourceProperty(sourceProp);
            return IsRelatedToEx(effectiveSource, effectiveTarget, RecursionFlags.Both, reportErrors, null, intersectionState);
        }

        private void ReportUnmatchedProperty(Type source, Type target, Symbol unmatchedProperty, bool requireOptionalProperties)
        {
            // give specific error in case where private names have the same description
            if (unmatchedProperty.ValueDeclaration?.Name() is { } valueDeclarationName && IsPrivateIdentifier(valueDeclarationName) &&
                source.Symbol is not null && (source.Symbol.Flags & SymbolFlags.Class) != 0)
            {
                var privateIdentifierDescription = valueDeclarationName.Text;
                var symbolTableKey = Binder.GetSymbolNameForPrivateIdentifier(source.Symbol, privateIdentifierDescription);
                if (c.GetPropertyOfType(source, symbolTableKey) is not null)
                {
                    ReportError(Diagnostic.Property_0_in_type_1_refers_to_a_different_member_that_cannot_be_accessed_from_within_type_2, privateIdentifierDescription,
                        c.SymbolToString(source.Symbol), c.SymbolToString(target.Symbol!));
                    return;
                }
            }
            var props = c.GetUnmatchedProperties(source, target, requireOptionalProperties, false);
            if (props.Count == 1)
            {
                var (sourceType, targetType) = c.GetTypeNamesForErrorDisplay(source, target);
                var propName = c.SymbolToString(unmatchedProperty);
                ReportError(Diagnostic.Property_0_is_missing_in_type_1_but_required_in_type_2, propName, sourceType, targetType);
                if (unmatchedProperty.Declarations is { Count: > 0 } declarations)
                    relatedInfo = [.. relatedInfo ?? [], NewDiagnosticForNode(declarations[0], Diagnostic.X_0_is_declared_here, propName)];
            }
            else if (TryElaborateArrayLikeErrors(source, target, false))
            {
                var (sourceType, targetType) = c.GetTypeNamesForErrorDisplay(source, target);
                if (props.Count > 5)
                {
                    var propNames = string.Join(", ", props.Take(4).Select(c.SymbolToString));
                    ReportError(Diagnostic.Type_0_is_missing_the_following_properties_from_type_1_Colon_2_and_3_more, sourceType, targetType, propNames, props.Count - 4);
                }
                else
                {
                    var propNames = string.Join(", ", props.Select(c.SymbolToString));
                    ReportError(Diagnostic.Type_0_is_missing_the_following_properties_from_type_1_Colon_2, sourceType, targetType, propNames);
                }
            }
        }

        private bool TryElaborateArrayLikeErrors(Type source, Type target, bool reportErrors)
        {
            // The spec for elaboration is:
            // - If the source is a readonly tuple and the target is a mutable array or tuple, elaborate on mutability and skip property elaborations.
            // - If the source is a tuple then skip property elaborations if the target is an array or tuple.
            // - If the source is a readonly array and the target is a mutable array or tuple, elaborate on mutability and skip property elaborations.
            // - If the source an array then skip property elaborations if the target is a tuple.
            if (IsTupleType(source))
            {
                if (source.TargetTupleType().Readonly && c.IsMutableArrayOrTuple(target))
                {
                    if (reportErrors)
                        ReportError(Diagnostic.The_type_0_is_readonly_and_cannot_be_assigned_to_the_mutable_type_1, c.TypeToString(source), c.TypeToString(target));
                    return false;
                }
                return c.IsArrayOrTupleType(target);
            }
            if (c.IsReadonlyArrayType(source) && c.IsMutableArrayOrTuple(target))
            {
                if (reportErrors)
                    ReportError(Diagnostic.The_type_0_is_readonly_and_cannot_be_assigned_to_the_mutable_type_1, c.TypeToString(source), c.TypeToString(target));
                return false;
            }
            if (IsTupleType(target))
                return c.IsArrayType(source);
            return true;
        }

        private void TryElaborateErrorsForPrimitivesAndObjects(Type source, Type target)
        {
            if (source == c.globalStringType && target == c.StringType ||
                source == c.globalNumberType && target == c.NumberType ||
                source == c.globalBooleanType && target == c.BooleanType ||
                source == c.getGlobalESSymbolType() && target == c.EsSymbolType)
                ReportError(Diagnostic.X_0_is_a_primitive_but_1_is_a_wrapper_object_Prefer_using_0_when_possible, c.TypeToString(target), c.TypeToString(source));
        }

        private Ternary PropertiesIdenticalTo(Type source, Type target, HashSet<string>? excludedProperties)
        {
            if ((source.Flags & TypeFlags.Object) == 0 || (target.Flags & TypeFlags.Object) == 0)
                return Ternary.False;
            var sourceProperties = ExcludeProperties(c.GetPropertiesOfObjectType(source), excludedProperties);
            var targetProperties = ExcludeProperties(c.GetPropertiesOfObjectType(target), excludedProperties);
            if (sourceProperties.Count != targetProperties.Count)
                return Ternary.False;
            var result = Ternary.True;
            foreach (var sourceProp in sourceProperties)
            {
                var targetProp = c.GetPropertyOfObjectType(target, sourceProp.Name);
                if (targetProp is null || relation.PreserveMethodKinds &&
                    ((sourceProp.Flags ^ targetProp.Flags) & SymbolFlags.Method) != 0)
                    return Ternary.False;
                var related = c.CompareProperties(sourceProp, targetProp, IsRelatedToSimple);
                if (related == Ternary.False)
                    return Ternary.False;
                result &= related;
            }
            return result;
        }

        private Ternary SignaturesRelatedTo(Type source, Type target, SignatureKind kind, bool reportErrors, IntersectionState intersectionState)
        {
            if (relation.Kind == RelationKind.Identity)
                return SignaturesIdenticalTo(source, target, kind);
            // With respect to signatures, the anyFunctionType wildcard is a subtype of every other function type.
            if (source == c.anyFunctionType)
                return Ternary.True;
            if (target == c.anyFunctionType)
                return Ternary.False;
            var sourceSignatures = c.GetSignaturesOfType(source, kind);
            var targetSignatures = c.GetSignaturesOfType(target, kind);
            if (kind == SignatureKind.Construct && sourceSignatures.Count != 0 && targetSignatures.Count != 0)
            {
                var sourceIsAbstract = (sourceSignatures[0].Flags & SignatureFlags.Abstract) != 0;
                var targetIsAbstract = (targetSignatures[0].Flags & SignatureFlags.Abstract) != 0;
                if (sourceIsAbstract && !targetIsAbstract)
                {
                    // An abstract constructor type is not assignable to a non-abstract constructor type
                    // as it would otherwise be possible to new an abstract class. Note that the assignability
                    // check we perform for an extends clause excludes construct signatures from the target,
                    // so this check never proceeds.
                    if (reportErrors)
                        ReportError(Diagnostic.Cannot_assign_an_abstract_constructor_type_to_a_non_abstract_constructor_type);
                    return Ternary.False;
                }
                if (!ConstructorVisibilitiesAreCompatible(sourceSignatures[0], targetSignatures[0], reportErrors))
                    return Ternary.False;
            }
            var result = Ternary.True;
            if ((source.ObjectFlags & ObjectFlags.Instantiated) != 0 && (target.ObjectFlags & ObjectFlags.Instantiated) != 0 && source.Symbol == target.Symbol ||
                (source.ObjectFlags & ObjectFlags.Reference) != 0 && (target.ObjectFlags & ObjectFlags.Reference) != 0 && source.Target() == target.Target())
            {
                // We have instantiations of the same anonymous type (which typically will be the type of a
                // method). Simply do a pairwise comparison of the signatures in the two signature lists instead
                // of the much more expensive N * M comparison matrix we explore below. We erase type parameters
                // as they are known to always be the same.
                for (var i = 0; i < targetSignatures.Count; i++)
                {
                    var related = SignatureRelatedTo(sourceSignatures[i], targetSignatures[i], true, reportErrors, intersectionState);
                    if (related == Ternary.False)
                        return Ternary.False;
                    result &= related;
                }
            }
            else if (sourceSignatures.Count == 1 && targetSignatures.Count == 1)
            {
                // For simple functions (functions with a single signature) we only erase type parameters for
                // the comparable relation. Otherwise, if the source signature is generic, we instantiate it
                // in the context of the target signature before checking the relationship. Ideally we'd do
                // this regardless of the number of signatures, but the potential costs are prohibitive due
                // to the quadratic nature of the logic below.
                var eraseGenerics = relation == c.comparableRelation;
                result = SignatureRelatedTo(sourceSignatures[0], targetSignatures[0], eraseGenerics, reportErrors, intersectionState);
            }
            else
            {
                foreach (var t in targetSignatures)
                {
                    var saveErrorState = GetErrorState();
                    // Only elaborate errors from the first failure
                    var shouldElaborateErrors = reportErrors;
                    var matched = false;
                    foreach (var s in sourceSignatures)
                    {
                        var related = SignatureRelatedTo(s, t, true, shouldElaborateErrors, intersectionState);
                        if (related != Ternary.False)
                        {
                            result &= related;
                            RestoreErrorState(saveErrorState);
                            matched = true;
                            break;
                        }
                        shouldElaborateErrors = false;
                    }
                    if (matched)
                        continue;
                    if (shouldElaborateErrors)
                        ReportError(Diagnostic.Type_0_provides_no_match_for_the_signature_1, c.TypeToString(source), c.SignatureToString(t));
                    return Ternary.False;
                }
            }
            return result;
        }

        private bool ConstructorVisibilitiesAreCompatible(Signature sourceSignature, Signature targetSignature, bool reportErrors)
        {
            if (sourceSignature.Declaration is null || targetSignature.Declaration is null)
                return true;
            var sourceAccessibility = sourceSignature.Declaration.ModifierFlags() & ModifierFlags.NonPublicAccessibilityModifier;
            var targetAccessibility = targetSignature.Declaration.ModifierFlags() & ModifierFlags.NonPublicAccessibilityModifier;
            // A public, protected and private signature is assignable to a private signature.
            if (targetAccessibility == ModifierFlags.Private)
                return true;
            // A public and protected signature is assignable to a protected signature.
            if (targetAccessibility == ModifierFlags.Protected && sourceAccessibility != ModifierFlags.Private)
                return true;
            // Only a public signature is assignable to public signature.
            if (targetAccessibility != ModifierFlags.Protected && sourceAccessibility == 0)
                return true;
            if (reportErrors)
                ReportError(Diagnostic.Cannot_assign_a_0_constructor_type_to_a_1_constructor_type, VisibilityToString(sourceAccessibility), VisibilityToString(targetAccessibility));
            return false;
        }

        // See signatureAssignableTo, compareSignaturesIdentical
        private Ternary SignatureRelatedTo(Signature source, Signature target, bool erase, bool reportErrors, IntersectionState intersectionState)
        {
            var checkMode = SignatureCheckMode.None;
            if (relation == c.subtypeRelation)
                checkMode = SignatureCheckMode.StrictTopSignature;
            else if (relation.Kind == RelationKind.StrictSubtype)
                checkMode = SignatureCheckMode.StrictTopSignature | SignatureCheckMode.StrictArity;
            // Erasing makes a type parameter `any`. A relation that takes `any` for nothing infers the source's
            // type arguments instead, as for a function with one signature.
            if (erase && relation.AllowAnySource)
            {
                source = c.GetErasedSignature(source);
                target = c.GetErasedSignature(target);
            }
            return c.CompareSignaturesRelated(source, target, checkMode, reportErrors, ReportError,
                (s, t, report) => IsRelatedToEx(s, t, RecursionFlags.Both, report, null, intersectionState), c.ReportUnreliableMapper,
                relation.StrictParameter);
        }

        private Ternary SignaturesIdenticalTo(Type source, Type target, SignatureKind kind)
        {
            var sourceSignatures = c.GetSignaturesOfType(source, kind);
            var targetSignatures = c.GetSignaturesOfType(target, kind);
            if (sourceSignatures.Count != targetSignatures.Count)
                return Ternary.False;
            var result = Ternary.True;
            for (var i = 0; i < sourceSignatures.Count; i++)
            {
                var related = c.CompareSignaturesIdentical(sourceSignatures[i], targetSignatures[i], false, false, false, IsRelatedToSimple);
                if (related == Ternary.False)
                    return Ternary.False;
                result &= related;
            }
            return result;
        }

        private Ternary IndexSignaturesRelatedTo(Type source, Type target, bool sourceIsPrimitive, bool reportErrors, IntersectionState intersectionState)
        {
            if (relation.Kind == RelationKind.Identity)
                return IndexSignaturesIdenticalTo(source, target);
            var indexInfos = c.GetIndexInfosOfType(target);
            var targetHasStringIndex = indexInfos.Any(info => info.KeyType == c.StringType);
            var result = indexInfos.Count != 0 && relation.RelateDictionary is { } relate ? relate(this, source, target) : Ternary.True;
            if (result == Ternary.False)
                return result;
            foreach (var targetInfo in indexInfos)
            {
                Ternary related;
                if (relation.Kind != RelationKind.StrictSubtype && !sourceIsPrimitive && targetHasStringIndex && (targetInfo.ValueType.Flags & TypeFlags.Any) != 0)
                    related = Ternary.True;
                else if (c.IsGenericMappedType(source) && targetHasStringIndex)
                    related = IsRelatedTo(c.GetTemplateTypeFromMappedType(source), targetInfo.ValueType, RecursionFlags.Both, reportErrors);
                else
                    related = TypeRelatedToIndexInfo(source, targetInfo, reportErrors, intersectionState);
                if (related == Ternary.False)
                    return Ternary.False;
                result &= related;
            }
            return result;
        }

        private Ternary TypeRelatedToIndexInfo(Type source, IndexInfo targetInfo, bool reportErrors, IntersectionState intersectionState)
        {
            var sourceInfo = c.GetApplicableIndexInfo(source, targetInfo.KeyType);
            if (sourceInfo is not null)
                return IndexInfoRelatedTo(sourceInfo, targetInfo, reportErrors, intersectionState);
            // Intersection constituents are never considered to have an inferred index signature. Also, in the strict subtype relation,
            // only fresh object literals are considered to have inferred index signatures. This ensures { [x: string]: xxx } <: {} but
            // not vice-versa. Without this rule, those types would be mutual strict subtypes.
            if ((intersectionState & IntersectionState.Source) == 0 && (relation.Kind != RelationKind.StrictSubtype || (source.ObjectFlags & ObjectFlags.FreshLiteral) != 0) &&
                c.IsObjectTypeWithInferableIndex(source))
                return MembersRelatedToIndexInfo(source, targetInfo, reportErrors, intersectionState);
            if (reportErrors)
                ReportError(Diagnostic.Index_signature_for_type_0_is_missing_in_type_1, c.TypeToString(targetInfo.KeyType), c.TypeToString(source));
            return Ternary.False;
        }

        private Ternary MembersRelatedToIndexInfo(Type source, IndexInfo targetInfo, bool reportErrors, IntersectionState intersectionState)
        {
            var result = Ternary.True;
            var keyType = targetInfo.KeyType;
            IReadOnlyList<Symbol> props = (source.Flags & TypeFlags.Intersection) != 0 ? c.GetPropertiesOfUnionOrIntersectionType(source) : c.GetPropertiesOfObjectType(source);
            foreach (var prop in props)
            {
                // Skip over ignored JSX and symbol-named members
                if (IsIgnoredJsxProperty(source, prop))
                    continue;
                if (c.IsApplicableIndexType(c.GetLiteralTypeFromProperty(prop, TypeFlags.StringOrNumberLiteralOrUnique, false), keyType))
                {
                    var propType = c.GetNonMissingTypeOfSymbol(prop);
                    var t = c.exactOptionalPropertyTypes || (propType.Flags & TypeFlags.Undefined) != 0 || keyType == c.NumberType || (prop.Flags & SymbolFlags.Optional) == 0
                        ? propType
                        : c.GetTypeWithFacts(propType, TypeFacts.NEUndefined);
                    var related = IsRelatedToEx(t, targetInfo.ValueType, RecursionFlags.Both, reportErrors, null, intersectionState);
                    if (related == Ternary.False)
                    {
                        if (reportErrors)
                            ReportError(Diagnostic.Property_0_is_incompatible_with_index_signature, c.SymbolToString(prop));
                        return Ternary.False;
                    }
                    result &= related;
                }
            }
            foreach (var info in c.GetIndexInfosOfType(source))
            {
                if (c.IsApplicableIndexType(info.KeyType, keyType))
                {
                    var related = IndexInfoRelatedTo(info, targetInfo, reportErrors, intersectionState);
                    if (related == Ternary.False)
                        return Ternary.False;
                    result &= related;
                }
            }
            return result;
        }

        private Ternary IndexInfoRelatedTo(IndexInfo sourceInfo, IndexInfo targetInfo, bool reportErrors, IntersectionState intersectionState)
        {
            var related = IsRelatedToEx(sourceInfo.ValueType, targetInfo.ValueType, RecursionFlags.Both, reportErrors, null, intersectionState);
            if (related != Ternary.False && relation.CheckWrites && !targetInfo.IsReadonly)
                related &= IsRelatedToEx(targetInfo.ValueType, sourceInfo.ValueType, RecursionFlags.Both, reportErrors, null, intersectionState);
            if (related == Ternary.False && reportErrors)
            {
                if (sourceInfo.KeyType == targetInfo.KeyType)
                    ReportError(Diagnostic.X_0_index_signatures_are_incompatible, c.TypeToString(sourceInfo.KeyType));
                else
                    ReportError(Diagnostic.X_0_and_1_index_signatures_are_incompatible, c.TypeToString(sourceInfo.KeyType), c.TypeToString(targetInfo.KeyType));
            }
            return related;
        }

        private Ternary IndexSignaturesIdenticalTo(Type source, Type target)
        {
            var sourceInfos = c.GetIndexInfosOfType(source);
            var targetInfos = c.GetIndexInfosOfType(target);
            if (sourceInfos.Count != targetInfos.Count)
                return Ternary.False;
            foreach (var targetInfo in targetInfos)
            {
                var sourceInfo = c.GetIndexInfoOfType(source, targetInfo.KeyType);
                if (!(sourceInfo is not null && IsRelatedTo(sourceInfo.ValueType, targetInfo.ValueType, RecursionFlags.Both, false) != Ternary.False && sourceInfo.IsReadonly == targetInfo.IsReadonly))
                    return Ternary.False;
            }
            return Ternary.True;
        }

        private void ReportErrorResults(Type originalSource, Type originalTarget, Type source, Type target, Diagnostic? headMessage)
        {
            var sourceHasBase = c.GetSingleBaseForNonAugmentingSubtype(originalSource) is not null;
            var targetHasBase = c.GetSingleBaseForNonAugmentingSubtype(originalTarget) is not null;
            if (originalSource.Alias is not null || sourceHasBase)
                source = originalSource;
            if (originalTarget.Alias is not null || targetHasBase)
                target = originalTarget;
            if ((source.Flags & TypeFlags.Object) != 0 && (target.Flags & TypeFlags.Object) != 0)
                TryElaborateArrayLikeErrors(source, target, true);
            if ((source.Flags & TypeFlags.Object) != 0 && (target.Flags & TypeFlags.Primitive) != 0)
            {
                TryElaborateErrorsForPrimitivesAndObjects(source, target);
            }
            else if (source.Symbol is not null && (source.Flags & TypeFlags.Object) != 0 && c.globalObjectType == source)
            {
                ReportError(Diagnostic.The_Object_type_is_assignable_to_very_few_other_types_Did_you_mean_to_use_the_any_type_instead);
            }
            // JsxAttributes against an intersection with IntrinsicAttributes: JSX is not translated.
            else if ((originalTarget.Flags & TypeFlags.Intersection) != 0 && (originalTarget.ObjectFlags & ObjectFlags.IsNeverIntersection) != 0)
            {
                var message = Diagnostic.The_intersection_0_was_reduced_to_never_because_property_1_has_conflicting_types_in_some_constituents;
                var prop = c.GetPropertiesOfUnionOrIntersectionType(originalTarget).FirstOrDefault(c.IsDiscriminantWithNeverType);
                if (prop is null)
                {
                    message = Diagnostic.The_intersection_0_was_reduced_to_never_because_property_1_exists_in_multiple_constituents_and_is_private_in_some;
                    prop = c.GetPropertiesOfUnionOrIntersectionType(originalTarget).FirstOrDefault(c.IsConflictingPrivateProperty);
                }
                if (prop is not null)
                    ReportError(message, c.TypeToStringEx(originalTarget, null, TypeFormatFlags.NoTypeReduction), c.SymbolToString(prop));
            }
            ReportRelationError(headMessage, source, target);
            if ((source.Flags & TypeFlags.TypeParameter) != 0 && source.Symbol is { Declarations.Count: > 0 } && c.GetConstraintOfType(source) is null)
            {
                var syntheticParam = c.CloneTypeParameter(source);
                syntheticParam.AsTypeParameter().Constraint = c.InstantiateType(target, new SimpleTypeMapper(source, syntheticParam));
                if (c.HasNonCircularBaseConstraint(syntheticParam))
                {
                    var targetConstraintString = c.TypeToString(target);
                    relatedInfo = [.. relatedInfo ?? [], NewDiagnosticForNode(source.Symbol.Declarations[0], Diagnostic.This_type_parameter_might_need_an_extends_0_constraint, targetConstraintString)];
                }
            }
        }

        private void ReportRelationError(Diagnostic? message, Type source, Type target)
        {
            var (sourceType, targetType) = c.GetTypeNamesForErrorDisplay(source, target);
            var generalizedSource = source;
            var generalizedSourceType = sourceType;
            // Don't generalize on 'never' - we really want the original type
            // to be displayed for use-cases like 'assertNever'.
            if ((target.Flags & TypeFlags.Never) == 0 && IsLiteralType(source) && !c.TypeCouldHaveTopLevelSingletonTypes(target))
            {
                generalizedSource = c.GetBaseTypeOfLiteralType(source);
                generalizedSourceType = c.GetTypeNameForErrorDisplay(generalizedSource);
            }
            // If `target` is of indexed access type (and `source` it is not), we use the object type of `target` for better error reporting
            var targetFlags = (target.Flags & TypeFlags.IndexedAccess) != 0 && (source.Flags & TypeFlags.IndexedAccess) == 0
                ? target.AsIndexedAccessType().ObjectType.Flags
                : target.Flags;
            if ((targetFlags & TypeFlags.TypeParameter) != 0 && target != c.markerSuperTypeForCheck && target != c.markerSubTypeForCheck)
            {
                var constraint = c.GetBaseConstraintOfType(target);
                if (IsDistributedTypeParameter(target) && c.IsTypeAssignableTo(generalizedSource, target.AsTypeParameter().Constraint!))
                {
                    ReportError(Diagnostic.X_0_is_only_assignable_to_the_non_distributed_1_but_1_has_been_distributed_here, generalizedSourceType, targetType);
                }
                else if (constraint is not null && c.IsTypeAssignableTo(generalizedSource, constraint))
                {
                    ReportError(Diagnostic.X_0_is_assignable_to_the_constraint_of_type_1_but_1_could_be_instantiated_with_a_different_subtype_of_constraint_2, generalizedSourceType, targetType, c.TypeToString(constraint));
                }
                else if (constraint is not null && c.IsTypeAssignableTo(source, constraint))
                {
                    ReportError(Diagnostic.X_0_is_assignable_to_the_constraint_of_type_1_but_1_could_be_instantiated_with_a_different_subtype_of_constraint_2, sourceType, targetType, c.TypeToString(constraint));
                }
                else
                {
                    errorChain = null; // Only report this error once
                    ReportError(Diagnostic.X_0_could_be_instantiated_with_an_arbitrary_type_which_could_be_unrelated_to_1, targetType, generalizedSourceType);
                }
            }
            if (message is null)
            {
                if (relation == c.comparableRelation)
                {
                    message = Diagnostic.Type_0_is_not_comparable_to_type_1;
                }
                else if (sourceType == targetType)
                {
                    message = Diagnostic.Type_0_is_not_assignable_to_type_1_Two_different_types_with_this_name_exist_but_they_are_unrelated;
                }
                else if (c.exactOptionalPropertyTypes && c.GetExactOptionalUnassignableProperties(source, target).Count != 0)
                {
                    message = Diagnostic.Type_0_is_not_assignable_to_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_types_of_the_target_s_properties;
                }
                else
                {
                    if ((source.Flags & TypeFlags.StringLiteral) != 0 && (target.Flags & TypeFlags.Union) != 0)
                    {
                        var suggestedType = GetSuggestedTypeForNonexistentStringLiteralType(source, target);
                        if (suggestedType is not null)
                        {
                            ReportError(Diagnostic.Type_0_is_not_assignable_to_type_1_Did_you_mean_2, generalizedSourceType, targetType, c.TypeToString(suggestedType));
                            return;
                        }
                    }
                    message = Diagnostic.Type_0_is_not_assignable_to_type_1;
                }
            }
            else if (message == Diagnostic.Argument_of_type_0_is_not_assignable_to_parameter_of_type_1 && c.exactOptionalPropertyTypes && c.GetExactOptionalUnassignableProperties(source, target).Count > 0)
            {
                message = Diagnostic.Argument_of_type_0_is_not_assignable_to_parameter_of_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_types_of_the_target_s_properties;
            }
            var chainMessage = GetChainMessage(0);
            // Suppress if next message is an excess property error
            if (chainMessage == Diagnostic.Object_literal_may_only_specify_known_properties_and_0_does_not_exist_in_type_1 ||
                chainMessage == Diagnostic.Object_literal_may_only_specify_known_properties_but_0_does_not_exist_in_type_1_Did_you_mean_to_write_2)
                return;
            // Suppress if next message is an excessive complexity/stack depth message for source and target or a readonly
            // vs. mutable error for source and target
            if (chainMessage == Diagnostic.Excessive_complexity_comparing_types_0_and_1 ||
                chainMessage == Diagnostic.The_type_0_is_readonly_and_cannot_be_assigned_to_the_mutable_type_1)
            {
                if (ChainArgsMatch(generalizedSourceType, targetType))
                    return;
            }
            // Suppress if next message is a missing property message for source and target and we're not
            // reporting on conversion or interface implementation
            else if (chainMessage == Diagnostic.Property_0_is_missing_in_type_1_but_required_in_type_2)
            {
                if (!IsConversionOrInterfaceImplementationMessage(message) && ChainArgsMatch(null, generalizedSourceType, targetType))
                    return;
            }
            // Suppress if next message is a missing property message for source and target and we're not
            // reporting on conversion or interface implementation
            else if (chainMessage == Diagnostic.Type_0_is_missing_the_following_properties_from_type_1_Colon_2_and_3_more ||
                chainMessage == Diagnostic.Type_0_is_missing_the_following_properties_from_type_1_Colon_2)
            {
                if (!IsConversionOrInterfaceImplementationMessage(message) && ChainArgsMatch(generalizedSourceType, targetType))
                    return;
            }
            ReportError(message, generalizedSourceType, targetType);
        }

        internal void ReportError(Diagnostic message, params object?[] args)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (message == Diagnostic.Types_of_property_0_are_incompatible)
            {
                // Suppress if next message is an excess property error
                var chain0 = GetChainMessage(0);
                if (chain0 == Diagnostic.Object_literal_may_only_specify_known_properties_and_0_does_not_exist_in_type_1 ||
                    chain0 == Diagnostic.Object_literal_may_only_specify_known_properties_but_0_does_not_exist_in_type_1_Did_you_mean_to_write_2)
                    return;
                // Transform a property incompatibility message for property 'x' followed by some elaboration message
                // followed by a signature return type incompatibility message into a single return type incompatibility
                // message for 'x()' or 'x(...)'
                var arg = "";
                var chain1 = GetChainMessage(1);
                if (chain1 == Diagnostic.Call_signatures_with_no_arguments_have_incompatible_return_types_0_and_1)
                    arg = GetPropertyNameArg(args[0]) + "()";
                else if (chain1 == Diagnostic.Construct_signatures_with_no_arguments_have_incompatible_return_types_0_and_1)
                    arg = "new " + GetPropertyNameArg(args[0]) + "()";
                else if (chain1 == Diagnostic.Call_signature_return_types_0_and_1_are_incompatible)
                    arg = GetPropertyNameArg(args[0]) + "(...)";
                else if (chain1 == Diagnostic.Construct_signature_return_types_0_and_1_are_incompatible)
                    arg = "new " + GetPropertyNameArg(args[0]) + "(...)";
                if (arg != "")
                {
                    message = Diagnostic.The_types_returned_by_0_are_incompatible_between_these_types;
                    args[0] = arg;
                    errorChain = errorChain!.Next!.Next;
                }
                // Transform a property incompatibility message for property 'x' followed by some elaboration message
                // followed by a property incompatibility message for property 'y' into a single property incompatibility
                // message for 'x.y'
                chain1 = GetChainMessage(1);
                if (chain1 == Diagnostic.Types_of_property_0_are_incompatible ||
                    chain1 == Diagnostic.The_types_of_0_are_incompatible_between_these_types ||
                    chain1 == Diagnostic.The_types_returned_by_0_are_incompatible_between_these_types)
                {
                    var head = GetPropertyNameArg(args[0]);
                    var tail = GetPropertyNameArg(errorChain!.Next!.Args[0]);
                    var dotted = AddToDottedName(head, tail);
                    errorChain = errorChain.Next.Next;
                    if (message == Diagnostic.Types_of_property_0_are_incompatible)
                        message = Diagnostic.The_types_of_0_are_incompatible_between_these_types;
                    ReportError(message, dotted);
                    return;
                }
            }
            errorChain = new ErrorChain(errorChain, message, args);
        }

        private Diagnostic? GetChainMessage(int index)
        {
            var e = errorChain;
            while (true)
            {
                if (e is null)
                    return null;
                if (index == 0)
                    return e.Message;
                e = e.Next;
                index--;
            }
        }

        // Return true if the arguments of the first entry on the error chain match the
        // given arguments (where nil acts as a wildcard).
        private bool ChainArgsMatch(params object?[] args)
        {
            for (var i = 0; i < args.Length; i++)
            {
                if (args[i] is not null && !Equals(args[i], errorChain!.Args[i]))
                    return false;
            }
            return true;
        }
    }
}
