// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getTypeOfSymbolWithDeferredType, getWriteTypeOfSymbolWithDeferredType, getWriteTypeOfSymbol,
// GetTypeOfSymbolAtLocation (part), getTypeOfSymbol, getNonMissingTypeOfSymbol,
// getTypeOfInstantiatedSymbol, getWriteTypeOfInstantiatedSymbol,
// getTypeOfVariableOrParameterOrProperty, isParameterOfContextSensitiveSignature,
// getTypeOfVariableOrParameterOrPropertyWorker, getWidenedTypeForVariableLikeDeclaration,
// getTypeForVariableLikeDeclaration, checkDeclarationInitializer, padObjectLiteralType,
// getPropertyNameFromBindingElement, padTupleType, widenTypeInferredFromInitializer,
// getWidenedLiteralTypeForInitializer, getTypeOfFuncClassEnumModule,
// getTypeOfFuncClassEnumModuleWorker, getBaseTypeVariableOfClass, getBaseConstructorTypeOfClass,
// isFunctionType, isConstructorType, isMixinConstructorType, signatureHasRestParameter,
// getTypeOfParameter, checkRightHandSideOfForOf, getTypeForBindingElement,
// getTypeForBindingElementParent, getBindingElementTypeFromParentType, getRestType,
// getFlowTypeOfDestructuring, getTypeFromBindingPattern, getTypeFromObjectBindingPattern,
// getTypeFromArrayBindingPattern, getTypeFromBindingElement,
// declarationBelongsToPrivateAmbientMember, widenTypeForVariableLikeDeclaration, getWidenedType,
// getWidenedTypeWithContext, getWidenedTypeOfObjectLiteral, getWidenedProperty, getChildContext,
// getPropertiesOfContext, getSiblingsOfContext, getUndefinedProperty, getTypeOfEnumMember,
// getTypeOfAccessors, getWriteTypeOfAccessors, getTypeOfAlias, addOptionality,
// addOptionalityEx, getOptionalType, getNullableType, GetNonNullableType, IsNullableType,
// getNonNullableTypeIfNeeded, getDeclarationNodeFlagsFromSymbol, getCombinedNodeFlagsCached,
// isVarConstLike, getEffectivePropertyNameForPropertyNameNode, tryGetNameFromType,
// getCombinedModifierFlagsCached, getAnnotatedAccessorType, getAnnotatedAccessorTypeNode,
// getEffectiveSetAccessorTypeAnnotationNode, getTypeOfPropertyInBaseClass.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Deferred: the implicit-any and widening diagnostics
// (reportImplicitAny, reportErrorsFromWidening) and JavaScript-only assignments.
// An object literal member is checked with its enclosing literals' contextual types cached
// (WithEnclosingLiteralContextualTypes).
// The TypeScript part of getWidenedTypeForAssignmentDeclaration and
// getAssignmentDeclarationInitializerType handles properties on functions.
// The flow types in constructors and static blocks and destructuring flow are Checker.Flow.cs's
// and Checker.Narrowing.cs's.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed class WideningContext
{
    public WideningContext? Parent; // Parent context
    public string PropertyName = ""; // Name of property in parent
    public List<Type>? Siblings; // Types of siblings
    public List<Symbol>? ResolvedProperties; // Properties occurring in sibling object literals
    public Dictionary<string, WideningContext>? ChildContexts;
    public Dictionary<Type, Type>? WidenedTypes;

    public WideningContext GetChildContext(string propertyName)
    {
        if (ChildContexts is not null && ChildContexts.TryGetValue(propertyName, out var cached))
            return cached;
        var result = new WideningContext { Parent = this, PropertyName = propertyName };
        (ChildContexts ??= new Dictionary<string, WideningContext>(StringComparer.Ordinal))[propertyName] = result;
        return result;
    }
}

internal sealed partial class Checker
{
    private Type GetTypeOfSymbolWithDeferredType(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.ResolvedType is null)
        {
            var deferred = DeferredSymbolLinksOf(symbol);
            links.ResolvedType = (deferred.Parent!.Flags & TypeFlags.Union) != 0
                ? GetUnionType(deferred.Constituents!)
                : GetIntersectionType(deferred.Constituents!);
        }
        return links.ResolvedType;
    }

    private Type GetWriteTypeOfSymbolWithDeferredType(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.WriteType is null)
        {
            var deferred = DeferredSymbolLinksOf(symbol);
            if (deferred.WriteConstituents is { Count: > 0 })
            {
                links.WriteType = (deferred.Parent!.Flags & TypeFlags.Union) != 0
                    ? GetUnionType(deferred.WriteConstituents)
                    : GetIntersectionType(deferred.WriteConstituents);
            }
            else
            {
                links.WriteType = GetTypeOfSymbolWithDeferredType(symbol);
            }
        }
        return links.WriteType;
    }

    internal Type GetWriteTypeOfSymbol(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var checkFlags = GetCheckFlags(symbol);
        if ((checkFlags & CheckFlags.SyntheticProperty) != 0)
        {
            if ((checkFlags & CheckFlags.DeferredType) != 0)
                return GetWriteTypeOfSymbolWithDeferredType(symbol);
            var links = ValueSymbolLinksOf(symbol);
            return links.WriteType ?? links.ResolvedType!;
        }
        if ((symbol.Flags & SymbolFlags.Property) != 0)
            return RemoveMissingType(GetTypeOfSymbol(symbol), (symbol.Flags & SymbolFlags.Optional) != 0);
        if ((symbol.Flags & SymbolFlags.Accessor) != 0)
        {
            if ((checkFlags & CheckFlags.Instantiated) != 0)
                return GetWriteTypeOfInstantiatedSymbol(symbol);
            return GetWriteTypeOfAccessors(symbol);
        }
        return GetTypeOfSymbol(symbol);
    }

    public Type GetTypeOfSymbol(Symbol symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var checkFlags = GetCheckFlags(symbol);
        if ((checkFlags & CheckFlags.DeferredType) != 0)
            return GetTypeOfSymbolWithDeferredType(symbol);
        if ((checkFlags & CheckFlags.Instantiated) != 0)
            return GetTypeOfInstantiatedSymbol(symbol);
        if ((checkFlags & CheckFlags.Mapped) != 0)
            return GetTypeOfMappedSymbol(symbol);
        if ((checkFlags & CheckFlags.ReverseMapped) != 0)
            return GetTypeOfReverseMappedSymbol(symbol);
        if ((symbol.Flags & SymbolFlags.Accessor) != 0)
            return GetTypeOfAccessors(symbol);
        if ((symbol.Flags & (SymbolFlags.Variable | SymbolFlags.Property)) != 0)
            return GetTypeOfVariableOrParameterOrProperty(symbol);
        if ((symbol.Flags & (SymbolFlags.Function | SymbolFlags.Method | SymbolFlags.Class | SymbolFlags.Enum | SymbolFlags.ValueModule)) != 0)
            return GetTypeOfFuncClassEnumModule(symbol);
        if ((symbol.Flags & SymbolFlags.EnumMember) != 0)
            return GetTypeOfEnumMember(symbol);
        if ((symbol.Flags & SymbolFlags.Alias) != 0)
            return GetTypeOfAlias(symbol);
        return ErrorType;
    }

    internal Type GetNonMissingTypeOfSymbol(Symbol symbol) =>
        RemoveMissingType(GetTypeOfSymbol(symbol), (symbol.Flags & SymbolFlags.Optional) != 0);

    private Type GetTypeOfInstantiatedSymbol(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        return links.ResolvedType ??= InstantiateType(GetTypeOfSymbol(links.Target!), links.Mapper)!;
    }

    private Type GetWriteTypeOfInstantiatedSymbol(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        return links.WriteType ??= InstantiateType(GetWriteTypeOfSymbol(links.Target!), links.Mapper)!;
    }

    private Type GetTypeOfVariableOrParameterOrProperty(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.ResolvedType is null)
        {
            var t = GetTypeOfVariableOrParameterOrPropertyWorker(symbol);
            if (links.ResolvedType is null && !IsParameterOfContextSensitiveSignature(symbol))
                links.ResolvedType = t;
            return t;
        }
        return links.ResolvedType;
    }

    private bool IsParameterOfContextSensitiveSignature(Symbol symbol)
    {
        var decl = symbol.ValueDeclaration;
        if (decl is null)
            return false;
        if (IsBindingElement(decl))
            decl = WalkUpBindingElementsAndPatterns(decl);
        if (IsParameterDeclaration(decl))
            return IsContextSensitiveFunctionOrObjectLiteralMethod(decl.Parent!);
        return false;
    }

    private Type GetTypeOfVariableOrParameterOrPropertyWorker(Symbol symbol)
    {
        if ((symbol.Flags & SymbolFlags.Prototype) != 0)
            return GetTypeOfPrototypeProperty(symbol);
        if (symbol == requireSymbol)
            return AnyType;
        var declaration = symbol.ValueDeclaration;
        if (declaration is null)
            return ErrorType;
        if (declaration is SourceFile && (declaration.Flags & NodeFlags.JsonFile) != 0)
            return declaration.Statements() is [{ ExpressionSlot: { } value }]
                ? GetWidenedType(GetWidenedLiteralType(CheckExpression(value))) : emptyObjectType;
        if (!PushTypeResolution(symbol, TypeSystemPropertyName.Type))
            return ReportCircularityError(symbol);
        Type? result;
        switch (declaration.Kind)
        {
            case Kind.Parameter:
            case Kind.PropertyDeclaration:
            case Kind.PropertySignature:
            case Kind.VariableDeclaration:
            case Kind.BindingElement:
                // only report diagnostics for context-insensitive parameters - context-sensitive ones may have their type fixed to something else
                result = GetWidenedTypeForVariableLikeDeclaration(declaration, !IsParameterOfContextSensitiveSignature(symbol));
                break;
            case Kind.BinaryExpression:
                result = GetWidenedTypeForAssignmentDeclaration(symbol);
                break;
            case Kind.PropertyAssignment:
                result = WithEnclosingLiteralContextualTypes(declaration, () => CheckPropertyAssignment(declaration, CheckMode.Normal));
                break;
            case Kind.ShorthandPropertyAssignment:
                result = WithEnclosingLiteralContextualTypes(declaration, () => CheckShorthandPropertyAssignment(declaration, true, CheckMode.Normal));
                break;
            case Kind.MethodDeclaration:
                result = WithEnclosingLiteralContextualTypes(declaration, () => CheckObjectLiteralMethod(declaration, CheckMode.Normal));
                break;
            // Profile §8.3: a default export that is a field where TypeScript has an alias
            // (Profile/DefaultExportValues.cs) holds a value of the alias's type.
            case Kind.ExportAssignment when DefaultExportSymbol.IsValue(GetSymbolOfDeclaration(declaration)!):
                result = GetTypeOfAlias(GetSymbolOfDeclaration(declaration)!);
                break;
            case Kind.ExportAssignment:
                result = declaration.Type() is { } typeNode
                    ? GetTypeFromTypeNode(typeNode)
                    : WidenTypeForVariableLikeDeclaration(CheckExpressionCached(declaration.Expression()!), declaration, false);
                break;
            case Kind.EnumMember:
                result = GetTypeOfEnumMember(symbol);
                break;
            case Kind.JsxAttribute:
                result = declaration.Initializer() is { } init ? CheckExpressionForMutableLocation(init, CheckMode.Normal) : trueType;
                break;
            default:
                // JavaScript assignment declarations are outside the profile.
                result = ErrorType;
                break;
        }
        if (!PopTypeResolution())
            return ReportCircularityError(symbol);
        return result;
    }

    private Type GetWidenedTypeForAssignmentDeclaration(Symbol symbol)
    {
        var types = new List<Type>();
        foreach (var declaration in symbol.Declarations ?? [])
        {
            if (!IsBinaryExpression(declaration))
                continue;
            var type = CheckExpressionForMutableLocation(declaration.RightSlot!, CheckMode.Normal);
            if (IsEmptyArrayLiteralType(type) && !HasParentWithTypeAnnotation(declaration.Symbol()!))
            {
                ReportImplicitAny(declaration, anyArrayType, WideningKind.Normal);
                type = anyArrayType;
            }
            if (!types.Contains(type))
                types.Add(type);
        }
        return GetWidenedType(types.Count == 0 ? AnyType : GetUnionType(types));
    }

    private bool HasParentWithTypeAnnotation(Symbol symbol) =>
        symbol.Parent?.ValueDeclaration is { Parent: { } parent } owner && IsFunctionExpressionOrArrowFunction(owner) &&
        GetSymbolOfNode(parent)?.ValueDeclaration?.Type() is not null;

    private Type GetTypeOfPrototypeProperty(Symbol prototype)
    {
        // TypeScript 1.0 spec (April 2014): 8.4
        // Every class automatically contains a static property member named 'prototype',
        // the type of which is an instantiation of the class type with type Any supplied as a type argument for each type parameter.
        // It is an error to explicitly declare a static property member with the name 'prototype'.
        var classType = GetDeclaredTypeOfSymbol(GetParentOfSymbol(prototype)!);
        var typeParameters = classType.AsInterfaceType()!.TypeParameters();
        if (typeParameters.Count != 0)
            return CreateTypeReference(classType, [.. typeParameters.Select(_ => AnyType)]);
        return classType;
    }

    private Type GetWidenedTypeForVariableLikeDeclaration(Node declaration, bool reportErrors) =>
        WidenTypeForVariableLikeDeclaration(GetTypeForVariableLikeDeclaration(declaration, true, CheckMode.Normal), declaration, reportErrors);

    private Type? GetTypeForVariableLikeDeclaration(Node declaration, bool includeOptionality, CheckMode checkMode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (IsVariableDeclaration(declaration))
        {
            var grandParent = declaration.Parent!.Parent!;
            switch (grandParent.Kind)
            {
                case Kind.ForInStatement:
                {
                    var indexType = GetIndexType(GetNonNullableTypeIfNeeded(CheckExpressionEx(grandParent.Expression()!, checkMode)));
                    if ((indexType.Flags & (TypeFlags.TypeParameter | TypeFlags.Index)) != 0)
                        return GetExtractStringType(indexType);
                    return StringType;
                }
                case Kind.ForOfStatement:
                    return CheckRightHandSideOfForOf(grandParent);
            }
        }
        else if (IsBindingElement(declaration))
        {
            return GetTypeForBindingElement(declaration);
        }
        var isProperty = IsPropertyDeclaration(declaration) && !HasAccessorModifier(declaration) || declaration.Kind == Kind.PropertySignature;
        var isOptional = includeOptionality && IsOptionalDeclaration(declaration);
        var declaredType = TryGetTypeFromTypeNode(declaration);
        if (IsCatchClauseVariableDeclarationOrBindingElement(declaration))
        {
            if (declaredType is not null)
                return (declaredType.Flags & TypeFlags.AnyOrUnknown) != 0 ? declaredType : ErrorType;
            return useUnknownInCatchVariables ? UnknownType : AnyType;
        }
        if (declaredType is not null)
            return AddOptionalityEx(declaredType, isProperty, isOptional);
        if (noImplicitAny && IsVariableDeclaration(declaration) && !IsBindingPattern(declaration.Name()) &&
            (GetCombinedModifierFlags(declaration) & ModifierFlags.Export) == 0 && (declaration.Flags & NodeFlags.Ambient) == 0)
        {
            var initializer = declaration.Initializer();
            if ((GetCombinedNodeFlags(declaration) & NodeFlags.Constant) == 0 && (initializer is null || IsNullOrUndefined(initializer)))
                return autoType;
            if (initializer is not null && IsEmptyArrayLiteral(initializer))
                return autoArrayType;
        }
        if (IsParameterDeclaration(declaration))
        {
            if (declaration.Symbol() is null)
                return null;
            var fn = declaration.Parent!;
            if (fn.Kind == Kind.SetAccessor && HasBindableName(fn))
            {
                var getter = GetDeclarationOfKind(GetSymbolOfDeclaration(declaration.Parent!)!, Kind.GetAccessor);
                if (getter is not null)
                {
                    var getterSignature = GetSignatureFromDeclaration(getter);
                    var thisParameter = GetAccessorThisParameter(fn);
                    if (thisParameter is not null && declaration == thisParameter)
                        return GetTypeOfSymbol(getterSignature.ThisParameter!);
                    return GetReturnTypeOfSignature(getterSignature);
                }
            }
            if (GetParameterTypeOfFullSignature(fn, declaration) is { } fullSignatureType)
                return fullSignatureType;
            var t = declaration.Symbol()!.Name == InternalSymbolName.This
                ? GetContextualThisParameterType(fn)
                : GetContextuallyTypedParameterType(declaration);
            if (t is not null)
                return AddOptionalityEx(t, false, isOptional);
        }
        if (declaration.Initializer() is not null)
        {
            var t = WidenTypeInferredFromInitializer(declaration, CheckDeclarationInitializer(declaration, checkMode, null));
            return AddOptionalityEx(t, isProperty, isOptional);
        }
        if (noImplicitAny && IsPropertyDeclaration(declaration))
        {
            // We have a property declaration with no type annotation or initializer, in noImplicitAny mode or a .js file.
            // Use control flow analysis of this.xxx assignments in the constructor or static block to determine the type of the property.
            if (!HasStaticModifier(declaration))
            {
                var constructor = FindConstructorDeclaration(declaration.Parent!);
                Type? t = null;
                if (constructor is not null)
                    t = GetFlowTypeInConstructor(declaration.Symbol()!, constructor);
                else if ((declaration.ModifierFlags() & ModifierFlags.Ambient) != 0)
                    t = GetTypeOfPropertyInBaseClass(declaration.Symbol()!);
                if (t is null)
                    return null;
                return AddOptionalityEx(t, true, isOptional);
            }
            else
            {
                var staticBlocks = declaration.Parent!.Members().Where(IsClassStaticBlockDeclaration).ToList();
                Type? t = null;
                if (staticBlocks.Count != 0)
                    t = GetFlowTypeInStaticBlocks(declaration.Symbol()!, staticBlocks);
                else if ((declaration.ModifierFlags() & ModifierFlags.Ambient) != 0)
                    t = GetTypeOfPropertyInBaseClass(declaration.Symbol()!);
                if (t is null)
                    return null;
                return AddOptionalityEx(t, true, isOptional);
            }
        }
        if (IsBindingPattern(declaration.Name()))
            return GetTypeFromBindingPattern(declaration.Name()!, false, true);
        return null;
    }

    private Type CheckDeclarationInitializer(Node declaration, CheckMode checkMode, Type? contextualType)
    {
        var initializer = declaration.Initializer()!;
        var t = GetQuickTypeOfExpression(initializer);
        if (t is null)
        {
            t = contextualType is not null
                ? CheckExpressionWithContextualType(initializer, contextualType, null, checkMode)
                : CheckExpressionCachedEx(initializer, checkMode);
        }
        if (IsParameterDeclaration(GetRootDeclaration(declaration)))
        {
            var name = declaration.Name()!;
            switch (name.Kind)
            {
                case Kind.ObjectBindingPattern:
                    if (IsObjectLiteralType(t))
                        return PadObjectLiteralType(t, name);
                    break;
                case Kind.ArrayBindingPattern:
                    if (IsTupleType(t))
                        return PadTupleType(t, name);
                    break;
            }
        }
        return t;
    }

    private Type PadObjectLiteralType(Type t, Node pattern)
    {
        var missingElements = new List<Node>();
        foreach (var e in pattern.ElementsList ?? [])
        {
            if (e.Initializer() is not null)
            {
                var name = GetPropertyNameFromBindingElement(e);
                if (name != InternalSymbolName.Missing && GetPropertyOfType(t, name) is null)
                    missingElements.Add(e);
            }
        }
        if (missingElements.Count == 0)
            return t;
        var members = new SymbolTable();
        foreach (var prop in GetPropertiesOfObjectType(t))
            members.Set(prop.Name, prop);
        foreach (var e in missingElements)
        {
            var symbol = NewSymbol(SymbolFlags.Property | SymbolFlags.Optional, GetPropertyNameFromBindingElement(e));
            ValueSymbolLinksOf(symbol).ResolvedType = GetTypeFromBindingElement(e, false, false);
            members.Set(symbol.Name, symbol);
        }
        var result = NewAnonymousType(t.Symbol, members, null, null, [.. GetIndexInfosOfType(t)]);
        result.ObjectFlags = t.ObjectFlags;
        return result;
    }

    private string GetPropertyNameFromBindingElement(Node e)
    {
        var exprType = GetLiteralTypeFromPropertyName(e.PropertyName() ?? e.Name()!);
        return IsTypeUsableAsPropertyName(exprType) ? GetPropertyNameFromType(exprType) : InternalSymbolName.Missing;
    }

    private Type PadTupleType(Type t, Node pattern)
    {
        var patternElements = pattern.ElementsList ?? [];
        if ((t.TargetTupleType().CombinedFlags & ElementFlags.Variable) != 0 || GetTypeReferenceArity(t) >= patternElements.Count)
            return t;
        var elementTypes = new List<Type>(GetElementTypes(t));
        var elementInfos = new List<TupleElementInfo>(t.TargetTupleType().ElementInfos);
        for (var i = GetTypeReferenceArity(t); i < patternElements.Count; i++)
        {
            var e = patternElements[i];
            if (i < patternElements.Count - 1 || !(IsBindingElement(e) && e.DotDotDotTokenSlot is not null))
            {
                var elementType = AnyType;
                if (e.Kind != Kind.OmittedExpression && HasDefaultValue(e))
                    elementType = GetTypeFromBindingElement(e, false, false);
                elementTypes.Add(elementType);
                elementInfos.Add(new TupleElementInfo(ElementFlags.Optional, null));
                if (e.Kind != Kind.OmittedExpression && !HasDefaultValue(e))
                    ReportImplicitAny(e, AnyType, WideningKind.Normal);
            }
        }
        return CreateTupleTypeEx(elementTypes, elementInfos, t.TargetTupleType().Readonly);
    }

    private Type WidenTypeInferredFromInitializer(Node declaration, Type t) => GetWidenedLiteralTypeForInitializer(declaration, t);

    private Type GetWidenedLiteralTypeForInitializer(Node declaration, Type t)
    {
        if ((GetCombinedNodeFlags(declaration) & NodeFlags.Constant) != 0 || IsDeclarationReadonly(declaration))
            return t;
        return GetWidenedLiteralType(t);
    }

    private Type GetTypeOfFuncClassEnumModule(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        return links.ResolvedType ??= GetTypeOfFuncClassEnumModuleWorker(symbol);
    }

    private Type GetTypeOfFuncClassEnumModuleWorker(Symbol symbol)
    {
        if ((symbol.Flags & SymbolFlags.Module) != 0 && IsShorthandAmbientModuleSymbol(symbol))
            return AnyType;
        var t = NewObjectType(ObjectFlags.Anonymous, symbol);
        if ((symbol.Flags & SymbolFlags.Class) != 0)
        {
            var baseTypeVariable = GetBaseTypeVariableOfClass(symbol);
            if (baseTypeVariable is not null)
                return GetIntersectionType([t, baseTypeVariable]);
            return t;
        }
        if (strictNullChecks && (symbol.Flags & SymbolFlags.Optional) != 0)
            return GetOptionalType(t, true);
        return t;
    }

    private Type? GetBaseTypeVariableOfClass(Symbol symbol)
    {
        var baseConstructorType = GetBaseConstructorTypeOfClass(GetDeclaredTypeOfClassOrInterface(symbol));
        if ((baseConstructorType.Flags & TypeFlags.TypeVariable) != 0)
            return baseConstructorType;
        if ((baseConstructorType.Flags & TypeFlags.Intersection) != 0)
            return baseConstructorType.Types().FirstOrDefault(static t => (t.Flags & TypeFlags.TypeVariable) != 0);
        return null;
    }

    // The base constructor of a class can resolve to
    // * undefinedType if the class has no extends clause,
    // * errorType if an error occurred during resolution of the extends expression,
    // * nullType if the extends expression is the null value,
    // * anyType if the extends expression has type any, or
    // * an object type with at least one construct signature.
    internal Type GetBaseConstructorTypeOfClass(Type t)
    {
        var data = t.AsInterfaceType()!;
        if (data.ResolvedBaseConstructorType is not null)
            return data.ResolvedBaseConstructorType;
        var baseTypeNode = GetBaseTypeNodeOfClass(t);
        if (baseTypeNode is null)
            return data.ResolvedBaseConstructorType = UndefinedType;
        if (!PushTypeResolution(t, TypeSystemPropertyName.ResolvedBaseConstructorType))
            return ErrorType;
        var baseConstructorType = CheckExpression(baseTypeNode.Expression()!);
        if ((baseConstructorType.Flags & (TypeFlags.Object | TypeFlags.Intersection)) != 0)
            ResolveStructuredTypeMembers(baseConstructorType);
        if (!PopTypeResolution())
        {
            var symbol = t.Symbol!;
            RecordCircularTypeFailure(symbol.ValueDeclaration, $"base expression of '{symbol.Name}'");
            Error(symbol.ValueDeclaration, Diagnostic.X_0_is_referenced_directly_or_indirectly_in_its_own_base_expression, SymbolToString(symbol));
            return data.ResolvedBaseConstructorType ??= ErrorType;
        }
        if ((baseConstructorType.Flags & TypeFlags.Any) == 0 && baseConstructorType != nullWideningType && !IsConstructorType(baseConstructorType))
        {
            Error(baseTypeNode.Expression(), Diagnostic.Type_0_is_not_a_constructor_function_type, TypeToString(baseConstructorType));
            return data.ResolvedBaseConstructorType ??= ErrorType;
        }
        return data.ResolvedBaseConstructorType ??= baseConstructorType;
    }

    internal bool IsFunctionType(Type t) => (t.Flags & TypeFlags.Object) != 0 && GetSignaturesOfType(t, SignatureKind.Call).Count > 0;

    internal bool IsConstructorType(Type t)
    {
        if (GetSignaturesOfType(t, SignatureKind.Construct).Count > 0)
            return true;
        if ((t.Flags & TypeFlags.TypeVariable) != 0)
        {
            var constraint = GetBaseConstraintOfType(t);
            return constraint is not null && IsMixinConstructorType(constraint);
        }
        return false;
    }

    private bool IsMixinConstructorType(Type t)
    {
        var signatures = GetSignaturesOfType(t, SignatureKind.Construct);
        if (signatures.Count == 1)
        {
            var s = signatures[0];
            if ((s.TypeParameters?.Count ?? 0) == 0 && s.Parameters.Count == 1 && SignatureHasRestParameter(s))
            {
                var paramType = GetTypeOfParameter(s.Parameters[0]);
                return IsTypeAny(paramType) || GetElementTypeOfArrayType(paramType) == AnyType;
            }
        }
        return false;
    }

    internal static bool SignatureHasRestParameter(Signature sig) => (sig.Flags & SignatureFlags.HasRestParameter) != 0;

    internal Type GetTypeOfParameter(Symbol symbol)
    {
        var declaration = symbol.ValueDeclaration;
        return AddOptionalityEx(GetTypeOfSymbol(symbol), false, declaration is not null && (declaration.Initializer() is not null || IsOptionalDeclaration(declaration)));
    }

    // The adapter keeps the `await` of `for await` (upstream's AwaitModifier) as the statement's
    // first child, an AwaitKeyword node.
    private Type CheckRightHandSideOfForOf(Node statement)
    {
        var use = statement.Children is [{ Kind: Kind.AwaitKeyword }, ..] ? IterationUse.ForAwaitOf : IterationUse.ForOf;
        return CheckIteratedTypeOrElementType(use, CheckNonNullExpression(statement.Expression()!), UndefinedType, statement.Expression());
    }

    private Type? GetTypeForBindingElement(Node declaration)
    {
        var checkMode = declaration.DotDotDotTokenSlot is not null ? CheckMode.RestBindingElement : CheckMode.Normal;
        var parentType = GetTypeForBindingElementParent(declaration.Parent!.Parent!, checkMode);
        return parentType is not null ? GetBindingElementTypeFromParentType(declaration, parentType, false) : null;
    }

    internal Type? GetTypeForBindingElementParent(Node node, CheckMode checkMode)
    {
        if (checkMode == CheckMode.Normal && GetSymbolOfDeclaration(node) is { } symbol &&
            ValueSymbolLinksOf(symbol).ResolvedType is { } resolvedType && !(strictNullChecks && IsOptionalDeclaration(node)))
            return resolvedType;
        return GetTypeForVariableLikeDeclaration(node, false, checkMode);
    }

    private Type GetBindingElementTypeFromParentType(Node declaration, Type parentType, bool noTupleBoundsCheck)
    {
        if (IsTypeAny(parentType))
            return parentType;
        var pattern = declaration.Parent!;
        if (strictNullChecks && (declaration.Flags & NodeFlags.Ambient) != 0 && IsPartOfParameterDeclaration(declaration))
            parentType = GetNonNullableType(parentType);
        else if (strictNullChecks && pattern.Parent!.Initializer() is { } parentInitializer && !HasTypeFacts(GetTypeOfInitializer(parentInitializer), TypeFacts.EQUndefined))
            parentType = GetTypeWithFacts(parentType, TypeFacts.NEUndefined);
        var accessFlags = AccessFlags.ExpressionPosition | (noTupleBoundsCheck || HasDefaultValue(declaration) ? AccessFlags.AllowMissing : 0);
        Type t;
        switch (pattern.Kind)
        {
            case Kind.ObjectBindingPattern:
                if (declaration.DotDotDotTokenSlot is not null)
                {
                    parentType = GetReducedType(parentType);
                    if ((parentType.Flags & TypeFlags.Unknown) != 0 || !IsValidSpreadType(parentType))
                    {
                        Error(declaration.Name() ?? declaration, Diagnostic.Rest_types_may_only_be_created_from_object_types);
                        return ErrorType;
                    }
                    var literalMembers = new List<Node>();
                    foreach (var element in pattern.ElementsList ?? [])
                    {
                        if (element.DotDotDotTokenSlot is null)
                            literalMembers.Add(element.PropertyName() ?? element.Name()!);
                    }
                    t = GetRestType(parentType, literalMembers, declaration.Symbol());
                }
                else
                {
                    var name = declaration.PropertyName() ?? declaration.Name()!;
                    var indexType = GetLiteralTypeFromPropertyName(name);
                    var declaredType = GetIndexedAccessTypeEx(parentType, indexType, accessFlags, name, null);
                    t = GetFlowTypeOfDestructuring(declaration, declaredType);
                }
                break;
            case Kind.ArrayBindingPattern:
            {
                var elementType = CheckIteratedTypeOrElementType(IterationUse.Destructuring | (declaration.DotDotDotTokenSlot is not null ? 0 : IterationUse.PossiblyOutOfBounds), parentType, UndefinedType, pattern);
                var index = (pattern.ElementsList ?? []).IndexOf(declaration);
                if (declaration.DotDotDotTokenSlot is not null)
                {
                    var baseConstraint = MapType(parentType, t1 => (t1.Flags & TypeFlags.InstantiableNonPrimitive) != 0 ? GetBaseConstraintOrType(t1) : t1)!;
                    t = EveryType(baseConstraint, IsTupleType)
                        ? MapType(baseConstraint, t1 => SliceTupleType(t1, index, 0))!
                        : CreateArrayType(elementType);
                }
                else if (IsArrayLikeType(parentType))
                {
                    var indexType = GetNumberLiteralType(index);
                    var declaredType = GetIndexedAccessTypeOrUndefined(parentType, indexType, accessFlags, declaration.Name(), null) ?? ErrorType;
                    t = GetFlowTypeOfDestructuring(declaration, declaredType);
                }
                else
                {
                    t = elementType;
                }
                break;
            }
            default:
                throw new InvalidOperationException("Unhandled case in getBindingElementTypeFromParentType");
        }
        if (declaration.Initializer() is null)
            return t;
        if (WalkUpBindingElementsAndPatterns(declaration).Type() is not null)
        {
            if (strictNullChecks && !HasTypeFacts(CheckDeclarationInitializer(declaration, CheckMode.Normal, null), TypeFacts.IsUndefined))
                return GetNonUndefinedType(t);
            return t;
        }
        return WidenTypeInferredFromInitializer(declaration, GetUnionTypeEx([GetNonUndefinedType(t), CheckDeclarationInitializer(declaration, CheckMode.Normal, null)], UnionReduction.Subtype, null, null));
    }

    internal Type GetRestType(Type source, List<Node> properties, Symbol? symbol)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        source = FilterType(source, static t => (t.Flags & TypeFlags.Nullable) == 0);
        if ((source.Flags & TypeFlags.Never) != 0)
            return emptyObjectType;
        if ((source.Flags & TypeFlags.Union) != 0)
            return MapType(source, t => GetRestType(t, properties, symbol))!;
        var omittedKeys = properties.Select(GetLiteralTypeFromPropertyName).ToList();
        var omitKeyType = GetUnionType(omittedKeys);
        var omittedNames = omittedKeys.Where(IsTypeUsableAsPropertyName).Select(GetPropertyNameFromType).ToHashSet(StringComparer.Ordinal);
        var spreadableProperties = new List<Symbol>();
        var unspreadableToRestKeys = new List<Type>();
        foreach (var prop in GetPropertiesOfType(source))
        {
            var literalTypeFromProperty = GetLiteralTypeFromProperty(prop, TypeFlags.StringOrNumberLiteralOrUnique, false);
            // spec: TS-PATTERN-010(25)
            // TypeScript keeps a member that the type names by a number and the pattern by a string, which the
            // rest never has. It also keeps the `prototype` of a class, which is not one of its data members (20).
            if (!omittedNames.Contains(prop.Name) && (prop.Flags & SymbolFlags.Prototype) == 0 &&
                !IsTypeAssignableTo(literalTypeFromProperty, omitKeyType) &&
                (GetDeclarationModifierFlagsFromSymbol(prop) & (ModifierFlags.Private | ModifierFlags.Protected)) == 0 && IsSpreadableProperty(prop))
                spreadableProperties.Add(prop);
            else
                unspreadableToRestKeys.Add(literalTypeFromProperty);
        }
        if (IsGenericObjectType(source) || IsGenericIndexType(omitKeyType))
        {
            if (unspreadableToRestKeys.Count != 0)
                omitKeyType = GetUnionType([omitKeyType, .. unspreadableToRestKeys]);
            if ((omitKeyType.Flags & TypeFlags.Never) != 0)
                return source;
            var omitTypeAlias = getGlobalOmitSymbol();
            if (omitTypeAlias is null)
                return ErrorType;
            return GetTypeAliasInstantiation(omitTypeAlias, [source, omitKeyType], null);
        }
        var members = new SymbolTable();
        foreach (var prop in spreadableProperties)
            members.Set(prop.Name, GetSpreadSymbol(prop, false));
        var result = NewAnonymousType(symbol, members, null, null, [.. GetIndexInfosOfType(source)]);
        result.ObjectFlags |= ObjectFlags.ObjectRestType;
        return result;
    }

    // getFlowTypeOfDestructuring: Checker.Narrowing.cs.

    private Type GetTypeFromBindingPattern(Node pattern, bool includePatternInType, bool reportErrors)
    {
        // While computing the contextual type of the initializer, a default
        // such as [a, b = a] cannot yet know the type of a. CheckIdentifier
        // uses this stack only for references inside the same pattern.
        if (includePatternInType)
            contextualBindingPatterns.Add(pattern);
        try
        {
            return IsObjectBindingPattern(pattern)
                ? GetTypeFromObjectBindingPattern(pattern, includePatternInType, reportErrors)
                : GetTypeFromArrayBindingPattern(pattern, includePatternInType, reportErrors);
        }
        finally
        {
            if (includePatternInType)
                contextualBindingPatterns.RemoveAt(contextualBindingPatterns.Count - 1);
        }
    }

    private Type GetTypeFromObjectBindingPattern(Node pattern, bool includePatternInType, bool reportErrors)
    {
        var members = new SymbolTable();
        IndexInfo? stringIndexInfo = null;
        var objectFlags = ObjectFlags.ObjectLiteral | ObjectFlags.ContainsObjectOrArrayLiteral;
        foreach (var e in pattern.ElementsList ?? [])
        {
            var name = e.PropertyName() ?? e.Name()!;
            if (e.DotDotDotTokenSlot is not null)
            {
                stringIndexInfo = NewIndexInfo(StringType, AnyType, false, null, null);
                continue;
            }
            var exprType = GetLiteralTypeFromPropertyName(name);
            if (!IsTypeUsableAsPropertyName(exprType))
            {
                objectFlags |= ObjectFlags.ObjectLiteralPatternWithComputedProperties;
                continue;
            }
            var text = GetPropertyNameFromType(exprType);
            var flags = SymbolFlags.Property | (e.Initializer() is not null ? SymbolFlags.Optional : 0);
            var symbol = NewSymbol(flags, text);
            ValueSymbolLinksOf(symbol).ResolvedType = GetTypeFromBindingElement(e, includePatternInType, reportErrors);
            members.Set(symbol.Name, symbol);
        }
        var result = NewAnonymousType(null, members, null, null, stringIndexInfo is not null ? [stringIndexInfo] : null);
        result.ObjectFlags |= objectFlags;
        if (includePatternInType)
        {
            patternForType[result] = pattern;
            result.ObjectFlags |= ObjectFlags.ContainsObjectOrArrayLiteral;
        }
        return result;
    }

    private readonly Dictionary<Type, Node> patternForType = [];

    private Type GetTypeFromArrayBindingPattern(Node pattern, bool includePatternInType, bool reportErrors)
    {
        var elements = pattern.ElementsList ?? [];
        var lastElement = elements.Count > 0 ? elements[^1] : null;
        var restElement = lastElement is not null && IsBindingElement(lastElement) && lastElement.DotDotDotTokenSlot is not null ? lastElement : null;
        if (elements.Count == 0 || elements.Count == 1 && restElement is not null)
            return CreateIterableType(AnyType);
        var minLength = elements.FindLastIndex(e => !(e == restElement || e.Name() is null || HasDefaultValue(e))) + 1;
        var elementTypes = new List<Type>(elements.Count);
        var elementInfos = new List<TupleElementInfo>(elements.Count);
        for (var i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            var t = e.Name() is null ? AnyType : GetTypeFromBindingElement(e, includePatternInType, reportErrors);
            var flags = e == restElement ? ElementFlags.Rest : i >= minLength ? ElementFlags.Optional : ElementFlags.Required;
            elementTypes.Add(t);
            elementInfos.Add(new TupleElementInfo(flags, null));
        }
        var result = CreateTupleTypeEx(elementTypes, elementInfos, false);
        if (includePatternInType)
        {
            result = CloneTypeReference(result);
            patternForType[result] = pattern;
            result.ObjectFlags |= ObjectFlags.ContainsObjectOrArrayLiteral;
        }
        return result;
    }

    private Type GetTypeFromBindingElement(Node element, bool includePatternInType, bool reportErrors)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (element.Initializer() is not null)
        {
            var contextualType = UnknownType;
            if (IsBindingPattern(element.Name()))
                contextualType = GetTypeFromBindingPattern(element.Name()!, true, false);
            return AddOptionality(GetWidenedLiteralTypeForInitializer(element, CheckDeclarationInitializer(element, CheckMode.Normal, contextualType)));
        }
        if (IsBindingPattern(element.Name()))
            return GetTypeFromBindingPattern(element.Name()!, includePatternInType, reportErrors);
        if (reportErrors && !DeclarationBelongsToPrivateAmbientMember(element))
            ReportImplicitAny(element, AnyType, WideningKind.Normal);
        return includePatternInType ? nonInferrableAnyType : AnyType;
    }

    private Type WidenTypeForVariableLikeDeclaration(Type? t, Node declaration, bool reportErrors)
    {
        if (t is not null)
        {
            // This special case is required for backwards compatibility with libraries that merge a `symbol` property into `SymbolConstructor`.
            if ((t.Flags & TypeFlags.ESSymbol) != 0 && IsGlobalSymbolConstructor(declaration.Parent!))
                t = GetESSymbolLikeTypeForNode(declaration);
            if (reportErrors)
                ReportErrorsFromWidening(declaration, t, WideningKind.Normal);
            // always widen a 'unique symbol' type if the type was created for a different declaration.
            if ((t.Flags & TypeFlags.UniqueESSymbol) != 0 && (IsBindingElement(declaration) || declaration.Type() is null) && t.Symbol != GetSymbolOfDeclaration(declaration))
                t = EsSymbolType;
            return GetWidenedType(t);
        }
        // Rest parameters default to type any[], other parameters default to type any
        var anyOrAnyArray = IsParameterDeclaration(declaration) && declaration.DotDotDotTokenSlot is not null ? anyArrayType : AnyType;
        // Report implicit any errors unless this is a private property within an ambient declaration
        if (reportErrors && !DeclarationBelongsToPrivateAmbientMember(declaration))
            ReportImplicitAny(declaration, anyOrAnyArray, WideningKind.Normal);
        return anyOrAnyArray;
    }

    private bool IsGlobalSymbolConstructor(Node node)
    {
        var symbol = GetSymbolOfNode(node);
        // The polyfill declarations merge into the global interface.
        // The value named Symbol is a separate binding.
        var globalSymbol = GetGlobalSymbol("SymbolConstructor", SymbolFlags.Type);
        return globalSymbol is not null && symbol is not null && symbol == globalSymbol;
    }

    internal Type GetWidenedType(Type t) => GetWidenedTypeWithContext(t, null);

    private Type GetWidenedTypeWithContext(Type t, WideningContext? context)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.ObjectFlags & ObjectFlags.RequiresWidening) != 0)
        {
            if (context is null && cachedTypes.TryGetValue((CachedTypeKind.Widened, t.Id), out var cached))
                return cached;
            Type? result = null;
            if ((t.Flags & (TypeFlags.Any | TypeFlags.Nullable)) != 0)
            {
                result = AnyType;
            }
            else if (openLiterals.TryGetValue(t, out var closed))
            {
                result = context is null ? closed : WithSiblings(closed, context);
            }
            else if (IsObjectLiteralType(t))
            {
                result = GetWidenedTypeOfObjectLiteral(t, context);
            }
            else if ((t.Flags & TypeFlags.Union) != 0)
            {
                var unionContext = context ?? new WideningContext { Siblings = [.. t.Types()] };
                var widenedTypes = SameMap(t.Types(), u => (u.Flags & TypeFlags.Nullable) != 0 ? u : GetWidenedTypeWithContext(u, unionContext));
                result = GetUnionTypeEx(widenedTypes, widenedTypes.Any(IsEmptyObjectType) ? UnionReduction.Subtype : UnionReduction.Literal, null, null);
            }
            else if ((t.Flags & TypeFlags.Intersection) != 0)
            {
                result = GetIntersectionType(SameMap(t.Types(), GetWidenedType));
            }
            else if (IsArrayOrTupleType(t))
            {
                result = CreateTypeReference(t.Target()!, [.. SameMap(GetTypeArguments(t), GetWidenedType)]);
            }
            if (result is not null && context is null)
                cachedTypes[(CachedTypeKind.Widened, t.Id)] = result;
            return result ?? t;
        }
        return t;
    }

    private static IReadOnlyList<Type> SameMap(IReadOnlyList<Type> types, Func<Type, Type> f)
    {
        List<Type>? result = null;
        for (var i = 0; i < types.Count; i++)
        {
            var mapped = f(types[i]);
            if (result is null && mapped != types[i])
                result = [.. types.Take(i)];
            result?.Add(mapped);
        }
        return result ?? types;
    }

    private Type GetWidenedTypeOfObjectLiteral(Type t, WideningContext? context)
    {
        if (context?.WidenedTypes is not null && context.WidenedTypes.TryGetValue(t, out var cached))
            return cached;
        var members = new SymbolTable();
        foreach (var prop in GetPropertiesOfObjectType(t))
            members.Set(prop.Name, GetWidenedProperty(prop, context));
        if (context is not null)
        {
            foreach (var prop in GetPropertiesOfContext(context))
            {
                if (members.Get(prop.Name) is null)
                    members.Set(prop.Name, GetUndefinedProperty(prop));
            }
        }
        var result = NewAnonymousType(t.Symbol, members, null, null,
            [.. GetIndexInfosOfType(t).Select(info => NewIndexInfo(info.KeyType, GetWidenedType(info.ValueType), info.IsReadonly, info.Declaration, info.Components))]);
        result.ObjectFlags |= t.ObjectFlags & (ObjectFlags.JSLiteral | ObjectFlags.NonInferrableType);
        if (context?.Parent is not null)
            (context.WidenedTypes ??= [])[t] = result;
        literalOf[result] = t;
        return result;
    }

    private Symbol GetWidenedProperty(Symbol prop, WideningContext? context)
    {
        if ((prop.Flags & SymbolFlags.Property) == 0)
            return prop;
        var original = GetTypeOfSymbol(prop);
        var propContext = context?.GetChildContext(prop.Name);
        var widened = GetWidenedTypeWithContext(original, propContext);
        if (widened == original)
            return prop;
        return CreateSymbolWithType(prop, widened);
    }

    private List<Symbol> GetPropertiesOfContext(WideningContext context)
    {
        if (context.ResolvedProperties is null)
        {
            var names = new Dictionary<string, Symbol>(StringComparer.Ordinal);
            var order = new List<string>();
            foreach (var t in GetSiblingsOfContext(context))
            {
                if ((IsObjectLiteralType(t) || IsOpenLiteral(t)) && (t.ObjectFlags & ObjectFlags.ContainsSpread) == 0)
                {
                    foreach (var prop in GetPropertiesOfType(t))
                    {
                        if (!names.ContainsKey(prop.Name))
                            order.Add(prop.Name);
                        names[prop.Name] = prop;
                    }
                }
            }
            context.ResolvedProperties = [.. order.Select(name => names[name])];
        }
        return context.ResolvedProperties;
    }

    private List<Type> GetSiblingsOfContext(WideningContext context)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (context.Siblings is null)
        {
            var siblings = new List<Type>();
            foreach (var t in GetSiblingsOfContext(context.Parent!))
            {
                if ((IsObjectLiteralType(t) || IsOpenLiteral(t)) && GetPropertyOfObjectType(t, context.PropertyName) is { } prop)
                    siblings.AddRange(GetTypeOfSymbol(prop).Distributed());
            }
            context.Siblings = siblings;
        }
        return context.Siblings;
    }

    private Symbol GetUndefinedProperty(Symbol prop)
    {
        if (undefinedProperties.TryGetValue(prop, out var cached))
            return cached;
        var result = CreateSymbolWithType(prop, undefinedOrMissingType);
        result.Flags |= SymbolFlags.Optional;
        undefinedProperties[prop] = result;
        addedByWidening.Add(result);   // Profile/Checker.EvolvingLets.cs
        return result;
    }

    private Type GetTypeOfEnumMember(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        return links.ResolvedType ??= GetDeclaredTypeOfEnumMember(symbol);
    }

    private Type GetTypeOfAccessors(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.ResolvedType is null)
        {
            if (!PushTypeResolution(symbol, TypeSystemPropertyName.Type))
                return ErrorType;
            var getter = GetDeclarationOfKind(symbol, Kind.GetAccessor);
            var setter = GetDeclarationOfKind(symbol, Kind.SetAccessor);
            var accessor = symbol.Declarations?.FirstOrDefault(IsAutoAccessorPropertyDeclaration);
            var t = GetAnnotatedAccessorType(getter) ?? GetAnnotatedAccessorType(setter) ?? GetAnnotatedAccessorType(accessor);
            if (t is null && getter?.Body() is not null)
                t = GetReturnTypeFromBody(getter, CheckMode.Normal);
            if (t is null && accessor is not null)
                t = GetWidenedTypeForVariableLikeDeclaration(accessor, true);
            t ??= ReportImplicitAnyAccessor(symbol, getter, setter, accessor);
            if (!PopTypeResolution())
            {
                // The read type comes from the first annotation in this order.
                // A setter can legally refer to a separately annotated getter.
                var annotated = GetAnnotatedAccessorTypeNode(getter) is not null ? getter :
                    GetAnnotatedAccessorTypeNode(setter) is not null ? setter : accessor;
                if (annotated is not null && GetAnnotatedAccessorTypeNode(annotated) is not null)
                    ReportCircularAccessorAnnotation(annotated, symbol);
                else if (getter is not null)
                    ReportImplicitAnyReturnCycle(getter, symbol);
                t = AnyType;
            }
            links.ResolvedType ??= t;
        }
        return links.ResolvedType;
    }

    private void ReportCircularAccessorAnnotation(Node declaration, Symbol symbol)
    {
        var site = declaration.Name() ?? declaration;
        RecordCircularTypeFailure(site, $"accessor annotation of '{symbol.Name}'");
        Error(site, Diagnostic.X_0_is_referenced_directly_or_indirectly_in_its_own_type_annotation, SymbolToString(symbol));
    }

    private Type GetWriteTypeOfAccessors(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.WriteType is null)
        {
            if (!PushTypeResolution(symbol, TypeSystemPropertyName.WriteType))
                return ErrorType;
            var setter = GetDeclarationOfKind(symbol, Kind.SetAccessor);
            if (setter is null)
            {
                var propDeclaration = GetDeclarationOfKind(symbol, Kind.PropertyDeclaration);
                if (propDeclaration is not null && IsAutoAccessorPropertyDeclaration(propDeclaration))
                    setter = propDeclaration;
            }
            var writeType = GetAnnotatedAccessorType(setter);
            if (!PopTypeResolution())
            {
                if (setter is not null && GetAnnotatedAccessorTypeNode(setter) is not null)
                    ReportCircularAccessorAnnotation(setter, symbol);
                writeType = AnyType;
            }
            links.WriteType ??= writeType ?? GetTypeOfAccessors(symbol);
        }
        return links.WriteType;
    }

    private Type GetTypeOfAlias(Symbol symbol)
    {
        var links = ValueSymbolLinksOf(symbol);
        if (links.ResolvedType is null)
        {
            if (!PushTypeResolution(symbol, TypeSystemPropertyName.Type))
                return ErrorType;
            var targetSymbol = ResolveAlias(symbol);
            links.ResolvedType ??= (GetSymbolFlags(targetSymbol) & SymbolFlags.Value) != 0 ? GetTypeOfSymbol(targetSymbol) : ErrorType;
            if (!PopTypeResolution())
            {
                ReportCircularityError(symbol);
                return links.ResolvedType ??= ErrorType;
            }
        }
        return links.ResolvedType;
    }

    internal Type AddOptionality(Type t) => AddOptionalityEx(t, false, true);

    internal Type AddOptionalityEx(Type t, bool isProperty, bool isOptional) =>
        strictNullChecks && isOptional ? GetOptionalType(t, isProperty) : t;

    internal Type GetOptionalType(Type t, bool isProperty)
    {
        var missingOrUndefined = isProperty ? undefinedOrMissingType : UndefinedType;
        if (t == missingOrUndefined || (t.Flags & TypeFlags.Union) != 0 && t.Types()[0] == missingOrUndefined)
            return t;
        return GetUnionType([t, missingOrUndefined]);
    }

    internal Type GetNullableType(Type t, TypeFlags flags)
    {
        var missing = flags & ~t.Flags & (TypeFlags.Undefined | TypeFlags.Null);
        if (missing == 0)
            return t;
        if (missing == TypeFlags.Undefined)
            return GetUnionType([t, UndefinedType]);
        if (missing == TypeFlags.Null)
            return GetUnionType([t, NullType]);
        return GetUnionType([t, UndefinedType, NullType]);
    }

    public Type GetNonNullableType(Type t) =>
        strictNullChecks ? GetAdjustedTypeWithFacts(t, TypeFacts.NEUndefinedOrNull) : t;

    public bool IsNullableType(Type t) => HasTypeFacts(t, TypeFacts.IsUndefinedOrNull);

    internal Type GetNonNullableTypeIfNeeded(Type t) => IsNullableType(t) ? GetNonNullableType(t) : t;

    private static NodeFlags GetDeclarationNodeFlagsFromSymbol(Symbol s) =>
        s.ValueDeclaration is not null ? GetCombinedNodeFlags(s.ValueDeclaration) : NodeFlags.None;

    private static bool IsVarConstLike(Node node)
    {
        var blockScopeKind = GetCombinedNodeFlags(node) & NodeFlags.BlockScoped;
        return blockScopeKind is NodeFlags.Const or NodeFlags.Using or NodeFlags.AwaitUsing;
    }

    private static bool TryGetNameFromType(Type t, out string name)
    {
        if ((t.Flags & TypeFlags.UniqueESSymbol) != 0)
        {
            name = t.AsUniqueESSymbolType().Name;
            return true;
        }
        if ((t.Flags & TypeFlags.StringLiteral) != 0)
        {
            name = GetStringLiteralValue(t);
            return true;
        }
        if ((t.Flags & TypeFlags.NumberLiteral) != 0)
        {
            name = JsNumber.ToString(GetNumberLiteralValue(t));
            return true;
        }
        name = "";
        return false;
    }

    private Type? GetAnnotatedAccessorType(Node? accessor)
    {
        if (accessor is null)
            return null;
        var node = GetAnnotatedAccessorTypeNode(accessor);
        return node is not null ? GetTypeFromTypeNode(node) : null;
    }

    private static Node? GetAnnotatedAccessorTypeNode(Node? accessor)
    {
        if (accessor is null)
            return null;
        switch (accessor.Kind)
        {
            case Kind.GetAccessor:
            case Kind.PropertyDeclaration:
                return accessor.Type();
            case Kind.SetAccessor:
                return GetEffectiveSetAccessorTypeAnnotationNode(accessor);
        }
        return null;
    }

    private static Node? GetEffectiveSetAccessorTypeAnnotationNode(Node node)
    {
        var parameter = GetSetAccessorValueParameter(node);
        return parameter?.Type();
    }

    private static Node? GetSetAccessorValueParameter(Node accessor)
    {
        var parameters = accessor.Parameters();
        if (parameters.Count > 0)
        {
            var hasThis = parameters.Count == 2 && IsThisParameter(parameters[0]);
            return parameters[hasThis ? 1 : 0];
        }
        return null;
    }

    private Type? GetTypeOfPropertyInBaseClass(Symbol property)
    {
        var classType = GetDeclaringClass(property);
        if (classType is not null)
        {
            var baseClassType = FirstOrNil(GetBaseTypes(classType));
            if (baseClassType is not null)
                return GetTypeOfPropertyOfType(baseClassType, property.Name);
        }
        return null;
    }

    private Type? GetDeclaringClass(Symbol prop) =>
        prop.Parent is { } parent && (parent.Flags & SymbolFlags.Class) != 0 ? GetDeclaredTypeOfSymbol(GetParentOfSymbol(prop)!) : null;
}
