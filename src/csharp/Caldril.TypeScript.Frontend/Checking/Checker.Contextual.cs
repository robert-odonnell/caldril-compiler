// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getContextualType, getContextualTypeForInitializerExpression,
// getContextualTypeForVariableLikeDeclaration, getContextuallyTypedParameterType,
// isContextSensitiveFunctionOrObjectLiteralMethod, getSpreadArgumentType,
// getMutableArrayOrTupleType, getContextualTypeForBindingElement,
// getContextualTypeForStaticPropertyDeclaration, getContextualTypeForReturnExpression,
// getContextualReturnType, getContextualSignatureForFunctionLikeDeclaration,
// getContextualTypeForAwaitOperand, getContextualTypeForArgument,
// getContextualTypeForArgumentAtIndex, getContextualTypeForBinaryOperand,
// getContextualTypeForAssignmentExpression (the declared-target cases),
// getContextualTypeForObjectLiteralElement, getContextualTypeForObjectLiteralMethod,
// getContextualTypeForElementExpression, getContextualTypeForConditionalOperand,
// getContextualTypeForSubstitutionExpression, getSpreadIndices,
// getTypeOfPropertyOfContextualType, getTypeOfPropertyOfContextualTypeEx,
// getTypeOfPropertyOfContextualTypeWorker, getIndexedMappedTypeSubstitutedTypeOfContextualType,
// isExcludedMappedPropertyName, getTypeOfConcretePropertyOfContextualType,
// getTypeFromIndexInfosOfContextualType, isCircularMappedProperty,
// appendContextualPropertyTypeConstituent, getApparentTypeOfContextualType,
// discriminateContextualTypeByObjectMembers, isPossiblyDiscriminantValue, getMatchingUnionConstituentForObjectLiteral,
// instantiateContextualType, instantiateInstantiableTypes, pushCachedContextualType,
// pushContextualType, popContextualType, findContextualNode, isContextSensitive,
// isContextSensitiveFunctionLikeDeclaration, hasContextSensitiveReturnExpression,
// pushInferenceContext, popInferenceContext, getInferenceContext, getContextualSignature,
// createUnionSignature, getContextualCallSignature, getIntersectedSignatures,
// isAritySmaller, getContextualThisParameterType, getThisTypeOfObjectLiteralFromContextualType,
// getThisTypeFromContextualType, getThisTypeArgument, utilities.go: getContainingObjectLiteral,
// tsc/internal/ast/utilities.go: HasContextSensitiveParameters.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. JSX uses the ambient namespace. The yield
// operand's contextual type (getContextualTypeForYieldOperand) is in Checker.Generators.cs.
// WithEnclosingLiteralContextualTypes and KeepNestedMemberType are not upstream: see their
// comments.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private readonly List<(Node Node, InferenceContext? Context)> inferenceContextInfos = [];

    internal Type? GetContextualType(Node node, ContextFlags contextFlags)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((node.Flags & NodeFlags.InWithStatement) != 0)
            return null;
        var index = FindContextualNode(node, contextFlags == ContextFlags.None);
        if (index >= 0)
            return contextualInfos[index].Type;
        var parent = node.Parent;
        if (parent is null)
            return null;
        switch (parent.Kind)
        {
            case Kind.VariableDeclaration:
            case Kind.Parameter:
            case Kind.PropertyDeclaration:
            case Kind.PropertySignature:
            case Kind.BindingElement:
                return GetContextualTypeForInitializerExpression(node, contextFlags);
            case Kind.ArrowFunction:
            case Kind.ReturnStatement:
                return GetContextualTypeForReturnExpression(node, contextFlags);
            case Kind.YieldExpression:
                return GetContextualTypeForYieldOperand(parent, contextFlags);
            case Kind.AwaitExpression:
                return GetContextualTypeForAwaitOperand(parent, contextFlags);
            case Kind.CallExpression:
            case Kind.NewExpression:
                return GetContextualTypeForArgument(parent, node);
            case Kind.Decorator:
                return GetDecoratorCallSignature(parent) is { } signature ? GetOrCreateTypeFromSignature(signature) : null;
            case Kind.TypeAssertionExpression:
            case Kind.AsExpression:
                if (IsConstAssertion(parent))
                    return GetContextualType(parent, contextFlags);
                return GetTypeFromTypeNode(parent.Type()!);
            case Kind.BinaryExpression:
                return GetContextualTypeForBinaryOperand(node, contextFlags);
            case Kind.JsxOpeningElement or Kind.JsxSelfClosingElement when node == parent.Initializer():
                return GetContextualJsxProps(parent, contextFlags);
            case Kind.JsxExpression:
                return parent.Parent?.Kind switch
                {
                    Kind.JsxElement => GetContextualJsxChildType(parent.Parent, parent, contextFlags),
                    Kind.JsxAttribute => GetContextualType(parent, contextFlags),
                    _ => null,
                };
            case Kind.JsxAttribute:
                return GetApparentTypeOfContextualType(parent.Parent!, contextFlags) is { } props && !IsTypeAny(props)
                    ? GetTypeOfPropertyOfContextualType(props, parent.Name()!.Text) : null;
            case Kind.PropertyAssignment:
            case Kind.ShorthandPropertyAssignment:
                return GetContextualTypeForObjectLiteralElement(parent, contextFlags);
            case Kind.JsxSpreadAttribute:
            case Kind.SpreadAssignment:
                return GetContextualType(parent.Parent!, contextFlags);
            case Kind.ArrayLiteralExpression:
            {
                var t = GetApparentTypeOfContextualType(parent, contextFlags);
                var elements = parent.ElementsList ?? [];
                var elementIndex = elements.IndexOf(node);
                if (elementIndex < 0)
                    return null;
                var (firstSpreadIndex, lastSpreadIndex) = GetSpreadIndices(parent);
                return GetContextualTypeForElementExpression(t, elementIndex, elements.Count, firstSpreadIndex, lastSpreadIndex);
            }
            case Kind.ConditionalExpression:
                return GetContextualTypeForConditionalOperand(node, contextFlags);
            // The strings array lowering passes to a tag is typed by the tag's first parameter.
            case Kind.TaggedTemplateExpression when node.Kind == Kind.TemplateStringsArgument:
                return GetContextualTypeForArgumentAtIndex(parent, 0);
            case Kind.TemplateSpan:
                return GetContextualTypeForSubstitutionExpression(parent.Parent!, node);
            case Kind.ParenthesizedExpression:
            case Kind.NonNullExpression:
                return GetContextualType(parent, contextFlags);
            case Kind.SatisfiesExpression:
                return GetTypeFromTypeNode(parent.Type()!);
            case Kind.ExportAssignment:
                return parent.Type() is { } typeNode ? GetTypeFromTypeNode(typeNode) : null;
        }
        return null;
    }

    private Type? GetContextualTypeForInitializerExpression(Node node, ContextFlags contextFlags)
    {
        var declaration = node.Parent!;
        if (node == declaration.Initializer())
        {
            var result = GetContextualTypeForVariableLikeDeclaration(declaration, contextFlags);
            if (result is not null)
                return result;
            if ((contextFlags & ContextFlags.SkipBindingPatterns) == 0 && IsBindingPattern(declaration.Name()) && (declaration.Name()!.ElementsList?.Count ?? 0) > 0)
                return GetTypeFromBindingPattern(declaration.Name()!, true, false);
        }
        return null;
    }

    private Type? GetContextualTypeForVariableLikeDeclaration(Node declaration, ContextFlags contextFlags)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (declaration.Type() is { } typeNode)
            return GetTypeFromTypeNode(typeNode);
        switch (declaration.Kind)
        {
            case Kind.Parameter:
                return GetContextuallyTypedParameterType(declaration);
            case Kind.BindingElement:
                return GetContextualTypeForBindingElement(declaration, contextFlags);
            case Kind.PropertyDeclaration:
                if (IsStatic(declaration))
                    return GetContextualTypeForStaticPropertyDeclaration(declaration, contextFlags);
                break;
        }
        return null;
    }

    internal Type? GetContextuallyTypedParameterType(Node parameter)
    {
        var fn = parameter.Parent!;
        if (!IsContextSensitiveFunctionOrObjectLiteralMethod(fn))
            return null;
        var iife = GetImmediatelyInvokedFunctionExpression(fn);
        if (iife is not null)
        {
            var args = GetEffectiveCallArguments(iife);
            var indexOfParameter = IndexOf(fn.Parameters(), parameter);
            if (parameter.DotDotDotTokenSlot is not null)
                return GetSpreadArgumentType(args, indexOfParameter, args.Count, AnyType, null, CheckMode.Normal);
            var links = SignatureLinksOf(iife);
            var cached = links.ResolvedSignature;
            links.ResolvedSignature = anySignature;
            Type? t;
            if (indexOfParameter < args.Count)
                t = GetWidenedLiteralType(CheckExpression(args[indexOfParameter]));
            else if (parameter.Initializer() is not null)
                t = null;
            else
                t = undefinedWideningType;
            links.ResolvedSignature = cached;
            return t;
        }
        var contextualSignature = GetContextualSignature(fn);
        if (contextualSignature is not null)
        {
            var index = IndexOf(fn.Parameters(), parameter) - (GetThisParameter(fn) is not null ? 1 : 0);
            if (parameter.DotDotDotTokenSlot is not null && fn.Parameters()[^1] == parameter)
                return GetRestTypeAtPosition(contextualSignature, index, false);
            return TryGetTypeAtPosition(contextualSignature, index);
        }
        return null;
    }

    private static int IndexOf(IReadOnlyList<Node> list, Node node)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] == node)
                return i;
        }
        return -1;
    }

    private bool IsContextSensitiveFunctionOrObjectLiteralMethod(Node fn) =>
        (IsFunctionExpressionOrArrowFunction(fn) || IsObjectLiteralMethod(fn)) && IsContextSensitiveFunctionLikeDeclaration(fn);

    internal Type GetSpreadArgumentType(IReadOnlyList<Node> args, int index, int argCount, Type restType, InferenceContext? context, CheckMode checkMode)
    {
        var inConstContext = IsConstTypeVariable(restType, 0);
        if (argCount > 0 && index >= argCount - 1)
        {
            var arg = args[argCount - 1];
            if (IsSpreadArgument(arg))
            {
                var spreadType = arg.Kind == Kind.SyntheticExpression
                    ? syntheticExpressions[arg].Type
                    : CheckExpressionWithContextualType(arg.Expression()!, restType, context, checkMode);
                if (IsArrayLikeType(spreadType))
                    return GetMutableArrayOrTupleType(spreadType);
                if (arg.Kind == Kind.SpreadElement)
                    arg = arg.Expression()!;
                return CreateArrayTypeEx(CheckIteratedTypeOrElementType(IterationUse.Spread, spreadType, UndefinedType, arg), inConstContext);
            }
        }
        var types = new List<Type>();
        var infos = new List<TupleElementInfo>();
        for (var i = index; i < argCount; i++)
        {
            var arg = args[i];
            Type t;
            ElementFlags flags;
            if (IsSpreadArgument(arg))
            {
                var spreadType = arg.Kind == Kind.SyntheticExpression ? syntheticExpressions[arg].Type : CheckExpression(arg.Expression()!);
                if (IsArrayLikeType(spreadType))
                {
                    t = spreadType;
                    flags = ElementFlags.Variadic;
                }
                else
                {
                    t = CheckIteratedTypeOrElementType(IterationUse.Spread, spreadType, UndefinedType, arg.Kind == Kind.SpreadElement ? arg.Expression() : arg);
                    flags = ElementFlags.Rest;
                }
            }
            else
            {
                var contextualType = IsTupleType(restType)
                    ? GetContextualTypeForElementExpression(restType, i - index, argCount - index, -1, -1) ?? UnknownType
                    : GetIndexedAccessTypeEx(restType, GetNumberLiteralType(i - index), AccessFlags.Contextual, null, null);
                var argType = CheckExpressionWithContextualType(arg, contextualType, context, checkMode);
                var hasPrimitiveContextualType = inConstContext || MaybeTypeOfKind(contextualType, TypeFlags.Primitive | TypeFlags.Index | TypeFlags.TemplateLiteral | TypeFlags.StringMapping);
                t = hasPrimitiveContextualType ? GetRegularTypeOfLiteralType(argType) : GetWidenedLiteralType(argType);
                flags = ElementFlags.Required;
            }
            Node? labeledDeclaration = null;
            if (arg.Kind == Kind.SyntheticExpression && syntheticExpressions[arg].TupleNameSource is { } source)
                labeledDeclaration = source;
            types.Add(t);
            infos.Add(new TupleElementInfo(flags, labeledDeclaration));
        }
        return CreateTupleTypeEx(types, infos, inConstContext && !SomeType(restType, IsMutableArrayLikeType));
    }

    private Type GetMutableArrayOrTupleType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Union) != 0)
            return MapType(t, GetMutableArrayOrTupleType)!;
        if ((t.Flags & TypeFlags.Any) != 0 || IsMutableArrayOrTuple(GetBaseConstraintOrType(t)))
            return t;
        if (IsTupleType(t))
            return CreateTupleTypeEx([.. GetElementTypes(t)], t.TargetTupleType().ElementInfos, false);
        return CreateTupleTypeEx([t], [new TupleElementInfo(ElementFlags.Variadic, null)], false);
    }

    private Type? GetContextualTypeForBindingElement(Node declaration, ContextFlags contextFlags)
    {
        var name = declaration.PropertyName() ?? declaration.Name()!;
        if (IsBindingPattern(name) || IsComputedNonLiteralName(name))
            return null;
        var parent = declaration.Parent!.Parent!;
        var parentType = GetContextualTypeForVariableLikeDeclaration(parent, contextFlags);
        if (parentType is null && !IsBindingElement(parent) && parent.Initializer() is not null)
            parentType = CheckDeclarationInitializer(parent, declaration.DotDotDotTokenSlot is not null ? CheckMode.RestBindingElement : CheckMode.Normal, null);
        return parentType is null ? null : GetContextualTypeForPart(declaration, parentType);
    }

    // The tail of getContextualTypeForBindingElement: the type of the element that the binding takes of its source.
    private Type? GetContextualTypeForPart(Node declaration, Type parentType)
    {
        var name = declaration.PropertyName() ?? declaration.Name()!;
        if (declaration.Parent!.Kind == Kind.ArrayBindingPattern)
        {
            var index = (declaration.Parent.ElementsList ?? []).IndexOf(declaration);
            if (index < 0)
                return null;
            return GetContextualTypeForElementExpression(parentType, index, -1, -1, -1);
        }
        var nameType = GetLiteralTypeFromPropertyName(name);
        if (IsTypeUsableAsPropertyName(nameType))
            return GetTypeOfPropertyOfType(parentType, GetPropertyNameFromType(nameType));
        return null;
    }

    private static bool IsComputedNonLiteralName(Node name) =>
        name.Kind == Kind.ComputedPropertyName && !IsStringOrNumericLiteralLike(name.Expression()!);

    private Type? GetContextualTypeForStaticPropertyDeclaration(Node declaration, ContextFlags contextFlags)
    {
        if (declaration.Parent!.Kind == Kind.ClassExpression)
        {
            var parentType = GetContextualType(declaration.Parent, contextFlags);
            if (parentType is not null && parentType.Symbol != GetSymbolOfDeclaration(declaration.Parent))
                return GetTypeOfPropertyOfContextualType(parentType, GetSymbolOfDeclaration(declaration)!.Name);
        }
        return null;
    }

    private Type? GetContextualTypeForReturnExpression(Node node, ContextFlags contextFlags)
    {
        var fn = GetContainingFunction(node);
        if (fn is null)
            return null;
        var contextualReturnType = GetContextualReturnType(fn, contextFlags);
        if (contextualReturnType is null)
            return null;
        var functionFlags = GetFunctionFlags(fn);
        if ((functionFlags & FunctionFlags.Generator) != 0)
        {
            var isAsyncGenerator = (functionFlags & FunctionFlags.Async) != 0;
            if ((contextualReturnType.Flags & TypeFlags.Union) != 0)
                contextualReturnType = FilterType(contextualReturnType, t => GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Return, t, isAsyncGenerator) is not null);
            var iterationReturnType = GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Return, contextualReturnType, isAsyncGenerator);
            if (iterationReturnType is null)
                return null;
            contextualReturnType = iterationReturnType;
            // falls through to unwrap Promise for AsyncGenerators
        }
        if ((functionFlags & FunctionFlags.Async) != 0)
        {
            var contextualAwaitedType = MapType(contextualReturnType, GetAwaitedTypeNoAlias);
            if (contextualAwaitedType is null)
                return null;
            return GetUnionType([contextualAwaitedType, CreatePromiseLikeType(contextualAwaitedType)]);
        }
        return contextualReturnType;
    }



    private Type? GetContextualReturnType(Node functionDecl, ContextFlags contextFlags)
    {
        var returnType = GetReturnTypeFromAnnotation(functionDecl);
        if (returnType is not null)
            return returnType;
        var signature = GetContextualSignatureForFunctionLikeDeclaration(functionDecl);
        if (signature is not null && !IsResolvingReturnTypeOfSignature(signature))
        {
            var sigReturnType = GetReturnTypeOfSignature(signature);
            var functionFlags = GetFunctionFlags(functionDecl);
            if ((functionFlags & FunctionFlags.Generator) != 0)
                return FilterType(sigReturnType, t => (t.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void | TypeFlags.InstantiableNonPrimitive)) != 0 || CheckGeneratorInstantiationAssignabilityToReturnType(t, functionFlags, null));
            if ((functionFlags & FunctionFlags.Async) != 0)
                return FilterType(sigReturnType, t => (t.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void | TypeFlags.InstantiableNonPrimitive)) != 0 || GetAwaitedTypeOfPromise(t) is not null);
            return sigReturnType;
        }
        var iife = GetImmediatelyInvokedFunctionExpression(functionDecl);
        if (iife is not null)
            return GetContextualType(iife, contextFlags);
        return null;
    }

    private Signature? GetContextualSignatureForFunctionLikeDeclaration(Node node) =>
        IsFunctionExpressionOrArrowFunction(node) || IsObjectLiteralMethod(node) ? GetContextualSignature(node) : null;

    private Type? GetContextualTypeForAwaitOperand(Node node, ContextFlags contextFlags)
    {
        var contextualType = GetContextualType(node, contextFlags);
        if (contextualType is not null)
        {
            var contextualAwaitedType = GetAwaitedTypeNoAlias(contextualType);
            if (contextualAwaitedType is not null)
                return GetUnionType([contextualAwaitedType, CreatePromiseLikeType(contextualAwaitedType)]);
        }
        return null;
    }

    private Type? GetContextualTypeForArgument(Node callTarget, Node arg)
    {
        var args = GetEffectiveCallArguments(callTarget);
        var argIndex = IndexOf(args, arg);
        if (argIndex == -1)
            return null;
        return GetContextualTypeForArgumentAtIndex(callTarget, argIndex);
    }

    private Type GetContextualTypeForArgumentAtIndex(Node callTarget, int argIndex)
    {
        // Dynamic import has a synthetic signature. Its arguments have their
        // own contextual types, including for inference of a generator's TNext.
        if (IsImportCall(callTarget))
            return argIndex switch
            {
                0 => StringType,
                1 => GetGlobalType("ImportCallOptions", 0, false),
                _ => AnyType,
            };
        var signature = SignatureLinksOf(callTarget).ResolvedSignature == resolvingSignature
            ? resolvingSignature
            : GetResolvedSignature(callTarget, CheckMode.Normal);
        var restIndex = signature.Parameters.Count - 1;
        if (SignatureHasRestParameter(signature) && argIndex >= restIndex)
            return GetIndexedAccessTypeEx(GetTypeOfSymbol(signature.Parameters[restIndex]), GetNumberLiteralType(argIndex - restIndex), AccessFlags.Contextual, null, null);
        return GetTypeAtPosition(signature, argIndex);
    }

    private Type? GetContextualTypeForBinaryOperand(Node node, ContextFlags contextFlags)
    {
        var binary = node.Parent!;
        if (binary.Type() is { } typeNode)
            return GetTypeFromTypeNode(typeNode);
        switch (binary.OperatorTokenSlot!.Kind)
        {
            case Kind.EqualsToken:
            case Kind.AmpersandAmpersandEqualsToken:
            case Kind.BarBarEqualsToken:
            case Kind.QuestionQuestionEqualsToken:
                if (node == binary.RightSlot)
                    return GetContextualTypeForAssignmentExpression(binary);
                break;
            case Kind.BarBarToken:
            case Kind.QuestionQuestionToken:
            {
                var t = GetContextualType(binary, contextFlags);
                if (node == binary.RightSlot && (t is null || patternForType.ContainsKey(t)))
                    return GetTypeOfExpression(binary.LeftSlot!);
                return t;
            }
            case Kind.AmpersandAmpersandToken:
            case Kind.CommaToken:
                if (node == binary.RightSlot)
                    return GetContextualType(binary, contextFlags);
                break;
        }
        return null;
    }

    private Type? GetContextualTypeForAssignmentExpression(Node binary)
    {
        var left = binary.LeftSlot!;
        if (binary.Symbol() is not null)
        {
            // An assignment declaration infers its own property type from the
            // right operand. Only a separate annotation can supply context.
            if (left.Expression() is not { Kind: Kind.Identifier } receiver ||
                GetExportSymbolOfValueSymbolIfExported(GetResolvedSymbol(receiver))?.ValueDeclaration is not
                    { Kind: Kind.VariableDeclaration, TypeSlot: { } annotation })
                return null;
            if (IsPropertyAccessExpression(left))
                return GetTypeOfPropertyOfContextualType(GetTypeFromTypeNode(annotation), left.Name()!.Text);
            var nameType = CheckExpressionCached(left.ArgumentExpression()!);
            if (IsTypeUsableAsPropertyName(nameType))
                return GetTypeOfPropertyOfContextualTypeEx(GetTypeFromTypeNode(annotation), GetPropertyNameFromType(nameType), nameType);
        }
        if (IsAccessExpression(left) && left.Expression()!.Kind == Kind.ThisKeyword)
        {
            var thisType = GetTypeOfExpression(left.Expression()!);
            Symbol? symbol = null;
            if (IsPropertyAccessExpression(left))
            {
                var name = left.Name()!;
                if (IsPrivateIdentifier(name))
                {
                    if (thisType.Symbol is not null)
                        symbol = GetPropertyOfType(thisType, Binding.Binder.GetSymbolNameForPrivateIdentifier(thisType.Symbol, name.Text));
                }
                else
                {
                    symbol = GetPropertyOfType(thisType, name.Text);
                }
            }
            else
            {
                var propType = CheckExpressionCached(left.ArgumentExpression()!);
                if (IsTypeUsableAsPropertyName(propType))
                    symbol = GetPropertyOfType(thisType, GetPropertyNameFromType(propType));
            }
            if (symbol?.ValueDeclaration is { } d && d.Kind is Kind.PropertyDeclaration or Kind.PropertySignature && d.Type() is null && d.Initializer() is null)
                return null!;
        }
        return GetTypeOfExpression(left);
    }

    private Type? GetContextualTypeForObjectLiteralElement(Node element, ContextFlags contextFlags)
    {
        if (element.Type() is { } typeNode && !IsObjectLiteralMethod(element))
            return GetTypeFromTypeNode(typeNode);
        var objectLiteral = element.Parent!;
        var t = GetApparentTypeOfContextualType(objectLiteral, contextFlags);
        if (t is null)
            return null;
        if (HasBindableName(element))
        {
            var symbol = GetSymbolOfDeclaration(element)!;
            return GetTypeOfPropertyOfContextualTypeEx(t, symbol.Name, ValueSymbolLinksOf(symbol).NameType);
        }
        if (HasDynamicName(element))
        {
            var name = GetNameOfDeclaration(element);
            if (name is not null && IsComputedPropertyName(name))
            {
                var exprType = CheckExpression(name.Expression()!);
                if (IsTypeUsableAsPropertyName(exprType))
                {
                    var propType = GetTypeOfPropertyOfContextualType(t, GetPropertyNameFromType(exprType));
                    if (propType is not null)
                        return propType;
                }
            }
        }
        if (element.Name() is { } elementName)
        {
            var nameType = GetLiteralTypeFromPropertyName(elementName);
            return MapTypeEx(t, u => FindApplicableIndexInfo(GetIndexInfosOfStructuredType(u), nameType)?.ValueType, true);
        }
        return null;
    }

    private Type? GetContextualTypeForObjectLiteralMethod(Node node, ContextFlags contextFlags)
    {
        if ((node.Flags & NodeFlags.InWithStatement) != 0)
            return null;
        return GetContextualTypeForObjectLiteralElement(node, contextFlags);
    }

    internal Type? GetContextualTypeForElementExpression(Type? t, int index, int length, int firstSpreadIndex, int lastSpreadIndex)
    {
        if (t is null)
            return null;
        return MapTypeEx(t, u =>
        {
            if (IsTupleType(u))
            {
                var target = u.TargetTupleType();
                if ((firstSpreadIndex < 0 || index < firstSpreadIndex) && index < target.FixedLength)
                    return RemoveMissingType(GetTypeArguments(u)[index], (target.ElementInfos[index].Flags & ElementFlags.Optional) != 0);
                var offset = length >= 0 && (lastSpreadIndex < 0 || index > lastSpreadIndex) ? length - index : 0;
                var fixedEndLength = offset > 0 && (target.CombinedFlags & ElementFlags.Variable) != 0 ? GetEndElementCount(target, ElementFlags.Fixed) : 0;
                if (offset > 0 && offset <= fixedEndLength)
                    return GetTypeArguments(u)[GetTypeReferenceArity(u) - offset];
                var tupleIndex = target.FixedLength;
                if (firstSpreadIndex >= 0)
                    tupleIndex = Math.Min(tupleIndex, firstSpreadIndex);
                var endSkipCount = fixedEndLength;
                if (length >= 0 && lastSpreadIndex >= 0)
                    endSkipCount = Math.Min(fixedEndLength, length - lastSpreadIndex);
                return GetElementTypeOfSliceOfTupleType(u, tupleIndex, endSkipCount, false, true);
            }
            if (firstSpreadIndex < 0 || index < firstSpreadIndex)
            {
                var propType = GetTypeOfPropertyOfContextualType(u, index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (propType is not null)
                    return propType;
            }
            return GetIteratedTypeOrElementType(IterationUse.Element, u, UndefinedType, null, false);
        }, true);
    }

    private Type? GetContextualTypeForConditionalOperand(Node node, ContextFlags contextFlags)
    {
        var conditional = node.Parent!;
        if (node == conditional.WhenTrueSlot || node == conditional.WhenFalseSlot)
            return GetContextualType(conditional, contextFlags);
        return null;
    }

    private Type? GetContextualTypeForSubstitutionExpression(Node template, Node substitutionExpression)
    {
        if (template.Parent?.Kind == Kind.TaggedTemplateExpression)
            return GetContextualTypeForArgument(template.Parent, substitutionExpression);
        return null;
    }

    private (int First, int Last) GetSpreadIndices(Node node)
    {
        var links = ArrayLiteralLinksOf(node);
        if (!links.IndicesComputed)
        {
            int first = -1, last = -1;
            var elements = node.ElementsList ?? [];
            for (var i = 0; i < elements.Count; i++)
            {
                if (elements[i].Kind == Kind.SpreadElement)
                {
                    if (first < 0)
                        first = i;
                    last = i;
                }
            }
            links.FirstSpreadIndex = first;
            links.LastSpreadIndex = last;
            links.IndicesComputed = true;
        }
        return (links.FirstSpreadIndex, links.LastSpreadIndex);
    }

    internal Type? GetTypeOfPropertyOfContextualType(Type t, string name) => GetTypeOfPropertyOfContextualTypeEx(t, name, null);

    private Type? GetTypeOfPropertyOfContextualTypeEx(Type t, string name, Type? nameType)
    {
        if ((t.Flags & TypeFlags.Union) == 0)
        {
            if ((t.Flags & TypeFlags.Never) != 0)
                return t;
            return GetTypeOfPropertyOfContextualTypeWorker(t, name, nameType);
        }
        return MapTypeEx(t, u => GetTypeOfPropertyOfContextualTypeWorker(u, name, nameType), true);
    }

    private Type? GetTypeOfPropertyOfContextualTypeWorker(Type t, string name, Type? nameType)
    {
        if ((t.Flags & TypeFlags.Intersection) != 0)
        {
            var types = new List<Type>();
            var indexInfoCandidates = new List<Type>();
            var ignoreIndexInfos = false;
            foreach (var constituentType in t.Types())
            {
                if ((constituentType.Flags & TypeFlags.Object) == 0)
                    continue;
                if (IsGenericMappedType(constituentType) && GetMappedTypeNameTypeKind(constituentType) != MappedTypeNameTypeKind.Remapping)
                {
                    AppendContextualPropertyTypeConstituent(types, GetIndexedMappedTypeSubstitutedTypeOfContextualType(constituentType, name, nameType));
                    continue;
                }
                var propertyType = GetTypeOfConcretePropertyOfContextualType(constituentType, name);
                if (propertyType is null)
                {
                    if (!ignoreIndexInfos)
                        indexInfoCandidates.Add(constituentType);
                    continue;
                }
                ignoreIndexInfos = true;
                indexInfoCandidates.Clear();
                AppendContextualPropertyTypeConstituent(types, propertyType);
            }
            foreach (var candidate in indexInfoCandidates)
                AppendContextualPropertyTypeConstituent(types, GetTypeFromIndexInfosOfContextualType(candidate, name, nameType));
            if (types.Count == 0)
                return null;
            if (types.Count == 1)
                return types[0];
            return GetIntersectionType(types);
        }
        if ((t.Flags & TypeFlags.Object) == 0)
            return null;
        if (IsGenericMappedType(t) && GetMappedTypeNameTypeKind(t) != MappedTypeNameTypeKind.Remapping)
            return GetIndexedMappedTypeSubstitutedTypeOfContextualType(t, name, nameType);
        return GetTypeOfConcretePropertyOfContextualType(t, name) ?? GetTypeFromIndexInfosOfContextualType(t, name, nameType);
    }

    private Type? GetIndexedMappedTypeSubstitutedTypeOfContextualType(Type t, string name, Type? nameType)
    {
        var propertyNameType = nameType ?? GetStringLiteralType(name);
        var constraint = GetConstraintTypeFromMappedType(t);
        if (t.AsMappedType().NameType is { } mappedNameType && IsExcludedMappedPropertyName(mappedNameType, propertyNameType) || IsExcludedMappedPropertyName(constraint, propertyNameType))
            return null;
        var constraintOfConstraint = GetBaseConstraintOrType(constraint);
        if (!IsTypeAssignableTo(propertyNameType, constraintOfConstraint))
            return null;
        return SubstituteIndexedMappedType(t, propertyNameType);
    }

    private bool IsExcludedMappedPropertyName(Type t, Type propertyNameType)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Conditional) != 0)
        {
            return (GetReducedType(GetTrueTypeFromConditionalType(t)).Flags & TypeFlags.Never) != 0 &&
                GetActualTypeVariable(GetFalseTypeFromConditionalType(t)) == GetActualTypeVariable(t.AsConditionalType().CheckType) &&
                IsTypeAssignableTo(propertyNameType, t.AsConditionalType().ExtendsType);
        }
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().Any(u => IsExcludedMappedPropertyName(u, propertyNameType));
        return false;
    }

    private Type? GetTypeOfConcretePropertyOfContextualType(Type t, string name)
    {
        var prop = GetPropertyOfType(t, name);
        if (prop is null || IsCircularMappedProperty(prop))
            return null;
        return RemoveMissingType(GetTypeOfSymbol(prop), (prop.Flags & SymbolFlags.Optional) != 0);
    }

    private Type? GetTypeFromIndexInfosOfContextualType(Type t, string name, Type? nameType)
    {
        if (IsTupleType(t) && JsNumber.IsNumericLiteralName(name) && JsNumber.FromString(name) >= 0)
        {
            var restType = GetElementTypeOfSliceOfTupleType(t, t.TargetTupleType().FixedLength, 0, false, true);
            if (restType is not null)
                return restType;
        }
        var indexInfos = GetIndexInfosOfStructuredType(t);
        if (indexInfos.Count == 0)
            return null;
        return FindApplicableIndexInfo(indexInfos, nameType ?? GetStringLiteralType(name))?.ValueType;
    }

    private bool IsCircularMappedProperty(Symbol symbol)
    {
        if ((GetCheckFlags(symbol) & CheckFlags.Mapped) != 0)
            return ValueSymbolLinksOf(symbol).ResolvedType is null && FindResolutionCycleStartIndex(symbol, TypeSystemPropertyName.Type) >= 0;
        return false;
    }

    private void AppendContextualPropertyTypeConstituent(List<Type> types, Type? t)
    {
        if (t is null)
            return;
        types.Add((t.Flags & TypeFlags.Any) != 0 ? UnknownType : t);
    }

    internal Type? GetApparentTypeOfContextualType(Node node, ContextFlags contextFlags)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var contextualType = IsObjectLiteralMethod(node) ? GetContextualTypeForObjectLiteralMethod(node, contextFlags) : GetContextualType(node, contextFlags);
        var instantiatedType = InstantiateContextualType(contextualType, node, contextFlags);
        if (instantiatedType is not null && !((contextFlags & ContextFlags.NoConstraints) != 0 && (instantiatedType.Flags & TypeFlags.TypeVariable) != 0))
        {
            var apparentType = MapTypeEx(instantiatedType, t => (t.ObjectFlags & ObjectFlags.Mapped) != 0 ? t : GetApparentType(t), true)!;
            if ((apparentType.Flags & TypeFlags.Union) != 0 && node.Kind is Kind.ObjectLiteralExpression or Kind.JsxAttributes)
                return DiscriminateContextualTypeByObjectMembers(node, apparentType);
            return apparentType;
        }
        return null;
    }

    private readonly Dictionary<(Node, int), Type> discriminatedContextualTypes = [];

    // discriminateContextualTypeByObjectMembers (ObjectLiteralDiscriminator and
    // discriminateTypeByDiscriminableItems are in Relater.cs).
    private Type DiscriminateContextualTypeByObjectMembers(Node node, Type contextualType)
    {
        var key = (node, contextualType.Id);
        if (discriminatedContextualTypes.TryGetValue(key, out var cached))
            return cached;
        var discriminated = GetMatchingUnionConstituentForObjectLiteral(contextualType, node);
        if (discriminated is null)
        {
            var discriminantProperties = (node.PropertiesList ?? []).Where(p =>
            {
                var symbol = p.Symbol();
                if (symbol is null)
                    return false;
                if (p.Kind == Kind.PropertyAssignment)
                    return IsPossiblyDiscriminantValue(p.Initializer()!) && IsDiscriminantProperty(contextualType, symbol.Name);
                if (p.Kind == Kind.JsxAttribute)
                    return (p.Initializer() is not { } value || IsPossiblyDiscriminantValue(value.Expression() ?? value)) &&
                        IsDiscriminantProperty(contextualType, symbol.Name);
                if (p.Kind == Kind.ShorthandPropertyAssignment)
                    return IsDiscriminantProperty(contextualType, symbol.Name);
                return false;
            }).ToList();
            // jsx.go: discriminateContextualTypeByJSXAttributes. A child
            // supplies the children prop even without an explicit attribute.
            // Using its absence as a discriminant can remove the callback arm.
            var childName = node.Kind == Kind.JsxAttributes &&
                node.Parent?.Parent is { Kind: Kind.JsxElement, ElementsList: { } children } && children.Any(IsSemanticJsxChild)
                    ? JsxChildrenName(node) : null;
            var discriminantMembers = GetLayoutPropertiesOfType(contextualType).Where(s =>
                (s.Flags & SymbolFlags.Optional) != 0 && s.Name != childName &&
                node.Symbol()!.Members?.Get(s.Name) is null && IsDiscriminantProperty(contextualType, s.Name)).ToList();
            var discriminator = new ObjectLiteralDiscriminator(this, discriminantProperties, discriminantMembers);
            discriminated = DiscriminateTypeByDiscriminableItems(contextualType, discriminator);
        }
        discriminatedContextualTypes[key] = discriminated;
        return discriminated;
    }

    private Type? GetMatchingUnionConstituentForObjectLiteral(Type unionType, Node node)
    {
        var keyPropertyName = GetKeyPropertyName(unionType);
        if (!string.IsNullOrEmpty(keyPropertyName))
        {
            var propNode = (node.PropertiesList ?? []).FirstOrDefault(p =>
                p.Symbol() is { } symbol && p.Kind == Kind.PropertyAssignment && symbol.Name == keyPropertyName && IsPossiblyDiscriminantValue(p.Initializer()!));
            if (propNode is not null)
            {
                var propType = GetContextFreeTypeOfExpression(propNode.Initializer()!);
                return GetConstituentTypeForKeyType(unionType, propType);
            }
        }
        return null;
    }

    private static bool IsPossiblyDiscriminantValue(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.StringLiteral:
            case Kind.NumericLiteral:
            case Kind.BigIntLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
            case Kind.TemplateExpression:
            case Kind.TrueKeyword:
            case Kind.FalseKeyword:
            case Kind.NullKeyword:
            case Kind.Identifier:
            case Kind.UndefinedKeyword:
                return true;
            case Kind.PropertyAccessExpression:
            case Kind.ParenthesizedExpression:
                return IsPossiblyDiscriminantValue(node.Expression()!);
        }
        return false;
    }

    internal Type? InstantiateContextualType(Type? contextualType, Node node, ContextFlags contextFlags)
    {
        if (contextualType is not null && MaybeTypeOfKind(contextualType, TypeFlags.Instantiable))
        {
            var inferenceContext = GetInferenceContext(node);
            if (inferenceContext is not null)
            {
                if ((contextFlags & ContextFlags.Signature) != 0 && inferenceContext.Inferences.Any(HasInferenceCandidatesOrDefault))
                {
                    var t = InstantiateInstantiableTypes(contextualType, inferenceContext.NonFixingMapper);
                    if ((t.Flags & TypeFlags.AnyOrUnknown) == 0)
                        return t;
                }
                if (inferenceContext.ReturnMapper is not null)
                {
                    var t = InstantiateInstantiableTypes(contextualType, inferenceContext.ReturnMapper);
                    if ((t.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Never)) == 0)
                    {
                        if ((t.Flags & TypeFlags.Union) != 0 && t.Types().Contains(regularFalseType) && t.Types().Contains(regularTrueType))
                            return FilterType(t, u => u != regularFalseType && u != regularTrueType);
                        return t;
                    }
                }
            }
        }
        return contextualType;
    }

    private Type InstantiateInstantiableTypes(Type t, TypeMapper mapper)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Instantiable) != 0)
            return InstantiateType(t, mapper)!;
        if ((t.Flags & TypeFlags.Union) != 0)
            return GetUnionTypeEx([.. t.Types().Select(u => InstantiateInstantiableTypes(u, mapper))], UnionReduction.None, null, null);
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return GetIntersectionType([.. t.Types().Select(u => InstantiateInstantiableTypes(u, mapper))]);
        return t;
    }

    private void PushCachedContextualType(Node node) => PushContextualType(node, GetContextualType(node, ContextFlags.None), true);

    private void PushContextualType(Node node, Type? t, bool isCache) => contextualInfos.Add(new ContextualInfo(node, t, isCache));

    private void PopContextualType() => contextualInfos.RemoveAt(contextualInfos.Count - 1);

    // A member's type read from outside its object literal's check, as a language-service
    // query reads it (getTypeOfSymbol of the member), checks the member's initializer again.
    // Checking the literal from the top pushes each enclosing literal's contextual type as a
    // cache on the way down (pushCachedContextualType). Entered at the member, every contextual
    // type and const-context test inside the initializer instead walks out to the outermost
    // literal again, without the caches, so one query costs the square of the nesting depth
    // for every literal it holds. Push the same caches, outermost first, as that walk down
    // would have: each is the value getContextualType gives the literal at this point anyway.
    private T WithEnclosingLiteralContextualTypes<T>(Node member, Func<T> check)
    {
        var enclosing = new List<Node>();
        for (var node = member.Parent; node is not null; node = node.Parent)
        {
            if (node.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression)
                enclosing.Add(node);
            else if (node.Kind is not (Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment or
                Kind.SpreadAssignment or Kind.SpreadElement or Kind.ParenthesizedExpression))
                break;
        }
        var pushed = 0;
        for (var i = enclosing.Count - 1; i >= 0; i--)
        {
            if (FindContextualNode(enclosing[i], true) >= 0)
                continue;
            PushCachedContextualType(enclosing[i]);
            pushed++;
        }
        literalMemberRechecks++;
        var result = check();
        literalMemberRechecks--;
        for (; pushed > 0; pushed--)
            PopContextualType();
        return result;
    }

    private int literalMemberRechecks;

    // Checking a member's initializer again checks every literal nested in it, each member of
    // which getTypeOfSymbol would check again in turn when asked for its type: the query for
    // every member of a literal nested n deep costs n checks of it. Where the nested member is
    // checked in normal mode with only cached contextual types and no inference in force, its
    // type is the one getTypeOfSymbol computes for it in that same state (the computation and
    // its contextual types are the same), so it is kept as that symbol's type.
    private void KeepNestedMemberType(Symbol member, Node declaration, Type type, CheckMode checkMode)
    {
        if (literalMemberRechecks == 0 || checkMode != CheckMode.Normal || declaration.Kind != Kind.PropertyAssignment ||
            member.ValueDeclaration != declaration ||
            inferenceContextInfos.Count != 0 || contextualInfos.Exists(static info => !info.IsCache))
            return;
        ValueSymbolLinksOf(member).ResolvedType ??= type;
    }

    private int FindContextualNode(Node node, bool includeCaches)
    {
        for (var i = 0; i < contextualInfos.Count; i++)
        {
            var info = contextualInfos[i];
            if (node == info.Node && (includeCaches || !info.IsCache))
                return i;
        }
        return -1;
    }

    internal bool IsContextSensitive(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.FunctionExpression:
            case Kind.ArrowFunction:
            case Kind.MethodDeclaration:
            case Kind.FunctionDeclaration:
                return IsContextSensitiveFunctionLikeDeclaration(node);
            case Kind.JsxExpression or Kind.JsxSpreadAttribute:
                return node.Expression() is { } value && IsContextSensitive(value);
            case Kind.JsxAttribute:
                return node.Initializer() is { } initializer && IsContextSensitive(initializer);
            case Kind.JsxAttributes:
                return (node.PropertiesList ?? []).Any(IsContextSensitive) ||
                    node.Parent is { Kind: Kind.JsxOpeningElement, Parent.ElementsList: { } children } && children.Any(IsContextSensitive);
            case Kind.ObjectLiteralExpression:
                return (node.PropertiesList ?? []).Any(IsContextSensitive);
            case Kind.ArrayLiteralExpression:
                return (node.ElementsList ?? []).Any(IsContextSensitive);
            case Kind.ConditionalExpression:
                return IsContextSensitive(node.WhenTrueSlot!) || IsContextSensitive(node.WhenFalseSlot!);
            case Kind.BinaryExpression:
                return node.OperatorTokenSlot!.Kind is Kind.BarBarToken or Kind.QuestionQuestionToken &&
                    (IsContextSensitive(node.LeftSlot!) || IsContextSensitive(node.RightSlot!));
            case Kind.PropertyAssignment:
                return IsContextSensitive(node.Initializer()!);
            case Kind.ParenthesizedExpression:
                return IsContextSensitive(node.Expression()!);
            case Kind.YieldExpression:
                return node.Expression() is { } expression && IsContextSensitive(expression);
        }
        return false;
    }

    private bool IsContextSensitiveFunctionLikeDeclaration(Node node) =>
        HasContextSensitiveParameters(node) || HasContextSensitiveReturnExpression(node) || HasContextSensitiveYieldExpression(node);

    private bool HasContextSensitiveReturnExpression(Node node)
    {
        if (node.TypeParametersList is not null || node.Type() is not null)
            return false;
        var body = node.Body();
        if (body is null)
            return false;
        if (body.Kind != Kind.Block)
            return IsContextSensitive(body);
        return ForEachReturnStatement(body, statement => statement.Expression() is { } e && IsContextSensitive(e));
    }

    private bool HasContextSensitiveYieldExpression(Node node) =>
        (GetFunctionFlags(node) & FunctionFlags.Generator) != 0 && node.Body() is { } body && ForEachYieldExpression(body, IsContextSensitive);

    // ast.HasContextSensitiveParameters
    internal static bool HasContextSensitiveParameters(Node node)
    {
        if (node.TypeParametersList is null)
        {
            var parameters = node.Parameters();
            if (parameters.Any(p => p.Type() is null))
                return true;
            if (node.Kind != Kind.ArrowFunction)
            {
                var parameter = FirstOrNil(parameters);
                // A function only needs a contextual receiver when its
                // body (including nested arrows) actually refers to this.
                if (parameter is null || !IsThisParameter(parameter))
                    return (node.Flags & NodeFlags.ContainsThis) != 0;
            }
        }
        return false;
    }

    private void PushInferenceContext(Node node, InferenceContext? context) => inferenceContextInfos.Add((node, context));

    private void PopInferenceContext() => inferenceContextInfos.RemoveAt(inferenceContextInfos.Count - 1);

    internal InferenceContext? GetInferenceContext(Node node)
    {
        for (var i = inferenceContextInfos.Count - 1; i >= 0; i--)
        {
            if (IsNodeDescendantOf(node, inferenceContextInfos[i].Node))
                return inferenceContextInfos[i].Context;
        }
        return null;
    }

    internal Signature? GetContextualSignature(Node node)
    {
        var t = GetApparentTypeOfContextualType(node, ContextFlags.Signature);
        if (t is null)
            return null;
        if ((t.Flags & TypeFlags.Union) == 0)
            return GetContextualCallSignature(t, node);
        var signatureList = new List<Signature>();
        foreach (var current in t.Types())
        {
            var signature = GetContextualCallSignature(current, node);
            if (signature is not null)
            {
                if (signatureList.Count != 0 && CompareSignaturesIdentical(signatureList[0], signature, false, true, true, CompareTypesIdentical) == Ternary.False)
                    return null;
                signatureList.Add(signature);
            }
        }
        return signatureList.Count switch
        {
            0 => null,
            1 => signatureList[0],
            _ => CreateUnionSignature(signatureList[0], signatureList),
        };
    }

    private Signature? GetContextualCallSignature(Type t, Node node)
    {
        var signatures = GetSignaturesOfType(t, SignatureKind.Call);
        var applicableByArity = signatures.Where(s => !IsAritySmaller(s, node)).ToList();
        if (applicableByArity.Count == 1)
            return applicableByArity[0];
        return GetIntersectedSignatures(applicableByArity);
    }

    private Signature? GetIntersectedSignatures(List<Signature> signatures)
    {
        if (!noImplicitAny)
            return null;
        Signature? combined = null;
        foreach (var sig in signatures)
        {
            if (combined == sig || combined is null)
                combined = sig;
            else if (CompareTypeParametersIdentical(combined.TypeParameters, sig.TypeParameters))
                combined = CombineUnionOrIntersectionMemberSignatures(combined, sig, false);
            else
                return null;
        }
        return combined;
    }

    private bool IsAritySmaller(Signature signature, Node target)
    {
        var parameters = target.Parameters();
        var targetParameterCount = 0;
        while (targetParameterCount < parameters.Count)
        {
            var param = parameters[targetParameterCount];
            if (param.Initializer() is not null || param.QuestionTokenSlot is not null || param.DotDotDotTokenSlot is not null)
                break;
            targetParameterCount++;
        }
        if (parameters.Count != 0 && IsThisParameter(parameters[0]))
            targetParameterCount--;
        return !HasEffectiveRestParameter(signature) && GetParameterCount(signature) < targetParameterCount;
    }

    internal Type? GetContextualThisParameterType(Node fn)
    {
        if (IsArrowFunction(fn))
            return null;
        if (IsContextSensitiveFunctionOrObjectLiteralMethod(fn))
        {
            var contextualSignature = GetContextualSignature(fn);
            if (contextualSignature?.ThisParameter is { } thisParameter)
                return GetTypeOfSymbol(thisParameter);
        }
        if (noImplicitThis)
        {
            var containingLiteral = GetContainingObjectLiteral(fn);
            if (containingLiteral is not null)
            {
                var contextualType = GetApparentTypeOfContextualType(containingLiteral, ContextFlags.None);
                var thisType = GetThisTypeOfObjectLiteralFromContextualType(containingLiteral, contextualType);
                if (thisType is not null)
                {
                    var context = GetInferenceContext(containingLiteral);
                    return context is not null ? InstantiateType(thisType, GetMapperFromContext(context)) : thisType;
                }
                return GetWidenedType(contextualType is not null ? GetNonNullableType(contextualType) : CheckExpressionCached(containingLiteral));
            }
            var parent = WalkUpParenthesizedExpressions(fn.Parent!);
            if (IsAssignmentExpression(parent, false))
            {
                var target = parent.LeftSlot!;
                if (IsAccessExpression(target))
                    return GetWidenedType(CheckExpressionCached(target.Expression()!));
            }
        }
        return null;
    }

    private static Node? GetContainingObjectLiteral(Node f)
    {
        if (f.Kind is Kind.MethodDeclaration or Kind.GetAccessor or Kind.SetAccessor && f.Parent?.Kind == Kind.ObjectLiteralExpression)
            return f.Parent;
        if (f.Kind == Kind.FunctionExpression && f.Parent?.Kind == Kind.PropertyAssignment)
            return f.Parent.Parent;
        return null;
    }

    private Type? GetThisTypeOfObjectLiteralFromContextualType(Node containingLiteral, Type? contextualType)
    {
        var literal = containingLiteral;
        var t = contextualType;
        while (t is not null)
        {
            var thisType = GetThisTypeFromContextualType(t);
            if (thisType is not null)
                return thisType;
            if (literal.Parent!.Kind != Kind.PropertyAssignment)
                break;
            literal = literal.Parent.Parent!;
            t = GetApparentTypeOfContextualType(literal, ContextFlags.None);
        }
        return null;
    }

    private Type? GetThisTypeFromContextualType(Type t) =>
        MapType(t, u =>
        {
            if ((u.Flags & TypeFlags.Intersection) != 0)
            {
                foreach (var v in u.Types())
                {
                    if (GetThisTypeArgument(v) is { } typeArg)
                        return typeArg;
                }
                return null;
            }
            return GetThisTypeArgument(u);
        });

    private Type? GetThisTypeArgument(Type t) =>
        (t.ObjectFlags & ObjectFlags.Reference) != 0 && t.AsTypeReference()!.TargetType == globalThisType ? GetTypeArguments(t)[0] : null;
}
