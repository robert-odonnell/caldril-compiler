// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// instantiateType, instantiateTypeWithAlias, getActiveMapperCacheKey, pushActiveMapper,
// popActiveMapper, findActiveMapper, couldContainTypeVariablesWorker, isModuleWrapperSymbol,
// isNonGenericTopLevelType,
// instantiateTypeWorker, getObjectTypeInstantiation, isTypeParameterPossiblyReferenced,
// instantiateAnonymousType, getConditionalTypeInstantiation, cloneTypeParameter,
// getHomomorphicTypeVariable, instantiateMappedType, getMappedTypeConstituentInstantiation,
// hasArrayOrTypeTypeConstraint, instantiateMappedArrayType, instantiateMappedTupleType,
// instantiateMappedTypeTemplate, getModifiedReadonlyState, getTypeParameterFromMappedType,
// getConstraintTypeFromMappedType, getNameTypeFromMappedType, getTemplateTypeFromMappedType,
// isMappedTypeWithKeyofConstraintDeclaration, getConstraintDeclarationForMappedType,
// getApparentMappedTypeKeys, forEachMappedTypePropertyKeyTypeAndIndexSignatureKeyType,
// instantiateTypeAlias, instantiateTypes, instantiateSymbols, instantiateSignatures,
// instantiateIndexInfos, instantiateList, getPermissiveInstantiation, getRestrictiveInstantiation,
// getRestrictiveTypeParameter, restrictiveMapperWorker, permissiveMapperWorker,
// getUniqueLiteralTypeForTypeParameter, getDistributedTypeParameter, isInDistributiveContext,
// getDistributedTypeFromTypeParameter, getNonDistributedConditionalType,
// getNonDistributedTypeParameter, isSimpleIdentifierTypeReference.
// Also ported: upstream eebb8dc407 "Fixed mapped types not being considered as homomorphic with
// substitution constraints" (#63905) — getHomomorphicTypeVariable.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Reverse mapped types are instantiated by instantiateReverseMappedType
// (Checker.Inference.cs).

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly List<TypeMapper> activeMappers = [];
    private readonly List<Dictionary<string, Type>> activeTypeMappersCaches = [];

    public Type? InstantiateType(Type? t, TypeMapper? m)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return InstantiateTypeWithAlias(t, m, null);
    }

    internal Type? InstantiateTypeWithAlias(Type? t, TypeMapper? m, TypeAlias? alias)
    {
        if (t is null || m is null || !(CouldContainTypeVariables(t) || t.Alias?.TypeArguments is { Count: > 0 } aliasArguments && aliasArguments.Any(CouldContainTypeVariables)))
            return t;
        ThrowIfCancellationRequested();
        if (instantiationStack.Count == 100 || instantiationCount >= 5_000_000)
        {
            ReportInstantiationLimit();
            return ErrorType;
        }
        var index = activeMappers.LastIndexOf(m);
        string? key = null;
        if (index == -1)
        {
            activeMappers.Add(m);
            activeTypeMappersCaches.Add(new Dictionary<string, Type>(StringComparer.Ordinal));
        }
        else
        {
            key = alias is null ? t.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) : t.Id + GetAliasKey(alias);
            if (activeTypeMappersCaches[index].TryGetValue(key, out var cachedType))
                return cachedType;
        }
        TotalInstantiationCount++;
        instantiationCount++;
        instantiationStack.Add(t);
        var result = InstantiateTypeWorker(t, m, alias);
        if (index == -1)
        {
            activeMappers.RemoveAt(activeMappers.Count - 1);
            activeTypeMappersCaches.RemoveAt(activeTypeMappersCaches.Count - 1);
        }
        else
        {
            activeTypeMappersCaches[index][key!] = result;
        }
        instantiationStack.RemoveAt(instantiationStack.Count - 1);
        return result;
    }

    private void ReportInstantiationLimit()
    {
        var occurrences = new Dictionary<Type, int>();
        var names = new List<string>();
        foreach (var type in instantiationStack)
        {
            var count = occurrences[type] = occurrences.GetValueOrDefault(type) + 1;
            if (count != 3 || (type.Alias?.Symbol ?? type.Symbol) is not { } symbol ||
                symbol.Name.Length == 0 || symbol.Name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal))
                continue;
            var name = SymbolToString(symbol);
            if (!names.Contains(name, StringComparer.Ordinal))
                names.Add(name);
        }
        if (names.Count == 0)
            Error(currentNode, Diagnostic.Type_instantiation_is_excessively_deep_and_possibly_infinite);
        else if (names.Count == 1)
            Error(currentNode, Diagnostic.Instantiations_of_type_0_appear_infinitely_circular, names[0]);
        else
            Error(currentNode, Diagnostic.Instantiations_of_the_following_types_appear_infinitely_circular_Colon_0,
                string.Join(", ", names.Select(static name => $"'{name}'")));
    }

    internal bool CouldContainTypeVariables(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.StructuredOrInstantiable) == 0)
            return false;
        var objectFlags = t.ObjectFlags;
        if ((objectFlags & ObjectFlags.CouldContainTypeVariablesComputed) != 0)
            return (objectFlags & ObjectFlags.CouldContainTypeVariables) != 0;
        var result = (t.Flags & TypeFlags.Instantiable) != 0 ||
            (t.Flags & TypeFlags.Object) != 0 && !IsNonGenericTopLevelType(t) &&
            ((objectFlags & ObjectFlags.Reference) != 0 && (t.AsTypeReference()!.Node is not null || GetTypeArguments(t).Any(CouldContainTypeVariables)) ||
             (objectFlags & ObjectFlags.Anonymous) != 0 && t.Symbol is not null &&
             (t.Symbol.Flags & (SymbolFlags.Function | SymbolFlags.Method | SymbolFlags.Class | SymbolFlags.TypeLiteral | SymbolFlags.ObjectLiteral)) != 0 &&
             t.Symbol.Declarations is not null && !IsModuleWrapperSymbol(t.Symbol) ||
             (objectFlags & (ObjectFlags.Mapped | ObjectFlags.ReverseMapped | ObjectFlags.ObjectRestType | ObjectFlags.InstantiationExpressionType)) != 0) ||
            (t.Flags & TypeFlags.UnionOrIntersection) != 0 && (t.Flags & TypeFlags.EnumLiteral) == 0 && !IsNonGenericTopLevelType(t) && t.Types().Any(CouldContainTypeVariables);
        t.ObjectFlags |= ObjectFlags.CouldContainTypeVariablesComputed | (result ? ObjectFlags.CouldContainTypeVariables : 0);
        return result;
    }

    // A synthetic default wrapper inherits the module's declarations. The
    // module cannot capture a surrounding type parameter, even if individual
    // exports have their own type parameters.
    private static bool IsModuleWrapperSymbol(Symbol symbol) =>
        symbol.Declarations is [{ Kind: Kind.SourceFile or Kind.ModuleDeclaration }, ..];

    private static bool IsNonGenericTopLevelType(Type t)
    {
        if (t.Alias is not null && (t.Alias.TypeArguments?.Count ?? 0) == 0)
        {
            var declaration = GetDeclarationOfKind(t.Alias.Symbol, Kind.TypeAliasDeclaration) ?? GetDeclarationOfKind(t.Alias.Symbol, Kind.JSTypeAliasDeclaration);
            if (declaration is null)
                return false;
            // ast.FindAncestorOrQuit: a source file is found, a module declaration is passed, any
            // other node quits.
            for (var n = declaration.Parent; n is not null; n = n.Parent)
            {
                if (n.Kind == Kind.SourceFile)
                    return true;
                if (n.Kind != Kind.ModuleDeclaration)
                    return false;
            }
        }
        return false;
    }

    private Type InstantiateTypeWorker(Type t, TypeMapper m, TypeAlias? alias)
    {
        var flags = t.Flags;
        if ((flags & TypeFlags.TypeParameter) != 0)
            return TypeMapper.GetMappedType(t, m);
        if ((flags & TypeFlags.Object) != 0)
        {
            var objectFlags = t.ObjectFlags;
            if ((objectFlags & (ObjectFlags.Reference | ObjectFlags.Anonymous | ObjectFlags.Mapped)) != 0)
            {
                if ((objectFlags & ObjectFlags.Reference) != 0 && t.AsTypeReference()!.Node is null)
                {
                    var resolvedTypeArguments = t.AsTypeReference()!.ResolvedTypeArguments!;
                    var newTypeArguments = InstantiateTypes(resolvedTypeArguments, m)!;
                    if (ReferenceEquals(newTypeArguments, resolvedTypeArguments))
                        return t;
                    return CreateNormalizedTypeReference(t.Target()!, newTypeArguments);
                }
                if ((objectFlags & ObjectFlags.ReverseMapped) != 0)
                    return InstantiateReverseMappedType(t, m);
                if (joinedClasses.TryGetValue(t, out var @class))
                    return JoinView(InstantiateTypeWorker(@class, m, null));   // Profile/Checker.JoinViews.cs
                return GetObjectTypeInstantiation(t, m, alias);
            }
            return t;
        }
        if ((flags & TypeFlags.UnionOrIntersection) != 0)
        {
            var source = t;
            if ((t.Flags & TypeFlags.Union) != 0 && t.AsUnionType().Origin is { } origin && (origin.Flags & TypeFlags.UnionOrIntersection) != 0)
                source = origin;
            var types = source.Types();
            var newTypes = InstantiateTypes(types, m)!;
            if (ReferenceEquals(newTypes, types) && alias?.Symbol == t.Alias?.Symbol)
                return t;
            alias ??= InstantiateTypeAlias(t.Alias, m);
            if ((source.Flags & TypeFlags.Intersection) != 0)
                return GetIntersectionTypeEx(newTypes, IntersectionFlags.None, alias);
            return GetUnionTypeEx(newTypes, UnionReduction.Literal, alias, null);
        }
        if ((flags & TypeFlags.Index) != 0)
            return GetIndexType(InstantiateType(t.Target()!, m)!);
        if ((flags & TypeFlags.IndexedAccess) != 0)
        {
            alias ??= InstantiateTypeAlias(t.Alias, m);
            var d = t.AsIndexedAccessType();
            return GetIndexedAccessTypeEx(InstantiateType(d.ObjectType, m)!, InstantiateType(d.IndexType, m)!, d.AccessFlags, null, alias);
        }
        if ((flags & TypeFlags.TemplateLiteral) != 0)
            return GetTemplateLiteralType(t.AsTemplateLiteralType().Texts, InstantiateTypes(t.AsTemplateLiteralType().TypeList, m)!);
        if ((flags & TypeFlags.StringMapping) != 0)
            return GetStringMappingType(t.Symbol!, InstantiateType(t.AsStringMappingType().TargetType, m)!);
        if ((flags & TypeFlags.Conditional) != 0)
            return GetConditionalTypeInstantiation(t, CombineTypeMappers(t.AsConditionalType().MapperField, m)!, false, alias);
        if ((flags & TypeFlags.Substitution) != 0)
        {
            var newBaseType = InstantiateType(t.AsSubstitutionType().BaseType, m)!;
            if (IsNoInferType(t))
                return GetNoInferType(newBaseType);
            var newConstraint = InstantiateType(t.AsSubstitutionType().SubstConstraint, m)!;
            if ((newBaseType.Flags & TypeFlags.TypeVariable) != 0 && IsGenericType(newConstraint))
                return GetSubstitutionType(newBaseType, newConstraint);
            if ((newConstraint.Flags & TypeFlags.AnyOrUnknown) != 0 || IsTypeAssignableTo(GetRestrictiveInstantiation(newBaseType), GetRestrictiveInstantiation(newConstraint)))
                return newBaseType;
            if ((newBaseType.Flags & TypeFlags.TypeVariable) != 0)
                return GetSubstitutionType(newBaseType, newConstraint);
            return GetIntersectionType([newConstraint, newBaseType]);
        }
        return t;
    }

    private Type GetObjectTypeInstantiation(Type t, TypeMapper m, TypeAlias? alias)
    {
        Node declaration;
        if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
            declaration = t.AsTypeReference()!.Node!; // Deferred type reference
        else if ((t.ObjectFlags & ObjectFlags.InstantiationExpressionType) != 0)
            declaration = t.AsInstantiationExpressionType().Node!;
        else
            declaration = t.Symbol!.Declarations![0];
        var links = TypeNodeLinksOf(declaration);
        Type target;
        if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
            target = links.ResolvedType!;
        else if ((t.ObjectFlags & ObjectFlags.Instantiated) != 0)
            target = t.Target()!;
        else
            target = t;
        if (links.OuterTypeParameters is null)
        {
            var computed = GetOuterTypeParameters(declaration, true) ?? [];
            if ((target.Alias?.TypeArguments?.Count ?? 0) == 0)
            {
                if ((t.ObjectFlags & (ObjectFlags.Reference | ObjectFlags.InstantiationExpressionType)) != 0)
                    computed = [.. computed.Where(tp => IsTypeParameterPossiblyReferenced(tp, declaration))];
                else if ((target.Symbol!.Flags & (SymbolFlags.Method | SymbolFlags.TypeLiteral)) != 0)
                    computed = [.. computed.Where(tp => t.Symbol!.Declarations!.Any(d => IsTypeParameterPossiblyReferenced(tp, d)))];
            }
            links.OuterTypeParameters = computed;
        }
        var typeParameters = links.OuterTypeParameters!;
        if (typeParameters.Count == 0)
            return t;
        var typeArguments = typeParameters.Select(tp => MapTypeWithCompositeMapper(tp, t.Mapper(), m)).ToList();
        var newAlias = alias ?? InstantiateTypeAlias(t.Alias, m);
        var data = (ObjectType)target;
        var key = GetTypeInstantiationKey(typeArguments, newAlias, (t.ObjectFlags & ObjectFlags.SingleSignatureType) != 0);
        if (data.Instantiations is null)
        {
            data.Instantiations = new Dictionary<string, Type>(StringComparer.Ordinal);
            if (!IsInDistributiveContext(declaration, null))
                data.Instantiations[GetTypeInstantiationKey(typeParameters, target.Alias, false)] = target;
        }
        if (!data.Instantiations.TryGetValue(key, out var result))
        {
            var newMapper = TypeMapper.NewTypeMapper(typeParameters, typeArguments);
            if ((target.ObjectFlags & ObjectFlags.SingleSignatureType) != 0)
                newMapper = CombineTypeMappers(newMapper, m)!;
            if ((target.ObjectFlags & ObjectFlags.Reference) != 0)
                result = CreateDeferredTypeReference(t.Target()!, t.AsTypeReference()!.Node!, newMapper, newAlias);
            else if ((target.ObjectFlags & ObjectFlags.Mapped) != 0)
                result = InstantiateMappedType(target, typeParameters, newMapper, newAlias);
            else
                result = InstantiateAnonymousType(target, newMapper, newAlias);
            data.Instantiations[key] = result;
            if ((result.Flags & TypeFlags.ObjectFlagsType) != 0 && (result.ObjectFlags & ObjectFlags.CouldContainTypeVariablesComputed) == 0)
            {
                var resultCouldContainObjectFlags = typeArguments.Any(CouldContainTypeVariables);
                if ((result.ObjectFlags & (ObjectFlags.Mapped | ObjectFlags.Anonymous | ObjectFlags.Reference)) != 0)
                    result.ObjectFlags |= ObjectFlags.CouldContainTypeVariablesComputed | (resultCouldContainObjectFlags ? ObjectFlags.CouldContainTypeVariables : 0);
                else
                    result.ObjectFlags |= !resultCouldContainObjectFlags ? ObjectFlags.CouldContainTypeVariablesComputed : 0;
            }
        }
        return result;
    }

    private bool IsTypeParameterPossiblyReferenced(Type tp, Node node)
    {
        bool ContainsReference(Node n)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (n.Kind)
            {
                case Kind.ThisType:
                    return tp.AsTypeParameter().IsThisType;
                case Kind.TypeReference:
                    if (!tp.AsTypeParameter().IsThisType && n.TypeArguments().Count == 0 && GetSymbolFromTypeReference(n) == tp.Symbol)
                        return true;
                    break;
                case Kind.TypeQuery:
                {
                    var entityName = n.Expression()!;
                    var firstIdentifier = GetFirstIdentifier(entityName);
                    if (firstIdentifier.Text != "this")
                    {
                        var firstIdentifierSymbol = GetResolvedSymbol(firstIdentifier);
                        var tpDeclaration = tp.Symbol!.Declarations![0];
                        Node? tpScope = null;
                        if (tpDeclaration.Kind == Kind.TypeParameter)
                            tpScope = tpDeclaration.Parent;
                        else if (tp.AsTypeParameter().IsThisType)
                            tpScope = tpDeclaration;
                        if (tpScope is not null)
                            return (firstIdentifierSymbol.Declarations ?? []).Any(d => IsNodeDescendantOf(d, tpScope)) || n.TypeArguments().Any(ContainsReference);
                    }
                    return true;
                }
                case Kind.MethodDeclaration:
                case Kind.MethodSignature:
                {
                    var returnType = n.Type();
                    return returnType is null && n.Body() is not null ||
                        n.TypeParameters().Any(ContainsReference) ||
                        n.Parameters().Any(ContainsReference) ||
                        returnType is not null && ContainsReference(returnType);
                }
            }
            return n.Children.Any(ContainsReference);
        }
        if (tp.Symbol?.Declarations is { Count: 1 } declarations)
        {
            var container = declarations[0].Parent;
            for (var n = node; n != container; n = n.Parent)
            {
                if (n is null || n.Kind == Kind.Block || n.Kind == Kind.ConditionalType && ContainsReference(n.ExtendsTypeSlot!))
                    return true;
            }
            return ContainsReference(node);
        }
        return true;
    }

    private static bool IsNodeDescendantOf(Node node, Node ancestor)
    {
        for (Node? n = node; n is not null; n = n.Parent)
        {
            if (n == ancestor)
                return true;
        }
        return false;
    }

    private Type InstantiateAnonymousType(Type t, TypeMapper m, TypeAlias? alias)
    {
        var result = NewObjectType(t.ObjectFlags & ~(ObjectFlags.CouldContainTypeVariablesComputed | ObjectFlags.CouldContainTypeVariables) | ObjectFlags.Instantiated, t.Symbol);
        if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
        {
            result.AsMappedType().Declaration = t.AsMappedType().Declaration;
            var origTypeParameter = GetTypeParameterFromMappedType(t);
            var freshTypeParameter = CloneTypeParameter(origTypeParameter);
            result.AsMappedType().TypeParameter = freshTypeParameter;
            m = CombineTypeMappers(new SimpleTypeMapper(origTypeParameter, freshTypeParameter), m)!;
            freshTypeParameter.AsTypeParameter().MapperField = m;
        }
        else if ((t.ObjectFlags & ObjectFlags.InstantiationExpressionType) != 0)
        {
            result.AsInstantiationExpressionType().Node = t.AsInstantiationExpressionType().Node;
        }
        alias ??= InstantiateTypeAlias(t.Alias, m);
        result.Alias = alias;
        if (alias?.TypeArguments is { Count: > 0 } aliasArguments)
            result.ObjectFlags |= GetPropagatingFlagsOfTypes(aliasArguments, TypeFlags.None);
        var d = (ObjectType)result;
        d.TargetType = t;
        d.MapperField = m;
        return result;
    }

    internal Type GetConditionalTypeInstantiation(Type t, TypeMapper mapper, bool forConstraint, TypeAlias? alias)
    {
        var root = t.AsConditionalType().Root;
        if (root.OuterTypeParameters is { Count: > 0 } outerTypeParameters)
        {
            var typeArguments = outerTypeParameters.Select(mapper.Map).ToList();
            var key = GetTypeListKey(typeArguments) + GetAliasKey(alias) + (forConstraint ? "!" : "");
            root.Instantiations ??= new Dictionary<string, Type>(StringComparer.Ordinal);
            if (!root.Instantiations.TryGetValue(key, out var result))
            {
                var newMapper = TypeMapper.NewTypeMapper(outerTypeParameters, typeArguments);
                var checkType = root.CheckType;
                var distributionType = root.IsDistributive ? GetReducedType(TypeMapper.GetMappedType(checkType, newMapper)) : null;
                if (distributionType is not null && checkType != distributionType && (distributionType.Flags & (TypeFlags.Union | TypeFlags.Never)) != 0)
                    result = MapTypeWithAlias(distributionType, u => GetConditionalType(root, TypeMapper.PrependTypeMapping(checkType, u, newMapper), forConstraint, null), alias)!;
                else
                    result = GetConditionalType(root, newMapper, forConstraint, alias);
                root.Instantiations[key] = result;
            }
            return result;
        }
        return t;
    }

    internal Type CloneTypeParameter(Type tp)
    {
        var result = NewTypeParameter(tp.Symbol);
        result.AsTypeParameter().TargetType = tp;
        return result;
    }

    internal Type? GetHomomorphicTypeVariable(Type t)
    {
        var constraintType = GetActualTypeVariable(GetConstraintTypeFromMappedType(t));
        if ((constraintType.Flags & TypeFlags.Index) != 0)
        {
            var typeVariable = GetActualTypeVariable(constraintType.AsIndexType().TargetType);
            if ((typeVariable.Flags & TypeFlags.TypeParameter) != 0)
                return typeVariable;
        }
        return null;
    }

    private Type InstantiateMappedType(Type t, List<Type> typeParameters, TypeMapper m, TypeAlias? alias)
    {
        var d = t.AsMappedType();
        var typeVariable = GetHomomorphicTypeVariable(t);
        Type? InstantiateConstituent(Type s)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if ((s.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.InstantiableNonPrimitive | TypeFlags.Object | TypeFlags.Intersection)) == 0 || s == wildcardType || IsErrorType(s))
                return s;
            if (d.Declaration.NameTypeSlot is null)
            {
                if (IsArrayType(s) || (s.Flags & TypeFlags.Any) != 0 && FindResolutionCycleStartIndex(typeVariable!, TypeSystemPropertyName.ResolvedBaseConstraint) < 0 && HasArrayOrTypeTypeConstraint(typeVariable!))
                    return InstantiateMappedArrayType(s, t, TypeMapper.PrependTypeMapping(typeVariable!, s, m));
                if (IsTupleType(s))
                    return InstantiateMappedTupleType(s, t, typeVariable!, m);
                if (IsArrayOrTupleOrIntersection(s))
                    return GetIntersectionType([.. s.Types().Select(u => InstantiateConstituent(u)!)]);
            }
            return GetMappedTypeConstituentInstantiation(t, typeParameters, typeVariable!, s, m);
        }
        if (typeVariable is not null)
        {
            var mappedTypeVariable = InstantiateType(typeVariable, m)!;
            if (typeVariable != mappedTypeVariable)
                return MapTypeWithAlias(GetReducedType(mappedTypeVariable), InstantiateConstituent, alias)!;
        }
        if (InstantiateType(GetConstraintTypeFromMappedType(t), m) == wildcardType)
            return wildcardType;
        return InstantiateAnonymousType(t, m, alias);
    }

    private Type GetMappedTypeConstituentInstantiation(Type t, List<Type> typeParameters, Type typeVariable, Type s, TypeMapper m)
    {
        var mapper = TypeMapper.PrependTypeMapping(typeVariable, s, m);
        if (mapper.Map(typeVariable) != s)
            return InstantiateAnonymousType(t, mapper, null);
        var alias = InstantiateTypeAlias(t.Alias, mapper);
        var key = GetTypeInstantiationKey(typeParameters.Select(mapper.Map).ToList(), alias, false);
        var data = (ObjectType)t;
        data.Instantiations ??= new Dictionary<string, Type>(StringComparer.Ordinal);
        if (!data.Instantiations.TryGetValue(key, out var result))
        {
            result = InstantiateAnonymousType(t, mapper, alias);
            data.Instantiations[key] = result;
        }
        return result;
    }

    private bool HasArrayOrTypeTypeConstraint(Type typeVariable)
    {
        var constraint = GetConstraintOfTypeParameter(typeVariable);
        return constraint is not null && EveryType(constraint, IsArrayOrTupleType);
    }

    private Type InstantiateMappedArrayType(Type arrayType, Type mappedType, TypeMapper m)
    {
        var elementType = InstantiateMappedTypeTemplate(mappedType, NumberType, true, m);
        if (IsErrorType(elementType))
            return ErrorType;
        return CreateArrayTypeEx(elementType, GetModifiedReadonlyState(IsReadonlyArrayType(arrayType), GetMappedTypeModifiers(mappedType)));
    }

    private Type InstantiateMappedTupleType(Type tupleType, Type mappedType, Type typeVariable, TypeMapper m)
    {
        var elementInfos = tupleType.TargetTupleType().ElementInfos;
        var fixedLength = tupleType.TargetTupleType().FixedLength;
        var fixedMapper = fixedLength != 0 ? TypeMapper.PrependTypeMapping(typeVariable, tupleType, m) : m;
        var modifiers = GetMappedTypeModifiers(mappedType);
        var elementTypes = GetElementTypes(tupleType);
        var newElementTypes = new List<Type>(elementTypes.Count);
        var newElementInfos = new List<TupleElementInfo>(elementInfos);
        for (var i = 0; i < elementTypes.Count; i++)
        {
            var e = elementTypes[i];
            var flags = elementInfos[i].Flags;
            Type mapped;
            if (i < fixedLength)
                mapped = InstantiateMappedTypeTemplate(mappedType, GetStringLiteralType(i.ToString(System.Globalization.CultureInfo.InvariantCulture)), (flags & ElementFlags.Optional) != 0, fixedMapper);
            else if ((flags & ElementFlags.Variadic) != 0)
                mapped = InstantiateType(mappedType, TypeMapper.PrependTypeMapping(typeVariable, e, m))!;
            else
                mapped = GetElementTypeOfArrayType(InstantiateType(mappedType, TypeMapper.PrependTypeMapping(typeVariable, CreateArrayType(e), m))!) ?? UnknownType;
            if ((modifiers & MappedTypeModifiers.IncludeOptional) != 0)
            {
                if ((flags & ElementFlags.Required) != 0)
                    newElementInfos[i] = newElementInfos[i] with { Flags = ElementFlags.Optional };
            }
            else if ((modifiers & MappedTypeModifiers.ExcludeOptional) != 0)
            {
                if ((flags & ElementFlags.Optional) != 0)
                    newElementInfos[i] = newElementInfos[i] with { Flags = ElementFlags.Required };
            }
            newElementTypes.Add(mapped);
        }
        var newReadonly = GetModifiedReadonlyState(tupleType.TargetTupleType().Readonly, GetMappedTypeModifiers(mappedType));
        if (newElementTypes.Contains(ErrorType))
            return ErrorType;
        return CreateTupleTypeEx(newElementTypes, newElementInfos, newReadonly);
    }

    private Type InstantiateMappedTypeTemplate(Type t, Type key, bool isOptional, TypeMapper m)
    {
        var templateMapper = TypeMapper.AppendTypeMapping(m, GetTypeParameterFromMappedType(t), key);
        var propType = InstantiateType(GetTemplateTypeFromMappedType(t.AsMappedType().TargetType ?? t), templateMapper)!;
        var modifiers = GetMappedTypeModifiers(t);
        if (strictNullChecks && (modifiers & MappedTypeModifiers.IncludeOptional) != 0 && !MaybeTypeOfKind(propType, TypeFlags.Undefined | TypeFlags.Void))
            return GetOptionalType(propType, true);
        if (strictNullChecks && (modifiers & MappedTypeModifiers.ExcludeOptional) != 0 && isOptional)
            return RemoveMissingOrUndefinedType(propType);
        return propType;
    }

    private static bool GetModifiedReadonlyState(bool state, MappedTypeModifiers modifiers)
    {
        if ((modifiers & MappedTypeModifiers.IncludeReadonly) != 0)
            return true;
        if ((modifiers & MappedTypeModifiers.ExcludeReadonly) != 0)
            return false;
        return state;
    }

    internal Type GetTypeParameterFromMappedType(Type t)
    {
        var m = t.AsMappedType();
        return m.TypeParameter ??= GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(m.Declaration.TypeParameterSlot!)!);
    }

    internal Type GetConstraintTypeFromMappedType(Type t)
    {
        var m = t.AsMappedType();
        return m.ConstraintType ??= GetConstraintOfTypeParameter(GetTypeParameterFromMappedType(t)) ?? ErrorType;
    }

    internal Type? GetNameTypeFromMappedType(Type t)
    {
        var m = t.AsMappedType();
        if (m.Declaration.NameTypeSlot is null)
            return null;
        return m.NameType ??= InstantiateType(GetTypeFromTypeNode(m.Declaration.NameTypeSlot), m.MapperField);
    }

    internal Type GetTemplateTypeFromMappedType(Type t)
    {
        var m = t.AsMappedType();
        if (m.TemplateType is null)
        {
            m.TemplateType = m.Declaration.Type() is { } typeNode
                ? InstantiateType(AddOptionalityEx(GetTypeFromTypeNode(typeNode), true, (GetMappedTypeModifiers(t) & MappedTypeModifiers.IncludeOptional) != 0), m.MapperField)
                : ErrorType;
        }
        return m.TemplateType!;
    }

    private static bool IsMappedTypeWithKeyofConstraintDeclaration(Type t)
    {
        var constraintDeclaration = GetConstraintDeclarationForMappedType(t);
        return constraintDeclaration is not null && constraintDeclaration.Kind == Kind.TypeOperator && constraintDeclaration.OperatorKind == Kind.KeyOfKeyword;
    }

    private static Node? GetConstraintDeclarationForMappedType(Type t) => t.AsMappedType().Declaration.TypeParameterSlot!.ConstraintSlot;

    private Type GetApparentMappedTypeKeys(Type nameType, Type targetType)
    {
        var modifiersType = GetApparentType(GetModifiersTypeFromMappedType(targetType));
        var mappedKeys = new List<Type>();
        ForEachMappedTypePropertyKeyTypeAndIndexSignatureKeyType(modifiersType, TypeFlags.StringOrNumberLiteralOrUnique, false, t =>
            mappedKeys.Add(InstantiateType(nameType, TypeMapper.AppendTypeMapping(targetType.Mapper(), GetTypeParameterFromMappedType(targetType), t))!));
        return GetUnionType(mappedKeys);
    }

    private void ForEachMappedTypePropertyKeyTypeAndIndexSignatureKeyType(Type t, TypeFlags include, bool stringsOnly, Action<Type> cb)
    {
        foreach (var prop in GetPropertiesOfType(t))
            cb(GetLiteralTypeFromProperty(prop, include, false));
        if ((t.Flags & TypeFlags.Any) != 0)
        {
            cb(StringType);
        }
        else
        {
            foreach (var info in GetIndexInfosOfType(t))
            {
                if (!stringsOnly || (info.KeyType.Flags & (TypeFlags.String | TypeFlags.TemplateLiteral)) != 0)
                    cb(info.KeyType);
            }
        }
    }

    private TypeAlias? InstantiateTypeAlias(TypeAlias? alias, TypeMapper m) =>
        alias is null ? null : new TypeAlias(alias.Symbol, InstantiateTypes(alias.TypeArguments, m));

    internal List<Type>? InstantiateTypes(IReadOnlyList<Type>? types, TypeMapper? m) =>
        InstantiateList(types, m, static (c, t, mapper) => c.InstantiateType(t, mapper)!);

    internal List<Symbol> InstantiateSymbols(IReadOnlyList<Symbol> symbols, TypeMapper m) =>
        InstantiateList(symbols, m, static (c, s, mapper) => c.InstantiateSymbol(s, mapper)!) ?? [];

    internal List<Signature>? InstantiateSignatures(IReadOnlyList<Signature>? signatures, TypeMapper m) =>
        InstantiateList(signatures, m, static (c, s, mapper) => c.InstantiateSignature(s, mapper!));

    internal List<IndexInfo>? InstantiateIndexInfos(IReadOnlyList<IndexInfo>? indexInfos, TypeMapper m) =>
        InstantiateList(indexInfos, m, static (c, info, mapper) => c.InstantiateIndexInfo(info, mapper!));

    // instantiateList: returns the input list itself when nothing changed (callers compare by identity).
    private List<T>? InstantiateList<T>(IReadOnlyList<T>? values, TypeMapper? m, Func<Checker, T, TypeMapper?, T> instantiator) where T : class
    {
        if (values is null)
            return null;
        for (var i = 0; i < values.Count; i++)
        {
            var value = values[i];
            var mapped = instantiator(this, value, m);
            if (mapped != value)
            {
                var result = new List<T>(values.Count);
                for (var j = 0; j < i; j++)
                    result.Add(values[j]);
                result.Add(mapped);
                for (var j = i + 1; j < values.Count; j++)
                    result.Add(instantiator(this, values[j], m));
                return result;
            }
        }
        return values as List<T> ?? [.. values];
    }

    internal Type GetPermissiveInstantiation(Type t)
    {
        if ((t.Flags & (TypeFlags.Primitive | TypeFlags.AnyOrUnknown | TypeFlags.Never)) != 0)
            return t;
        var key = (CachedTypeKind.PermissiveInstantiation, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var result = InstantiateType(t, permissiveMapper)!;
        cachedTypes[key] = result;
        return result;
    }

    internal Type GetRestrictiveInstantiation(Type t)
    {
        if ((t.Flags & (TypeFlags.Primitive | TypeFlags.AnyOrUnknown | TypeFlags.Never)) != 0)
            return t;
        var key = (CachedTypeKind.RestrictiveInstantiation, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var result = InstantiateType(t, restrictiveMapper)!;
        cachedTypes[key] = result;
        // We set the following so we don't attempt to set the restrictive instance of a restrictive instance
        // which is redundant - we'll produce new type identities, but all type params have already been mapped.
        cachedTypes[(CachedTypeKind.RestrictiveInstantiation, result.Id)] = result;
        return result;
    }

    private Type GetRestrictiveTypeParameter(Type t)
    {
        if (t.AsTypeParameter().Constraint is null && GetConstraintDeclaration(t) is null || t.AsTypeParameter().Constraint == noConstraintType)
            return t;
        var key = (CachedTypeKind.RestrictiveTypeParameter, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var result = NewTypeParameter(t.Symbol);
        result.AsTypeParameter().Constraint = noConstraintType;
        cachedTypes[key] = result;
        return result;
    }

    private Type RestrictiveMapperWorker(Type t) => (t.Flags & TypeFlags.TypeParameter) != 0 ? GetRestrictiveTypeParameter(t) : t;

    private Type PermissiveMapperWorker(Type t) => (t.Flags & TypeFlags.TypeParameter) != 0 ? wildcardType : t;

    private Type GetUniqueLiteralTypeForTypeParameter(Type t) => (t.Flags & TypeFlags.TypeParameter) != 0 ? uniqueLiteralType : t;

    private Type GetDistributedTypeParameter(Node node, Type t)
    {
        if ((t.Flags & TypeFlags.TypeParameter) != 0 && !t.AsTypeParameter().IsDistributed && IsInDistributiveContext(node, t.Symbol))
        {
            // If node is contained in a distributive conditional type for the given type parameter,
            // return the distributed form of the type parameter.
            return GetDistributedTypeFromTypeParameter(t);
        }
        return t;
    }

    // Returns true if the node is, or is contained in, a distributive conditional type for the given type
    // parameter symbol, or for any type parameter when symbol is nil. Types declared in such a context may
    // reference distributed type parameters, so their identity instantiation isn't the declared type itself
    // (instantiation maps distributed type parameters back to their non-distributed form).
    private bool IsInDistributiveContext(Node node, Symbol? symbol)
    {
        for (Node? n = node; n is not null && !IsStatement(n); n = n.Parent)
        {
            if (n.Kind == Kind.ConditionalType && n.CheckTypeSlot is { } checkTypeNode && IsSimpleIdentifierTypeReference(checkTypeNode))
            {
                var s = GetSymbolFromTypeReference(checkTypeNode);
                if (s is not null && (s.Flags & SymbolFlags.TypeParameter) != 0 && (symbol is null || s == symbol))
                    return true;
            }
        }
        return false;
    }

    private Type GetDistributedTypeFromTypeParameter(Type t)
    {
        var tp = t.AsTypeParameter();
        if (tp.DistributedType is null)
        {
            tp.DistributedType = NewTypeParameter(t.Symbol);
            tp.DistributedType.AsTypeParameter().IsDistributed = true;
            tp.DistributedType.AsTypeParameter().Constraint = t;
        }
        return tp.DistributedType;
    }

    // Returns the given conditional type with references to the distributed form of its check type parameter
    // mapped back to the non-distributed form. This is the identity instantiation of the conditional type,
    // which is cached in the instantiation map of the conditional type's root.
    private Type GetNonDistributedConditionalType(Type t)
    {
        var checkType = t.AsConditionalType().CheckType;
        var typeParameter = GetNonDistributedTypeParameter(checkType);
        if (typeParameter == checkType)
            return t;
        var key = (CachedTypeKind.NonDistributedConditionalType, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var result = InstantiateType(t, new SimpleTypeMapper(typeParameter, typeParameter))!;
        cachedTypes[key] = result;
        return result;
    }

    internal static Type GetNonDistributedTypeParameter(Type t) =>
        (t.Flags & TypeFlags.TypeParameter) != 0 && t.AsTypeParameter().IsDistributed ? t.AsTypeParameter().Constraint! : t;

    private static bool IsSimpleIdentifierTypeReference(Node node) =>
        node.Kind == Kind.TypeReference && node.TypeArguments().Count == 0 && IsIdentifier(node.Name());

    internal static bool IsThisTypeParameter(Type t) => (t.Flags & TypeFlags.TypeParameter) != 0 && t.AsTypeParameter().IsThisType;
}
