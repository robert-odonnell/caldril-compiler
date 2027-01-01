// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkCallExpression, isSymbolOrSymbolForCall, getResolvedSignature, resolveSignature,
// resolveCallExpression, resolveNewExpression, someSignature, resolveTaggedTemplateExpression,
// checkTaggedTemplateExpression, resolveCall, CallState, reorderCandidates,
// signatureHasLiteralTypes, getOptionalCallSignature, chooseOverload, hasCorrectArity,
// acceptsVoid, hasCorrectTypeArgumentArity, checkTypeArguments, isSignatureApplicable,
// getThisArgumentOfCall, getThisArgumentType, getEffectiveCheckNode, inferTypeArguments,
// getCandidateForOverloadFailure, pickLongestCandidateSignature, getLongestCandidateIndex,
// getTypeArgumentsFromNodes, inferSignatureInstantiationForOverloadFailure,
// createUnionOfSignaturesForOverloadFailure, createCombinedSymbolFromTypes,
// createCombinedSymbolForOverloadFailure, getRestTypeOfSignature, tryGetRestTypeOfSignature,
// resolveUntypedCall, resolveErrorCall, isUntypedFunctionCall, isGenericFunctionReturningFunction,
// skippedGenericFunction, getEffectiveCallArguments, getSpreadArgumentIndex,
// createSyntheticExpression, callLikeExpressionMayHaveTypeArguments.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Checker.CallResolution.cs reports call diagnostics.
// Decorators are resolved in Checker.Decorators.cs.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed class CallState
{
    public Node Node = null!;
    public IReadOnlyList<Node> TypeArguments = [];
    public IReadOnlyList<Node> Args = [];
    public List<Signature> Candidates = [];
    public CheckMode ArgCheckMode;
    public bool IsSingleNonGenericCandidate;
    public bool SignatureHelpTrailingComma;
    public List<Signature>? CandidatesForArgumentError;
    public Signature? CandidateForArgumentArityError;
    public Signature? CandidateForTypeArgumentError;
    public bool RecursiveResolution;
}

internal enum RelationKind
{
    Identity,
    StrictSubtype,
    Subtype,
    Assignable,
    Comparable,
}

internal sealed partial class Checker
{
    private readonly Dictionary<Node, List<Node>> effectiveCallArguments = [];

    private Type CheckCallExpression(Node node, CheckMode checkMode)
    {
        CheckGrammarTypeArguments(node, node.TypeArgumentsList);
        var signature = GetResolvedSignature(node, checkMode);
        if (signature == resolvingSignature)
            return silentNeverType;
        if (node.Expression()?.Kind == Kind.SuperKeyword)
            return VoidType;
        if (node.Kind == Kind.NewExpression)
        {
            var declaration = signature.Declaration;
            if (declaration is not null && declaration.Kind is not (Kind.Constructor or Kind.ConstructSignature or Kind.ConstructorType))
            {
                // When resolved signature is a call signature (and not a construct signature) the result type is any
                if (noImplicitAny)
                    Error(node, Diagnostic.X_new_expression_whose_target_lacks_a_construct_signature_implicitly_has_an_any_type);
                return AnyType;
            }
        }
        var returnType = GetReturnTypeOfSignature(signature);
        if ((returnType.Flags & TypeFlags.ESSymbolLike) != 0 && IsSymbolOrSymbolForCall(node))
            return GetESSymbolLikeTypeForNode(WalkUpParenthesizedExpressions(node.Parent!));
        // Only a standalone, non-optional call can introduce an assertion into flow.
        if (IsCallExpression(node) && node.QuestionDotToken() is null && node.Parent?.Kind == Kind.ExpressionStatement &&
            (returnType.Flags & TypeFlags.Void) != 0 && GetTypePredicateOfSignature(signature) is not null)
        {
            var target = node.Expression()!;
            if (!IsDottedName(target))
                Error(target, Diagnostic.Assertions_require_the_call_target_to_be_an_identifier_or_qualified_name);
            else if (GetEffectsSignature(node) is null)
            {
                var diagnostic = Error(target, Diagnostic.Assertions_require_every_name_in_the_call_target_to_be_declared_with_an_explicit_type_annotation);
                GetTypeOfDottedName(target, diagnostic);
            }
        }
        return returnType;
    }

    private bool IsSymbolOrSymbolForCall(Node node)
    {
        if (!IsCallExpression(node))
            return false;
        var left = node.Expression()!;
        if (IsPropertyAccessExpression(left) && left.Name()!.Text == "for")
            left = left.Expression()!;
        if (!IsIdentifier(left) || left.Text != "Symbol")
            return false;
        var globalESSymbol = getGlobalESSymbolConstructorSymbolOrNil();
        if (globalESSymbol is null)
            return false;
        return globalESSymbol == ResolveName(left, "Symbol", SymbolFlags.Value, null, false, false);
    }

    internal Signature GetResolvedSignature(Node node, CheckMode checkMode) =>
        GetResolvedSignature(node, checkMode, null);

    private Signature GetResolvedSignature(Node node, CheckMode checkMode, SignatureHelpRequest? help)
    {
        var links = SignatureLinksOf(node);
        var cached = links.ResolvedSignature;
        if (cached is not null && cached != resolvingSignature && help is null)
            return cached;
        var saveResolutionStart = resolutionStart;
        if (cached is null)
            resolutionStart = typeResolutions.Count;
        links.ResolvedSignature = resolvingSignature;
        var result = ResolveSignature(node, checkMode, help);
        resolutionStart = saveResolutionStart;
        if (result != resolvingSignature)
        {
            if (links.ResolvedSignature != resolvingSignature)
                result = links.ResolvedSignature!;
            // If signature resolution originated in control flow type analysis (for example to compute the
            // assigned type in a flow assignment) we don't cache the result as it may be based on temporary
            // types from the control flow analysis.
            links.ResolvedSignature = flowLoopStack.Count == 0 ? result : cached;
        }
        return result;
    }

    private Signature ResolveSignature(Node node, CheckMode checkMode, SignatureHelpRequest? help) => node.Kind switch
    {
        Kind.CallExpression => ResolveCallExpression(node, checkMode, help),
        Kind.NewExpression => ResolveNewExpression(node, checkMode, help),
        Kind.BinaryExpression when IsInstanceOfExpression(node) => ResolveInstanceOfExpression(node, checkMode),
        Kind.TaggedTemplateExpression => ResolveTaggedTemplateExpression(node, checkMode),
        Kind.Decorator => ResolveDecorator(node, checkMode),
        Kind.JsxOpeningElement or Kind.JsxSelfClosingElement or Kind.JsxOpeningFragment => ResolveJsxOpeningLikeElement(node, checkMode),
        _ => ResolveErrorCall(node),
    };

    // resolveCallExpression: Checker.CallResolution.cs.

    private static Node? GetClassExtendsHeritageElement(Node? node)
    {
        var clause = node?.HeritageClausesList?.FirstOrDefault(static c => c.OperatorKind == Kind.ExtendsKeyword);
        return clause?.TypesList?.FirstOrDefault();
    }

    // resolveNewExpression: Checker.CallResolution.cs.

    private static Node? GetClassLikeDeclarationOfSymbol(Symbol symbol) =>
        symbol.Declarations?.FirstOrDefault(IsClassLike);

    private static bool SomeSignature(IReadOnlyList<Signature> signatures, Func<Signature, bool> f)
    {
        foreach (var sig in signatures)
        {
            if (sig.Composite is { IsUnion: true } composite && composite.Signatures.Any(f) || sig.Composite is null && f(sig))
                return true;
        }
        return false;
    }

    // resolveTaggedTemplateExpression: Checker.CallResolution.cs.

    private Type CheckTaggedTemplateExpression(Node node)
    {
        if (node.QuestionDotToken() is not null || (node.Flags & NodeFlags.OptionalChain) != 0)
            GrammarErrorOnNode(node.TemplateSlotNode!, Diagnostic.TaggedTemplateInOptionalChain);
        CheckGrammarTypeArguments(node, node.TypeArgumentsList);
        return GetReturnTypeOfSignature(GetResolvedSignature(node, CheckMode.Normal));
    }

    // resolveCall: Checker.CallResolution.cs.

    private static bool IsSuperCall(Node node) => node.Kind == Kind.CallExpression && node.Expression()!.Kind == Kind.SuperKeyword;

    private List<Signature> ReorderCandidates(IReadOnlyList<Signature> signatures, SignatureFlags callChainFlags)
    {
        Node? lastParent = null;
        Symbol? lastSymbol = null;
        var index = 0;
        var cutoffIndex = 0;
        var specializedIndex = -1;
        var result = new List<Signature>(signatures.Count);
        foreach (var sig in signatures)
        {
            var signature = sig;
            Symbol? symbol = null;
            Node? parent = null;
            if (signature.Declaration is not null)
            {
                symbol = GetSymbolOfDeclaration(signature.Declaration);
                parent = signature.Declaration.Parent;
            }
            if (lastSymbol is null || symbol == lastSymbol)
            {
                if (lastParent is not null && parent == lastParent)
                {
                    index++;
                }
                else
                {
                    lastParent = parent;
                    index = cutoffIndex;
                }
            }
            else
            {
                index = result.Count;
                cutoffIndex = result.Count;
                lastParent = parent;
            }
            lastSymbol = symbol;
            int spliceIndex;
            if ((signature.Flags & SignatureFlags.HasLiteralTypes) != 0)
            {
                specializedIndex++;
                spliceIndex = specializedIndex;
                cutoffIndex++;
            }
            else
            {
                spliceIndex = index;
            }
            if (callChainFlags != 0)
                signature = GetOptionalCallSignature(signature, callChainFlags);
            result.Insert(Math.Min(spliceIndex, result.Count), signature);
        }
        return result;
    }

    private Signature GetOptionalCallSignature(Signature signature, SignatureFlags callChainFlags)
    {
        if ((signature.Flags & SignatureFlags.CallChainFlags) == callChainFlags)
            return signature;
        var key = (signature, callChainFlags == SignatureFlags.IsInnerCallChain ? "inner" : "outer");
        if (cachedSignatures.TryGetValue(key, out var cached))
            return cached;
        var result = CloneSignature(signature);
        result.Flags |= callChainFlags;
        cachedSignatures[key] = result;
        return result;
    }

    private Signature? ChooseOverload(CallState s, RelationKind relation)
    {
        s.CandidatesForArgumentError = null;
        s.CandidateForArgumentArityError = null;
        s.CandidateForTypeArgumentError = null;
        if (s.IsSingleNonGenericCandidate)
        {
            var candidate = s.Candidates[0];
            if (s.TypeArguments.Count != 0 || !HasCorrectArity(s.Node, s.Args, candidate, s.SignatureHelpTrailingComma))
                return null;
            return IsApplicableCandidate(s, candidate, relation, CheckMode.Normal) ? candidate : null;
        }
        for (var candidateIndex = 0; candidateIndex < s.Candidates.Count; candidateIndex++)
        {
            var candidate = s.Candidates[candidateIndex];
            if (!HasCorrectTypeArgumentArity(candidate, s.TypeArguments) || !HasCorrectArity(s.Node, s.Args, candidate, s.SignatureHelpTrailingComma))
                continue;
            Signature checkCandidate;
            InferenceContext? inferenceContext = null;
            if (candidate.TypeParameters is { Count: > 0 } typeParameters)
            {
                List<Type>? typeArgumentTypes;
                if (s.TypeArguments.Count != 0)
                {
                    typeArgumentTypes = CheckTypeArguments(candidate, s.TypeArguments);
                    if (typeArgumentTypes is null)
                    {
                        s.CandidateForTypeArgumentError = candidate;
                        continue;
                    }
                }
                else
                {
                    var inferenceFlags = s.RecursiveResolution && s.Candidates.Count == 1 ? InferenceFlags.NoConstraintChecks : InferenceFlags.None;
                    inferenceContext = NewInferenceContext(typeParameters, candidate, inferenceFlags, null);
                    typeArgumentTypes = InferTypeArguments(s.Node, candidate, s.Args, s.ArgCheckMode | CheckMode.SkipGenericFunctions, inferenceContext);
                    if ((inferenceContext.Flags & InferenceFlags.SkippedGenericFunction) != 0)
                        s.ArgCheckMode |= CheckMode.SkipGenericFunctions;
                }
                if (!TryInstantiateCandidate(s, candidate, typeArgumentTypes, inferenceContext, out checkCandidate))
                    continue;
            }
            else
            {
                checkCandidate = candidate;
            }
            if (!IsApplicableCandidate(s, checkCandidate, relation, s.ArgCheckMode))
                continue;
            if (s.ArgCheckMode != 0)
            {
                s.ArgCheckMode = CheckMode.Normal;
                if (inferenceContext is not null)
                {
                    var typeArgumentTypes = InferTypeArguments(s.Node, candidate, s.Args, s.ArgCheckMode, inferenceContext);
                    if (!TryInstantiateCandidate(s, candidate, typeArgumentTypes, inferenceContext, out checkCandidate))
                        continue;
                }
                if (!IsApplicableCandidate(s, checkCandidate, relation, s.ArgCheckMode))
                    continue;
            }
            s.Candidates[candidateIndex] = checkCandidate;
            return checkCandidate;
        }
        return null;
    }

    // Both the speculative pass and its contextual retry can turn a generic
    // rest parameter into a fixed tuple. Remember the instantiated arity on failure.
    private bool TryInstantiateCandidate(CallState state, Signature candidate, List<Type> arguments,
        InferenceContext? context, out Signature instantiated)
    {
        instantiated = GetSignatureInstantiation(candidate, arguments, false, context?.InferredTypeParameters);
        if (GetNonArrayRestType(candidate) is null ||
            HasCorrectArity(state.Node, state.Args, instantiated, state.SignatureHelpTrailingComma))
            return true;
        state.CandidateForArgumentArityError = instantiated;
        return false;
    }

    // Inference and applicability check the same prefix one argument at a
    // time. Only a non-array rest consumes the remainder as one spread.
    private (int IndividualCount, Type? RestType) GetArgumentPartition(Signature signature, int count)
    {
        var rest = GetNonArrayRestType(signature);
        return (rest is null ? count : Math.Min(GetParameterCount(signature) - 1, count), rest);
    }

    private bool HasCorrectArity(Node node, IReadOnlyList<Node> args, Signature signature, bool signatureHelpTrailingComma)
    {
        // A JSX element always supplies the properties object. Any following
        // context and updater parameters are provided by the framework.
        if (node.Kind is Kind.JsxOpeningElement or Kind.JsxSelfClosingElement or Kind.JsxOpeningFragment)
            return true;
        int argCount;
        var callIsIncomplete = false;
        var effectiveParameterCount = GetParameterCount(signature);
        var effectiveMinimumArguments = GetMinArgumentCount(signature);
        if (node.Kind == Kind.Decorator)
            argCount = DecoratorArgumentCount(node, signature);
        else if (node.Kind == Kind.TaggedTemplateExpression)
        {
            argCount = args.Count;
        }
        else if (node.Kind == Kind.NewExpression && node.ArgumentsList is null)
        {
            return GetMinArgumentCount(signature) == 0;
        }
        else
        {
            argCount = signatureHelpTrailingComma ? args.Count + 1 : args.Count;
            var spreadArgIndex = GetSpreadArgumentIndex(args);
            if (spreadArgIndex >= 0)
                return spreadArgIndex >= GetMinArgumentCount(signature) && (HasEffectiveRestParameter(signature) || spreadArgIndex < GetParameterCount(signature));
        }
        if (!HasEffectiveRestParameter(signature) && argCount > effectiveParameterCount)
            return false;
        if (callIsIncomplete || argCount >= effectiveMinimumArguments)
            return true;
        for (var i = argCount; i < effectiveMinimumArguments; i++)
        {
            var t = GetTypeAtPosition(signature, i);
            if (ClosesCursor(signature))
                continue;
            if ((FilterType(t, static u => (u.Flags & TypeFlags.Void) != 0).Flags & TypeFlags.Never) != 0)
                return false;
        }
        return true;
    }

    // `it.return()` and `it.return(undefined)` of an Iterator<T> whose completion type is not known: the library's parameter is
    // never, so no value can be sent as that type, but the iterator can be closed without one.
    internal bool ClosesCursor(Signature signature) => signature.Parameters is [var only] && signature.Declaration is { Parent: { Kind: Kind.InterfaceDeclaration } holder } method &&
        method.Name()?.Text == "return" &&
        IsSourceFileDefaultLibrary(GetSourceFileOfNode(method)) && holder.Name()?.Text is "Iterator" or "AsyncIterator" && (GetTypeOfSymbol(only).Flags & TypeFlags.Never) != 0;

    // No explicit type arguments means the call may infer them.
    private static bool HasCorrectTypeArgumentArity(Signature signature, IReadOnlyList<Node> typeArguments) =>
        typeArguments.Count == 0 || GetTypeArgumentArity(signature.TypeParameters).Accepts(typeArguments.Count);

    // checkTypeArguments: Checker.CallResolution.cs.

    // isSignatureApplicable: Checker.CallResolution.cs.

    private static bool IsSuperProperty(Node node) => IsAccessExpression(node) && node.Expression()!.Kind == Kind.SuperKeyword;

    private static Node? GetThisArgumentOfCall(Node node)
    {
        if (node.Kind == Kind.BinaryExpression)
            return node.RightSlot;
        Node? expression = node.Kind switch
        {
            Kind.CallExpression => node.Expression(),
            Kind.TaggedTemplateExpression or Kind.Decorator => node.Expression(),
            _ => null,
        };
        if (expression is not null)
        {
            var callee = SkipOuterExpressions(expression);
            if (IsAccessExpression(callee))
                return callee.Expression();
        }
        return null;
    }

    private static Node SkipOuterExpressions(Node node)
    {
        while (node.Kind is Kind.ParenthesizedExpression or Kind.TypeAssertionExpression or Kind.AsExpression or Kind.SatisfiesExpression or Kind.NonNullExpression or Kind.PartiallyEmittedExpression)
            node = node.Expression()!;
        return node;
    }

    private Type GetThisArgumentType(Node? node)
    {
        if (node is null)
            return VoidType;
        var thisArgumentType = CheckExpression(node);
        if (node.Parent is { } parent && IsOptionalChainRoot(parent))
            return GetNonNullableType(thisArgumentType);
        if (node.Parent is { } p && IsOptionalChain(p))
            return RemoveOptionalTypeMarker(thisArgumentType);
        return thisArgumentType;
    }

    private List<Type> InferTypeArguments(Node node, Signature signature, IReadOnlyList<Node> args, CheckMode checkMode, InferenceContext context)
    {
        if (node.Kind is Kind.JsxOpeningElement or Kind.JsxSelfClosingElement)
        {
            var props = GetJsxPropsType(signature, node);
            var actual = CheckExpressionWithContextualType(node.Initializer()!, props, context, checkMode);
            InferTypes(context.Inferences, actual, props, InferencePriority.None, false);
            return GetInferredTypes(context);
        }
        var typeParameters = signature.TypeParameters ?? [];
        var skipBindingPatterns = typeParameters.All(p => GetDefaultFromTypeParameter(p) is not null);
        var contextualType = GetContextualType(node, skipBindingPatterns ? ContextFlags.SkipBindingPatterns : ContextFlags.None);
        if (contextualType is not null)
        {
            var inferenceTargetType = GetReturnTypeOfSignature(signature);
            if (CouldContainTypeVariables(inferenceTargetType))
            {
                var outerContext = GetInferenceContext(node);
                var isFromBindingPattern = !skipBindingPatterns && GetContextualType(node, ContextFlags.SkipBindingPatterns) != contextualType;
                if (!isFromBindingPattern)
                {
                    var outerMapper = GetMapperFromContext(CloneInferenceContext(outerContext, InferenceFlags.NoDefault));
                    var instantiatedType = InstantiateType(contextualType, outerMapper)!;
                    var contextualSignature = GetSingleCallSignature(instantiatedType);
                    var inferenceSourceType = contextualSignature?.TypeParameters is { Count: > 0 } contextualTypeParameters
                        ? GetOrCreateTypeFromSignature(GetSignatureInstantiationWithoutFillingInTypeArguments(contextualSignature, contextualTypeParameters))
                        : instantiatedType;
                    InferTypes(context.Inferences, inferenceSourceType, inferenceTargetType, InferencePriority.ReturnType, false);
                }
                var returnContext = NewInferenceContext(typeParameters, signature, context.Flags, null);
                var outerReturnMapper = outerContext is not null ? CreateOuterReturnMapper(outerContext) : null;
                var returnSourceType = InstantiateType(contextualType, outerReturnMapper)!;
                InferTypes(returnContext.Inferences, returnSourceType, inferenceTargetType, InferencePriority.ReturnType, false);
                context.ReturnMapper = returnContext.Inferences.Any(HasInferenceCandidates) ? GetMapperFromContext(CloneInferredPartOfContext(returnContext)) : null;
            }
        }
        var (argCount, restType) = GetArgumentPartition(signature, args.Count);
        if (restType is not null && (restType.Flags & TypeFlags.TypeParameter) != 0)
        {
            var info = context.Inferences.FirstOrDefault(i => i.TypeParameter == restType);
            if (info is not null && !args.Skip(argCount).Any(IsSpreadArgument))
                info.ImpliedArity = args.Count - argCount;
        }
        var thisType = GetThisTypeOfSignature(signature);
        if (thisType is not null && CouldContainTypeVariables(thisType))
        {
            var thisArgumentNode = GetThisArgumentOfCall(node);
            InferTypes(context.Inferences, GetThisArgumentType(thisArgumentNode), thisType, InferencePriority.None, false);
        }
        for (var i = 0; i < argCount; i++)
        {
            var arg = args[i];
            if (arg.Kind != Kind.OmittedExpression)
            {
                var paramType = GetTypeAtPosition(signature, i);
                if (CouldContainTypeVariables(paramType))
                {
                    var argType = CheckExpressionWithContextualType(arg, paramType, context, checkMode);
                    InferTypes(context.Inferences, argType, paramType, InferencePriority.None, false);
                }
            }
        }
        if (restType is not null && CouldContainTypeVariables(restType))
        {
            var spreadType = GetSpreadArgumentType(args, argCount, args.Count, restType, context, checkMode);
            InferTypes(context.Inferences, spreadType, restType, InferencePriority.None, false);
        }
        return GetInferredTypes(context);
    }

    private Signature GetCandidateForOverloadFailure(Node node, List<Signature> candidates, IReadOnlyList<Node> args, bool hasCandidatesOutArray, CheckMode checkMode)
    {
        if (hasCandidatesOutArray || candidates.Count == 1 || candidates.Any(static s => s.TypeParameters is { Count: > 0 }))
            return PickLongestCandidateSignature(node, candidates, args, checkMode);
        return CreateUnionOfSignaturesForOverloadFailure(candidates);
    }

    private Signature PickLongestCandidateSignature(Node node, List<Signature> candidates, IReadOnlyList<Node> args, CheckMode checkMode)
    {
        var bestIndex = GetLongestCandidateIndex(candidates, apparentArgumentCount ?? args.Count);
        var candidate = candidates[bestIndex];
        var typeParameters = candidate.TypeParameters;
        if (typeParameters is not { Count: > 0 })
            return candidate;
        var typeArgumentNodes = CallLikeExpressionMayHaveTypeArguments(node) ? node.TypeArguments() : [];
        var instantiated = typeArgumentNodes.Count != 0
            ? CreateSignatureInstantiation(candidate, GetTypeArgumentsForOverloadFailure(typeArgumentNodes, typeParameters))
            : InferSignatureInstantiationForOverloadFailure(node, typeParameters, candidate, args, checkMode);
        candidates[bestIndex] = instantiated;
        return instantiated;
    }

    private static bool CallLikeExpressionMayHaveTypeArguments(Node node) =>
        node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or
            Kind.JsxOpeningElement or Kind.JsxSelfClosingElement;

    private int GetLongestCandidateIndex(List<Signature> candidates, int argsCount)
    {
        var maxParamsIndex = -1;
        var maxParams = -1;
        for (var i = 0; i < candidates.Count; i++)
        {
            var candidate = candidates[i];
            var paramCount = GetParameterCount(candidate);
            if (HasEffectiveRestParameter(candidate) || paramCount >= argsCount)
                return i;
            if (paramCount > maxParams)
            {
                maxParams = paramCount;
                maxParamsIndex = i;
            }
        }
        return maxParamsIndex;
    }

    // Failed calls truncate extras and may recover from constraints. Successful
    // instantiations instead substitute earlier arguments into each default.
    private List<Type> GetTypeArgumentsForOverloadFailure(IReadOnlyList<Node> typeArgumentNodes, List<Type> typeParameters)
    {
        var typeArguments = typeArgumentNodes.Take(typeParameters.Count).Select(GetTypeFromTypeNode).ToList();
        while (typeArguments.Count < typeParameters.Count)
        {
            var tp = typeParameters[typeArguments.Count];
            typeArguments.Add(GetDefaultFromTypeParameter(tp) ?? GetConstraintOfTypeParameter(tp) ?? UnknownType);
        }
        return typeArguments;
    }

    private Signature InferSignatureInstantiationForOverloadFailure(Node node, List<Type> typeParameters, Signature candidate, IReadOnlyList<Node> args, CheckMode checkMode)
    {
        var inferenceContext = NewInferenceContext(typeParameters, candidate, InferenceFlags.None, null);
        var typeArgumentTypes = InferTypeArguments(node, candidate, args, checkMode | CheckMode.SkipContextSensitive | CheckMode.SkipGenericFunctions, inferenceContext);
        return CreateSignatureInstantiation(candidate, typeArgumentTypes);
    }

    private Signature CreateUnionOfSignaturesForOverloadFailure(List<Signature> candidates)
    {
        var thisParameters = candidates.Select(static c => c.ThisParameter).OfType<Symbol>().ToList();
        Symbol? thisParameter = null;
        if (thisParameters.Count != 0)
            thisParameter = CreateCombinedSymbolFromTypes(thisParameters, [.. thisParameters.Select(GetTypeOfParameter)]);
        var minArgumentCount = candidates.Min(static s => s.MinArgumentCount);
        var maxNonRestParam = candidates.Max(GetNonRestParameterCount);
        var parameters = new List<Symbol>(maxNonRestParam);
        for (var i = 0; i < maxNonRestParam; i++)
        {
            var symbols = candidates.Select(s =>
            {
                if (SignatureHasRestParameter(s))
                    return i < s.Parameters.Count - 1 ? s.Parameters[i] : s.Parameters[^1];
                return i < s.Parameters.Count ? s.Parameters[i] : null;
            }).OfType<Symbol>().ToList();
            parameters.Add(CreateCombinedSymbolFromTypes(symbols, [.. candidates.Select(s => TryGetTypeAtPosition(s, i)).OfType<Type>()]));
        }
        var restParameterSymbols = candidates.Select(s => SignatureHasRestParameter(s) ? s.Parameters[^1] : null).OfType<Symbol>().ToList();
        var flags = SignatureFlags.IsSignatureCandidateForOverloadFailure;
        if (restParameterSymbols.Count != 0)
        {
            var t = CreateArrayType(GetUnionTypeEx([.. candidates.Select(TryGetRestTypeOfSignature).OfType<Type>()], UnionReduction.Subtype, null, null));
            parameters.Add(CreateSymbolWithType(restParameterSymbols[0], t));
            flags |= SignatureFlags.HasRestParameter;
        }
        if (candidates.Any(static s => (s.Flags & SignatureFlags.HasLiteralTypes) != 0))
            flags |= SignatureFlags.HasLiteralTypes;
        return NewSignature(flags, candidates[0].Declaration, null, thisParameter, parameters, GetIntersectionType([.. candidates.Select(GetReturnTypeOfSignature)]), null, minArgumentCount);
    }

    private int GetNonRestParameterCount(Signature s) => s.Parameters.Count - (SignatureHasRestParameter(s) ? 1 : 0);

    private Symbol CreateCombinedSymbolFromTypes(List<Symbol> sources, List<Type> types) =>
        CreateSymbolWithType(sources[0], GetUnionTypeEx(types, UnionReduction.Subtype, null, null));

    internal Type GetRestTypeOfSignature(Signature signature) => TryGetRestTypeOfSignature(signature) ?? AnyType;

    internal Type? TryGetRestTypeOfSignature(Signature signature)
    {
        if (!SignatureHasRestParameter(signature))
            return null;
        var restType = GetTypeOfSymbol(signature.Parameters[^1]);
        if (IsTupleType(restType))
        {
            restType = GetRestTypeOfTupleType(restType);
            if (restType is null)
                return null;
        }
        return GetIndexTypeOfType(restType, NumberType);
    }

    private Signature ResolveUntypedCall(Node node)
    {
        // Even an invalid call must check and record references in its type arguments.
        if (CallLikeExpressionMayHaveTypeArguments(node))
            CheckSourceElements(node.TypeArguments());
        switch (node.Kind)
        {
            case Kind.JsxOpeningElement or Kind.JsxSelfClosingElement:
                CheckExpression(node.Initializer()!);
                break;
            case Kind.TaggedTemplateExpression:
                CheckExpression(node.TemplateSlotNode!);
                break;
            case Kind.BinaryExpression when IsInstanceOfExpression(node):
                CheckExpression(node.LeftSlot!);
                break;
            case Kind.CallExpression:
            case Kind.NewExpression:
                foreach (var argument in node.ArgumentsList ?? [])
                    CheckExpression(argument);
                break;
        }
        return anySignature;
    }

    private Signature ResolveErrorCall(Node node)
    {
        ResolveUntypedCall(node);
        return unknownSignature;
    }

    private bool IsUntypedFunctionCall(Type funcType, Type apparentFuncType, int numCallSignatures, int numConstructSignatures) =>
        IsTypeAny(funcType) || IsTypeAny(apparentFuncType) && (funcType.Flags & TypeFlags.TypeParameter) != 0 ||
        numCallSignatures == 0 && numConstructSignatures == 0 && (apparentFuncType.Flags & TypeFlags.Union) == 0 &&
        (GetReducedType(apparentFuncType).Flags & TypeFlags.Never) == 0 && IsTypeAssignableTo(funcType, globalFunctionType);

    private bool IsGenericFunctionReturningFunction(Signature signature) =>
        signature.TypeParameters is { Count: > 0 } && IsFunctionType(GetReturnTypeOfSignature(signature));

    private void SkippedGenericFunction(Node node, CheckMode checkMode)
    {
        if ((checkMode & CheckMode.Inferential) != 0)
        {
            var context = GetInferenceContext(node);
            if (context is not null)
                context.Flags |= InferenceFlags.SkippedGenericFunction;
        }
    }

    internal IReadOnlyList<Node> GetEffectiveCallArguments(Node node)
    {
        if (node.Kind == Kind.Decorator)
            return GetEffectiveDecoratorArguments(node);
        if (IsInstanceOfExpression(node))
            return [node.LeftSlot!];
        // Fragment inference sees an empty argument. Applicability then
        // checks the children against each candidate's instantiated props.
        if (node.Kind == Kind.JsxOpeningFragment)
            return [CreateSyntheticExpression(node, emptyFreshJsxObjectType, false, null)];
        if (node.Kind is Kind.JsxOpeningElement or Kind.JsxSelfClosingElement)
            return [node.Initializer()!];
        if (node.Kind == Kind.TaggedTemplateExpression)
        {
            if (effectiveCallArguments.TryGetValue(node, out var cachedArgs))
                return cachedArgs;
            var template = node.TemplateSlotNode!;
            var firstArg = CreateSyntheticExpression(template, getGlobalTemplateStringsArrayType(), false, null);
            List<Node> result = [firstArg];
            if (template.Kind == Kind.TemplateExpression)
                result.AddRange(GetTemplateSpans(template).Select(static span => span.Expression()!));
            effectiveCallArguments[node] = result;
            return result;
        }
        var args = (List<Node>?)node.ArgumentsList ?? [];
        var spreadIndex = GetSpreadArgumentIndex(args);
        if (spreadIndex >= 0)
        {
            if (effectiveCallArguments.TryGetValue(node, out var cachedArgs))
                return cachedArgs;
            var effectiveArgs = args.Take(spreadIndex).ToList();
            for (var i = spreadIndex; i < args.Count; i++)
            {
                var arg = args[i];
                var spreadType = arg.Kind == Kind.SpreadElement ? flowLoopStack.Count != 0 ? CheckExpression(arg.Expression()!) : CheckExpressionCached(arg.Expression()!) : null;
                if (spreadType is not null && IsTupleType(spreadType))
                {
                    var elementTypes = GetElementTypes(spreadType);
                    var elementInfos = spreadType.TargetTupleType().ElementInfos;
                    for (var j = 0; j < elementTypes.Count; j++)
                    {
                        var flags = elementInfos[j].Flags;
                        var syntheticType = (flags & ElementFlags.Rest) != 0 ? CreateArrayType(elementTypes[j]) : elementTypes[j];
                        effectiveArgs.Add(CreateSyntheticExpression(arg, syntheticType, (flags & ElementFlags.Variable) != 0, elementInfos[j].LabeledDeclaration));
                    }
                }
                else
                {
                    effectiveArgs.Add(arg);
                }
            }
            effectiveCallArguments[node] = effectiveArgs;
            return effectiveArgs;
        }
        return args;
    }

    private int GetSpreadArgumentIndex(IReadOnlyList<Node> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (IsSpreadArgument(args[i]))
                return i;
        }
        return -1;
    }

    private Node CreateSyntheticExpression(Node parent, Type t, bool isSpread, Node? tupleNameSource)
    {
        var result = new Node(Kind.SyntheticExpression, parent.Pos, parent.End) { Parent = parent };
        syntheticExpressions[result] = (t, isSpread, tupleNameSource);
        return result;
    }
}
