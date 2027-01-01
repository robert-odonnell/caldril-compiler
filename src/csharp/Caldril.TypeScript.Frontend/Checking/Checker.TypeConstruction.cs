// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go: newType,
// newIntrinsicType, newIntrinsicTypeEx, createWideningType, createUnknownUnionType,
// newLiteralType, newUniqueESSymbolType, newObjectType, newAnonymousType, tryCreateTypeReference,
// createTypeReference, createTypeReferenceEx, createDeferredTypeReference, cloneTypeReference,
// setStructuredTypeMembers, setStructuredTypeSignatures, newTypeParameter,
// getPropagatingFlagsOfTypes, newUnionType, newIntersectionType, newIndexedAccessType,
// newIndexType, newTemplateLiteralType, newStringMappingType, newConditionalType,
// newSubstitutionType, newSignature, newIndexInfo, getRegularTypeOfLiteralType,
// getFreshTypeOfLiteralType, isFreshLiteralType, getStringLiteralType, getNumberLiteralType,
// getBigIntLiteralType, getEnumLiteralType, isLiteralType, isNeitherUnitTypeNorNever,
// isUnitType, isUnitLikeType, extractUnitType, getBaseTypeOfLiteralType,
// getBaseTypeOfLiteralTypeForComparison, getBaseTypeOfEnumLikeType,
// getBaseTypeOfLiteralTypeUnion, getWidenedLiteralType, getWidenedUniqueESSymbolType,
// getWidenedLiteralLikeTypeForContextualType, isLiteralOfContextualType, mapTypeWithAlias,
// mapType, mapTypeEx, getUnionOrIntersectionType, getUnionType, getUnionTypeEx,
// getUnionTypeWorker, getUnionTypeFromSortedList, addTypesToUnion, addNamedUnions,
// removeRedundantLiteralTypes, removeStringLiteralsMatchedByTemplateLiterals,
// removeConstrainedTypeVariables, removeSubtypes, intersectTypes, getIntersectionType,
// getIntersectionTypeEx, isUnionWithUndefined, isUnionWithNull, isIntersectionType,
// isPrimitiveUnion, isNotUndefinedType, isNotNullType, addTypesToIntersection,
// addTypeToIntersection, removeRedundantSupertypes, extractRedundantTemplateLiterals,
// intersectUnionsOfPrimitiveTypes, eachUnionContains, unionContainsType,
// getCrossProductIntersections, getConstituentCount, getConstituentCountOfTypes, filterTypes,
// IsEmptyAnonymousObjectType, isEmptyResolvedType, isEmptyObjectType,
// isPatternLiteralPlaceholderType, isPatternLiteralType, isGenericStringLikeType, forEachType,
// someType, everyType, someContainedType, everyContainedType, filterType, removeType,
// containsType, insertType, countTypes, isErrorType, checkCrossProductUnion,
// getCrossProductUnionSize, getTypeListKey, getAliasKey, getUnionKey, getIntersectionKey,
// getTupleKey, getTypeAliasInstantiationKey, getTypeInstantiationKey, getIndexedAccessKey.
// From tsc/internal/checker/utilities.go: compareSymbolsWorker, compareNodes, CompareTypes,
// getSortOrderFlags, compareTypeNames, getTypeNameSymbol, compareTupleTypes,
// compareElementLabels, compareTypeLists, compareTypeMappers, comparableMapperKind.
// Also ported: upstream 298282deda "Enum.A & \"a\" should be Enum.A and not never" (#65658) —
// getMatchingNonEnumLiteral, addTypeToIntersection, eachUnionContains, orderedSet.replace (inlined).
// Also ported: upstream ce2c30e3a5 "Fix discriminant maps for enums and literals with the same value"
// (#65914) — getDiscriminantTypeForLiteralType.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The xxh3 cache keys become strings of type ids, symbol ids and
// separators with the same structure. The temporary type sets become ordinary lists.

using System.Globalization;
using System.Text;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private T NewType<T>(T t, TypeFlags flags, ObjectFlags objectFlags) where T : Type
    {
        TypeCount++;
        t.Flags = flags;
        t.ObjectFlags = objectFlags & ~(ObjectFlags.CouldContainTypeVariablesComputed | ObjectFlags.CouldContainTypeVariables | ObjectFlags.MembersResolved);
        t.Id = TypeCount;
        t.Checker = this;
        return t;
    }

    private IntrinsicType NewIntrinsicType(TypeFlags flags, string intrinsicName) => NewIntrinsicTypeEx(flags, intrinsicName, ObjectFlags.None);

    private IntrinsicType NewIntrinsicTypeEx(TypeFlags flags, string intrinsicName, ObjectFlags objectFlags) =>
        NewType(new IntrinsicType { IntrinsicName = intrinsicName }, flags, objectFlags);

    private Type CreateWideningType(Type nonWideningType)
    {
        if (strictNullChecks)
            return nonWideningType;
        var t = NewIntrinsicType(nonWideningType.Flags, nonWideningType.AsIntrinsicType().IntrinsicName);
        t.ObjectFlags |= ObjectFlags.ContainsWideningType;
        return t;
    }

    private Type CreateUnknownUnionType() =>
        strictNullChecks ? GetUnionType([UndefinedType, NullType, unknownEmptyObjectType]) : UnknownType;

    private LiteralType NewLiteralType(TypeFlags flags, object? value, Type? regularType)
    {
        var data = new LiteralType { Value = value };
        var t = NewType(data, flags, ObjectFlags.None);
        data.RegularType = regularType ?? t;
        return t;
    }

    private UniqueESSymbolType NewUniqueESSymbolType(Symbol symbol, string name)
    {
        var t = NewType(new UniqueESSymbolType { Name = name }, TypeFlags.UniqueESSymbol, ObjectFlags.None);
        t.Symbol = symbol;
        return t;
    }

    private Type NewObjectType(ObjectFlags objectFlags, Symbol? symbol)
    {
        Type t;
        if ((objectFlags & ObjectFlags.ClassOrInterface) != 0)
            t = new InterfaceType();
        else if ((objectFlags & ObjectFlags.Tuple) != 0)
            t = new TupleType();
        else if ((objectFlags & ObjectFlags.Reference) != 0)
            t = new TypeReference();
        else if ((objectFlags & ObjectFlags.Mapped) != 0)
            t = new MappedType();
        else if ((objectFlags & ObjectFlags.ReverseMapped) != 0)
            t = new ReverseMappedType();
        else if ((objectFlags & ObjectFlags.EvolvingArray) != 0)
            t = new EvolvingArrayType();
        else if ((objectFlags & ObjectFlags.InstantiationExpressionType) != 0)
            t = new InstantiationExpressionType();
        else if ((objectFlags & ObjectFlags.Anonymous) != 0)
            t = new ObjectType();
        else
            throw new InvalidOperationException("Unhandled case in newObjectType");
        NewType(t, TypeFlags.Object, objectFlags);
        t.Symbol = symbol;
        return t;
    }

    internal Type NewAnonymousType(Symbol? symbol, SymbolTable? members, List<Signature>? callSignatures, List<Signature>? constructSignatures, List<IndexInfo>? indexInfos)
    {
        var t = NewObjectType(ObjectFlags.Anonymous, symbol);
        SetStructuredTypeMembers(t, members, callSignatures, constructSignatures, indexInfos);
        return t;
    }

    private Type TryCreateTypeReference(Type target, List<Type> typeArguments)
    {
        if (typeArguments.Count != 0 && target == emptyGenericType)
            return UnknownType;
        return CreateTypeReference(target, typeArguments);
    }

    internal Type CreateTypeReference(Type target, List<Type>? typeArguments) => CreateTypeReferenceEx(target, typeArguments ?? [], ObjectFlags.None);

    private Type CreateTypeReferenceEx(Type target, List<Type> typeArguments, ObjectFlags objectFlags)
    {
        var id = GetTypeListKey(typeArguments);
        var intf = (ObjectType)target;
        intf.Instantiations ??= new Dictionary<string, Type>(StringComparer.Ordinal);
        if (intf.Instantiations.TryGetValue(id, out var existing))
            return existing;
        var t = NewObjectType(ObjectFlags.Reference | objectFlags | GetPropagatingFlagsOfTypes(typeArguments, TypeFlags.None), target.Symbol);
        var d = t.AsTypeReference()!;
        d.TargetType = target;
        d.ResolvedTypeArguments = typeArguments;
        intf.Instantiations[id] = t;
        return t;
    }

    private Type CreateDeferredTypeReference(Type target, Node node, TypeMapper? mapper, TypeAlias? alias)
    {
        if (alias is null)
        {
            alias = GetAliasForTypeNode(node);
            if (alias is not null && mapper is not null)
                alias = new TypeAlias(alias.Symbol, InstantiateTypes(alias.TypeArguments, mapper));
        }
        var t = NewObjectType(ObjectFlags.Reference, target.Symbol);
        t.Alias = alias;
        var d = t.AsTypeReference()!;
        d.TargetType = target;
        d.MapperField = mapper;
        d.Node = node;
        return t;
    }

    private Type CloneTypeReference(Type source)
    {
        var t = NewObjectType(ObjectFlags.Reference, source.Symbol);
        t.ObjectFlags = source.ObjectFlags & ~ObjectFlags.MembersResolved;
        t.AsTypeReference()!.TargetType = source.AsTypeReference()!.TargetType;
        t.AsTypeReference()!.ResolvedTypeArguments = source.AsTypeReference()!.ResolvedTypeArguments;
        return t;
    }

    internal void SetStructuredTypeMembers(Type t, SymbolTable? members, List<Signature>? callSignatures, List<Signature>? constructSignatures, List<IndexInfo>? indexInfos)
    {
        t.ObjectFlags |= ObjectFlags.MembersResolved;
        var data = t.AsStructuredType()!;
        data.Members = members;
        data.Properties = GetNamedMembers(members);
        SetStructuredTypeSignatures(data, callSignatures, constructSignatures, indexInfos);
    }

    private static void SetStructuredTypeSignatures(StructuredType data, List<Signature>? callSignatures, List<Signature>? constructSignatures, List<IndexInfo>? indexInfos)
    {
        if (callSignatures is { Count: > 0 })
        {
            data.Signatures = constructSignatures is { Count: > 0 } ? [.. callSignatures, .. constructSignatures] : [.. callSignatures];
            data.CallSignatureCount = callSignatures.Count;
        }
        else
        {
            data.Signatures = constructSignatures is { Count: > 0 } ? [.. constructSignatures] : null;
            data.CallSignatureCount = 0;
        }
        data.IndexInfos = indexInfos is { Count: > 0 } ? [.. indexInfos] : null;
    }

    internal Type NewTypeParameter(Symbol? symbol)
    {
        var t = NewType(new TypeParameter(), TypeFlags.TypeParameter, ObjectFlags.None);
        t.Symbol = symbol;
        return t;
    }

    // This function is used to propagate certain flags when creating new object type references and union types.
    // It is only necessary to do so if a constituent type might be the undefined type, the null type, the type
    // of an object literal or a non-inferrable type. This is because there are operations in the type checker
    // that care about the presence of such types at arbitrary depth in a containing type.
    private static ObjectFlags GetPropagatingFlagsOfTypes(IReadOnlyList<Type> types, TypeFlags excludeKinds)
    {
        var result = ObjectFlags.None;
        foreach (var t in types)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if ((t.Flags & excludeKinds) == 0)
                result |= t.ObjectFlags;
        }
        return result & ObjectFlags.PropagatingFlags;
    }

    private UnionType NewUnionType(ObjectFlags objectFlags, IReadOnlyList<Type> types) =>
        NewType(new UnionType { TypeList = [.. types] }, TypeFlags.Union, objectFlags);

    private IntersectionType NewIntersectionType(ObjectFlags objectFlags, IReadOnlyList<Type> types) =>
        NewType(new IntersectionType { TypeList = [.. types] }, TypeFlags.Intersection, objectFlags);

    private IndexedAccessType NewIndexedAccessType(Type objectType, Type indexType, AccessFlags accessFlags) =>
        NewType(new IndexedAccessType { ObjectType = objectType, IndexType = indexType, AccessFlags = accessFlags }, TypeFlags.IndexedAccess, ObjectFlags.None);

    private IndexType NewIndexType(Type target, IndexFlags indexFlags) =>
        NewType(new IndexType { TargetType = target, IndexFlags = indexFlags }, TypeFlags.Index, ObjectFlags.None);

    private TemplateLiteralType NewTemplateLiteralType(List<string> texts, List<Type> types, int textLength) =>
        NewType(new TemplateLiteralType { Texts = texts, TypeList = types, TextLength = textLength }, TypeFlags.TemplateLiteral, ObjectFlags.None);

    private StringMappingType NewStringMappingType(Symbol symbol, Type target)
    {
        var t = NewType(new StringMappingType { TargetType = target }, TypeFlags.StringMapping, ObjectFlags.None);
        t.Symbol = symbol;
        return t;
    }

    private ConditionalType NewConditionalType(ConditionalRoot root, TypeMapper? mapper, TypeMapper? combinedMapper)
    {
        var data = new ConditionalType
        {
            Root = root,
            CheckType = InstantiateType(root.CheckType, mapper)!,
            ExtendsType = InstantiateType(root.ExtendsType, mapper)!,
            MapperField = mapper,
            CombinedMapper = combinedMapper,
        };
        return NewType(data, TypeFlags.Conditional, ObjectFlags.None);
    }

    private SubstitutionType NewSubstitutionType(Type baseType, Type constraint) =>
        NewType(new SubstitutionType { BaseType = baseType, SubstConstraint = constraint }, TypeFlags.Substitution, ObjectFlags.None);

    internal Signature NewSignature(SignatureFlags flags, Node? declaration, List<Type>? typeParameters, Symbol? thisParameter, List<Symbol>? parameters,
        Type? resolvedReturnType, TypePredicate? resolvedTypePredicate, int minArgumentCount)
    {
        SignatureCount++;
        return new Signature
        {
            Id = SignatureCount,
            Flags = flags,
            Declaration = declaration,
            TypeParameters = typeParameters,
            Parameters = parameters ?? [],
            ThisParameter = thisParameter,
            ResolvedReturnType = resolvedReturnType,
            ResolvedTypePredicate = resolvedTypePredicate,
            MinArgumentCount = minArgumentCount,
            ResolvedMinArgumentCount = -1,
        };
    }

    private static IndexInfo NewIndexInfo(Type keyType, Type valueType, bool isReadonly, Node? declaration, List<Node>? components) =>
        new(keyType, valueType, isReadonly, declaration, components);

    // ---- literal types --------------------------------------------------------------------

    internal Type GetRegularTypeOfLiteralType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Freshable) != 0)
            return t.AsLiteralType().RegularType!;
        if ((t.Flags & TypeFlags.Union) != 0)
        {
            var u = t.AsUnionType();
            return u.RegularType ??= MapType(t, GetRegularTypeOfLiteralType)!;
        }
        return t;
    }

    internal Type GetFreshTypeOfLiteralType(Type t)
    {
        if ((t.Flags & TypeFlags.Freshable) != 0)
        {
            var d = t.AsLiteralType();
            if (d.FreshType is null)
            {
                var f = NewLiteralType(t.Flags, d.Value, t);
                f.Symbol = t.Symbol;
                f.AsLiteralType().FreshType = f;
                d.FreshType = f;
            }
            return d.FreshType;
        }
        return t;
    }

    internal Type GetDiscriminantTypeForLiteralType(Type t)
    {
        if ((t.Flags & TypeFlags.EnumLiteral) != 0)
        {
            // Map number and string enum literal types to their corresponding regular literal types
            if ((t.Flags & TypeFlags.NumberLiteral) != 0)
                return GetNumberLiteralType(GetNumberLiteralValue(t));
            if ((t.Flags & TypeFlags.StringLiteral) != 0)
                return GetStringLiteralType(GetStringLiteralValue(t));
        }
        return GetRegularTypeOfLiteralType(t);
    }

    // A const without an annotation can have a literal type that widens where it is copied.
    internal bool WidensAsLiteral(Type t) =>
        GetWidenedLiteralType(t) != GetWidenedLiteralType(GetRegularTypeOfLiteralType(t));

    internal static bool IsFreshLiteralType(Type t) => (t.Flags & TypeFlags.Freshable) != 0 && t.AsLiteralType().FreshType == t;

    internal Type GetStringLiteralType(string value)
    {
        if (!stringLiteralTypes.TryGetValue(value, out var t))
            stringLiteralTypes[value] = t = NewLiteralType(TypeFlags.StringLiteral, value, null);
        return t;
    }

    internal Type GetNumberLiteralType(double value)
    {
        if (double.IsNaN(value))
            return nanType ??= NewLiteralType(TypeFlags.NumberLiteral, value, null);
        if (value == 0 && double.IsNegative(value))
            value = -0.0;
        if (!numberLiteralTypes.TryGetValue(value, out var t))
            numberLiteralTypes[value] = t = NewLiteralType(TypeFlags.NumberLiteral, value, null);
        return t;
    }

    internal Type GetBigIntLiteralType(PseudoBigInt value)
    {
        if (!bigintLiteralTypes.TryGetValue(value, out var t))
            bigintLiteralTypes[value] = t = NewLiteralType(TypeFlags.BigIntLiteral, value, null);
        return t;
    }

    internal static string GetStringLiteralValue(Type t) => (string)t.AsLiteralType().Value!;

    internal static double GetNumberLiteralValue(Type t) => (double)t.AsLiteralType().Value!;

    internal static PseudoBigInt GetBigIntLiteralValue(Type t) => (PseudoBigInt)t.AsLiteralType().Value!;

    internal static bool GetBooleanLiteralValue(Type t) => (bool)t.AsLiteralType().Value!;

    private Type GetEnumLiteralType(object value, Symbol enumSymbol, Symbol symbol)
    {
        TypeFlags flags;
        switch (value)
        {
            case string:
                flags = TypeFlags.EnumLiteral | TypeFlags.StringLiteral;
                break;
            case double number:
                flags = TypeFlags.EnumLiteral | TypeFlags.NumberLiteral;
                if (double.IsNaN(number))
                {
                    if (!enumNaNLiteralTypes.TryGetValue(enumSymbol, out var nan))
                    {
                        nan = NewLiteralType(flags, value, null);
                        nan.Symbol = symbol;
                        enumNaNLiteralTypes[enumSymbol] = nan;
                    }
                    return nan;
                }
                break;
            default:
                throw new InvalidOperationException("Unhandled case in getEnumLiteralType");
        }
        var key = (enumSymbol, value);
        if (!enumLiteralTypes.TryGetValue(key, out var t))
        {
            t = NewLiteralType(flags, value, null);
            t.Symbol = symbol;
            enumLiteralTypes[key] = t;
        }
        return t;
    }

    // Look up the plain literal that contains this enum member without creating a new type.
    private Type? GetMatchingNonEnumLiteral(Type t)
    {
        if ((t.Flags & TypeFlags.EnumLiteral) != 0)
        {
            if ((t.Flags & TypeFlags.StringLiteral) != 0)
                return stringLiteralTypes.GetValueOrDefault(GetStringLiteralValue(t));
            if ((t.Flags & TypeFlags.NumberLiteral) != 0)
                return numberLiteralTypes.GetValueOrDefault(GetNumberLiteralValue(t));
        }
        return null;
    }

    internal static bool IsLiteralType(Type t)
    {
        if ((t.Flags & TypeFlags.Boolean) != 0)
            return true;
        if ((t.Flags & TypeFlags.Union) != 0)
        {
            if ((t.Flags & TypeFlags.EnumLiteral) != 0)
                return true;
            return t.Types().All(IsUnitType);
        }
        return IsUnitType(t);
    }

    internal static bool IsNeitherUnitTypeNorNever(Type t) => (t.Flags & (TypeFlags.Unit | TypeFlags.Never)) == 0;

    internal static bool IsUnitType(Type t) => (t.Flags & TypeFlags.Unit) != 0;

    private bool IsUnitLikeType(Type t)
    {
        // Intersections that reduce to 'never' (e.g. 'T & null' where 'T extends {}') are not unit types.
        t = GetBaseConstraintOrType(t);
        // Scan intersections such that tagged literal types are considered unit types.
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().Any(IsUnitType);
        return IsUnitType(t);
    }

    private static Type ExtractUnitType(Type t)
    {
        if ((t.Flags & TypeFlags.Intersection) != 0 && t.Types().FirstOrDefault(IsUnitType) is { } u)
            return u;
        return t;
    }

    // A comparison sees the primitive value of an enum member. Ordinary base
    // types and fresh literal widening preserve the declaring enum instead.
    private Type? PrimitiveLiteralBase(TypeFlags flags)
    {
        if ((flags & (TypeFlags.StringLiteral | TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0)
            return StringType;
        if ((flags & (TypeFlags.NumberLiteral | TypeFlags.Enum)) != 0)
            return NumberType;
        if ((flags & TypeFlags.BigIntLiteral) != 0)
            return BigintType;
        if ((flags & TypeFlags.BooleanLiteral) != 0)
            return BooleanType;
        return null;
    }

    internal Type GetBaseTypeOfLiteralType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.EnumLike) != 0)
            return GetBaseTypeOfEnumLikeType(t);
        return PrimitiveLiteralBase(t.Flags) ?? (t.IsUnion() ? GetBaseTypeOfLiteralTypeUnion(t) : t);
    }

    internal Type GetBaseTypeOfLiteralTypeForComparison(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return PrimitiveLiteralBase(t.Flags) ?? (t.IsUnion() ? MapType(t, GetBaseTypeOfLiteralTypeForComparison)! : t);
    }

    private Type GetBaseTypeOfEnumLikeType(Type t)
    {
        if ((t.Flags & TypeFlags.EnumLike) != 0 && t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.EnumMember) != 0)
            return GetDeclaredTypeOfSymbol(GetParentOfSymbol(t.Symbol)!);
        return t;
    }

    private Type GetBaseTypeOfLiteralTypeUnion(Type t)
    {
        var key = (CachedTypeKind.LiteralUnionBaseType, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var result = MapType(t, GetBaseTypeOfLiteralType)!;
        cachedTypes[key] = result;
        return result;
    }

    internal Type GetWidenedLiteralType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsFreshLiteralType(t))
            return (t.Flags & TypeFlags.EnumLike) != 0 ? GetBaseTypeOfEnumLikeType(t) : PrimitiveLiteralBase(t.Flags) ?? t;
        if ((t.Flags & TypeFlags.Union) != 0)
            return MapType(t, GetWidenedLiteralType)!;
        return t;
    }

    internal Type GetWidenedUniqueESSymbolType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.UniqueESSymbol) != 0)
            return EsSymbolType;
        if ((t.Flags & TypeFlags.Union) != 0)
            return MapType(t, GetWidenedUniqueESSymbolType)!;
        return t;
    }

    internal Type GetWidenedLiteralLikeTypeForContextualType(Type t, Type? contextualType)
    {
        if (!IsLiteralOfContextualType(t, contextualType))
            t = GetWidenedUniqueESSymbolType(GetWidenedLiteralType(t));
        return GetRegularTypeOfLiteralType(t);
    }

    private bool IsLiteralOfContextualType(Type candidateType, Type? contextualType)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (contextualType is not null)
        {
            if ((contextualType.Flags & TypeFlags.UnionOrIntersection) != 0)
                return contextualType.Types().Any(t => IsLiteralOfContextualType(candidateType, t));
            if ((contextualType.Flags & TypeFlags.InstantiableNonPrimitive) != 0)
            {
                // If the contextual type is a type variable constrained to a primitive type, consider
                // this a literal context for literals of that primitive type. For example, given a
                // type parameter 'T extends string', infer string literal types for T.
                var constraint = GetBaseConstraintOfType(contextualType) ?? UnknownType;
                return MaybeTypeOfKind(constraint, TypeFlags.String) && MaybeTypeOfKind(candidateType, TypeFlags.StringLiteral) ||
                    MaybeTypeOfKind(constraint, TypeFlags.Number) && MaybeTypeOfKind(candidateType, TypeFlags.NumberLiteral) ||
                    MaybeTypeOfKind(constraint, TypeFlags.BigInt) && MaybeTypeOfKind(candidateType, TypeFlags.BigIntLiteral) ||
                    MaybeTypeOfKind(constraint, TypeFlags.ESSymbol) && MaybeTypeOfKind(candidateType, TypeFlags.UniqueESSymbol) ||
                    IsLiteralOfContextualType(candidateType, constraint);
            }
            // If the contextual type is a literal of a particular primitive type, we consider this a
            // literal context for all literals of that primitive type.
            return (contextualType.Flags & (TypeFlags.StringLiteral | TypeFlags.Index | TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0 && MaybeTypeOfKind(candidateType, TypeFlags.StringLiteral) ||
                (contextualType.Flags & TypeFlags.NumberLiteral) != 0 && MaybeTypeOfKind(candidateType, TypeFlags.NumberLiteral) ||
                (contextualType.Flags & TypeFlags.BigIntLiteral) != 0 && MaybeTypeOfKind(candidateType, TypeFlags.BigIntLiteral) ||
                (contextualType.Flags & TypeFlags.BooleanLiteral) != 0 && MaybeTypeOfKind(candidateType, TypeFlags.BooleanLiteral) ||
                (contextualType.Flags & TypeFlags.UniqueESSymbol) != 0 && MaybeTypeOfKind(candidateType, TypeFlags.UniqueESSymbol);
        }
        return false;
    }

    // ---- mapType ---------------------------------------------------------------------------

    internal Type? MapTypeWithAlias(Type t, Func<Type, Type?> f, TypeAlias? alias)
    {
        if ((t.Flags & TypeFlags.Union) != 0 && alias is not null)
            return GetUnionTypeEx([.. t.Types().Select(f).Where(static m => m is not null).Select(static m => m!)], UnionReduction.Literal, alias, null);
        return MapType(t, f);
    }

    internal Type? MapType(Type t, Func<Type, Type?> f) => MapTypeEx(t, f, false);

    internal Type? MapTypeEx(Type t, Func<Type, Type?> f, bool noReductions)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Never) != 0)
            return t;
        if ((t.Flags & TypeFlags.Union) == 0)
            return f(t);
        var u = t.AsUnionType();
        IReadOnlyList<Type> types = u.TypeList;
        if (u.Origin is not null && (u.Origin.Flags & TypeFlags.Union) != 0)
            types = u.Origin.Types();
        List<Type>? mappedTypes = null;
        var changed = false;
        for (var i = 0; i < types.Count; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var s = types[i];
            var mapped = (s.Flags & TypeFlags.Union) != 0 ? MapTypeEx(s, f, noReductions) : f(s);
            if (mapped != s && !changed)
            {
                changed = true;
                mappedTypes = [.. types.Take(i)];
            }
            if (changed && mapped is not null)
                mappedTypes!.Add(mapped);
        }
        if (changed)
        {
            if (mappedTypes!.Count == 0)
                return null;
            return GetUnionTypeEx(mappedTypes, noReductions ? UnionReduction.None : UnionReduction.Literal, null, null);
        }
        return t;
    }

    // ---- unions ----------------------------------------------------------------------------

    internal Type GetUnionOrIntersectionType(List<Type> types, bool isUnion, UnionReduction unionReduction) =>
        isUnion ? GetUnionTypeEx(types, unionReduction, null, null) : GetIntersectionType(types);

    internal Type GetUnionType(IReadOnlyList<Type> types)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return GetUnionTypeEx(types, UnionReduction.Literal, null, null);
    }

    // We sort and deduplicate the constituent types based on object identity. If the subtypeReduction
    // flag is specified we also reduce the constituent type set to only include types that aren't subtypes
    // of other types. Subtype reduction is expensive for large union types and is possible only when union
    // types are known not to circularly reference themselves (as is the case with union types created by
    // expression constructs such as array literals and the || and ?: operators). Named types can
    // circularly reference themselves and therefore cannot be subtype reduced during their declaration.
    // For example, "type Item = string | (() => Item" is a named type that circularly references itself.
    internal Type GetUnionTypeEx(IReadOnlyList<Type> types, UnionReduction unionReduction, TypeAlias? alias, Type? origin)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ThrowIfCancellationRequested();
        if (types.Count == 0)
            return NeverType;
        if (types.Count == 1)
            return types[0];
        // We optimize for the common case of unioning a union type with some other type (such as `undefined`).
        if (types.Count == 2 && origin is null && ((types[0].Flags & TypeFlags.Union) != 0 || (types[1].Flags & TypeFlags.Union) != 0))
        {
            var id1 = types[0].Id;
            var id2 = types[1].Id;
            if (id1 > id2)
                (id1, id2) = (id2, id1);
            var key = (id1, id2, unionReduction, GetAliasKey(alias));
            if (!unionOfUnionTypes.TryGetValue(key, out var t))
            {
                t = GetUnionTypeWorker(types, unionReduction, alias, null);
                unionOfUnionTypes[key] = t;
            }
            return t;
        }
        return GetUnionTypeWorker(types, unionReduction, alias, origin);
    }

    private Type IncludedAnyType(TypeFlags includes) =>
        (includes & TypeFlags.IncludesWildcard) != 0 ? wildcardType :
        (includes & TypeFlags.IncludesError) != 0 ? ErrorType : AnyType;

    private Type GetUnionTypeWorker(IReadOnlyList<Type> types, UnionReduction unionReduction, TypeAlias? alias, Type? origin)
    {
        var typeSet = new List<Type>(types.Count);
        var includes = AddTypesToUnion(types, typeSet);
        if (unionReduction != UnionReduction.None)
        {
            if ((includes & TypeFlags.AnyOrUnknown) != 0)
                return (includes & TypeFlags.Any) != 0 ? IncludedAnyType(includes) : UnknownType;
            if ((includes & TypeFlags.Undefined) != 0)
            {
                // If type set contains both undefinedType and missingType, remove missingType
                if (typeSet.Count >= 2 && (typeSet[0] == UndefinedType || IsKept(typeSet[0])) && typeSet[1] == missingType)
                    typeSet.RemoveAt(1);
            }
            if ((includes & (TypeFlags.Enum | TypeFlags.Literal | TypeFlags.UniqueESSymbol | TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0 ||
                (includes & TypeFlags.Void) != 0 && (includes & TypeFlags.Undefined) != 0)
                RemoveRedundantLiteralTypes(typeSet, includes, (unionReduction & UnionReduction.Subtype) != 0);
            if ((includes & TypeFlags.StringLiteral) != 0 && (includes & (TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0)
                RemoveStringLiteralsMatchedByTemplateLiterals(typeSet);
            if ((includes & TypeFlags.IncludesConstrainedTypeVariable) != 0)
                typeSet = RemoveConstrainedTypeVariables(typeSet);
            if (unionReduction == UnionReduction.Subtype)
            {
                var reduced = RemoveSubtypes(typeSet, (includes & TypeFlags.Object) != 0);
                if (reduced is null)
                    return ErrorType;
                typeSet = reduced;
            }
            if (typeSet.Count == 0)
            {
                if ((includes & TypeFlags.Null) != 0)
                    return (includes & TypeFlags.IncludesNonWideningType) != 0 ? NullType : nullWideningType;
                if ((includes & TypeFlags.Undefined) != 0)
                    return (includes & TypeFlags.IncludesNonWideningType) != 0 ? UndefinedType : undefinedWideningType;
                return NeverType;
            }
        }
        if (origin is null && (includes & TypeFlags.Union) != 0)
        {
            var namedUnions = GetNamedUnions(types);
            var namedMembers = new HashSet<Type>();
            long namedTypesCount = 0;
            foreach (var union in namedUnions)
            {
                namedTypesCount += union.Types().Count;
                namedMembers.UnionWith(union.Types());
            }
            var reducedTypes = new List<Type>();
            foreach (var t in typeSet)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (!namedMembers.Contains(t))
                    reducedTypes.Add(t);
            }
            if (alias is null && namedUnions.Count == 1 && reducedTypes.Count == 0)
                return namedUnions[0];
            // We create a denormalized origin type only when the union was created from one or more named unions
            // (unions with alias symbols or origins) and when there is no overlap between those named unions.
            if (namedTypesCount + reducedTypes.Count == typeSet.Count)
            {
                foreach (var t in namedUnions)
                    InsertType(reducedTypes, t);
                origin = NewUnionType(ObjectFlags.None, reducedTypes);
            }
        }
        var objectFlags = ((includes & TypeFlags.NotPrimitiveUnion) != 0 ? ObjectFlags.None : ObjectFlags.PrimitiveUnion) |
            ((includes & TypeFlags.Intersection) != 0 ? ObjectFlags.ContainsIntersections : ObjectFlags.None);
        return GetUnionTypeFromSortedList(typeSet, objectFlags, alias, origin);
    }

    // This function assumes the constituent type list is sorted and deduplicated.
    private Type GetUnionTypeFromSortedList(List<Type> types, ObjectFlags precomputedObjectFlags, TypeAlias? alias, Type? origin)
    {
        if (types.Count == 0)
            return NeverType;
        if (types.Count == 1)
            return types[0];
        var key = GetUnionKey(types, origin, alias);
        if (!unionTypes.TryGetValue(key, out var t))
        {
            t = NewUnionType(precomputedObjectFlags | GetPropagatingFlagsOfTypes(types, TypeFlags.Nullable), types);
            t.AsUnionType().Origin = origin;
            t.Alias = alias;
            if (types.Count == 2 && (types[0].Flags & TypeFlags.BooleanLiteral) != 0 && (types[1].Flags & TypeFlags.BooleanLiteral) != 0)
                t.Flags |= TypeFlags.Boolean;
            unionTypes[key] = t;
        }
        return t;
    }

    private TypeFlags AddTypesToUnion(IReadOnlyList<Type> sourceTypes, List<Type> types)
    {
        TypeFlags includes = 0;
        var seen = new HashSet<Type>();
        void AddType(Type t)
        {
            var flags = t.Flags;
            // We ignore 'never' types in unions
            if ((flags & TypeFlags.Never) != 0)
                return;
            includes |= flags & TypeFlags.IncludesMask;
            if ((flags & TypeFlags.Instantiable) != 0)
                includes |= TypeFlags.IncludesInstantiable;
            if (IsConstrainedIntersection(t))
                includes |= TypeFlags.IncludesConstrainedTypeVariable;
            if (t == wildcardType)
                includes |= TypeFlags.IncludesWildcard;
            if (IsErrorType(t))
                includes |= TypeFlags.IncludesError;
            if (!strictNullChecks && (flags & TypeFlags.Nullable) != 0)
            {
                if ((t.ObjectFlags & ObjectFlags.ContainsWideningType) == 0)
                    includes |= TypeFlags.IncludesNonWideningType;
                return;
            }
            if (!seen.Add(t))
                return;
            // Caldril: Profile/Checker.KeptNulls.cs.
            if (KeepsNulls && (flags & TypeFlags.Nullable) != 0 && t != missingType &&
                types.FindIndex(u => u.Flags == flags && u != missingType && (IsKept(u) || IsKept(t))) is >= 0 and var at)
                types[at] = JoinKept(types[at], t);
            else
                types.Add(t);
        }
        Type? lastType = null;
        foreach (var t in sourceTypes)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (t != lastType)
            {
                if ((t.Flags & TypeFlags.Union) != 0)
                {
                    var u = t.AsUnionType();
                    if (t.Alias is not null || u.Origin is not null)
                        includes |= TypeFlags.Union;
                    foreach (var s in u.TypeList)
                        AddType(s);
                }
                else
                {
                    AddType(t);
                }
                lastType = t;
            }
        }
        if (types.Count >= 2)
        {
            types.Sort(TypeComparer.Instance);
        }
        return includes;
    }

    private static List<Type> GetNamedUnions(IReadOnlyList<Type> types)
    {
        var named = new List<Type>();
        var seen = new HashSet<Type>();
        Visit(types);
        return named;

        void Visit(IReadOnlyList<Type> members)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            foreach (var type in members)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if ((type.Flags & TypeFlags.Union) == 0 || !seen.Add(type))
                    continue;
                var origin = type.AsUnionType().Origin;
                if (type.Alias is not null || origin is not null && (origin.Flags & TypeFlags.Union) == 0)
                    named.Add(type);
                else if (origin is not null)
                    Visit(origin.Types());
            }
        }
    }

    // A union keeps the broader member of each pair. An intersection keeps
    // the narrower one. Only subtype reduction treats void as covering undefined
    // when constructing a union.
    private static bool HasLiteralAndBase(TypeFlags literals, TypeFlags bases, bool reduceVoidUndefined) =>
        (literals & (TypeFlags.StringLiteral | TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0 && (bases & TypeFlags.String) != 0 ||
        (literals & TypeFlags.NumberLiteral) != 0 && (bases & TypeFlags.Number) != 0 ||
        (literals & TypeFlags.BigIntLiteral) != 0 && (bases & TypeFlags.BigInt) != 0 ||
        (literals & TypeFlags.UniqueESSymbol) != 0 && (bases & TypeFlags.ESSymbol) != 0 ||
        reduceVoidUndefined && (literals & TypeFlags.Undefined) != 0 && (bases & TypeFlags.Void) != 0;

    // Predicates can inspect the remaining sorted set, so remove immediately
    // from the end. Pass state explicitly to avoid a closure on each reduction.
    private static void RemoveConstituents<TState>(List<Type> types, TState state, Func<Type, TState, bool> remove)
    {
        for (var i = types.Count - 1; i >= 0; i--)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (remove(types[i], state))
                types.RemoveAt(i);
        }
    }

    private static void RemoveRedundantLiteralTypes(List<Type> types, TypeFlags includes, bool reduceVoidUndefined) =>
        RemoveConstituents(types, (includes, reduceVoidUndefined, types), static (t, set) =>
            HasLiteralAndBase(t.Flags, set.includes, set.reduceVoidUndefined) ||
            IsFreshLiteralType(t) && ContainsType(set.types, t.AsLiteralType().RegularType!));

    private void RemoveStringLiteralsMatchedByTemplateLiterals(List<Type> types)
    {
        var templates = types.Where(IsPatternLiteralType).ToList();
        if (templates.Count != 0)
            RemoveConstituents(types, (checker: this, templates), static (t, set) =>
            {
                if (!t.IsStringLiteral())
                    return false;
                foreach (var template in set.templates)
                    if (set.checker.IsTypeMatchedByTemplateLiteralOrStringMapping(t, template))
                        return true;
                return false;
            });
    }

    private bool IsTypeMatchedByTemplateLiteralOrStringMapping(Type t, Type template)
    {
        if ((template.Flags & TypeFlags.TemplateLiteral) != 0)
            return IsTypeMatchedByTemplateLiteralType(t, template.AsTemplateLiteralType(), CompareTypesAssignable);
        return IsMemberOfStringMapping(t, template);
    }

    // Object flag bits are shared between unrelated type families.
    private static bool IsConstrainedIntersection(Type t) =>
        t.IsIntersection() && (t.ObjectFlags & ObjectFlags.IsConstrainedTypeVariable) != 0;

    // The type variable can occur on either side of the intersection.
    private static (Type Variable, Type Other)? VariablePair(List<Type> types)
    {
        if (types.Count != 2)
            return null;
        if ((types[0].Flags & TypeFlags.TypeVariable) != 0)
            return (types[0], types[1]);
        return (types[1].Flags & TypeFlags.TypeVariable) != 0 ? (types[1], types[0]) : null;
    }

    private static (Type Variable, Type Other)? ConstrainedPair(Type t) =>
        IsConstrainedIntersection(t) ? VariablePair(t.AsIntersectionType().TypeList) : null;

    private List<Type> RemoveConstrainedTypeVariables(List<Type> types)
    {
        var typeVariables = new List<Type>();
        foreach (var t in types)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (ConstrainedPair(t) is { } pair && !typeVariables.Contains(pair.Variable))
                typeVariables.Add(pair.Variable);
        }
        // Substitute a variable only if its intersections cover its entire constraint.
        foreach (var typeVariable in typeVariables)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var primitives = new List<Type>();
            foreach (var t in types)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (ConstrainedPair(t) is { } pair && pair.Variable == typeVariable)
                    InsertType(primitives, pair.Other);
            }
            var constraint = GetBaseConstraintOfType(typeVariable);
            if (constraint is not null && EveryType(constraint, t => ContainsType(primitives, t)))
            {
                RemoveConstituents(types, (typeVariable, primitives), static (t, set) =>
                    ConstrainedPair(t) is { } pair && pair.Variable == set.typeVariable && ContainsType(set.primitives, pair.Other));
                InsertType(types, typeVariable);
            }
        }
        return types;
    }

    private List<Type>? RemoveSubtypes(List<Type> types, bool hasObjectTypes)
    {
        // [] and [T] immediately reduce to [] and [T] respectively
        if (types.Count < 2)
            return types;
        var key = GetTypeListKey(types);
        if (subtypeReductionCache.TryGetValue(key, out var cached))
        {
            if (cached is not null)
                return [.. cached];
            Error(currentNode, Diagnostic.Expression_produces_a_union_type_that_is_too_complex_to_represent);
            return null;
        }
        LeaveOutClosed(types);
        // We assume that redundant primitive types have already been removed from the types array and that there
        // are no any and unknown types in the array. Thus, the only possible supertypes for primitive types are empty
        // object types, and if none of those are present we can exclude primitive types from the subtype check.
        var hasEmptyObject = hasObjectTypes && types.Any(t =>
            (t.Flags & TypeFlags.Object) != 0 && !IsGenericMappedType(t) && IsEmptyResolvedType(ResolveStructuredTypeMembers(t)));
        var length = types.Count;
        var i = length;
        var count = 0;
        var discriminants = new Dictionary<(Type, string), Type?>();
        while (i > 0)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            i--;
            var source = types[i];
            if (hasEmptyObject || (source.Flags & TypeFlags.StructuredOrInstantiable) != 0)
            {
                // A type parameter with a union constraint may be a subtype of some union, but not a subtype of the
                // individual constituents of that union. For example, `T extends A | B` is a subtype of `A | B`, but not
                // a subtype of just `A` or just `B`. When we encounter such a type parameter, we therefore check if the
                // type parameter is a subtype of a union of all the other types.
                if ((source.Flags & TypeFlags.TypeParameter) != 0 && (GetBaseConstraintOrType(source).Flags & TypeFlags.Union) != 0)
                {
                    if (IsTypeRelatedTo(source, GetUnionType([.. types.Select(t => t == source ? NeverType : t)]), RelationKind.StrictSubtype))
                        types.RemoveAt(i);
                    continue;
                }
                // Find the first property with a unit type, if any. When constituents have a property by the same name
                // but of a different unit type, we can quickly disqualify them from subtype checks. This helps subtype
                // reduction of large discriminated union types.
                Symbol? keyProperty = null;
                Type? keyPropertyType = null;
                if ((source.Flags & (TypeFlags.Object | TypeFlags.Intersection | TypeFlags.InstantiableNonPrimitive)) != 0)
                    keyProperty = GetPropertiesOfType(source).FirstOrDefault(p => IsUnitType(GetTypeOfSymbol(p)));
                if (keyProperty is not null)
                    keyPropertyType = GetRegularTypeOfLiteralType(GetTypeOfSymbol(keyProperty));
                for (var targetIndex = 0; targetIndex < types.Count; targetIndex++)
                {
                    Caldril.Core.CompilationBudget.Checkpoint();
                    var target = types[targetIndex];
                    if (source != target && !IsApartFromMemberless(source, target))   // Profile/Relater.Profile.cs
                    {
                        if (count == 100000)
                        {
                            // After 100000 subtype checks we estimate the remaining amount of work by assuming the
                            // same ratio of checks per element. If the estimated number of remaining type checks is
                            // greater than 1M we deem the union type too complex to represent. This for example
                            // caps union types at 1000 unique object types.
                            var estimatedCount = (long)(count / (length - i)) * length;
                            if (estimatedCount > 1000000)
                            {
                                subtypeReductionCache[key] = null;
                                Error(currentNode, Diagnostic.Expression_produces_a_union_type_that_is_too_complex_to_represent);
                                return null;
                            }
                        }
                        count++;
                        if (keyProperty is not null && (target.Flags & (TypeFlags.Object | TypeFlags.Intersection | TypeFlags.InstantiableNonPrimitive)) != 0)
                        {
                            var propertyKey = (target, keyProperty.Name);
                            if (!discriminants.TryGetValue(propertyKey, out var unit))
                            {
                                var propertyType = GetTypeOfPropertyOfType(target, keyProperty.Name);
                                unit = propertyType is not null && IsUnitType(propertyType) ? GetRegularTypeOfLiteralType(propertyType) : null;
                                discriminants.Add(propertyKey, unit);
                            }
                            if (unit is not null && unit != keyPropertyType)
                                continue;
                        }
                        if ((source == emptyObjectType || source == unknownEmptyObjectType) && target.Symbol is not null && IsEmptyAnonymousObjectType(target))
                            continue;
                        if (joinedClasses.ContainsKey(source) && (GetTargetType(target).ObjectFlags & ObjectFlags.Class) != 0)
                            continue;   // it can hold what is no instance (Profile/Checker.JoinViews.cs)
                        if (IsNoInstance(source, target) || IsLinkedInstance(source, target))   // Profile/Relater.Profile.cs
                            continue;
                        // spec: CMP-HIL-006(14). Two classes can have the
                        // same static members without constructing the same
                        // instances. A join must preserve both constructors.
                        if ((source.ObjectFlags & target.ObjectFlags & ObjectFlags.Anonymous) != 0 &&
                            source.Symbol is { } first && target.Symbol is { } second && first != second &&
                            (first.Flags & second.Flags & SymbolFlags.Class) != 0)
                            continue;
                        if (IsTypeRelatedTo(source, target, RelationKind.StrictSubtype) &&
                            ((GetTargetType(source).ObjectFlags & ObjectFlags.Class) == 0 ||
                             (GetTargetType(target).ObjectFlags & ObjectFlags.Class) == 0 ||
                             IsTypeDerivedFrom(source, target)))
                        {
                            types.RemoveAt(i);
                            break;
                        }
                    }
                }
            }
        }
        subtypeReductionCache[key] = [.. types];
        return types;
    }

    // ---- intersections -----------------------------------------------------------------------

    internal Type? IntersectTypes(Type? type1, Type? type2)
    {
        if (type1 is null)
            return type2;
        if (type2 is null)
            return type1;
        return GetIntersectionType([type1, type2]);
    }

    // We normalize combinations of intersection and union types based on the distributive property of the '&'
    // operator. Specifically, because X & (A | B) is equivalent to X & A | X & B, we can transform intersection
    // types with union type constituents into equivalent union types with intersection type constituents and
    // effectively ensure that union types are always at the top level in type representations.
    //
    // We do not perform structural deduplication on intersection types. Intersection types are created only by the &
    // type operator and we can't reduce those because we want to support recursive intersection types. For example,
    // a type alias of the form "type List<T> = T & { next: List<T> }" cannot be reduced during its declaration.
    // Also, unlike union types, the order of the constituent types is preserved in order that overload resolution
    // for intersections of types with signatures can be deterministic.
    internal Type GetIntersectionType(IReadOnlyList<Type> types) => GetIntersectionTypeEx(types, IntersectionFlags.None, null);

    internal Type GetIntersectionTypeEx(IReadOnlyList<Type> types, IntersectionFlags flags, TypeAlias? alias)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var typeSet = new List<Type>();
        var typeSetMembers = new HashSet<Type>();
        var includes = AddTypesToIntersection(typeSet, typeSetMembers, 0, types);
        var objectFlags = ObjectFlags.None;
        // An intersection type is considered empty if it contains
        // the type never, or
        // more than one unit type or,
        // an object type and a nullable type (null or undefined), or
        // a string-like type and a type known to be non-string-like, or
        // a number-like type and a type known to be non-number-like, or
        // a symbol-like type and a type known to be non-symbol-like, or
        // a void-like type and a type known to be non-void-like, or
        // a non-primitive type and a type known to be primitive.
        if ((includes & TypeFlags.Never) != 0)
            return typeSet.Contains(silentNeverType) ? silentNeverType : NeverType;
        if (strictNullChecks && (includes & TypeFlags.Nullable) != 0 && (includes & (TypeFlags.Object | TypeFlags.NonPrimitive | TypeFlags.IncludesEmptyObject)) != 0 ||
            (includes & TypeFlags.NonPrimitive) != 0 && (includes & (TypeFlags.DisjointDomains & ~TypeFlags.NonPrimitive)) != 0 ||
            (includes & TypeFlags.StringLike) != 0 && (includes & (TypeFlags.DisjointDomains & ~TypeFlags.StringLike)) != 0 ||
            (includes & TypeFlags.NumberLike) != 0 && (includes & (TypeFlags.DisjointDomains & ~TypeFlags.NumberLike)) != 0 ||
            (includes & TypeFlags.BigIntLike) != 0 && (includes & (TypeFlags.DisjointDomains & ~TypeFlags.BigIntLike)) != 0 ||
            (includes & TypeFlags.ESSymbolLike) != 0 && (includes & (TypeFlags.DisjointDomains & ~TypeFlags.ESSymbolLike)) != 0 ||
            (includes & TypeFlags.VoidLike) != 0 && (includes & (TypeFlags.DisjointDomains & ~TypeFlags.VoidLike)) != 0)
            return NeverType;
        if ((includes & (TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0 && (includes & TypeFlags.StringLiteral) != 0)
        {
            if (ExtractRedundantTemplateLiterals(typeSet))
                return NeverType;
        }
        if ((includes & TypeFlags.Any) != 0)
            return IncludedAnyType(includes);
        if (!strictNullChecks && (includes & TypeFlags.Nullable) != 0)
        {
            if ((includes & TypeFlags.IncludesEmptyObject) != 0)
                return NeverType;
            if ((includes & TypeFlags.Undefined) != 0)
                return UndefinedType;
            return NullType;
        }
        if (HasLiteralAndBase(includes, includes, reduceVoidUndefined: true) ||
            (includes & TypeFlags.IncludesEmptyObject) != 0 && (includes & TypeFlags.DefinitelyNonNullable) != 0)
        {
            if ((flags & IntersectionFlags.NoSupertypeReduction) == 0)
                RemoveRedundantSupertypes(typeSet, includes);
        }
        if ((includes & TypeFlags.IncludesMissingType) != 0)
            typeSet[typeSet.IndexOf(UndefinedType)] = missingType;
        if (typeSet.Count == 0)
            return UnknownType;
        if (typeSet.Count == 1)
            return typeSet[0];
        if ((flags & IntersectionFlags.NoConstraintReduction) == 0 && VariablePair(typeSet) is { } pair)
        {
            var (typeVariable, primitiveType) = pair;
            if ((primitiveType.Flags & (TypeFlags.Primitive | TypeFlags.NonPrimitive)) != 0 && !IsGenericStringLikeType(primitiveType) ||
                (includes & TypeFlags.IncludesEmptyObject) != 0)
            {
                // We have an intersection T & P or P & T, where T is a type variable and P is a primitive type, the object type, or {}.
                var constraint = GetBaseConstraintOfType(typeVariable);
                // Check that T's constraint is similarly composed of primitive types, the object type, or {}.
                if (constraint is not null && EveryType(constraint, isPrimitiveOrObjectOrEmptyType))
                {
                    // If T's constraint is a subtype of P, simply return T. For example, given `T extends "a" | "b"`,
                    // the intersection `T & string` reduces to just T.
                    if (IsTypeStrictSubtypeOf(constraint, primitiveType))
                        return typeVariable;
                    if (!((constraint.Flags & TypeFlags.Union) != 0 && SomeType(constraint, n => IsTypeStrictSubtypeOf(n, primitiveType))))
                    {
                        // No constituent of T's constraint is a subtype of P. If P is also not a subtype of T's constraint,
                        // then the constraint and P are unrelated, and the intersection reduces to never. For example, given
                        // `T extends "a" | "b"`, the intersection `T & number` reduces to never.
                        if (!IsTypeStrictSubtypeOf(primitiveType, constraint))
                            return NeverType;
                    }
                    // Some constituent of T's constraint is a subtype of P, or P is a subtype of T's constraint. Thus,
                    // the intersection further constrains the type variable. For example, given `T extends string | number`,
                    // the intersection `T & "a"` is marked as a constrained type variable. Likewise, given `T extends "a" | 1`,
                    // the intersection `T & number` is marked as a constrained type variable.
                    objectFlags = ObjectFlags.IsConstrainedTypeVariable;
                }
            }
        }
        var key = GetIntersectionKey(typeSet, flags, alias);
        if (!intersectionTypes.TryGetValue(key, out var result))
        {
            if ((includes & TypeFlags.Union) != 0)
            {
                if (IntersectUnionsOfPrimitiveTypes(typeSet))
                {
                    // When the intersection creates a reduced set (which might mean that *all* union types have
                    // disappeared), we restart the operation to get a new set of combined flags. Once we have
                    // reduced we'll never reduce again, so this occurs at most once.
                    result = GetIntersectionTypeEx(typeSet, flags, alias);
                }
                else if (typeSet.All(IsUnionWithUndefined))
                {
                    var containedUndefinedType = typeSet.Any(ContainsMissingType) ? missingType : UndefinedType;
                    FilterTypes(typeSet, IsNotUndefinedType);
                    result = GetUnionTypeEx([GetIntersectionTypeEx(typeSet, flags, null), containedUndefinedType], UnionReduction.Literal, alias, null);
                }
                else if (typeSet.All(IsUnionWithNull))
                {
                    FilterTypes(typeSet, IsNotNullType);
                    result = GetUnionTypeEx([GetIntersectionTypeEx(typeSet, flags, null), NullType], UnionReduction.Literal, alias, null);
                }
                else if (typeSet.Count >= 3 && types.Count > 2)
                {
                    // When we have three or more constituents, more than two inputs (to head off infinite reexpansion), some of which are unions, we employ a "divide and conquer" strategy
                    // where A & B & C & D is processed as (A & B) & (C & D). Since intersections of unions often produce far smaller
                    // unions of intersections than the full cartesian product (due to some intersections becoming `never`), this can
                    // dramatically reduce the overall work.
                    var middle = typeSet.Count / 2;
                    result = GetIntersectionTypeEx([
                        GetIntersectionTypeEx(typeSet.GetRange(0, middle), flags, null),
                        GetIntersectionTypeEx(typeSet.GetRange(middle, typeSet.Count - middle), flags, null),
                    ], flags, alias);
                }
                else
                {
                    // We are attempting to construct a type of the form X & (A | B) & (C | D). Transform this into a type of
                    // the form X & A & C | X & A & D | X & B & C | X & B & D. If the estimated size of the resulting union type
                    // exceeds 100000 constituents, report an error.
                    if (!CheckCrossProductUnion(typeSet))
                        return ErrorType;
                    var constituents = GetCrossProductIntersections(typeSet, flags);
                    // We attach a denormalized origin type when at least one constituent of the cross-product union is an
                    // intersection (i.e. when the intersection didn't just reduce one or more unions to smaller unions) and
                    // the denormalized origin has fewer constituents than the union itself.
                    Type? origin = null;
                    if (constituents.Any(IsIntersectionType) && GetConstituentCountOfTypes(constituents) > GetConstituentCountOfTypes(typeSet))
                        origin = NewIntersectionType(ObjectFlags.None, typeSet);
                    result = GetUnionTypeEx(constituents, UnionReduction.Literal, alias, origin);
                }
            }
            else
            {
                result = NewIntersectionType(objectFlags | GetPropagatingFlagsOfTypes(types, TypeFlags.Nullable), typeSet);
                result.Alias = alias;
            }
            intersectionTypes[key] = result;
        }
        return result;
    }

    internal static bool IsUnionWithUndefined(Type t) => (t.Flags & TypeFlags.Union) != 0 && (t.Types()[0].Flags & TypeFlags.Undefined) != 0;

    internal static bool IsUnionWithNull(Type t) =>
        (t.Flags & TypeFlags.Union) != 0 && ((t.Types()[0].Flags & TypeFlags.Null) != 0 || (t.Types()[1].Flags & TypeFlags.Null) != 0);

    internal static bool IsIntersectionType(Type t) => (t.Flags & TypeFlags.Intersection) != 0;

    internal static bool IsPrimitiveUnion(Type t) => (t.ObjectFlags & ObjectFlags.PrimitiveUnion) != 0;

    internal static bool IsNotUndefinedType(Type t) => (t.Flags & TypeFlags.Undefined) == 0;

    internal static bool IsNotNullType(Type t) => (t.Flags & TypeFlags.Null) == 0;

    // Add the given types to the given type set. Order is preserved, freshness is removed from literal
    // types, duplicates are removed, and nested types of the given kind are flattened into the set.
    private TypeFlags AddTypesToIntersection(List<Type> typeSet, HashSet<Type> members, TypeFlags includes, IReadOnlyList<Type> types)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var t in types)
            includes = AddTypeToIntersection(typeSet, members, includes, GetRegularTypeOfLiteralType(t));
        return includes;
    }

    private TypeFlags AddTypeToIntersection(List<Type> typeSet, HashSet<Type> members, TypeFlags includes, Type t)
    {
        // Caldril: Profile/Checker.KeptNulls.cs.
        if (KeepsNulls) t = PlainNull(t);
        var flags = t.Flags;
        if ((flags & TypeFlags.Intersection) != 0)
            return AddTypesToIntersection(typeSet, members, includes, t.Types());
        if (IsEmptyAnonymousObjectType(t))
        {
            if ((includes & TypeFlags.IncludesEmptyObject) == 0)
            {
                includes |= TypeFlags.IncludesEmptyObject;
                if (members.Add(t))
                    typeSet.Add(t);
            }
        }
        else
        {
            if ((flags & TypeFlags.AnyOrUnknown) != 0)
            {
                if (t == wildcardType)
                    includes |= TypeFlags.IncludesWildcard;
                if (IsErrorType(t))
                    includes |= TypeFlags.IncludesError;
            }
            else if (strictNullChecks || (flags & TypeFlags.Nullable) == 0)
            {
                if (t == missingType)
                {
                    includes |= TypeFlags.IncludesMissingType;
                    t = UndefinedType;
                }
                if (!members.Contains(t))
                {
                    if ((t.Flags & TypeFlags.Unit) != 0 && (includes & TypeFlags.Unit) != 0)
                    {
                        // An enum member is a subtype of the plain literal with the same value.
                        if ((flags & TypeFlags.EnumLiteral) != 0)
                        {
                            // orderedSet.replace: preserves order; t is not already in the set.
                            var literal = GetMatchingNonEnumLiteral(t);
                            if (literal is not null && members.Contains(literal))
                            {
                                typeSet[typeSet.IndexOf(literal)] = t;
                                members.Remove(literal);
                                members.Add(t);
                                return includes | flags & TypeFlags.IncludesMask;
                            }
                        }
                        else if ((flags & TypeFlags.StringOrNumberLiteral) != 0 && (includes & TypeFlags.EnumLiteral) != 0)
                        {
                            foreach (var existing in typeSet)
                            {
                                Caldril.Core.CompilationBudget.Checkpoint();
                                if (GetMatchingNonEnumLiteral(existing) == t)
                                    return includes;
                            }
                        }
                        // We have seen two distinct unit types which means we should reduce to an
                        // empty intersection. Adding TypeFlags.NonPrimitive causes that to happen.
                        includes |= TypeFlags.NonPrimitive;
                    }
                    members.Add(t);
                    typeSet.Add(t);
                }
            }
            includes |= flags & TypeFlags.IncludesMask;
        }
        return includes;
    }

    private void RemoveRedundantSupertypes(List<Type> types, TypeFlags includes) =>
        RemoveConstituents(types, (checker: this, includes), static (t, set) =>
            HasLiteralAndBase(set.includes, t.Flags, reduceVoidUndefined: true) ||
            set.checker.IsEmptyAnonymousObjectType(t) && (set.includes & TypeFlags.DefinitelyNonNullable) != 0);

    // Returns true if the intersection of the template literals and string literals is the empty set,
    // for example `get${string}` & "setX", and should reduce to never.
    private bool ExtractRedundantTemplateLiterals(List<Type> types)
    {
        var literals = types.Where(static t => (t.Flags & TypeFlags.StringLiteral) != 0).ToList();
        var i = types.Count;
        while (i > 0)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            i--;
            var t = types[i];
            if ((t.Flags & (TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) == 0)
                continue;
            foreach (var t2 in literals)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (IsTypeSubtypeOf(t2, t))
                {
                    // For example, `get${T}` & "getX" is just "getX", and Lowercase<string> & "foo" is just "foo"
                    types.RemoveAt(i);
                    break;
                }
                if (IsPatternLiteralType(t))
                    return true;
            }
        }
        return false;
    }

    // If the given list of types contains more than one union of primitive types, replace the
    // first with a union containing an intersection of those primitive types, then remove the
    // other unions and return true. Otherwise, do nothing and return false.
    private bool IntersectUnionsOfPrimitiveTypes(List<Type> types)
    {
        var index = types.FindIndex(IsPrimitiveUnion);
        if (index < 0)
            return false;
        // Remove all but the first union of primitive types and collect them in
        // the unionTypes array.
        var unionTypes = new List<Type> { types[index] };
        var i = index + 1;
        while (i < types.Count)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var t = types[i];
            if ((t.ObjectFlags & ObjectFlags.PrimitiveUnion) != 0)
            {
                unionTypes.Add(t);
                types.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
        // Return false if there was only one union of primitive types
        if (unionTypes.Count == 1)
            return false;
        // We have more than one union of primitive types, now intersect them. For each
        // type in each union we check if the type is matched in every union and if so
        // we include it in the result.
        var check = new List<Type>();
        var result = new List<Type>();
        foreach (var u in unionTypes)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            foreach (var t in u.Types())
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (InsertType(check, t))
                {
                    if (EachUnionContains(unionTypes, t))
                    {
                        // undefinedType/missingType are always sorted first so we leverage that here
                        if (t == UndefinedType && result.Count != 0 && result[0] == missingType)
                            continue;
                        if (t == missingType && result.Count != 0 && result[0] == UndefinedType)
                        {
                            result[0] = missingType;
                            continue;
                        }
                        InsertType(result, t);
                    }
                }
            }
        }
        // Finally replace the first union with the result
        types[index] = GetUnionTypeFromSortedList(result, ObjectFlags.PrimitiveUnion, null, null);
        return true;
    }

    // Check that the given type has a match in every union. A given type is matched by
    // an identical type, a literal type by its corresponding primitive type, an enum member
    // by its plain literal, and missingType by undefinedType (and vice versa).
    private bool EachUnionContains(List<Type> unionTypes, Type t)
    {
        var literal = GetMatchingNonEnumLiteral(t);
        foreach (var u in unionTypes)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (!UnionContainsType(u, t, true /*matchSymbol*/) && (literal is null || !ContainsType(u.Types(), literal)))
                return false;
        }
        return true;
    }

    private bool UnionContainsType(Type union, Type t, bool matchSymbol)
    {
        var types = union.Types();
        if (ContainsType(types, t))
            return true;
        if (t == missingType)
            return ContainsType(types, UndefinedType);
        if (t == UndefinedType)
            return ContainsType(types, missingType);
        // Boolean is itself a union, and templates need a pattern match.
        var primitive = PrimitiveLiteralBase(t.Flags & (TypeFlags.StringOrNumberLiteral | TypeFlags.Enum | TypeFlags.BigIntLiteral));
        if (primitive is null && (t.Flags & TypeFlags.UniqueESSymbol) != 0 && matchSymbol)
            primitive = EsSymbolType;
        return primitive is not null && ContainsType(types, primitive);
    }

    private List<Type> GetCrossProductIntersections(List<Type> types, IntersectionFlags flags)
    {
        var count = GetCrossProductUnionSize(types);
        var intersections = new List<Type>();
        for (var i = 0; i < count; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var constituents = new List<Type>(types);
            var n = i;
            for (var j = types.Count - 1; j >= 0; j--)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if ((types[j].Flags & TypeFlags.Union) != 0)
                {
                    var sourceTypes = types[j].Types();
                    var length = sourceTypes.Count;
                    constituents[j] = sourceTypes[n % length];
                    n /= length;
                }
            }
            var t = GetIntersectionTypeEx(constituents, flags, null);
            if ((t.Flags & TypeFlags.Never) == 0)
                intersections.Add(t);
        }
        return intersections;
    }

    private static int GetConstituentCount(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.UnionOrIntersection) == 0 || t.Alias is not null)
            return 1;
        if ((t.Flags & TypeFlags.Union) != 0 && t.AsUnionType().Origin is { } origin)
            return GetConstituentCount(origin);
        return GetConstituentCountOfTypes(t.Types());
    }

    private static int GetConstituentCountOfTypes(IReadOnlyList<Type> types) => types.Sum(GetConstituentCount);

    private void FilterTypes(List<Type> types, Func<Type, bool> predicate)
    {
        for (var i = 0; i < types.Count; i++)
            types[i] = FilterType(types[i], predicate);
    }

    internal bool IsEmptyAnonymousObjectType(Type t) =>
        (t.ObjectFlags & ObjectFlags.Anonymous) != 0 &&
        ((t.ObjectFlags & ObjectFlags.MembersResolved) != 0 && IsEmptyResolvedType(t.AsStructuredType()!) ||
         t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.TypeLiteral) != 0 && GetMembersOfSymbol(t.Symbol).Count == 0);

    internal bool IsEmptyResolvedType(StructuredType t) =>
        t != anyFunctionType && (t.Properties?.Count ?? 0) == 0 && (t.Signatures?.Count ?? 0) == 0 && (t.IndexInfos?.Count ?? 0) == 0;

    internal bool IsEmptyObjectType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Object) != 0)
            return !IsGenericMappedType(t) && IsEmptyResolvedType(ResolveStructuredTypeMembers(t));
        if ((t.Flags & TypeFlags.NonPrimitive) != 0)
            return true;
        if ((t.Flags & TypeFlags.Union) != 0)
            return t.Types().Any(IsEmptyObjectType);
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().All(IsEmptyObjectType);
        return false;
    }

    private bool IsPatternLiteralPlaceholderType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            // Return true if the intersection consists of one or more placeholders and zero or
            // more object type tags.
            var seenPlaceholder = false;
            foreach (var s in t.Types())
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if ((s.Flags & (TypeFlags.Literal | TypeFlags.Nullable)) != 0 || IsPatternLiteralPlaceholderType(s))
                    seenPlaceholder = true;
                else if ((s.Flags & TypeFlags.Object) == 0)
                    return false;
            }
            return seenPlaceholder;
        }
        return (t.Flags & (TypeFlags.Any | TypeFlags.String | TypeFlags.Number | TypeFlags.BigInt)) != 0 || IsPatternLiteralType(t);
    }

    internal bool IsPatternLiteralType(Type t) =>
        // A pattern literal type is a template literal or a string mapping type that contains only
        // non-generic pattern literal placeholders.
        (t.Flags & TypeFlags.TemplateLiteral) != 0 && t.AsTemplateLiteralType().TypeList.All(IsPatternLiteralPlaceholderType) ||
        (t.Flags & TypeFlags.StringMapping) != 0 && IsPatternLiteralPlaceholderType(t.Target()!);

    internal bool IsGenericStringLikeType(Type t) =>
        (t.Flags & (TypeFlags.TemplateLiteral | TypeFlags.StringMapping)) != 0 && !IsPatternLiteralType(t);

    internal static void ForEachType(Type t, Action<Type> f)
    {
        if ((t.Flags & TypeFlags.Union) != 0)
        {
            foreach (var u in t.Types())
                f(u);
        }
        else
        {
            f(t);
        }
    }

    internal static bool SomeType(Type t, Func<Type, bool> f) => (t.Flags & TypeFlags.Union) != 0 ? t.Types().Any(f) : f(t);

    internal static bool EveryType(Type t, Func<Type, bool> f) => (t.Flags & TypeFlags.Union) != 0 ? t.Types().All(f) : f(t);

    internal static bool SomeContainedType(Type t, Func<Type, bool> f) => (t.Flags & TypeFlags.UnionOrIntersection) != 0 ? t.Types().Any(f) : f(t);

    internal Type FilterType(Type t, Func<Type, bool> f)
    {
        if ((t.Flags & TypeFlags.Union) != 0)
        {
            var types = t.Types();
            var firstRemoved = -1;
            for (var i = 0; i < types.Count; i++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (!f(types[i]))
                {
                    if (!narrowsReference) NeedNull(types[i]);
                    firstRemoved = i;
                    break;
                }
            }
            if (firstRemoved < 0)
                return t;
            var filtered = new List<Type>(types.Take(firstRemoved));
            for (var i = firstRemoved + 1; i < types.Count; i++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                if (f(types[i]))
                    filtered.Add(types[i]);
                else if (!narrowsReference)
                    NeedNull(types[i]);
            }
            var origin = t.AsUnionType().Origin;
            Type? newOrigin = null;
            if (origin is not null && (origin.Flags & TypeFlags.Union) != 0)
            {
                // If the origin type is a (denormalized) union type, filter its non-union constituents. If that ends
                // up removing a smaller number of types than in the normalized constituent set (meaning some of the
                // filtered types are within nested unions in the origin), then we can't construct a new origin type.
                // Otherwise, if we have exactly one type left in the origin set, return that as the filtered type.
                // Otherwise, construct a new filtered origin type.
                var originTypes = origin.Types();
                var originFiltered = originTypes.Where(u => (u.Flags & TypeFlags.Union) != 0 || f(u)).ToList();
                if (originTypes.Count - originFiltered.Count == types.Count - filtered.Count)
                {
                    if (originFiltered.Count == 1)
                        return originFiltered[0];
                    newOrigin = NewUnionType(ObjectFlags.None, originFiltered);
                }
            }
            // filtering could remove intersections so `ContainsIntersections` might be forwarded "incorrectly"
            // it is purely an optimization hint so there is no harm in accidentally forwarding it
            return GetUnionTypeFromSortedList(filtered, t.AsUnionType().ObjectFlags & (ObjectFlags.PrimitiveUnion | ObjectFlags.ContainsIntersections), null, newOrigin);
        }
        if ((t.Flags & TypeFlags.Never) != 0 || f(t))
            return t;
        if (!narrowsReference) NeedNull(t);
        return NeverType;
    }

    internal Type RemoveType(Type t, Type targetType)
    {
        if ((t.Flags & TypeFlags.Union) == 0)
            return t == targetType ? NeverType : t;
        if (t.AsUnionType().Origin is { } origin && (origin.Flags & TypeFlags.Union) != 0 && ContainsType(origin.Types(), targetType))
            return FilterType(t, u => u != targetType);
        var types = t.Types();
        if (types.Count == 2)
        {
            if (targetType == types[0])
                return types[1];
            if (targetType == types[1])
                return types[0];
            return t;
        }
        var i = BinarySearch(types, targetType);
        if (i >= 0)
        {
            var filtered = new List<Type>(types);
            filtered.RemoveAt(i);
            return GetUnionTypeFromSortedList(filtered, t.AsUnionType().ObjectFlags & (ObjectFlags.PrimitiveUnion | ObjectFlags.ContainsIntersections), null, null);
        }
        return t;
    }

    internal static bool ContainsType(IReadOnlyList<Type> types, Type t) => BinarySearch(types, t) >= 0;

    // insertType: inserts t into the sorted list; true when it was not already there.
    internal static bool InsertType(List<Type> types, Type t)
    {
        var i = BinarySearch(types, t);
        if (i >= 0)
            return false;
        types.Insert(~i, t);
        return true;
    }

    private static int BinarySearch(IReadOnlyList<Type> types, Type t)
    {
        var lo = 0;
        var hi = types.Count - 1;
        while (lo <= hi)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var mid = lo + ((hi - lo) >> 1);
            var c = CompareTypes(types[mid], t);
            if (c == 0)
                return mid;
            if (c < 0)
                lo = mid + 1;
            else
                hi = mid - 1;
        }
        return ~lo;
    }

    internal static int CountTypes(Type t)
    {
        if ((t.Flags & TypeFlags.Union) != 0)
            return t.Types().Count;
        if ((t.Flags & TypeFlags.Never) != 0)
            return 0;
        return 1;
    }

    internal bool IsErrorType(Type t) =>
        // The only 'any' types that have alias symbols are those manufactured by getTypeFromTypeAliasReference for
        // a reference to an unresolved symbol. We want those to behave like the errorType.
        t == ErrorType || (t.Flags & TypeFlags.Any) != 0 && t.Alias is not null;

    private bool CheckCrossProductUnion(IReadOnlyList<Type> types)
    {
        var size = GetCrossProductUnionSize(types);
        if (size >= 100_000)
        {
            Error(currentNode, Diagnostic.Expression_produces_a_union_type_that_is_too_complex_to_represent);
            return false;
        }
        return true;
    }

    private static int GetCrossProductUnionSize(IReadOnlyList<Type> types)
    {
        var size = 1;
        foreach (var t in types)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if ((t.Flags & TypeFlags.Union) != 0)
            {
                var n = t.Types().Count;
                if (n > 0 && size > int.MaxValue / n)
                    return int.MaxValue;
                size *= n;
            }
            else if ((t.Flags & TypeFlags.Never) != 0)
            {
                return 0;
            }
        }
        return size;
    }

    // ---- cache keys ---------------------------------------------------------------------------

    private static void WriteTypes(StringBuilder b, IReadOnlyList<Type>? types)
    {
        if (types is null)
            return;
        for (var i = 0; i < types.Count; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if (i > 0)
                b.Append(',');
            var first = types[i].Id;
            b.Append(first);
            // Long tuples often repeat one argument or list consecutive type parameters.
            // Keep the first id, the step and the number of elements in each such run.
            if (i + 2 >= types.Count)
                continue;
            var step = types[i + 1].Id - first;
            if (step is not (0 or 1) || types[i + 2].Id != first + 2 * step)
                continue;
            var start = i;
            while (i + 1 < types.Count && types[i + 1].Id == types[i].Id + step)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                i++;
            }
            b.Append(step == 0 ? '=' : '+').Append(i - start + 1);
        }
    }

    private static void WriteAlias(StringBuilder b, TypeAlias? alias)
    {
        if (alias is null)
            return;
        b.Append('@').Append(alias.Symbol.Id);
        if (alias.TypeArguments is { Count: > 0 })
        {
            b.Append(':');
            WriteTypes(b, alias.TypeArguments);
        }
    }

    internal static string GetTypeListKey(IReadOnlyList<Type>? types)
    {
        var b = new StringBuilder();
        WriteTypes(b, types);
        return b.ToString();
    }

    private static string GetAliasKey(TypeAlias? alias)
    {
        var b = new StringBuilder();
        WriteAlias(b, alias);
        return b.ToString();
    }

    private static TypeKey PairKey(List<Type> types)
    {
        // Charge each element just as WriteTypes does.
        Caldril.Core.CompilationBudget.Checkpoint();
        Caldril.Core.CompilationBudget.Checkpoint();
        return new TypeKey(types[0].Id, types[1].Id);
    }

    private static TypeKey GetUnionKey(List<Type> types, Type? origin, TypeAlias? alias)
    {
        if (types.Count == 2 && origin is null && alias is null)
            return PairKey(types);
        var b = new StringBuilder();
        if (origin is null)
        {
            WriteTypes(b, types);
        }
        else if ((origin.Flags & TypeFlags.Union) != 0)
        {
            b.Append('|');
            WriteTypes(b, origin.Types());
        }
        else if ((origin.Flags & TypeFlags.Intersection) != 0)
        {
            b.Append('&');
            WriteTypes(b, origin.Types());
        }
        else if ((origin.Flags & TypeFlags.Index) != 0)
        {
            // origin type id alone is insufficient, as `keyof x` may resolve to multiple WIP values while `x` is still resolving
            b.Append('#').Append(origin.Id).Append('|');
            WriteTypes(b, types);
        }
        else
        {
            throw new InvalidOperationException("Unhandled case in getUnionKey");
        }
        WriteAlias(b, alias);
        return new TypeKey(b.ToString());
    }

    private static TypeKey GetIntersectionKey(List<Type> types, IntersectionFlags flags, TypeAlias? alias)
    {
        if (types.Count == 2 && alias is null && (flags & IntersectionFlags.NoConstraintReduction) == 0)
            return PairKey(types);
        var b = new StringBuilder();
        WriteTypes(b, types);
        if ((flags & IntersectionFlags.NoConstraintReduction) == 0)
            WriteAlias(b, alias);
        else
            b.Append('*');
        return new TypeKey(b.ToString());
    }

    private static string GetTupleKey(IReadOnlyList<TupleElementInfo> elementInfos, bool readOnly)
    {
        var b = new StringBuilder();
        foreach (var e in elementInfos)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            if ((e.Flags & ElementFlags.Required) != 0)
                b.Append('#');
            else if ((e.Flags & ElementFlags.Optional) != 0)
                b.Append('?');
            else if ((e.Flags & ElementFlags.Rest) != 0)
                b.Append('.');
            else
                b.Append('*');
            if (e.LabeledDeclaration is not null)
                b.Append('n').Append(e.LabeledDeclaration.Id);
        }
        if (readOnly)
            b.Append('!');
        return b.ToString();
    }

    private static string GetTypeAliasInstantiationKey(IReadOnlyList<Type>? typeArguments, TypeAlias? alias) => GetTypeInstantiationKey(typeArguments, alias, false);

    private static string GetTypeInstantiationKey(IReadOnlyList<Type>? typeArguments, TypeAlias? alias, bool singleSignature)
    {
        var b = new StringBuilder();
        WriteTypes(b, typeArguments);
        WriteAlias(b, alias);
        if (singleSignature)
            b.Append('!');
        return b.ToString();
    }

    private static TypeKey GetIndexedAccessKey(Type objectType, Type indexType, AccessFlags accessFlags, TypeAlias? alias)
    {
        if (accessFlags == 0 && alias is null)
            return new TypeKey(objectType.Id, indexType.Id);
        var b = new StringBuilder();
        b.Append(objectType.Id).Append(',').Append(indexType.Id).Append(',').Append(((uint)accessFlags).ToString(CultureInfo.InvariantCulture));
        WriteAlias(b, alias);
        return new TypeKey(b.ToString());
    }

    // ---- ordering (utilities.go) ------------------------------------------------------------

    internal int CompareSymbols(Symbol? s1, Symbol? s2)
    {
        if (s1 == s2)
            return 0;
        if (s1 is null)
            return 1;
        if (s2 is null)
            return -1;
        var byDeclaration = CompareNodes(GetFirstDeclaration(s1), GetFirstDeclaration(s2));
        if (byDeclaration != 0)
            return byDeclaration;
        var byName = string.CompareOrdinal(s1.Name, s2.Name);
        if (byName != 0)
            return Math.Sign(byName);
        // Fall back to symbol IDs. This is a last resort that should happen only when symbols have
        // no declaration and duplicate names.
        return s1.Id.CompareTo(s2.Id);
    }

    internal int CompareNodes(Node? n1, Node? n2)
    {
        if (n1 == n2)
            return 0;
        if (n1 is null)
            return 1;
        if (n2 is null)
            return -1;
        if (n1.Parent is not null && n1.Parent == n2.Parent)
            return n1.Pos - n2.Pos;
        var f1 = Utilities.GetSourceFileOfNode(n1);
        var f2 = Utilities.GetSourceFileOfNode(n2);
        if (f1 != f2)
        {
            // Order by index of file in the containing program
            return fileIndexMap.GetValueOrDefault(f1) - fileIndexMap.GetValueOrDefault(f2);
        }
        // In the same file, order by source position
        return n1.Pos - n2.Pos;
    }

    internal static int CompareTypes(Type? t1, Type? t2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (t1 == t2)
            return 0;
        if (t1 is null)
            return -1;
        if (t2 is null)
            return 1;
        var c = t1.Checker;
        // First sort in order of increasing type flags values.
        var byFlags = GetSortOrderFlags(t1).CompareTo(GetSortOrderFlags(t2));
        if (byFlags != 0)
            return byFlags;
        // Order named types by name and, in the case of aliased types, by alias type arguments.
        var byName = c.CompareTypeNames(t1, t2);
        if (byName != 0)
            return byName;
        // We have unnamed types or types with identical names. Now sort by data specific to the type.
        int r;
        if ((t1.Flags & (TypeFlags.Any | TypeFlags.Unknown | TypeFlags.String | TypeFlags.Number | TypeFlags.Boolean | TypeFlags.BigInt | TypeFlags.ESSymbol |
                TypeFlags.Void | TypeFlags.Undefined | TypeFlags.Null | TypeFlags.Never | TypeFlags.NonPrimitive)) != 0)
        {
            // Only distinguished by type IDs, handled below.
        }
        else if ((t1.Flags & TypeFlags.Object) != 0)
        {
            // Order instantiation expression types without relying on lazy symbol IDs.
            // Order other unnamed or identically named object types by symbol.
            if ((t1.ObjectFlags & ObjectFlags.InstantiationExpressionType) != 0 && (t2.ObjectFlags & ObjectFlags.InstantiationExpressionType) != 0)
            {
                if ((r = c.CompareNodes(GetFirstDeclaration(t1.Symbol), GetFirstDeclaration(t2.Symbol))) != 0)
                    return r;
                if ((r = c.CompareNodes(t1.AsInstantiationExpressionType().Node, t2.AsInstantiationExpressionType().Node)) != 0)
                    return r;
            }
            else if ((r = c.CompareSymbols(t1.Symbol, t2.Symbol)) != 0)
            {
                return r;
            }
            // When object types have the same or no symbol, order by kind. We order type references before other kinds.
            if ((t1.ObjectFlags & ObjectFlags.Reference) != 0 && (t2.ObjectFlags & ObjectFlags.Reference) != 0)
            {
                var r1 = t1.AsTypeReference()!;
                var r2 = t2.AsTypeReference()!;
                if ((r1.TargetType!.ObjectFlags & ObjectFlags.Tuple) != 0 && (r2.TargetType!.ObjectFlags & ObjectFlags.Tuple) != 0)
                {
                    // Tuple types have no associated symbol, instead we order by tuple element information.
                    if ((r = CompareTupleTypes(r1.TargetType.AsTupleType(), r2.TargetType.AsTupleType())) != 0)
                        return r;
                }
                // Here we know we have references to instantiations of the same type because we have matching targets.
                if (r1.Node is null && r2.Node is null)
                {
                    // Non-deferred type references with the same target are sorted by their type argument lists.
                    if ((r = CompareTypeLists(r1.ResolvedTypeArguments, r2.ResolvedTypeArguments)) != 0)
                        return r;
                }
                else
                {
                    // Deferred type references with the same target are ordered by the source location of the reference.
                    if ((r = c.CompareNodes(r1.Node, r2.Node)) != 0)
                        return r;
                    // Instantiations of the same deferred type reference are ordered by their associated type mappers
                    // (which reflect the mapping of in-scope type parameters to type arguments).
                    if ((r = CompareTypeMappers(r1.MapperField, r2.MapperField)) != 0)
                        return r;
                }
            }
            else if ((t1.ObjectFlags & ObjectFlags.Reference) != 0)
            {
                return -1;
            }
            else if ((t2.ObjectFlags & ObjectFlags.Reference) != 0)
            {
                return 1;
            }
            else
            {
                // Order unnamed non-reference object types by kind and instantiation data.
                if ((r = ((int)(t1.ObjectFlags & ObjectFlags.ObjectTypeKindMask)).CompareTo((int)(t2.ObjectFlags & ObjectFlags.ObjectTypeKindMask))) != 0)
                    return r;
                if ((t1.ObjectFlags & ObjectFlags.ReverseMapped) != 0)
                {
                    var r1 = t1.AsReverseMappedType();
                    var r2 = t2.AsReverseMappedType();
                    if ((r = CompareTypes(r1.Source, r2.Source)) != 0)
                        return r;
                    if ((r = CompareTypes(r1.MappedType, r2.MappedType)) != 0)
                        return r;
                    if ((r = CompareTypes(r1.ConstraintType, r2.ConstraintType)) != 0)
                        return r;
                }
                var m1 = ((ObjectType)t1).MapperField;
                var m2 = ((ObjectType)t2).MapperField;
                if ((t1.ObjectFlags & ObjectFlags.Mapped) != 0)
                {
                    // instantiateAnonymousType prepends a fresh type parameter mapping.
                    // Compare the effective instantiation, not the identity of that fresh parameter.
                    if (m1 is CompositeTypeMapper c1)
                        m1 = c1.M2;
                    if (m2 is CompositeTypeMapper c2)
                        m2 = c2.M2;
                }
                if ((r = CompareTypeMappers(m1, m2)) != 0)
                    return r;
            }
        }
        else if ((t1.Flags & TypeFlags.Union) != 0)
        {
            // Unions are ordered by origin and then constituent type lists.
            var o1 = t1.AsUnionType().Origin;
            var o2 = t2.AsUnionType().Origin;
            if (o1 is null && o2 is null)
            {
                if ((r = CompareTypeLists(t1.Types(), t2.Types())) != 0)
                    return r;
            }
            else if (o1 is null)
            {
                return 1;
            }
            else if (o2 is null)
            {
                return -1;
            }
            else if ((r = CompareTypes(o1, o2)) != 0)
            {
                return r;
            }
        }
        else if ((t1.Flags & TypeFlags.Intersection) != 0)
        {
            // Intersections are ordered by their constituent type lists.
            if ((r = CompareTypeLists(t1.Types(), t2.Types())) != 0)
                return r;
        }
        else if ((t1.Flags & (TypeFlags.Enum | TypeFlags.EnumLiteral | TypeFlags.UniqueESSymbol)) != 0)
        {
            // Enum members are ordered by their symbol (and thus their declaration order).
            if ((r = c.CompareSymbols(t1.Symbol, t2.Symbol)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.StringLiteral) != 0)
        {
            // String literal types are ordered by their values.
            if ((r = Math.Sign(string.CompareOrdinal(GetStringLiteralValue(t1), GetStringLiteralValue(t2)))) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.NumberLiteral) != 0)
        {
            // Numeric literal types are ordered by their values.
            if ((r = GetNumberLiteralValue(t1).CompareTo(GetNumberLiteralValue(t2))) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.BigIntLiteral) != 0)
        {
            if ((r = CompareBigInts(GetBigIntLiteralValue(t1), GetBigIntLiteralValue(t2))) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.BooleanLiteral) != 0)
        {
            var b1 = GetBooleanLiteralValue(t1);
            var b2 = GetBooleanLiteralValue(t2);
            if (b1 != b2)
                return b1 ? 1 : -1;
        }
        else if ((t1.Flags & TypeFlags.TypeParameter) != 0)
        {
            if ((r = c.CompareSymbols(t1.Symbol, t2.Symbol)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.Index) != 0)
        {
            if ((r = CompareTypes(t1.AsIndexType().TargetType, t2.AsIndexType().TargetType)) != 0)
                return r;
            if ((r = ((int)t1.AsIndexType().IndexFlags).CompareTo((int)t2.AsIndexType().IndexFlags)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.IndexedAccess) != 0)
        {
            if ((r = CompareTypes(t1.AsIndexedAccessType().ObjectType, t2.AsIndexedAccessType().ObjectType)) != 0)
                return r;
            if ((r = CompareTypes(t1.AsIndexedAccessType().IndexType, t2.AsIndexedAccessType().IndexType)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.Conditional) != 0)
        {
            if ((r = c.CompareNodes(t1.AsConditionalType().Root.Node, t2.AsConditionalType().Root.Node)) != 0)
                return r;
            if ((r = CompareTypeMappers(t1.AsConditionalType().MapperField, t2.AsConditionalType().MapperField)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.Substitution) != 0)
        {
            if ((r = CompareTypes(t1.AsSubstitutionType().BaseType, t2.AsSubstitutionType().BaseType)) != 0)
                return r;
            if ((r = CompareTypes(t1.AsSubstitutionType().SubstConstraint, t2.AsSubstitutionType().SubstConstraint)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.TemplateLiteral) != 0)
        {
            if ((r = CompareStringLists(t1.AsTemplateLiteralType().Texts, t2.AsTemplateLiteralType().Texts)) != 0)
                return r;
            if ((r = CompareTypeLists(t1.AsTemplateLiteralType().TypeList, t2.AsTemplateLiteralType().TypeList)) != 0)
                return r;
        }
        else if ((t1.Flags & TypeFlags.StringMapping) != 0)
        {
            if ((r = CompareTypes(t1.AsStringMappingType().TargetType, t2.AsStringMappingType().TargetType)) != 0)
                return r;
        }
        // Fall back to type IDs. This results in type creation order for built-in types.
        return t1.Id - t2.Id;
    }

    private static int CompareStringLists(List<string> a, List<string> b)
    {
        for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var r = string.CompareOrdinal(a[i], b[i]);
            if (r != 0)
                return Math.Sign(r);
        }
        return a.Count.CompareTo(b.Count);
    }

    private static int CompareBigInts(PseudoBigInt a, PseudoBigInt b)
    {
        var x = System.Numerics.BigInteger.Parse(a.Base10Value.Length == 0 ? "0" : a.Base10Value, CultureInfo.InvariantCulture) * (a.Negative ? -1 : 1);
        var y = System.Numerics.BigInteger.Parse(b.Base10Value.Length == 0 ? "0" : b.Base10Value, CultureInfo.InvariantCulture) * (b.Negative ? -1 : 1);
        return x.CompareTo(y);
    }

    private static long GetSortOrderFlags(Type t)
    {
        // Return TypeFlags.Enum for all enum-like unit types (they'll be sorted by their symbols)
        if ((t.Flags & (TypeFlags.EnumLiteral | TypeFlags.Enum)) != 0 && (t.Flags & TypeFlags.Union) == 0)
            return (long)TypeFlags.Enum;
        return (long)t.Flags;
    }

    private int CompareTypeNames(Type t1, Type t2)
    {
        var s1 = GetTypeNameSymbol(t1);
        var s2 = GetTypeNameSymbol(t2);
        if (s1 == s2)
            return CompareTypeLists(t1.Alias?.TypeArguments, t2.Alias?.TypeArguments);
        if (s1 is null)
            return 1;
        if (s2 is null)
            return -1;
        var r = Math.Sign(string.CompareOrdinal(s1.Name, s2.Name));
        if (r != 0)
            return r;
        // Keep distinct same-named declarations together before comparing alias arguments or structure.
        return CompareSymbols(s1, s2);
    }

    private static Symbol? GetTypeNameSymbol(Type t)
    {
        if (t.Alias is not null)
            return t.Alias.Symbol;
        if ((t.Flags & (TypeFlags.TypeParameter | TypeFlags.StringMapping)) != 0 || (t.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) != 0)
            return t.Symbol;
        return null;
    }

    private static int CompareTupleTypes(TupleType t1, TupleType t2)
    {
        if (t1 == t2)
            return 0;
        if (t1.Readonly != t2.Readonly)
            return t1.Readonly ? 1 : -1;
        if (t1.ElementInfos.Count != t2.ElementInfos.Count)
            return t1.ElementInfos.Count - t2.ElementInfos.Count;
        for (var i = 0; i < t1.ElementInfos.Count; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var c = ((int)t1.ElementInfos[i].Flags).CompareTo((int)t2.ElementInfos[i].Flags);
            if (c != 0)
                return c;
        }
        for (var i = 0; i < t1.ElementInfos.Count; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var c = CompareElementLabels(t1.ElementInfos[i].LabeledDeclaration, t2.ElementInfos[i].LabeledDeclaration);
            if (c != 0)
                return c;
        }
        return 0;
    }

    private static int CompareElementLabels(Node? n1, Node? n2)
    {
        if (n1 == n2)
            return 0;
        if (n1 is null)
            return -1;
        if (n2 is null)
            return 1;
        return Math.Sign(string.CompareOrdinal(n1.Name()!.Text, n2.Name()!.Text));
    }

    private static int CompareTypeLists(IReadOnlyList<Type>? s1, IReadOnlyList<Type>? s2)
    {
        var l1 = s1?.Count ?? 0;
        var l2 = s2?.Count ?? 0;
        if (l1 != l2)
            return l1 - l2;
        for (var i = 0; i < l1; i++)
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var c = CompareTypes(s1![i], s2![i]);
            if (c != 0)
                return c;
        }
        return 0;
    }

    private static int CompareTypeMappers(TypeMapper? m1, TypeMapper? m2)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (m1 == m2)
            return 0;
        if (m1 is null)
            return 1;
        if (m2 is null)
            return -1;
        var kind1 = ComparableMapperKind(m1.Kind);
        var kind2 = ComparableMapperKind(m2.Kind);
        if (kind1 != kind2)
            return (int)kind1 - (int)kind2;
        switch (kind1)
        {
            case TypeMapperKind.Simple:
            {
                var a = (SimpleTypeMapper)m1;
                var b = (SimpleTypeMapper)m2;
                var c = CompareTypes(a.Source, b.Source);
                return c != 0 ? c : CompareTypes(a.Target, b.Target);
            }
            case TypeMapperKind.Array:
            {
                var a = (ArrayTypeMapper)m1;
                var b = (ArrayTypeMapper)m2;
                var c = CompareTypeLists(a.Sources, b.Sources);
                return c != 0 ? c : CompareTypeLists(a.Targets, b.Targets);
            }
            case TypeMapperKind.Merged:
            {
                var a = (MergedTypeMapper)m1;
                var b = (MergedTypeMapper)m2;
                var c = CompareTypeMappers(a.M1, b.M1);
                return c != 0 ? c : CompareTypeMappers(a.M2, b.M2);
            }
        }
        return 0;
    }

    // Only simple, array, and merged mappers have a structural ordering; all other
    // kinds compare as equal.
    private static TypeMapperKind ComparableMapperKind(TypeMapperKind kind) =>
        kind is TypeMapperKind.Simple or TypeMapperKind.Array or TypeMapperKind.Merged ? kind : TypeMapperKind.Unknown;

    private sealed class TypeComparer : IComparer<Type>
    {
        public static readonly TypeComparer Instance = new();

        public int Compare(Type? x, Type? y) => CompareTypes(x, y);
    }
}
