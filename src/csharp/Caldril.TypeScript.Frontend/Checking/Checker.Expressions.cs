// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getTypeOfExpression, getQuickTypeOfExpression, getReturnTypeOfSingleNonGenericSignature,
// getReturnTypeOfSingleNonGenericSignatureOfCallChain, checkNonNullExpression, checkNonNullType,
// checkNonNullTypeWithReporter (the type path), checkExpressionWithContextualType, getContextNode,
// checkExpressionCached, checkExpressionCachedEx, getContextFreeTypeOfExpression,
// checkExpression, checkExpressionEx, checkConstEnumAccess, checkExpressionWorker, checkTemplateExpression,
// isTemplateLiteralContext, isTemplateLiteralContextualType, checkRegularExpressionLiteral,
// checkArrayLiteral, createArrayLiteralType, isSpreadIntoCallOrNew, checkQualifiedName,
// checkIndexedAccess, checkElementAccessChain, checkElementAccessExpression,
// isForInVariableForNumericPropertyNames, getForInVariableSymbol, hasNumericPropertyNames,
// checkIndexedAccessIndexType, getConstituentProperty, checkIdentifier, isSameScopedBindingElement,
// removeOptionalityFromDeclaredType, parameterInitializerContainsUndefined,
// isInAmbientOrTypeNode, checkPropertyAccessExpression, checkPropertyAccessChain,
// checkPropertyAccessExpressionOrQualifiedName (the type path), getFlowTypeOfAccessExpression,
// getControlFlowContainer, getFlowTypeOfProperty, isMethodAccessForCall,
// lookupSymbolForPrivateIdentifierDeclaration, getPrivateIdentifierPropertyOfType,
// checkDeleteExpression, checkVoidExpression, checkAwaitExpression, checkPrefixUnaryExpression,
// checkPostfixUnaryExpression, getUnaryResultType, checkConditionalExpression,
// checkTruthinessExpression, checkSpreadExpression, checkThisExpression, tryGetThisTypeAt,
// tryGetThisTypeAtEx, isInParameterInitializerBeforeContainingFunction,
// checkSuperExpression, isInConstructorArgumentInitializer, utilities.go: getSuperContainer,
// checkAssertion, checkBinaryExpression, checkBinaryLikeExpression (the type path),
// checkObjectLiteral, checkSpreadPropOverrides, getSpreadType, getIndexInfoWithReadonly, isValidSpreadType,
// getUnionIndexInfos, isNonGenericObjectType, tryMergeUnionOfObjectTypeAndEmptyObject,
// isSpreadableProperty, getSpreadSymbol, isEmptyObjectTypeOrSpreadsIntoEmptyObject,
// hasDefaultValue, isConstContext, checkPropertyAssignment, checkShorthandPropertyAssignment,
// checkObjectLiteralMethod, checkExpressionForMutableLocation, getResolvedSymbol,
// getResolvedSymbolOrNil, checkFunctionExpressionOrObjectLiteralMethod,
// contextuallyCheckFunctionExpressionOrObjectLiteralMethod, assignContextualParameterTypes,
// assignNonContextualParameterTypes, assignParameterType, assignBindingElementTypes,
// checkNewTargetMetaProperty, getGlobalImportMetaExpressionType, getApplicableIndexSymbol,
// jsx.go: getIntrinsicTagSymbol (the named property and index signature lookups),
// ast/utilities.go: IsNameOfHeritageClauseTypeReference,
// getTypeOfNode, getSymbolAtLocation (the identifier, property access, this and literal cases),
// getRegularTypeOfExpression, isPropertyAccessibility-free getConstituentProperty.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Flow narrowing (GetFlowTypeOfReference) is in Checker.Flow.cs. Private-name brand
// checks and the deprecation suggestions are not translated. checkObjectLiteral keeps a nested
// member's type for its symbol (KeepNestedMemberType).

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal enum AssignmentKind
{
    None,
    Definite,
    Compound,
}

internal sealed partial class Checker
{
    private LinkTable<Type>? flowTypeCache;
    private readonly Dictionary<Node, (Type Type, bool IsSpread, Node? TupleNameSource)> syntheticExpressions = [];

    public Type GetTypeOfExpression(Node node)
    {
        var quickType = GetQuickTypeOfExpression(node);
        if (quickType is not null)
            return quickType;
        if (flowTypeCache?.Get(node.Id) is { } cachedType)
            return cachedType;
        var startInvocationCount = flowInvocationCount;
        var t = CheckExpressionEx(node, CheckMode.TypeOnly);
        // If control flow analysis was required to determine the type, it is worth caching.
        if (flowInvocationCount != startInvocationCount)
        {
            (flowTypeCache ??= new()).Set(node.Id, t);
        }
        return t;
    }

    private Type? GetQuickTypeOfExpression(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var expr = SkipParentheses(node);
        if (expr.Kind == Kind.AwaitExpression)
        {
            var t = GetQuickTypeOfExpression(expr.Expression()!);
            return t is not null ? GetAwaitedType(t) : null;
        }
        if (IsCallExpression(expr) && expr.Expression()!.Kind != Kind.SuperKeyword && !IsSymbolOrSymbolForCall(expr))
        {
            if ((expr.Flags & NodeFlags.OptionalChain) != 0)
                return GetReturnTypeOfSingleNonGenericSignatureOfCallChain(expr);
            return GetReturnTypeOfSingleNonGenericSignature(CheckNonNullExpression(expr.Expression()!), SignatureKind.Call);
        }
        if (expr.Kind == Kind.NewExpression)
            return GetReturnTypeOfSingleNonGenericSignature(CheckNonNullExpression(expr.Expression()!), SignatureKind.Construct);
        if (IsAssertionExpression(expr) && !IsConstTypeReference(expr.Type()!))
            return GetTypeFromTypeNode(expr.Type()!);
        if (IsLiteralExpressionKind(node.Kind) || node.Kind is Kind.TrueKeyword or Kind.FalseKeyword)
            return CheckExpression(node);
        return null;
    }

    private Type? GetReturnTypeOfSingleNonGenericSignature(Type funcType, SignatureKind kind)
    {
        var signature = GetSingleSignature(funcType, kind, true);
        return signature is not null && signature.TypeParameters is not { Count: > 0 } ? GetReturnTypeOfSignature(signature) : null;
    }

    private Type? GetReturnTypeOfSingleNonGenericSignatureOfCallChain(Node expr)
    {
        var funcType = CheckExpression(expr.Expression()!);
        var nonOptionalType = GetOptionalExpressionType(funcType, expr.Expression()!);
        var returnType = GetReturnTypeOfSingleNonGenericSignature(funcType, SignatureKind.Call);
        return returnType is not null ? PropagateOptionalTypeMarker(returnType, expr, nonOptionalType != funcType) : null;
    }

    internal Type CheckNonNullExpression(Node node) => CheckNonNullType(CheckExpression(node), node);

    internal Type CheckNonNullType(Type t, Node node) => CheckNonNullTypeWithReporter(t, node, ReportObjectPossiblyNullOrUndefinedError);

    internal Type CheckExpressionWithContextualType(Node node, Type contextualType, InferenceContext? inferenceContext, CheckMode checkMode)
    {
        // A JSX component's props include both attributes and its children.
        // The latter are siblings of the opening tag, outside the attributes.
        var contextNode = node is { Kind: Kind.JsxAttributes, Parent.Kind: Kind.JsxOpeningElement }
            ? node.Parent.Parent! : node;
        PushContextualType(contextNode, contextualType, false);
        PushInferenceContext(contextNode, inferenceContext);
        var t = CheckExpressionEx(node, checkMode | CheckMode.Contextual | (inferenceContext is not null ? CheckMode.Inferential : 0));
        // In CheckMode.Inferential we collect intra-expression inference sites to process before fixing any type
        // parameters. This information is no longer needed after the call to checkExpression.
        if (inferenceContext is not null && inferenceContext.IntraExpressionInferenceSites is not null)
            inferenceContext.IntraExpressionInferenceSites = null;
        if (MaybeTypeOfKind(t, TypeFlags.Literal) && IsLiteralOfContextualType(t, InstantiateContextualType(contextualType, node, ContextFlags.None)))
            t = GetRegularTypeOfLiteralType(t);
        PopInferenceContext();
        PopContextualType();
        return t;
    }

    internal Type CheckExpressionCached(Node node) => CheckExpressionCachedEx(node, CheckMode.Normal);

    internal Type CheckExpressionCachedEx(Node node, CheckMode checkMode)
    {
        if (checkMode != CheckMode.Normal || readsAsNarrowed)   // Profile/Checker.HeldReads.cs
            return CheckExpressionEx(node, checkMode);
        var links = TypeNodeLinksOf(node);
        if (links.ResolvedType is null)
        {
            // When computing a type that we're going to cache, we need to ignore any ongoing control flow
            // analysis because variables may have transient types in indeterminable states. Moving flowLoopStart
            // to the top of the stack ensures all transient types are computed from a known point.
            var saveFlowLoopStack = flowLoopStack;
            var saveFlowTypeCache = flowTypeCache;
            flowLoopStack = [];
            flowTypeCache = null;
            links.ResolvedType = CheckExpressionEx(node, checkMode);
            flowTypeCache = saveFlowTypeCache;
            flowLoopStack = saveFlowLoopStack;
        }
        return links.ResolvedType;
    }

    private Type GetContextFreeTypeOfExpression(Node node)
    {
        if (contextFreeTypes.TryGetValue(node, out var cached))
            return cached;
        PushContextualType(node, AnyType, false);
        var t = CheckExpressionEx(node, CheckMode.SkipContextSensitive);
        contextFreeTypes[node] = t;
        PopContextualType();
        return t;
    }

    public Type CheckExpression(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return CheckExpressionEx(node, CheckMode.Normal);
    }

    internal Type CheckExpressionEx(Node node, CheckMode checkMode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        ThrowIfCancellationRequested();
        if (carries && supposedReads.TryGetValue(node, out var supposed))   // Profile/Checker.CarriedReads.cs
            return supposed;
        var saveCurrentNode = currentNode;
        currentNode = node;
        instantiationCount = 0;
        // Caldril: what a test compares with is not itself being narrowed.
        var outerNarrows = narrowsReference;
        narrowsReference = false;
        var uninstantiatedType = CheckExpressionWorker(node, checkMode);
        narrowsReference = outerNarrows;
        var t = InstantiateTypeWithSingleGenericCallSignature(node, uninstantiatedType, checkMode);
        if (IsConstEnumObjectType(t))
            CheckConstEnumAccess(node, t);
        currentNode = saveCurrentNode;
        return t;
    }

    // checkPrivateIdentifierExpression: `#x` as an operand must be the left side of
    // `#x in o`. It resolves the name in the enclosing classes (getSymbolForPrivateIdentifierExpression),
    // which checkInExpression reads to report a name no enclosing class declares.
    // The private name itself has type any. The complete membership test is boolean.
    private Type CheckPrivateIdentifierExpression(Node node)
    {
        if (GetContainingClass(node) is null)
            GrammarErrorOnNode(node, Diagnostic.Private_identifiers_are_not_allowed_outside_class_bodies);
        else if (node.Parent?.Kind != Kind.ForInStatement && !IsExpressionNode(node))
            GrammarErrorOnNode(node, Diagnostic.InvalidPrivateIdentifierContext);
        else if (GetSymbolForPrivateIdentifierExpression(node) is { } symbol)
            MarkPropertyAsReferenced(symbol);
        return AnyType;
    }

    private Type CheckExpressionWorker(Node node, CheckMode checkMode)
    {
        switch (node.Kind)
        {
            case Kind.Identifier:
                return CheckIdentifier(node, checkMode);
            case Kind.PrivateIdentifier:
                return CheckPrivateIdentifierExpression(node);
            case Kind.ThisKeyword:
                return CheckThisExpression(node);
            case Kind.SuperKeyword:
                return CheckSuperExpression(node);
            case Kind.NullKeyword:
                return nullWideningType;
            case Kind.StringLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
                return GetFreshTypeOfLiteralType(GetStringLiteralType(node.Text));
            case Kind.NumericLiteral:
                return GetFreshTypeOfLiteralType(GetNumberLiteralType(JsNumber.FromString(node.Text)));
            case Kind.BigIntLiteral:
                CheckGrammarBigIntLiteral(node);
                return GetFreshTypeOfLiteralType(GetBigIntLiteralType(JsNumber.ParsePseudoBigInt(node.Text, false)));
            case Kind.TrueKeyword:
                return trueType;
            case Kind.FalseKeyword:
                return falseType;
            case Kind.TemplateExpression:
                return CheckTemplateExpression(node);
            case Kind.RegularExpressionLiteral:
                return CheckRegularExpressionLiteral(node);
            case Kind.ArrayLiteralExpression:
                return CheckArrayLiteral(node, checkMode);
            case Kind.JsxFragment:
                return CheckJsxFragment(node);
            case Kind.JsxElement or Kind.JsxSelfClosingElement:
                CheckNodeDeferred(node);
                return GetJsxType("Element", node) ?? ErrorType;
            case Kind.JsxExpression:
                return CheckJsxExpression(node, checkMode);
            case Kind.JsxText:
                return StringType;
            case Kind.JsxAttributes:
                return CheckJsxAttributes(node, checkMode);
            case Kind.ObjectLiteralExpression:
                return CheckObjectLiteral(node, checkMode);
            case Kind.PropertyAccessExpression:
                return CheckPropertyAccessExpression(node, checkMode, false);
            case Kind.QualifiedName:
                return CheckQualifiedName(node, checkMode);
            case Kind.ElementAccessExpression:
                return CheckIndexedAccess(node, checkMode);
            case Kind.CallExpression when IsImportCall(node):
                return CheckImportCallExpression(node);
            case Kind.CallExpression:
            case Kind.NewExpression:
                return CheckCallExpression(node, checkMode);
            case Kind.TaggedTemplateExpression:
                return CheckTaggedTemplateExpression(node);
            case Kind.ParenthesizedExpression:
                return CheckExpressionEx(node.Expression()!, checkMode);
            case Kind.ClassExpression:
                return CheckClassExpression(node);
            case Kind.FunctionExpression:
            case Kind.ArrowFunction:
                return CheckFunctionExpressionOrObjectLiteralMethod(node, checkMode);
            case Kind.TypeAssertionExpression:
            case Kind.AsExpression:
                return CheckAssertion(node, checkMode);
            case Kind.TypeOfExpression:
                CheckExpression(node.Expression()!);
                return typeofType;
            case Kind.NonNullExpression:
                return CheckNonNullAssertion(node);
            case Kind.ExpressionWithTypeArguments:
                return CheckExpressionWithTypeArguments(node);
            case Kind.SatisfiesExpression:
                return CheckSatisfiesExpression(node);
            case Kind.MetaProperty:
                if (node.OperatorKind == Kind.ImportKeyword)
                    return CheckImportMetaProperty(node);
                if (node.Name() is { Text: not "target" } metaName)
                    GrammarErrorOnNode(metaName, Diagnostic.InvalidMetaProperty, metaName.Text, "new", "target");
                return CheckNewTargetMetaProperty(node);
            case Kind.DeleteExpression:
                return CheckDeleteExpression(node);
            case Kind.VoidExpression:
                CheckExpression(node.Expression()!);
                return undefinedWideningType;
            case Kind.AwaitExpression:
                return CheckAwaitExpression(node);
            case Kind.PrefixUnaryExpression:
                return CheckPrefixUnaryExpression(node);
            case Kind.PostfixUnaryExpression:
                return CheckPostfixUnaryExpression(node);
            case Kind.BinaryExpression:
                return CheckBinaryExpression(node, checkMode);
            case Kind.ConditionalExpression:
                return CheckConditionalExpression(node, checkMode);
            case Kind.SpreadElement:
                return CheckSpreadExpression(node, checkMode);
            case Kind.OmittedExpression:
                return undefinedWideningType;
            case Kind.YieldExpression:
                return CheckYieldExpression(node);
            case Kind.TemplateStringsArgument:
                return getGlobalTemplateStringsArrayType();
            case Kind.SyntheticExpression:
                // 03-profile.md section 4: upstream checkSyntheticExpression checks
                // the element contributed by a rest tuple spread at an argument position.
                if (!syntheticExpressions.TryGetValue(node, out var synthetic))
                    return ErrorType;
                return synthetic.IsSpread ? GetIndexedAccessType(synthetic.Type, NumberType) : synthetic.Type;
        }
        return ErrorType;
    }

    private Type CheckTemplateExpression(Node node)
    {
        var spans = GetTemplateSpans(node);
        var texts = new List<string> { GetTemplateHeadText(node) };
        var types = new List<Type>();
        foreach (var span in spans)
        {
            var t = CheckExpression(span.Expression()!);
            // A tag receives the value itself. Only an untagged template coerces it.
            if (node.Parent?.TemplateSlotNode != node && MaybeTypeOfKindConsideringBaseConstraint(t, TypeFlags.ESSymbolLike))
                Error(span.Expression()!, Diagnostic.Implicit_conversion_of_a_symbol_to_a_string_will_fail_at_runtime_Consider_wrapping_this_expression_in_String);
            texts.Add(GetTemplateSpanLiteralText(span));
            types.Add(IsTypeAssignableTo(t, templateConstraintType) ? t : StringType);
        }
        var evaluated = node.Parent?.Kind != Kind.TaggedTemplateExpression ? Evaluate(node, node).Value : null;
        if (evaluated is string text)
            return GetFreshTypeOfLiteralType(GetStringLiteralType(text));
        if (IsConstContext(node) || IsTemplateLiteralContext(node) || SomeType(GetContextualType(node, ContextFlags.None) ?? UnknownType, IsTemplateLiteralContextualType))
            return GetTemplateLiteralType(texts, types);
        return StringType;
    }

    private static bool IsTemplateLiteralContext(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parent = node.Parent!;
        return IsParenthesizedExpression(parent) && IsTemplateLiteralContext(parent) || IsElementAccessExpression(parent) && parent.ArgumentExpression() == node;
    }

    private bool IsTemplateLiteralContextualType(Type t) =>
        (t.Flags & (TypeFlags.StringLiteral | TypeFlags.TemplateLiteral)) != 0 ||
        (t.Flags & TypeFlags.InstantiableNonPrimitive) != 0 && MaybeTypeOfKind(GetBaseConstraintOfType(t) ?? UnknownType, TypeFlags.StringLike);

    private Type CheckArrayLiteral(Node node, CheckMode checkMode)
    {
        var elements = node.ElementsList ?? [];
        var elementTypes = new List<Type>(elements.Count);
        var elementInfos = new List<TupleElementInfo>(elements.Count);
        PushCachedContextualType(node);
        var inDestructuringPattern = IsAssignmentTarget(node);
        var inConstContext = IsConstContext(node);
        var contextualType = GetApparentTypeOfContextualType(node, ContextFlags.None);
        var inTupleContext = IsSpreadIntoCallOrNew(node) || contextualType is not null && SomeType(contextualType, t =>
            IsTupleLikeType(t) || IsGenericMappedType(t) && t.AsMappedType().NameType is null && GetHomomorphicTypeVariable(t.AsMappedType().TargetType ?? t) is not null);
        var hasOmittedExpression = false;
        foreach (var e in elements)
        {
            if (e.Kind == Kind.SpreadElement)
            {
                var spreadType = CheckExpressionEx(e.Expression()!, checkMode);
                if (IsArrayLikeType(spreadType))
                {
                    elementTypes.Add(spreadType);
                    elementInfos.Add(new TupleElementInfo(ElementFlags.Variadic, null));
                }
                else if (inDestructuringPattern)
                {
                    var restElementType = GetIndexTypeOfType(spreadType, NumberType) ?? GetIteratedTypeOrElementType(IterationUse.Destructuring, spreadType, UndefinedType, null, false) ?? UnknownType;
                    elementTypes.Add(restElementType);
                    elementInfos.Add(new TupleElementInfo(ElementFlags.Rest, null));
                }
                else
                {
                    elementTypes.Add(CheckIteratedTypeOrElementType(IterationUse.Spread, spreadType, UndefinedType, e.Expression()));
                    elementInfos.Add(new TupleElementInfo(ElementFlags.Rest, null));
                }
            }
            else if (exactOptionalPropertyTypes && e.Kind == Kind.OmittedExpression)
            {
                hasOmittedExpression = true;
                elementTypes.Add(undefinedOrMissingType);
                elementInfos.Add(new TupleElementInfo(ElementFlags.Optional, null));
            }
            else
            {
                var t = CheckExpressionForMutableLocation(e, checkMode);
                elementTypes.Add(AddOptionalityEx(t, true, hasOmittedExpression));
                elementInfos.Add(new TupleElementInfo(hasOmittedExpression ? ElementFlags.Optional : ElementFlags.Required, null));
                if (inTupleContext && (checkMode & CheckMode.Inferential) != 0 && (checkMode & CheckMode.SkipContextSensitive) == 0 && IsContextSensitive(e))
                {
                    var inferenceContext = GetInferenceContext(node);
                    // In CheckMode.Inferential we should always have an inference context
                    AddIntraExpressionInferenceSite(inferenceContext!, e, t);
                }
            }
        }
        PopContextualType();
        if (inDestructuringPattern)
            return CreateTupleTypeEx(elementTypes, elementInfos, false);
        if ((checkMode & CheckMode.ForceTuple) != 0 || inConstContext || inTupleContext)
            return CreateArrayLiteralType(CreateTupleTypeEx(elementTypes, elementInfos, inConstContext && !(contextualType is not null && SomeType(contextualType, IsMutableArrayLikeType))));
        Type elementType;
        if (elementTypes.Count != 0)
        {
            for (var i = 0; i < elementTypes.Count; i++)
            {
                if ((elementInfos[i].Flags & ElementFlags.Variadic) != 0)
                    elementTypes[i] = GetIndexedAccessTypeOrUndefined(elementTypes[i], NumberType, AccessFlags.None, null, null) ?? AnyType;
            }
            elementType = GetUnionTypeEx(elementTypes, UnionReduction.Subtype, null, null);
        }
        else
        {
            elementType = strictNullChecks ? implicitNeverType : undefinedWideningType;
        }
        return CreateArrayLiteralType(CreateArrayTypeEx(elementType, inConstContext));
    }

    private Type CreateArrayLiteralType(Type t)
    {
        if ((t.ObjectFlags & ObjectFlags.Reference) == 0)
            return t;
        var key = (CachedTypeKind.ArrayLiteralType, t.Id);
        if (cachedTypes.TryGetValue(key, out var cached))
            return cached;
        var literalType = CloneTypeReference(t);
        literalType.ObjectFlags |= ObjectFlags.ArrayLiteral | ObjectFlags.ContainsObjectOrArrayLiteral;
        cachedTypes[key] = literalType;
        return literalType;
    }

    private static bool IsSpreadIntoCallOrNew(Node node)
    {
        var parent = WalkUpParenthesizedExpressions(node.Parent!);
        return parent.Kind == Kind.SpreadElement && parent.Parent?.Kind is Kind.CallExpression or Kind.NewExpression;
    }

    private Type CheckQualifiedName(Node node, CheckMode checkMode)
    {
        var left = node.LeftSlot!;
        var leftType = IsPartOfTypeQuery(node) && left.Kind == Kind.Identifier && left.Text == "this"
            ? CheckNonNullType(CheckThisExpression(left), left)
            : CheckNonNullExpression(left);
        return CheckPropertyAccessExpressionOrQualifiedName(node, left, leftType, node.RightSlot!, checkMode, false);
    }

    private Type CheckIndexedAccess(Node node, CheckMode checkMode)
    {
        if ((node.Flags & NodeFlags.OptionalChain) != 0)
        {
            var exprType = CheckExpression(node.Expression()!);
            var nonOptionalType = GetOptionalExpressionType(exprType, node.Expression()!);
            return PropagateOptionalTypeMarker(CheckElementAccessExpression(node, CheckNonNullType(nonOptionalType, node.Expression()!), checkMode), node, nonOptionalType != exprType);
        }
        return CheckElementAccessExpression(node, CheckNonNullExpression(node.Expression()!), checkMode);
    }

    private Type CheckElementAccessExpression(Node node, Type exprType, CheckMode checkMode)
    {
        var objectType = exprType;
        if (GetAssignmentTargetKind(node) != AssignmentKind.None || IsMethodAccessForCall(node))
            objectType = GetWidenedType(objectType);
        var indexExpression = node.ArgumentExpression()!;
        var indexType = CheckExpression(indexExpression);
        if (IsErrorType(objectType) || objectType == silentNeverType)
            return objectType;
        if (IsConstEnumObjectType(objectType) && !IsStringLiteralLike(indexExpression))
        {
            Error(indexExpression, Diagnostic.A_const_enum_member_can_only_be_accessed_using_a_string_literal);
            return ErrorType;
        }
        var effectiveIndexType = IsForInVariableForNumericPropertyNames(indexExpression) ? NumberType : indexType;
        var assignmentTargetKind = GetAssignmentTargetKind(node);
        var accessFlags = assignmentTargetKind == AssignmentKind.None
            ? AccessFlags.ExpressionPosition
            : AccessFlags.Writing | (assignmentTargetKind == AssignmentKind.Compound ? AccessFlags.ExpressionPosition : 0) |
              (IsGenericObjectType(objectType) && !IsThisTypeParameter(objectType) ? AccessFlags.NoIndexSignatures : 0);
        var indexedAccessType = GetIndexedAccessTypeOrUndefined(objectType, effectiveIndexType, accessFlags, node, null) ?? ErrorType;
        return CheckIndexedAccessIndexType(GetFlowTypeOfAccessExpression(node, GetResolvedSymbolOrNil(node), indexedAccessType, indexExpression, checkMode), node);
    }

    private bool IsForInVariableForNumericPropertyNames(Node expr)
    {
        var e = SkipParentheses(expr);
        if (IsIdentifier(e))
        {
            var symbol = GetResolvedSymbol(e);
            if ((symbol.Flags & SymbolFlags.Variable) != 0)
            {
                var child = expr;
                var node = expr.Parent;
                while (node is not null)
                {
                    if (node.Kind == Kind.ForInStatement && child == node.StatementSlot && GetForInVariableSymbol(node) == symbol &&
                        HasNumericPropertyNames(GetTypeOfExpression(node.Expression()!)))
                        return true;
                    child = node;
                    node = node.Parent;
                }
            }
        }
        return false;
    }

    private Symbol? GetForInVariableSymbol(Node node)
    {
        var initializer = node.InitializerSlot;
        if (initializer?.Kind == Kind.VariableDeclarationList)
        {
            var declarations = initializer.DeclarationsList ?? [];
            if (declarations.Count > 0 && !IsBindingPattern(declarations[0].Name()))
                return GetSymbolOfDeclaration(declarations[0]);
        }
        else if (initializer is not null && IsIdentifier(initializer))
        {
            return GetResolvedSymbol(initializer);
        }
        return null;
    }

    private bool HasNumericPropertyNames(Type t) => GetIndexInfosOfType(t).Count == 1 && GetIndexInfoOfType(t, NumberType) is not null;

    private Type CheckIndexedAccessIndexType(Type t, Node accessNode)
    {
        if ((t.Flags & TypeFlags.IndexedAccess) == 0)
            return t;
        var objectType = t.AsIndexedAccessType().ObjectType;
        var indexType = t.AsIndexedAccessType().IndexType;
        var hasNumberIndexInfo = GetIndexInfoOfType(objectType, NumberType) is not null;
        if (EveryType(indexType, u => IsTypeAssignableTo(u, GetIndexTypeEx(objectType, IndexFlags.None)) || hasNumberIndexInfo && IsApplicableIndexType(u, NumberType)))
        {
            if (accessNode.Kind == Kind.ElementAccessExpression && IsAssignmentTarget(accessNode) &&
                (objectType.ObjectFlags & ObjectFlags.Mapped) != 0 &&
                (GetMappedTypeModifiers(objectType) & MappedTypeModifiers.IncludeReadonly) != 0)
                Error(accessNode, Diagnostic.Index_signature_in_type_0_only_permits_reading, TypeToString(objectType));
            return t;
        }
        if (IsGenericObjectType(objectType))
        {
            var name = GetPropertyNameFromIndex(indexType, accessNode);
            if (name != InternalSymbolName.Missing && GetConstituentProperty(objectType, name) is { } prop &&
                (GetDeclarationModifierFlagsFromSymbol(prop) & ModifierFlags.NonPublicAccessibilityModifier) != 0)
            {
                Error(accessNode, Diagnostic.Private_or_protected_member_0_cannot_be_accessed_on_a_type_parameter, name);
                return ErrorType;
            }
        }
        Error(accessNode, Diagnostic.Type_0_cannot_be_used_to_index_type_1, TypeToString(indexType), TypeToString(objectType));
        return ErrorType;
    }

    private Symbol? GetConstituentProperty(Type objectType, string name)
    {
        foreach (var constituent in GetApparentType(objectType).Distributed())
            if (GetPropertyOfType(constituent, name) is { } property)
                return property;
        return null;
    }

    private Type CheckIdentifier(Node node, CheckMode checkMode)
    {
        if (IsThisInTypeQuery(node))
            return CheckThisExpression(node);
        var symbol = GetResolvedSymbol(node);
        if (symbol == unknownSymbol)
            return ErrorType;
        if (symbol == argumentsSymbol)
        {
            if (IsInPropertyInitializerOrClassStaticBlock(node, true))
            {
                Error(node, Diagnostic.X_arguments_cannot_be_referenced_in_property_initializers_or_class_static_initialization_blocks);
                return ErrorType;
            }
            return GetTypeOfSymbol(symbol);
        }
        var localOrExportSymbol = GetExportSymbolOfValueSymbolIfExported(symbol)!;
        var declaration = localOrExportSymbol.ValueDeclaration;
        var immediateDeclaration = declaration;
        if (declaration is not null && declaration.Kind == Kind.BindingElement && contextualBindingPatterns.Contains(declaration.Parent!) &&
            FindAncestor(node, parent => parent == declaration.Parent) is not null)
            return nonInferrableAnyType;
        var t = GetNarrowedTypeOfSymbol(localOrExportSymbol, node);
        var assignmentKind = GetAssignmentTargetKind(node);
        if (assignmentKind != AssignmentKind.None && ReportInvalidIdentifierAssignment(node, symbol, localOrExportSymbol))
            return ErrorType;
        var isAlias = (localOrExportSymbol.Flags & SymbolFlags.Alias) != 0;
        if ((localOrExportSymbol.Flags & SymbolFlags.Variable) != 0)
        {
            if (assignmentKind == AssignmentKind.Definite)
                return IsInCompoundLikeAssignment(node) ? GetBaseTypeOfLiteralType(t) : t;
        }
        else if (isAlias)
        {
            declaration = GetDeclarationOfAliasSymbol(symbol);
        }
        else
        {
            return t;
        }
        if (declaration is null)
            return t;
        t = GetNarrowableTypeForReference(t, node, checkMode);
        var isParameter = GetRootDeclaration(declaration).Kind == Kind.Parameter;
        var declarationContainer = GetControlFlowContainer(declaration);
        var flowContainer = GetControlFlowContainer(node);
        var isOuterVariable = flowContainer != declarationContainer;
        var isSpreadDestructuringAssignmentTarget = node.Parent?.Parent is not null && node.Parent.Kind == Kind.SpreadAssignment && IsDestructuringAssignmentTarget(node.Parent.Parent);
        var typeIsAutomatic = t == autoType || t == autoArrayType;
        var isAutomaticTypeInNonNull = typeIsAutomatic && node.Parent!.Kind == Kind.NonNullExpression;
        // When the control flow originates in a function expression, arrow function, method, or accessor, and
        // we are referencing a closed-over const variable or parameter or mutable local variable past its last
        // assignment, we extend the origin of the control flow analysis to include the immediately enclosing
        // control flow container.
        while (flowContainer != declarationContainer &&
            (IsFunctionExpressionOrArrowFunction(flowContainer) || IsObjectLiteralOrClassExpressionMethodOrAccessor(flowContainer!)) &&
            (IsConstantVariable(localOrExportSymbol) && t != autoArrayType || IsParameterOrMutableLocalVariable(localOrExportSymbol) && IsPastLastAssignment(localOrExportSymbol, node)))
            flowContainer = GetControlFlowContainer(flowContainer!);
        var isNeverInitialized = immediateDeclaration is not null && IsVariableDeclaration(immediateDeclaration) &&
            immediateDeclaration.Parent?.Parent?.Kind is not (Kind.ForInStatement or Kind.ForOfStatement) &&
            immediateDeclaration.Initializer() is null && immediateDeclaration.PostfixToken()?.Kind != Kind.ExclamationToken &&
            IsMutableLocalVariableDeclaration(immediateDeclaration) && !IsSymbolAssignedDefinitely(symbol);
        var assumeInitialized = isParameter ||
            isAlias ||
            isOuterVariable && !isNeverInitialized ||
            isSpreadDestructuringAssignmentTarget ||
            IsSameScopedBindingElement(node, declaration) ||
            t != autoType && t != autoArrayType && (!strictNullChecks || (t.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Void)) != 0 ||
                IsPartOfTypeQuery(node) || IsInAmbientOrTypeNode(node) || node.Parent!.Kind == Kind.ExportSpecifier) ||
            node.Parent!.Kind == Kind.NonNullExpression ||
            IsVariableDeclaration(declaration) && declaration.PostfixToken()?.Kind == Kind.ExclamationToken ||
            (declaration.Flags & NodeFlags.Ambient) != 0;
        Type initialType;
        if (isAutomaticTypeInNonNull)
            initialType = UndefinedType;
        else if (assumeInitialized && isParameter)
            initialType = RemoveOptionalityFromDeclaredType(t, declaration);
        else if (assumeInitialized)
            initialType = t;
        else if (typeIsAutomatic)
            initialType = UndefinedType;
        else
            initialType = GetOptionalType(t, false);
        var flowType = isAutomaticTypeInNonNull
            ? GetNonNullableType(GetFlowTypeOfReferenceEx(node, t, initialType, flowContainer))
            : GetFlowTypeOfReferenceEx(node, t, initialType, flowContainer);
        if (!IsEvolvingArrayOperationTarget(node) && (t == autoType || t == autoArrayType))
        {
            if (flowType == autoType || flowType == autoArrayType)
            {
                if (noImplicitAny)
                {
                    Error(GetNameOfDeclaration(declaration), Diagnostic.Variable_0_implicitly_has_type_1_in_some_locations_where_its_type_cannot_be_determined, SymbolToString(symbol), TypeToString(flowType));
                    Error(node, Diagnostic.Variable_0_implicitly_has_an_1_type, SymbolToString(symbol), TypeToString(flowType));
                }
                return ConvertAutoToAny(flowType);
            }
        }
        else if (!assumeInitialized && !ContainsUndefinedType(t) && ContainsUndefinedType(flowType))
        {
            Error(node, Diagnostic.Variable_0_is_used_before_being_assigned, SymbolToString(symbol));
            return t;
        }
        if (assignmentKind != AssignmentKind.None)
            return GetBaseTypeOfLiteralType(flowType);
        // Caldril: Profile/Checker.EvolvingLets.cs.
        if (t == autoType && IsPrinted(node) && HasUnseenWrite(localOrExportSymbol))
            return UnknownType;
        // Caldril: Profile/Checker.KeptNulls.cs.
        return KeepsNulls && (flowType.Flags & TypeFlags.Nullable) != 0 && !IsConstantVariable(localOrExportSymbol) && HasUnseenWrite(localOrExportSymbol)
            ? KeepNull(node, t, flowType) : flowType;
    }

    private readonly List<Node> contextualBindingPatterns = [];

    private static bool ContainsUndefinedType(Type t) =>
        (((t.Flags & TypeFlags.Union) != 0 ? t.Types()[0] : t).Flags & TypeFlags.Undefined) != 0;

    private Type ConvertAutoToAny(Type t)
    {
        if (t == autoType)
            return AnyType;
        if (t == autoArrayType)
            return anyArrayType;
        return t;
    }

    private static bool IsSameScopedBindingElement(Node node, Node declaration)
    {
        if (IsBindingElement(declaration))
        {
            var bindingElement = FindAncestor(node, IsBindingElement);
            return bindingElement is not null && GetRootDeclaration(bindingElement) == GetRootDeclaration(declaration);
        }
        return false;
    }

    private Type RemoveOptionalityFromDeclaredType(Type declaredType, Node declaration)
    {
        var removeUndefined = strictNullChecks && IsParameterDeclaration(declaration) && declaration.Initializer() is not null &&
            HasTypeFacts(declaredType, TypeFacts.IsUndefined) && !ParameterInitializerContainsUndefined(declaration);
        return removeUndefined ? GetTypeWithFacts(declaredType, TypeFacts.NEUndefined) : declaredType;
    }

    private bool ParameterInitializerContainsUndefined(Node declaration)
    {
        var links = NodeLinksOf(declaration);
        if ((links.Flags & NodeCheckFlags.InitializerIsUndefinedComputed) == 0)
        {
            if (!PushTypeResolution(declaration, TypeSystemPropertyName.InitializerIsUndefined))
                return true;
            var containsUndefined = HasTypeFacts(CheckDeclarationInitializer(declaration, CheckMode.Normal, null), TypeFacts.IsUndefined);
            if (!PopTypeResolution())
                return true;
            if ((links.Flags & NodeCheckFlags.InitializerIsUndefinedComputed) == 0)
                links.Flags |= NodeCheckFlags.InitializerIsUndefinedComputed | (containsUndefined ? NodeCheckFlags.InitializerIsUndefined : 0);
        }
        return (links.Flags & NodeCheckFlags.InitializerIsUndefined) != 0;
    }

    private static bool IsInAmbientOrTypeNode(Node node) =>
        (node.Flags & NodeFlags.Ambient) != 0 || FindAncestor(node, static n => n.Kind is Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration or Kind.TypeLiteral) is not null;

    // getNarrowedTypeOfSymbol: Checker.Narrowing.cs.

    internal Type CheckPropertyAccessExpression(Node node, CheckMode checkMode, bool writeOnly)
    {
        if ((node.Flags & NodeFlags.OptionalChain) != 0)
        {
            var leftType = CheckExpression(node.Expression()!);
            var nonOptionalType = GetOptionalExpressionType(leftType, node.Expression()!);
            return PropagateOptionalTypeMarker(CheckPropertyAccessExpressionOrQualifiedName(node, node.Expression()!, CheckNonNullType(nonOptionalType, node.Expression()!), node.Name()!, checkMode, false),
                node, nonOptionalType != leftType);
        }
        var expr = node.Expression()!;
        return CheckPropertyAccessExpressionOrQualifiedName(node, expr, CheckNonNullExpression(expr), node.Name()!, checkMode, writeOnly);
    }

    // checkPropertyAccessExpressionOrQualifiedName: Checker.PropertyAccess.cs.

    // spec: CMP-HIL-005(1). Only HIL compilation gives a missing entry
    // its runtime type when a guard establishes its absence.
    internal bool ChecksMissingEntries { get; set; }

    private Type GetFlowTypeOfAccessExpression(Node node, Symbol? prop, Type propType, Node errorNode, CheckMode checkMode)
    {
        var assignmentKind = GetAssignmentTargetKind(node);
        if (assignmentKind == AssignmentKind.Definite)
            return RemoveMissingType(propType, prop is not null && (prop.Flags & SymbolFlags.Optional) != 0);
        if (prop is not null && (prop.Flags & (SymbolFlags.Variable | SymbolFlags.Property | SymbolFlags.Accessor)) == 0 &&
            !((prop.Flags & SymbolFlags.Method) != 0 && (propType.Flags & TypeFlags.Union) != 0))
            return propType;
        if (propType == autoType)
            return GetFlowTypeOfProperty(node, prop);
        propType = GetNarrowableTypeForReference(propType, node, checkMode);
        var assumeUninitialized = false;
        if (strictNullChecks && prop?.ValueDeclaration is { } declaration)
        {
            if (strictPropertyInitialization && IsAccessExpression(node) && node.Expression()!.Kind == Kind.ThisKeyword)
            {
                if (IsPropertyWithoutInitializer(declaration) && !IsStatic(declaration))
                {
                    var container = GetControlFlowContainer(node);
                    assumeUninitialized = container?.Kind == Kind.Constructor && container.Parent == declaration.Parent &&
                        (declaration.Flags & NodeFlags.Ambient) == 0;
                }
            }
            // A property introduced by f.x = value is uninitialized on
            // entry to the assigning scope. Deferred readers in other
            // functions use its declared type, as in checker.go.
            else if (declaration is { Kind: Kind.BinaryExpression, LeftSlot.Kind: Kind.PropertyAccessExpression } &&
                GetControlFlowContainer(node) == GetControlFlowContainer(declaration))
                assumeUninitialized = true;
        }
        var flowType = GetFlowTypeOfReferenceEx(node, propType, AddOptionalityEx(propType, false, assumeUninitialized), null);
        // spec: CMP-HIL-005(1). An index signature describes the values
        // of present entries. A guard can select a missing entry even
        // when ordinary flow has excluded every declared value. In that
        // branch the read supplies undefined, so its fallback is checked.
        if (ChecksMissingEntries && strictNullChecks && prop == null && assignmentKind == AssignmentKind.None && flowType == NeverType &&
            propType != NeverType && !ContainsUndefinedType(propType) && GetFlowNodeOfNode(node) is { } at)
        {
            var optional = GetOptionalType(propType, false);
            if (GetFlowTypeOfReferenceEx(node, optional, optional, null, at) == UndefinedType)
                return UndefinedType;
        }
        if (assumeUninitialized && !ContainsUndefinedType(propType) && ContainsUndefinedType(flowType))
        {
            Error(errorNode, Diagnostic.Property_0_is_used_before_being_assigned, SymbolToString(prop!));
            return propType; // Keep the declared type to avoid follow-on errors.
        }
        if (assignmentKind != AssignmentKind.None)
            return GetBaseTypeOfLiteralType(flowType);
        // Caldril: Profile/Checker.KeptNulls.cs.
        return KeepsNulls && (prop is null || !IsReadonlySymbol(prop)) ? KeepNull(node, propType, flowType) : flowType;
    }

    private static bool IsPropertyWithoutInitializer(Node node) =>
        node.Kind == Kind.PropertyDeclaration && !HasAbstractModifier(node) && node.PostfixToken()?.Kind != Kind.ExclamationToken && node.Initializer() is null;

    private static bool HasAbstractModifier(Node node) => HasSyntacticModifier(node, ModifierFlags.Abstract);

    internal static Node? GetControlFlowContainer(Node node) =>
        FindAncestor(node.Parent, static n => IsFunctionLike(n) && GetImmediatelyInvokedFunctionExpression(n) is null || IsModuleBlock(n) || IsSourceFile(n) || IsPropertyDeclaration(n));

    private Type GetFlowTypeOfProperty(Node reference, Symbol? prop)
    {
        var initialType = UndefinedType;
        if (prop?.ValueDeclaration is { } declaration && (!IsAutoTypedProperty(prop) || (declaration.ModifierFlags() & ModifierFlags.Ambient) != 0) &&
            GetTypeOfPropertyInBaseClass(prop) is { } baseType)
            initialType = baseType;
        return GetFlowTypeOfReferenceEx(reference, autoType, initialType, null);
    }

    private bool IsAutoTypedProperty(Symbol symbol)
    {
        var declaration = symbol.ValueDeclaration;
        return declaration is not null && IsPropertyDeclaration(declaration) && declaration.Type() is null && declaration.Initializer() is null && noImplicitAny;
    }

    private static bool IsMethodAccessForCall(Node node)
    {
        while (IsParenthesizedExpression(node.Parent))
            node = node.Parent!;
        return node.Parent?.Kind is Kind.CallExpression or Kind.NewExpression && node.Parent.Expression() == node;
    }

    private static Symbol? LookupSymbolForPrivateIdentifierDeclaration(string propName, Node location)
    {
        for (var containingClass = GetContainingClassExcludingClassDecorators(location); containingClass is not null; containingClass = GetContainingClass(containingClass))
        {
            var symbol = containingClass.Symbol();
            if (symbol is null)
                continue;
            var name = Binding.Binder.GetSymbolNameForPrivateIdentifier(symbol, propName);
            if (symbol.Members?.Get(name) is { } member)
                return member;
            if (symbol.Exports?.Get(name) is { } export)
                return export;
        }
        return null;
    }

    // isThisPropertyAccessInConstructor: Checker.Narrowing.cs.

    private Type CheckAwaitExpression(Node node)
    {
        CheckGrammarAwaitOrAwaitUsing(node);
        var operandType = CheckExpression(node.Expression()!);
        return CheckAwaitedType(operandType, true, node, Diagnostic.Type_of_await_operand_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member);
    }

    // checkPrefixUnaryExpression, checkPostfixUnaryExpression: Checker.ExpressionChecks.cs.

    private Type GetUnaryResultType(Type operandType)
    {
        if (MaybeTypeOfKind(operandType, TypeFlags.BigIntLike))
        {
            if (IsTypeAssignableToKind(operandType, TypeFlags.AnyOrUnknown) || MaybeTypeOfKind(operandType, TypeFlags.NumberLike))
                return numberOrBigIntType;
            return BigintType;
        }
        return NumberType;
    }

    // checkConditionalExpression: Checker.ExpressionChecks.cs.

    private Type CheckSpreadExpression(Node node, CheckMode checkMode)
    {
        var arrayOrIterableType = CheckExpressionEx(node.Expression()!, checkMode);
        // An array literal takes a spread never, so asking for that element's own type is no error either.
        if ((arrayOrIterableType.Flags & TypeFlags.Never) != 0 && node.Parent is { Kind: Kind.ArrayLiteralExpression })
            return arrayOrIterableType;
        return CheckIteratedTypeOrElementType(IterationUse.Spread, arrayOrIterableType, UndefinedType, node.Expression());
    }

    // checkThisExpression: Checker.ExpressionChecks.cs.

    internal Type? TryGetThisTypeAt(Node node) => TryGetThisTypeAtEx(node, true, null);

    private Type? TryGetThisTypeAtEx(Node node, bool includeGlobalThis, Node? container)
    {
        container ??= GetThisContainer(node, false, false);
        if (IsFunctionLike(container) && (!IsInParameterInitializerBeforeContainingFunction(node) || GetThisParameter(container) is not null))
        {
            var sig = GetSignatureFromDeclaration(container);
            var thisType = GetThisTypeOfSignature(sig) ?? GetContextualThisParameterType(container);
            if (thisType is not null)
                return GetFlowTypeOfReference(node, thisType);
        }
        if (container.Parent is { } parent && IsClassLike(parent))
        {
            var symbol = GetSymbolOfDeclaration(parent)!;
            var t = IsStatic(container) ? GetTypeOfSymbol(symbol) : GetDeclaredTypeOfSymbol(symbol).AsInterfaceType()!.ThisType!;
            return GetFlowTypeOfReference(node, t);
        }
        if (container is SourceFile file)
        {
            if (file.ExternalModuleIndicator is not null)
                return UndefinedType;
            if (includeGlobalThis)
                return GetTypeOfSymbol(globalThisSymbol);
        }
        return null;
    }

    private static bool IsInParameterInitializerBeforeContainingFunction(Node node)
    {
        var inBindingInitializer = false;
        while (node.Parent is not null && !IsFunctionLike(node.Parent))
        {
            if (IsParameterDeclaration(node.Parent) && (inBindingInitializer || node.Parent.Initializer() == node))
                return true;
            if (IsBindingElement(node.Parent) && node.Parent.Initializer() == node)
                inBindingInitializer = true;
            node = node.Parent;
        }
        return false;
    }

    private Type CheckSuperExpression(Node node)
    {
        var isCallExpression = node.Parent?.Kind == Kind.CallExpression && node.Parent.Expression() == node;
        var immediateContainer = GetSuperContainer(node, true);
        var container = immediateContainer;
        // An arrow inherits super.x, but it may not call super() itself.
        if (!isCallExpression)
        {
            while (container is not null && IsArrowFunction(container))
                container = GetSuperContainer(container, true);
        }
        if (container?.Parent is not { } owner || !IsLegalSuperContainer(container, owner, isCallExpression))
        {
            for (var current = node.Parent; current is not null && current != container; current = current.Parent)
            {
                if (IsComputedPropertyName(current))
                {
                    Error(node, Diagnostic.X_super_cannot_be_referenced_in_a_computed_property_name);
                    return ErrorType;
                }
            }
            if (isCallExpression)
                Error(node, Diagnostic.InvalidSuperCall);
            else if (container?.Parent is not { } parent || !(IsClassLike(parent) || parent.Kind == Kind.ObjectLiteralExpression))
                Error(node, Diagnostic.X_super_can_only_be_referenced_in_members_of_derived_classes_or_object_literal_expressions);
            else
                Error(node, Diagnostic.X_super_property_access_is_permitted_only_in_a_constructor_member_function_or_member_accessor_of_a_derived_class);
            return ErrorType;
        }
        if (!isCallExpression && immediateContainer?.Kind == Kind.Constructor)
            CheckThisBeforeSuper(node, container, Diagnostic.X_super_must_be_called_before_accessing_a_property_of_super_in_the_constructor_of_a_derived_class);
        if (owner.Kind == Kind.ObjectLiteralExpression)
            return AnyType;
        if (GetClassExtendsHeritageElement(owner) is null)
        {
            Error(node, Diagnostic.InvalidSuper);
            return ErrorType;
        }
        if (ClassDeclarationExtendsNull(owner))
            return isCallExpression ? ErrorType : nullWideningType;
        var classType = GetDeclaredTypeOfSymbol(GetSymbolOfDeclaration(owner)!);
        var baseClassType = FirstOrNil(GetBaseTypes(classType));
        if (baseClassType is null)
            return ErrorType; // The extends clause itself failed to resolve.
        if (container.Kind == Kind.Constructor && IsInConstructorArgumentInitializer(node, container))
        {
            Error(node, Diagnostic.X_super_cannot_be_referenced_in_constructor_arguments);
            return ErrorType;
        }
        if (isCallExpression || IsStatic(container))
        {
            if (!isCallExpression && container.Kind is Kind.PropertyDeclaration or Kind.ClassStaticBlockDeclaration &&
                compilerOptions.GetEmitScriptTarget() <= ScriptTarget.ES2021)
                MarkStaticSuperScopes(node);
            return GetBaseConstructorTypeOfClass(classType);
        }
        return GetTypeWithThisArgument(baseClassType, classType.AsInterfaceType()!.ThisType, false);
    }

    private static bool IsLegalSuperContainer(Node container, Node owner, bool isCallExpression)
    {
        if (isCallExpression)
            return container.Kind == Kind.Constructor;
        if (!IsClassLike(owner) && owner.Kind != Kind.ObjectLiteralExpression)
            return false;
        return container.Kind is Kind.MethodDeclaration or Kind.MethodSignature or Kind.GetAccessor or Kind.SetAccessor or Kind.PropertyDeclaration ||
            (IsStatic(container) ? container.Kind == Kind.ClassStaticBlockDeclaration : container.Kind is Kind.PropertySignature or Kind.Constructor);
    }

    private static bool IsInConstructorArgumentInitializer(Node node, Node constructor)
    {
        for (var current = node.Parent; current is not null && !IsFunctionLikeDeclaration(current); current = current.Parent)
            if (IsParameterDeclaration(current) && current.Parent == constructor)
                return true;
        return false;
    }

    private static Node? GetSuperContainer(Node node, bool stopOnFunctions)
    {
        while (true)
        {
            node = node.Parent!;
            if (node is null)
                return null;
            switch (node.Kind)
            {
                case Kind.ComputedPropertyName:
                    node = node.Parent!;
                    break;
                case Kind.FunctionDeclaration:
                case Kind.FunctionExpression:
                case Kind.ArrowFunction:
                    if (!stopOnFunctions)
                        continue;
                    return node;
                case Kind.PropertyDeclaration:
                case Kind.PropertySignature:
                case Kind.MethodDeclaration:
                case Kind.MethodSignature:
                case Kind.Constructor:
                case Kind.GetAccessor:
                case Kind.SetAccessor:
                case Kind.ClassStaticBlockDeclaration:
                    return node;
                case Kind.Decorator:
                    if (node.Parent!.Kind == Kind.Parameter && IsClassElement(node.Parent.Parent!))
                        node = node.Parent.Parent!;
                    else if (IsClassElement(node.Parent))
                        node = node.Parent;
                    break;
            }
        }
    }

    private Type CheckAssertion(Node node, CheckMode checkMode)
    {
        if (node.Kind == Kind.TypeAssertionExpression && HasMtsOrCtsExtension(GetSourceFileOfNode(node)))
            GrammarErrorOnNode(node, Diagnostic.ReservedAngleBracketAssertion);
        var typeNode = node.Type()!;
        var exprType = CheckExpressionEx(node.Expression()!, checkMode);
        CheckSourceElement(typeNode);
        if (IsConstTypeReference(typeNode))
        {
            if (!IsValidConstAssertionArgument(node.Expression()!))
                Error(node.Expression(), Diagnostic.A_const_assertion_can_only_be_applied_to_references_to_enum_members_or_string_number_boolean_array_or_object_literals);
            return GetRegularTypeOfLiteralType(exprType);
        }
        AssertionLinksOf(node).ExprType = exprType;
        CheckNodeDeferred(node);
        return GetTypeFromTypeNode(typeNode);
    }

    private Type CheckNonNullAssertion(Node node)
    {
        if ((node.Flags & NodeFlags.OptionalChain) != 0)
        {
            var leftType = CheckExpression(node.Expression()!);
            var nonOptionalType = GetOptionalExpressionType(leftType, node.Expression()!);
            return PropagateOptionalTypeMarker(GetNonNullableType(nonOptionalType), node, nonOptionalType != leftType);
        }
        return GetNonNullableType(CheckExpression(node.Expression()!));
    }

    // Type queries and standalone instantiation expressions resolve the value
    // first, then specialize its call and construct signatures.
    private Type CheckExpressionWithTypeArguments(Node node)
    {
        CheckGrammarExpressionWithTypeArguments(node);
        CheckSourceElements(node.TypeArguments());
        if (node.Kind == Kind.ExpressionWithTypeArguments &&
            WalkUpParenthesizedExpressions(node.Parent!) is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.InstanceOfKeyword } parent &&
            IsNodeDescendantOf(node, parent.RightSlot!))
            Error(node, Diagnostic.The_right_hand_side_of_an_instanceof_expression_must_not_be_an_instantiation_expression);
        var exprName = node.Expression()!;
        var exprType = exprName.Kind == Kind.QualifiedName ? CheckQualifiedName(exprName, CheckMode.Normal) : CheckExpression(exprName);
        return GetInstantiationExpressionType(exprType, node);
    }

    private Type CheckBinaryExpression(Node node, CheckMode checkMode) =>
        CheckBinaryLikeExpression(node.LeftSlot!, node.OperatorTokenSlot!, node.RightSlot!, checkMode, node);

    // checkBinaryLikeExpression: Checker.BinaryExpressions.cs.

    private bool BothAreBigIntLike(Type left, Type right) =>
        IsTypeAssignableToKind(left, TypeFlags.BigIntLike) && IsTypeAssignableToKind(right, TypeFlags.BigIntLike);

    internal Type RemoveDefinitelyFalsyTypes(Type t) => FilterType(t, u => HasTypeFacts(u, TypeFacts.Truthy));

    internal Type ExtractDefinitelyFalsyTypes(Type t) => MapType(t, GetDefinitelyFalsyPartOfType)!;

    private Type GetDefinitelyFalsyPartOfType(Type t)
    {
        // spec: CMP-HIL-012(1). A constrained type parameter can supply
        // the short-circuit value even when no literal was written.
        if ((t.Flags & TypeFlags.TypeParameter) != 0 && GetBaseConstraintOfType(t) is { } bound && bound != t &&
            (bound.Flags & TypeFlags.Union) != 0 &&
            bound.Types().All(static arm => (arm.Flags & TypeFlags.TypeParameter) == 0))
            return ExtractDefinitelyFalsyTypes(bound);
        if ((t.Flags & TypeFlags.String) != 0)
            return emptyStringType;
        if ((t.Flags & TypeFlags.Number) != 0)
            return zeroType;
        if ((t.Flags & TypeFlags.BigInt) != 0)
            return zeroBigIntType;
        if (t == regularFalseType || t == falseType ||
            (t.Flags & (TypeFlags.Void | TypeFlags.Undefined | TypeFlags.Null | TypeFlags.AnyOrUnknown)) != 0 ||
            (t.Flags & TypeFlags.StringLiteral) != 0 && GetStringLiteralValue(t) == "" ||
            (t.Flags & TypeFlags.NumberLiteral) != 0 && GetNumberLiteralValue(t) == 0 ||
            (t.Flags & TypeFlags.BigIntLiteral) != 0 && IsZeroBigInt(t))
            return t;
        return NeverType;
    }

    private static bool IsZeroBigInt(Type t) => GetBigIntLiteralValue(t).Base10Value.Length == 0;

    // ---- object literals ------------------------------------------------------------------------------

    private Type CheckObjectLiteral(Node node, CheckMode checkMode)
    {
        var properties = node.PropertiesList ?? [];
        var inDestructuringPattern = IsAssignmentTarget(node);
        CheckGrammarObjectLiteralExpression(node, inDestructuringPattern);
        var allPropertiesTable = strictNullChecks ? new SymbolTable() : null;
        var propertiesTable = new SymbolTable();
        var propertiesArray = new List<Symbol>();
        var spread = emptyObjectType;
        PushCachedContextualType(node);
        var contextualType = GetApparentTypeOfContextualType(node, ContextFlags.None);
        var contextualTypeHasPattern = contextualType is not null && patternForType.TryGetValue(contextualType, out var pattern) &&
            (IsObjectBindingPattern(pattern) || pattern.Kind == Kind.ObjectLiteralExpression);
        var inConstContext = IsConstContext(node);
        var checkFlags = inConstContext ? CheckFlags.Readonly : CheckFlags.None;
        var objectFlags = ObjectFlags.FreshLiteral;
        var patternWithComputedProperties = false;
        var computed = TypeFlags.None;
        foreach (var elem in properties)
        {
            if (elem.Name() is { } elemName && IsComputedPropertyName(elemName))
                CheckComputedPropertyName(elemName);
        }
        Type CreateObjectLiteralType()
        {
            var indexInfos = new List<IndexInfo>();
            var isReadonly = IsConstContext(node);
            if (computed != TypeFlags.None)
                AppendComputedIndexes(indexInfos, propertiesArray, computed, isReadonly ? TypeFlags.None : computed);
            var result = NewAnonymousType(node.Symbol(), propertiesTable, null, null, indexInfos);
            result.ObjectFlags |= objectFlags | ObjectFlags.ObjectLiteral | ObjectFlags.ContainsObjectOrArrayLiteral;
            if (patternWithComputedProperties)
                result.ObjectFlags |= ObjectFlags.ObjectLiteralPatternWithComputedProperties;
            if (inDestructuringPattern)
                patternForType[result] = node;
            return result;
        }

        // Each stretch of explicit members contributes one object to the spread.
        // The final empty-object fallback historically retains the symbol flag.
        void FlushProperties(bool final)
        {
            if (propertiesArray.Count == 0)
                return;
            spread = GetSpreadType(spread, CreateObjectLiteralType(), node.Symbol(), objectFlags, inConstContext);
            propertiesArray = [];
            propertiesTable = new SymbolTable();
            computed &= final ? TypeFlags.ESSymbol : TypeFlags.None;
        }

        foreach (var memberDecl in properties)
        {
            var member = GetSymbolOfDeclaration(memberDecl);
            var computedNameType = memberDecl.Name() is { Kind: Kind.ComputedPropertyName } computedName ? CheckComputedPropertyName(computedName) : null;
            if (memberDecl.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment || IsObjectLiteralMethod(memberDecl))
            {
                var t = memberDecl.Kind switch
                {
                    Kind.PropertyAssignment => CheckPropertyAssignment(memberDecl, checkMode),
                    Kind.ShorthandPropertyAssignment => CheckShorthandPropertyAssignment(memberDecl, inDestructuringPattern, checkMode),
                    _ => CheckObjectLiteralMethod(memberDecl, checkMode),
                };
                KeepNestedMemberType(member!, memberDecl, t, checkMode);
                objectFlags |= t.ObjectFlags & ObjectFlags.PropagatingFlags;
                var nameType = computedNameType is not null && IsTypeUsableAsPropertyName(computedNameType) ? computedNameType : null;
                var prop = nameType is not null
                    ? NewSymbolEx(SymbolFlags.Property | member!.Flags, GetPropertyNameFromType(nameType), checkFlags | CheckFlags.Late)
                    : NewSymbolEx(SymbolFlags.Property | member!.Flags, member.Name, checkFlags);
                var links = ValueSymbolLinksOf(prop);
                if (nameType is not null)
                    links.NameType = nameType;
                if (inDestructuringPattern && HasDefaultValue(memberDecl))
                {
                    prop.Flags |= SymbolFlags.Optional;
                }
                else if (contextualTypeHasPattern && (contextualType!.ObjectFlags & ObjectFlags.ObjectLiteralPatternWithComputedProperties) == 0)
                {
                    var impliedProp = GetPropertyOfType(contextualType, member.Name);
                    if (impliedProp is not null)
                        prop.Flags |= impliedProp.Flags & SymbolFlags.Optional;
                    else if (GetIndexInfoOfType(contextualType, StringType) is null)
                        Error(memberDecl.Name(), Diagnostic.Object_literal_may_only_specify_known_properties_and_0_does_not_exist_in_type_1,
                            SymbolToString(member), TypeToString(contextualType));
                }
                prop.Declarations = member.Declarations;
                prop.Parent = member.Parent;
                prop.ValueDeclaration = member.ValueDeclaration;
                links.ResolvedType = t;
                links.Target = member;
                member = prop;
                allPropertiesTable?.Set(prop.Name, prop);
                if (contextualType is not null && (checkMode & CheckMode.Inferential) != 0 && (checkMode & CheckMode.SkipContextSensitive) == 0 &&
                    memberDecl.Kind is Kind.PropertyAssignment or Kind.MethodDeclaration && IsContextSensitive(memberDecl))
                {
                    var inferenceContext = GetInferenceContext(node);
                    // In CheckMode.Inferential we should always have an inference context
                    var inferenceNode = memberDecl.Kind == Kind.PropertyAssignment ? memberDecl.Initializer()! : memberDecl;
                    AddIntraExpressionInferenceSite(inferenceContext!, inferenceNode, t);
                }
            }
            else if (memberDecl.Kind == Kind.SpreadAssignment)
            {
                FlushProperties(final: false);
                var t = GetReducedType(CheckExpressionEx(memberDecl.Expression()!, checkMode & CheckMode.Inferential));
                if (IsValidSpreadType(t))
                {
                    var mergedType = TryMergeUnionOfObjectTypeAndEmptyObject(t, inConstContext);
                    if (allPropertiesTable is not null)
                        CheckSpreadPropOverrides(mergedType, allPropertiesTable, memberDecl);
                    if (IsErrorType(spread))
                        continue;
                    spread = GetSpreadType(spread, mergedType, node.Symbol(), objectFlags, inConstContext);
                }
                else
                {
                    Error(memberDecl, Diagnostic.Spread_types_may_only_be_created_from_object_types);
                    spread = ErrorType;
                }
                continue;
            }
            else if (memberDecl.Kind is Kind.GetAccessor or Kind.SetAccessor)
            {
                CheckNodeDeferred(memberDecl);
            }
            if (member is null)
                continue;
            if (computedNameType is not null && (computedNameType.Flags & TypeFlags.StringOrNumberLiteralOrUnique) == 0)
            {
                var kind = ComputedIndexKind(computedNameType);
                computed |= kind;
                if (inDestructuringPattern && kind != TypeFlags.None)
                    patternWithComputedProperties = true;
            }
            else
            {
                propertiesTable.Set(member.Name, member);
            }
            propertiesArray.Add(member);
        }
        PopContextualType();
        if (IsErrorType(spread))
            return ErrorType;
        if (spread != emptyObjectType)
        {
            FlushProperties(final: true);
            return MapType(spread, t => t == emptyObjectType ? CreateObjectLiteralType() : t)!;
        }
        return CreateObjectLiteralType();
    }

    // The table contains explicit declarations only. A later spread can replace
    // a previous spread, or leave an optional or partial property untouched.
    private void CheckSpreadPropOverrides(Type type, SymbolTable props, Node spread)
    {
        if (spread.ReplacesMembers)
            return;
        foreach (var right in GetPropertiesOfType(type))
        {
            if ((right.Flags & SymbolFlags.Optional) != 0 || (GetCheckFlags(right) & CheckFlags.Partial) != 0 ||
                props.Get(right.Name)?.ValueDeclaration is not { } left)
                continue;
            var diagnostic = Error(left, Diagnostic.X_0_is_specified_more_than_once_so_this_usage_will_be_overwritten, right.Name);
            diagnostic.AddRelatedInfo(NewDiagnosticForNode(spread, Diagnostic.This_spread_always_overwrites_this_property));
        }
    }

    private Type GetSpreadType(Type left, Type right, Symbol? symbol, ObjectFlags objectFlags, bool readOnly)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((left.Flags & TypeFlags.Any) != 0 || (right.Flags & TypeFlags.Any) != 0)
            return AnyType;
        if ((left.Flags & TypeFlags.Unknown) != 0 || (right.Flags & TypeFlags.Unknown) != 0)
            return UnknownType;
        if ((left.Flags & TypeFlags.Never) != 0)
            return right;
        if ((right.Flags & TypeFlags.Never) != 0)
            return left;
        left = TryMergeUnionOfObjectTypeAndEmptyObject(left, readOnly);
        if ((left.Flags & TypeFlags.Union) != 0)
            return CheckCrossProductUnion([left, right]) ? MapType(left, t => GetSpreadType(t, right, symbol, objectFlags, readOnly))! : ErrorType;
        right = TryMergeUnionOfObjectTypeAndEmptyObject(right, readOnly);
        if ((right.Flags & TypeFlags.Union) != 0)
            return CheckCrossProductUnion([left, right]) ? MapType(right, t => GetSpreadType(left, t, symbol, objectFlags, readOnly))! : ErrorType;
        if ((right.Flags & (TypeFlags.BooleanLike | TypeFlags.NumberLike | TypeFlags.BigIntLike | TypeFlags.StringLike | TypeFlags.EnumLike | TypeFlags.NonPrimitive | TypeFlags.Index)) != 0)
            return left;
        if (IsGenericObjectType(left) || IsGenericObjectType(right))
        {
            if (IsEmptyObjectType(left))
                return right;
            if ((left.Flags & TypeFlags.Intersection) != 0)
            {
                var types = left.Types();
                var lastLeft = types[^1];
                if (IsNonGenericObjectType(lastLeft) && IsNonGenericObjectType(right))
                {
                    var newTypes = new List<Type>(types) { [types.Count - 1] = GetSpreadType(lastLeft, right, symbol, objectFlags, readOnly) };
                    return GetIntersectionType(newTypes);
                }
            }
            return GetIntersectionType([left, right]);
        }
        var members = new SymbolTable();
        var skippedPrivateMembers = new HashSet<string>(StringComparer.Ordinal);
        var indexInfos = left == emptyObjectType ? GetIndexInfosOfType(right) : GetUnionIndexInfos([left, right]);
        foreach (var rightProp in GetPropertiesOfType(right))
        {
            // spec: TS-PATTERN-025(4)
            // TypeScript copies the `prototype` of a class too, which is not one of its data members.
            if ((rightProp.Flags & SymbolFlags.Prototype) != 0)
                continue;
            if ((GetDeclarationModifierFlagsFromSymbol(rightProp) & (ModifierFlags.Private | ModifierFlags.Protected)) != 0)
                skippedPrivateMembers.Add(rightProp.Name);
            else if (IsSpreadableProperty(rightProp))
                members.Set(rightProp.Name, GetSpreadSymbol(rightProp, readOnly));
        }
        foreach (var leftProp in GetPropertiesOfType(left))
        {
            if (skippedPrivateMembers.Contains(leftProp.Name) || !IsSpreadableProperty(leftProp))
                continue;
            if (members.Get(leftProp.Name) is { } rightProp)
            {
                var rightType = GetTypeOfSymbol(rightProp);
                if ((rightProp.Flags & SymbolFlags.Optional) != 0)
                {
                    var declarations = new List<Node>([.. leftProp.Declarations ?? [], .. rightProp.Declarations ?? []]);
                    var flags = SymbolFlags.Property | (leftProp.Flags & SymbolFlags.Optional);
                    var result = NewSymbol(flags, leftProp.Name);
                    var links = ValueSymbolLinksOf(result);
                    var leftType = GetTypeOfSymbol(leftProp);
                    var leftTypeWithoutUndefined = RemoveMissingOrUndefinedType(leftType);
                    var rightTypeWithoutUndefined = RemoveMissingOrUndefinedType(rightType);
                    links.ResolvedType = leftTypeWithoutUndefined == rightTypeWithoutUndefined ? leftType : GetUnionTypeEx([leftType, rightTypeWithoutUndefined], UnionReduction.Subtype, null, null);
                    SpreadLinksOf(result).LeftSpread = leftProp;
                    SpreadLinksOf(result).RightSpread = rightProp;
                    result.Declarations = declarations;
                    links.NameType = ValueSymbolLinksOf(leftProp).NameType;
                    members.Set(leftProp.Name, result);
                }
            }
            else
            {
                members.Set(leftProp.Name, GetSpreadSymbol(leftProp, readOnly));
            }
        }
        var spreadIndexInfos = indexInfos.Select(info => info.IsReadonly != readOnly ? NewIndexInfo(info.KeyType, info.ValueType, readOnly, info.Declaration, info.Components) : info).ToList();
        var spread = NewAnonymousType(symbol, members, null, null, spreadIndexInfos);
        spread.ObjectFlags |= ObjectFlags.ObjectLiteral | ObjectFlags.ContainsObjectOrArrayLiteral | ObjectFlags.ContainsSpread | objectFlags;
        return spread;
    }

    internal bool IsValidSpreadType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var s = RemoveDefinitelyFalsyTypes(MapType(t, GetBaseConstraintOrType)!);
        return (s.Flags & (TypeFlags.Any | TypeFlags.NonPrimitive | TypeFlags.Object | TypeFlags.InstantiableNonPrimitive)) != 0 ||
            (s.Flags & TypeFlags.UnionOrIntersection) != 0 && s.Types().All(IsValidSpreadType);
    }

    internal List<IndexInfo> GetUnionIndexInfos(IReadOnlyList<Type> types)
    {
        var sourceInfos = GetIndexInfosOfType(types[0]);
        var result = new List<IndexInfo>();
        foreach (var info in sourceInfos)
        {
            var indexType = info.KeyType;
            if (types.All(t => GetIndexInfoOfType(t, indexType) is not null))
            {
                var valueType = GetUnionType([.. types.Select(t => GetIndexTypeOfType(t, indexType)!)]);
                var isReadonly = types.Any(t => GetIndexInfoOfType(t, indexType)!.IsReadonly);
                result.Add(NewIndexInfo(indexType, valueType, isReadonly, null, null));
            }
        }
        return result;
    }

    private bool IsNonGenericObjectType(Type t) => (t.Flags & TypeFlags.Object) != 0 && !IsGenericMappedType(t);

    private Type TryMergeUnionOfObjectTypeAndEmptyObject(Type t, bool readOnly)
    {
        if ((t.Flags & TypeFlags.Union) == 0)
            return t;
        if (t.Types().All(IsEmptyObjectTypeOrSpreadsIntoEmptyObject))
            return t.Types().FirstOrDefault(IsEmptyObjectType) ?? emptyObjectType;
        var firstType = t.Types().FirstOrDefault(u => !IsEmptyObjectTypeOrSpreadsIntoEmptyObject(u));
        if (firstType is null)
            return t;
        var secondType = t.Types().FirstOrDefault(u => u != firstType && !IsEmptyObjectTypeOrSpreadsIntoEmptyObject(u));
        if (secondType is not null)
            return t;
        var members = new SymbolTable();
        foreach (var prop in GetPropertiesOfType(firstType))
        {
            if ((GetDeclarationModifierFlagsFromSymbol(prop) & (ModifierFlags.Private | ModifierFlags.Protected)) != 0)
                continue;
            if (IsSpreadableProperty(prop))
            {
                var isSetonlyAccessor = (prop.Flags & SymbolFlags.SetAccessor) != 0 && (prop.Flags & SymbolFlags.GetAccessor) == 0;
                var result = NewSymbolEx(SymbolFlags.Property | SymbolFlags.Optional, prop.Name, GetCheckFlags(prop) & CheckFlags.Late | (readOnly ? CheckFlags.Readonly : 0));
                var links = ValueSymbolLinksOf(result);
                links.ResolvedType = isSetonlyAccessor ? UndefinedType : AddOptionalityEx(GetTypeOfSymbol(prop), true, true);
                result.Declarations = prop.Declarations;
                links.NameType = ValueSymbolLinksOf(prop).NameType;
                MappedSymbolLinksOf(result).SyntheticOrigin = prop;
                members.Set(prop.Name, result);
            }
        }
        var spread = NewAnonymousType(firstType.Symbol, members, null, null, [.. GetIndexInfosOfType(firstType)]);
        spread.ObjectFlags |= ObjectFlags.ObjectLiteral | ObjectFlags.ContainsObjectOrArrayLiteral;
        return spread;
    }

    internal static bool IsSpreadableProperty(Symbol prop) =>
        !(prop.Declarations ?? []).Any(IsPrivateIdentifierClassElementDeclaration) && (prop.Flags & (SymbolFlags.Method | SymbolFlags.GetAccessor | SymbolFlags.SetAccessor)) == 0 ||
        !(prop.Declarations ?? []).Any(static d => d.Parent is { } p && IsClassLike(p));

    internal Symbol GetSpreadSymbol(Symbol prop, bool readOnly)
    {
        var isSetonlyAccessor = (prop.Flags & SymbolFlags.SetAccessor) != 0 && (prop.Flags & SymbolFlags.GetAccessor) == 0;
        if (!isSetonlyAccessor && readOnly == IsReadonlySymbol(prop))
            return prop;
        var flags = SymbolFlags.Property | (prop.Flags & SymbolFlags.Optional);
        var result = NewSymbolEx(flags, prop.Name, GetCheckFlags(prop) & CheckFlags.Late | (readOnly ? CheckFlags.Readonly : 0));
        var links = ValueSymbolLinksOf(result);
        links.ResolvedType = isSetonlyAccessor ? UndefinedType : GetTypeOfSymbol(prop);
        result.Declarations = prop.Declarations;
        links.NameType = ValueSymbolLinksOf(prop).NameType;
        MappedSymbolLinksOf(result).SyntheticOrigin = prop;
        return result;
    }

    private bool IsEmptyObjectTypeOrSpreadsIntoEmptyObject(Type t) =>
        IsEmptyObjectType(t) || (t.Flags & (TypeFlags.Null | TypeFlags.Undefined | TypeFlags.BooleanLike | TypeFlags.NumberLike | TypeFlags.BigIntLike |
            TypeFlags.StringLike | TypeFlags.EnumLike | TypeFlags.NonPrimitive | TypeFlags.Index)) != 0;

    internal static bool HasDefaultValue(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return IsBindingElement(node) && node.Initializer() is not null ||
            node.Kind == Kind.PropertyAssignment && HasDefaultValue(node.Initializer()!) ||
            node.Kind == Kind.ShorthandPropertyAssignment && node.ObjectAssignmentInitializerSlot is not null ||
            IsBinaryExpression(node) && node.OperatorTokenSlot!.Kind == Kind.EqualsToken;
    }

    internal bool IsConstContext(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parent = node.Parent!;
        return IsConstAssertion(parent) || IsInlineImportAttributes(node) ||
            IsValidConstAssertionArgument(node) && IsConstTypeVariable(GetContextualType(node, ContextFlags.None), 0) ||
            (IsParenthesizedExpression(parent) || parent.Kind is Kind.ArrayLiteralExpression or Kind.SpreadElement) && IsConstContext(parent) ||
            parent.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment or Kind.TemplateSpan && IsConstContext(parent.Parent!);
    }

    private bool IsValidConstAssertionArgument(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case Kind.StringLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
            case Kind.NumericLiteral:
            case Kind.BigIntLiteral:
            case Kind.TrueKeyword:
            case Kind.FalseKeyword:
            case Kind.ArrayLiteralExpression:
            case Kind.ObjectLiteralExpression:
            case Kind.TemplateExpression:
                return true;
            case Kind.ParenthesizedExpression:
                return IsValidConstAssertionArgument(node.Expression()!);
            case Kind.PrefixUnaryExpression:
                return node.OperatorKind == Kind.MinusToken && node.Expression()!.Kind is Kind.NumericLiteral or Kind.BigIntLiteral;
            case Kind.PropertyAccessExpression:
            case Kind.ElementAccessExpression:
                var expr = SkipParentheses(node.Expression()!);
                var symbol = IsEntityNameExpression(expr) ? ResolveEntityName(expr, SymbolFlags.Value, true, false, null) : null;
                return symbol is not null && (symbol.Flags & SymbolFlags.Enum) != 0;
        }
        return false;
    }

    // Every literal asks this of its contextual type and of each literal's around it, and a
    // contextual union is walked whole. Keep it free of allocations: a lambda here, even one
    // that captures on a path not taken, is charged to every one of those calls.
    private bool IsConstTypeVariable(Type? t, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (t is null || depth >= 5)
            return false;
        if ((t.Flags & TypeFlags.TypeParameter) != 0)
            return t.Symbol?.Declarations?.Any(static d => HasSyntacticModifier(d, ModifierFlags.Const)) ?? false;
        if ((t.Flags & TypeFlags.UnionOrIntersection) != 0)
        {
            var types = t.Types();
            for (var i = 0; i < types.Count; i++)
                if (IsConstTypeVariable(types[i], depth))
                    return true;
            return false;
        }
        if ((t.Flags & TypeFlags.IndexedAccess) != 0)
            return IsConstTypeVariable(t.AsIndexedAccessType().ObjectType, depth + 1);
        if ((t.Flags & TypeFlags.Conditional) != 0)
            return IsConstTypeVariable(GetConstraintOfConditionalType(t), depth + 1);
        if ((t.Flags & TypeFlags.Substitution) != 0)
            return IsConstTypeVariable(t.AsSubstitutionType().BaseType, depth);
        if ((t.ObjectFlags & ObjectFlags.Mapped) != 0)
            return IsConstMappedType(t, depth);
        if (IsGenericTupleType(t))
        {
            var elements = GetElementTypes(t);
            var infos = t.TargetTupleType().ElementInfos;
            for (var i = 0; i < elements.Count; i++)
                if ((infos[i].Flags & ElementFlags.Variadic) != 0 && IsConstTypeVariable(elements[i], depth))
                    return true;
        }
        return false;
    }

    private bool IsConstMappedType(Type t, int depth)
    {
        var typeVariable = GetHomomorphicTypeVariable(t);
        return typeVariable is not null && IsConstTypeVariable(typeVariable, depth);
    }

    private Type CheckPropertyAssignment(Node node, CheckMode checkMode)
    {
        if (IsComputedPropertyName(node.Name()))
            CheckComputedPropertyName(node.Name()!);
        var initializerType = CheckExpressionForMutableLocation(node.Initializer()!, checkMode);
        if (node.Type() is { } typeNode)
            return GetTypeFromTypeNode(typeNode);
        return initializerType;
    }

    private Type CheckShorthandPropertyAssignment(Node node, bool inDestructuringPattern, CheckMode checkMode)
    {
        var expr = !inDestructuringPattern ? node.ObjectAssignmentInitializerSlot : null;
        expr ??= node.Name()!;
        var expressionType = CheckExpressionForMutableLocation(expr, checkMode);
        if (node.Type() is { } typeNode)
            return GetTypeFromTypeNode(typeNode);
        return expressionType;
    }

    private Type CheckObjectLiteralMethod(Node node, CheckMode checkMode)
    {
        CheckGrammarMethod(node);
        if (IsComputedPropertyName(node.Name()))
            CheckComputedPropertyName(node.Name()!);
        var uninstantiatedType = CheckFunctionExpressionOrObjectLiteralMethod(node, checkMode);
        return InstantiateTypeWithSingleGenericCallSignature(node, uninstantiatedType, checkMode);
    }

    internal Type CheckExpressionForMutableLocation(Node node, CheckMode checkMode)
    {
        var t = CheckExpressionEx(node, checkMode);
        if (IsConstContext(node))
            return GetRegularTypeOfLiteralType(t);
        if (IsTypeAssertion(node))
            return t;
        return GetWidenedLiteralLikeTypeForContextualType(t, InstantiateContextualType(GetContextualType(node, ContextFlags.None), node, ContextFlags.None));
    }

    private static bool IsTypeAssertion(Node node)
    {
        node = SkipParentheses(node);
        return node.Kind is Kind.TypeAssertionExpression or Kind.AsExpression && !IsConstTypeReference(node.Type()!);
    }

    internal Symbol GetResolvedSymbol(Node node)
    {
        var links = SymbolNodeLinksOf(node);
        if (links.ResolvedSymbol is null)
        {
            Symbol? symbol = null;
            if (IsIdentifier(node))
            {
                if (node.Parent is { } parent && IsConstTypeReference(parent) && parent.Parent is { } grand && IsAssertionExpression(grand))
                    symbol = unknownSymbol;
                else
                    symbol = NodeIsMissing(node) ? null : ResolveName(node, node.Text, SymbolFlags.Value | SymbolFlags.ExportValue, GetCannotFindNameDiagnosticForName(node), !IsWriteOnlyAccess(node), false);
            }
            links.ResolvedSymbol = symbol ?? unknownSymbol;
        }
        return links.ResolvedSymbol;
    }

    internal Symbol? GetResolvedSymbolOrNil(Node node) => SymbolNodeLinksOf(node).ResolvedSymbol;

    // ---- function expressions --------------------------------------------------------------------------

    private Type CheckFunctionExpressionOrObjectLiteralMethod(Node node, CheckMode checkMode)
    {
        CheckNodeDeferred(node);
        if (IsFunctionExpression(node))
            CheckCollisionsForDeclarationName(node, node.Name());
        if ((checkMode & CheckMode.SkipContextSensitive) != 0 && IsContextSensitive(node))
        {
            if (node.Type() is null && !HasContextSensitiveParameters(node))
            {
                var contextualSignature = GetContextualSignature(node);
                if (contextualSignature is not null && CouldContainTypeVariables(GetReturnTypeOfSignature(contextualSignature)))
                {
                    if (contextFreeTypes.TryGetValue(node, out var cached))
                        return cached;
                    var returnType = GetReturnTypeFromBody(node, checkMode);
                    var returnOnlySignature = NewSignature(SignatureFlags.IsNonInferrable, null, null, null, null, returnType, null, 0);
                    var returnOnlyType = NewAnonymousType(node.Symbol(), null, [returnOnlySignature], null, null);
                    returnOnlyType.ObjectFlags |= ObjectFlags.NonInferrableType;
                    contextFreeTypes[node] = returnOnlyType;
                    return returnOnlyType;
                }
            }
            return anyFunctionType;
        }
        // Grammar checking
        var hasGrammarError = CheckGrammarFunctionLikeDeclaration(node);
        if (!hasGrammarError && IsFunctionExpression(node))
            CheckGrammarForGenerator(node);
        ContextuallyCheckFunctionExpressionOrObjectLiteralMethod(node, checkMode);
        return GetTypeOfSymbol(GetSymbolOfDeclaration(node)!);
    }

    private void ContextuallyCheckFunctionExpressionOrObjectLiteralMethod(Node node, CheckMode checkMode)
    {
        var links = NodeLinksOf(node);
        if ((links.Flags & NodeCheckFlags.ContextChecked) == 0)
        {
            var contextualSignature = GetContextualSignature(node);
            if ((links.Flags & NodeCheckFlags.ContextChecked) == 0)
            {
                links.Flags |= NodeCheckFlags.ContextChecked;
                var signature = FirstOrNil(GetSignaturesOfType(GetTypeOfSymbol(GetSymbolOfDeclaration(node)!), SignatureKind.Call));
                if (signature is null)
                    return;
                if (IsContextSensitive(node))
                {
                    if (contextualSignature is not null)
                    {
                        var inferenceContext = GetInferenceContext(node);
                        Signature? instantiatedContextualSignature = null;
                        if ((checkMode & CheckMode.Inferential) != 0 && inferenceContext is not null)
                        {
                            InferFromAnnotatedParametersAndReturn(signature, contextualSignature, inferenceContext);
                            var restType = GetEffectiveRestType(contextualSignature);
                            if (restType is not null && (restType.Flags & TypeFlags.TypeParameter) != 0)
                                instantiatedContextualSignature = InstantiateSignature(contextualSignature, inferenceContext.NonFixingMapper);
                        }
                        instantiatedContextualSignature ??= inferenceContext is not null ? InstantiateSignature(contextualSignature, inferenceContext.Mapper) : contextualSignature;
                        AssignContextualParameterTypes(signature, instantiatedContextualSignature);
                    }
                    else
                    {
                        AssignNonContextualParameterTypes(signature);
                    }
                }
                else if (contextualSignature is not null && node.TypeParametersList is null && contextualSignature.Parameters.Count > node.Parameters().Count)
                {
                    var inferenceContext = GetInferenceContext(node);
                    if ((checkMode & CheckMode.Inferential) != 0 && inferenceContext is not null)
                        InferFromAnnotatedParametersAndReturn(signature, contextualSignature, inferenceContext);
                }
                if (contextualSignature is not null && GetReturnTypeFromAnnotation(node) is null && signature.ResolvedReturnType is null)
                {
                    var returnType = GetReturnTypeFromBody(node, checkMode & ~CheckMode.SkipContextSensitive);
                    signature.ResolvedReturnType ??= returnType;
                }
                CheckSignatureDeclaration(node);
            }
        }
    }

    private void InferFromAnnotatedParametersAndReturn(Signature sig, Signature context, InferenceContext inferenceContext)
    {
        var length = sig.Parameters.Count - (SignatureHasRestParameter(sig) ? 1 : 0);
        for (var i = 0; i < length; i++)
        {
            var declaration = sig.Parameters[i].ValueDeclaration;
            if (declaration?.Type() is { } typeNode)
            {
                var source = AddOptionalityEx(GetTypeFromTypeNode(typeNode), false, IsOptionalDeclaration(declaration));
                var target = GetTypeAtPosition(context, i);
                InferTypes(inferenceContext.Inferences, source, target, InferencePriority.None, false);
            }
        }
        if (sig.Declaration?.Type() is { } returnTypeNode)
        {
            var source = GetTypeFromTypeNode(returnTypeNode);
            var target = GetReturnTypeOfSignature(context);
            InferTypes(inferenceContext.Inferences, source, target, InferencePriority.None, false);
        }
    }

    private void AssignContextualParameterTypes(Signature sig, Signature context)
    {
        if (context.TypeParameters is { Count: > 0 })
        {
            if (sig.TypeParameters is { Count: > 0 })
                return;
            sig.TypeParameters = context.TypeParameters;
        }
        if (context.ThisParameter is not null)
        {
            var parameter = sig.ThisParameter;
            if (parameter is null || parameter.ValueDeclaration is not null && parameter.ValueDeclaration.Type() is null)
            {
                if (parameter is null)
                    sig.ThisParameter = CreateSymbolWithType(context.ThisParameter, null);
                AssignParameterType(sig.ThisParameter!, GetTypeOfSymbol(context.ThisParameter));
            }
        }
        var length = sig.Parameters.Count - (SignatureHasRestParameter(sig) ? 1 : 0);
        for (var i = 0; i < length; i++)
        {
            var parameter = sig.Parameters[i];
            var declaration = parameter.ValueDeclaration;
            if (declaration is not null && declaration.Type() is null)
            {
                var t = TryGetTypeAtPosition(context, i);
                if (t is not null && declaration.Initializer() is not null)
                {
                    var initializerType = CheckDeclarationInitializer(declaration, CheckMode.Normal, null);
                    if (!IsTypeAssignableTo(initializerType, t))
                    {
                        initializerType = WidenTypeInferredFromInitializer(declaration, initializerType);
                        if (IsTypeAssignableTo(t, initializerType))
                            t = initializerType;
                    }
                }
                AssignParameterType(parameter, t);
            }
        }
        if (SignatureHasRestParameter(sig))
        {
            var parameter = sig.Parameters[^1];
            if (parameter.ValueDeclaration is not null && parameter.ValueDeclaration.Type() is null ||
                parameter.ValueDeclaration is null && (GetCheckFlags(parameter) & CheckFlags.DeferredType) != 0)
                AssignParameterType(parameter, GetRestTypeAtPosition(context, length, false));
        }
    }

    private void AssignNonContextualParameterTypes(Signature signature)
    {
        if (signature.ThisParameter is not null)
            AssignParameterType(signature.ThisParameter, null);
        foreach (var parameter in signature.Parameters)
            AssignParameterType(parameter, null);
    }

    private void AssignParameterType(Symbol parameter, Type? contextualType)
    {
        var links = ValueSymbolLinksOf(parameter);
        if (links.ResolvedType is not null)
            return;
        var declaration = parameter.ValueDeclaration;
        var t = contextualType ?? (declaration is not null ? GetWidenedTypeForVariableLikeDeclaration(declaration, true) : GetTypeOfSymbol(parameter));
        links.ResolvedType = AddOptionalityEx(t, false, declaration is not null && declaration.Initializer() is null && IsOptionalDeclaration(declaration));
        if (declaration is not null && !IsIdentifier(declaration.Name()))
        {
            if (links.ResolvedType == UnknownType)
                links.ResolvedType = GetTypeFromBindingPattern(declaration.Name()!, false, false);
            AssignBindingElementTypes(declaration.Name()!, links.ResolvedType);
        }
    }

    private void AssignBindingElementTypes(Node pattern, Type parentType)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var element in pattern.ElementsList ?? [])
        {
            if (element.Name() is { } name)
            {
                var t = GetBindingElementTypeFromParentType(element, parentType, false);
                if (IsIdentifier(name))
                    ValueSymbolLinksOf(GetSymbolOfDeclaration(element)!).ResolvedType = t;
                else
                    AssignBindingElementTypes(name, t);
            }
        }
    }

    // ---- location queries (services.go entry points over the checker) ---------------------------------

    private Type CheckNewTargetMetaProperty(Node node)
    {
        var container = GetThisContainer(node, false, false);
        if (container.Kind == Kind.Constructor)
            return GetTypeOfSymbol(GetSymbolOfDeclaration(container.Parent!)!);
        if (container.Kind is Kind.FunctionDeclaration or Kind.FunctionExpression)
            return GetTypeOfSymbol(GetSymbolOfDeclaration(container)!);
        Error(node, Diagnostic.InvalidNewTargetContext, "new.target");
        return ErrorType;
    }

    // import.meta denotes the global interface, but its name denotes a synthetic
    // readonly property shared by all occurrences within this checker.
    private Symbol? importMetaMember;

    private Symbol GetImportMetaMember()
    {
        if (importMetaMember is not null)
            return importMetaMember;
        var owner = NewSymbol(SymbolFlags.None, "ImportMetaExpression");
        var member = NewSymbolEx(SymbolFlags.Property, "meta", CheckFlags.Readonly);
        member.Parent = owner;
        ValueSymbolLinksOf(member).ResolvedType = GetGlobalType("ImportMeta", 0, false);
        SymbolTables.GetMembers(owner).Set(member.Name, member);
        return importMetaMember = member;
    }

    private Type ImportedQualifierType(Node node, Node import)
    {
        var importedType = GetTypeFromImportTypeNode(import);
        if (import.Name() == node || import.Name()?.RightSlot == node)
            return importedType;
        return GetResolvedSymbolOrNil(node) is { } part ? GetTypeOfSymbol(part) : ErrorType;
    }

    internal Type GetTypeOfNode(Node node)
    {
        if ((node.Flags & NodeFlags.InWithStatement) != 0)
            return ErrorType;
        if (node is SourceFile file && !IsExternalOrCommonJSModule(file))
            return ErrorType;
        // A typeof import() is a type query as a whole. Its individual
        // identifiers follow the ordinary location rules in the checker.
        if (ImportTypeOfQualifier(node) is { IsTypeOf: false } import)
            return ImportedQualifierType(node, import);
        var (classDecl, isImplements) = TryGetClassImplementingOrExtendingHeritageClauseElement(node);
        var classType = classDecl is not null ? GetDeclaredTypeOfClassOrInterface(GetSymbolOfDeclaration(classDecl)!) : null;
        if (IsPartOfTypeNode(node))
        {
            var typeFromTypeNode = GetTypeFromTypeNode(node);
            return classType is not null ? GetTypeWithThisArgument(typeFromTypeNode, classType.AsInterfaceType()!.ThisType, false) : typeFromTypeNode;
        }
        if (IsExpressionNode(node))
            return GetRegularTypeOfExpression(node);
        if (classType is not null && !isImplements)
        {
            var baseType = FirstOrNil(GetBaseTypes(classType));
            return baseType is not null ? GetTypeWithThisArgument(baseType, classType.AsInterfaceType()!.ThisType, false) : ErrorType;
        }
        if (IsTypeDeclaration(node))
            return GetDeclaredTypeOfSymbol(GetSymbolOfDeclaration(node)!);
        if (IsTypeDeclarationName(node))
        {
            var symbol = GetSymbolAtLocation(node, false);
            return symbol is not null ? GetDeclaredTypeOfSymbol(symbol) : ErrorType;
        }
        if (IsBindingElement(node))
            return GetTypeForVariableLikeDeclaration(node, true, CheckMode.Normal) ?? ErrorType;
        if (IsDeclaration(node))
        {
            var symbol = GetSymbolOfDeclaration(node);
            return symbol is not null ? GetTypeOfSymbol(symbol) : ErrorType;
        }
        if (IsDeclarationNameOrImportPropertyName(node))
        {
            var symbol = GetSymbolAtLocation(node, false);
            return symbol is not null ? GetTypeOfSymbol(symbol) : ErrorType;
        }
        if (IsBindingPattern(node))
            return GetTypeForVariableLikeDeclaration(node.Parent!, true, CheckMode.Normal) ?? ErrorType;
        if (IsInRightSideOfImportOrExportAssignment(node))
        {
            var symbol = GetSymbolAtLocation(node, false);
            if (symbol is not null)
            {
                var declaredType = GetDeclaredTypeOfSymbol(symbol);
                return !IsErrorType(declaredType) ? declaredType : GetTypeOfSymbol(symbol);
            }
        }
        return ErrorType;
    }

    private Type GetRegularTypeOfExpression(Node expr)
    {
        if (IsRightSideOfQualifiedNameOrPropertyAccess(expr))
            expr = expr.Parent!;
        return GetRegularTypeOfLiteralType(GetTypeOfExpression(expr));
    }

    internal static bool IsModuleSpecifierLiteral(Node node) =>
        IsStringLiteralLike(node) && node.Parent is { } parent &&
        (parent.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration && parent.ModuleSpecifierSlot == node ||
         parent.Kind == Kind.ExternalModuleReference && parent.Parent?.Kind == Kind.ImportEqualsDeclaration && parent.Expression() == node ||
         parent.Kind == Kind.LiteralType && parent.Parent is { Kind: Kind.ImportType } import && import.Type() == parent ||
         IsImportCall(parent) && parent.ArgumentsList is [var specifier, ..] && specifier == node);

    internal Symbol? GetSymbolAtLocation(Node node, bool ignoreErrors)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node is SourceFile sourceFile)
            return IsExternalOrCommonJSModule(sourceFile) ? GetMergedSymbol(node.Symbol()) : null;
        if ((node.Flags & NodeFlags.InWithStatement) != 0)
            return null;
        if (ImportTypeOfQualifier(node) is { } import)
        {
            GetTypeFromImportTypeNode(import);
            return GetResolvedSymbolOrNil(node);
        }
        var parent = node.Parent!;
        var grandParent = parent.Parent;
        if (IsIntrinsicJsxTag(node))
        {
            if (GetJsxType("IntrinsicElements", node) is not { } elements)
                return null;
            return GetPropertyOfType(elements, node.Text) ?? GetApplicableIndexSymbol(elements, GetStringLiteralType(node.Text)) ??
                (GetTypeOfPropertyOrIndexSignatureOfType(elements, node.Text) is not null ? elements.Symbol : null);
        }
        if (IsDeclarationNameOrImportPropertyName(node))
        {
            var parentSymbol = GetSymbolOfDeclaration(parent);
            if (IsImportOrExportSpecifier(parent) && parent.PropertyName() == node && parentSymbol is not null && (parentSymbol.Flags & SymbolFlags.Alias) != 0)
                return GetImmediateAliasedSymbol(parentSymbol);
            return parentSymbol;
        }
        if (IsLiteralComputedPropertyDeclarationName(node))
            return GetSymbolOfDeclaration(grandParent!);
        if (IsIdentifier(node))
        {
            if (parent.Kind == Kind.MetaProperty && parent.Name() == node)
                return (parent.OperatorKind, node.Text) switch
                {
                    (Kind.NewKeyword, "target") => CheckNewTargetMetaProperty(parent).Symbol,
                    (Kind.ImportKeyword, "meta") => GetImportMetaMember(),
                    _ => null,
                };
            if (IsInRightSideOfImportOrExportAssignment(node))
            {
                if ((node.Parent?.Kind is Kind.QualifiedName or Kind.ImportEqualsDeclaration))
                    return GetImportEqualsEntity(node, ignoreErrors: true);
                return GetSymbolOfNameOrPropertyAccessExpression(node);
            }
            if (IsBindingElement(parent) && grandParent is not null && IsObjectBindingPattern(grandParent) && node == parent.PropertyName())
            {
                var typeOfPattern = GetTypeOfNode(grandParent);
                if (GetPropertyOfType(typeOfPattern, node.Text) is { } propertyDeclaration)
                    return propertyDeclaration;
            }
        }
        switch (node.Kind)
        {
            case Kind.Identifier:
            case Kind.PrivateIdentifier:
            case Kind.PropertyAccessExpression:
            case Kind.QualifiedName:
                if (!IsThisInTypeQuery(node))
                    return GetSymbolOfNameOrPropertyAccessExpression(node);
                goto case Kind.ThisKeyword;
            case Kind.ThisKeyword:
            {
                var container = GetThisContainer(node, false, false);
                if (IsFunctionLike(container))
                {
                    var sig = GetSignatureFromDeclaration(container);
                    if (sig.ThisParameter is not null)
                        return sig.ThisParameter;
                }
                if (IsInExpressionContext(node))
                    return CheckExpression(node).Symbol;
                return GetTypeFromThisTypeNode(node).Symbol;
            }
            case Kind.ThisType:
                return GetTypeFromThisTypeNode(node).Symbol;
            case Kind.SuperKeyword:
            case Kind.MetaProperty:
                return CheckExpression(node).Symbol;
            case Kind.ImportType when node.Type() is { Kind: Kind.LiteralType, ExpressionSlot: { } specifier }:
                return GetSymbolAtLocation(specifier, ignoreErrors);
            case Kind.StringLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
                if (IsModuleSpecifierLiteral(node))
                    return ResolveImportModule(node, reportErrors: !ignoreErrors);
                goto case Kind.NumericLiteral;
            case Kind.NumericLiteral:
            {
                Type? objectType = null;
                if (parent.Kind == Kind.ElementAccessExpression && parent.ArgumentExpression() == node)
                    objectType = GetTypeOfExpression(parent.Expression()!);
                else if (parent.Kind == Kind.LiteralType && grandParent?.Kind == Kind.IndexedAccessType)
                {
                    objectType = GetTypeFromTypeNode(grandParent.Type()!);
                }
                return objectType is not null ? GetPropertyOfType(objectType,
                    node.Text) : null;
            }
        }
        return null;
    }

    private Symbol? GetImmediateAliasedSymbol(Symbol symbol)
    {
        var links = AliasSymbolLinksOf(symbol);
        if (links.ImmediateTarget is null)
        {
            var node = GetDeclarationOfAliasSymbol(symbol);
            links.ImmediateTarget = node is not null ? GetTargetOfAliasDeclaration(node, true) : null;
        }
        return links.ImmediateTarget;
    }

    private Symbol? GetApplicableIndexSymbol(Type type, Type keyType)
    {
        var info = GetApplicableIndexInfo(type, keyType);
        if (info is null || info == anyBaseTypeIndexInfo)
            return null;
        if (info.IndexSymbol is not null)
            return info.IndexSymbol;
        List<Node> declarations = info.Declaration is { } declaration
            ? [declaration]
            : [.. GetApplicableIndexInfos(type, keyType).Select(static i => i.Declaration).OfType<Node>()];
        if (declarations.Count == 0)
            return null;
        var symbol = NewSymbolEx(SymbolFlags.Property, InternalSymbolName.Index, CheckFlags.IndexSymbol);
        symbol.Declarations = declarations;
        symbol.ValueDeclaration = declarations[0];
        symbol.Parent = type.Symbol;
        ValueSymbolLinksOf(symbol).ResolvedType = info.ValueType;
        return info.IndexSymbol = symbol;
    }

    // getSymbolOfNameOrPropertyAccessExpression, for the names the profile has: entity names in
    // types and heritage clauses resolve as types (or namespaces); in expressions, identifiers
    // are resolved and property accesses are checked.
    private Symbol? GetSymbolOfNameOrPropertyAccessExpression(Node name)
    {
        if (IsDeclarationName(name))
            return GetSymbolOfNode(name.Parent!);
        if (IsRightSideOfQualifiedNameOrPropertyAccess(name))
            name = name.Parent!;
        if (name.Parent?.Kind == Kind.ExportAssignment && IsEntityNameExpression(name))
        {
            // An export assignment can name a value, type, namespace or alias.
            // If it is an ordinary property access, fall through to expression checking.
            var target = ResolveEntityName(name, SymbolFlags.Value | SymbolFlags.Type | SymbolFlags.Namespace | SymbolFlags.Alias,
                true, false, null);
            if (target is not null && target != unknownSymbol)
                return target;
        }
        if (IsExpressionNode(name) || IsHeritageClauseElementExpression(name))
        {
            if (IsHeritageClauseElementExpression(name))
            {
                var heritageMeaning = name.Parent!.Parent!.OperatorKind == Kind.ImplementsKeyword || IsInterfaceDeclaration(name.Parent.Parent.Parent!)
                    ? SymbolFlags.Type
                    : SymbolFlags.Value;
                var heritageSymbol = ResolveEntityName(name, heritageMeaning, true, true, null);
                if (heritageSymbol is not null)
                    return heritageSymbol;
            }
            if (IsIdentifier(name))
            {
                // Value lookup skips a local ExportValue marker and returns the
                // declaration's exported symbol. Keep aliases at the use site.
                var symbol = NodeIsMissing(name) ? null : ResolveEntityName(name, SymbolFlags.Value, true, true, null);
                return symbol != unknownSymbol ? symbol : null;
            }
            if (IsPrivateIdentifier(name))
                return GetSymbolForPrivateIdentifierExpression(name);
            if (name.Kind is Kind.PropertyAccessExpression or Kind.QualifiedName)
            {
                var links = SymbolNodeLinksOf(name);
                if (links.ResolvedSymbol is not null)
                    return links.ResolvedSymbol;
                if (name.Kind == Kind.PropertyAccessExpression)
                {
                    CheckPropertyAccessExpression(name, CheckMode.Normal, false);
                    if (links.ResolvedSymbol is null && !IsPrivateIdentifier(name.Name()))
                        links.ResolvedSymbol = GetApplicableIndexSymbol(CheckExpressionCached(name.Expression()!), GetLiteralTypeFromPropertyName(name.Name()!));
                }
                else
                    CheckQualifiedName(name, CheckMode.Normal);
                return links.ResolvedSymbol;
            }
        }
        else if (IsTypeReferenceIdentifier(name))
        {
            var meaning = name.Parent!.Kind == Kind.TypeReference ? SymbolFlags.Type : SymbolFlags.Namespace;
            var symbol = ResolveEntityName(name, meaning, true, true, null);
            if (symbol is not null && symbol != unknownSymbol)
                return symbol;
            return IsNameOfHeritageClauseTypeReference(name) ? null : GetUnresolvedSymbolForEntityName(name);
        }
        if (name.Parent!.Kind == Kind.TypePredicate)
            return ResolveEntityName(name, SymbolFlags.FunctionScopedVariable, true, false, null);
        return null;
    }

    private static bool IsHeritageClauseElementExpression(Node node) =>
        node.Parent?.Kind == Kind.ExpressionWithTypeArguments && node.Parent.Expression() == node && IsHeritageClause(node.Parent.Parent);

    internal static bool IsNameOfHeritageClauseTypeReference(Node node)
    {
        while (node.Parent?.Kind == Kind.QualifiedName)
            node = node.Parent;
        return node.Parent is { Kind: Kind.TypeReference, Parent.Kind: Kind.HeritageClause } reference &&
            reference.Name() == node;
    }

    private static bool IsTypeReferenceIdentifier(Node node)
    {
        while (node.Parent?.Kind == Kind.QualifiedName)
            node = node.Parent;
        return node.Parent?.Kind == Kind.TypeReference;
    }
}
