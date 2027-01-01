// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getSignaturesOfSymbol, getSignatureFromDeclaration, getTypeParametersFromDeclaration,
// getAnnotatedAccessorThisParameter, getAccessorThisParameter, getReturnTypeOfSignature,
// getNonCircularReturnTypeOfSignature, getReturnTypeFromAnnotation, getReturnTypeFromBody,
// checkAndAggregateReturnExpressionTypes, functionHasImplicitReturn, mayReturnNever,
// getWidenedLiteralLikeTypeForContextualReturnTypeIfNeeded, addOptionalTypeMarker, instantiateSignature, instantiateSignatureEx, instantiateIndexInfo,
// getSignatureInstantiation, cloneSignature,
// getSignatureInstantiationWithoutFillingInTypeArguments, createSignatureInstantiation,
// createSignatureTypeMapper, getTypeParametersForMapper, getSingleCallSignature,
// getSingleCallOrConstructSignature, getSingleSignature, getOrCreateTypeFromSignature,
// getErasedSignature, getBaseSignature,
// isThisless, isThislessVariableLikeDeclaration, isThislessType,
// isThislessFunctionLikeDeclaration, isThislessTypeParameter, getDefaultConstructSignatures.
// From tsc/internal/checker/relater.go: getParameterCount, getMinArgumentCount,
// getMinArgumentCountEx, hasEffectiveRestParameter, getTypeAtPosition, tryGetTypeAtPosition,
// getRestTypeAtPosition, getNameableDeclarationAtPosition, isValidDeclarationForTupleLabel,
// getNonArrayRestType, getEffectiveRestType, sliceTupleType, getRestArrayTypeOfTupleType,
// getThisTypeOfSignature, getParameterNameAtPosition, getTupleElementLabel,
// getTupleElementLabelFromBindingElement, getTypePredicateOfSignature,
// getUnionOrIntersectionTypePredicate, typePredicateKindsMatch,
// createTypePredicateFromTypePredicateNode, instantiateTypePredicate,
// isResolvingReturnTypeOfSignature.
// Also ported: upstream 7fd47c1447 "Keep target type parameters when relating generic signatures"
// (#65777) — getCanonicalSignature and createCanonicalSignature removed.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. functionHasImplicitReturn reads the end flow node through
// IsReachableFlowNode (Checker.Flow.cs). Inferred type predicates (getTypePredicateFromBody) are
// in Checker.Narrowing.cs. The yield operand types and the generator and promise types are in
// Checker.Generators.cs and Checker.Async.cs.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    internal List<Signature> GetSignaturesOfSymbol(Symbol? symbol)
    {
        var result = new List<Signature>();
        if (symbol is null)
            return result;
        var declarations = symbol.Declarations ?? [];
        for (var i = 0; i < declarations.Count; i++)
        {
            var decl = declarations[i];
            if (!IsFunctionLike(decl))
                continue;
            if (i > 0 && decl.Body() is not null)
            {
                var previous = declarations[i - 1];
                if (decl.Parent == previous.Parent && decl.Kind == previous.Kind && decl.Pos == previous.End)
                    continue;
            }
            result.Add(GetSignatureFromDeclaration(decl));
        }
        return result;
    }

    internal Signature GetSignatureFromDeclaration(Node declaration)
    {
        var links = SignatureLinksOf(declaration);
        if (links.ResolvedSignature is not null)
            return links.ResolvedSignature;
        var parameters = new List<Symbol>();
        var flags = SignatureFlags.None;
        Symbol? thisParameter = null;
        var minArgumentCount = 0;
        var hasThisParameter = false;
        var iife = GetImmediatelyInvokedFunctionExpression(declaration);
        var declaredParameters = declaration.Parameters();
        for (var i = 0; i < declaredParameters.Count; i++)
        {
            var param = declaredParameters[i];
            var paramSymbol = param.Symbol();
            var typeNode = param.Type();
            if (paramSymbol is not null && (paramSymbol.Flags & SymbolFlags.Property) != 0 && !IsBindingPattern(param.Name()))
                paramSymbol = ResolveName(param, paramSymbol.Name, SymbolFlags.Value, null, false, false);
            if (paramSymbol is null)
                continue;
            if (i == 0 && paramSymbol.Name == InternalSymbolName.This)
            {
                hasThisParameter = true;
                thisParameter = param.Symbol();
            }
            else
            {
                parameters.Add(paramSymbol);
            }
            if (typeNode is not null && typeNode.Kind == Kind.LiteralType)
                flags |= SignatureFlags.HasLiteralTypes;
            var isOptionalParameter = IsOptionalDeclaration(param) ||
                param.Initializer() is not null ||
                IsRestParameter(param) ||
                iife is not null && parameters.Count > iife.ArgumentsList!.Count && typeNode is null;
            if (!isOptionalParameter)
                minArgumentCount = parameters.Count;
        }
        if (declaration.Kind is Kind.GetAccessor or Kind.SetAccessor && HasBindableName(declaration) && (!hasThisParameter || thisParameter is null))
        {
            var otherKind = declaration.Kind == Kind.GetAccessor ? Kind.SetAccessor : Kind.GetAccessor;
            var other = GetDeclarationOfKind(GetSymbolOfDeclaration(declaration)!, otherKind);
            if (other is not null)
                thisParameter = GetAnnotatedAccessorThisParameter(other);
        }
        var classType = declaration.Kind == Kind.Constructor ? GetDeclaredTypeOfClassOrInterface(GetMergedSymbol(declaration.Parent!.Symbol())!) : null;
        var typeParameters = classType is not null ? [.. classType.AsInterfaceType()!.LocalTypeParameters()] : GetTypeParametersFromDeclaration(declaration);
        if (HasRestParameter(declaration))
            flags |= SignatureFlags.HasRestParameter;
        if (declaration.Kind is Kind.ConstructorType or Kind.Constructor or Kind.ConstructSignature)
            flags |= SignatureFlags.Construct;
        if (declaration.Kind == Kind.ConstructorType && HasSyntacticModifier(declaration, ModifierFlags.Abstract) ||
            declaration.Kind == Kind.Constructor && HasSyntacticModifier(declaration.Parent!, ModifierFlags.Abstract))
            flags |= SignatureFlags.Abstract;
        links.ResolvedSignature = NewSignature(flags, declaration, typeParameters is { Count: > 0 } ? typeParameters : null, thisParameter, parameters, null, null, minArgumentCount);
        return links.ResolvedSignature;
    }

    private List<Type> GetTypeParametersFromDeclaration(Node declaration)
    {
        var result = new List<Type>();
        foreach (var node in declaration.TypeParameters())
        {
            var t = GetDeclaredTypeOfTypeParameter(node.Symbol()!);
            if (!result.Contains(t))
                result.Add(t);
        }
        return result;
    }

    private static Symbol? GetAnnotatedAccessorThisParameter(Node accessor) => GetAccessorThisParameter(accessor)?.Symbol();

    private static Node? GetAccessorThisParameter(Node accessor)
    {
        if (accessor.Parameters().Count == (accessor.Kind == Kind.GetAccessor ? 1 : 2))
            return GetThisParameter(accessor);
        return null;
    }

    // Keep the cause of inference failure for the profile section 3 diagnostic.
    internal HashSet<Node> CircularReturnInferences { get; } = [];

    public Type GetReturnTypeOfSignature(Signature sig)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (sig.ResolvedReturnType is not null)
            return sig.ResolvedReturnType;
        if (!PushTypeResolution(sig, TypeSystemPropertyName.ResolvedReturnType))
            return ErrorType;
        Type t;
        if (sig.Target is not null)
        {
            t = InstantiateType(GetReturnTypeOfSignature(sig.Target), sig.Mapper)!;
        }
        else if (sig.Composite is not null)
        {
            t = InstantiateType(GetUnionOrIntersectionType([.. sig.Composite.Signatures.Select(GetReturnTypeOfSignature)], sig.Composite.IsUnion, UnionReduction.Subtype), sig.Mapper)!;
        }
        else
        {
            t = (sig.Declaration is null ? null : GetReturnTypeFromAnnotation(sig.Declaration)) ??
                (sig.Declaration?.Body() is not null ? GetReturnTypeFromBody(sig.Declaration, CheckMode.Normal) : AnyType);
        }
        if ((sig.Flags & SignatureFlags.IsInnerCallChain) != 0)
            t = AddOptionalTypeMarker(t);
        else if ((sig.Flags & SignatureFlags.IsOuterCallChain) != 0)
            t = GetOptionalType(t, false);
        if (!PopTypeResolution())
        {
            if (sig.Declaration?.Type() is { } typeNode)
            {
                RecordCircularTypeFailure(typeNode, "return type annotation");
                Error(typeNode, Diagnostic.Return_type_annotation_circularly_references_itself);
            }
            else if (sig.Declaration is { } declaration)
            {
                CircularReturnInferences.Add(declaration);
                ReportImplicitAnyReturnCycle(declaration);
            }
            t = AnyType;
        }
        sig.ResolvedReturnType ??= t;
        return sig.ResolvedReturnType;
    }

    // checker.go, getReturnTypeOfSignature and getTypeOfAccessors. The
    // profile can add its section 3 remedy after the checker has
    // diagnosed a cycle, including in named functions. An arrow or
    // anonymous function may have an assigned name (TS7023) or no
    // name at all (TS7024). Getters can cycle through either their
    // symbol or their signature. Diagnose both paths at the property name.
    private void ReportImplicitAnyReturnCycle(Node declaration, Symbol? accessor = null)
    {
        if (!noImplicitAny)
            return;
        var named = Diagnostic.X_0_implicitly_has_return_type_any_because_it_does_not_have_a_return_type_annotation_and_is_referenced_directly_or_indirectly_in_one_of_its_return_expressions;
        if (accessor is not null)
            Error(declaration.Name() ?? declaration, named, SymbolToString(accessor));
        else if (GetNameOfDeclaration(declaration) is { } name)
            Error(name, named, DeclarationNameToString(name));
        else
            Error(declaration, Diagnostic.Function_implicitly_has_return_type_any_because_it_does_not_have_a_return_type_annotation_and_is_referenced_directly_or_indirectly_in_one_of_its_return_expressions);
    }

    private Type GetNonCircularReturnTypeOfSignature(Signature sig) =>
        IsResolvingReturnTypeOfSignature(sig) ? AnyType : GetReturnTypeOfSignature(sig);

    private Type? GetReturnTypeFromAnnotation(Node declaration)
    {
        if (declaration.Kind == Kind.Constructor)
            return GetDeclaredTypeOfClassOrInterface(GetMergedSymbol(declaration.Parent!.Symbol())!);
        var returnType = declaration.Type();
        if (returnType is not null)
            return GetTypeFromTypeNode(returnType);
        if (declaration.Kind == Kind.GetAccessor && HasBindableName(declaration))
            return GetAnnotatedAccessorType(GetDeclarationOfKind(GetSymbolOfDeclaration(declaration)!, Kind.SetAccessor));
        return null;
    }

    // getSignatureOfFullSignatureType and its uses are for JSDoc @type on functions (not in the profile).
    private static Type? GetParameterTypeOfFullSignature(Node node, Node parameter) => null;

    internal Type GetReturnTypeFromBody(Node fn, CheckMode checkMode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var body = fn.Body();
        if (body is null)
            return ErrorType;
        var functionFlags = GetFunctionFlags(fn);
        var isAsync = (functionFlags & FunctionFlags.Async) != 0;
        var isGenerator = (functionFlags & FunctionFlags.Generator) != 0;
        Type? returnType = null;
        Type? yieldType = null;
        Type? nextType = null;
        Type fallbackReturnType = VoidType;
        if (body.Kind != Kind.Block)
        {
            returnType = CheckExpressionCachedEx(body, checkMode & ~CheckMode.SkipGenericFunctions);
            if (IsConstContext(body))
                returnType = GetRegularTypeOfLiteralType(returnType);
            if (isAsync)
                returnType = UnwrapAwaitedType(CheckAwaitedType(returnType, false, fn, Diagnostic.The_return_type_of_an_async_function_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member));
        }
        else if (isGenerator)
        {
            var (returnTypes, isNeverReturning) = CheckAndAggregateReturnExpressionTypes(fn, checkMode);
            if (isNeverReturning)
                fallbackReturnType = NeverType;
            else if (returnTypes.Count != 0)
                returnType = GetUnionTypeEx(returnTypes, UnionReduction.Subtype, null, null);
            var (yieldTypes, nextTypes) = CheckAndAggregateYieldOperandTypes(fn, checkMode);
            if (yieldTypes.Count != 0)
                yieldType = GetUnionTypeEx(yieldTypes, UnionReduction.Subtype, null, null);
            if (nextTypes.Count != 0)
                nextType = GetIntersectionType(nextTypes);
        }
        else
        {
            var (types, isNeverReturning) = CheckAndAggregateReturnExpressionTypes(fn, checkMode);
            if (isNeverReturning)
                return (functionFlags & FunctionFlags.Async) != 0 ? CreatePromiseReturnType(fn, NeverType) : NeverType;
            if (types.Count == 0)
            {
                var contextualReturnType = GetContextualReturnType(fn, ContextFlags.None);
                var voidOrUndefined = contextualReturnType is not null &&
                    SomeType(UnwrapReturnType(contextualReturnType, functionFlags) ?? VoidType, static t => (t.Flags & TypeFlags.Undefined) != 0)
                    ? UndefinedType
                    : VoidType;
                return (functionFlags & FunctionFlags.Async) != 0 ? CreatePromiseReturnType(fn, voidOrUndefined) : voidOrUndefined;
            }
            returnType = GetUnionTypeEx(types, UnionReduction.Subtype, null, null);
        }
        if (returnType is not null || yieldType is not null || nextType is not null)
        {
            if (yieldType is not null)
                ReportErrorsFromWidening(fn, yieldType, WideningKind.GeneratorYield);
            if (returnType is not null)
                ReportErrorsFromWidening(fn, returnType, WideningKind.FunctionReturn);
            if (nextType is not null)
                ReportErrorsFromWidening(fn, nextType, WideningKind.GeneratorNext);
            if (returnType is not null && IsUnitType(returnType) || yieldType is not null && IsUnitType(yieldType) || nextType is not null && IsUnitType(nextType))
            {
                var contextualSignature = GetContextualSignatureForFunctionLikeDeclaration(fn);
                Type? contextualType = null;
                if (contextualSignature is null)
                {
                    // No contextual type
                }
                else if (contextualSignature == GetSignatureFromDeclaration(fn))
                {
                    if (!isGenerator)
                        contextualType = returnType;
                }
                else
                {
                    contextualType = InstantiateContextualType(GetReturnTypeOfSignature(contextualSignature), fn, ContextFlags.None);
                }
                if (isGenerator)
                {
                    yieldType = GetWidenedLiteralLikeTypeForContextualIterationTypeIfNeeded(yieldType, contextualType, IterationTypeKind.Yield, isAsync);
                    returnType = GetWidenedLiteralLikeTypeForContextualIterationTypeIfNeeded(returnType, contextualType, IterationTypeKind.Return, isAsync);
                    nextType = GetWidenedLiteralLikeTypeForContextualIterationTypeIfNeeded(nextType, contextualType, IterationTypeKind.Next, isAsync);
                }
                else
                {
                    returnType = GetWidenedLiteralLikeTypeForContextualReturnTypeIfNeeded(returnType, contextualType, isAsync);
                }
            }
            if (yieldType is not null)
                yieldType = GetWidenedType(yieldType);
            if (returnType is not null)
                returnType = GetWidenedType(returnType);
            if (nextType is not null)
                nextType = GetWidenedType(nextType);
        }
        returnType ??= fallbackReturnType;
        if (isGenerator)
            return CreateGeneratorType(yieldType ?? NeverType, returnType, nextType ?? GetContextualIterationType(IterationTypeKind.Next, fn) ?? UnknownType, isAsync);
        if (isAsync)
            return CreatePromiseType(returnType);
        return returnType;
    }

    private (List<Type> Types, bool IsNeverReturning) CheckAndAggregateReturnExpressionTypes(Node fn, CheckMode checkMode)
    {
        var functionFlags = GetFunctionFlags(fn);
        var aggregatedTypes = new List<Type>();
        var hasReturnWithNoExpression = FunctionHasImplicitReturn(fn);
        var hasReturnOfTypeNever = false;
        ForEachReturnStatement(fn.Body()!, returnStatement =>
        {
            var expr = returnStatement.Expression();
            if (expr is null)
            {
                hasReturnWithNoExpression = true;
                return;
            }
            expr = SkipParentheses(expr);
            if ((functionFlags & FunctionFlags.Async) != 0 && expr.Kind == Kind.AwaitExpression)
                expr = SkipParentheses(expr.Expression()!);
            if (IsCallExpression(expr) && IsIdentifier(expr.Expression()) && CheckExpressionCached(expr.Expression()!).Symbol == GetMergedSymbol(fn.Symbol()) &&
                (!IsFunctionExpressionOrArrowFunction(fn.Symbol()!.ValueDeclaration) || IsConstantReference(expr.Expression()!)))
            {
                hasReturnOfTypeNever = true;
                return;
            }
            var t = CheckExpressionCachedEx(expr, checkMode & ~CheckMode.SkipGenericFunctions);
            if ((functionFlags & FunctionFlags.Async) != 0)
                t = UnwrapAwaitedType(CheckAwaitedType(t, false, fn, Diagnostic.The_return_type_of_an_async_function_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member));
            if ((t.Flags & TypeFlags.Never) != 0)
                hasReturnOfTypeNever = true;
            if (IsConstContext(expr))
                t = GetRegularTypeOfLiteralType(t);
            if (!aggregatedTypes.Contains(t))
                aggregatedTypes.Add(t);
        });
        if (aggregatedTypes.Count == 0 && !hasReturnWithNoExpression && (hasReturnOfTypeNever || MayReturnNever(fn)))
            return ([], true);
        if (strictNullChecks && aggregatedTypes.Count != 0 && hasReturnWithNoExpression && !aggregatedTypes.Contains(UndefinedType))
            aggregatedTypes.Add(UndefinedType);
        return (aggregatedTypes, false);
    }

    private bool FunctionHasImplicitReturn(Node fn)
    {
        var endFlowNode = fn.BodyData()!.EndFlowNode;
        return endFlowNode is not null && IsReachableFlowNode(endFlowNode);
    }

    private static bool MayReturnNever(Node fn) => fn.Kind switch
    {
        Kind.FunctionExpression or Kind.ArrowFunction => true,
        Kind.MethodDeclaration => fn.Parent?.Kind == Kind.ObjectLiteralExpression,
        _ => false,
    };

    private Type? GetWidenedLiteralLikeTypeForContextualReturnTypeIfNeeded(Type? t, Type? contextualSignatureReturnType, bool isAsync)
    {
        if (t is not null && IsUnitType(t))
        {
            Type? contextualType = null;
            if (contextualSignatureReturnType is not null)
                contextualType = isAsync ? GetPromisedTypeOfPromise(contextualSignatureReturnType) : contextualSignatureReturnType;
            t = GetWidenedLiteralLikeTypeForContextualType(t, contextualType);
        }
        return t;
    }

    private Type AddOptionalTypeMarker(Type t) => strictNullChecks ? GetUnionType([t, optionalType]) : t;

    internal Signature InstantiateSignature(Signature sig, TypeMapper m) => InstantiateSignatureEx(sig, m, m == permissiveMapper);

    internal Signature InstantiateSignatureEx(Signature sig, TypeMapper m, bool eraseTypeParameters)
    {
        List<Type>? freshTypeParameters = null;
        if (sig.TypeParameters is { Count: > 0 } typeParameters && !eraseTypeParameters)
        {
            freshTypeParameters = [.. typeParameters.Select(CloneTypeParameter)];
            m = CombineTypeMappers(TypeMapper.NewTypeMapper(typeParameters, freshTypeParameters), m)!;
            foreach (var tp in freshTypeParameters)
                tp.AsTypeParameter().MapperField = m;
        }
        var result = NewSignature(sig.Flags & SignatureFlags.PropagatingFlags, sig.Declaration, freshTypeParameters,
            InstantiateSymbol(sig.ThisParameter, m), InstantiateSymbols(sig.Parameters, m), null, null, sig.MinArgumentCount);
        result.Target = sig;
        result.Mapper = m;
        return result;
    }

    internal IndexInfo InstantiateIndexInfo(IndexInfo info, TypeMapper m)
    {
        var newValueType = InstantiateType(info.ValueType, m)!;
        if (newValueType == info.ValueType)
            return info;
        return NewIndexInfo(info.KeyType, newValueType, info.IsReadonly, info.Declaration, info.Components);
    }

    internal Signature GetSignatureInstantiation(Signature sig, List<Type>? typeArguments, bool isJavaScript, List<Type>? inferredTypeParameters)
    {
        var instantiatedSignature = GetSignatureInstantiationWithoutFillingInTypeArguments(sig,
            FillMissingTypeArguments(typeArguments, sig.TypeParameters, isJavaScript));
        if (inferredTypeParameters is { Count: > 0 })
        {
            var returnSignature = GetSingleCallOrConstructSignature(GetReturnTypeOfSignature(instantiatedSignature));
            if (returnSignature is not null)
            {
                var newReturnSignature = CloneSignature(returnSignature);
                newReturnSignature.TypeParameters = inferredTypeParameters;
                var newReturnType = GetOrCreateTypeFromSignature(newReturnSignature);
                ((ObjectType)newReturnType).MapperField = instantiatedSignature.Mapper;
                var newInstantiatedSignature = CloneSignature(instantiatedSignature);
                newInstantiatedSignature.ResolvedReturnType = newReturnType;
                return newInstantiatedSignature;
            }
        }
        return instantiatedSignature;
    }

    internal Signature CloneSignature(Signature sig)
    {
        var result = NewSignature(sig.Flags & SignatureFlags.PropagatingFlags, sig.Declaration, sig.TypeParameters, sig.ThisParameter, sig.Parameters, null, null, sig.MinArgumentCount);
        result.Target = sig.Target;
        result.Mapper = sig.Mapper;
        result.Composite = sig.Composite;
        return result;
    }

    private Signature GetSignatureInstantiationWithoutFillingInTypeArguments(Signature sig, List<Type> typeArguments)
    {
        var key = (sig, GetTypeListKey(typeArguments));
        if (!cachedSignatures.TryGetValue(key, out var instantiation))
        {
            instantiation = CreateSignatureInstantiation(sig, typeArguments);
            cachedSignatures[key] = instantiation;
        }
        return instantiation;
    }

    private Signature CreateSignatureInstantiation(Signature sig, List<Type> typeArguments) =>
        InstantiateSignatureEx(sig, CreateSignatureTypeMapper(sig, typeArguments), true);

    private TypeMapper CreateSignatureTypeMapper(Signature sig, List<Type> typeArguments) =>
        TypeMapper.NewTypeMapper(GetTypeParametersForMapper(sig), typeArguments);

    private List<Type> GetTypeParametersForMapper(Signature sig) =>
        [.. (sig.TypeParameters ?? []).Select(tp => InstantiateType(tp, tp.Mapper())!)];

    internal Signature? GetSingleCallSignature(Type t) => GetSingleSignature(t, SignatureKind.Call, false);

    internal Signature? GetSingleCallOrConstructSignature(Type t) =>
        GetSingleSignature(t, SignatureKind.Call, false) ?? GetSingleSignature(t, SignatureKind.Construct, false);

    private Signature? GetSingleSignature(Type t, SignatureKind kind, bool allowMembers)
    {
        if ((t.Flags & TypeFlags.Object) != 0)
        {
            var resolved = ResolveStructuredTypeMembers(t);
            if (allowMembers || (resolved.Properties?.Count ?? 0) == 0 && (resolved.IndexInfos?.Count ?? 0) == 0)
            {
                if (resolved.Signatures is [var only] && kind == (resolved.CallSignatureCount == 1 ? SignatureKind.Call : SignatureKind.Construct))
                    return only;
            }
        }
        return null;
    }

    internal Type GetOrCreateTypeFromSignature(Signature sig)
    {
        if (sig.IsolatedSignatureType is null)
        {
            var kind = sig.Declaration?.Kind ?? Kind.Unknown;
            var isConstructor = kind is Kind.Unknown or Kind.Constructor or Kind.ConstructSignature or Kind.ConstructorType;
            var t = NewObjectType(ObjectFlags.Anonymous | ObjectFlags.SingleSignatureType, sig.Declaration?.Symbol());
            if (isConstructor)
                SetStructuredTypeMembers(t, null, null, [sig], null);
            else
                SetStructuredTypeMembers(t, null, [sig], null, null);
            sig.IsolatedSignatureType = t;
        }
        return sig.IsolatedSignatureType;
    }

    internal Signature GetErasedSignature(Signature signature)
    {
        if (signature.TypeParameters is not { Count: > 0 } typeParameters)
            return signature;
        var key = (signature, "-");
        if (!cachedSignatures.TryGetValue(key, out var erased))
        {
            erased = InstantiateSignatureEx(signature, new ArrayToSingleTypeMapper(typeParameters, AnyType), true);
            cachedSignatures[key] = erased;
        }
        return erased;
    }

    internal Signature GetBaseSignature(Signature signature)
    {
        if (signature.TypeParameters is not { Count: > 0 } typeParameters)
            return signature;
        var key = (signature, "#");
        if (cachedSignatures.TryGetValue(key, out var cached))
            return cached;
        var baseConstraintMapper = TypeMapper.NewTypeMapper(typeParameters, [.. typeParameters.Select(tp => GetConstraintOfTypeParameter(tp) ?? UnknownType)]);
        var baseConstraints = typeParameters.Select(tp => InstantiateType(tp, baseConstraintMapper)!).ToList();
        for (var i = 0; i < typeParameters.Count - 1; i++)
            baseConstraints = InstantiateTypes(baseConstraints, baseConstraintMapper)!;
        baseConstraints = InstantiateTypes(baseConstraints, new ArrayToSingleTypeMapper(typeParameters, AnyType))!;
        var result = InstantiateSignatureEx(signature, TypeMapper.NewTypeMapper(typeParameters, baseConstraints), true);
        cachedSignatures[key] = result;
        return result;
    }

    internal static bool IsThisless(Symbol symbol)
    {
        if (symbol.Declarations is { Count: 1 } declarations)
        {
            var declaration = declarations[0];
            switch (declaration.Kind)
            {
                case Kind.Parameter:
                case Kind.PropertyDeclaration:
                case Kind.PropertySignature:
                    return IsThislessVariableLikeDeclaration(declaration);
                case Kind.MethodDeclaration:
                case Kind.MethodSignature:
                case Kind.Constructor:
                case Kind.GetAccessor:
                case Kind.SetAccessor:
                    return IsThislessFunctionLikeDeclaration(declaration);
            }
        }
        return false;
    }

    private static bool IsThislessVariableLikeDeclaration(Node node) =>
        node.Type() is { } typeNode ? IsThislessType(typeNode) : node.Initializer() is null;

    private static bool IsThislessType(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return node.Kind switch
        {
            Kind.AnyKeyword or Kind.UnknownKeyword or Kind.StringKeyword or Kind.NumberKeyword or Kind.BigIntKeyword or Kind.BooleanKeyword or
                Kind.SymbolKeyword or Kind.ObjectKeyword or Kind.VoidKeyword or Kind.UndefinedKeyword or Kind.NeverKeyword or Kind.LiteralType => true,
            Kind.ArrayType => IsThislessType(node.Type()!),
            Kind.TypeReference => node.TypeArguments().All(IsThislessType),
            _ => false,
        };
    }

    private static bool IsThislessFunctionLikeDeclaration(Node node)
    {
        var returnType = node.Type();
        return (node.Kind == Kind.Constructor || returnType is not null && IsThislessType(returnType)) &&
            node.Parameters().All(IsThislessVariableLikeDeclaration) &&
            node.TypeParameters().All(static tp => tp.ConstraintSlot is null || IsThislessType(tp.ConstraintSlot));
    }

    private List<Signature> GetDefaultConstructSignatures(Type classType)
    {
        var baseConstructorType = GetBaseConstructorTypeOfClass(classType);
        var baseSignatures = GetSignaturesOfType(baseConstructorType, SignatureKind.Construct);
        var declaration = GetClassLikeDeclarationOfSymbol(classType.Symbol!);
        var isAbstract = declaration is not null && HasSyntacticModifier(declaration, ModifierFlags.Abstract);
        var localTypeParameters = classType.AsInterfaceType()!.LocalTypeParameters();
        if (baseSignatures.Count == 0)
        {
            var flags = isAbstract ? SignatureFlags.Construct | SignatureFlags.Abstract : SignatureFlags.Construct;
            return [NewSignature(flags, null, localTypeParameters.Count > 0 ? [.. localTypeParameters] : null, null, null, classType, null, 0)];
        }
        var baseTypeNode = GetBaseTypeNodeOfClass(classType);
        var typeArguments = GetTypeArgumentsFromNode(baseTypeNode!);
        var typeArgCount = typeArguments.Count;
        var result = new List<Signature>();
        foreach (var baseSig in baseSignatures)
        {
            var arity = GetTypeArgumentArity(baseSig.TypeParameters);
            if (arity.Accepts(typeArgCount))
            {
                var sig = arity.Maximum != 0
                    ? CreateSignatureInstantiation(baseSig, FillMissingTypeArguments(typeArguments, baseSig.TypeParameters, false))
                    : CloneSignature(baseSig);
                sig.TypeParameters = localTypeParameters.Count > 0 ? [.. localTypeParameters] : null;
                sig.ResolvedReturnType = classType;
                if (isAbstract)
                    sig.Flags |= SignatureFlags.Abstract;
                else
                    sig.Flags &= ~SignatureFlags.Abstract;
                result.Add(sig);
            }
        }
        return result;
    }

    // ---- parameters (relater.go) --------------------------------------------------------------

    internal int GetParameterCount(Signature signature)
    {
        var length = signature.Parameters.Count;
        if (SignatureHasRestParameter(signature))
        {
            var restType = GetTypeOfSymbol(signature.Parameters[length - 1]);
            if (IsTupleType(restType))
                return length + restType.TargetTupleType().FixedLength - ((restType.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0 ? 0 : 1);
        }
        return length;
    }

    internal int GetMinArgumentCount(Signature signature)
    {
        if (signature.ResolvedMinArgumentCount == -1)
        {
            var minArgumentCount = -1;
            if (SignatureHasRestParameter(signature))
            {
                var restType = GetTypeOfSymbol(signature.Parameters[^1]);
                if (IsTupleType(restType))
                {
                    var firstOptionalIndex = restType.TargetTupleType().ElementInfos.FindIndex(static info => (info.Flags & ElementFlags.Required) == 0);
                    var requiredCount = firstOptionalIndex < 0 ? restType.TargetTupleType().FixedLength : firstOptionalIndex;
                    if (requiredCount > 0)
                        minArgumentCount = signature.Parameters.Count - 1 + requiredCount;
                }
            }
            if (minArgumentCount == -1)
                minArgumentCount = signature.MinArgumentCount;
            for (var i = minArgumentCount - 1; i >= 0; i--)
            {
                var t = GetTypeAtPosition(signature, i);
                if (!SomeType(t, static u => (u.Flags & TypeFlags.Void) != 0))
                    break;
                minArgumentCount = i;
            }
            signature.ResolvedMinArgumentCount = minArgumentCount;
        }
        return signature.ResolvedMinArgumentCount;
    }

    internal bool HasEffectiveRestParameter(Signature signature)
    {
        if (SignatureHasRestParameter(signature))
        {
            var restType = GetTypeOfSymbol(signature.Parameters[^1]);
            return !IsTupleType(restType) || (restType.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0;
        }
        return false;
    }

    internal Type GetTypeAtPosition(Signature signature, int pos) => TryGetTypeAtPosition(signature, pos) ?? AnyType;

    internal Type? TryGetTypeAtPosition(Signature signature, int pos)
    {
        var paramCount = signature.Parameters.Count - (SignatureHasRestParameter(signature) ? 1 : 0);
        if (pos < paramCount)
            return GetTypeOfParameter(signature.Parameters[pos]);
        if (SignatureHasRestParameter(signature))
        {
            var restType = GetTypeOfSymbol(signature.Parameters[paramCount]);
            var index = pos - paramCount;
            if (!IsTupleType(restType) || (restType.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0 || index < restType.TargetTupleType().FixedLength)
                return GetIndexedAccessType(restType, GetNumberLiteralType(index));
        }
        return null;
    }

    internal Type GetRestTypeAtPosition(Signature source, int pos, bool readOnly)
    {
        var parameterCount = GetParameterCount(source);
        var minArgumentCount = GetMinArgumentCount(source);
        var restType = GetEffectiveRestType(source);
        if (restType is not null && pos >= parameterCount - 1)
            return pos == parameterCount - 1 ? restType : CreateArrayType(GetIndexedAccessType(restType, NumberType));
        var length = parameterCount - pos;
        if (length <= 0)
            return CreateTupleTypeEx([], [], readOnly);
        var types = new List<Type>(length);
        var infos = new List<TupleElementInfo>(length);
        for (var i = 0; i < length; i++)
        {
            ElementFlags flags;
            if (restType is null || i < length - 1)
            {
                types.Add(GetTypeAtPosition(source, i + pos));
                flags = i + pos < minArgumentCount ? ElementFlags.Required : ElementFlags.Optional;
            }
            else
            {
                types.Add(restType);
                flags = ElementFlags.Variadic;
            }
            infos.Add(new TupleElementInfo(flags, GetNameableDeclarationAtPosition(source, i + pos)));
        }
        return CreateTupleTypeEx(types, infos, readOnly);
    }

    private Node? GetNameableDeclarationAtPosition(Signature signature, int pos)
    {
        var paramCount = signature.Parameters.Count - (SignatureHasRestParameter(signature) ? 1 : 0);
        if (pos < paramCount)
        {
            var decl = signature.Parameters[pos].ValueDeclaration;
            return decl is not null && IsValidDeclarationForTupleLabel(decl) ? decl : null;
        }
        if (SignatureHasRestParameter(signature))
        {
            var restParameter = signature.Parameters[paramCount];
            var restType = GetTypeOfSymbol(restParameter);
            if (IsTupleType(restType))
            {
                var elementInfos = restType.TargetTupleType().ElementInfos;
                var index = pos - paramCount;
                return index < elementInfos.Count ? elementInfos[index].LabeledDeclaration : null;
            }
            if (restParameter.ValueDeclaration is { } declaration && IsValidDeclarationForTupleLabel(declaration))
                return declaration;
        }
        return null;
    }

    private static bool IsValidDeclarationForTupleLabel(Node d) =>
        d.Kind == Kind.NamedTupleMember || IsParameterDeclaration(d) && d.Name() is { } name && IsIdentifier(name);

    internal Type? GetNonArrayRestType(Signature signature)
    {
        var restType = GetEffectiveRestType(signature);
        return restType is not null && !IsArrayType(restType) && !IsTypeAny(restType) ? restType : null;
    }

    internal Type? GetEffectiveRestType(Signature signature)
    {
        if (SignatureHasRestParameter(signature))
        {
            var restType = GetTypeOfSymbol(signature.Parameters[^1]);
            if (!IsTupleType(restType))
                return IsTypeAny(restType) ? anyArrayType : restType;
            if ((restType.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0)
                return SliceTupleType(restType, restType.TargetTupleType().FixedLength, 0);
        }
        return null;
    }

    internal Type SliceTupleType(Type t, int index, int endSkipCount)
    {
        var target = t.TargetTupleType();
        var endIndex = GetTypeReferenceArity(t) - Math.Max(endSkipCount, 0);
        if (index > target.FixedLength)
            return GetRestArrayTypeOfTupleType(t) ?? CreateTupleType([]);
        if (index >= endIndex)
            return CreateTupleType([]);
        return CreateTupleTypeEx([.. GetTypeArguments(t).Skip(index).Take(endIndex - index)], target.ElementInfos.GetRange(index, endIndex - index), false);
    }

    private Type? GetRestArrayTypeOfTupleType(Type t) => GetRestTypeOfTupleType(t) is { } restType ? CreateArrayType(restType) : null;

    internal Type? GetThisTypeOfSignature(Signature signature) =>
        signature.ThisParameter is not null ? GetTypeOfSymbol(signature.ThisParameter) : null;

    internal string GetParameterNameAtPosition(Signature signature, int pos)
    {
        var paramCount = signature.Parameters.Count - (SignatureHasRestParameter(signature) ? 1 : 0);
        if (pos < paramCount)
            return signature.Parameters[pos].Name;
        var restParameter = signature.Parameters[paramCount];
        var restType = GetTypeOfSymbol(restParameter);
        if (IsTupleType(restType))
        {
            var index = pos - paramCount;
            return GetTupleElementLabel(restType.TargetTupleType().ElementInfos[index], restParameter, index);
        }
        return restParameter.Name;
    }

    internal static string GetTupleElementLabel(TupleElementInfo elementInfo, Symbol? restSymbol, int index)
    {
        if (elementInfo.LabeledDeclaration is not null)
            return elementInfo.LabeledDeclaration.Name()!.Text;
        if (restSymbol?.ValueDeclaration is { } declaration && IsParameterDeclaration(declaration))
            return GetTupleElementLabelFromBindingElement(declaration, index, elementInfo.Flags);
        return (restSymbol?.Name ?? "arg") + "_" + index;
    }

    private static string GetTupleElementLabelFromBindingElement(Node node, int index, ElementFlags elementFlags)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Name() is { } name)
        {
            switch (name.Kind)
            {
                case Kind.Identifier:
                {
                    var text = name.Text;
                    if (node.DotDotDotTokenSlot is not null)
                        return (elementFlags & ElementFlags.Variable) != 0 ? text : text + "_" + index;
                    return (elementFlags & ElementFlags.Fixed) != 0 ? text : text + "_n";
                }
                case Kind.ArrayBindingPattern:
                    if (node.DotDotDotTokenSlot is not null)
                    {
                        var elements = name.ElementsList ?? [];
                        var lastElement = elements.Count > 0 ? elements[^1] : null;
                        var lastElementIsBindingElementRest = lastElement is not null && IsBindingElement(lastElement) && lastElement.DotDotDotTokenSlot is not null;
                        var elementCount = elements.Count - (lastElementIsBindingElementRest ? 1 : 0);
                        if (index < elementCount)
                        {
                            var element = elements[index];
                            if (IsBindingElement(element))
                                return GetTupleElementLabelFromBindingElement(element, index, elementFlags);
                        }
                        else if (lastElementIsBindingElementRest)
                        {
                            return GetTupleElementLabelFromBindingElement(lastElement!, index - elementCount, elementFlags);
                        }
                    }
                    break;
            }
        }
        return "arg_" + index;
    }

    internal TypePredicate? GetTypePredicateOfSignature(Signature sig)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (sig.ResolvedTypePredicate is null)
        {
            if (sig.Target is not null)
            {
                var targetTypePredicate = GetTypePredicateOfSignature(sig.Target);
                if (targetTypePredicate is not null)
                    sig.ResolvedTypePredicate = InstantiateTypePredicate(targetTypePredicate, sig.Mapper!);
            }
            else if (sig.Composite is not null)
            {
                sig.ResolvedTypePredicate = GetUnionOrIntersectionTypePredicate(sig.Composite.Signatures, sig.Composite.IsUnion);
            }
            else if (sig.Declaration is not null)
            {
                var typeNode = sig.Declaration.Type();
                if (typeNode is not null)
                {
                    if (typeNode.Kind == Kind.TypePredicate)
                        sig.ResolvedTypePredicate = CreateTypePredicateFromTypePredicateNode(typeNode, sig);
                }
                else if (IsFunctionLikeDeclaration(sig.Declaration) && (sig.ResolvedReturnType is null || (sig.ResolvedReturnType.Flags & TypeFlags.Boolean) != 0) && GetParameterCount(sig) > 0)
                {
                    sig.ResolvedTypePredicate = noTypePredicate; // avoid infinite loop
                    sig.ResolvedTypePredicate = GetTypePredicateFromBody(sig.Declaration);
                }
            }
            sig.ResolvedTypePredicate ??= noTypePredicate;
        }
        return sig.ResolvedTypePredicate == noTypePredicate ? null : sig.ResolvedTypePredicate;
    }

    private TypePredicate? GetUnionOrIntersectionTypePredicate(List<Signature> signatures, bool isUnion)
    {
        TypePredicate? last = null;
        var types = new List<Type>();
        foreach (var sig in signatures)
        {
            var pred = GetTypePredicateOfSignature(sig);
            if (pred is not null)
            {
                if (pred.Kind != TypePredicateKind.This && pred.Kind != TypePredicateKind.Identifier || last is not null && !TypePredicateKindsMatch(last, pred))
                    return null;
                last = pred;
                types.Add(pred.Type!);
            }
            else
            {
                var returnType = isUnion ? GetReturnTypeOfSignature(sig) : null;
                if (returnType != falseType && returnType != regularFalseType)
                    return null;
            }
        }
        if (last is null)
            return null;
        var compositeType = GetUnionOrIntersectionType(types, isUnion, UnionReduction.Literal);
        return new TypePredicate(last.Kind, last.ParameterName, last.ParameterIndex, compositeType);
    }

    private static bool TypePredicateKindsMatch(TypePredicate a, TypePredicate b) => a.Kind == b.Kind && a.ParameterIndex == b.ParameterIndex;

    private TypePredicate CreateTypePredicateFromTypePredicateNode(Node node, Signature signature)
    {
        var t = node.Type() is { } typeNode ? GetTypeFromTypeNode(typeNode) : null;
        var asserts = node.Children.Any(static child => child.Kind == Kind.AssertsKeyword);
        var parameterName = node.Name()!;
        if (parameterName.Kind == Kind.ThisType)
            return new TypePredicate(asserts ? TypePredicateKind.AssertsThis : TypePredicateKind.This, "", 0, t);
        var name = parameterName.Text;
        var index = signature.Parameters.FindIndex(p => p.Name == name);
        return new TypePredicate(asserts ? TypePredicateKind.AssertsIdentifier : TypePredicateKind.Identifier, name, index, t);
    }

    private TypePredicate InstantiateTypePredicate(TypePredicate predicate, TypeMapper mapper)
    {
        var t = InstantiateType(predicate.Type, mapper);
        if (t == predicate.Type)
            return predicate;
        return new TypePredicate(predicate.Kind, predicate.ParameterName, predicate.ParameterIndex, t);
    }

    private bool IsResolvingReturnTypeOfSignature(Signature signature)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (signature.Composite is not null && signature.Composite.Signatures.Any(IsResolvingReturnTypeOfSignature))
            return true;
        return signature.ResolvedReturnType is null && FindResolutionCycleStartIndex(signature, TypeSystemPropertyName.ResolvedReturnType) >= 0;
    }
}
