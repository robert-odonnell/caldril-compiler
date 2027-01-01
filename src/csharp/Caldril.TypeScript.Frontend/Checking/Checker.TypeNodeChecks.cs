// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkTypeReferenceNode, checkTypeReferenceOrImport, checkTypeArgumentConstraints,
// checkTypePredicate, getTypePredicateParent, checkIfTypePredicateVariableIsDeclaredInBindingPattern,
// checkTypeQuery, checkTypeLiteral, checkArrayType, checkTupleType, checkUnionOrIntersectionType,
// checkThisType, checkTypeOperator, checkConditionalType, checkInferType, checkTemplateLiteralType,
// checkImportType, checkNamedTupleMember, checkIndexedAccessType, checkMappedType, checkJSDocType.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Deprecation suggestions (JSDoc @deprecated) are not translated.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private void CheckTypeReferenceNode(Node node)
    {
        CheckGrammarTypeArguments(node, node.TypeArgumentsList);
        CheckSourceElements(node.TypeArguments());
        if (!(IsConstTypeReference(node) && IsAssertionExpression(node.Parent!)))
            CheckTypeReferenceOrImport(node);
    }

    internal void CheckTypeReferenceOrImport(Node node)
    {
        var t = GetTypeFromTypeNode(node);
        if (!IsErrorType(t))
        {
            if (node.TypeArguments().Count != 0)
            {
                var typeParameters = GetTypeParametersForTypeReferenceOrImport(node);
                if (typeParameters is { Count: > 0 })
                    CheckTypeArgumentConstraints(node, typeParameters);
            }
        }
    }

    private bool CheckTypeArgumentConstraints(Node node, IReadOnlyList<Type> typeParameters)
    {
        List<Type>? typeArguments = null;
        TypeMapper? mapper = null;
        var result = true;
        // A type alias only names its argument: no value is held as the constraint, so the profile's relation does not ask.
        var named = assignmentSites?.Count ?? 0;
        for (var i = 0; i < typeParameters.Count; i++)
        {
            var constraint = GetConstraintOfTypeParameter(typeParameters[i]);
            if (constraint is not null)
            {
                if (typeArguments is null)
                {
                    typeArguments = GetEffectiveTypeArguments(node, typeParameters);
                    mapper = TypeMapper.NewTypeMapper(typeParameters, typeArguments);
                }
                var typeArgumentNodes = node.TypeArguments();
                var before = assignmentSites?.Count ?? 0;
                result = result && CheckTypeAssignableTo(typeArguments[i], InstantiateType(constraint, mapper)!, i < typeArgumentNodes.Count ? typeArgumentNodes[i] : null,
                    Diagnostic.Type_0_does_not_satisfy_the_constraint_1);
                // In T extends Box<infer U, any> and a type alias's own bound,
                // 'any' is a wildcard in a type test. No value is converted to
                // the constraint here. Keep TypeScript's check above.
                if (assignmentSites is { } checks && checks.Count > before && IsTypeAny(typeArguments[i]) &&
                    FindAncestor(node, static part => part.Parent is { Kind: Kind.ConditionalType } test && test.ExtendsTypeSlot == part ||
                        part.Parent is { Kind: Kind.TypeParameter, Parent.Kind: Kind.TypeAliasDeclaration } parameter && parameter.ConstraintSlot == part) is not null)
                    checks.RemoveRange(before, checks.Count - before);
            }
        }
        if (assignmentSites is { } sites && sites.Count > named && typeParameters[0].Symbol?.Declarations is [{ Parent.Kind: Kind.TypeAliasDeclaration }, ..])
            sites.RemoveRange(named, sites.Count - named);
        return result;
    }

    private void CheckTypePredicate(Node node)
    {
        // Always check the predicate's type so nested type errors are reported even when the
        // predicate is in an invalid position, keeping diagnostics stable.
        CheckSourceElement(node.Type());
        var parent = GetTypePredicateParent(node);
        if (parent is null)
        {
            // The parent must not be valid.
            Error(node, Diagnostic.A_type_predicate_is_only_allowed_in_return_type_position_for_functions_and_methods);
            return;
        }
        var signature = GetSignatureFromDeclaration(parent);
        var typePredicate = GetTypePredicateOfSignature(signature);
        if (typePredicate is null)
            return;
        var parameterName = node.NameSlot;
        if (typePredicate.Kind is not (TypePredicateKind.This or TypePredicateKind.AssertsThis))
        {
            if (typePredicate.ParameterIndex >= 0)
            {
                if (SignatureHasRestParameter(signature) && typePredicate.ParameterIndex == signature.Parameters.Count - 1)
                {
                    Error(parameterName, Diagnostic.A_type_predicate_cannot_reference_a_rest_parameter);
                }
                else if (typePredicate.Type is not null)
                {
                    var diags = new List<CheckerDiagnostic>();
                    if (!CheckTypeAssignableToEx(typePredicate.Type, GetTypeOfSymbol(signature.Parameters[typePredicate.ParameterIndex]), node.Type(), null, diags))
                        AddDiagnostic(CheckerDiagnostic.CreateChain(diags[0], Diagnostic.A_type_predicate_s_type_must_be_assignable_to_its_parameter_s_type));
                }
            }
            else if (parameterName is not null)
            {
                var hasReportedError = false;
                foreach (var param in parent.Parameters())
                {
                    var name = param.Name();
                    if (IsBindingPattern(name) && CheckIfTypePredicateVariableIsDeclaredInBindingPattern(name!, parameterName, typePredicate.ParameterName ?? ""))
                    {
                        hasReportedError = true;
                        break;
                    }
                }
                if (!hasReportedError)
                    Error(parameterName, Diagnostic.Cannot_find_parameter_0, typePredicate.ParameterName);
            }
        }
    }

    private static Node? GetTypePredicateParent(Node node)
    {
        var parent = node.Parent!;
        switch (parent.Kind)
        {
            case Kind.ArrowFunction or Kind.CallSignature or Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.FunctionType or
                Kind.MethodDeclaration or Kind.MethodSignature:
                if (node == parent.Type())
                    return parent;
                break;
        }
        return null;
    }

    private bool CheckIfTypePredicateVariableIsDeclaredInBindingPattern(Node pattern, Node predicateVariableNode, string predicateVariableName)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var element in pattern.ElementsList ?? [])
        {
            var name = element.Name();
            if (name is null)
                continue;
            if (IsIdentifier(name) && name.Text == predicateVariableName)
            {
                Error(predicateVariableNode, Diagnostic.A_type_predicate_cannot_reference_element_0_in_a_binding_pattern, predicateVariableName);
                return true;
            }
            if (name.Kind is Kind.ArrayBindingPattern or Kind.ObjectBindingPattern)
            {
                if (CheckIfTypePredicateVariableIsDeclaredInBindingPattern(name, predicateVariableNode, predicateVariableName))
                    return true;
            }
        }
        return false;
    }

    private void CheckTypeQuery(Node node) => GetTypeFromTypeQueryNode(node);

    private void CheckTypeLiteral(Node node)
    {
        CheckSourceElements(node.Members());
        var t = GetTypeFromTypeLiteralOrFunctionOrConstructorTypeNode(node);
        if (t.Symbol is not null)
            CheckIndexConstraints(t, t.Symbol, false);
        CheckTypeForDuplicateIndexSignatures(node);
        CheckObjectTypeForDuplicateDeclarations(node, false);
    }

    private void CheckArrayType(Node node) => CheckSourceElement(node.Type());

    private void CheckTupleType(Node node)
    {
        var seenOptionalElement = false;
        var seenRestElement = false;
        var elements = node.ElementsList ?? [];
        foreach (var e in elements)
        {
            var flags = GetTupleElementFlags(e);
            if ((flags & ElementFlags.Variadic) != 0)
            {
                var t = GetTypeFromTypeNode(e.Type()!);
                if (!IsArrayLikeType(t))
                {
                    Error(e, Diagnostic.A_rest_element_type_must_be_an_array_type);
                    break;
                }
                if (IsArrayType(t) || IsTupleType(t) && (t.TargetTupleType().CombinedFlags & ElementFlags.Rest) != 0)
                    flags |= ElementFlags.Rest;
            }
            if ((flags & ElementFlags.Rest) != 0)
            {
                if (seenRestElement)
                {
                    GrammarErrorOnNode(e, Diagnostic.A_rest_element_cannot_follow_another_rest_element);
                    break;
                }
                seenRestElement = true;
            }
            else if ((flags & ElementFlags.Optional) != 0)
            {
                if (seenRestElement)
                {
                    GrammarErrorOnNode(e, Diagnostic.An_optional_element_cannot_follow_a_rest_element);
                    break;
                }
                seenOptionalElement = true;
            }
            else if ((flags & ElementFlags.Required) != 0 && seenOptionalElement)
            {
                GrammarErrorOnNode(e, Diagnostic.A_required_element_cannot_follow_an_optional_element);
                break;
            }
        }
        CheckSourceElements(elements);
        GetTypeFromTypeNode(node);
    }

    private void CheckUnionOrIntersectionType(Node node)
    {
        ForEachChildCheck(node);
        GetTypeFromTypeNode(node);
    }

    private void CheckThisType(Node node) => GetTypeFromThisTypeNode(node);

    private void CheckTypeOperator(Node node)
    {
        CheckGrammarTypeOperatorNode(node);
        CheckSourceElement(node.Type());
    }

    private void CheckConditionalType(Node node) => ForEachChildCheck(node);

    private void CheckInferType(Node node)
    {
        if (FindAncestor(node, static n => n.Parent is { Kind: Kind.ConditionalType } parent && parent.ExtendsTypeSlot == n) is null)
            GrammarErrorOnNode(node, Diagnostic.X_infer_declarations_are_only_permitted_in_the_extends_clause_of_a_conditional_type);
        var typeParameterDeclarationNode = node.TypeParameterSlot!;
        CheckSourceElement(typeParameterDeclarationNode);
        var symbol = GetSymbolOfDeclaration(typeParameterDeclarationNode)!;
        if ((symbol.Declarations?.Count ?? 0) > 1)
        {
            var links = DeclaredTypeLinksOf(symbol);
            if (!links.TypeParametersChecked)
            {
                links.TypeParametersChecked = true;
                var typeParameter = GetDeclaredTypeOfTypeParameter(symbol);
                var declarations = GetDeclarationsOfKind(symbol, Kind.TypeParameter);
                if (!AreTypeParametersIdentical(declarations, [typeParameter], static decl => [decl]))
                {
                    // Report an error on every conflicting declaration.
                    var name = SymbolToString(symbol);
                    foreach (var declaration in declarations)
                        Error(declaration.Name(), Diagnostic.All_declarations_of_0_must_have_identical_constraints, name);
                }
            }
        }
        RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckTemplateLiteralType(Node node)
    {
        foreach (var span in TemplateLiteralTypeSpans(node))
        {
            CheckSourceElement(span.Type());
            var t = GetTypeFromTypeNode(span.Type()!);
            CheckTypeAssignableTo(t, templateConstraintType, span.Type(), null);
        }
        GetTypeFromTypeNode(node);
    }

    // TemplateLiteralTypeNode.TemplateSpans: the adapter keeps the spans as children with a type.
    private static IEnumerable<Node> TemplateLiteralTypeSpans(Node node) =>
        node.Children.Where(static child => child.Kind == Kind.TemplateLiteralTypeSpan && child.Type() is not null);

    private void CheckImportType(Node node)
    {
        CheckSourceElement(node.Type());
        CheckSourceElement(node.ModuleAttributesSlot);
        // As in checkImportType, resolving the imported symbol instantiates its arguments.
        // A separate source-element walk would also validate deferred indexed accesses.
        CheckTypeReferenceOrImport(node);
        if (ChecksImportTypeArguments)
            foreach (var argument in node.TypeArguments())
                CheckSourceElement(argument);
        CheckImportAttributes(node);
    }

    // TypeScript accepts the JSDoc type operators while parsing a source file.
    // Check their operands even when the notation itself is invalid in .ts.
    private void CheckJSDocType(Node node)
    {
        if (node.Kind == Kind.JSDocAllType)
        {
            GrammarErrorOnNode(node, Diagnostic.JsDocTypeOutsideComment);
            return;
        }
        var operand = node.Type()!;
        var postfix = node.Pos == operand.Pos;
        var message = postfix
            ? Diagnostic.InvalidTypeSuffix
            : Diagnostic.InvalidTypePrefix;
        var type = GetTypeFromTypeNode(operand);
        if (node.Kind == Kind.JSDocNullableType && type != NeverType && type != VoidType)
            type = GetNullableType(type, postfix ? TypeFlags.Undefined : TypeFlags.Nullable);
        GrammarErrorOnNode(node, message, node.Kind == Kind.JSDocNullableType ? "?" : "!", TypeToString(type));
        CheckSourceElement(operand);
    }

    private void CheckNamedTupleMember(Node node)
    {
        if (node.DotDotDotTokenSlot is not null && node.QuestionTokenSlot is not null)
            GrammarErrorOnNode(node, Diagnostic.A_tuple_member_cannot_be_both_optional_and_rest);
        var type = node.Type()!;
        if (type.Kind == Kind.OptionalType)
            GrammarErrorOnNode(type, Diagnostic.A_labeled_tuple_element_is_declared_as_optional_with_a_question_mark_after_the_name_and_before_the_colon_rather_than_after_the_type);
        if (type.Kind == Kind.RestType)
            GrammarErrorOnNode(type, Diagnostic.A_labeled_tuple_element_is_declared_as_rest_with_a_before_the_name_rather_than_before_the_type);
        CheckSourceElement(node.Type());
        GetTypeFromTypeNode(node);
    }

    private void CheckIndexedAccessType(Node node)
    {
        ForEachChildCheck(node);
        CheckIndexedAccessIndexType(GetTypeFromIndexedAccessTypeNode(node), node);
    }

    private void CheckMappedType(Node node)
    {
        CheckGrammarMappedType(node);
        CheckSourceElement(node.TypeParameterSlot);
        CheckSourceElement(node.NameTypeSlot);
        CheckSourceElement(node.Type());
        if (node.Type() is null)
            ReportImplicitAny(node, AnyType, WideningKind.Normal);
        var t = GetTypeFromMappedTypeNode(node);
        var nameType = GetNameTypeFromMappedType(t);
        if (nameType is not null)
        {
            CheckTypeAssignableTo(nameType, stringNumberSymbolType, node.NameTypeSlot, null);
        }
        else
        {
            var constraintType = GetConstraintTypeFromMappedType(t);
            CheckTypeAssignableTo(constraintType, stringNumberSymbolType, node.TypeParameterSlot!.ConstraintSlot, null);
        }
    }
}
