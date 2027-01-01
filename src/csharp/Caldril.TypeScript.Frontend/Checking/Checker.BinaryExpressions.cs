// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkBinaryLikeExpression, checkDestructuringAssignment, checkObjectLiteralAssignment,
// checkObjectLiteralDestructuringPropertyAssignment, checkArrayLiteralAssignment,
// checkArrayLiteralDestructuringElementAssignment, checkReferenceAssignment, reportOperatorError,
// reportOperatorErrorUnless, getBaseTypesIfUnrelated, checkAssignmentOperator,
// getSuggestedBooleanOperator, checkArithmeticOperandType, checkForDisallowedESSymbolOperand,
// checkNaNEquality, isGlobalNaN, isSideEffectFree, isIndirectCall, checkInstanceOfExpression
// (including resolveInstanceofExpression), checkInExpression,
// hasEmptyObjectIntersection, isExactOptionalPropertyMismatch, areTypesComparable,
// isLiteralExpressionOfObject.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Destructuring assignments use getFlowTypeOfDestructuring.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type CheckBinaryLikeExpression(Node left, Node operatorToken, Node right, CheckMode checkMode, Node? errorNode)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var op = operatorToken.Kind;
        if (op == Kind.EqualsToken && left.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression)
            return CheckDestructuringAssignment(left, CheckExpressionEx(right, checkMode), checkMode, right.Kind == Kind.ThisKeyword);
        var leftType = CheckExpressionEx(left, checkMode);
        var rightType = CheckExpressionEx(right, checkMode);
        errorNode ??= operatorToken.Parent ?? left;
        if (IsLogicalOrCoalescingBinaryOperator(op))
        {
            var parent = left.Parent!.Parent;
            while (parent is not null && (IsParenthesizedExpression(parent) || IsLogicalOrCoalescingBinaryExpression(parent)))
                parent = parent.Parent;
            if (op == Kind.AmpersandAmpersandToken || parent is { Kind: Kind.IfStatement })
                CheckTestingKnownTruthyCallableOrAwaitableOrEnumMemberType(left, leftType, parent is { Kind: Kind.IfStatement } ifStatement ? ifStatement.StatementSlot : null);
            if (IsLogicalBinaryOperator(op))
                CheckTruthinessOfType(leftType, left);
        }
        switch (op)
        {
            case Kind.AsteriskToken or Kind.AsteriskAsteriskToken or Kind.AsteriskEqualsToken or Kind.AsteriskAsteriskEqualsToken or
                Kind.SlashToken or Kind.SlashEqualsToken or Kind.PercentToken or Kind.PercentEqualsToken or Kind.MinusToken or
                Kind.MinusEqualsToken or Kind.LessThanLessThanToken or Kind.LessThanLessThanEqualsToken or Kind.GreaterThanGreaterThanToken or
                Kind.GreaterThanGreaterThanEqualsToken or Kind.GreaterThanGreaterThanGreaterThanToken or Kind.GreaterThanGreaterThanGreaterThanEqualsToken or
                Kind.BarToken or Kind.BarEqualsToken or Kind.CaretToken or Kind.CaretEqualsToken or Kind.AmpersandToken or Kind.AmpersandEqualsToken:
            {
                if (leftType == silentNeverType || rightType == silentNeverType)
                    return silentNeverType;
                leftType = CheckNonNullType(leftType, left);
                rightType = CheckNonNullType(rightType, right);
                // if a user tries to apply a bitwise operator to 2 boolean operands
                // try and return them a helpful suggestion
                if ((leftType.Flags & TypeFlags.BooleanLike) != 0 && (rightType.Flags & TypeFlags.BooleanLike) != 0)
                {
                    var suggestedOperator = GetSuggestedBooleanOperator(op);
                    if (suggestedOperator != Kind.Unknown)
                    {
                        Error(operatorToken, Diagnostic.The_0_operator_is_not_allowed_for_boolean_types_Consider_using_1_instead, TokenToString(operatorToken.Kind), TokenToString(suggestedOperator));
                        return NumberType;
                    }
                }
                // otherwise just check each operand separately and report errors as normal
                var leftOk = CheckArithmeticOperandType(left, leftType, Diagnostic.The_left_hand_side_of_an_arithmetic_operation_must_be_of_type_any_number_bigint_or_an_enum_type, true);
                var rightOk = CheckArithmeticOperandType(right, rightType, Diagnostic.The_right_hand_side_of_an_arithmetic_operation_must_be_of_type_any_number_bigint_or_an_enum_type, true);
                Type resultType;
                // If both are any or unknown, allow operation; assume it will resolve to number
                if (IsTypeAssignableToKind(leftType, TypeFlags.AnyOrUnknown) && IsTypeAssignableToKind(rightType, TypeFlags.AnyOrUnknown) ||
                    !MaybeTypeOfKind(leftType, TypeFlags.BigIntLike) && !MaybeTypeOfKind(rightType, TypeFlags.BigIntLike))
                {
                    resultType = NumberType;
                }
                else if (BothAreBigIntLike(leftType, rightType))
                {
                    switch (op)
                    {
                        case Kind.GreaterThanGreaterThanGreaterThanToken or Kind.GreaterThanGreaterThanGreaterThanEqualsToken:
                            ReportOperatorError(leftType, op, rightType, errorNode, null);
                            break;
                        case Kind.AsteriskAsteriskToken or Kind.AsteriskAsteriskEqualsToken:
                            if (compilerOptions.GetEmitScriptTarget() < ScriptTarget.ES2016)
                                Error(errorNode, Diagnostic.Exponentiation_cannot_be_performed_on_bigint_values_unless_the_target_option_is_set_to_es2016_or_later);
                            break;
                    }
                    resultType = BigintType;
                }
                else
                {
                    ReportOperatorError(leftType, op, rightType, errorNode, BothAreBigIntLike);
                    resultType = ErrorType;
                }
                if (leftOk && rightOk)
                {
                    CheckAssignmentOperator(left, op, right, leftType, resultType);
                    if (op is Kind.LessThanLessThanToken or Kind.LessThanLessThanEqualsToken or
                        Kind.GreaterThanGreaterThanToken or Kind.GreaterThanGreaterThanEqualsToken or
                        Kind.GreaterThanGreaterThanGreaterThanToken or Kind.GreaterThanGreaterThanGreaterThanEqualsToken)
                    {
                        if (Evaluate(right, right).Value is double count && Math.Abs(count) >= 32)
                        {
                            // Only a shift directly initializing an enum member is an error.
                            var inEnum = Utilities.WalkUpParenthesizedExpressions(right.Parent?.Parent)?.Kind == Kind.EnumMember;
                            ErrorOrSuggestion(inEnum, errorNode, Diagnostic.This_operation_can_be_simplified_This_shift_is_identical_to_0_1_2,
                                GetTextOfNode(left), TokenToString(op), JsNumber.ToString(JsNumber.Remainder(count, 32)));
                        }
                    }
                }
                return resultType;
            }
            case Kind.PlusToken or Kind.PlusEqualsToken:
            {
                if (leftType == silentNeverType || rightType == silentNeverType)
                    return silentNeverType;
                if (!IsTypeAssignableToKind(leftType, TypeFlags.StringLike) && !IsTypeAssignableToKind(rightType, TypeFlags.StringLike))
                {
                    leftType = CheckNonNullType(leftType, left);
                    rightType = CheckNonNullType(rightType, right);
                }
                Type? resultType = null;
                if (IsTypeAssignableToKindEx(leftType, TypeFlags.NumberLike, true) && IsTypeAssignableToKindEx(rightType, TypeFlags.NumberLike, true))
                {
                    // Operands of an enum type are treated as having the primitive type Number.
                    // If both operands are of the Number primitive type, the result is of the Number primitive type.
                    resultType = NumberType;
                }
                else if (IsTypeAssignableToKindEx(leftType, TypeFlags.BigIntLike, true) && IsTypeAssignableToKindEx(rightType, TypeFlags.BigIntLike, true))
                {
                    // If both operands are of the BigInt primitive type, the result is of the BigInt primitive type.
                    resultType = BigintType;
                }
                else if (IsTypeAssignableToKindEx(leftType, TypeFlags.StringLike, true) || IsTypeAssignableToKindEx(rightType, TypeFlags.StringLike, true))
                {
                    // If one or both operands are of the String primitive type, the result is of the String primitive type.
                    resultType = StringType;
                }
                else if (IsTypeAny(leftType) || IsTypeAny(rightType))
                {
                    // Otherwise, the result is of type Any.
                    // NOTE: unknown type here denotes error type. Old compiler treated this case as any type so do we.
                    resultType = IsErrorType(leftType) || IsErrorType(rightType) ? ErrorType : AnyType;
                }
                // Symbols are not allowed at all in arithmetic expressions
                if (resultType is not null && !CheckForDisallowedESSymbolOperand(left, right, leftType, rightType, op))
                    return resultType;
                if (resultType is null)
                {
                    // Types that have a reasonably good chance of being a valid operand type.
                    // If both types have an awaited type of one of these, we'll assume the user
                    // might be missing an await without doing an exhaustive check that inserting
                    // await(s) will actually be a completely valid binary expression.
                    const TypeFlags closeEnoughKind = TypeFlags.NumberLike | TypeFlags.BigIntLike | TypeFlags.StringLike | TypeFlags.AnyOrUnknown;
                    ReportOperatorError(leftType, op, rightType, errorNode, (l, r) => IsTypeAssignableToKind(l, closeEnoughKind) && IsTypeAssignableToKind(r, closeEnoughKind));
                    return AnyType;
                }
                if (op == Kind.PlusEqualsToken)
                    CheckAssignmentOperator(left, op, right, leftType, resultType);
                return resultType;
            }
            case Kind.LessThanToken or Kind.GreaterThanToken or Kind.LessThanEqualsToken or Kind.GreaterThanEqualsToken:
                if (CheckForDisallowedESSymbolOperand(left, right, leftType, rightType, op))
                {
                    leftType = GetBaseTypeOfLiteralTypeForComparison(CheckNonNullType(leftType, left));
                    rightType = GetBaseTypeOfLiteralTypeForComparison(CheckNonNullType(rightType, right));
                    ReportOperatorErrorUnless(leftType, op, rightType, errorNode, (l, r) =>
                    {
                        if (IsTypeAny(l) || IsTypeAny(r))
                            return true;
                        var leftAssignableToNumber = IsTypeAssignableTo(l, numberOrBigIntType);
                        var rightAssignableToNumber = IsTypeAssignableTo(r, numberOrBigIntType);
                        return leftAssignableToNumber && rightAssignableToNumber ||
                            !leftAssignableToNumber && !rightAssignableToNumber && AreTypesComparable(l, r);
                    });
                }
                return BooleanType;
            case Kind.EqualsEqualsToken or Kind.ExclamationEqualsToken or Kind.EqualsEqualsEqualsToken or Kind.ExclamationEqualsEqualsToken:
                // We suppress errors in CheckMode.TypeOnly (meaning the invocation came from getTypeOfExpression). During
                // control flow analysis it is possible for operands to temporarily have narrower types, and those narrower
                // types may cause the operands to not be comparable. We don't want such errors reported (see #46475).
                if ((checkMode & CheckMode.TypeOnly) == 0)
                {
                    if (IsLiteralExpressionOfObject(left) || IsLiteralExpressionOfObject(right))
                    {
                        var eqType = op is Kind.EqualsEqualsToken or Kind.EqualsEqualsEqualsToken;
                        Error(errorNode, Diagnostic.This_condition_will_always_return_0_since_JavaScript_compares_objects_by_reference_not_value, eqType ? "false" : "true");
                    }
                    CheckNaNEquality(errorNode, op, left, right);
                    ReportOperatorErrorUnless(leftType, op, rightType, errorNode, (l, r) => IsTypeEqualityComparableTo(l, r) || IsTypeEqualityComparableTo(r, l));
                }
                return BooleanType;
            case Kind.InstanceOfKeyword:
                return CheckInstanceOfExpression(left, right, leftType, rightType, checkMode);
            case Kind.InKeyword:
                return CheckInExpression(left, right, leftType, rightType);
            case Kind.AmpersandAmpersandToken or Kind.AmpersandAmpersandEqualsToken:
            {
                var resultType = leftType;
                NeedNulls(leftType);
                if (HasTypeFacts(leftType, TypeFacts.Truthy))
                {
                    var t = strictNullChecks ? leftType : GetBaseTypeOfLiteralType(rightType);
                    resultType = GetUnionType([ExtractDefinitelyFalsyTypes(t), rightType]);
                }
                if (op == Kind.AmpersandAmpersandEqualsToken)
                    CheckAssignmentOperator(left, op, right, leftType, rightType);
                return resultType;
            }
            case Kind.BarBarToken or Kind.BarBarEqualsToken:
            {
                var resultType = leftType;
                if (HasTypeFacts(leftType, TypeFacts.Falsy) || TakesPartialDefault(left.Parent!, leftType, right))
                {
                    var present = GetNonNullableType(RemoveDefinitelyFalsyTypes(leftType));
                    resultType = LosesReadonlyChild(present, rightType) || LosesReadonlyChild(rightType, present)
                        ? GetUnionType([present, rightType])
                        : GetUnionTypeEx([present, rightType], UnionReduction.Subtype, null, null);
                }
                if (op == Kind.BarBarEqualsToken)
                    CheckAssignmentOperator(left, op, right, leftType, rightType);
                return resultType;
            }
            case Kind.QuestionQuestionToken or Kind.QuestionQuestionEqualsToken:
            {
                if (op == Kind.QuestionQuestionToken)
                    CheckNullishCoalesceOperands(left, right);
                var resultType = leftType;
                if (HasTypeFacts(leftType, TypeFacts.EQUndefinedOrNull) || TakesPartialDefault(left.Parent!, leftType, right))
                    resultType = op == Kind.QuestionQuestionToken ? JoinType(GetNonNullableType(leftType), rightType)   // Profile/Checker.JoinViews.cs
                        : GetUnionTypeEx([GetNonNullableType(leftType), rightType], UnionReduction.Subtype, null, null);
                if (op == Kind.QuestionQuestionEqualsToken)
                    CheckAssignmentOperator(left, op, right, leftType, rightType);
                return resultType;
            }
            case Kind.EqualsToken:
                CheckAssignmentOperator(left, op, right, leftType, rightType);
                return leftType == autoType && SkipParentheses(left) is { Kind: Kind.Identifier } name && AssignedExpression(name) == right
                    ? StoredInEvolving(name, rightType) : rightType;   // Profile/Checker.EvolvingLets.cs
            case Kind.CommaToken:
                if (compilerOptions.AllowUnreachableCode != true && IsSideEffectFree(left) && !IsIndirectCall(left.Parent!))
                    Error(left, Diagnostic.Left_side_of_comma_operator_is_unused_and_has_no_side_effects);
                return rightType;
        }
        throw new InvalidOperationException("Unhandled case in checkBinaryLikeExpression");
    }

    // isLiteralExpressionOfObject
    private static bool IsLiteralExpressionOfObject(Node node) =>
        node.Kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression or Kind.RegularExpressionLiteral or Kind.FunctionExpression or
            Kind.ClassExpression;

    // ---- destructuring --------------------------------------------------------------------------

    private Type CheckDestructuringAssignment(Node node, Type sourceType, CheckMode checkMode, bool rightIsThis)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Node target;
        if (node.Kind == Kind.ShorthandPropertyAssignment)
        {
            var initializer = node.ObjectAssignmentInitializerSlot;
            if (initializer is not null)
            {
                // In strict null checking mode, if a default value of a non-undefined type is specified, remove
                // undefined from the final type.
                if (strictNullChecks && !HasTypeFacts(CheckExpression(initializer), TypeFacts.IsUndefined))
                    sourceType = GetTypeWithFacts(sourceType, TypeFacts.NEUndefined);
                var equalsToken = new Node(Kind.EqualsToken, initializer.Pos, initializer.Pos) { Parent = node };
                CheckBinaryLikeExpression(node.Name()!, equalsToken, initializer, checkMode, null);
            }
            target = node.Name()!;
        }
        else
        {
            target = node;
        }
        if (IsBinaryExpression(target) && target.OperatorTokenSlot!.Kind == Kind.EqualsToken)
        {
            CheckBinaryExpression(target, checkMode);
            target = target.LeftSlot!;
            // A default value is specified, so remove undefined from the final type.
            if (strictNullChecks)
                sourceType = GetTypeWithFacts(sourceType, TypeFacts.NEUndefined);
        }
        if (target.Kind == Kind.ObjectLiteralExpression)
            return CheckObjectLiteralAssignment(target, sourceType, rightIsThis);
        if (target.Kind == Kind.ArrayLiteralExpression)
            return CheckArrayLiteralAssignment(target, sourceType, checkMode);
        return CheckReferenceAssignment(target, sourceType, checkMode);
    }

    private Type CheckObjectLiteralAssignment(Node node, Type sourceType, bool rightIsThis)
    {
        var properties = node.PropertiesList ?? [];
        if (strictNullChecks && properties.Count == 0)
            return CheckNonNullType(sourceType, node);
        for (var i = 0; i < properties.Count; i++)
            CheckObjectLiteralDestructuringPropertyAssignment(node, sourceType, i, properties, rightIsThis);
        return sourceType;
    }

    // Note: If property cannot be a SpreadAssignment, then allProperties does not need to be provided
    private Type? CheckObjectLiteralDestructuringPropertyAssignment(Node node, Type objectLiteralType, int propertyIndex, IReadOnlyList<Node>? allProperties, bool rightIsThis)
    {
        var properties = node.PropertiesList ?? [];
        var property = properties[propertyIndex];
        if (property.Kind is Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment)
        {
            var name = property.Name()!;
            if (IsPrivateIdentifier(name))
                GrammarErrorOnNode(name, Diagnostic.Private_identifiers_cannot_be_used_in_destructuring_patterns);
            var exprType = GetLiteralTypeFromPropertyName(name);
            if (IsTypeUsableAsPropertyName(exprType))
            {
                var text = GetPropertyNameFromType(exprType);
                var prop = GetPropertyOfType(objectLiteralType, text);
                if (prop is not null)
                {
                    MarkPropertyAsReferenced(prop, property, rightIsThis);
                    CheckPropertyAccessibility(property, false, true, objectLiteralType, prop);
                }
            }
            var elementType = GetIndexedAccessTypeEx(objectLiteralType, exprType, AccessFlags.ExpressionPosition | (HasDefaultValue(property) ? AccessFlags.AllowMissing : 0), name, null);
            var t = GetFlowTypeOfDestructuring(property, elementType);
            var expr = property.Kind == Kind.PropertyAssignment ? property.Initializer()! : property;
            return CheckDestructuringAssignment(expr, t, CheckMode.Normal, false);
        }
        if (property.Kind == Kind.SpreadAssignment)
        {
            if (propertyIndex < properties.Count - 1)
            {
                Error(property, Diagnostic.A_rest_element_must_be_last_in_a_destructuring_pattern);
                return null;
            }
            CheckTrailingComma(property, '}', Diagnostic.RestTrailingComma);
            var nonRestNames = new List<Node>();
            foreach (var otherProperty in allProperties ?? [])
            {
                if (otherProperty.Kind != Kind.SpreadAssignment)
                    nonRestNames.Add(otherProperty.Name()!);
            }
            var t = GetRestType(objectLiteralType, nonRestNames, objectLiteralType.Symbol);
            return CheckDestructuringAssignment(property.Expression()!, t, CheckMode.Normal, false);
        }
        Error(property, Diagnostic.Property_assignment_expected);
        return null;
    }

    private Type CheckArrayLiteralAssignment(Node node, Type sourceType, CheckMode checkMode)
    {
        var elements = node.ElementsList ?? [];
        // This elementType will be used if the specific property corresponding to this index is not
        // present (aka the tuple element property). This call also checks that the parentType is in
        // fact an iterable or array (depending on target language).
        var possiblyOutOfBoundsType = CheckIteratedTypeOrElementType(IterationUse.Destructuring | IterationUse.PossiblyOutOfBounds, sourceType, UndefinedType, node);
        var inBoundsType = compilerOptions.NoUncheckedIndexedAccess ? null : possiblyOutOfBoundsType;
        for (var i = 0; i < elements.Count; i++)
        {
            var t = possiblyOutOfBoundsType;
            if (elements[i].Kind == Kind.SpreadElement)
            {
                inBoundsType ??= CheckIteratedTypeOrElementType(IterationUse.Destructuring, sourceType, UndefinedType, node);
                t = inBoundsType;
            }
            CheckArrayLiteralDestructuringElementAssignment(node, sourceType, i, t, checkMode);
        }
        return sourceType;
    }

    private Type? CheckArrayLiteralDestructuringElementAssignment(Node node, Type sourceType, int elementIndex, Type elementType, CheckMode checkMode)
    {
        var elements = node.ElementsList ?? [];
        var element = elements[elementIndex];
        if (element.Kind != Kind.OmittedExpression)
        {
            if (element.Kind != Kind.SpreadElement)
            {
                var indexType = GetNumberLiteralType(elementIndex);
                if (IsArrayLikeType(sourceType))
                {
                    // We create a synthetic expression so that getIndexedAccessType doesn't get confused
                    // when the element is a SyntaxKind.ElementAccessExpression.
                    var accessFlags = AccessFlags.ExpressionPosition | (HasDefaultValue(element) ? AccessFlags.AllowMissing : 0);
                    var elementTypeAtIndex = GetIndexedAccessTypeOrUndefined(sourceType, indexType, accessFlags, CreateSyntheticExpression(element, indexType, false, null), null) ?? ErrorType;
                    var assignedType = HasDefaultValue(element) ? GetTypeWithFacts(elementTypeAtIndex, TypeFacts.NEUndefined) : elementTypeAtIndex;
                    var t = GetFlowTypeOfDestructuring(element, assignedType);
                    return CheckDestructuringAssignment(element, t, checkMode, false);
                }
                return CheckDestructuringAssignment(element, elementType, checkMode, false);
            }
            if (elementIndex < elements.Count - 1)
            {
                Error(element, Diagnostic.A_rest_element_must_be_last_in_a_destructuring_pattern);
            }
            else
            {
                var restExpression = element.Expression()!;
                if (IsBinaryExpression(restExpression) && restExpression.OperatorTokenSlot!.Kind == Kind.EqualsToken)
                {
                    Error(restExpression.OperatorTokenSlot, Diagnostic.A_rest_element_cannot_have_an_initializer);
                }
                else
                {
                    CheckTrailingComma(element, ']', Diagnostic.RestTrailingComma);
                    var t = EveryType(sourceType, IsTupleType)
                        ? MapType(sourceType, u => SliceTupleType(u, elementIndex, 0))!
                        : CreateArrayType(elementType);
                    return CheckDestructuringAssignment(restExpression, t, checkMode, false);
                }
            }
        }
        return null;
    }

    private Type CheckReferenceAssignment(Node target, Type sourceType, CheckMode checkMode)
    {
        var targetType = CheckExpressionEx(target, checkMode);
        var isRest = target.Parent?.Kind == Kind.SpreadAssignment;
        var message = isRest
            ? Diagnostic.The_target_of_an_object_rest_assignment_must_be_a_variable_or_a_property_access
            : Diagnostic.The_left_hand_side_of_an_assignment_expression_must_be_a_variable_or_a_property_access;
        var optionalMessage = isRest
            ? Diagnostic.The_target_of_an_object_rest_assignment_may_not_be_an_optional_property_access
            : Diagnostic.The_left_hand_side_of_an_assignment_expression_may_not_be_an_optional_property_access;
        if (CheckReferenceExpression(target, message, optionalMessage))
        {
            if (target.Kind is Kind.ElementAccessExpression or Kind.PropertyAccessExpression)
                DestructuredElementWrites[target] = sourceType;
            CheckTypeAssignableToAndOptionallyElaborate(sourceType, targetType, target, target, null, null);
        }
        return sourceType;
    }

    internal Dictionary<Node, Type> DestructuredElementWrites { get; } = [];

    // ---- operator errors ------------------------------------------------------------------------

    private void ReportOperatorError(Type leftType, Kind op, Type rightType, Node errorNode, Func<Type, Type, bool>? isRelated)
    {
        var wouldWorkWithAwait = false;
        if (isRelated is not null)
        {
            var awaitedLeftType = GetAwaitedTypeNoAlias(leftType);
            var awaitedRightType = GetAwaitedTypeNoAlias(rightType);
            wouldWorkWithAwait = !(awaitedLeftType == leftType && awaitedRightType == rightType) && awaitedLeftType is not null && awaitedRightType is not null &&
                isRelated(awaitedLeftType, awaitedRightType);
        }
        var effectiveLeft = leftType;
        var effectiveRight = rightType;
        if (!wouldWorkWithAwait && isRelated is not null)
            (effectiveLeft, effectiveRight) = GetBaseTypesIfUnrelated(leftType, rightType, isRelated);
        var (leftStr, rightStr) = GetTypeNamesForErrorDisplay(effectiveLeft, effectiveRight);
        switch (op)
        {
            case Kind.EqualsEqualsEqualsToken or Kind.EqualsEqualsToken or Kind.ExclamationEqualsEqualsToken or Kind.ExclamationEqualsToken:
                ErrorAndMaybeSuggestAwait(errorNode, wouldWorkWithAwait, Diagnostic.This_comparison_appears_to_be_unintentional_because_the_types_0_and_1_have_no_overlap, leftStr, rightStr);
                break;
            default:
                ErrorAndMaybeSuggestAwait(errorNode, wouldWorkWithAwait, Diagnostic.Operator_0_cannot_be_applied_to_types_1_and_2, TokenToString(op), leftStr, rightStr);
                break;
        }
    }

    private void ReportOperatorErrorUnless(Type leftType, Kind op, Type rightType, Node errorNode, Func<Type, Type, bool> typesAreCompatible)
    {
        if (!typesAreCompatible(leftType, rightType))
            ReportOperatorError(leftType, op, rightType, errorNode, typesAreCompatible);
    }

    private (Type, Type) GetBaseTypesIfUnrelated(Type leftType, Type rightType, Func<Type, Type, bool> isRelated)
    {
        var effectiveLeft = leftType;
        var effectiveRight = rightType;
        var leftBase = GetBaseTypeOfLiteralType(leftType);
        var rightBase = GetBaseTypeOfLiteralType(rightType);
        if (!isRelated(leftBase, rightBase))
        {
            effectiveLeft = leftBase;
            effectiveRight = rightBase;
        }
        return (effectiveLeft, effectiveRight);
    }

    private void CheckAssignmentOperator(Node left, Kind op, Node right, Type leftType, Type rightType)
    {
        if (IsAssignmentOperator(op))
        {
            // getters can be a subtype of setters, so to check for assignability we use the setter's type instead
            if (IsCompoundAssignmentOperator(op) && IsPropertyAccessExpression(left))
                leftType = CheckPropertyAccessExpression(left, CheckMode.Normal, true);
            if (CheckReferenceExpression(left, Diagnostic.The_left_hand_side_of_an_assignment_expression_must_be_a_variable_or_a_property_access,
                Diagnostic.The_left_hand_side_of_an_assignment_expression_may_not_be_an_optional_property_access))
            {
                Diagnostic? headMessage = null;
                if (exactOptionalPropertyTypes && IsPropertyAccessExpression(left) && MaybeTypeOfKind(rightType, TypeFlags.Undefined))
                {
                    var target = GetTypeOfPropertyOfType(GetTypeOfExpression(left.Expression()!), left.Name()!.Text);
                    if (IsExactOptionalPropertyMismatch(rightType, target))
                        headMessage = Diagnostic.Type_0_is_not_assignable_to_type_1_with_exactOptionalPropertyTypes_Colon_true_Consider_adding_undefined_to_the_type_of_the_target;
                }
                // to avoid cascading errors check assignability only if 'isReference' check succeeded and no errors were reported
                CheckTypeAssignableToAndOptionallyElaborate(rightType, leftType, left, right, headMessage, null);
            }
        }
    }

    // ast.IsCompoundAssignment
    private static bool IsCompoundAssignmentOperator(Kind token) => token >= Kind.FirstCompoundAssignment && token <= Kind.LastCompoundAssignment;

    private static Kind GetSuggestedBooleanOperator(Kind op) => op switch
    {
        Kind.BarToken or Kind.BarEqualsToken => Kind.BarBarToken,
        Kind.CaretToken or Kind.CaretEqualsToken => Kind.ExclamationEqualsEqualsToken,
        Kind.AmpersandToken or Kind.AmpersandEqualsToken => Kind.AmpersandAmpersandToken,
        _ => Kind.Unknown,
    };

    internal bool CheckArithmeticOperandType(Node operand, Type t, Diagnostic diagnostic, bool isAwaitValid)
    {
        if (!IsTypeAssignableTo(t, numberOrBigIntType))
        {
            var awaitedType = isAwaitValid ? GetAwaitedTypeOfPromise(t) : null;
            ErrorAndMaybeSuggestAwait(operand, awaitedType is not null && IsTypeAssignableTo(awaitedType, numberOrBigIntType), diagnostic);
            return false;
        }
        return true;
    }

    // Return true if there was no error, false if there was an error.
    private bool CheckForDisallowedESSymbolOperand(Node left, Node right, Type leftType, Type rightType, Kind op)
    {
        Node? offendingSymbolOperand = null;
        if (MaybeTypeOfKindConsideringBaseConstraint(leftType, TypeFlags.ESSymbolLike))
            offendingSymbolOperand = left;
        else if (MaybeTypeOfKindConsideringBaseConstraint(rightType, TypeFlags.ESSymbolLike))
            offendingSymbolOperand = right;
        if (offendingSymbolOperand is not null)
        {
            Error(offendingSymbolOperand, Diagnostic.The_0_operator_cannot_be_applied_to_type_symbol, TokenToString(op));
            return false;
        }
        return true;
    }

    private void CheckNaNEquality(Node errorNode, Kind op, Node left, Node right)
    {
        var isLeftNaN = IsGlobalNaN(SkipParentheses(left));
        var isRightNaN = IsGlobalNaN(SkipParentheses(right));
        if (isLeftNaN || isRightNaN)
        {
            var err = Error(errorNode, Diagnostic.This_condition_will_always_return_0, TokenToString(op is Kind.EqualsEqualsEqualsToken or Kind.EqualsEqualsToken ? Kind.FalseKeyword : Kind.TrueKeyword));
            if (isLeftNaN && isRightNaN)
                return;
            var operatorString = op is Kind.ExclamationEqualsEqualsToken or Kind.ExclamationEqualsToken ? TokenToString(Kind.ExclamationToken) : "";
            var location = isLeftNaN ? right : left;
            var expression = SkipParentheses(location);
            var entityName = IsEntityNameExpression(expression) ? EntityNameToString(expression) : "...";
            var suggestion = operatorString + "Number.isNaN(" + entityName + ")";
            err.AddRelatedInfo(CreateDiagnosticForNode(location, Diagnostic.Did_you_mean_0, suggestion));
        }
    }

    private bool IsGlobalNaN(Node expr)
    {
        if (IsIdentifier(expr) && expr.Text == "NaN")
        {
            var globalNaNSymbol = GetGlobalSymbol("NaN", SymbolFlags.Value);
            return globalNaNSymbol is not null && globalNaNSymbol == GetResolvedSymbol(expr);
        }
        return false;
    }

    private static bool IsSideEffectFree(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        node = SkipParentheses(node);
        switch (node.Kind)
        {
            case Kind.Identifier or Kind.StringLiteral or Kind.RegularExpressionLiteral or Kind.TaggedTemplateExpression or Kind.TemplateExpression or
                Kind.NoSubstitutionTemplateLiteral or Kind.NumericLiteral or Kind.BigIntLiteral or Kind.TrueKeyword or Kind.FalseKeyword or
                Kind.NullKeyword or Kind.UndefinedKeyword or Kind.FunctionExpression or Kind.ClassExpression or Kind.ArrowFunction or
                Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression or Kind.TypeOfExpression or Kind.NonNullExpression or
                Kind.JsxSelfClosingElement or Kind.JsxElement:
                return true;
            case Kind.ConditionalExpression:
                return IsSideEffectFree(node.WhenTrueSlot!) && IsSideEffectFree(node.WhenFalseSlot!);
            case Kind.BinaryExpression:
                if (IsAssignmentOperator(node.OperatorTokenSlot!.Kind))
                    return false;
                return IsSideEffectFree(node.LeftSlot!) && IsSideEffectFree(node.RightSlot!);
            case Kind.PrefixUnaryExpression:
                // Unary operators ~, !, +, and - have no side effects.
                // The rest do.
                return node.OperatorKind is Kind.ExclamationToken or Kind.PlusToken or Kind.MinusToken or Kind.TildeToken;
        }
        return false;
    }

    // Return true for "indirect calls", (i.e. `(0, x.f)(...)` or `(0, eval)(...)`), which prevents passing `this`.
    private static bool IsIndirectCall(Node node)
    {
        if (node.Kind != Kind.BinaryExpression)
            return false;
        var left = node.LeftSlot!;
        var right = node.RightSlot!;
        return node.Parent is { Kind: Kind.ParenthesizedExpression } parent && left.Kind == Kind.NumericLiteral && left.Text == "0" &&
            (parent.Parent is { Kind: Kind.CallExpression } call && call.Expression() == parent || parent.Parent is { Kind: Kind.TaggedTemplateExpression }) &&
            (IsAccessExpression(right) || IsIdentifier(right) && right.Text == "eval");
    }

    private Type CheckInstanceOfExpression(Node left, Node right, Type leftType, Type rightType, CheckMode checkMode)
    {
        if (leftType == silentNeverType || rightType == silentNeverType)
            return silentNeverType;
        // TypeScript 1.0 spec (April 2014): 4.15.4
        // The instanceof operator requires the left operand to be of type Any, an object type, or a type parameter type,
        // and the right operand to be of type Any, a subtype of the 'Function' interface type, or have a call or construct signature.
        // The result is always of the Boolean primitive type.
        // NOTE: do not raise error if leftType is unknown as related error was already reported
        if (!IsTypeAny(leftType) && AllTypesAssignableToKind(leftType, TypeFlags.Primitive))
            Error(left, Diagnostic.The_left_hand_side_of_an_instanceof_expression_must_be_of_type_any_an_object_type_or_a_type_parameter);
        // Flow narrowing must see the same overload as the operand check.
        var signature = GetResolvedSignature(left.Parent!, checkMode);
        if (signature == resolvingSignature)
            return silentNeverType;
        CheckTypeAssignableTo(GetReturnTypeOfSignature(signature), BooleanType, right,
            Diagnostic.An_object_s_Symbol_hasInstance_method_must_return_a_boolean_value_for_it_to_be_used_on_the_right_hand_side_of_an_instanceof_expression);
        return BooleanType;
    }

    private Signature ResolveInstanceOfExpression(Node node, CheckMode checkMode)
    {
        var right = node.RightSlot!;
        var rightType = CheckExpression(right);
        if (IsTypeAny(rightType))
            return anySignature;
        // Resolve right[Symbol.hasInstance](left) using the actual well-known
        // symbol in the supplied declarations, including its receiver type.
        if (GetSymbolHasInstanceMethodOfObjectType(rightType) is { } method)
        {
            if (ResolveCallTarget(node, method, out _, out var calls, out _) is { } fallback)
                return fallback;
            if (calls.Count != 0)
                return ResolveCall(node, calls, checkMode, SignatureFlags.None,
                    Diagnostic.The_left_hand_side_of_an_instanceof_expression_must_be_assignable_to_the_first_argument_of_the_right_hand_side_s_Symbol_hasInstance_method);
        }
        else if (!(TypeHasCallOrConstructSignatures(rightType) || IsTypeSubtypeOf(rightType, globalFunctionType)))
        {
            Error(right, Diagnostic.The_right_hand_side_of_an_instanceof_expression_must_be_either_of_type_any_a_class_function_or_other_type_assignable_to_the_Function_interface_type_or_an_object_type_with_a_Symbol_hasInstance_method);
            return ResolveErrorCall(node);
        }
        return anySignature;
    }

    private Type CheckInExpression(Node left, Node right, Type leftType, Type rightType)
    {
        if (leftType == silentNeverType || rightType == silentNeverType)
            return silentNeverType;
        if (IsPrivateIdentifier(left))
        {
            // Unlike in 'checkPrivateIdentifierExpression' we now have access to the RHS type
            // which provides us with the opportunity to emit more detailed errors
            if (SymbolNodeLinksOf(left).ResolvedSymbol is null && GetContainingClass(left) is not null)
                ReportNonexistentProperty(left, rightType);
        }
        else
        {
            // The type of the left operand must be assignable to string, number, or symbol.
            CheckTypeAssignableTo(CheckNonNullType(leftType, left), stringNumberSymbolType, left, null);
        }
        // The type of the right operand must be assignable to 'object'.
        if (CheckTypeAssignableTo(CheckNonNullType(rightType, right), nonPrimitiveType, right, null))
        {
            // The {} type is assignable to the object type, yet {} might represent a primitive type. Here we
            // detect and error on {} that results from narrowing the unknown type, as well as intersections
            // that include {} (we know that the other types in such intersections are assignable to object
            // since we already checked for that).
            if (HasEmptyObjectIntersection(rightType))
                Error(right, Diagnostic.Type_0_may_represent_a_primitive_value_which_is_not_permitted_as_the_right_operand_of_the_in_operator, TypeToString(rightType));
        }
        // The result is always of the Boolean primitive type.
        return BooleanType;
    }

    private bool HasEmptyObjectIntersection(Type t) =>
        SomeType(t, u => u == unknownEmptyObjectType || (u.Flags & TypeFlags.Intersection) != 0 && IsEmptyAnonymousObjectType(GetBaseConstraintOrType(u)));

}
