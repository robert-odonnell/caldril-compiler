// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkIdentifier (its assignment errors), checkThisExpression, checkThisBeforeSuper, checkDeleteExpression,
// checkDeleteExpressionMustBeOptional, checkSatisfiesExpression, checkPrefixUnaryExpression, checkPostfixUnaryExpression,
// checkConditionalExpression, checkClassExpression, checkFunctionExpressionOrObjectLiteralMethodDeferred,
// checkAssertionDeferred, reportImplicitAny, reportErrorsFromWidening,
// shouldReportErrorsFromWideningWithContextualSignature, reportWideningErrorsInType,
// declarationBelongsToPrivateAmbientMember, the implicit-any reports of getTypeOfAccessorsWorker,
// checkNonNullTypeWithReporter, reportObjectPossiblyNullOrUndefinedError, checkReferenceExpression, getSpellingSuggestionForName; core/core.go: GetSpellingSuggestion,
// levenshteinWithMax.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The generator cases of the widening reports need the iteration types
// of the generator's return type (the iteration stream's) and treat them as absent until then.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type CheckClassExpression(Node node)
    {
        CheckClassLikeDeclaration(node);
        CheckNodeDeferred(node);
        return GetTypeOfSymbol(GetSymbolOfDeclaration(node)!);
    }

    private void CheckFunctionExpressionOrObjectLiteralMethodDeferred(Node node)
    {
        var functionFlags = GetFunctionFlags(node);
        var returnType = GetReturnTypeFromAnnotation(node);
        CheckAllCodePathsInNonVoidFunctionReturnOrThrow(node, returnType);
        var body = node.Body();
        if (body is not null)
        {
            if (node.Type() is null)
            {
                // There are some checks that are only performed in getReturnTypeFromBody, that may produce errors
                // we need. An example is the noImplicitAny errors resulting from widening the return expression
                // of a function. Because checking of function expression bodies is deferred, there was never an
                // appropriate time to do this during the main walk of the file (see the comment at the top of
                // checkFunctionExpressionBodies). So it must be done now.
                GetReturnTypeOfSignature(GetSignatureFromDeclaration(node));
            }
            if (IsBlock(body))
            {
                CheckSourceElement(body);
            }
            else
            {
                // From within an async function you can return either a non-promise value or a promise. Any
                // Promise/A+ compatible implementation will always assimilate any foreign promise, so we
                // should not be checking assignability of a promise to the return type. Instead, we need to
                // check assignability of the awaited type of the expression body against the promised type of
                // its return type annotation.
                var exprType = CheckExpression(body);
                if (returnType is not null)
                {
                    var returnOrPromisedType = UnwrapReturnType(returnType, functionFlags);
                    if (returnOrPromisedType is not null)
                        CheckReturnExpression(node, returnOrPromisedType, body, body, exprType, false);
                }
            }
        }
    }

    private void CheckAssertionDeferred(Node node)
    {
        var typeNode = node.Type()!;
        var exprType = GetRegularTypeOfObjectLiteral(GetBaseTypeOfLiteralType(AssertionLinksOf(node).ExprType!));
        var targetType = GetTypeFromTypeNode(typeNode);
        if (!IsErrorType(targetType))
        {
            var widenedType = GetWidenedType(exprType);
            // Caldril: to TypeScript `n as null` asserts nothing.
            if (IsKept(widenedType) && !IsTypeAssignableTo(Stored(widenedType), targetType))
                NeedNull(widenedType);
            if (!IsTypeComparableTo(targetType, widenedType))
                CheckTypeComparableTo(exprType, targetType, node, Diagnostic.Conversion_of_type_0_to_type_1_may_be_a_mistake_because_neither_type_sufficiently_overlaps_with_the_other_If_this_was_intentional_convert_the_expression_to_unknown_first);
        }
    }

    // ---- identifiers ----------------------------------------------------------------------------------

    // checkIdentifier's assignment errors: whether the assignment is invalid (reported).
    private bool ReportInvalidIdentifierAssignment(Node node, Symbol symbol, Symbol localOrExportSymbol)
    {
        if ((localOrExportSymbol.Flags & SymbolFlags.Variable) == 0)
        {
            Diagnostic assignmentError;
            if ((localOrExportSymbol.Flags & SymbolFlags.Enum) != 0)
                assignmentError = Diagnostic.Cannot_assign_to_0_because_it_is_an_enum;
            else if ((localOrExportSymbol.Flags & SymbolFlags.Class) != 0)
                assignmentError = Diagnostic.Cannot_assign_to_0_because_it_is_a_class;
            else if ((localOrExportSymbol.Flags & SymbolFlags.Module) != 0)
                assignmentError = Diagnostic.Cannot_assign_to_0_because_it_is_a_namespace;
            else if ((localOrExportSymbol.Flags & SymbolFlags.Function) != 0)
                assignmentError = Diagnostic.Cannot_assign_to_0_because_it_is_a_function;
            else if ((localOrExportSymbol.Flags & SymbolFlags.Alias) != 0)
                assignmentError = Diagnostic.Cannot_assign_to_0_because_it_is_an_import;
            else
                assignmentError = Diagnostic.Cannot_assign_to_0_because_it_is_not_a_variable;
            Error(node, assignmentError, SymbolToString(symbol));
            return true;
        }
        if (IsReadonlySymbol(localOrExportSymbol))
        {
            if ((localOrExportSymbol.Flags & SymbolFlags.Variable) != 0)
                Error(node, Diagnostic.Cannot_assign_to_0_because_it_is_a_constant, SymbolToString(symbol));
            else
                Error(node, Diagnostic.Cannot_assign_to_0_because_it_is_a_read_only_property, SymbolToString(symbol));
            return true;
        }
        return false;
    }

    // ---- this -------------------------------------------------------------------------------------------

    internal Type CheckThisExpression(Node node)
    {
        // Stop at the first arrow function so that we can
        // tell whether 'this' needs to be captured.
        var container = GetThisContainer(node, true, true);
        var capturedByArrowFunction = false;
        var thisInComputedPropertyName = false;
        if (container.Kind == Kind.Constructor)
            CheckThisBeforeSuper(node, container, Diagnostic.X_super_must_be_called_before_accessing_this_in_the_constructor_of_a_derived_class);
        while (true)
        {
            // Now skip arrow functions to get the "real" owner of 'this'.
            if (IsArrowFunction(container))
            {
                container = GetThisContainer(container, false, !thisInComputedPropertyName);
                capturedByArrowFunction = true;
            }
            if (IsComputedPropertyName(container))
            {
                container = GetThisContainer(container, !capturedByArrowFunction, false);
                thisInComputedPropertyName = true;
                continue;
            }
            break;
        }
        if (thisInComputedPropertyName)
        {
            Error(node, Diagnostic.X_this_cannot_be_referenced_in_a_computed_property_name);
        }
        else
        {
            switch (container.Kind)
            {
                case Kind.ModuleDeclaration:
                    Error(node, Diagnostic.X_this_cannot_be_referenced_in_a_module_or_namespace_body);
                    // do not return here so in case if lexical this is captured - it will be reflected in flags on NodeLinks
                    break;
                case Kind.EnumDeclaration:
                    Error(node, Diagnostic.X_this_cannot_be_referenced_in_current_location);
                    // do not return here so in case if lexical this is captured - it will be reflected in flags on NodeLinks
                    break;
            }
        }
        var t = TryGetThisTypeAtEx(node, true, container);
        if (noImplicitThis)
        {
            var globalThisType = GetTypeOfSymbol(globalThisSymbol);
            if (t == globalThisType && capturedByArrowFunction)
            {
                Error(node, Diagnostic.The_containing_arrow_function_captures_the_global_value_of_this);
            }
            else if (t is null)
            {
                // With noImplicitThis, functions may not reference 'this' if it has type 'any'
                var diag = Error(node, Diagnostic.X_this_implicitly_has_type_any_because_it_does_not_have_a_type_annotation);
                if (!IsSourceFile(container))
                {
                    var outsideThis = TryGetThisTypeAt(container);
                    if (outsideThis is not null && outsideThis != globalThisType)
                        diag.AddRelatedInfo(CreateDiagnosticForNode(container, Diagnostic.An_outer_value_of_this_is_shadowed_by_this_container));
                }
            }
        }
        return t ?? AnyType;
    }

    private void CheckThisBeforeSuper(Node node, Node container, Diagnostic diagnosticMessage)
    {
        var containingClassDecl = container.Parent!;
        var baseTypeNode = GetClassExtendsHeritageElement(containingClassDecl);
        // If a containing class does not have extends clause or the class extends null
        // skip checking whether super statement is called before "this" accessing.
        if (baseTypeNode is not null && !ClassDeclarationExtendsNull(containingClassDecl))
        {
            if (GetFlowNodeOfNode(node) is { } flowNode && !IsPostSuperFlowNode(flowNode, false))
                Error(node, diagnosticMessage);
        }
    }

    // ---- satisfies --------------------------------------------------------------------------------------

    private Type CheckSatisfiesExpression(Node node)
    {
        var typeNode = node.Type()!;
        CheckSourceElement(typeNode);
        var exprType = CheckExpression(node.Expression()!);
        var targetType = GetTypeFromTypeNode(typeNode);
        if (IsErrorType(targetType))
            return targetType;
        CheckTypeAssignableToAndOptionallyElaborate(exprType, targetType, node, node.Expression(), Diagnostic.Type_0_does_not_satisfy_the_expected_type_1, null);
        return exprType;
    }

    // ---- delete -----------------------------------------------------------------------------------------

    private Type CheckDeleteExpression(Node node)
    {
        CheckExpression(node.Expression()!);
        var expr = SkipParentheses(node.Expression()!);
        if (!IsAccessExpression(expr))
        {
            Error(expr, Diagnostic.The_operand_of_a_delete_operator_must_be_a_property_reference);
            return BooleanType;
        }
        if (IsPropertyAccessExpression(expr) && IsPrivateIdentifier(expr.Name()!))
            Error(expr, Diagnostic.The_operand_of_a_delete_operator_cannot_be_a_private_identifier);
        var symbol = GetExportSymbolOfValueSymbolIfExported(GetResolvedSymbolOrNil(expr));
        // A question about the name (GetSymbolAtLocation) leaves the symbol of an index signature here, and the program's
        // diagnostics do not depend on who asked before: such a key is no required property.
        if (symbol is not null && (GetCheckFlags(symbol) & CheckFlags.IndexSymbol) == 0)
        {
            if (IsReadonlySymbol(symbol))
                Error(expr, Diagnostic.The_operand_of_a_delete_operator_cannot_be_a_read_only_property);
            else
                CheckDeleteExpressionMustBeOptional(expr, symbol);
        }
        return BooleanType;
    }

    private void CheckDeleteExpressionMustBeOptional(Node expr, Symbol symbol)
    {
        var t = GetTypeOfSymbol(symbol);
        if (strictNullChecks && (t.Flags & (TypeFlags.AnyOrUnknown | TypeFlags.Never)) == 0)
        {
            var isOptional = exactOptionalPropertyTypes ? (symbol.Flags & SymbolFlags.Optional) != 0 : HasTypeFacts(t, TypeFacts.IsUndefined);
            if (!isOptional)
                Error(expr, Diagnostic.The_operand_of_a_delete_operator_must_be_optional);
        }
    }

    // ---- unary and conditional expressions -----------------------------------------------------------

    private Type CheckPrefixUnaryExpression(Node node)
    {
        var operand = node.Expression()!;
        var operandType = CheckExpression(operand);
        if (operandType == silentNeverType)
            return silentNeverType;
        switch (operand.Kind)
        {
            case Kind.NumericLiteral:
                switch (node.OperatorKind)
                {
                    case Kind.MinusToken:
                        return GetFreshTypeOfLiteralType(GetNumberLiteralType(-JsNumber.FromString(operand.Text)));
                    case Kind.PlusToken:
                        return GetFreshTypeOfLiteralType(GetNumberLiteralType(+JsNumber.FromString(operand.Text)));
                }
                break;
            case Kind.BigIntLiteral:
                if (node.OperatorKind == Kind.MinusToken)
                    return GetFreshTypeOfLiteralType(GetBigIntLiteralType(JsNumber.ParsePseudoBigInt(operand.Text, true)));
                break;
        }
        switch (node.OperatorKind)
        {
            case Kind.PlusToken or Kind.MinusToken or Kind.TildeToken:
                CheckNonNullType(operandType, operand);
                if (MaybeTypeOfKindConsideringBaseConstraint(operandType, TypeFlags.ESSymbolLike))
                    Error(operand, Diagnostic.The_0_operator_cannot_be_applied_to_type_symbol, TokenToString(node.OperatorKind));
                if (node.OperatorKind == Kind.PlusToken)
                {
                    if (MaybeTypeOfKindConsideringBaseConstraint(operandType, TypeFlags.BigIntLike))
                        Error(operand, Diagnostic.Operator_0_cannot_be_applied_to_type_1, TokenToString(node.OperatorKind), TypeToString(GetBaseTypeOfLiteralType(operandType)));
                    return NumberType;
                }
                return GetUnaryResultType(operandType);
            case Kind.ExclamationToken:
            {
                CheckTruthinessOfType(operandType, operand);
                // bug: a local literal can hold the changed value (Observations.cs), and `!o.n` is then false at the type true.
                NeedNulls(operandType);
                var facts = GetTypeFacts(operandType, TypeFacts.Truthy | TypeFacts.Falsy);
                if (facts == TypeFacts.Truthy)
                    return falseType;
                if (facts == TypeFacts.Falsy)
                    return trueType;
                return BooleanType;
            }
            case Kind.PlusPlusToken or Kind.MinusMinusToken:
            {
                var ok = CheckArithmeticOperandType(operand, CheckNonNullType(operandType, operand), Diagnostic.An_arithmetic_operand_must_be_of_type_any_number_bigint_or_an_enum_type, false);
                if (ok)
                {
                    // run check only if former checks succeeded to avoid reporting cascading errors
                    CheckReferenceExpression(operand, Diagnostic.The_operand_of_an_increment_or_decrement_operator_must_be_a_variable_or_a_property_access,
                        Diagnostic.The_operand_of_an_increment_or_decrement_operator_may_not_be_an_optional_property_access);
                }
                return GetUnaryResultType(operandType);
            }
        }
        return ErrorType;
    }

    private Type CheckPostfixUnaryExpression(Node node)
    {
        var operand = node.Expression()!;
        var operandType = CheckExpression(operand);
        if (operandType == silentNeverType)
            return silentNeverType;
        var ok = CheckArithmeticOperandType(operand, CheckNonNullType(operandType, operand), Diagnostic.An_arithmetic_operand_must_be_of_type_any_number_bigint_or_an_enum_type, false);
        if (ok)
        {
            // run check only if former checks succeeded to avoid reporting cascading errors
            CheckReferenceExpression(operand, Diagnostic.The_operand_of_an_increment_or_decrement_operator_must_be_a_variable_or_a_property_access,
                Diagnostic.The_operand_of_an_increment_or_decrement_operator_may_not_be_an_optional_property_access);
        }
        return GetUnaryResultType(operandType);
    }

    private Type CheckConditionalExpression(Node node, CheckMode checkMode)
    {
        var t = CheckTruthinessExpression(node.ConditionSlot!, checkMode);
        CheckTestingKnownTruthyCallableOrAwaitableOrEnumMemberType(node.ConditionSlot!, t, node.WhenTrueSlot);
        var type1 = CheckExpressionEx(node.WhenTrueSlot!, checkMode);
        var type2 = CheckExpressionEx(node.WhenFalseSlot!, checkMode);
        // Subtype reduction can discard a declared union member in favor of an
        // equivalent fresh literal, depending on the order the types were interned.
        // Keep the union when the literal can be constructed as one of its members.
        if (LiteralEnters(node.WhenTrueSlot!, type1, type2))
            return type2;
        if (LiteralEnters(node.WhenFalseSlot!, type2, type1))
            return type1;
        return JoinType(type1, type2);   // Profile/Checker.JoinViews.cs

        bool LiteralEnters(Node branch, Type literal, Type union)
        {
            if ((union.Flags & TypeFlags.Union) == 0)
                return false;
            branch = SkipParentheses(branch);
            if (IsConstAssertion(branch))
                branch = SkipParentheses(branch.Expression()!);
            // spec: CMP-HIL-006(4). A new record may borrow a readonly child.
            return branch.Kind == Kind.ObjectLiteralExpression && !LosesReadonlyChild(literal, union) && union.Types().Any(member =>
                (member.Flags & TypeFlags.Object) != 0 && IsTypeSubtypeOf(literal, member));
        }
    }

    // ---- implicit any -------------------------------------------------------------------------------

    internal void ReportImplicitAny(Node declaration, Type t, WideningKind wideningKind)
    {
        var typeAsString = TypeToString(GetWidenedType(t));
        Diagnostic diagnostic;
        switch (declaration.Kind)
        {
            case Kind.BinaryExpression or Kind.PropertyDeclaration or Kind.PropertySignature:
                diagnostic = noImplicitAny ? Diagnostic.Member_0_implicitly_has_an_1_type : Diagnostic.Member_0_implicitly_has_an_1_type_but_a_better_type_may_be_inferred_from_usage;
                break;
            case Kind.Parameter:
            {
                if (declaration.Name() is { Kind: Kind.Identifier } name)
                {
                    var parent = declaration.Parent!;
                    if (parent.Kind is Kind.CallSignature or Kind.MethodSignature or Kind.FunctionType && IndexOf(parent.Parameters(), declaration) >= 0 &&
                        (IsTypeKeywordName(name.Text) || ResolveName(declaration, name.Text, SymbolFlags.Type, null, true, false) is not null))
                    {
                        var newName = "arg" + IndexOf(parent.Parameters(), declaration).ToString(System.Globalization.CultureInfo.InvariantCulture);
                        var typeName = DeclarationNameToString(name) + (declaration.DotDotDotTokenSlot is not null ? "[]" : "");
                        ErrorOrSuggestion(noImplicitAny, declaration, Diagnostic.Parameter_has_a_name_but_no_type_Did_you_mean_0_Colon_1, newName, typeName);
                        return;
                    }
                }
                if (declaration.DotDotDotTokenSlot is not null)
                    diagnostic = noImplicitAny ? Diagnostic.Rest_parameter_0_implicitly_has_an_any_type : Diagnostic.Rest_parameter_0_implicitly_has_an_any_type_but_a_better_type_may_be_inferred_from_usage;
                else
                    diagnostic = noImplicitAny ? Diagnostic.Parameter_0_implicitly_has_an_1_type : Diagnostic.Parameter_0_implicitly_has_an_1_type_but_a_better_type_may_be_inferred_from_usage;
                break;
            }
            case Kind.BindingElement:
                diagnostic = Diagnostic.Binding_element_0_implicitly_has_an_1_type;
                if (!noImplicitAny)
                {
                    // Don't issue a suggestion for binding elements since the codefix doesn't yet support them.
                    return;
                }
                break;
            case Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.MethodSignature or Kind.GetAccessor or Kind.SetAccessor or
                Kind.FunctionExpression or Kind.ArrowFunction:
                if (noImplicitAny && declaration.Name() is null)
                {
                    if (wideningKind == WideningKind.GeneratorYield)
                        Error(declaration, Diagnostic.Generator_implicitly_has_yield_type_0_Consider_supplying_a_return_type_annotation, typeAsString);
                    else
                        Error(declaration, Diagnostic.Function_expression_which_lacks_return_type_annotation_implicitly_has_an_0_return_type, typeAsString);
                    return;
                }
                if (!noImplicitAny)
                    diagnostic = Diagnostic.X_0_implicitly_has_an_1_return_type_but_a_better_type_may_be_inferred_from_usage;
                else if (wideningKind == WideningKind.GeneratorYield)
                    diagnostic = Diagnostic.X_0_which_lacks_return_type_annotation_implicitly_has_an_1_yield_type;
                else
                    diagnostic = Diagnostic.X_0_which_lacks_return_type_annotation_implicitly_has_an_1_return_type;
                break;
            case Kind.MappedType:
                if (noImplicitAny)
                    Error(declaration, Diagnostic.Mapped_object_type_implicitly_has_an_any_template_type);
                return;
            default:
                diagnostic = noImplicitAny ? Diagnostic.Variable_0_implicitly_has_an_1_type : Diagnostic.Variable_0_implicitly_has_an_1_type_but_a_better_type_may_be_inferred_from_usage;
                break;
        }
        ErrorOrSuggestion(noImplicitAny, declaration, diagnostic, DeclarationNameToString(GetNameOfDeclaration(declaration)), typeAsString);
    }

    // ast.IsTypeNodeKind(scanner.IdentifierToKeywordKind(name)): the type keywords.
    private static bool IsTypeKeywordName(string name) =>
        name is "any" or "unknown" or "number" or "bigint" or "object" or "boolean" or "string" or "symbol" or "void" or "undefined" or "never" or "this" or "null";

    internal void ReportErrorsFromWidening(Node declaration, Type t, WideningKind wideningKind)
    {
        if (noImplicitAny && (t.ObjectFlags & ObjectFlags.ContainsWideningType) != 0)
        {
            if (wideningKind == WideningKind.Normal || IsFunctionLikeDeclaration(declaration) && ShouldReportErrorsFromWideningWithContextualSignature(declaration, wideningKind))
            {
                // Report implicit any error within type if possible, otherwise report error on declaration
                if (!ReportWideningErrorsInType(t))
                    ReportImplicitAny(declaration, t, wideningKind);
            }
        }
    }

    private bool ShouldReportErrorsFromWideningWithContextualSignature(Node declaration, WideningKind wideningKind)
    {
        var signature = GetContextualSignatureForFunctionLikeDeclaration(declaration);
        if (signature is null)
            return true;
        var returnType = GetReturnTypeOfSignature(signature);
        var flags = GetFunctionFlags(declaration);
        switch (wideningKind)
        {
            case WideningKind.FunctionReturn:
                if ((flags & FunctionFlags.Generator) != 0)
                    return IsGenericType(returnType); // getIterationTypeOfGeneratorFunctionReturnType is the iteration stream's
                if ((flags & FunctionFlags.Async) != 0)
                    returnType = GetAwaitedTypeNoAlias(returnType) ?? returnType;
                return IsGenericType(returnType);
        }
        return false;
    }

    private bool ReportWideningErrorsInType(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var errorReported = false;
        if ((t.ObjectFlags & ObjectFlags.ContainsWideningType) != 0)
        {
            if ((t.Flags & TypeFlags.Union) != 0)
            {
                if (t.Types().Any(IsEmptyObjectType))
                {
                    errorReported = true;
                }
                else
                {
                    foreach (var s in t.Types())
                        errorReported = errorReported || ReportWideningErrorsInType(s);
                }
            }
            else if (IsArrayOrTupleType(t))
            {
                foreach (var s in GetTypeArguments(t))
                    errorReported = errorReported || ReportWideningErrorsInType(s);
            }
            else if (IsObjectLiteralType(t))
            {
                foreach (var p in GetPropertiesOfObjectType(t))
                {
                    var s = GetTypeOfSymbol(p);
                    if ((s.ObjectFlags & ObjectFlags.ContainsWideningType) != 0)
                    {
                        errorReported = ReportWideningErrorsInType(s);
                        if (!errorReported)
                        {
                            // we need to account for property types coming from object literal type normalization in unions
                            var valueDeclaration = (p.Declarations ?? []).FirstOrDefault(d =>
                                d.Symbol()?.ValueDeclaration is { } vd && vd.Parent == t.Symbol?.ValueDeclaration);
                            if (valueDeclaration is not null)
                            {
                                Error(valueDeclaration, Diagnostic.Object_literal_s_property_0_implicitly_has_an_1_type, SymbolToString(p), TypeToString(GetWidenedType(s)));
                                errorReported = true;
                            }
                        }
                    }
                }
            }
        }
        return errorReported;
    }

    internal static bool DeclarationBelongsToPrivateAmbientMember(Node declaration)
    {
        var memberDeclaration = GetRootDeclaration(declaration);
        if (IsParameterDeclaration(memberDeclaration))
            memberDeclaration = memberDeclaration.Parent!;
        return IsPrivateWithinAmbient(memberDeclaration);
    }

    // getTypeOfAccessorsWorker's implicit-any reports, for an accessor pair with no type: the `any`
    // it falls back to.
    internal Type ReportImplicitAnyAccessor(Symbol symbol, Node? getter, Node? setter, Node? accessor)
    {
        if (setter is not null && !IsPrivateWithinAmbient(setter))
            ErrorOrSuggestion(noImplicitAny, setter, Diagnostic.Property_0_implicitly_has_type_any_because_its_set_accessor_lacks_a_parameter_type_annotation, SymbolToString(symbol));
        else if (getter is not null && !IsPrivateWithinAmbient(getter))
            ErrorOrSuggestion(noImplicitAny, getter, Diagnostic.Property_0_implicitly_has_type_any_because_its_get_accessor_lacks_a_return_type_annotation, SymbolToString(symbol));
        else if (accessor is not null && !IsPrivateWithinAmbient(accessor))
            ErrorOrSuggestion(noImplicitAny, accessor, Diagnostic.Member_0_implicitly_has_an_1_type, SymbolToString(symbol), "any");
        return AnyType;
    }

    // ---- non-null checks ----------------------------------------------------------------------------

    internal Type CheckNonNullTypeWithReporter(Type t, Node node, Action<Node, TypeFacts> reportError)
    {
        if (strictNullChecks && (t.Flags & TypeFlags.Unknown) != 0)
        {
            if (IsEntityNameExpression(node))
            {
                var nodeText = EntityNameToString(node);
                if (nodeText.Length < 100)
                {
                    Error(node, Diagnostic.X_0_is_of_type_unknown, nodeText);
                    return ErrorType;
                }
            }
            Error(node, Diagnostic.Object_is_of_type_unknown);
            return ErrorType;
        }
        var facts = GetTypeFacts(t, TypeFacts.IsUndefinedOrNull);
        if ((facts & TypeFacts.IsUndefinedOrNull) != 0)
        {
            reportError(node, facts);
            var nonNullable = GetNonNullableType(t);
            return (nonNullable.Flags & (TypeFlags.Nullable | TypeFlags.Never)) != 0 ? ErrorType : nonNullable;
        }
        return t;
    }

    internal void ReportObjectPossiblyNullOrUndefinedError(Node node, TypeFacts facts)
    {
        var nodeText = IsEntityNameExpression(node) ? EntityNameToString(node) : "";
        if (node.Kind == Kind.NullKeyword)
        {
            Error(node, Diagnostic.The_value_0_cannot_be_used_here, "null");
            return;
        }
        if (nodeText != "" && nodeText.Length < 100)
        {
            if (IsIdentifier(node) && nodeText == "undefined")
            {
                Error(node, Diagnostic.The_value_0_cannot_be_used_here, "undefined");
                return;
            }
            Error(node, (facts & TypeFacts.IsUndefined) != 0
                ? (facts & TypeFacts.IsNull) != 0 ? Diagnostic.X_0_is_possibly_null_or_undefined : Diagnostic.X_0_is_possibly_undefined
                : Diagnostic.X_0_is_possibly_null, nodeText);
        }
        else
        {
            Error(node, (facts & TypeFacts.IsUndefined) != 0
                ? (facts & TypeFacts.IsNull) != 0 ? Diagnostic.Object_is_possibly_null_or_undefined : Diagnostic.Object_is_possibly_undefined
                : Diagnostic.Object_is_possibly_null);
        }
    }

    // ---- references ---------------------------------------------------------------------------------

    internal bool CheckReferenceExpression(Node expr, Diagnostic invalidReferenceMessage, Diagnostic invalidOptionalChainMessage)
    {
        // References are combinations of identifiers, parentheses, and property accesses.
        var node = SkipOuterExpressions(expr, OuterExpressionKinds.Assertions | OuterExpressionKinds.Parentheses);
        if (node.Kind != Kind.Identifier && !IsAccessExpression(node))
        {
            Error(expr, invalidReferenceMessage);
            return false;
        }
        if ((node.Flags & NodeFlags.OptionalChain) != 0)
        {
            Error(expr, invalidOptionalChainMessage);
            return false;
        }
        return true;
    }

    // ---- spelling suggestions -----------------------------------------------------------------------

    // getSpellingSuggestionForName
    internal Symbol? GetSpellingSuggestionForName(string name, IEnumerable<Symbol> symbols, SymbolFlags meaning)
    {
        string GetCandidateName(Symbol candidate)
        {
            var candidateName = SymbolName(candidate);
            if (candidateName.Length == 0 || candidateName[0] == '"' || candidateName[0] == InternalSymbolName.Prefix[0])
                return "";
            if ((candidate.Flags & meaning) != 0)
                return candidateName;
            if ((candidate.Flags & SymbolFlags.Alias) != 0)
            {
                var alias = TryResolveAliasForSuggestion(candidate);
                if (alias is not null && (alias.Flags & meaning) != 0)
                    return candidateName;
            }
            return "";
        }
        return GetSpellingSuggestion(name, symbols, GetCandidateName, CompareSymbols);
    }

    // checker.go tryResolveAlias. A spelling suggestion is speculative. It
    // must not mark the alias being checked as part of a resolution cycle.
    private Symbol? TryResolveAliasForSuggestion(Symbol symbol)
    {
        if (AliasSymbolLinksOf(symbol).AliasTarget is null && FindResolutionCycleStartIndex(symbol, TypeSystemPropertyName.AliasTarget) >= 0)
            return null;
        var target = ResolveAlias(symbol);
        return target == unknownSymbol ? null : target;
    }

    // core.GetSpellingSuggestion
    internal static T? GetSpellingSuggestion<T>(string name, IEnumerable<T> candidates, Func<T, string> getName, Func<T, T, int> compare) where T : class
    {
        var runeName = name.EnumerateRunes().ToArray();
        var maximumLengthDifference = Math.Max(2, (int)(runeName.Length * 0.34));
        var bestDistance = Math.Floor(runeName.Length * 0.4) + 0.9; // If the best result is worse than this, don't bother.
        T? bestCandidate = null;
        foreach (var candidate in candidates)
        {
            var candidateName = getName(candidate);
            var candidateRunes = candidateName.EnumerateRunes().ToArray();
            // Upstream measures the candidate in UTF-8 bytes and the name in runes.
            var candidateLength = System.Text.Encoding.UTF8.GetByteCount(candidateName);
            var maxLen = Math.Max(candidateLength, runeName.Length);
            var minLen = Math.Min(candidateLength, runeName.Length);
            if (candidateName.Length != 0 && maxLen - minLen <= maximumLengthDifference)
            {
                if (candidateName == name)
                    continue;
                // Only consider candidates less than 3 characters long when they differ by case.
                // Otherwise, don't bother, since a user would usually notice differences of a 2-character name.
                if (candidateLength < 3 && !string.Equals(candidateName, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                var distance = LevenshteinWithMax(runeName, candidateRunes, bestDistance);
                if (distance < 0)
                    continue;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestCandidate = candidate;
                }
                else if (bestCandidate is null || compare(candidate, bestCandidate) < 0)
                {
                    bestCandidate = candidate;
                }
            }
        }
        return bestCandidate;
    }

    private static double LevenshteinWithMax(System.Text.Rune[] s1, System.Text.Rune[] s2, double maxValue)
    {
        var previous = new double[s2.Length + 1];
        var current = new double[s2.Length + 1];
        var big = maxValue + 0.01;
        for (var i = 0; i < previous.Length; i++)
            previous[i] = i;
        for (var i = 1; i <= s1.Length; i++)
        {
            if ((i & 31) == 0)
                Caldril.Core.CompilationBudget.Checkpoint();
            var c1 = s1[i - 1];
            var minJ = Math.Max((int)Math.Ceiling(i - maxValue), 1);
            var maxJ = Math.Min((int)Math.Floor(maxValue + i), s2.Length);
            double colMin = i;
            current[0] = colMin;
            for (var j = 1; j < minJ; j++)
                current[j] = big;
            for (var j = minJ; j <= maxJ; j++)
            {
                var substitutionDistance = System.Text.Rune.ToLowerInvariant(s1[i - 1]) == System.Text.Rune.ToLowerInvariant(s2[j - 1])
                    ? previous[j - 1] + 0.1
                    : previous[j - 1] + 2;
                var dist = c1 == s2[j - 1]
                    ? previous[j - 1]
                    : Math.Min(previous[j] + 1, Math.Min(current[j - 1] + 1, substitutionDistance));
                current[j] = dist;
                colMin = Math.Min(colMin, dist);
            }
            for (var j = maxJ + 1; j <= s2.Length; j++)
                current[j] = big;
            if (colMin > maxValue)
            {
                // Give up -- everything in this column is > max and it can't get better in future columns.
                return -1;
            }
            (previous, current) = (current, previous);
        }
        var res = previous[s2.Length];
        return res > maxValue ? -1 : res;
    }
}
