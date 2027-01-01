// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// tryGetTypeFromTypeNode, getTypeFromTypeNode, getTypeFromTypeNodeWorker, getTypeFromThisTypeNode,
// getThisType, getTypeFromLiteralTypeNode, getTypeFromTypeLiteralOrFunctionOrConstructorTypeNode,
// getTypeFromIndexedAccessTypeNode, getTypeFromTypeOperatorNode, getESSymbolLikeTypeForNode,
// getTypeFromTypeReference, getSymbolFromTypeReference, resolveTypeReferenceName,
// getUnresolvedSymbolForEntityName, getSymbolPath, getTypeReferenceType,
// getTypeFromClassOrInterfaceReference, getTypeArgumentsFromNode, checkNoTypeArguments,
// isDeferredTypeReferenceNode, isResolvedByTypeAlias, mayResolveTypeAlias,
// createNormalizedTypeReference, createNormalizedTupleTypeEx, createNormalizedTupleType,
// TupleNormalizer, getStartElementCount, getEndElementCount, getTotalFixedElementCount,
// getElementTypes, getTypeReferenceArity, isArrayType, isReadonlyArrayType, isTupleType,
// isMutableTupleType, isGenericTupleType, isSingleElementGenericTupleType, isArrayOrTupleType,
// isMutableArrayOrTuple, getElementTypeOfArrayType, isArrayLikeType, isMutableArrayLikeType,
// isEmptyArrayLiteralType, isEmptyLiteralType, isTupleLikeType, isArrayOrTupleLikeType,
// isArrayOrTupleOrIntersection, getTupleElementType, getTypeFromTypeAliasReference,
// isLocalTypeAlias, getTypeFromTypeQueryNode, getTypeFromArrayOrTupleTypeNode,
// isVariadicTupleElement, getArrayOrTupleTargetType, isReadonlyTypeOperator,
// getTypeFromNamedTupleTypeNode, getTypeFromRestTypeNode, getArrayElementTypeNode,
// getTypeFromOptionalTypeNode, getTypeFromUnionTypeNode, getTypeFromIntersectionTypeNode,
// getTypeFromTemplateTypeNode, getTypeFromMappedTypeNode, getTypeFromConditionalTypeNode,
// getConditionalType, getTailRecursionRoot, isSimpleTupleType, isDeferredType,
// getTrueTypeFromConditionalType, getFalseTypeFromConditionalType,
// getInferredTrueTypeFromConditionalType, getTypeFromInferTypeNode, createIterableType,
// createArrayType, createArrayTypeEx, getTupleElementFlags, getTupleElementInfo,
// createTupleType, createTupleTypeEx, getTupleTargetType, createTupleTargetType,
// getElementTypeOfSliceOfTupleType, getRestTypeOfTupleType, getTupleElementTypeOutOfStartCount,
// isGenericType, isGenericObjectType, isGenericIndexType, getGenericObjectFlags,
// isGenericMappedType, isGenericReducibleType, isReducibleIntersection,
// getConditionalFlowTypeOfType, getImpliedConstraint, isUnaryTupleTypeNode, getConstraintOfType,
// getConstraintOfTypeParameter, hasNonCircularBaseConstraint, getConstraintFromTypeParameter,
// getConstraintOrUnknownFromTypeParameter, getInferredTypeParameterConstraint,
// getTypeParametersForTypeReferenceOrImport, getTypeParametersForTypeAndSymbol,
// getEffectiveTypeArgumentAtIndex, getConstraintOfIndexedAccess, getConstraintFromIndexedAccess,
// getConstraintOfConditionalType, getConstraintFromConditionalType,
// getDefaultConstraintOfConditionalType, getConstraintOfDistributiveConditionalType,
// getIndexType, getIndexTypeEx, getExtractStringType, getLiteralTypeFromProperties,
// getLiteralTypeFromProperty, getLiteralTypeFromPropertyName, isKeyTypeIncluded,
// isInvalidComputedPropertyName, checkComputedPropertyName, isNoInferType,
// getSubstitutionIntersection, shouldDeferIndexType, getMappedTypeNameTypeKind,
// getIndexTypeForGenericType, getIndexTypeForMappedType, getIndexedAccessType,
// getIndexedAccessTypeEx, getIndexedAccessTypeOrUndefined, getPropertyTypeForIndexType (the
// type path; its diagnostics are wave 2's), getPropertyNameFromIndex,
// isStringIndexSignatureOnlyTypeWorker, shouldDeferIndexedAccessType, indexTypeLessThan,
// getNoInferType, isNoInferTargetType, getSubstitutionType, getOrCreateSubstitutionType,
// getBaseConstraintOrType, getBaseConstraintOfType, getResolvedBaseConstraint,
// computeBaseConstraint, getNextBaseConstraint, maybeTypeOfKind,
// maybeTypeOfKindConsideringBaseConstraint, allTypesAssignableToKind, isTypeAssignableToKind,
// isConstEnumObjectType, isConstEnumSymbol, compareProperties, compareTypesEqual,
// getSimplifiedType, getSimplifiedIndexType, getSimplifiedIndexedAccessType,
// getSimplifiedIndexedAccessTypeWorker, distributeObjectOverIndexType,
// distributeIndexOverObjectType, getSimplifiedConditionalType, getSimplifiedConditionalTypeWorker,
// isIntersectionEmpty, getSimplifiedTypeOrConstraint, getModifiersTypeFromMappedType,
// extractTypesOfKind, getRegularTypeOfObjectLiteral, transformTypeOfMembers,
// getMappedTypeModifiers, getMappedTypeOptionality, getCombinedMappedTypeOptionality,
// removeOptionalTypeMarker, removeMissingType, removeMissingOrUndefinedType,
// getConstraintDeclaration, getTemplateLiteralType, getTemplateStringForType,
// getStringMappingType, applyStringMapping, applyTemplateStringMapping,
// getStringMappingTypeForGenericType, substituteIndexedMappedType, couldAccessOptionalProperty,
// getActualTypeVariable.
// From tsc/internal/checker/utilities.go: isConstTypeReference, isOptionalDeclaration,
// isEmptyArrayLiteral, isObjectLiteralType, isDeclarationReadonly, isTypeUsableAsPropertyName,
// getPropertyNameFromType, isValidESSymbolDeclaration, isVariableDeclarationInVariableStatement.
// From tsc/internal/checker/relater.go: getRecursionIdentity, getRecursionIdentityTarget,
// getRecursionIdentityFromTarget.
// Also ported: upstream 091247c9f5 "Also track increasing type IDs for base constraint walks"
// (#65555) — baseConstraintFrame, repeatsInBaseConstraintWalk, getResolvedBaseConstraint,
// computeBaseConstraint, getNextBaseConstraint.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Template literal types read their texts from the source text
// (the adapter keeps only the spans; see GetTemplateLiteralTypeTexts).
// Unmodelled import types have the error type. A unique symbol's property name ends with its
// declaration's place in the program, not the symbol id (UniqueESSymbolName).

using System.Globalization;
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private int conditionalConstraintDepth;

    internal Type? TryGetTypeFromTypeNode(Node node) => node.Type() is { } typeNode ? GetTypeFromTypeNode(typeNode) : null;

    public Type GetTypeFromTypeNode(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return GetConditionalFlowTypeOfType(GetTypeFromTypeNodeWorker(node), node);
    }

    private Type GetTypeFromTypeNodeWorker(Node node)
    {
        switch (node.Kind)
        {
            case Kind.AnyKeyword:
            case Kind.JSDocAllType:
                return AnyType;
            case Kind.JSDocNonNullableType:
                return GetTypeFromTypeNode(node.Type()!);
            case Kind.JSDocNullableType:
            {
                var type = GetTypeFromTypeNode(node.Type()!);
                return strictNullChecks ? GetNullableType(type, TypeFlags.Null) : type;
            }
            case Kind.UnknownKeyword:
                return UnknownType;
            case Kind.StringKeyword:
                return StringType;
            case Kind.NumberKeyword:
                return NumberType;
            case Kind.BigIntKeyword:
                return BigintType;
            case Kind.BooleanKeyword:
                return BooleanType;
            case Kind.SymbolKeyword:
                return EsSymbolType;
            case Kind.VoidKeyword:
                return VoidType;
            case Kind.UndefinedKeyword:
                return UndefinedType;
            case Kind.NullKeyword:
                return NullType;
            case Kind.NeverKeyword:
                return NeverType;
            case Kind.ObjectKeyword:
                return nonPrimitiveType;
            case Kind.IntrinsicKeyword:
                return intrinsicMarkerType;
            case Kind.ThisType:
            case Kind.ThisKeyword:
                return GetTypeFromThisTypeNode(node);
            case Kind.LiteralType:
                return GetTypeFromLiteralTypeNode(node);
            case Kind.TypeReference:
            case Kind.ExpressionWithTypeArguments:
                return GetTypeFromTypeReference(node);
            case Kind.TypePredicate:
                return node.Children.Any(static child => child.Kind == Kind.AssertsKeyword) ? VoidType : BooleanType;
            case Kind.TypeQuery:
                return GetTypeFromTypeQueryNode(node);
            case Kind.ImportType:
                return GetTypeFromImportTypeNode(node);
            case Kind.ArrayType:
            case Kind.TupleType:
                return GetTypeFromArrayOrTupleTypeNode(node);
            case Kind.OptionalType:
                return GetTypeFromOptionalTypeNode(node);
            case Kind.UnionType:
                return GetTypeFromUnionTypeNode(node);
            case Kind.IntersectionType:
                return GetTypeFromIntersectionTypeNode(node);
            case Kind.NamedTupleMember:
                return GetTypeFromNamedTupleTypeNode(node);
            case Kind.ParenthesizedType:
                return GetTypeFromTypeNode(node.Type()!);
            case Kind.RestType:
                return GetTypeFromRestTypeNode(node);
            case Kind.FunctionType:
            case Kind.ConstructorType:
            case Kind.TypeLiteral:
                return GetTypeFromTypeLiteralOrFunctionOrConstructorTypeNode(node);
            case Kind.TypeOperator:
                return GetTypeFromTypeOperatorNode(node);
            case Kind.IndexedAccessType:
                return GetTypeFromIndexedAccessTypeNode(node);
            case Kind.TemplateLiteralType:
                return GetTypeFromTemplateTypeNode(node);
            case Kind.MappedType:
                return GetTypeFromMappedTypeNode(node);
            case Kind.ConditionalType:
                return GetTypeFromConditionalTypeNode(node);
            case Kind.InferType:
                return GetTypeFromInferTypeNode(node);
            default:
                return ErrorType;
        }
    }

    private Type GetTypeFromThisTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        return links.ResolvedType ??= GetThisType(node);
    }

    private Type GetThisType(Node node)
    {
        var container = GetThisContainer(node, false, false);
        if (container?.Parent is { } parent && (IsClassLike(parent) || IsInterfaceDeclaration(parent)))
        {
            if (!IsStatic(container) && (container.Kind != Kind.Constructor || IsNodeDescendantOf(node, container.Body()!)))
                return GetDeclaredTypeOfClassOrInterface(GetSymbolOfDeclaration(parent)!).AsInterfaceType()!.ThisType ?? ErrorType;
        }
        Error(node, Diagnostic.InvalidThisType);
        return ErrorType;
    }

    private Type GetTypeFromLiteralTypeNode(Node node)
    {
        var literal = node.Expression()!;
        if (literal.Kind == Kind.NullKeyword)
            return NullType;
        var links = TypeNodeLinksOf(node);
        return links.ResolvedType ??= GetRegularTypeOfLiteralType(CheckExpression(literal));
    }

    private Type GetTypeFromTypeLiteralOrFunctionOrConstructorTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var alias = GetAliasForTypeNode(node);
            var sym = node.Symbol();
            if (sym is null || GetMembersOfSymbol(sym).Count == 0 && alias is null)
            {
                links.ResolvedType = emptyTypeLiteralType;
            }
            else
            {
                var t = NewObjectType(ObjectFlags.Anonymous, sym);
                t.Alias = alias;
                links.ResolvedType = t;
            }
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromIndexedAccessTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var objectType = GetTypeFromTypeNode(node.Type()!);
            var indexType = GetTypeFromTypeNode(node.Expression()!);
            var potentialAlias = GetAliasForTypeNode(node);
            links.ResolvedType = GetIndexedAccessTypeEx(objectType, indexType, AccessFlags.None, node, potentialAlias);
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromTypeOperatorNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var argType = node.Type()!;
            links.ResolvedType = node.OperatorKind switch
            {
                Kind.KeyOfKeyword => GetIndexType(GetTypeFromTypeNode(argType)),
                Kind.UniqueKeyword => argType.Kind == Kind.SymbolKeyword ? GetESSymbolLikeTypeForNode(WalkUpParenthesizedTypes(node.Parent!)!) : ErrorType,
                Kind.ReadonlyKeyword => GetTypeFromTypeNode(argType),
                _ => throw new InvalidOperationException("Unhandled case in getTypeFromTypeOperatorNode"),
            };
        }
        return links.ResolvedType;
    }

    internal Type GetESSymbolLikeTypeForNode(Node node)
    {
        if (IsValidESSymbolDeclaration(node) && GetSymbolOfNode(node) is { } symbol)
        {
            if (!uniqueESSymbolTypes.TryGetValue(symbol, out var uniqueType))
            {
                uniqueType = NewUniqueESSymbolType(symbol, UniqueESSymbolName(symbol, node));
                uniqueESSymbolTypes[symbol] = uniqueType;
            }
            return uniqueType;
        }
        return EsSymbolType;
    }

    // A unique symbol's property name, such as `þ@key@3.0`: the index of its declaration's file in
    // this program, then the declaration's ordinal among that file's candidate declarations in
    // source order. Upstream appends the process-wide symbol id instead, so a module's bytes
    // would depend on what the process compiled before it (CMP-EMIT-013(1), CMP-DRIVER-008(5)).
    // A symbol that a project declares at file scope, or that the profile's library does, has its
    // scope there instead: a class's members are published and imported under this name, so every
    // project that sees the declaration has to give it the same one.
    internal Func<Node, string?>? SymbolScope { get; init; }

    private string UniqueESSymbolName(Symbol symbol, Node node)
    {
        var declaration = symbol.ValueDeclaration is { } value && IsValidESSymbolDeclaration(value) ? value : node;
        var file = GetSourceFileOfNode(declaration);
        if (SymbolScope?.Invoke(declaration) is { } scope)
            return InternalSymbolName.Prefix + "@" + symbol.Name + "@" + scope;
        if (!fileIndexMap.TryGetValue(file, out var fileIndex))
            throw new InvalidOperationException($"A unique symbol is declared outside the program: '{symbol.Name}' in {file.FileName}.");
        if (!esSymbolDeclarationOrdinals.TryGetValue(file, out var ordinals))
        {
            ordinals = [];
            var pending = new Stack<Node>();
            pending.Push(file);
            while (pending.TryPop(out var next))
            {
                if (IsValidESSymbolDeclaration(next))
                    ordinals.Add(next, ordinals.Count);
                for (var i = next.Children.Count - 1; i >= 0; i--)
                    pending.Push(next.Children[i]);
            }
            esSymbolDeclarationOrdinals[file] = ordinals;
        }
        return InternalSymbolName.Prefix + "@" + symbol.Name + "@" +
            fileIndex.ToString(CultureInfo.InvariantCulture) + "." + ordinals[declaration].ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsValidESSymbolDeclaration(Node node)
    {
        if (IsVariableDeclaration(node))
            return (GetCombinedNodeFlags(node) & NodeFlags.BlockScoped) == NodeFlags.Const && IsIdentifier(node.Name()) && IsVariableDeclarationInVariableStatement(node);
        if (IsPropertyDeclaration(node))
            return HasSyntacticModifier(node, ModifierFlags.Readonly) && HasStaticModifier(node);
        return node.Kind == Kind.PropertySignature && HasSyntacticModifier(node, ModifierFlags.Readonly);
    }

    private static bool IsVariableDeclarationInVariableStatement(Node node) =>
        node.Parent?.Kind == Kind.VariableDeclarationList && node.Parent.Parent?.Kind == Kind.VariableStatement;

    private Type GetTypeFromTypeReference(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            if (IsConstTypeReference(node) && node.Parent is { } parent && IsAssertionExpression(parent))
                links.ResolvedType = CheckExpressionCached(parent.Expression()!);
            else
                links.ResolvedType = GetDistributedTypeParameter(node, GetTypeReferenceType(node, GetSymbolFromTypeReference(node)));
        }
        return links.ResolvedType;
    }

    internal static bool IsConstTypeReference(Node node) =>
        node.Kind == Kind.TypeReference && node.TypeArguments().Count == 0 && IsIdentifier(node.Name()) && node.Name()!.Text == "const";

    internal Symbol GetSymbolFromTypeReference(Node node)
    {
        var links = SymbolNodeLinksOf(node);
        return links.ResolvedSymbol ??= ResolveTypeReferenceName(node, SymbolFlags.Type, false);
    }

    private Symbol ResolveTypeReferenceName(Node typeReference, SymbolFlags meaning, bool ignoreErrors)
    {
        var name = GetTypeReferenceName(typeReference);
        if (name is null)
            return unknownSymbol;
        var symbol = ResolveEntityName(name, meaning, ignoreErrors, false, null);
        if (symbol is not null && symbol != unknownSymbol)
            return symbol;
        if (ignoreErrors)
            return unknownSymbol;
        return GetUnresolvedSymbolForEntityName(name);
    }

    private Symbol GetUnresolvedSymbolForEntityName(Node name)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var identifier = name.Kind switch
        {
            Kind.QualifiedName => name.RightSlot!,
            Kind.PropertyAccessExpression => name.Name()!,
            _ => name,
        };
        var text = identifier.Text;
        if (text != "")
        {
            Symbol? parentSymbol = name.Kind switch
            {
                Kind.QualifiedName => GetUnresolvedSymbolForEntityName(name.LeftSlot!),
                Kind.PropertyAccessExpression => GetUnresolvedSymbolForEntityName(name.Expression()!),
                _ => null,
            };
            var path = parentSymbol is not null ? GetSymbolPath(parentSymbol) + "." + text : text;
            if (!unresolvedSymbols.TryGetValue(path, out var result))
            {
                result = NewSymbolEx(SymbolFlags.TypeAlias, text, CheckFlags.Unresolved);
                unresolvedSymbols[path] = result;
                result.Parent = parentSymbol;
                TypeAliasLinksOf(result).DeclaredType = unresolvedType;
            }
            return result;
        }
        return unknownSymbol;
    }

    private static string GetSymbolPath(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return symbol.Parent is not null ? GetSymbolPath(symbol.Parent) + "." + symbol.Name : symbol.Name;
    }

    private Type GetTypeReferenceType(Node node, Symbol symbol)
    {
        if (symbol == unknownSymbol)
            return ErrorType;
        if ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Interface)) != 0)
            return GetTypeFromClassOrInterfaceReference(node, symbol);
        if ((symbol.Flags & SymbolFlags.TypeAlias) != 0)
            return GetTypeFromTypeAliasReference(node, symbol);
        var res = TryGetDeclaredTypeOfSymbol(symbol);
        if (res is not null && CheckNoTypeArguments(node, symbol))
            return GetRegularTypeOfLiteralType(res);
        return ErrorType;
    }

    // Get type from type-reference that reference to class or interface
    private Type GetTypeFromClassOrInterfaceReference(Node node, Symbol symbol)
    {
        var t = GetDeclaredTypeOfClassOrInterface(GetMergedSymbol(symbol)!);
        var d = t.AsInterfaceType()!;
        var typeParameters = d.LocalTypeParameters();
        if (typeParameters.Count != 0)
        {
            var numTypeArguments = node.TypeArguments().Count;
            var arity = GetTypeArgumentArity(typeParameters);
            if (!arity.Accepts(numTypeArguments))
            {
                Error(node, arity.ReferenceError, TypeToStringEx(t, null, TypeFormatFlags.WriteArrayAsGenericType), arity.Minimum, arity.Maximum);
                return ErrorType;
            }
            if (node.Kind == Kind.TypeReference && IsDeferredTypeReferenceNode(node, numTypeArguments != typeParameters.Count))
                return CreateDeferredTypeReference(t, node, null, null);
            var localTypeArguments = GetEffectiveTypeArguments(node, typeParameters);
            var typeArguments = new List<Type>(d.OuterTypeParameters());
            typeArguments.AddRange(localTypeArguments);
            return CreateTypeReferenceEx(t, typeArguments, ObjectFlags.FromTypeNode);
        }
        return CheckNoTypeArguments(node, symbol) ? t : ErrorType;
    }

    private List<Type> GetTypeArgumentsFromNode(Node node) => GetTypeArgumentsFromNodes(node.TypeArguments());

    private List<Type> GetTypeArgumentsFromNodes(IReadOnlyList<Node> nodes) => [.. nodes.Select(GetTypeFromTypeNode)];

    private bool CheckNoTypeArguments(Node node, Symbol? symbol)
    {
        if (node.TypeArguments().Count != 0)
        {
            Error(node, Diagnostic.Type_0_is_not_generic, symbol is not null ? SymbolToString(symbol) : node.Name()?.Text ?? "");
            return false;
        }
        return true;
    }

    private bool IsDeferredTypeReferenceNode(Node node, bool hasDefaultTypeArguments)
    {
        if (GetAliasSymbolForTypeNode(node) is not null)
            return true;
        if (IsResolvedByTypeAlias(node))
        {
            return node.Kind switch
            {
                Kind.ArrayType => MayResolveTypeAlias(node.Type()!),
                Kind.TupleType => (node.ElementsList ?? []).Any(MayResolveTypeAlias),
                Kind.TypeReference => hasDefaultTypeArguments || node.TypeArguments().Any(MayResolveTypeAlias),
                _ => throw new InvalidOperationException("Unhandled case in isDeferredTypeReferenceNode"),
            };
        }
        return false;
    }

    private static bool IsResolvedByTypeAlias(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parent = node.Parent!;
        switch (parent.Kind)
        {
            case Kind.ParenthesizedType:
            case Kind.NamedTupleMember:
            case Kind.TypeReference:
            case Kind.UnionType:
            case Kind.IntersectionType:
            case Kind.IndexedAccessType:
            case Kind.ConditionalType:
            case Kind.TypeOperator:
            case Kind.ArrayType:
            case Kind.TupleType:
                return IsResolvedByTypeAlias(parent);
            case Kind.TypeAliasDeclaration:
            case Kind.JSTypeAliasDeclaration:
                return true;
        }
        return false;
    }

    private bool MayResolveTypeAlias(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.TypeReference:
                return (ResolveTypeReferenceName(node, SymbolFlags.Type, false).Flags & SymbolFlags.TypeAlias) != 0;
            case Kind.TypeQuery:
                return true;
            case Kind.TypeOperator:
                return node.OperatorKind != Kind.UniqueKeyword && MayResolveTypeAlias(node.Type()!);
            case Kind.ParenthesizedType:
            case Kind.OptionalType:
            case Kind.NamedTupleMember:
                return MayResolveTypeAlias(node.Type()!);
            case Kind.RestType:
                return node.Type()!.Kind != Kind.ArrayType || MayResolveTypeAlias(node.Type()!.Type()!);
            case Kind.UnionType:
            case Kind.IntersectionType:
                return (node.TypesList ?? []).Any(MayResolveTypeAlias);
            case Kind.IndexedAccessType:
                return MayResolveTypeAlias(node.Type()!) || MayResolveTypeAlias(node.Expression()!);
            case Kind.ConditionalType:
                return MayResolveTypeAlias(node.CheckTypeSlot!) || MayResolveTypeAlias(node.ExtendsTypeSlot!) ||
                    MayResolveTypeAlias(node.TrueTypeSlot!) || MayResolveTypeAlias(node.FalseTypeSlot!);
        }
        return false;
    }

    internal Type CreateNormalizedTypeReference(Type target, List<Type> typeArguments) =>
        (target.ObjectFlags & ObjectFlags.Tuple) != 0 ? CreateNormalizedTupleType(target, typeArguments) : CreateTypeReference(target, typeArguments);

    private Type CreateNormalizedTupleTypeEx(Type target, List<Type> elementTypes, ObjectFlags objectFlags)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var d = target.AsTupleType();
        if ((d.CombinedFlags & ElementFlags.NonRequired) == 0)
            return CreateTypeReferenceEx(target, elementTypes, objectFlags);
        if ((d.CombinedFlags & ElementFlags.Variadic) != 0)
        {
            for (var i = 0; i < elementTypes.Count; i++)
            {
                var e = elementTypes[i];
                if (i < d.ElementInfos.Count && (d.ElementInfos[i].Flags & ElementFlags.Variadic) != 0 && (e.Flags & (TypeFlags.Never | TypeFlags.Union)) != 0)
                {
                    var checkTypes = elementTypes.Select((t, j) => j < d.ElementInfos.Count && (d.ElementInfos[j].Flags & ElementFlags.Variadic) != 0 ? t : UnknownType).ToList();
                    if (CheckCrossProductUnion(checkTypes))
                    {
                        var index = i;
                        return MapType(e, t =>
                        {
                            var replaced = new List<Type>(elementTypes) { [index] = t };
                            return CreateNormalizedTupleTypeEx(target, replaced, objectFlags);
                        })!;
                    }
                }
            }
        }
        var n = new TupleNormalizer(this);
        if (!n.Normalize(elementTypes.Take(d.ElementInfos.Count).ToList(), d.ElementInfos))
            return ErrorType;
        if (elementTypes.Count > d.ElementInfos.Count)
            n.Types.Add(elementTypes[d.ElementInfos.Count]);
        var tupleTarget = GetTupleTargetType(n.Infos, d.Readonly);
        if (tupleTarget == emptyGenericType)
            return emptyObjectType;
        if (n.Types.Count != 0)
            return CreateTypeReferenceEx(tupleTarget, n.Types, objectFlags);
        return tupleTarget;
    }

    private Type CreateNormalizedTupleType(Type target, List<Type> elementTypes) => CreateNormalizedTupleTypeEx(target, elementTypes, ObjectFlags.None);

    private sealed class TupleNormalizer(Checker c)
    {
        public List<Type> Types = [];
        public List<TupleElementInfo> Infos = [];
        private int lastRequiredIndex = -1;
        private int firstRestIndex = -1;
        private int lastOptionalOrRestIndex = -1;

        public bool Normalize(List<Type> elementTypes, List<TupleElementInfo> elementInfos)
        {
            for (var i = 0; i < elementTypes.Count; i++)
            {
                var t = elementTypes[i];
                var info = elementInfos[i];
                if ((info.Flags & ElementFlags.Variadic) != 0)
                {
                    if ((t.Flags & TypeFlags.Any) != 0)
                    {
                        Add(t, new TupleElementInfo(ElementFlags.Rest, info.LabeledDeclaration));
                    }
                    else if (SomeContainedType(t, u => (u.Flags & TypeFlags.InstantiableNonPrimitive) != 0 || c.IsGenericMappedType(u)))
                    {
                        Add(t, info);
                    }
                    else if (IsTupleType(t))
                    {
                        var spreadTypes = c.GetElementTypes(t);
                        if (spreadTypes.Count + Types.Count >= 10_000)
                        {
                            if (c.currentNode is { } at)
                                c.Error(at, IsPartOfTypeNode(at)
                                    ? Diagnostic.Type_produces_a_tuple_type_that_is_too_large_to_represent
                                    : Diagnostic.Expression_produces_a_tuple_type_that_is_too_large_to_represent);
                            return false;
                        }
                        var spreadInfos = t.TargetTupleType().ElementInfos;
                        for (var j = 0; j < spreadTypes.Count; j++)
                            Add(spreadTypes[j], spreadInfos[j]);
                    }
                    else
                    {
                        var s = c.IsArrayLikeType(t) ? c.GetIndexTypeOfType(t, c.NumberType) : null;
                        Add(s ?? c.ErrorType, new TupleElementInfo(ElementFlags.Rest, info.LabeledDeclaration));
                    }
                }
                else
                {
                    Add(t, info);
                }
            }
            for (var i = 0; i < lastRequiredIndex; i++)
            {
                if ((Infos[i].Flags & ElementFlags.Optional) != 0)
                    Infos[i] = Infos[i] with { Flags = ElementFlags.Required };
            }
            if (firstRestIndex >= 0 && firstRestIndex < lastOptionalOrRestIndex)
            {
                var types = new List<Type>();
                for (var i = firstRestIndex; i <= lastOptionalOrRestIndex; i++)
                {
                    var t = Types[i];
                    if ((Infos[i].Flags & ElementFlags.Variadic) != 0)
                        t = c.GetIndexedAccessType(t, c.NumberType);
                    types.Add(t);
                }
                Types[firstRestIndex] = c.GetUnionType(types);
                Types.RemoveRange(firstRestIndex + 1, lastOptionalOrRestIndex - firstRestIndex);
                Infos.RemoveRange(firstRestIndex + 1, lastOptionalOrRestIndex - firstRestIndex);
            }
            return true;
        }

        private void Add(Type t, TupleElementInfo info)
        {
            if ((info.Flags & ElementFlags.Required) != 0)
                lastRequiredIndex = Types.Count;
            if ((info.Flags & ElementFlags.Rest) != 0 && firstRestIndex < 0)
                firstRestIndex = Types.Count;
            if ((info.Flags & (ElementFlags.Optional | ElementFlags.Rest)) != 0)
                lastOptionalOrRestIndex = Types.Count;
            Types.Add(c.AddOptionalityEx(t, true, (info.Flags & ElementFlags.Optional) != 0));
            Infos.Add(info);
        }
    }

    internal static int GetStartElementCount(TupleType t, ElementFlags flags)
    {
        for (var i = 0; i < t.ElementInfos.Count; i++)
        {
            if ((t.ElementInfos[i].Flags & flags) == 0)
                return i;
        }
        return t.ElementInfos.Count;
    }

    internal static int GetEndElementCount(TupleType t, ElementFlags flags)
    {
        for (var i = t.ElementInfos.Count; i > 0; i--)
        {
            if ((t.ElementInfos[i - 1].Flags & flags) == 0)
                return t.ElementInfos.Count - i;
        }
        return t.ElementInfos.Count;
    }

    internal static int GetTotalFixedElementCount(TupleType t) => t.FixedLength + GetEndElementCount(t, ElementFlags.Fixed);

    internal IReadOnlyList<Type> GetElementTypes(Type t)
    {
        var typeArguments = GetTypeArguments(t);
        var arity = GetTypeReferenceArity(t);
        return typeArguments.Count == arity ? typeArguments : [.. typeArguments.Take(arity)];
    }

    internal static int GetTypeReferenceArity(Type t) => t.TargetInterfaceType().TypeParameters().Count;

    internal bool IsArrayType(Type t) =>
        (t.ObjectFlags & ObjectFlags.Reference) != 0 && (t.Target() == globalArrayType || t.Target() == globalReadonlyArrayType);

    internal bool IsReadonlyArrayType(Type t) => (t.ObjectFlags & ObjectFlags.Reference) != 0 && t.Target() == globalReadonlyArrayType;

    internal static bool IsTupleType(Type t) => (t.ObjectFlags & ObjectFlags.Reference) != 0 && (t.Target()!.ObjectFlags & ObjectFlags.Tuple) != 0;

    internal static bool IsMutableTupleType(Type t) => IsTupleType(t) && !t.TargetTupleType().Readonly;

    internal static bool IsGenericTupleType(Type t) => IsTupleType(t) && (t.TargetTupleType().CombinedFlags & ElementFlags.Variadic) != 0;

    internal static bool IsSingleElementGenericTupleType(Type t) => IsGenericTupleType(t) && t.TargetTupleType().ElementInfos.Count == 1;

    internal bool IsArrayOrTupleType(Type t) => IsArrayType(t) || IsTupleType(t);

    internal bool IsMutableArrayOrTuple(Type t) => IsArrayType(t) && !IsReadonlyArrayType(t) || IsTupleType(t) && !t.TargetTupleType().Readonly;

    internal Type? GetElementTypeOfArrayType(Type t) => IsArrayType(t) ? GetTypeArguments(t)[0] : null;

    internal bool IsArrayLikeType(Type t) => IsArrayType(t) || (t.Flags & TypeFlags.Nullable) == 0 && IsTypeAssignableTo(t, anyReadonlyArrayType);

    internal bool IsMutableArrayLikeType(Type t) =>
        IsMutableArrayOrTuple(t) || (t.Flags & (TypeFlags.Any | TypeFlags.Nullable | TypeFlags.Never)) == 0 && IsTypeAssignableTo(t, anyArrayType);

    internal bool IsEmptyArrayLiteralType(Type t) => GetElementTypeOfArrayType(t) is { } elementType && IsEmptyLiteralType(elementType);

    internal bool IsEmptyLiteralType(Type t) => strictNullChecks ? t == implicitNeverType : t == undefinedWideningType;

    internal bool IsTupleLikeType(Type t)
    {
        if (IsTupleType(t) || GetPropertyOfType(t, "0") is not null)
            return true;
        if (IsArrayLikeType(t) && GetTypeOfPropertyOfType(t, "length") is { } lengthType)
            return EveryType(lengthType, static u => (u.Flags & TypeFlags.NumberLiteral) != 0);
        return false;
    }

    internal bool IsArrayOrTupleOrIntersection(Type t) => (t.Flags & TypeFlags.Intersection) != 0 && t.Types().All(IsArrayOrTupleType);

    internal Type? GetTupleElementType(Type t, int index)
    {
        var propType = GetTypeOfPropertyOfType(t, index.ToString(CultureInfo.InvariantCulture));
        if (propType is not null)
            return propType;
        if (EveryType(t, IsTupleType))
            return GetTupleElementTypeOutOfStartCount(t, index, compilerOptions.NoUncheckedIndexedAccess ? UndefinedType : null);
        return null;
    }

    // Get type from reference to type alias. When a type alias is generic, the declared type of the type alias may include
    // references to the type parameters of the alias. We replace those with the actual type arguments by instantiating the
    // declared type. Instantiations are cached using the type identities of the type arguments as the key.
    private Type GetTypeFromTypeAliasReference(Node node, Symbol symbol)
    {
        var typeArguments = node.TypeArguments();
        if ((GetCheckFlags(symbol) & CheckFlags.Unresolved) != 0)
        {
            var alias = new TypeAlias(symbol, GetTypeArgumentsFromNodes(typeArguments));
            var key = GetAliasKey(alias);
            if (!errorTypes.TryGetValue(key, out var errorType))
            {
                errorType = NewIntrinsicType(TypeFlags.Any, "error");
                errorType.Alias = alias;
                errorTypes[key] = errorType;
            }
            return errorType;
        }
        var t = GetDeclaredTypeOfSymbol(symbol);
        var typeParameters = TypeAliasLinksOf(symbol).TypeParameters;
        if (typeParameters is { Count: > 0 })
        {
            var numTypeArguments = typeArguments.Count;
            var arity = GetTypeArgumentArity(typeParameters);
            if (!arity.Accepts(numTypeArguments))
            {
                Error(node, arity.ReferenceError, SymbolToString(symbol), arity.Minimum, arity.Maximum);
                return ErrorType;
            }
            var aliasSymbol = GetAliasSymbolForTypeNode(node);
            Symbol? newAliasSymbol = null;
            if (aliasSymbol is not null && (IsLocalTypeAlias(symbol) || !IsLocalTypeAlias(aliasSymbol)))
                newAliasSymbol = aliasSymbol;
            List<Type>? aliasTypeArguments = null;
            if (newAliasSymbol is not null)
            {
                aliasTypeArguments = GetTypeArgumentsForAliasSymbol(newAliasSymbol);
            }
            else if (node.Kind == Kind.TypeReference)
            {
                var aliasTarget = ResolveTypeReferenceName(node, SymbolFlags.Alias, true);
                if (aliasTarget != unknownSymbol)
                {
                    var resolved = ResolveAlias(aliasTarget);
                    if ((resolved.Flags & SymbolFlags.TypeAlias) != 0)
                    {
                        newAliasSymbol = resolved;
                        aliasTypeArguments = GetTypeArgumentsFromNode(node);
                    }
                }
            }
            var newAlias = newAliasSymbol is not null ? new TypeAlias(newAliasSymbol, aliasTypeArguments) : null;
            return GetTypeAliasInstantiation(symbol, GetTypeArgumentsFromNode(node), newAlias);
        }
        return CheckNoTypeArguments(node, symbol) ? t : ErrorType;
    }

    private static bool IsLocalTypeAlias(Symbol symbol)
    {
        var declaration = symbol.Declarations?.FirstOrDefault(IsTypeAlias);
        return declaration is not null && GetContainingFunction(declaration) is not null;
    }

    private Type GetTypeFromTypeQueryNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var t = CheckExpressionWithTypeArguments(node);
            links.ResolvedType = GetRegularTypeOfLiteralType(GetWidenedType(t));
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromArrayOrTupleTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var target = GetArrayOrTupleTargetType(node);
            if (target == emptyGenericType)
            {
                links.ResolvedType = emptyObjectType;
            }
            else if (!(node.Kind == Kind.TupleType && (node.ElementsList ?? []).Any(IsVariadicTupleElement)) && IsDeferredTypeReferenceNode(node, false))
            {
                links.ResolvedType = node.Kind == Kind.TupleType && (node.ElementsList?.Count ?? 0) == 0 ? target : CreateDeferredTypeReference(target, node, null, null);
            }
            else
            {
                var elementTypes = node.Kind == Kind.ArrayType ? [GetTypeFromTypeNode(node.Type()!)] : (node.ElementsList ?? []).Select(GetTypeFromTypeNode).ToList();
                links.ResolvedType = (target.ObjectFlags & ObjectFlags.Tuple) != 0
                    ? CreateNormalizedTupleTypeEx(target, elementTypes, ObjectFlags.FromTypeNode)
                    : CreateTypeReferenceEx(target, elementTypes, ObjectFlags.FromTypeNode);
            }
        }
        return links.ResolvedType;
    }

    private bool IsVariadicTupleElement(Node node) => (GetTupleElementFlags(node) & ElementFlags.Variadic) != 0;

    private Type GetArrayOrTupleTargetType(Node node)
    {
        var isReadonly = IsReadonlyTypeOperator(node.Parent!);
        var elementType = GetArrayElementTypeNode(node);
        if (elementType is not null)
            return isReadonly ? globalReadonlyArrayType : globalArrayType;
        return GetTupleTargetType([.. (node.ElementsList ?? []).Select(GetTupleElementInfo)], isReadonly);
    }

    private static bool IsReadonlyTypeOperator(Node node) => node.Kind == Kind.TypeOperator && node.OperatorKind == Kind.ReadonlyKeyword;

    private Type GetTypeFromNamedTupleTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            links.ResolvedType = node.DotDotDotTokenSlot is not null
                ? GetTypeFromRestTypeNode(node)
                : AddOptionalityEx(GetTypeFromTypeNode(node.Type()!), true, node.QuestionTokenSlot is not null);
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromRestTypeNode(Node node)
    {
        var typeNode = node.Type()!;
        return GetTypeFromTypeNode(GetArrayElementTypeNode(typeNode) ?? typeNode);
    }

    private static Node? GetArrayElementTypeNode(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.ParenthesizedType:
                return GetArrayElementTypeNode(node.Type()!);
            case Kind.TupleType:
                if (node.ElementsList is { Count: 1 } elements)
                {
                    var element = elements[0];
                    if (element.Kind == Kind.RestType)
                        return GetArrayElementTypeNode(element.Type()!);
                    if (element.Kind == Kind.NamedTupleMember && element.DotDotDotTokenSlot is not null)
                        return GetArrayElementTypeNode(element.Type()!);
                }
                break;
            case Kind.ArrayType:
                return node.Type();
        }
        return null;
    }

    private Type GetTypeFromOptionalTypeNode(Node node) => AddOptionalityEx(GetTypeFromTypeNode(node.Type()!), true, true);

    private Type GetTypeFromUnionTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var alias = GetAliasForTypeNode(node);
            links.ResolvedType = GetUnionTypeEx([.. (node.TypesList ?? []).Select(GetTypeFromTypeNode)], UnionReduction.Literal, alias, null);
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromIntersectionTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var alias = GetAliasForTypeNode(node);
            var types = (node.TypesList ?? []).Select(GetTypeFromTypeNode).ToList();
            var noSupertypeReduction = false;
            if (types.Count == 2)
            {
                var emptyIndex = types.IndexOf(emptyTypeLiteralType);
                if (emptyIndex >= 0)
                {
                    var t = types[1 - emptyIndex];
                    noSupertypeReduction = (t.Flags & (TypeFlags.String | TypeFlags.Number | TypeFlags.BigInt)) != 0 || (t.Flags & TypeFlags.TemplateLiteral) != 0 && IsPatternLiteralType(t);
                }
            }
            links.ResolvedType = GetIntersectionTypeEx(types, noSupertypeReduction ? IntersectionFlags.NoSupertypeReduction : IntersectionFlags.None, alias);
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromTemplateTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var spans = node.Children.Where(static child => child.Kind == Kind.TemplateLiteralTypeSpan).ToList();
            var texts = GetTemplateLiteralTypeTexts(node, spans);
            var types = spans.Select(span => GetTypeFromTypeNode(span.Type()!)).ToList();
            links.ResolvedType = GetTemplateLiteralType(texts, types);
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromMappedTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var t = NewObjectType(ObjectFlags.Mapped, node.Symbol());
            t.AsMappedType().Declaration = node;
            t.Alias = GetAliasForTypeNode(node);
            links.ResolvedType = t;
            GetConstraintTypeFromMappedType(t);
        }
        return links.ResolvedType;
    }

    private Type GetTypeFromConditionalTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            var checkType = GetTypeFromTypeNode(node.CheckTypeSlot!);
            var alias = GetAliasForTypeNode(node);
            var allOuterTypeParameters = GetOuterTypeParameters(node, true);
            var outerTypeParameters = alias?.TypeArguments is { Count: > 0 }
                ? allOuterTypeParameters
                : allOuterTypeParameters?.Where(tp => IsTypeParameterPossiblyReferenced(tp, node)).ToList();
            var root = new ConditionalRoot
            {
                Node = node,
                CheckType = checkType,
                ExtendsType = GetTypeFromTypeNode(node.ExtendsTypeSlot!),
                IsDistributive = (checkType.Flags & TypeFlags.TypeParameter) != 0,
                InferTypeParameters = GetInferTypeParameters(node),
                OuterTypeParameters = outerTypeParameters,
                Alias = alias,
            };
            links.ResolvedType = GetConditionalType(root, null, false, null);
            if (outerTypeParameters is not null)
            {
                root.Instantiations = new Dictionary<string, Type>(StringComparer.Ordinal);
                if (!IsInDistributiveContext(node, null))
                    root.Instantiations[GetConditionalTypeKey(outerTypeParameters, null, false)] = links.ResolvedType;
            }
        }
        return links.ResolvedType;
    }

    internal static string GetConditionalTypeKey(IReadOnlyList<Type> typeArguments, TypeAlias? alias, bool forConstraint) =>
        GetTypeListKey(typeArguments) + GetAliasKey(alias) + (forConstraint ? "!" : "");

    private Type GetConditionalType(ConditionalRoot root, TypeMapper? mapper, bool forConstraint, TypeAlias? alias)
    {
        Type? result = null;
        List<Type>? extraTypes = null;
        var tailCount = 0;
        var templateLimitVersion = templateExpansionLimits;

        // A direct child on the false path stays under the same alias. All other
        // eligible tails rebind the root and charge the budget only for a new alias.
        bool TryTailRecurse(Type branch, TypeMapper? branchMapper)
        {
            var (tailRoot, tailMapper) = GetTailRecursionRoot(branch, branchMapper);
            if (tailRoot is null)
                return false;
            root = tailRoot;
            mapper = tailMapper;
            alias = null;
            if (tailRoot.Alias is not null)
                tailCount++;
            return true;
        }

        while (true)
        {
            // A failed interpolation in a tail-recursive argument has
            // already reported its diagnostic. Do not expand it again.
            if (templateLimitVersion != templateExpansionLimits)
                return ErrorType;
            if (tailCount == 1000)
            {
                Error(currentNode, Diagnostic.Type_instantiation_is_excessively_deep_and_possibly_infinite);
                return ErrorType;
            }
            var checkType = InstantiateType(GetActualTypeVariable(root.CheckType), mapper)!;
            var extendsType = InstantiateType(root.ExtendsType, mapper)!;
            if (checkType == ErrorType || extendsType == ErrorType)
                return ErrorType;
            if (checkType == wildcardType || extendsType == wildcardType)
                return wildcardType;
            var checkTypeNode = SkipTypeParentheses(root.Node.CheckTypeSlot!);
            var extendsTypeNode = SkipTypeParentheses(root.Node.ExtendsTypeSlot!);
            var checkTuples = IsSimpleTupleType(checkTypeNode) && IsSimpleTupleType(extendsTypeNode) && checkTypeNode.ElementsList!.Count == extendsTypeNode.ElementsList!.Count;
            var checkTypeDeferred = IsDeferredType(checkType, checkTuples);
            TypeMapper? combinedMapper = null;
            if (root.InferTypeParameters is { Count: > 0 } inferTypeParameters)
            {
                // A constraint on an infer parameter can mention another infer parameter
                // or a parameter of the surrounding conditional. Resolve both before
                // checking a candidate, without fixing other pending inferences.
                var context = NewInferenceContext(inferTypeParameters, null, InferenceFlags.None, null);
                if (mapper is not null)
                    context.NonFixingMapper = CombineTypeMappers(context.NonFixingMapper, mapper)!;
                if (!checkTypeDeferred)
                    InferTypes(context.Inferences, checkType, extendsType, InferencePriority.NoConstraints | InferencePriority.AlwaysStrict, false);
                // Apply the inference mapper first, even for deferred conditionals.
                combinedMapper = mapper is null ? context.Mapper : CombineTypeMappers(context.Mapper, mapper);
            }
            var inferredExtendsType = combinedMapper is not null ? InstantiateType(root.ExtendsType, combinedMapper)! : extendsType;
            if (!checkTypeDeferred && !IsDeferredType(inferredExtendsType, checkTuples))
            {
                if ((inferredExtendsType.Flags & TypeFlags.AnyOrUnknown) == 0 &&
                    ((checkType.Flags & TypeFlags.Any) != 0 || !IsTypeAssignableTo(GetPermissiveInstantiation(checkType), GetPermissiveInstantiation(inferredExtendsType))))
                {
                    if ((checkType.Flags & TypeFlags.Any) != 0 || forConstraint && (inferredExtendsType.Flags & TypeFlags.Never) == 0 &&
                        SomeType(GetPermissiveInstantiation(inferredExtendsType), t => IsTypeAssignableTo(t, GetPermissiveInstantiation(checkType))))
                        (extraTypes ??= []).Add(InstantiateType(GetTypeFromTypeNode(root.Node.TrueTypeSlot!), combinedMapper ?? mapper)!);
                    var falseType = GetTypeFromTypeNode(root.Node.FalseTypeSlot!);
                    if ((falseType.Flags & TypeFlags.Conditional) != 0)
                    {
                        var newRoot = falseType.AsConditionalType().Root;
                        if (newRoot.Node.Parent == root.Node && (!newRoot.IsDistributive || newRoot.CheckType == root.CheckType))
                        {
                            root = newRoot;
                            continue;
                        }
                        if (TryTailRecurse(falseType, mapper))
                            continue;
                    }
                    result = InstantiateType(falseType, mapper);
                    break;
                }
                if ((inferredExtendsType.Flags & TypeFlags.AnyOrUnknown) != 0 || IsTypeAssignableTo(GetRestrictiveInstantiation(checkType), GetRestrictiveInstantiation(inferredExtendsType)))
                {
                    var trueType = GetTypeFromTypeNode(root.Node.TrueTypeSlot!);
                    var trueMapper = combinedMapper ?? mapper;
                    if (TryTailRecurse(trueType, trueMapper))
                        continue;
                    result = InstantiateType(trueType, trueMapper);
                    break;
                }
            }
            result = NewConditionalType(root, mapper, combinedMapper);
            result.Alias = alias ?? InstantiateTypeAlias(root.Alias, mapper!);
            break;
        }
        if (extraTypes is not null)
            return GetUnionType([.. extraTypes, result!]);
        return result!;
    }

    private (ConditionalRoot? Root, TypeMapper? Mapper) GetTailRecursionRoot(Type newType, TypeMapper? newMapper)
    {
        if ((newType.Flags & TypeFlags.Conditional) != 0 && newMapper is not null)
        {
            var newRoot = newType.AsConditionalType().Root;
            if (newRoot.OuterTypeParameters is { Count: > 0 } outer)
            {
                var typeParamMapper = CombineTypeMappers(newType.AsConditionalType().MapperField, newMapper)!;
                var typeArguments = outer.Select(typeParamMapper.Map).ToList();
                var newRootMapper = TypeMapper.NewTypeMapper(outer, typeArguments);
                var newCheckType = newRoot.IsDistributive ? TypeMapper.GetMappedType(newRoot.CheckType, newRootMapper) : null;
                if (newCheckType is null || newCheckType == newRoot.CheckType || (newCheckType.Flags & (TypeFlags.Union | TypeFlags.Never)) == 0)
                    return (newRoot, newRootMapper);
            }
        }
        return (null, null);
    }

    private static bool IsSimpleTupleType(Node node) =>
        node.Kind == Kind.TupleType && node.ElementsList is { Count: > 0 } elements && !elements.Any(static e =>
            e.Kind is Kind.OptionalType or Kind.RestType || e.Kind == Kind.NamedTupleMember && (e.QuestionTokenSlot is not null || e.DotDotDotTokenSlot is not null));

    private bool IsDeferredType(Type t, bool checkTuples) =>
        IsGenericType(t) || checkTuples && IsTupleType(t) && GetElementTypes(t).Any(IsGenericType);

    internal Type GetTrueTypeFromConditionalType(Type t)
    {
        var d = t.AsConditionalType();
        return d.ResolvedTrueType ??= InstantiateType(GetTypeFromTypeNode(d.Root.Node.TrueTypeSlot!), d.MapperField)!;
    }

    internal Type GetFalseTypeFromConditionalType(Type t)
    {
        var d = t.AsConditionalType();
        return d.ResolvedFalseType ??= InstantiateType(GetTypeFromTypeNode(d.Root.Node.FalseTypeSlot!), d.MapperField)!;
    }

    private Type GetInferredTrueTypeFromConditionalType(Type t)
    {
        var d = t.AsConditionalType();
        return d.ResolvedInferredTrueType ??= d.CombinedMapper is not null
            ? InstantiateType(GetTypeFromTypeNode(d.Root.Node.TrueTypeSlot!), d.CombinedMapper)!
            : GetTrueTypeFromConditionalType(t);
    }

    private Type GetTypeFromInferTypeNode(Node node)
    {
        var links = TypeNodeLinksOf(node);
        return links.ResolvedType ??= GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(node.TypeParameterSlot!)!);
    }

    internal Type CreateIterableType(Type iteratedType) =>
        CreateTypeFromGenericGlobalType(GetGlobalType("Iterable", 3, true), [iteratedType, VoidType, UndefinedType]);

    internal Type CreateArrayType(Type elementType) => CreateArrayTypeEx(elementType, false);

    internal Type CreateArrayTypeEx(Type elementType, bool readOnly) =>
        CreateTypeFromGenericGlobalType(readOnly ? globalReadonlyArrayType : globalArrayType, [elementType]);

    private static ElementFlags GetTupleElementFlags(Node node)
    {
        switch (node.Kind)
        {
            case Kind.OptionalType:
                return ElementFlags.Optional;
            case Kind.RestType:
                return GetArrayElementTypeNode(node.Type()!) is not null ? ElementFlags.Rest : ElementFlags.Variadic;
            case Kind.NamedTupleMember:
                if (node.QuestionTokenSlot is not null)
                    return ElementFlags.Optional;
                if (node.DotDotDotTokenSlot is not null)
                    return GetArrayElementTypeNode(node.Type()!) is not null ? ElementFlags.Rest : ElementFlags.Variadic;
                return ElementFlags.Required;
        }
        return ElementFlags.Required;
    }

    private TupleElementInfo GetTupleElementInfo(Node node) =>
        new(GetTupleElementFlags(node), node.Kind is Kind.NamedTupleMember or Kind.Parameter ? node : null);

    internal Type CreateTupleType(List<Type> elementTypes) =>
        CreateTupleTypeEx(elementTypes, [.. elementTypes.Select(static _ => new TupleElementInfo(ElementFlags.Required, null))], false);

    internal Type CreateTupleTypeEx(List<Type> elementTypes, List<TupleElementInfo> elementInfos, bool readOnly)
    {
        var tupleTarget = GetTupleTargetType(elementInfos, readOnly);
        if (tupleTarget == emptyGenericType)
            return emptyObjectType;
        if (elementTypes.Count != 0)
            return CreateNormalizedTypeReference(tupleTarget, elementTypes);
        return tupleTarget;
    }

    private Type GetTupleTargetType(List<TupleElementInfo> elementInfos, bool readOnly)
    {
        if (elementInfos.Count == 1 && (elementInfos[0].Flags & ElementFlags.Rest) != 0)
            return readOnly ? globalReadonlyArrayType : globalArrayType;
        var key = GetTupleKey(elementInfos, readOnly);
        if (!tupleTypes.TryGetValue(key, out var t))
        {
            t = CreateTupleTargetType(elementInfos, readOnly);
            tupleTypes[key] = t;
        }
        return t;
    }

    private Type CreateTupleTargetType(List<TupleElementInfo> elementInfos, bool readOnly)
    {
        var arity = elementInfos.Count;
        var minLength = elementInfos.Count(static e => (e.Flags & (ElementFlags.Required | ElementFlags.Variadic)) != 0);
        var typeParameters = new List<Type>(arity);
        var fixedLength = 0;
        var combinedFlags = ElementFlags.None;
        foreach (var element in elementInfos)
        {
            typeParameters.Add(NewTypeParameter(null));
            combinedFlags |= element.Flags;
            if ((combinedFlags & ElementFlags.Variable) == 0)
                fixedLength++;
        }
        var first = ReserveTupleElements(fixedLength);
        var lengthSymbol = NewSymbolEx(SymbolFlags.Property, "length", readOnly ? CheckFlags.Readonly : 0);
        if ((combinedFlags & ElementFlags.Variable) != 0)
        {
            ValueSymbolLinksOf(lengthSymbol).ResolvedType = NumberType;
        }
        else
        {
            var literalTypes = new List<Type>();
            for (var i = minLength; i <= arity; i++)
                literalTypes.Add(GetNumberLiteralType(i));
            ValueSymbolLinksOf(lengthSymbol).ResolvedType = GetUnionType(literalTypes);
        }
        var members = new MemberTable(null);
        members.Add(lengthSymbol);
        var t = NewObjectType(ObjectFlags.Tuple | ObjectFlags.Reference, null);
        var d = t.AsTupleType();
        d.ThisType = NewTypeParameter(null);
        d.ThisType.AsTypeParameter().IsThisType = true;
        d.ThisType.AsTypeParameter().Constraint = t;
        d.AllTypeParameters = [.. typeParameters, d.ThisType];
        d.Instantiations = new Dictionary<string, Type>(StringComparer.Ordinal) { [GetTypeListKey(d.TypeParameters())] = t };
        d.TargetType = t;
        d.ResolvedTypeArguments = [.. d.TypeParameters()];
        d.DeclaredMembersResolved = true;
        d.DeclaredMembers = new TupleMembers(d, members, first);
        d.ElementInfos = elementInfos;
        d.MinLength = minLength;
        d.FixedLength = fixedLength;
        d.CombinedFlags = combinedFlags;
        d.Readonly = readOnly;
        return t;
    }

    private Type? GetElementTypeOfSliceOfTupleType(Type t, int index, int endSkipCount, bool writing, bool noReductions)
    {
        var length = GetTypeReferenceArity(t) - endSkipCount;
        var elementInfos = t.TargetTupleType().ElementInfos;
        if (index < length)
        {
            var typeArguments = GetTypeArguments(t);
            var elementTypes = new List<Type>();
            for (var i = index; i < length; i++)
            {
                var e = typeArguments[i];
                if ((elementInfos[i].Flags & ElementFlags.Variadic) != 0)
                    e = GetIndexedAccessType(e, NumberType);
                elementTypes.Add(e);
            }
            if (writing)
                return GetIntersectionType(elementTypes);
            return GetUnionTypeEx(elementTypes, noReductions ? UnionReduction.None : UnionReduction.Literal, null, null);
        }
        return null;
    }

    internal Type? GetRestTypeOfTupleType(Type t) => GetElementTypeOfSliceOfTupleType(t, t.TargetTupleType().FixedLength, 0, false, false);

    private Type GetTupleElementTypeOutOfStartCount(Type t, double index, Type? undefinedLikeType) =>
        MapType(t, u =>
        {
            var restType = GetRestTypeOfTupleType(u);
            if (restType is null)
                return UndefinedType;
            if (undefinedLikeType is not null && index >= GetTotalFixedElementCount(u.TargetTupleType()))
                return GetUnionType([restType, undefinedLikeType]);
            return restType;
        })!;

    internal bool IsGenericType(Type t) => GetGenericObjectFlags(t) != 0;

    internal bool IsGenericObjectType(Type t) => (GetGenericObjectFlags(t) & ObjectFlags.IsGenericObjectType) != 0;

    internal bool IsGenericIndexType(Type t) => (GetGenericObjectFlags(t) & ObjectFlags.IsGenericIndexType) != 0;

    private ObjectFlags GetGenericObjectFlags(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ObjectFlags combinedFlags = 0;
        if ((t.Flags & (TypeFlags.UnionOrIntersection | TypeFlags.Substitution)) != 0)
        {
            if ((t.ObjectFlags & ObjectFlags.IsGenericTypeComputed) == 0)
            {
                if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
                {
                    foreach (var u in t.Types())
                        combinedFlags |= GetGenericObjectFlags(u);
                }
                else
                {
                    combinedFlags = GetGenericObjectFlags(t.AsSubstitutionType().BaseType) | GetGenericObjectFlags(t.AsSubstitutionType().SubstConstraint);
                }
                t.ObjectFlags |= ObjectFlags.IsGenericTypeComputed | combinedFlags;
            }
            return t.ObjectFlags & ObjectFlags.IsGenericType;
        }
        if ((t.Flags & TypeFlags.InstantiableNonPrimitive) != 0 || IsGenericMappedType(t) || IsGenericTupleType(t))
            combinedFlags |= ObjectFlags.IsGenericObjectType;
        if ((t.Flags & (TypeFlags.InstantiableNonPrimitive | TypeFlags.Index)) != 0 || IsGenericStringLikeType(t))
            combinedFlags |= ObjectFlags.IsGenericIndexType;
        return combinedFlags;
    }

    internal bool IsGenericMappedType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
        {
            var constraint = GetConstraintTypeFromMappedType(t);
            if (IsGenericIndexType(constraint))
                return true;
            var nameType = GetNameTypeFromMappedType(t);
            if (nameType is not null && IsGenericIndexType(InstantiateType(nameType, new SimpleTypeMapper(GetTypeParameterFromMappedType(t), constraint))!))
                return true;
        }
        return false;
    }

    // A union type which is reducible upon instantiation (meaning some members are removed under certain instantiations)
    // must be kept generic, as that instantiation information needs to flow through the type system. By replacing all
    // type parameters in the union with a special never type that is treated as a literal in `getReducedType`, we can cause
    // the `getReducedType` logic to reduce the resulting type if possible (since only intersections with conflicting
    // literal-typed properties are reducible).
    private bool IsGenericReducibleType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.Flags & TypeFlags.Union) != 0 && (t.ObjectFlags & ObjectFlags.ContainsIntersections) != 0 && t.Types().Any(IsGenericReducibleType) ||
            (t.Flags & TypeFlags.Intersection) != 0 && IsReducibleIntersection(t);
    }

    private bool IsReducibleIntersection(Type t)
    {
        var d = t.AsIntersectionType();
        d.UniqueLiteralFilledInstantiation ??= InstantiateType(t, uniqueLiteralMapper);
        return GetReducedType(d.UniqueLiteralFilledInstantiation!) != d.UniqueLiteralFilledInstantiation;
    }

    private Type GetConditionalFlowTypeOfType(Type t, Node node)
    {
        List<Type>? constraints = null;
        var covariant = true;
        Node? current = node;
        while (current is not null && !IsStatement(current))
        {
            var parent = current.Parent;
            if (parent is null)
                break;
            // only consider variance flipped by parameter locations - `keyof` types would usually be considered variance inverting, but
            // often get used in indexed accesses where they behave sortof invariantly, but our checking is lax
            if (IsParameterDeclaration(parent))
                covariant = !covariant;
            // Always substitute on type parameters, regardless of variance, since even
            // in contravariant positions, they may rely on substituted constraints to be valid
            if ((covariant || (t.Flags & TypeFlags.TypeVariable) != 0) && parent.Kind == Kind.ConditionalType && current == parent.TrueTypeSlot)
            {
                var constraint = GetImpliedConstraint(t, parent.CheckTypeSlot!, parent.ExtendsTypeSlot!);
                if (constraint is not null)
                    (constraints ??= []).Add(constraint);
            }
            else if ((t.Flags & TypeFlags.TypeParameter) != 0 && parent.Kind == Kind.MappedType && parent.NameTypeSlot is null && current == parent.Type())
            {
                var mappedType = GetTypeFromTypeNode(parent);
                if (GetTypeParameterFromMappedType(mappedType) == GetActualTypeVariable(t))
                {
                    var typeParameter = GetHomomorphicTypeVariable(mappedType);
                    if (typeParameter is not null)
                    {
                        var constraint = GetConstraintOfTypeParameter(typeParameter);
                        if (constraint is not null && EveryType(constraint, IsArrayOrTupleType))
                            (constraints ??= []).Add(GetUnionType([NumberType, numericStringType]));
                    }
                }
            }
            current = parent;
        }
        if (constraints is not null)
            return GetSubstitutionType(t, GetIntersectionType(constraints));
        return t;
    }

    private Type? GetImpliedConstraint(Type t, Node checkNode, Node extendsNode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsUnaryTupleTypeNode(checkNode) && IsUnaryTupleTypeNode(extendsNode))
            return GetImpliedConstraint(t, checkNode.ElementsList![0], extendsNode.ElementsList![0]);
        if (GetActualTypeVariable(GetTypeFromTypeNode(checkNode)) == GetActualTypeVariable(t))
            return GetTypeFromTypeNode(extendsNode);
        return null;
    }

    private static bool IsUnaryTupleTypeNode(Node node) => node.Kind == Kind.TupleType && node.ElementsList?.Count == 1;

    internal Type? GetConstraintOfType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.TypeParameter) != 0)
            return GetConstraintOfTypeParameter(t);
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
            return GetConstraintOfIndexedAccess(t);
        if ((t.Flags & TypeFlags.Conditional) != 0)
            return GetConstraintOfConditionalType(t);
        return GetBaseConstraintOfType(t);
    }

    internal Type? GetConstraintOfTypeParameter(Type typeParameter)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return HasNonCircularBaseConstraint(typeParameter) ? GetConstraintFromTypeParameter(typeParameter) : null;
    }

    private bool HasNonCircularBaseConstraint(Type t) => GetResolvedBaseConstraint(t, null) != circularConstraintType;

    internal Type? GetConstraintFromTypeParameter(Type t)
    {
        if ((t.Flags & TypeFlags.TypeParameter) == 0)
            return null;
        var tp = t.AsTypeParameter();
        if (tp.Constraint is null)
        {
            Type? constraint;
            if (tp.TargetType is not null)
            {
                constraint = InstantiateType(GetConstraintOfTypeParameter(tp.TargetType), tp.MapperField);
            }
            else
            {
                var constraintDeclaration = GetConstraintDeclaration(t);
                if (constraintDeclaration is not null)
                {
                    constraint = GetTypeFromTypeNode(constraintDeclaration);
                    if ((constraint.Flags & TypeFlags.Any) != 0 && !IsErrorType(constraint))
                        constraint = constraintDeclaration.Parent?.Parent?.Kind == Kind.MappedType ? stringNumberSymbolType : UnknownType;
                }
                else
                {
                    constraint = GetInferredTypeParameterConstraint(t, false);
                }
            }
            tp.Constraint = constraint ?? noConstraintType;
        }
        return tp.Constraint != noConstraintType ? tp.Constraint : null;
    }

    internal Type GetConstraintOrUnknownFromTypeParameter(Type t) => GetConstraintFromTypeParameter(t) ?? UnknownType;

    private Type? GetInferredTypeParameterConstraint(Type t, bool omitTypeReferences)
    {
        var inferences = new List<Type>();
        foreach (var declaration in t.Symbol?.Declarations ?? [])
        {
            if (declaration.Parent?.Kind != Kind.InferType)
                continue;
            var child = declaration.Parent;
            var parent = child.Parent;
            while (parent is not null && parent.Kind == Kind.ParenthesizedType)
            {
                child = parent;
                parent = child.Parent;
            }
            if (parent is null)
                continue;
            if (parent.Kind == Kind.TypeReference && !omitTypeReferences)
            {
                var typeParameters = GetTypeParametersForTypeReferenceOrImport(parent);
                if (typeParameters is not null)
                {
                    var index = parent.TypeArguments().ToList().IndexOf(child);
                    if (index >= 0 && index < typeParameters.Count)
                    {
                        var declaredConstraint = GetConstraintOfTypeParameter(typeParameters[index]);
                        if (declaredConstraint is not null)
                        {
                            var mapper = new DeferredTypeMapper(typeParameters, [.. typeParameters.Select((_, i) => (Func<Type>)(() => GetEffectiveTypeArgumentAtIndex(parent, typeParameters, i)))]);
                            var constraint = InstantiateType(declaredConstraint, mapper)!;
                            if (constraint != t)
                                inferences.Add(constraint);
                        }
                    }
                }
            }
            else if (IsParameterDeclaration(parent) && parent.DotDotDotTokenSlot is not null || parent.Kind == Kind.RestType ||
                parent.Kind == Kind.NamedTupleMember && parent.DotDotDotTokenSlot is not null)
            {
                inferences.Add(CreateArrayType(UnknownType));
            }
            else if (parent.Kind == Kind.TemplateLiteralTypeSpan)
            {
                inferences.Add(StringType);
            }
            else if (parent.Kind == Kind.TypeParameter && parent.Parent?.Kind == Kind.MappedType)
            {
                inferences.Add(stringNumberSymbolType);
            }
            else if (parent.Kind == Kind.MappedType && parent.Type() is { } member && SkipParentheses(member) == declaration.Parent &&
                parent.Parent is { Kind: Kind.ConditionalType, CheckTypeSlot: { Kind: Kind.MappedType } check } conditional &&
                conditional.ExtendsTypeSlot == parent && check.Type() is { } checkMember)
            {
                // For { [K in C]: F<K> } extends { [P in D]: infer U }, the
                // constraint on U is F<C>. K belongs to the checked map only.
                var memberType = GetTypeFromTypeNode(checkMember);
                var parameter = check.TypeParameterSlot!;
                var key = GetDeclaredTypeOfTypeParameter(GetSymbolOfDeclaration(parameter)!);
                var constraint = parameter.ConstraintSlot is { } keys ? GetTypeFromTypeNode(keys) : stringNumberSymbolType;
                inferences.Add(InstantiateType(memberType, new SimpleTypeMapper(key, constraint))!);
            }
        }
        return inferences.Count != 0 ? GetIntersectionType(inferences) : null;
    }

    private IReadOnlyList<Type>? GetTypeParametersForTypeReferenceOrImport(Node node)
    {
        var t = GetTypeFromTypeNode(node);
        if (!IsErrorType(t) && GetResolvedSymbolOrNil(node) is { } symbol)
            return GetTypeParametersForTypeAndSymbol(t, symbol);
        return null;
    }

    private IReadOnlyList<Type>? GetTypeParametersForTypeAndSymbol(Type t, Symbol symbol)
    {
        if (!IsErrorType(t))
        {
            if ((symbol.Flags & SymbolFlags.TypeAlias) != 0 && TypeAliasLinksOf(symbol).TypeParameters is { Count: > 0 } typeParameters)
                return typeParameters;
            if ((t.ObjectFlags & ObjectFlags.Reference) != 0)
                return t.Target()!.AsInterfaceType()!.LocalTypeParameters();
        }
        return null;
    }

    private Type GetEffectiveTypeArgumentAtIndex(Node node, IReadOnlyList<Type> typeParameters, int index)
    {
        var typeArguments = node.TypeArguments();
        if (index < typeArguments.Count)
            return GetTypeFromTypeNode(typeArguments[index]);
        return GetEffectiveTypeArguments(node, typeParameters)[index];
    }

    private Type? GetConstraintOfIndexedAccess(Type t) => HasNonCircularBaseConstraint(t) ? GetConstraintFromIndexedAccess(t) : null;

    private Type? GetConstraintFromIndexedAccess(Type t)
    {
        var d = t.AsIndexedAccessType();
        if (IsMappedTypeGenericIndexedAccess(t))
            return SubstituteIndexedMappedType(d.ObjectType, d.IndexType);
        var indexConstraint = GetSimplifiedTypeOrConstraint(d.IndexType);
        if (indexConstraint is not null && indexConstraint != d.IndexType)
        {
            var indexedAccess = GetIndexedAccessTypeOrUndefined(d.ObjectType, indexConstraint, d.AccessFlags, null, null);
            if (indexedAccess is not null)
                return indexedAccess;
        }
        var objectConstraint = GetSimplifiedTypeOrConstraint(d.ObjectType);
        if (objectConstraint is not null && objectConstraint != d.ObjectType)
            return GetIndexedAccessTypeOrUndefined(objectConstraint, d.IndexType, d.AccessFlags, null, null);
        return null;
    }

    private bool IsMappedTypeGenericIndexedAccess(Type t)
    {
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
        {
            var objectType = t.AsIndexedAccessType().ObjectType;
            return (objectType.ObjectFlags & ObjectFlags.Mapped) != 0 && !IsGenericMappedType(objectType) && IsGenericIndexType(t.AsIndexedAccessType().IndexType) &&
                (GetMappedTypeModifiers(objectType) & MappedTypeModifiers.ExcludeOptional) == 0 && objectType.AsMappedType().Declaration.NameTypeSlot is null;
        }
        return false;
    }

    private Type? GetConstraintOfConditionalType(Type t) => HasNonCircularBaseConstraint(t) ? GetConstraintFromConditionalType(t) : null;

    private Type GetConstraintFromConditionalType(Type t) => GetConstraintOfDistributiveConditionalType(t) ?? GetDefaultConstraintOfConditionalType(t);

    private Type GetDefaultConstraintOfConditionalType(Type t)
    {
        var d = t.AsConditionalType();
        if (d.ResolvedDefaultConstraint is null)
        {
            var trueConstraint = GetInferredTrueTypeFromConditionalType(t);
            var falseConstraint = GetFalseTypeFromConditionalType(t);
            d.ResolvedDefaultConstraint = IsTypeAny(trueConstraint) ? falseConstraint : IsTypeAny(falseConstraint) ? trueConstraint : GetUnionType([trueConstraint, falseConstraint]);
        }
        return d.ResolvedDefaultConstraint;
    }

    private Type? GetConstraintOfDistributiveConditionalType(Type t)
    {
        var d = t.AsConditionalType();
        if (!d.ResolvedConstraintOfDistributiveComputed)
        {
            d.ResolvedConstraintOfDistributiveComputed = true;
            if (d.Root.IsDistributive && (!cachedTypes.TryGetValue((CachedTypeKind.RestrictiveInstantiation, t.Id), out var restrictive) || restrictive != t))
            {
                var constraint = GetSimplifiedType(d.CheckType, false);
                if (constraint == d.CheckType)
                    constraint = GetConstraintOfType(constraint);
                if (constraint is not null && constraint != d.CheckType)
                {
                    var instantiated = GetConditionalTypeInstantiation(t, TypeMapper.PrependTypeMapping(d.Root.CheckType, constraint, d.MapperField), true, null);
                    if ((instantiated.Flags & TypeFlags.Never) == 0)
                        d.ResolvedConstraintOfDistributive = instantiated;
                }
            }
        }
        return d.ResolvedConstraintOfDistributive;
    }

    // ---- keyof ---------------------------------------------------------------------------

    internal Type GetIndexType(Type t) => GetIndexTypeEx(t, IndexFlags.None);

    internal Type GetIndexTypeEx(Type t, IndexFlags indexFlags)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        t = GetReducedType(t);
        if (IsNoInferType(t))
            return GetNoInferType(GetIndexTypeEx(t.AsSubstitutionType().BaseType, indexFlags));
        if (ShouldDeferIndexType(t, indexFlags))
            return GetIndexTypeForGenericType(t, indexFlags);
        if ((t.Flags & TypeFlags.Union) != 0)
            return GetIntersectionType([.. t.Types().Select(u => GetIndexTypeEx(u, indexFlags))]);
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return GetUnionType([.. t.Types().Select(u => GetIndexTypeEx(u, indexFlags))]);
        if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
            return GetIndexTypeForMappedType(t, indexFlags);
        if (t == wildcardType)
            return wildcardType;
        if ((t.Flags & TypeFlags.Unknown) != 0)
            return NeverType;
        if ((t.Flags & (TypeFlags.Any | TypeFlags.Never)) != 0)
            return stringNumberSymbolType;
        var include = ((indexFlags & IndexFlags.NoIndexSignatures) != 0 ? TypeFlags.StringLiteral : TypeFlags.StringLike) |
            ((indexFlags & IndexFlags.StringsOnly) != 0 ? TypeFlags.None : TypeFlags.NumberLike | TypeFlags.ESSymbolLike);
        return GetLiteralTypeFromProperties(t, include, indexFlags == IndexFlags.None);
    }

    private Type GetExtractStringType(Type t)
    {
        var extractTypeAlias = getGlobalExtractSymbol();
        return extractTypeAlias is not null ? GetTypeAliasInstantiation(extractTypeAlias, [t, StringType], null) : StringType;
    }

    private Type GetLiteralTypeFromProperties(Type t, TypeFlags include, bool includeOrigin)
    {
        var key = (t.Id, include, includeOrigin);
        if (propertiesTypes.TryGetValue(key, out var cached))
            return cached;
        Type? origin = null;
        if (includeOrigin && (t.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) != 0 || t.Alias is not null)
            origin = NewIndexType(t, IndexFlags.None);
        var props = GetPropertiesOfType(t);
        var indexInfos = GetIndexInfosOfType(t);
        var types = new List<Type>(props.Count + indexInfos.Count);
        foreach (var prop in props)
            types.Add(GetLiteralTypeFromProperty(prop, include, false));
        foreach (var info in indexInfos)
        {
            if (info != enumNumberIndexInfo && IsKeyTypeIncluded(info.KeyType, include))
                types.Add(info.KeyType == StringType && (include & TypeFlags.Number) != 0 ? stringOrNumberType : info.KeyType);
        }
        var result = GetUnionTypeEx(types, UnionReduction.Literal, null, origin);
        propertiesTypes[key] = result;
        return result;
    }

    internal Type GetLiteralTypeFromProperty(Symbol prop, TypeFlags include, bool includeNonPublic)
    {
        if (includeNonPublic || (GetDeclarationModifierFlagsFromSymbol(prop) & ModifierFlags.NonPublicAccessibilityModifier) == 0)
        {
            var t = ValueSymbolLinksOf(GetLateBoundSymbol(prop)).NameType;
            if (t is null)
            {
                if (prop.Name == InternalSymbolName.Default)
                {
                    t = GetStringLiteralType("default");
                }
                else
                {
                    var name = GetNameOfDeclaration(prop.ValueDeclaration);
                    if (name is not null)
                        t = GetLiteralTypeFromPropertyName(name);
                    if (t is null && !IsKnownSymbol(prop))
                        t = GetStringLiteralType(SymbolName(prop));
                }
            }
            if (t is not null && (t.Flags & include) != 0)
                return t;
        }
        return NeverType;
    }

    internal Type GetLiteralTypeFromPropertyName(Node name)
    {
        if (IsPrivateIdentifier(name))
            return NeverType;
        if (IsNumericLiteral(name))
            return GetRegularTypeOfLiteralType(CheckExpression(name));
        if (IsComputedPropertyName(name))
            return GetRegularTypeOfLiteralType(CheckComputedPropertyName(name));
        var propertyName = GetPropertyNameForPropertyNameNode(name);
        if (propertyName != InternalSymbolName.Missing)
            return GetStringLiteralType(propertyName);
        if (IsExpressionKind(name.Kind))
            return GetRegularTypeOfLiteralType(CheckExpression(name));
        return NeverType;
    }

    private static bool IsKeyTypeIncluded(Type keyType, TypeFlags include)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (keyType.Flags & include) != 0 || (keyType.Flags & TypeFlags.Intersection) != 0 && keyType.Types().Any(t => IsKeyTypeIncluded(t, include));
    }

    private static bool IsInvalidComputedPropertyName(Node node) =>
        node.Parent?.Parent is { } grandparent && (grandparent.Kind == Kind.TypeLiteral || IsClassLike(grandparent) || IsInterfaceDeclaration(grandparent)) &&
        IsBinaryExpression(node.Expression()) && node.Expression()!.OperatorTokenSlot!.Kind == Kind.InKeyword &&
        node.Parent.Kind is not (Kind.GetAccessor or Kind.SetAccessor);

    internal Type CheckComputedPropertyName(Node node)
    {
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            links.ResolvedType = circularConstraintType;
            if (IsInvalidComputedPropertyName(node))
                return links.ResolvedType = ErrorType;
            links.ResolvedType = GetRegularTypeOfLiteralType(CheckExpression(node.Expression()!));
            // This will allow types number, string, symbol or any. It will also allow enums, the unknown
            // type, and any union of these types (like string | number).
            if ((links.ResolvedType.Flags & TypeFlags.Nullable) != 0 ||
                !IsTypeAssignableToKind(links.ResolvedType, TypeFlags.StringLike | TypeFlags.NumberLike | TypeFlags.ESSymbolLike) &&
                !IsTypeAssignableTo(links.ResolvedType, stringNumberSymbolType))
                Error(node, Diagnostic.A_computed_property_name_must_be_of_type_string_number_symbol_or_any);
        }
        return links.ResolvedType;
    }

    internal static bool IsNoInferType(Type t) => (t.Flags & TypeFlags.Substitution) != 0 && (t.AsSubstitutionType().SubstConstraint.Flags & TypeFlags.Unknown) != 0;

    private Type GetSubstitutionIntersection(Type t) =>
        IsNoInferType(t) ? t.AsSubstitutionType().BaseType : GetIntersectionType([t.AsSubstitutionType().SubstConstraint, t.AsSubstitutionType().BaseType]);

    private bool ShouldDeferIndexType(Type t, IndexFlags indexFlags) =>
        (t.Flags & TypeFlags.InstantiableNonPrimitive) != 0 ||
        IsGenericTupleType(t) ||
        IsGenericMappedType(t) && GetNameTypeFromMappedType(t) is not null ||
        (t.Flags & TypeFlags.Union) != 0 && (indexFlags & IndexFlags.NoReducibleCheck) == 0 && IsGenericReducibleType(t) ||
        (t.Flags & TypeFlags.Intersection) != 0 && MaybeTypeOfKind(t, TypeFlags.Instantiable) && t.Types().Any(IsEmptyAnonymousObjectType);

    private MappedTypeNameTypeKind GetMappedTypeNameTypeKind(Type t)
    {
        var nameType = GetNameTypeFromMappedType(t);
        if (nameType is null)
            return MappedTypeNameTypeKind.None;
        return IsTypeAssignableTo(nameType, GetTypeParameterFromMappedType(t)) ? MappedTypeNameTypeKind.Filtering : MappedTypeNameTypeKind.Remapping;
    }

    private Type GetIndexTypeForGenericType(Type t, IndexFlags indexFlags)
    {
        var key = ((indexFlags & IndexFlags.StringsOnly) != 0 ? CachedTypeKind.StringIndexType : CachedTypeKind.IndexType, t.Id);
        if (cachedTypes.TryGetValue(key, out var indexType))
            return indexType;
        indexType = NewIndexType(t, indexFlags & IndexFlags.StringsOnly);
        cachedTypes[key] = indexType;
        return indexType;
    }

    private Type GetIndexTypeForMappedType(Type t, IndexFlags indexFlags)
    {
        var typeParameter = GetTypeParameterFromMappedType(t);
        var constraintType = GetConstraintTypeFromMappedType(t);
        var nameType = GetNameTypeFromMappedType(t.AsMappedType().TargetType ?? t);
        if (nameType is null && (indexFlags & IndexFlags.NoIndexSignatures) == 0)
            return constraintType;
        var keyTypes = new List<Type>();
        void AddMemberForKeyType(Type keyType)
        {
            var propNameType = nameType is not null ? InstantiateType(nameType, TypeMapper.AppendTypeMapping(t.AsMappedType().MapperField, typeParameter, keyType))! : keyType;
            keyTypes.Add(propNameType == StringType ? stringOrNumberType : propNameType);
        }
        if (IsGenericIndexType(constraintType))
        {
            if (IsMappedTypeWithKeyofConstraintDeclaration(t))
                return GetIndexTypeForGenericType(t, indexFlags);
            ForEachType(constraintType, AddMemberForKeyType);
        }
        else if (IsMappedTypeWithKeyofConstraintDeclaration(t))
        {
            var modifiersType = GetApparentType(GetModifiersTypeFromMappedType(t));
            ForEachMappedTypePropertyKeyTypeAndIndexSignatureKeyType(modifiersType, TypeFlags.StringOrNumberLiteralOrUnique, (indexFlags & IndexFlags.StringsOnly) != 0, AddMemberForKeyType);
        }
        else
        {
            ForEachType(GetLowerBoundOfKeyType(constraintType), AddMemberForKeyType);
        }
        var result = (indexFlags & IndexFlags.NoIndexSignatures) != 0
            ? FilterType(GetUnionType(keyTypes), static u => (u.Flags & (TypeFlags.Any | TypeFlags.String)) == 0)
            : GetUnionType(keyTypes);
        if ((result.Flags & TypeFlags.Union) != 0 && (constraintType.Flags & TypeFlags.Union) != 0 && GetTypeListKey(result.Types()) == GetTypeListKey(constraintType.Types()))
            return constraintType;
        return result;
    }

    // ---- indexed access -------------------------------------------------------------------------

    internal Type GetIndexedAccessType(Type objectType, Type indexType) => GetIndexedAccessTypeEx(objectType, indexType, AccessFlags.None, null, null);

    internal Type GetIndexedAccessTypeEx(Type objectType, Type indexType, AccessFlags accessFlags, Node? accessNode, TypeAlias? alias) =>
        GetIndexedAccessTypeOrUndefined(objectType, indexType, accessFlags, accessNode, alias) ?? (accessNode is not null ? ErrorType : UnknownType);

    internal Type? GetIndexedAccessTypeOrUndefined(Type objectType, Type indexType, AccessFlags accessFlags, Node? accessNode, TypeAlias? alias)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (objectType == wildcardType || indexType == wildcardType)
            return wildcardType;
        objectType = GetReducedType(objectType);
        if (IsStringIndexSignatureOnlyType(objectType) && (indexType.Flags & TypeFlags.Nullable) == 0 && IsTypeAssignableToKind(indexType, TypeFlags.String | TypeFlags.Number))
            indexType = StringType;
        if (compilerOptions.NoUncheckedIndexedAccess && (accessFlags & AccessFlags.ExpressionPosition) != 0)
            accessFlags |= AccessFlags.IncludeUndefined;
        if (ShouldDeferIndexedAccessType(objectType, indexType, accessNode))
        {
            if ((objectType.Flags & TypeFlags.AnyOrUnknown) != 0)
                return objectType;
            var persistentAccessFlags = accessFlags & AccessFlags.Persistent;
            var key = GetIndexedAccessKey(objectType, indexType, persistentAccessFlags, alias);
            if (!indexedAccessTypes.TryGetValue(key, out var t))
            {
                t = NewIndexedAccessType(objectType, indexType, persistentAccessFlags);
                t.Alias = alias;
                indexedAccessTypes[key] = t;
            }
            return t;
        }
        var apparentObjectType = GetReducedApparentType(objectType);
        if ((indexType.Flags & TypeFlags.Union) != 0 && (indexType.Flags & TypeFlags.Boolean) == 0)
        {
            var propTypes = new List<Type>();
            var wasMissingProp = false;
            foreach (var t in indexType.Types())
            {
                var propType = GetPropertyTypeForIndexType(objectType, apparentObjectType, t, indexType, accessNode, accessFlags | (wasMissingProp ? AccessFlags.SuppressNoImplicitAnyError : 0));
                if (propType is not null)
                    propTypes.Add(propType);
                else if (accessNode is null)
                    return null;
                else
                    wasMissingProp = true;
            }
            if (wasMissingProp)
                return null;
            if ((accessFlags & AccessFlags.Writing) != 0)
                return GetIntersectionTypeEx(propTypes, IntersectionFlags.None, alias);
            return GetUnionTypeEx(propTypes, UnionReduction.Literal, alias, null);
        }
        return GetPropertyTypeForIndexType(objectType, apparentObjectType, indexType, indexType, accessNode, accessFlags | AccessFlags.CacheSymbol | AccessFlags.ReportDeprecated);
    }

    // getPropertyTypeForIndexType: Checker.IndexedAccess.cs.

    private static string GetPropertyNameFromIndex(Type indexType, Node? accessNode)
    {
        if (IsTypeUsableAsPropertyName(indexType))
            return GetPropertyNameFromType(indexType);
        if (accessNode is not null && IsPropertyName(accessNode))
            return GetPropertyNameForPropertyNameNode(accessNode);
        return InternalSymbolName.Missing;
    }

    private bool IsStringIndexSignatureOnlyType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.Flags & TypeFlags.Object) != 0 && (t.ObjectFlags & (ObjectFlags.ClassOrInterface | ObjectFlags.Reference)) == 0 && !IsGenericMappedType(t) &&
            GetPropertiesOfType(t).Count == 0 && GetIndexInfosOfType(t).Count == 1 && GetIndexInfoOfType(t, StringType) is not null ||
            (t.Flags & TypeFlags.UnionOrIntersection) != 0 && t.Types().All(IsStringIndexSignatureOnlyType);
    }

    private bool ShouldDeferIndexedAccessType(Type objectType, Type indexType, Node? accessNode)
    {
        if (IsGenericIndexType(indexType))
            return true;
        if (accessNode is not null && accessNode.Kind != Kind.IndexedAccessType)
            return IsGenericTupleType(objectType) && !IndexTypeLessThan(indexType, GetTotalFixedElementCount(objectType.TargetTupleType()));
        return IsGenericObjectType(objectType) && !(IsTupleType(objectType) && IndexTypeLessThan(indexType, GetTotalFixedElementCount(objectType.TargetTupleType()))) ||
            IsGenericReducibleType(objectType);
    }

    private static bool IndexTypeLessThan(Type indexType, int limit) =>
        EveryType(indexType, t =>
        {
            if ((t.Flags & TypeFlags.StringOrNumberLiteral) != 0)
            {
                var propName = GetPropertyNameFromType(t);
                if (JsNumber.IsNumericLiteralName(propName))
                {
                    var index = JsNumber.FromString(propName);
                    return index >= 0 && index < limit;
                }
            }
            return false;
        });

    internal Type GetNoInferType(Type t) => IsNoInferTargetType(t) ? GetOrCreateSubstitutionType(t, UnknownType) : t;

    private bool IsNoInferTargetType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (t.Flags & TypeFlags.UnionOrIntersection) != 0 && t.Types().Any(IsNoInferTargetType) ||
            (t.Flags & TypeFlags.Substitution) != 0 && !IsNoInferType(t) && IsNoInferTargetType(t.AsSubstitutionType().BaseType) ||
            (t.Flags & TypeFlags.Object) != 0 && !IsEmptyAnonymousObjectType(t) ||
            (t.Flags & (TypeFlags.Instantiable & ~TypeFlags.Substitution)) != 0 && !IsPatternLiteralType(t);
    }

    internal Type GetSubstitutionType(Type baseType, Type constraint)
    {
        if ((constraint.Flags & TypeFlags.AnyOrUnknown) != 0 || constraint == baseType || (baseType.Flags & TypeFlags.Any) != 0)
            return baseType;
        return GetOrCreateSubstitutionType(baseType, constraint);
    }

    private Type GetOrCreateSubstitutionType(Type baseType, Type constraint)
    {
        var key = (baseType.Id, constraint.Id);
        if (substitutionTypes.TryGetValue(key, out var cached))
            return cached;
        var result = NewSubstitutionType(baseType, constraint);
        substitutionTypes[key] = result;
        return result;
    }

    // ---- base constraints --------------------------------------------------------------------------

    internal Type GetBaseConstraintOrType(Type t) => GetBaseConstraintOfType(t) ?? t;

    internal Type? GetBaseConstraintOfType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & (TypeFlags.InstantiableNonPrimitive | TypeFlags.UnionOrIntersection | TypeFlags.TemplateLiteral | TypeFlags.StringMapping | TypeFlags.Index)) != 0 || IsGenericTupleType(t))
        {
            var constraint = GetResolvedBaseConstraint(t, null);
            return constraint != noConstraintType && constraint != circularConstraintType ? constraint : null;
        }
        return null;
    }

    // baseConstraintFrame: a type's recursion identity and type ID on the GetResolvedBaseConstraint
    // stack.
    private readonly record struct BaseConstraintFrame(object Identity, int Id);

    // repeatsInBaseConstraintWalk: whether the candidate type shares a recursion identity with a
    // frame on the stack and has an equal or higher type ID. Type IDs are assigned in creation order:
    // expanding instantiations (Foo<T> -> Foo<Foo<T>>) create types with higher IDs, while walking
    // into component types with the same identity, such as the object type of an indexed access
    // (T["a"]["a"] -> T["a"]), moves to lower IDs and terminates.
    private static bool RepeatsInBaseConstraintWalk(object identity, int id, List<BaseConstraintFrame> stack)
    {
        foreach (var f in stack)
        {
            if (Equals(f.Identity, identity) && id >= f.Id)
                return true;
        }
        return false;
    }

    private Type GetResolvedBaseConstraint(Type t, List<BaseConstraintFrame>? stack)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var constrained = t.AsConstrainedType();
        if (constrained is null)
            return t;
        if (constrained.ResolvedBaseConstraint is not null)
            return constrained.ResolvedBaseConstraint;
        if (!PushTypeResolution(t, TypeSystemPropertyName.ResolvedBaseConstraint))
            return circularConstraintType;
        Type? constraint = null;
        var identity = GetRecursionIdentity(t);
        stack ??= [];
        if (stack.Count < 10 || stack.Count < 50 && !RepeatsInBaseConstraintWalk(identity, t.Id, stack))
            constraint = ComputeBaseConstraint(GetSimplifiedType(t, false), [.. stack, new BaseConstraintFrame(identity, t.Id)]);
        if (!PopTypeResolution())
        {
            if ((t.Flags & TypeFlags.TypeParameter) != 0 && GetConstraintDeclaration(t) is { } errorNode)
            {
                RecordCircularTypeFailure(errorNode, $"type parameter constraint for '{t.Symbol?.Name}'");
                Error(errorNode, Diagnostic.Type_parameter_0_has_a_circular_constraint, TypeToString(t));
            }
            constraint = circularConstraintType;
        }
        constraint ??= noConstraintType;
        constrained.ResolvedBaseConstraint ??= constraint;
        return constraint;
    }

    private Type? ComputeBaseConstraint(Type t, List<BaseConstraintFrame> stack)
    {
        if ((t.Flags & TypeFlags.TypeParameter) != 0)
        {
            var constraint = GetConstraintFromTypeParameter(t);
            if (t.AsTypeParameter().IsThisType)
                return constraint;
            return GetNextBaseConstraint(constraint, stack);
        }
        if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
        {
            var types = t.Types();
            var constraints = new List<Type>(types.Count);
            var different = false;
            foreach (var s in types)
            {
                var constraint = GetNextBaseConstraint(s, stack);
                if (constraint is not null)
                {
                    if (constraint != s)
                        different = true;
                    constraints.Add(constraint);
                }
                else
                {
                    different = true;
                }
            }
            if (!different)
                return t;
            if ((t.Flags & TypeFlags.Union) != 0 && constraints.Count == types.Count)
                return GetUnionType(constraints);
            if ((t.Flags & TypeFlags.Intersection) != 0 && constraints.Count != 0)
                return GetIntersectionType(constraints);
            return null;
        }
        if ((t.Flags & TypeFlags.Index) != 0)
        {
            if (IsGenericMappedType(t.AsIndexType().TargetType))
            {
                var mappedType = t.AsIndexType().TargetType;
                if (GetNameTypeFromMappedType(mappedType) is not null && !IsMappedTypeWithKeyofConstraintDeclaration(mappedType))
                    return GetNextBaseConstraint(GetIndexTypeForMappedType(mappedType, IndexFlags.None), stack);
            }
            return stringNumberSymbolType;
        }
        if ((t.Flags & TypeFlags.TemplateLiteral) != 0)
        {
            var types = t.Types();
            var constraints = types.Select(s => GetNextBaseConstraint(s, stack)).Where(static c => c is not null).Select(static c => c!).ToList();
            return constraints.Count == types.Count ? GetTemplateLiteralType(t.AsTemplateLiteralType().Texts, constraints) : StringType;
        }
        if ((t.Flags & TypeFlags.StringMapping) != 0)
        {
            var constraint = GetNextBaseConstraint(t.Target(), stack);
            return constraint is not null && constraint != t.Target() ? GetStringMappingType(t.Symbol!, constraint) : StringType;
        }
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
        {
            if (IsMappedTypeGenericIndexedAccess(t))
                return GetNextBaseConstraint(SubstituteIndexedMappedType(t.AsIndexedAccessType().ObjectType, t.AsIndexedAccessType().IndexType), stack);
            var baseObjectType = GetNextBaseConstraint(t.AsIndexedAccessType().ObjectType, stack);
            var baseIndexType = GetNextBaseConstraint(t.AsIndexedAccessType().IndexType, stack);
            if (baseObjectType is null || baseIndexType is null)
                return null;
            return GetNextBaseConstraint(GetIndexedAccessTypeOrUndefined(baseObjectType, baseIndexType, t.AsIndexedAccessType().AccessFlags, null, null), stack);
        }
        if ((t.Flags & TypeFlags.Conditional) != 0)
        {
            if (conditionalConstraintDepth >= 100)
                return null;
            conditionalConstraintDepth++;
            var constraint = GetConstraintFromConditionalType(t);
            conditionalConstraintDepth--;
            return GetNextBaseConstraint(constraint, stack);
        }
        if ((t.Flags & TypeFlags.Substitution) != 0)
            return GetNextBaseConstraint(GetSubstitutionIntersection(t), stack);
        if (IsGenericTupleType(t))
        {
            var elementTypes = GetElementTypes(t);
            var elementInfos = t.TargetTupleType().ElementInfos;
            var newElements = new List<Type>(elementTypes.Count);
            for (var i = 0; i < elementTypes.Count; i++)
            {
                var v = elementTypes[i];
                var newElement = v;
                if ((v.Flags & TypeFlags.TypeParameter) != 0 && (elementInfos[i].Flags & ElementFlags.Variadic) != 0)
                {
                    var constraint = GetNextBaseConstraint(v, stack);
                    if (constraint is not null && constraint != v && EveryType(constraint, n => IsArrayOrTupleType(n) && !IsGenericTupleType(n)))
                        newElement = constraint;
                }
                newElements.Add(newElement);
            }
            return CreateTupleTypeEx(newElements, elementInfos, t.TargetTupleType().Readonly);
        }
        return t;
    }

    private Type? GetNextBaseConstraint(Type? t, List<BaseConstraintFrame> stack)
    {
        if (t is null)
            return null;
        var constraint = GetResolvedBaseConstraint(t, stack);
        return constraint == noConstraintType || constraint == circularConstraintType ? null : constraint;
    }

    // relater.go getRecursionIdentity
    private static object GetRecursionIdentity(Type t) => GetRecursionIdentityFromTarget(GetRecursionIdentityTarget(t));

    private static Type GetRecursionIdentityTarget(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
            return GetRecursionIdentityTarget(t.AsIndexedAccessType().ObjectType);
        if ((t.ObjectFlags & ObjectFlags.InstantiatedMapped) == ObjectFlags.InstantiatedMapped)
        {
            var target = t.Checker.GetModifiersTypeFromMappedType(t);
            if (target.Symbol is not null || (target.Flags & TypeFlags.Intersection) != 0 && target.Types().Any(static u => u.Symbol is not null))
                return GetRecursionIdentityTarget(target);
        }
        return t;
    }

    private static object GetRecursionIdentityFromTarget(Type t)
    {
        // Object and array literals are known not to contain recursive references and don't need a recursion identity.
        if ((t.Flags & TypeFlags.Object) != 0 && !IsObjectOrArrayLiteralType(t))
        {
            if ((t.ObjectFlags & ObjectFlags.Reference) != 0 && t.AsTypeReference()!.Node is { } node)
                return node;
            if (t.Symbol is not null && !((t.ObjectFlags & ObjectFlags.Anonymous) != 0 && (t.Symbol.Flags & SymbolFlags.Class) != 0) && (t.ObjectFlags & ObjectFlags.FromTypeNode) == 0)
                return t.Symbol;
            if (IsTupleType(t) && (t.ObjectFlags & ObjectFlags.FromTypeNode) == 0)
                return t.Target()!;
        }
        if ((t.Flags & TypeFlags.TypeParameter) != 0 && t.Symbol is not null)
            return t.Symbol;
        if ((t.Flags & TypeFlags.Conditional) != 0)
            return t.AsConditionalType().Root.Node;
        return t;
    }

    internal static bool IsObjectOrArrayLiteralType(Type t) => (t.ObjectFlags & (ObjectFlags.ObjectLiteral | ObjectFlags.ArrayLiteral)) != 0;

    internal static bool MaybeTypeOfKind(Type t, TypeFlags kind)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & kind) != 0)
            return true;
        if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
            foreach (var member in t.Types())
                if (MaybeTypeOfKind(member, kind))
                    return true;
        return false;
    }

    internal bool MaybeTypeOfKindConsideringBaseConstraint(Type t, TypeFlags kind) =>
        MaybeTypeOfKind(t, kind) || MaybeTypeOfKind(GetBaseConstraintOrType(t), kind);

    internal bool AllTypesAssignableToKind(Type source, TypeFlags kind)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return (source.Flags & TypeFlags.Union) != 0 ? source.Types().All(u => AllTypesAssignableToKind(u, kind)) : IsTypeAssignableToKind(source, kind);
    }

    internal bool IsTypeAssignableToKind(Type source, TypeFlags kind) => IsTypeAssignableToKindEx(source, kind, false);

    internal bool IsTypeAssignableToKindEx(Type source, TypeFlags kind, bool strict)
    {
        if ((source.Flags & kind) != 0)
            return true;
        if (strict && (source.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void | TypeFlags.Undefined | TypeFlags.Null)) != 0)
            return false;
        return (kind & TypeFlags.NumberLike) != 0 && IsTypeAssignableTo(source, NumberType) ||
            (kind & TypeFlags.BigIntLike) != 0 && IsTypeAssignableTo(source, BigintType) ||
            (kind & TypeFlags.StringLike) != 0 && IsTypeAssignableTo(source, StringType) ||
            (kind & TypeFlags.BooleanLike) != 0 && IsTypeAssignableTo(source, BooleanType) ||
            (kind & TypeFlags.Void) != 0 && IsTypeAssignableTo(source, VoidType) ||
            (kind & TypeFlags.Never) != 0 && IsTypeAssignableTo(source, NeverType) ||
            (kind & TypeFlags.Null) != 0 && IsTypeAssignableTo(source, NullType) ||
            (kind & TypeFlags.Undefined) != 0 && IsTypeAssignableTo(source, UndefinedType) ||
            (kind & TypeFlags.ESSymbol) != 0 && IsTypeAssignableTo(source, EsSymbolType) ||
            (kind & TypeFlags.NonPrimitive) != 0 && IsTypeAssignableTo(source, nonPrimitiveType);
    }

    private static bool IsConstEnumObjectType(Type t) =>
        (t.ObjectFlags & ObjectFlags.Anonymous) != 0 && t.Symbol is not null && (t.Symbol.Flags & SymbolFlags.ConstEnum) != 0;

    internal Ternary CompareProperties(Symbol sourceProp, Symbol targetProp, Func<Type, Type, Ternary> compareTypes)
    {
        if (sourceProp == targetProp)
            return Ternary.True;
        var sourcePropAccessibility = GetDeclarationModifierFlagsFromSymbol(sourceProp) & ModifierFlags.NonPublicAccessibilityModifier;
        var targetPropAccessibility = GetDeclarationModifierFlagsFromSymbol(targetProp) & ModifierFlags.NonPublicAccessibilityModifier;
        if (sourcePropAccessibility != targetPropAccessibility)
            return Ternary.False;
        if (sourcePropAccessibility != 0)
        {
            if (GetTargetSymbol(sourceProp) != GetTargetSymbol(targetProp))
                return Ternary.False;
        }
        else if ((sourceProp.Flags & SymbolFlags.Optional) != (targetProp.Flags & SymbolFlags.Optional))
        {
            return Ternary.False;
        }
        if (IsReadonlySymbol(sourceProp) != IsReadonlySymbol(targetProp))
            return Ternary.False;
        return compareTypes(GetNonMissingTypeOfSymbol(sourceProp), GetNonMissingTypeOfSymbol(targetProp));
    }

    internal static Ternary CompareTypesEqual(Type s, Type t) => s == t ? Ternary.True : Ternary.False;

    // ---- simplification --------------------------------------------------------------------------

    internal Type GetSimplifiedType(Type t, bool writing)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
            return GetSimplifiedIndexedAccessType(t, writing);
        if ((t.Flags & TypeFlags.Conditional) != 0)
            return GetSimplifiedConditionalType(t, writing);
        if ((t.Flags & TypeFlags.Index) != 0)
            return GetSimplifiedIndexType(t);
        return t;
    }

    private Type GetSimplifiedIndexType(Type t)
    {
        var target = t.AsIndexType().TargetType;
        if (IsGenericMappedType(target) && GetNameTypeFromMappedType(target) is not null && !IsMappedTypeWithKeyofConstraintDeclaration(target))
            return GetIndexTypeForMappedType(target, IndexFlags.None);
        return t;
    }

    private Type GetSimplifiedIndexedAccessType(Type t, bool writing)
    {
        var key = (writing ? CachedTypeKind.IndexedAccessForWriting : CachedTypeKind.IndexedAccessForReading, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached == circularConstraintType ? t : cached;
        cachedTypes[key] = t;
        var result = GetSimplifiedIndexedAccessTypeWorker(t, writing);
        if (result != t)
        {
            result = RemoveType(result, t);
            cachedTypes[key] = result;
        }
        return result;
    }

    private Type GetSimplifiedIndexedAccessTypeWorker(Type t, bool writing)
    {
        var objectType = GetSimplifiedType(t.AsIndexedAccessType().ObjectType, writing);
        var indexType = GetSimplifiedType(t.AsIndexedAccessType().IndexType, writing);
        var distributedOverIndex = DistributeObjectOverIndexType(objectType, indexType, writing);
        if (distributedOverIndex is not null)
            return distributedOverIndex;
        if ((indexType.Flags & TypeFlags.Instantiable) == 0)
        {
            var distributedOverObject = DistributeIndexOverObjectType(objectType, indexType, writing);
            if (distributedOverObject is not null)
                return distributedOverObject;
        }
        if (IsGenericTupleType(objectType) && (indexType.Flags & TypeFlags.NumberLike) != 0)
        {
            var elementType = GetElementTypeOfSliceOfTupleType(objectType, (indexType.Flags & TypeFlags.Number) != 0 ? 0 : objectType.TargetTupleType().FixedLength, 0, writing, false);
            if (elementType is not null)
                return elementType;
        }
        if (IsGenericMappedType(objectType) && GetMappedTypeNameTypeKind(objectType) != MappedTypeNameTypeKind.Remapping)
            return MapType(SubstituteIndexedMappedType(objectType, t.AsIndexedAccessType().IndexType), u => GetSimplifiedType(u, writing))!;
        return t;
    }

    private Type? DistributeObjectOverIndexType(Type objectType, Type indexType, bool writing)
    {
        if ((indexType.Flags & TypeFlags.Union) != 0)
        {
            var types = indexType.Types().Select(t => GetSimplifiedType(GetIndexedAccessType(objectType, t), writing)).ToList();
            return writing ? GetIntersectionType(types) : GetUnionType(types);
        }
        return null;
    }

    private Type? DistributeIndexOverObjectType(Type objectType, Type indexType, bool writing)
    {
        if ((objectType.Flags & TypeFlags.Union) != 0 || (objectType.Flags & TypeFlags.Intersection) != 0 && !ShouldDeferIndexType(objectType, IndexFlags.None))
        {
            var types = objectType.Types().Select(t => GetSimplifiedType(GetIndexedAccessType(t, indexType), writing)).ToList();
            return (objectType.Flags & TypeFlags.Intersection) != 0 || writing ? GetIntersectionType(types) : GetUnionType(types);
        }
        return null;
    }

    private Type GetSimplifiedConditionalType(Type t, bool writing)
    {
        var key = (writing ? CachedTypeKind.SimplifiedConditionalTypeForWriting : CachedTypeKind.SimplifiedConditionalTypeForReading, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var result = GetSimplifiedConditionalTypeWorker(t, writing);
        cachedTypes[key] = result;
        return result;
    }

    private Type GetSimplifiedConditionalTypeWorker(Type t, bool writing)
    {
        var checkType = t.AsConditionalType().CheckType;
        var extendsType = t.AsConditionalType().ExtendsType;
        var trueType = GetTrueTypeFromConditionalType(t);
        var falseType = GetFalseTypeFromConditionalType(t);
        if ((falseType.Flags & TypeFlags.Never) != 0 && GetActualTypeVariable(trueType) == GetActualTypeVariable(checkType))
        {
            if ((checkType.Flags & TypeFlags.Any) != 0 || IsTypeAssignableTo(GetRestrictiveInstantiation(checkType), GetRestrictiveInstantiation(extendsType)))
                return GetSimplifiedType(trueType, writing);
            if (IsIntersectionEmpty(checkType, extendsType))
                return NeverType;
        }
        else if ((trueType.Flags & TypeFlags.Never) != 0 && GetActualTypeVariable(falseType) == GetActualTypeVariable(checkType))
        {
            if ((checkType.Flags & TypeFlags.Any) == 0 && IsTypeAssignableTo(GetRestrictiveInstantiation(checkType), GetRestrictiveInstantiation(extendsType)))
                return NeverType;
            if ((checkType.Flags & TypeFlags.Any) != 0 || IsIntersectionEmpty(checkType, extendsType))
                return GetSimplifiedType(falseType, writing);
        }
        return t;
    }

    private bool IsIntersectionEmpty(Type type1, Type type2) =>
        (GetUnionType([IntersectTypes(type1, type2)!, NeverType]).Flags & TypeFlags.Never) != 0;

    private Type? GetSimplifiedTypeOrConstraint(Type t)
    {
        var simplified = GetSimplifiedType(t, false);
        return simplified != t ? simplified : GetConstraintOfType(t);
    }

    internal Type GetModifiersTypeFromMappedType(Type t)
    {
        var m = t.AsMappedType();
        if (m.ModifiersType is null)
        {
            if (IsMappedTypeWithKeyofConstraintDeclaration(t))
            {
                m.ModifiersType = InstantiateType(GetTypeFromTypeNode(GetConstraintDeclarationForMappedType(t)!.Type()!), m.MapperField);
            }
            else
            {
                var declaredType = GetTypeFromMappedTypeNode(m.Declaration);
                var constraint = GetConstraintTypeFromMappedType(declaredType);
                var extendedConstraint = (constraint.Flags & TypeFlags.TypeParameter) != 0 ? GetConstraintOfTypeParameter(GetNonDistributedTypeParameter(constraint)) : constraint;
                m.ModifiersType = extendedConstraint is not null && (extendedConstraint.Flags & TypeFlags.Index) != 0
                    ? InstantiateType(extendedConstraint.AsIndexType().TargetType, m.MapperField)
                    : UnknownType;
            }
        }
        return m.ModifiersType!;
    }

    internal Type ExtractTypesOfKind(Type t, TypeFlags kind) => FilterType(t, u => (u.Flags & kind) != 0);

    internal Type GetRegularTypeOfObjectLiteral(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (!(IsObjectLiteralType(t) && (t.ObjectFlags & ObjectFlags.FreshLiteral) != 0))
            return t;
        var key = (CachedTypeKind.RegularObjectLiteral, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var resolved = ResolveStructuredTypeMembers(t);
        var members = TransformTypeOfMembers(t, GetRegularTypeOfObjectLiteral);
        var regular = NewAnonymousType(t.Symbol, members, [.. resolved.CallSignatures()], [.. resolved.ConstructSignatures()], [.. resolved.GetIndexInfos()]);
        regular.Flags = resolved.Flags;
        regular.ObjectFlags |= resolved.ObjectFlags & ~ObjectFlags.FreshLiteral;
        cachedTypes[key] = regular;
        return regular;
    }

    private SymbolTable TransformTypeOfMembers(Type t, Func<Type, Type> f)
    {
        var members = new SymbolTable();
        foreach (var property in GetPropertiesOfObjectType(t))
        {
            var original = GetTypeOfSymbol(property);
            var updated = f(original);
            members.Set(property.Name, updated != original ? CreateSymbolWithType(property, updated) : property);
        }
        return members;
    }

    internal static MappedTypeModifiers GetMappedTypeModifiers(Type t)
    {
        var declaration = t.AsMappedType().Declaration;
        MappedTypeModifiers modifiers = 0;
        if (declaration.ReadonlyTokenSlot is { } readonlyToken)
            modifiers |= readonlyToken.Kind == Kind.MinusToken ? MappedTypeModifiers.ExcludeReadonly : MappedTypeModifiers.IncludeReadonly;
        if (declaration.QuestionTokenSlot is { } questionToken)
            modifiers |= questionToken.Kind == Kind.MinusToken ? MappedTypeModifiers.ExcludeOptional : MappedTypeModifiers.IncludeOptional;
        return modifiers;
    }

    private static int GetMappedTypeOptionality(Type t)
    {
        var modifiers = GetMappedTypeModifiers(t);
        if ((modifiers & MappedTypeModifiers.ExcludeOptional) != 0)
            return -1;
        if ((modifiers & MappedTypeModifiers.IncludeOptional) != 0)
            return 1;
        return 0;
    }

    private int GetCombinedMappedTypeOptionality(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
        {
            var optionality = GetMappedTypeOptionality(t);
            return optionality != 0 ? optionality : GetCombinedMappedTypeOptionality(GetModifiersTypeFromMappedType(t));
        }
        if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            var optionality = GetCombinedMappedTypeOptionality(t.Types()[0]);
            foreach (var u in t.Types().Skip(1))
            {
                if (GetCombinedMappedTypeOptionality(u) != optionality)
                    return 0;
            }
            return optionality;
        }
        return 0;
    }

    internal Type RemoveOptionalTypeMarker(Type t) => strictNullChecks ? RemoveType(t, optionalType) : t;

    internal Type RemoveMissingType(Type t, bool isOptional) => exactOptionalPropertyTypes && isOptional ? RemoveType(t, missingType) : t;

    internal Type RemoveMissingOrUndefinedType(Type t) => exactOptionalPropertyTypes ? RemoveType(t, missingType) : GetTypeWithFacts(t, TypeFacts.NEUndefined);

    private static Node? GetConstraintDeclaration(Type t)
    {
        foreach (var d in t.Symbol?.Declarations ?? [])
        {
            if (d.Kind == Kind.TypeParameter && d.ConstraintSlot is { } constraint)
                return constraint;
        }
        return null;
    }

    // ---- template literal and string mapping types ------------------------------------------------

    private int templateExpansionLimits;

    internal Type GetTemplateLiteralType(List<string> texts, List<Type> types)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var unionIndex = types.FindIndex(static t => (t.Flags & (TypeFlags.Never | TypeFlags.Union)) != 0);
        if (unionIndex >= 0)
        {
            if (!CheckCrossProductUnion(types))
                return ErrorType;
            return MapType(types[unionIndex], t => GetTemplateLiteralType(texts, new List<Type>(types) { [unionIndex] = t }))!;
        }
        if (types.Contains(wildcardType))
            return wildcardType;
        var newTypes = new List<Type>();
        var newTexts = new List<string>();
        // checker.go getTemplateLiteralType. Recursive substitutions can double the
        // text or placeholders long before reaching the conditional tail limit.
        const int maxTextLength = 50_000_000;
        const int maxSpans = 100_000;
        var sb = new StringBuilder();
        var textLength = 0;
        var tooLarge = false;
        bool Append(string text)
        {
            var length = Encoding.UTF8.GetByteCount(text);
            if (length > maxTextLength - textLength)
            {
                tooLarge = true;
                return false;
            }
            textLength += length;
            sb.Append(text);
            return true;
        }
        bool AddSpans()
        {
            for (var i = 0; i < types.Count; i++)
            {
                Caldril.Core.CompilationBudget.Checkpoint();
                var t = types[i];
                if ((t.Flags & (TypeFlags.Literal | TypeFlags.Null | TypeFlags.Undefined)) != 0)
                {
                    if (!Append(GetTemplateStringForType(t)))
                        return false;
                }
                else if ((t.Flags & TypeFlags.TemplateLiteral) != 0)
                {
                    var nested = t.AsTemplateLiteralType();
                    if (nested.TextLength > maxTextLength - textLength || nested.TypeList.Count > maxSpans - newTypes.Count)
                    {
                        tooLarge = true;
                        return false;
                    }
                    // Nested templates are already flat. Reuse the segments
                    // between their placeholders and concatenate the ends.
                    sb.Append(nested.Texts[0]);
                    newTexts.Add(sb.ToString());
                    newTypes.AddRange(nested.TypeList);
                    for (var j = 1; j < nested.TypeList.Count; j++)
                        newTexts.Add(nested.Texts[j]);
                    sb.Clear().Append(nested.Texts[^1]);
                    textLength += nested.TextLength;
                }
                else if (IsGenericIndexType(t) || IsPatternLiteralPlaceholderType(t))
                {
                    if (newTypes.Count == maxSpans)
                    {
                        tooLarge = true;
                        return false;
                    }
                    newTypes.Add(t);
                    newTexts.Add(sb.ToString());
                    sb.Clear();
                }
                else
                {
                    return false;
                }
                if (!Append(texts[i + 1]))
                    return false;
            }
            return true;
        }
        if (!Append(texts[0]) || !AddSpans())
        {
            if (tooLarge)
            {
                templateExpansionLimits++;
                Error(currentNode, Diagnostic.Type_instantiation_is_excessively_deep_and_possibly_infinite);
                return ErrorType;
            }
            return StringType;
        }
        if (newTypes.Count == 0)
            return GetStringLiteralType(sb.ToString());
        newTexts.Add(sb.ToString());
        if (newTexts.All(static t => t == ""))
        {
            if (newTypes.All(static t => (t.Flags & TypeFlags.String) != 0))
                return StringType;
            if (newTypes.Count == 1 && IsPatternLiteralType(newTypes[0]))
                return newTypes[0];
        }
        var key = new TemplateLiteralKey(newTexts, newTypes);
        if (!templateLiteralTypes.TryGetValue(key, out var result))
        {
            result = NewTemplateLiteralType(newTexts, newTypes, textLength);
            templateLiteralTypes[key] = result;
        }
        return result;
    }

    private readonly record struct TemplateLiteralKey(List<string> Texts, List<Type> Types);

    private sealed class TemplateLiteralKeyComparer : IEqualityComparer<TemplateLiteralKey>
    {
        public static TemplateLiteralKeyComparer Instance { get; } = new();

        public bool Equals(TemplateLiteralKey x, TemplateLiteralKey y) =>
            x.Types.SequenceEqual(y.Types) && x.Texts.SequenceEqual(y.Texts, StringComparer.Ordinal);

        public int GetHashCode(TemplateLiteralKey key)
        {
            var hash = new HashCode();
            foreach (var text in key.Texts)
                hash.Add(text, StringComparer.Ordinal);
            foreach (var type in key.Types)
                hash.Add(type.Id);
            return hash.ToHashCode();
        }
    }

    private string GetTemplateStringForType(Type t)
    {
        if ((t.Flags & (TypeFlags.StringLiteral | TypeFlags.NumberLiteral | TypeFlags.BooleanLiteral | TypeFlags.BigIntLiteral)) != 0)
            return AnyToString(t.AsLiteralType().Value);
        if ((t.Flags & TypeFlags.Nullable) != 0)
        {
            NeedNull(t);
            return t.AsIntrinsicType().IntrinsicName;
        }
        return "";
    }

    internal Type GetStringMappingType(Symbol symbol, Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & (TypeFlags.Union | TypeFlags.Never)) != 0)
            return MapType(t, u => GetStringMappingType(symbol, u))!;
        if ((t.Flags & TypeFlags.StringLiteral) != 0)
            return GetStringLiteralType(ApplyStringMapping(symbol, GetStringLiteralValue(t)));
        if ((t.Flags & TypeFlags.TemplateLiteral) != 0)
        {
            var (texts, types) = ApplyTemplateStringMapping(symbol, t.AsTemplateLiteralType().Texts, t.AsTemplateLiteralType().TypeList);
            return GetTemplateLiteralType(texts, types);
        }
        if ((t.Flags & TypeFlags.StringMapping) != 0 && symbol == t.Symbol)
            return t;
        if ((t.Flags & (TypeFlags.Any | TypeFlags.String | TypeFlags.StringMapping)) != 0 || IsGenericIndexType(t))
            return GetStringMappingTypeForGenericType(symbol, t);
        if (IsPatternLiteralPlaceholderType(t))
            return GetStringMappingTypeForGenericType(symbol, GetTemplateLiteralType(["", ""], [t]));
        return t;
    }

    private string ApplyStringMapping(Symbol symbol, string str)
    {
        if (!IntrinsicTypeKinds.TryGetValue(symbol.Name, out var kind))
            return str;
        var upper = kind is IntrinsicTypeKind.Uppercase or IntrinsicTypeKind.Capitalize;
        var initialOnly = kind is IntrinsicTypeKind.Capitalize or IntrinsicTypeKind.Uncapitalize;
        var mapped = UnicodeCase.Map(str, upper, initialOnly, typeScript: true);
        RecordCaseMapping(str, mapped, upper, initialOnly);
        return mapped;
    }

    private (List<string> Texts, List<Type> Types) ApplyTemplateStringMapping(Symbol symbol, List<string> texts, List<Type> types)
    {
        IntrinsicTypeKinds.TryGetValue(symbol.Name, out var kind);
        switch (kind)
        {
            case IntrinsicTypeKind.Uppercase:
            case IntrinsicTypeKind.Lowercase:
                return ([.. texts.Select(t => ApplyStringMapping(symbol, t))], [.. types.Select(t => GetStringMappingType(symbol, t))]);
            case IntrinsicTypeKind.Capitalize:
            case IntrinsicTypeKind.Uncapitalize:
                if (texts[0] != "")
                {
                    var newTexts = new List<string>(texts) { [0] = ApplyStringMapping(symbol, texts[0]) };
                    return (newTexts, types);
                }
                var newTypes = new List<Type>(types) { [0] = GetStringMappingType(symbol, types[0]) };
                return (texts, newTypes);
        }
        return (texts, types);
    }

    private Type GetStringMappingTypeForGenericType(Symbol symbol, Type t)
    {
        var key = (symbol, t);
        if (!stringMappingTypes.TryGetValue(key, out var result))
        {
            result = NewStringMappingType(symbol, t);
            stringMappingTypes[key] = result;
        }
        return result;
    }

    private Type SubstituteIndexedMappedType(Type objectType, Type index)
    {
        var mapper = new SimpleTypeMapper(GetTypeParameterFromMappedType(objectType), index);
        var templateMapper = CombineTypeMappers(objectType.AsMappedType().MapperField, mapper);
        var instantiatedTemplateType = InstantiateType(GetTemplateTypeFromMappedType(objectType.AsMappedType().TargetType ?? objectType), templateMapper)!;
        var isOptional = GetMappedTypeOptionality(objectType) > 0;
        if (!isOptional)
            isOptional = IsGenericType(objectType) ? GetCombinedMappedTypeOptionality(GetModifiersTypeFromMappedType(objectType)) > 0 : CouldAccessOptionalProperty(objectType, index);
        return AddOptionalityEx(instantiatedTemplateType, true, isOptional);
    }

    private bool CouldAccessOptionalProperty(Type objectType, Type indexType)
    {
        var indexConstraint = GetBaseConstraintOfType(indexType);
        return indexConstraint is not null && GetPropertiesOfType(objectType).Any(p =>
            (p.Flags & SymbolFlags.Optional) != 0 && IsTypeAssignableTo(GetLiteralTypeFromProperty(p, TypeFlags.StringOrNumberLiteralOrUnique, false), indexConstraint));
    }

    internal Type GetActualTypeVariable(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Substitution) != 0)
            return GetActualTypeVariable(t.AsSubstitutionType().BaseType);
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
        {
            var objectType = GetActualTypeVariable(t.AsIndexedAccessType().ObjectType);
            var indexType = GetActualTypeVariable(t.AsIndexedAccessType().IndexType);
            if (objectType != t.AsIndexedAccessType().ObjectType || indexType != t.AsIndexedAccessType().IndexType)
                return GetIndexedAccessType(objectType, indexType);
        }
        return GetNonDistributedTypeParameter(t);
    }

    // ---- utilities.go -------------------------------------------------------------------------------

    internal static bool IsOptionalDeclaration(Node declaration) => HasQuestionToken(declaration);

    internal static bool IsEmptyArrayLiteral(Node expression) => expression.Kind == Kind.ArrayLiteralExpression && (expression.ElementsList?.Count ?? 0) == 0;

    internal static bool IsObjectLiteralType(Type t) => (t.ObjectFlags & ObjectFlags.ObjectLiteral) != 0;

    internal static bool IsDeclarationReadonly(Node declaration) =>
        (GetCombinedModifierFlags(declaration) & ModifierFlags.Readonly) != 0 && !(declaration.Parent is { } parent && IsParameterPropertyDeclaration(declaration, parent));

    internal static bool IsTypeUsableAsPropertyName(Type t) => (t.Flags & TypeFlags.StringOrNumberLiteralOrUnique) != 0;

    // Gets the symbolic name for a member from its type.
    internal static string GetPropertyNameFromType(Type t)
    {
        if ((t.Flags & TypeFlags.StringLiteral) != 0)
            return GetStringLiteralValue(t);
        if ((t.Flags & TypeFlags.NumberLiteral) != 0)
            return JsNumber.ToString(GetNumberLiteralValue(t));
        if ((t.Flags & TypeFlags.UniqueESSymbol) != 0)
            return t.AsUniqueESSymbolType().Name;
        throw new InvalidOperationException("Unhandled case in getPropertyNameFromType");
    }

    internal bool IsReadonlySymbol(Symbol symbol) =>
        // The following symbols are considered read-only:
        // Properties with a 'readonly' modifier
        // Variables declared with 'const'
        // Get accessors without matching set accessors
        // Enum members
        // Methods that a library's declarations tag as readonly (CMP-OWNERSHIP-002(2))
        // Unions and intersections of the above (unions and intersections eagerly set isReadonly on creation)
        (GetCheckFlags(symbol) & CheckFlags.Readonly) != 0 ||
        (symbol.Flags & SymbolFlags.Property) != 0 && (GetDeclarationModifierFlagsFromSymbol(symbol) & ModifierFlags.Readonly) != 0 ||
        (symbol.Flags & SymbolFlags.Variable) != 0 && (GetDeclarationNodeFlagsFromSymbol(symbol) & NodeFlags.Constant) != 0 ||
        (symbol.Flags & SymbolFlags.Accessor) != 0 && (symbol.Flags & SymbolFlags.SetAccessor) == 0 ||
        (symbol.Flags & SymbolFlags.EnumMember) != 0 ||
        (symbol.Flags & SymbolFlags.Method) != 0 && symbol.ValueDeclaration is { Kind: Kind.MethodSignature } method && IsReadonlyMethod(method);

    private bool IsReadonlyMethod(Node signature)
    {
        if (!readonlyMethods.TryGetValue(signature, out var tagged))
            readonlyMethods[signature] = tagged = Projects.CompilerTags.Has(signature, Projects.CompilerTags.ReadonlyMethod);
        return tagged;
    }

    private readonly Dictionary<Node, bool> readonlyMethods = new(ReferenceEqualityComparer.Instance);

    internal bool IsNullOrUndefined(Node node)
    {
        var expr = SkipParentheses(node);
        return expr.Kind switch
        {
            Kind.NullKeyword => true,
            Kind.Identifier => GetResolvedSymbol(expr) == undefinedSymbol,
            _ => false,
        };
    }

    internal static bool HasRestParameter(Node signature)
    {
        var parameters = signature.Parameters();
        return parameters.Count > 0 && IsRestParameter(parameters[^1]);
    }

    internal static bool IsRestParameter(Node param) => param.DotDotDotTokenSlot is not null;
}
