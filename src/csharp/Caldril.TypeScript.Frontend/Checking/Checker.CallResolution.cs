// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// resolveCallExpression, resolveNewExpression, getConstructorAccessibilityError,
// typeHasProtectedAccessibleBase, resolveTaggedTemplateExpression, resolveCall,
// reportCallResolutionErrors, addImplementationSuccessElaboration, isSignatureApplicable,
// maybeAddMissingAwaitInfo, checkTypeArguments, getArgumentArityError, isPromiseResolveArityError,
// getErrorNodeForCallNode, getTypeArgumentArityError, reportCannotInvokePossiblyNullOrUndefinedError,
// invocationErrorDetails, invocationError.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. These replace wave 1's versions, which resolved without reporting;
// chooseOverload, the inference of type arguments and the candidate for overload failure stay in
// Checker.Calls.cs. Signature help for calls and new expressions uses Checker.SignatureHelp.cs.
// Not translated: the
// "Are you missing a semicolon?" related
// information (it needs the scanner's trivia options), and the originating-import recovery of
// invocation errors (module resolution).

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    // Resolve ordinary calls, tags, decorators and Symbol.hasInstance in the
    // same order. An erroneous or untyped target still visits its arguments.
    // JSX and new expressions select construct signatures differently.
    private Signature? ResolveCallTarget(Node node, Type type, out Type apparent,
        out IReadOnlyList<Signature> calls, out int constructCount)
    {
        apparent = GetApparentType(type);
        if (IsErrorType(apparent))
        {
            calls = [];
            constructCount = 0;
            return ResolveErrorCall(node);
        }
        calls = GetSignaturesOfType(apparent, SignatureKind.Call);
        constructCount = GetSignaturesOfType(apparent, SignatureKind.Construct).Count;
        if (!IsUntypedFunctionCall(type, apparent, calls.Count, constructCount))
            return null;
        if (node.Kind == Kind.CallExpression && !IsErrorType(type) && node.TypeArgumentsList is not null)
            Error(node, Diagnostic.Untyped_function_calls_may_not_accept_type_arguments);
        return ResolveUntypedCall(node);
    }

    private Signature ResolveCallExpression(Node node, CheckMode checkMode, SignatureHelpRequest? help)
    {
        if (node.Expression()!.Kind == Kind.SuperKeyword)
        {
            var superType = CheckSuperExpression(node.Expression()!);
            if (IsTypeAny(superType))
            {
                foreach (var arg in node.ArgumentsList ?? [])
                {
                    // Still visit arguments so they get marked for visibility, etc
                    CheckExpression(arg);
                }
                return anySignature;
            }
            if (!IsErrorType(superType))
            {
                // In super call, the candidate signatures are the matching arity signatures of the base constructor function instantiated
                // with the type arguments specified in the extends clause.
                var baseTypeNode = GetClassExtendsHeritageElement(GetContainingClass(node));
                if (baseTypeNode is not null)
                {
                    var baseConstructors = GetInstantiatedConstructorsForTypeArguments(superType, baseTypeNode.TypeArguments(), baseTypeNode);
                    return ResolveCall(node, baseConstructors, checkMode, SignatureFlags.None, null, help);
                }
            }
            return ResolveUntypedCall(node);
        }
        if (IsImportCall(node))
            return ResolveUntypedCall(node);
        SignatureFlags callChainFlags;
        var funcType = CheckExpression(node.Expression()!);
        if (IsOptionalChain(node))
        {
            var nonOptionalType = GetOptionalExpressionType(funcType, node.Expression()!);
            if (nonOptionalType == funcType)
                callChainFlags = SignatureFlags.None;
            else if (IsOutermostOptionalChain(node))
                callChainFlags = SignatureFlags.IsOuterCallChain;
            else
                callChainFlags = SignatureFlags.IsInnerCallChain;
            funcType = nonOptionalType;
        }
        else
        {
            callChainFlags = SignatureFlags.None;
        }
        funcType = CheckNonNullTypeWithReporter(funcType, node.Expression()!, ReportCannotInvokePossiblyNullOrUndefinedError);
        if (funcType == silentNeverType)
            return silentNeverSignature;
        if (ResolveCallTarget(node, funcType, out var apparentType, out var callSignatures, out var numConstructSignatures) is { } fallback)
            return fallback;
        // If FuncExpr's apparent type(section 3.8.1) is a function type, the call is a typed function call.
        // TypeScript employs overload resolution in typed function calls in order to support functions
        // with multiple call signatures.
        if (callSignatures.Count == 0)
        {
            if (numConstructSignatures != 0)
                Error(node, Diagnostic.Value_of_type_0_is_not_callable_Did_you_mean_to_include_new, TypeToString(funcType));
            else
                InvocationError(node.Expression()!, apparentType, SignatureKind.Call, null);
            return ResolveErrorCall(node);
        }
        // When a call to a generic function is an argument to an outer call to a generic function for which
        // inference is in process, we have a choice to make. (See upstream's comment: the inner call is
        // deferred when no type arguments are given and a signature is generic and returns a function.)
        if ((checkMode & CheckMode.SkipGenericFunctions) != 0 && node.TypeArgumentsList is null && callSignatures.Any(IsGenericFunctionReturningFunction))
        {
            SkippedGenericFunction(node, checkMode);
            return resolvingSignature;
        }
        return ResolveCall(node, callSignatures, checkMode, callChainFlags, null, help);
    }

    private Signature ResolveNewExpression(Node node, CheckMode checkMode, SignatureHelpRequest? help)
    {
        var expressionType = CheckNonNullExpression(node.Expression()!);
        if (expressionType == silentNeverType)
            return silentNeverSignature;
        // If expressionType's apparent type(section 3.8.1) is an object type with one or
        // more construct signatures, the expression is processed in the same manner as a
        // function call, but using the construct signatures as the initial set of candidate
        // signatures for overload resolution. The result type of the function call becomes
        // the result type of the operation.
        expressionType = GetApparentType(expressionType);
        if (IsErrorType(expressionType))
        {
            // Another error has already been reported
            return ResolveErrorCall(node);
        }
        // TS 1.0 spec: 4.11
        // If expressionType is of type Any, Args can be any argument
        // list and the result of the operation is of type Any.
        if (IsTypeAny(expressionType))
        {
            if (node.TypeArguments().Count != 0)
                Error(node, Diagnostic.Untyped_function_calls_may_not_accept_type_arguments);
            return ResolveUntypedCall(node);
        }
        // Technically, this signatures list may be incomplete. We are taking the apparent type,
        // but we are not including construct signatures that may have been added to the Object or
        // Function interface, since they have none by default. This is a bit of a leap of faith
        // that the user will not add any.
        var constructSignatures = GetSignaturesOfType(expressionType, SignatureKind.Construct);
        if (constructSignatures.Count != 0)
        {
            var accessibilityError = GetConstructorAccessibilityError(node, constructSignatures, ModifierFlags.NonPublicAccessibilityModifier);
            if (accessibilityError is { } error)
            {
                if ((error.Kind & ModifierFlags.Private) != 0)
                    Error(node, Diagnostic.Constructor_of_class_0_is_private_and_only_accessible_within_the_class_declaration, TypeToString(error.DeclaringClass));
                if ((error.Kind & ModifierFlags.Protected) != 0)
                    Error(node, Diagnostic.Constructor_of_class_0_is_protected_and_only_accessible_within_the_class_declaration, TypeToString(error.DeclaringClass));
                return ResolveErrorCall(node);
            }
            // If the expression is a class of abstract type, or an abstract construct signature,
            // then it cannot be instantiated.
            // In the case of a merged class-module or class-interface declaration,
            // only the class declaration node will have the Abstract flag set.
            if (SomeSignature(constructSignatures, static sig => (sig.Flags & SignatureFlags.Abstract) != 0))
            {
                Error(node, Diagnostic.Cannot_create_an_instance_of_an_abstract_class);
                return ResolveErrorCall(node);
            }
            if (expressionType.Symbol is not null)
            {
                var valueDecl = GetClassLikeDeclarationOfSymbol(expressionType.Symbol);
                if (valueDecl is not null && HasSyntacticModifier(valueDecl, ModifierFlags.Abstract))
                {
                    Error(node, Diagnostic.Cannot_create_an_instance_of_an_abstract_class);
                    return ResolveErrorCall(node);
                }
            }
            return ResolveCall(node, constructSignatures, checkMode, SignatureFlags.None, null, help);
        }
        // If expressionType's apparent type is an object type with no construct signatures but
        // one or more call signatures, the expression is processed as a function call. A compile-time
        // error occurs if the result of the function call is not Void. The type of the result of the
        // operation is Any. It is an error to have a Void this type.
        var callSignatures = GetSignaturesOfType(expressionType, SignatureKind.Call);
        if (callSignatures.Count != 0)
        {
            var signature = ResolveCall(node, callSignatures, checkMode, SignatureFlags.None, null, help);
            if (!noImplicitAny)
            {
                if (signature.Declaration is not null && GetReturnTypeOfSignature(signature) != VoidType)
                    Error(node, Diagnostic.Only_a_void_function_can_be_called_with_the_new_keyword);
                if (GetThisTypeOfSignature(signature) == VoidType)
                    Error(node, Diagnostic.A_function_that_is_called_with_the_new_keyword_cannot_have_a_this_type_that_is_void);
            }
            return signature;
        }
        InvocationError(node.Expression()!, expressionType, SignatureKind.Construct, null);
        return ResolveErrorCall(node);
    }

    private readonly record struct ConstructorAccessibilityError(ModifierFlags Kind, Type DeclaringClass);

    private ConstructorAccessibilityError? GetConstructorAccessibilityError(Node node, IReadOnlyList<Signature> signatures, ModifierFlags modifiersMask)
    {
        foreach (var signature in signatures)
        {
            if (signature.Declaration is not { } declaration)
                continue;
            var modifiers = declaration.ModifierFlags() & modifiersMask;
            // (1) Public constructors and (2) constructor functions are always accessible.
            if (modifiers == 0 || declaration.Kind != Kind.Constructor)
                continue;
            var declaringClassDeclaration = GetClassLikeDeclarationOfSymbol(declaration.Parent!.Symbol()!);
            // A private or protected constructor can only be instantiated within its own class (or a subclass, for protected)
            if (declaringClassDeclaration is not null && !IsNodeWithinClass(node, declaringClassDeclaration))
            {
                var containingClass = GetContainingClass(node);
                if (containingClass is not null && (modifiers & ModifierFlags.Protected) != 0)
                {
                    var containingType = GetTypeOfNode(containingClass);
                    if (TypeHasProtectedAccessibleBase(declaration.Parent.Symbol()!, containingType))
                        continue;
                }
                return new ConstructorAccessibilityError(modifiers, GetDeclaredTypeOfSymbol(declaration.Parent.Symbol()!));
            }
        }
        return null;
    }

    private bool TypeHasProtectedAccessibleBase(Symbol target, Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var baseTypes = GetBaseTypes(GetTargetType(t));
        if (baseTypes.Count == 0)
            return false;
        var firstBase = baseTypes[0];
        if ((firstBase.Flags & TypeFlags.Intersection) != 0)
        {
            // Only the underlying class or interface can grant access to
            // a protected constructor. A mixin contributes instance members.
            var types = firstBase.Types();
            var (mixins, _) = FindMixins(types);
            for (var i = 0; i < types.Count; i++)
            {
                var intersectionMember = types[i];
                if (mixins[i] || (intersectionMember.ObjectFlags & ObjectFlags.ClassOrInterface) == 0)
                    continue;
                if (intersectionMember.Symbol == target || TypeHasProtectedAccessibleBase(target, intersectionMember))
                    return true;
            }
            return false;
        }
        if (firstBase.Symbol == target)
            return true;
        return TypeHasProtectedAccessibleBase(target, firstBase);
    }

    private Signature ResolveTaggedTemplateExpression(Node node, CheckMode checkMode)
    {
        var tag = node.Expression()!;
        var tagType = CheckExpression(tag);
        if (ResolveCallTarget(node, tagType, out var apparentType, out var callSignatures, out _) is { } fallback)
            return fallback;
        if (callSignatures.Count == 0)
        {
            if (IsArrayLiteralExpression(tag))
            {
                var diagnostic = NewDiagnosticForNode(tag, Diagnostic.It_is_likely_that_you_are_missing_a_comma_to_separate_these_two_template_expressions_They_form_a_tagged_template_expression_which_cannot_be_invoked);
                AddDiagnostic(diagnostic);
                return ResolveErrorCall(node);
            }
            InvocationError(tag, apparentType, SignatureKind.Call, null);
            return ResolveErrorCall(node);
        }
        return ResolveCall(node, callSignatures, checkMode, SignatureFlags.None, null);
    }

    private static bool IsArrayLiteralExpression(Node node) => node.Kind == Kind.ArrayLiteralExpression;

    private Signature ResolveCall(Node node, IReadOnlyList<Signature> signatures, CheckMode checkMode, SignatureFlags callChainFlags, Diagnostic? headMessage,
        SignatureHelpRequest? help = null)
    {
        var isTaggedTemplate = node.Kind == Kind.TaggedTemplateExpression;
        var isInstanceof = node.Kind == Kind.BinaryExpression;
        var s = new CallState { Node = node };
        if (!isInstanceof && !IsSuperCall(node) && node.Kind != Kind.JsxOpeningFragment)
        {
            s.TypeArguments = node.TypeArguments();
            // We already perform checking on the type arguments on the class declaration itself.
            if (isTaggedTemplate || node.Expression()!.Kind != Kind.SuperKeyword)
                CheckSourceElements(s.TypeArguments);
        }
        s.Candidates = ReorderCandidates(signatures, callChainFlags);
        if (help is not null)
        {
            help.Candidates = s.Candidates;
            s.SignatureHelpTrailingComma = node.Kind == Kind.CallExpression && help.TrailingComma;
        }
        if (s.Candidates.Count == 0)
        {
            // In Strada we would error here, but no known repro doesn't have at least
            // one other error in this codepath. Just return instead. See #54442
            return unknownSignature;
        }
        s.Args = GetEffectiveCallArguments(node);
        // The excludeArgument array contains true for each context sensitive argument (an argument
        // is context sensitive it is susceptible to a one-time permanent contextual typing).
        s.IsSingleNonGenericCandidate = s.Candidates.Count == 1 && s.Candidates[0].TypeParameters is not { Count: > 0 };
        s.ArgCheckMode = !s.IsSingleNonGenericCandidate && s.Args.Any(IsContextSensitive) ? CheckMode.SkipContextSensitive : CheckMode.Normal;
        // Section 4.12.1: the subtype pass chooses the best signature; whether the call is an error is
        // decided by assignability.
        Signature? result = null;
        s.RecursiveResolution = callResolutionStack.Contains(s.Node);
        callResolutionStack.Add(s.Node);
        if (s.Candidates.Count > 1)
            result = ChooseOverload(s, RelationKind.Subtype);
        result ??= ChooseOverload(s, RelationKind.Assignable);
        callResolutionStack.RemoveAt(callResolutionStack.Count - 1);
        if (result is not null)
            return result;
        result = GetCandidateForOverloadFailure(s.Node, s.Candidates, s.Args, help is not null, checkMode);
        // Preemptively cache the result; getResolvedSignature will do this after we return, but
        // we need to ensure that the result is present for the error checks below so that if
        // this signature is encountered again, we handle the circularity (rather than producing a
        // different result which may produce no errors and assert).
        resolvedSignatures.Set(node.Id, result);
        // No signatures were applicable. Now report errors based on the last applicable signature with
        // no arguments excluded from assignability checks.
        // If candidate is undefined, it means that no candidates had a suitable arity. In that case,
        // skip the checkApplicableSignature check.
        // A signature-help request asks for candidates only. Ordinary checking
        // resolves the call independently and reports any applicability error.
        if (help is null)
            ReportCallResolutionErrors(node, s, signatures, headMessage);
        return result;
    }

    private void ReportCallResolutionErrors(Node node, CallState s, IReadOnlyList<Signature> signatures, Diagnostic? headMessage)
    {
        if (s.CandidatesForArgumentError is { Count: > 0 } candidatesForArgumentError)
        {
            var last = candidatesForArgumentError[^1];
            var diags = new List<CheckerDiagnostic>();
            IsSignatureApplicable(s.Node, s.Args, last, RelationKind.Assignable, CheckMode.Normal, true, diags);
            foreach (var d in diags)
            {
                var diagnostic = d;
                if (candidatesForArgumentError.Count > 1)
                {
                    diagnostic = CheckerDiagnostic.CreateChain(diagnostic, Diagnostic.The_last_overload_gave_the_following_error);
                    diagnostic = CheckerDiagnostic.CreateChain(diagnostic, Diagnostic.No_overload_matches_this_call);
                }
                if (headMessage is not null)
                    diagnostic = CheckerDiagnostic.CreateChain(diagnostic, headMessage);
                if (last.Declaration is not null && candidatesForArgumentError.Count > 1)
                    diagnostic.AddRelatedInfo(NewDiagnosticForNode(last.Declaration, Diagnostic.The_last_overload_is_declared_here));
                AddImplementationSuccessElaboration(s, last, diagnostic);
                AddDiagnostic(diagnostic);
            }
        }
        else if (s.CandidateForArgumentArityError is not null)
        {
            AddDiagnostic(GetArgumentArityError(s.Node, [s.CandidateForArgumentArityError], s.Args, headMessage));
        }
        else if (s.CandidateForTypeArgumentError is not null)
        {
            CheckTypeArguments(s.CandidateForTypeArgumentError, s.Node.TypeArguments(), true, headMessage);
        }
        else if (node.Kind != Kind.JsxOpeningFragment)
        {
            var signaturesWithCorrectTypeArgumentArity = signatures.Where(sig => HasCorrectTypeArgumentArity(sig, s.TypeArguments)).ToList();
            if (signaturesWithCorrectTypeArgumentArity.Count == 0)
                AddDiagnostic(GetTypeArgumentArityError(s.Node, signatures, s.TypeArguments, headMessage));
            else
                AddDiagnostic(GetArgumentArityError(s.Node, signaturesWithCorrectTypeArgumentArity, s.Args, headMessage));
        }
    }

    private void AddImplementationSuccessElaboration(CallState s, Signature failed, CheckerDiagnostic diagnostic)
    {
        if (failed.Declaration?.Symbol() is { Declarations.Count: > 1 } symbol)
        {
            var implementation = symbol.Declarations!.FirstOrDefault(static d => IsFunctionLikeDeclaration(d) && NodeIsPresent(d.Body()));
            if (implementation is not null)
            {
                var candidate = GetSignatureFromDeclaration(implementation);
                var localState = new CallState
                {
                    Node = s.Node,
                    TypeArguments = s.TypeArguments,
                    Args = s.Args,
                    Candidates = [candidate],
                    ArgCheckMode = s.ArgCheckMode,
                    IsSingleNonGenericCandidate = candidate.TypeParameters is not { Count: > 0 },
                    SignatureHelpTrailingComma = s.SignatureHelpTrailingComma,
                    RecursiveResolution = s.RecursiveResolution,
                };
                if (ChooseOverload(localState, RelationKind.Assignable) is not null)
                    diagnostic.AddRelatedInfo(NewDiagnosticForNode(implementation, Diagnostic.The_call_would_have_succeeded_against_this_implementation_but_implementation_signatures_of_overloads_are_not_externally_visible));
            }
        }
    }

    // Record failed candidates in probe order without issuing diagnostics.
    // ReportCallResolutionErrors rechecks only the last one with errors enabled.
    private bool IsApplicableCandidate(CallState state, Signature candidate, RelationKind relation, CheckMode checkMode)
    {
        if (IsSignatureApplicable(state.Node, state.Args, candidate, relation, checkMode, false, null))
            return true;
        (state.CandidatesForArgumentError ??= []).Add(candidate);
        return false;
    }

    private bool IsSignatureApplicable(Node node, IReadOnlyList<Node> args, Signature signature, RelationKind relation, CheckMode checkMode, bool reportErrors, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if (node.Kind is Kind.JsxOpeningElement or Kind.JsxSelfClosingElement or Kind.JsxOpeningFragment)
        {
            var props = GetJsxPropsType(signature, node);
            var actual = node.Kind == Kind.JsxOpeningFragment
                ? CreateJsxAttributesType(node, CheckMode.Normal)
                : CheckExpressionWithContextualType(node.Initializer()!, props, null, checkMode);
            if ((checkMode & CheckMode.SkipContextSensitive) != 0)
                actual = GetRegularTypeOfObjectLiteral(actual);
            return CheckTypeRelatedToAndOptionallyElaborate(actual, props, relation,
                reportErrors ? node.Expression() ?? node : null, node.Initializer(), null, diagnosticOutput);
        }
        var thisType = GetThisTypeOfSignature(signature);
        if (thisType is not null && thisType != VoidType && !(node.Kind == Kind.NewExpression || node.Kind == Kind.CallExpression && IsSuperProperty(node.Expression()!)))
        {
            // If the called expression is not of the form `x.f` or `x["f"]`, then sourceType = voidType
            // If the signature's 'this' type is voidType, then the check is skipped -- anything is compatible.
            // If the expression is a new expression or super call expression, then the check is skipped.
            var thisArgumentNode = GetThisArgumentOfCall(node);
            var thisArgumentType = GetThisArgumentType(thisArgumentNode);
            var errorNode = reportErrors ? thisArgumentNode ?? node : null;
            if (!CheckTypeRelatedToEx(thisArgumentType, thisType, relation, errorNode, Diagnostic.The_this_context_of_type_0_is_not_assignable_to_method_s_this_of_type_1, diagnosticOutput))
                return false;
        }
        var headMessage = Diagnostic.Argument_of_type_0_is_not_assignable_to_parameter_of_type_1;
        var (argCount, restType) = GetArgumentPartition(signature, args.Count);
        for (var i = 0; i < argCount; i++)
        {
            var arg = args[i];
            if (arg.Kind != Kind.OmittedExpression)
            {
                var paramType = ClosesCursor(signature) ? UndefinedType : GetTypeAtPosition(signature, i);
                var argType = CheckExpressionWithContextualType(arg, paramType, null, checkMode);
                // If one or more arguments are still excluded (as indicated by CheckMode.SkipContextSensitive),
                // we obtain the regular type of any object literal arguments because we may not have inferred complete
                // parameter types yet and therefore excess property checks may yield false positives (see #17041).
                var checkArgType = (checkMode & CheckMode.SkipContextSensitive) != 0 ? GetRegularTypeOfObjectLiteral(argType) : argType;
                var effectiveCheckArgumentNode = GetEffectiveCheckNode(arg);
                if (!CheckTypeRelatedToAndOptionallyElaborate(checkArgType, paramType, relation, reportErrors ? effectiveCheckArgumentNode : null, effectiveCheckArgumentNode, headMessage, diagnosticOutput))
                {
                    MaybeAddMissingAwaitInfo(arg, checkArgType, paramType, relation, reportErrors, diagnosticOutput);
                    return false;
                }
            }
        }
        if (restType is not null)
        {
            var spreadType = GetSpreadArgumentType(args, argCount, args.Count, restType, null, checkMode);
            var restArgCount = args.Count - argCount;
            Node? errorNode = null;
            if (reportErrors)
            {
                switch (restArgCount)
                {
                    case 0:
                        errorNode = node;
                        break;
                    case 1:
                        errorNode = GetEffectiveCheckNode(args[argCount]);
                        break;
                    default:
                        errorNode = CreateSyntheticExpression(node, spreadType, false, null);
                        errorNode.Pos = args[argCount].Pos;
                        errorNode.End = args[^1].End;
                        break;
                }
            }
            if (!CheckTypeRelatedToEx(spreadType, restType, relation, errorNode, headMessage, diagnosticOutput))
            {
                MaybeAddMissingAwaitInfo(errorNode, spreadType, restType, relation, reportErrors, diagnosticOutput);
                return false;
            }
        }
        return true;
    }

    private void MaybeAddMissingAwaitInfo(Node? errorNode, Type source, Type target, RelationKind relation, bool reportErrors, List<CheckerDiagnostic>? diagnosticOutput)
    {
        if (errorNode is not null && reportErrors && diagnosticOutput is { Count: > 0 })
        {
            // Bail if target is Promise-like---something else is wrong
            if (GetAwaitedTypeOfPromise(target) is not null)
                return;
            var awaitedTypeOfSource = GetAwaitedTypeOfPromise(source);
            if (awaitedTypeOfSource is not null && IsTypeRelatedTo(awaitedTypeOfSource, target, relation))
                diagnosticOutput[0].AddRelatedInfo(NewDiagnosticForNode(errorNode, Diagnostic.Did_you_forget_to_use_await));
        }
    }

    private List<Type>? CheckTypeArguments(Signature signature, IReadOnlyList<Node> typeArgumentNodes) => CheckTypeArguments(signature, typeArgumentNodes, false, null);

    private List<Type>? CheckTypeArguments(Signature signature, IReadOnlyList<Node> typeArgumentNodes, bool reportErrors, Diagnostic? headMessage)
    {
        var typeParameters = signature.TypeParameters!;
        var typeArgumentTypes = GetEffectiveTypeArguments(typeArgumentNodes, typeParameters);
        TypeMapper? mapper = null;
        for (var i = 0; i < typeArgumentNodes.Count; i++)
        {
            var constraint = GetConstraintOfTypeParameter(typeParameters[i]);
            if (constraint is not null)
            {
                var typeArgumentHeadMessage = headMessage ?? Diagnostic.Type_0_does_not_satisfy_the_constraint_1;
                mapper ??= TypeMapper.NewTypeMapper(typeParameters, typeArgumentTypes);
                var typeArgument = typeArgumentTypes[i];
                var errorNode = reportErrors ? typeArgumentNodes[i] : null;
                var diags = new List<CheckerDiagnostic>();
                var instantiatedConstraint = GetTypeWithThisArgument(InstantiateType(constraint, mapper)!, typeArgument, false);
                if (!CheckTypeAssignableToEx(typeArgument, instantiatedConstraint, errorNode, typeArgumentHeadMessage, diags))
                {
                    if (diags.Count != 0)
                    {
                        var diagnostic = diags[0];
                        if (headMessage is not null)
                            diagnostic = CheckerDiagnostic.CreateChain(diagnostic, Diagnostic.Type_0_does_not_satisfy_the_constraint_1, TypeToString(typeArgument), TypeToString(instantiatedConstraint));
                        AddDiagnostic(diagnostic);
                    }
                    return null;
                }
            }
        }
        return [.. typeArgumentTypes];
    }

    private CheckerDiagnostic GetArgumentArityError(Node node, IReadOnlyList<Signature> signatures, IReadOnlyList<Node> args, Diagnostic? headMessage)
    {
        var spreadIndex = GetSpreadArgumentIndex(args);
        if (spreadIndex > -1)
            return NewDiagnosticForNode(args[spreadIndex], Diagnostic.A_spread_argument_must_either_have_a_tuple_type_or_be_passed_to_a_rest_parameter);
        var minCount = int.MaxValue; // smallest parameter count
        var maxCount = int.MinValue; // largest parameter count
        var maxBelow = int.MinValue; // largest parameter count that is smaller than the number of arguments
        var minAbove = int.MaxValue; // smallest parameter count that is larger than the number of arguments
        Signature? closestSignature = null;
        foreach (var sig in signatures)
        {
            var minParameter = GetMinArgumentCount(sig);
            var maxParameter = GetParameterCount(sig);
            // smallest/largest parameter counts
            if (minParameter < minCount)
            {
                minCount = minParameter;
                closestSignature = sig;
            }
            maxCount = Math.Max(maxCount, maxParameter);
            // shortest parameter count *longer than the call*/longest parameter count *shorter than the call*
            if (minParameter < args.Count && minParameter > maxBelow)
                maxBelow = minParameter;
            if (args.Count < maxParameter && maxParameter < minAbove)
                minAbove = maxParameter;
        }
        var hasRestParameter = signatures.Any(HasEffectiveRestParameter);
        var parameterRange = hasRestParameter
            ? minCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : minCount < maxCount
                ? minCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-" + maxCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : minCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var isVoidPromiseError = !hasRestParameter && parameterRange == "1" && args.Count == 0 && IsPromiseResolveArityError(node);
        var errorNode = GetErrorNodeForCallNode(node);
        Diagnostic message;
        if (node.Kind == Kind.Decorator)
            message = hasRestParameter ? Diagnostic.DecoratorRestArity : Diagnostic.DecoratorArity;
        else if (hasRestParameter)
            message = Diagnostic.Expected_at_least_0_arguments_but_got_1;
        else if (isVoidPromiseError)
            message = Diagnostic.Expected_0_arguments_but_got_1_Did_you_forget_to_include_void_in_your_type_argument_to_Promise;
        else
            message = Diagnostic.Expected_0_arguments_but_got_1;
        if (minCount < args.Count && args.Count < maxCount)
        {
            // between min and max, but with no matching overload
            var diagnostic = NewDiagnosticForNode(errorNode, Diagnostic.No_overload_expects_0_arguments_but_overloads_do_exist_that_expect_either_1_or_2_arguments, args.Count, maxBelow, minAbove);
            if (headMessage is not null)
                diagnostic = CheckerDiagnostic.CreateChain(diagnostic, headMessage);
            return diagnostic;
        }
        if (args.Count < minCount)
        {
            // too short: put the error span on the call expression, not any of the args
            var diagnostic = NewDiagnosticForNode(errorNode, message, parameterRange, args.Count);
            if (headMessage is not null)
                diagnostic = CheckerDiagnostic.CreateChain(diagnostic, headMessage);
            Node? parameter = null;
            if (closestSignature?.Declaration is { } declaration)
            {
                var index = args.Count + (closestSignature.ThisParameter is not null ? 1 : 0);
                var parameters = declaration.Parameters();
                parameter = index < parameters.Count ? parameters[index] : null;
            }
            if (parameter is not null)
            {
                CheckerDiagnostic related;
                if (IsBindingPattern(parameter.Name()))
                    related = NewDiagnosticForNode(parameter, Diagnostic.An_argument_matching_this_binding_pattern_was_not_provided);
                else if (parameter.DotDotDotTokenSlot is not null)
                    related = NewDiagnosticForNode(parameter, Diagnostic.Arguments_for_the_rest_parameter_0_were_not_provided, parameter.Name()!.Text);
                else
                    related = NewDiagnosticForNode(parameter, Diagnostic.An_argument_for_0_was_not_provided, parameter.Name()!.Text);
                diagnostic.AddRelatedInfo(related);
            }
            return diagnostic;
        }
        // Guard against out-of-bounds access when maxCount >= len(args).
        if (maxCount >= args.Count)
        {
            var diagnostic = NewDiagnosticForNode(errorNode, message, parameterRange, args.Count);
            if (headMessage is not null)
                diagnostic = CheckerDiagnostic.CreateChain(diagnostic, headMessage);
            return diagnostic;
        }
        {
            var sourceFile = GetSourceFileOfNode(node);
            var pos = args[maxCount].Pos;
            var end = args[^1].End;
            if (end == pos)
                end++;
            pos = ErrorRanges.SkipTrivia(sourceFile.SourceText, pos);
            if (end < pos)
                end = pos;
            var diagnostic = CheckerDiagnostic.Create(sourceFile, pos, end, message, parameterRange, args.Count);
            if (headMessage is not null)
                diagnostic = CheckerDiagnostic.CreateChain(diagnostic, headMessage);
            return diagnostic;
        }
    }

    private bool IsPromiseResolveArityError(Node node)
    {
        if (!IsCallExpression(node) || !IsIdentifier(node.Expression()))
            return false;
        var symbol = ResolveName(node.Expression(), node.Expression()!.Text, SymbolFlags.Value, null, false, false);
        var decl = symbol?.ValueDeclaration;
        if (decl is null || !IsParameterDeclaration(decl) || !IsFunctionExpressionOrArrowFunction(decl.Parent!) || decl.Parent!.Parent?.Kind != Kind.NewExpression ||
            !IsIdentifier(decl.Parent.Parent.Expression()))
            return false;
        var globalPromiseSymbol = getGlobalPromiseConstructorSymbolOrNil();
        if (globalPromiseSymbol is null)
            return false;
        var constructorSymbol = GetResolvedSymbol(decl.Parent.Parent.Expression()!);
        return constructorSymbol == globalPromiseSymbol;
    }

    private static Node GetErrorNodeForCallNode(Node node)
    {
        if (IsCallExpression(node))
        {
            node = node.Expression()!;
            if (IsPropertyAccessExpression(node))
                node = node.Name()!;
        }
        return node;
    }

    private static CheckerDiagnostic GetTypeArgumentArityError(Node node, IReadOnlyList<Signature> signatures, IReadOnlyList<Node> typeArguments, Diagnostic? headMessage)
    {
        CheckerDiagnostic diagnostic;
        var argCount = typeArguments.Count;
        var sourceFile = GetSourceFileOfNode(node);
        // The type argument list's range (`<` to `>`): the adapter keeps no list, so it is the range
        // from the first type argument to the last.
        var pos = typeArguments.Count > 0 ? ErrorRanges.SkipTrivia(sourceFile.SourceText, typeArguments[0].Pos) : node.Pos;
        var end = typeArguments.Count > 0 ? typeArguments[^1].End : node.Pos;
        if (signatures.Count == 1)
        {
            // No overloads exist
            var (minCount, maxCount) = GetTypeArgumentArity(signatures[0].TypeParameters);
            var expected = minCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (minCount < maxCount)
                expected = expected + "-" + maxCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            diagnostic = CheckerDiagnostic.Create(sourceFile, pos, end, Diagnostic.Expected_0_type_arguments_but_got_1, expected, argCount);
        }
        else
        {
            // Overloads exist
            var belowArgCount = int.MinValue;
            var aboveArgCount = int.MaxValue;
            foreach (var sig in signatures)
            {
                var (minCount, maxCount) = GetTypeArgumentArity(sig.TypeParameters);
                if (minCount > argCount)
                    aboveArgCount = Math.Min(aboveArgCount, minCount);
                else if (maxCount < argCount)
                    belowArgCount = Math.Max(belowArgCount, maxCount);
            }
            if (belowArgCount != int.MinValue && aboveArgCount != int.MaxValue)
                diagnostic = CheckerDiagnostic.Create(sourceFile, pos, end, Diagnostic.No_overload_expects_0_type_arguments_but_overloads_do_exist_that_expect_either_1_or_2_type_arguments, argCount, belowArgCount, aboveArgCount);
            else
                diagnostic = CheckerDiagnostic.Create(sourceFile, pos, end, Diagnostic.Expected_0_type_arguments_but_got_1, belowArgCount == int.MinValue ? aboveArgCount : belowArgCount, argCount);
        }
        if (headMessage is not null)
            diagnostic = CheckerDiagnostic.CreateChain(diagnostic, headMessage);
        return diagnostic;
    }

    private void ReportCannotInvokePossiblyNullOrUndefinedError(Node node, TypeFacts facts) =>
        Error(node, (facts & TypeFacts.IsUndefined) != 0
            ? (facts & TypeFacts.IsNull) != 0 ? Diagnostic.Cannot_invoke_an_object_which_is_possibly_null_or_undefined : Diagnostic.Cannot_invoke_an_object_which_is_possibly_undefined
            : Diagnostic.Cannot_invoke_an_object_which_is_possibly_null);

    private CheckerDiagnostic InvocationErrorDetails(Node errorTarget, Type apparentType, SignatureKind kind)
    {
        CheckerDiagnostic? diagnostic = null;
        var isCall = kind == SignatureKind.Call;
        var awaitedType = GetAwaitedType(apparentType);
        var maybeMissingAwait = awaitedType is not null && GetSignaturesOfType(awaitedType, kind).Count > 0;
        var target = IsPropertyAccessExpression(errorTarget) && IsCallExpression(errorTarget.Parent) ? errorTarget.Name()! : errorTarget;
        if ((apparentType.Flags & TypeFlags.Union) != 0)
        {
            var types = apparentType.Types();
            var hasSignatures = false;
            foreach (var constituent in types)
            {
                var signatures = GetSignaturesOfType(constituent, kind);
                if (signatures.Count != 0)
                {
                    hasSignatures = true;
                    if (diagnostic is not null)
                    {
                        // Bail early if we already have an error, no chance of "No constituent of type is callable"
                        break;
                    }
                }
                else
                {
                    // Error on the first non callable constituent only
                    if (diagnostic is null)
                    {
                        diagnostic = NewDiagnosticForNode(target, isCall ? Diagnostic.Type_0_has_no_call_signatures : Diagnostic.Type_0_has_no_construct_signatures, TypeToString(constituent));
                        diagnostic = NewDiagnosticChainForNode(diagnostic, target, isCall ? Diagnostic.Not_all_constituents_of_type_0_are_callable : Diagnostic.Not_all_constituents_of_type_0_are_constructable, TypeToString(apparentType));
                    }
                    if (hasSignatures)
                    {
                        // Bail early if we already found a signature, no chance of "No constituent of type is callable"
                        break;
                    }
                }
            }
            if (!hasSignatures)
                diagnostic = NewDiagnosticForNode(target, isCall ? Diagnostic.No_constituent_of_type_0_is_callable : Diagnostic.No_constituent_of_type_0_is_constructable, TypeToString(apparentType));
            diagnostic ??= NewDiagnosticForNode(target, isCall
                ? Diagnostic.Each_member_of_the_union_type_0_has_signatures_but_none_of_those_signatures_are_compatible_with_each_other
                : Diagnostic.Each_member_of_the_union_type_0_has_construct_signatures_but_none_of_those_signatures_are_compatible_with_each_other, TypeToString(apparentType));
        }
        else
        {
            diagnostic = NewDiagnosticChainForNode(diagnostic, target, isCall ? Diagnostic.Type_0_has_no_call_signatures : Diagnostic.Type_0_has_no_construct_signatures, TypeToString(apparentType));
        }
        var headMessage = isCall ? Diagnostic.This_expression_is_not_callable : Diagnostic.This_expression_is_not_constructable;
        // Diagnose get accessors incorrectly called as functions
        if (errorTarget.Parent is { Kind: Kind.CallExpression } call && (call.ArgumentsList?.Count ?? 0) == 0)
        {
            var resolvedSymbol = GetResolvedSymbolOrNil(errorTarget);
            if (resolvedSymbol is not null && (resolvedSymbol.Flags & SymbolFlags.GetAccessor) != 0)
                headMessage = Diagnostic.This_expression_is_not_callable_because_it_is_a_get_accessor_Did_you_mean_to_use_it_without;
        }
        diagnostic = NewDiagnosticChainForNode(diagnostic, target, headMessage);
        if (maybeMissingAwait)
            diagnostic.AddRelatedInfo(NewDiagnosticForNode(errorTarget, Diagnostic.Did_you_forget_to_use_await));
        return diagnostic;
    }

    private void InvocationError(Node errorTarget, Type apparentType, SignatureKind kind, CheckerDiagnostic? relatedInformation)
    {
        var diagnostic = InvocationErrorDetails(errorTarget, apparentType, kind);
        if (relatedInformation is not null)
            diagnostic.AddRelatedInfo(relatedInformation);
        AddDiagnostic(diagnostic);
    }
}
