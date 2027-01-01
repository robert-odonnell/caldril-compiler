// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkBlock, checkIfStatement, checkTestingKnownTruthyCallableOrAwaitableOrEnumMemberType,
// checkTestingKnownTruthyTypes, checkTestingKnownTruthyType, isSymbolUsedInBinaryExpressionChain,
// isSymbolUsedInConditionBody, checkDoStatement, checkWhileStatement, checkForStatement,
// checkForInStatement, getIndexTypeOrString, checkForOfStatement, checkBreakOrContinueStatement,
// checkReturnStatement, checkReturnExpression, checkWithStatement, checkSwitchStatement,
// checkLabeledStatement, checkThrowStatement, checkTryStatement, checkCatchClause,
// checkExpressionStatement, checkTruthinessExpression, checkTruthinessOfType,
// PredicateSemantics, getSyntacticTruthySemantics, checkNullishCoalesceOperands,
// checkNullishCoalesceOperandLeft, getSyntacticNullishnessSemantics, isTypeEqualityComparableTo,
// getEffectiveCheckNode, isUnwrappedReturnTypeUndefinedVoidOrAny,
// hasParseDiagnostics; utilities.go: getContainingFunctionOrClassStaticBlock.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The emit-helper checks (checkExternalEmitHelpers) are not
// translated: they report only under importHelpers. The
// fallthrough check reads isReachableFlowNode through the flow seam of Checker.SourceFile.cs.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum PredicateSemantics : uint
{
    None = 0,
    Always = 1 << 0,
    Never = 1 << 1,
    Sometimes = Always | Never,
}

internal sealed partial class Checker
{
    private void CheckBlock(Node node)
    {
        // Grammar checking for SyntaxKind.Block
        if (node.Kind == Kind.Block)
            CheckGrammarStatementInAmbientContext(node);
        if (IsFunctionOrModuleBlock(node))
        {
            var saveFlowAnalysisDisabled = flowAnalysisDisabled;
            CheckSourceElements(node.Statements());
            flowAnalysisDisabled = saveFlowAnalysisDisabled;
        }
        else
            CheckSourceElements(node.Statements());
        if (node.Locals() is { Count: > 0 })
            RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckIfStatement(Node node)
    {
        CheckGrammarStatementInAmbientContext(node);
        var t = CheckTruthinessExpression(node.Expression()!, CheckMode.Normal);
        var thenStatement = node.StatementSlot!;
        CheckTestingKnownTruthyCallableOrAwaitableOrEnumMemberType(node.Expression()!, t, thenStatement);
        CheckSourceElement(thenStatement);
        if (thenStatement.Kind == Kind.EmptyStatement)
            Error(thenStatement, Diagnostic.The_body_of_an_if_statement_cannot_be_the_empty_statement);
        CheckSourceElement(node.ElseStatementSlot);
    }

    private void CheckTestingKnownTruthyCallableOrAwaitableOrEnumMemberType(Node condExpr, Type condType, Node? body)
    {
        if (!strictNullChecks)
            return;
        CheckTestingKnownTruthyTypes(condExpr, condType, body);
    }

    private void CheckTestingKnownTruthyTypes(Node condExpr, Type condType, Node? body)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        condExpr = SkipParentheses(condExpr);
        CheckTestingKnownTruthyType(condExpr, condType, body);
        while (IsBinaryExpression(condExpr) && condExpr.OperatorTokenSlot!.Kind is Kind.BarBarToken or Kind.QuestionQuestionToken)
        {
            condExpr = SkipParentheses(condExpr.LeftSlot!);
            CheckTestingKnownTruthyType(condExpr, condType, body);
        }
    }

    private void CheckTestingKnownTruthyType(Node condExpr, Type condType, Node? body)
    {
        var location = condExpr;
        if (IsLogicalOrCoalescingBinaryExpression(condExpr))
            location = SkipParentheses(condExpr.RightSlot!);
        if (IsLogicalOrCoalescingBinaryExpression(location))
        {
            CheckTestingKnownTruthyTypes(location, condType, body);
            return;
        }
        var t = condType;
        if (location != condExpr)
            t = CheckExpression(location);
        if ((t.Flags & TypeFlags.EnumLiteral) != 0 && IsPropertyAccessExpression(location) &&
            ((GetResolvedSymbolOrNil(location.Expression()!) ?? unknownSymbol).Flags & SymbolFlags.Enum) != 0)
        {
            // EnumLiteral type at condition with known value is always truthy or always falsy, likely an error
            Error(location, Diagnostic.This_condition_will_always_return_0, IsTruthyValue(t.AsLiteralType().Value) ? "true" : "false");
            return;
        }
        var isPropertyExpressionCast = IsPropertyAccessExpression(location) && IsTypeAssertion(location.Expression()!);
        if (!HasTypeFacts(t, TypeFacts.Truthy) || isPropertyExpressionCast)
            return;
        // While it technically should be invalid for any known-truthy value
        // to be tested, we de-scope to functions and Promises unreferenced in
        // the block as a heuristic to identify the most common bugs.
        var callSignatures = GetSignaturesOfType(t, SignatureKind.Call);
        var isPromise = GetAwaitedTypeOfPromise(t) is not null;
        if (callSignatures.Count == 0 && !isPromise)
            return;
        Node? testedNode = null;
        if (IsIdentifier(location))
            testedNode = location;
        else if (IsPropertyAccessExpression(location))
            testedNode = location.Name();
        Symbol? testedSymbol = null;
        if (testedNode is not null)
            testedSymbol = GetSymbolAtLocation(testedNode, false);
        if (testedSymbol is null && !isPromise)
            return;
        var isUsed = testedSymbol is not null && IsBinaryExpression(condExpr.Parent) && IsSymbolUsedInBinaryExpressionChain(condExpr.Parent!, testedSymbol) ||
            testedSymbol is not null && body is not null && IsSymbolUsedInConditionBody(condExpr, body, testedNode!, testedSymbol);
        if (!isUsed)
        {
            if (isPromise)
                ErrorAndMaybeSuggestAwait(location, true, Diagnostic.This_condition_will_always_return_true_since_this_0_is_always_defined, GetTypeNameForErrorDisplay(t));
            else
                Error(location, Diagnostic.This_condition_will_always_return_true_since_this_function_is_always_defined_Did_you_mean_to_call_it_instead);
        }
    }

    // evaluator.IsTruthy
    private static bool IsTruthyValue(object? value) => value switch
    {
        null => false,
        string text => text.Length != 0,
        double number => number != 0 && !double.IsNaN(number),
        bool flag => flag,
        _ => true,
    };

    private bool IsSymbolUsedInBinaryExpressionChain(Node node, Symbol testedSymbol)
    {
        bool Visit(Node child)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (IsIdentifier(child))
            {
                var symbol = GetSymbolAtLocation(child, false);
                if (symbol is not null && symbol == testedSymbol)
                    return true;
            }
            return ForEachChildAny(child, Visit);
        }
        while (IsBinaryExpression(node) && node.OperatorTokenSlot!.Kind == Kind.AmpersandAmpersandToken)
        {
            if (ForEachChildAny(node.RightSlot!, Visit))
                return true;
            node = node.Parent!;
        }
        return false;
    }

    private bool IsSymbolUsedInConditionBody(Node expr, Node body, Node testedNode, Symbol testedSymbol)
    {
        bool Visit(Node childNode)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (IsIdentifier(childNode))
            {
                var childSymbol = GetSymbolAtLocation(childNode, false);
                if (childSymbol is not null && childSymbol == testedSymbol)
                {
                    // If the test was a simple identifier, the above check is sufficient
                    if (IsIdentifier(expr) || IsIdentifier(testedNode) && IsBinaryExpression(testedNode.Parent))
                        return true;
                    // Otherwise we need to ensure the symbol is called on the same target
                    var testedExpression = testedNode.Parent;
                    var childExpression = childNode.Parent;
                    while (testedExpression is not null && childExpression is not null)
                    {
                        if (IsIdentifier(testedExpression) && IsIdentifier(childExpression) ||
                            testedExpression.Kind == Kind.ThisKeyword && childExpression.Kind == Kind.ThisKeyword)
                            return GetSymbolAtLocation(testedExpression, false) == GetSymbolAtLocation(childExpression, false);
                        if (IsPropertyAccessExpression(testedExpression) && IsPropertyAccessExpression(childExpression))
                        {
                            if (GetSymbolAtLocation(testedExpression.Name()!, false) != GetSymbolAtLocation(childExpression.Name()!, false))
                                return false;
                            childExpression = childExpression.Expression();
                            testedExpression = testedExpression.Expression();
                        }
                        else if (IsCallExpression(testedExpression) && IsCallExpression(childExpression))
                        {
                            childExpression = childExpression.Expression();
                            testedExpression = testedExpression.Expression();
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
            }
            return ForEachChildAny(childNode, Visit);
        }
        return ForEachChildAny(body, Visit);
    }

    // node.ForEachChild(visit) with a visitor that stops at the first true.
    internal static bool ForEachChildAny(Node node, Func<Node, bool> visit)
    {
        foreach (var child in node.Children)
        {
            if (visit(child))
                return true;
        }
        return false;
    }

    private void CheckDoStatement(Node node)
    {
        CheckGrammarStatementInAmbientContext(node);
        CheckSourceElement(node.StatementSlot);
        CheckTruthinessExpression(node.Expression()!, CheckMode.Normal);
    }

    private void CheckWhileStatement(Node node)
    {
        CheckGrammarStatementInAmbientContext(node);
        CheckTruthinessExpression(node.Expression()!, CheckMode.Normal);
        CheckSourceElement(node.StatementSlot);
    }

    private void CheckForStatement(Node node)
    {
        if (!CheckGrammarStatementInAmbientContext(node))
        {
            if (node.Initializer() is { Kind: Kind.VariableDeclarationList } init)
                CheckGrammarVariableDeclarationList(init);
        }
        if (node.Initializer() is { } initializer)
        {
            if (initializer.Kind == Kind.VariableDeclarationList)
                CheckVariableDeclarationList(initializer);
            else
                CheckExpression(initializer);
        }
        if (node.ConditionSlot is { } condition)
            CheckTruthinessExpression(condition, CheckMode.Normal);
        if (node.IncrementorSlot is { } incrementor)
            CheckExpression(incrementor);
        CheckSourceElement(node.StatementSlot);
        if (node.Locals() is not null)
            RegisterForUnusedIdentifiersCheck(node);
    }

    private void CheckForInStatement(Node node)
    {
        CheckGrammarForInOrForOfStatement(node);
        CheckForInHead(node);
        CheckSourceElement(node.StatementSlot);
        if (node.Locals() is not null)
            RegisterForUnusedIdentifiersCheck(node);
    }

    internal void CheckForInHead(Node node)
    {
        var rightType = GetNonNullableTypeIfNeeded(CheckExpression(node.Expression()!));
        // TypeScript 1.0 spec (April 2014): 5.4
        // In a 'for-in' statement of the form
        // for (let VarDecl in Expr) Statement
        //   VarDecl must be a variable declaration without a type annotation that declares a variable of type Any,
        //   and Expr must be an expression of type Any, an object type, or a type parameter type.
        var initializer = node.Initializer()!;
        if (initializer.Kind == Kind.VariableDeclarationList)
        {
            var declarations = initializer.DeclarationsList ?? [];
            if (declarations.Count != 0 && IsBindingPattern(declarations[0].Name()))
                Error(declarations[0].Name(), Diagnostic.The_left_hand_side_of_a_for_in_statement_cannot_be_a_destructuring_pattern);
            CheckVariableDeclarationList(initializer);
        }
        else
        {
            // In a 'for-in' statement of the form
            // for (Var in Expr) Statement
            //   Var must be an expression classified as a reference of type Any or the String primitive type,
            //   and Expr must be an expression of type Any, an object type, or a type parameter type.
            var varExpr = initializer;
            var leftType = CheckExpression(varExpr);
            if (varExpr.Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression)
                Error(varExpr, Diagnostic.The_left_hand_side_of_a_for_in_statement_cannot_be_a_destructuring_pattern);
            else if (!IsTypeAssignableTo(GetIndexTypeOrString(rightType), leftType))
                Error(varExpr, Diagnostic.The_left_hand_side_of_a_for_in_statement_must_be_of_type_string_or_any);
            else
                // run check only former check succeeded to avoid cascading errors
                CheckReferenceExpression(varExpr, Diagnostic.The_left_hand_side_of_a_for_in_statement_must_be_a_variable_or_a_property_access,
                    Diagnostic.The_left_hand_side_of_a_for_in_statement_may_not_be_an_optional_property_access);
        }
        // unknownType is returned i.e. if node.expression is identifier whose name cannot be resolved
        // in this case error about missing name is already reported - do not report extra one
        if (rightType == NeverType || !IsTypeAssignableToKind(rightType, TypeFlags.NonPrimitive | TypeFlags.InstantiableNonPrimitive))
            Error(node.Expression(), Diagnostic.The_right_hand_side_of_a_for_in_statement_must_be_of_type_any_an_object_type_or_a_type_parameter_but_here_has_type_0, TypeToString(rightType));
    }

    private Type GetIndexTypeOrString(Type t)
    {
        var indexType = GetExtractStringType(GetIndexType(t));
        return (indexType.Flags & TypeFlags.Never) != 0 ? StringType : indexType;
    }

    private void CheckForOfStatement(Node node)
    {
        CheckGrammarForInOrForOfStatement(node);
        // Check the LHS and RHS
        // If the LHS is a declaration, just check it as a variable declaration, which will in turn check the RHS
        // via checkRightHandSideOfForOf.
        // If the LHS is an expression, check the LHS, as a destructuring assignment or as a reference.
        // Then check that the RHS is assignable to it.
        var initializer = node.Initializer()!;
        if (initializer.Kind == Kind.VariableDeclarationList)
        {
            CheckVariableDeclarationList(initializer);
        }
        else
            CheckForOfAssignmentHead(node, initializer);
        CheckSourceElement(node.StatementSlot);
        if (node.Locals() is not null)
            RegisterForUnusedIdentifiersCheck(node);
    }

    internal void CheckForOfAssignmentHead(Node node, Node varExpr)
    {
        var iteratedType = CheckRightHandSideOfForOf(node);
        // There may be a destructuring assignment on the left side
        if (varExpr.Kind is Kind.ArrayLiteralExpression or Kind.ObjectLiteralExpression)
        {
            // iteratedType may be undefined. In this case, we still want to check the structure of
            // varExpr, in particular making sure it's a valid LeftHandSideExpression. But we'd like
            // to short circuit the type relation checking as much as possible, so we pass the unknownType.
            CheckDestructuringAssignment(varExpr, iteratedType ?? ErrorType, CheckMode.Normal, false);
        }
        else
        {
            var leftType = CheckExpression(varExpr);
            CheckReferenceExpression(varExpr, Diagnostic.The_left_hand_side_of_a_for_of_statement_must_be_a_variable_or_a_property_access,
                Diagnostic.The_left_hand_side_of_a_for_of_statement_may_not_be_an_optional_property_access);
            // iteratedType will be undefined if the rightType was missing properties/signatures
            // required to get its iteratedType (like [Symbol.iterator] or next).
            if (iteratedType is not null)
                CheckTypeAssignableToAndOptionallyElaborate(iteratedType, leftType, varExpr, node.Expression(), null, null);
        }
    }

    // ForInOrOfStatement.AwaitModifier: the adapter keeps the `await` keyword as a child.
    internal static Node? GetForOfAwaitModifier(Node node) =>
        node.Kind == Kind.ForOfStatement ? node.Children.FirstOrDefault(static child => child.Kind == Kind.AwaitKeyword) : null;

    private void CheckBreakOrContinueStatement(Node node)
    {
        if (!CheckGrammarStatementInAmbientContext(node))
            CheckGrammarBreakOrContinueStatement(node);
    }

    private void CheckReturnStatement(Node node)
    {
        // Always check the return expression so its identifiers are resolved even when the
        // return statement is misplaced (grammar error), keeping diagnostics stable
        // regardless of traversal order.
        var exprNode = node.Expression();
        var exprType = UndefinedType;
        if (exprNode is not null)
            exprType = CheckExpressionCached(exprNode);
        if (CheckGrammarStatementInAmbientContext(node))
            return;
        var container = GetContainingFunctionOrClassStaticBlock(node);
        if (container is not null && IsClassStaticBlockDeclaration(container))
        {
            GrammarErrorOnFirstToken(node, Diagnostic.A_return_statement_cannot_be_used_inside_a_class_static_block);
            return;
        }
        if (container is null)
        {
            GrammarErrorOnFirstToken(node, Diagnostic.A_return_statement_can_only_be_used_within_a_function_body);
            return;
        }
        var signature = GetSignatureFromDeclaration(container);
        var returnType = GetReturnTypeOfSignature(signature);
        var functionFlags = GetFunctionFlags(container);
        if (strictNullChecks || exprNode is not null || (returnType.Flags & TypeFlags.Never) != 0)
        {
            if (container.Kind == Kind.SetAccessor)
            {
                if (exprNode is not null)
                    Error(node, Diagnostic.Setters_cannot_return_a_value);
            }
            else if (container.Kind == Kind.Constructor)
            {
                if (exprNode is not null && !CheckTypeAssignableToAndOptionallyElaborate(exprType, returnType, node, exprNode, null, null))
                    Error(node, Diagnostic.Return_type_of_constructor_signature_must_be_assignable_to_the_instance_type_of_the_class);
            }
            else if (GetReturnTypeFromAnnotation(container) is not null)
            {
                var unwrappedReturnType = UnwrapReturnType(returnType, functionFlags) ?? returnType;
                CheckReturnExpression(container, unwrappedReturnType, node, node.Expression(), exprType, false);
            }
        }
        else if (container.Kind != Kind.Constructor && compilerOptions.NoImplicitReturns == true && !IsUnwrappedReturnTypeUndefinedVoidOrAny(container, returnType))
        {
            // The function has a return type, but the return statement doesn't have an expression.
            Error(node, Diagnostic.Not_all_code_paths_return_a_value);
        }
    }

    // When checking an arrow expression such as `(x) => exp`, then `node` is the expression `exp`.
    // Otherwise, `node` is a return statement.
    internal void CheckReturnExpression(Node container, Type unwrappedReturnType, Node node, Node? expr, Type exprType, bool inConditionalExpression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var unwrappedExprType = exprType;
        var functionFlags = GetFunctionFlags(container);
        if (expr is not null)
        {
            var unwrappedExpr = SkipParentheses(expr);
            if (unwrappedExpr.Kind == Kind.ConditionalExpression)
            {
                var whenTrue = unwrappedExpr.WhenTrueSlot!;
                var whenFalse = unwrappedExpr.WhenFalseSlot!;
                CheckReturnExpression(container, unwrappedReturnType, node, whenTrue, CheckExpression(whenTrue), true);
                CheckReturnExpression(container, unwrappedReturnType, node, whenFalse, CheckExpression(whenFalse), true);
                return;
            }
        }
        var inReturnStatement = node.Kind == Kind.ReturnStatement;
        if ((functionFlags & FunctionFlags.Async) != 0)
            unwrappedExprType = CheckAwaitedType(exprType, false, node);
        var effectiveExpr = expr; // The effective expression for diagnostics purposes.
        if (expr is not null)
            effectiveExpr = GetEffectiveCheckNode(expr);
        var errorNode = inReturnStatement && !inConditionalExpression ? node : effectiveExpr;
        CheckTypeAssignableToAndOptionallyElaborate(unwrappedExprType, unwrappedReturnType, errorNode, effectiveExpr, null, null);
    }

    private void CheckWithStatement(Node node)
    {
        if (!CheckGrammarStatementInAmbientContext(node))
        {
            if (IsInAwaitContext(node))
                GrammarErrorOnFirstToken(node, Diagnostic.X_with_statements_are_not_allowed_in_an_async_function_block);
        }
        CheckExpression(node.Expression()!);
        var sourceFile = GetSourceFileOfNode(node);
        if (!HasParseDiagnostics(sourceFile))
        {
            var start = ErrorRanges.SkipTrivia(sourceFile.SourceText, node.Pos);
            var end = node.StatementSlot!.Pos;
            GrammarErrorAtPos(sourceFile, start, end - start, Diagnostic.The_with_statement_is_not_supported_All_symbols_in_a_with_block_will_have_type_any);
        }
        CheckSourceElement(node.StatementSlot);
    }

    private void CheckSwitchStatement(Node node)
    {
        // Grammar checking
        CheckGrammarStatementInAmbientContext(node);
        Node? firstDefaultClause = null;
        var hasDuplicateDefaultClause = false;
        var expressionType = CheckExpression(node.Expression()!);
        var caseBlock = node.BodySlot!;
        foreach (var clause in caseBlock.ClausesList ?? [])
        {
            // Grammar check for duplicate default clauses, skip if we already report duplicate default clause
            if (clause.Kind == Kind.DefaultClause && !hasDuplicateDefaultClause)
            {
                if (firstDefaultClause is null)
                {
                    firstDefaultClause = clause;
                }
                else
                {
                    GrammarErrorOnNode(clause, Diagnostic.A_default_clause_cannot_appear_more_than_once_in_a_switch_statement);
                    hasDuplicateDefaultClause = true;
                }
            }
            if (clause.Kind == Kind.CaseClause)
            {
                var caseType = CheckExpression(clause.Expression()!);
                if (!IsTypeEqualityComparableTo(expressionType, caseType))
                {
                    // expressionType is not comparable to caseType, try the reversed check and report errors if it fails
                    CheckTypeComparableTo(caseType, expressionType, clause.Expression(), null);
                }
            }
            CheckSourceElements(clause.Statements());
            if (compilerOptions.NoFallthroughCasesInSwitch == true)
            {
                var data = clause.CaseOrDefaultClauseData();
                if (data?.FallthroughFlowNode is { } flowNode && IsReachableFlowNode(flowNode))
                    Error(clause, Diagnostic.Fallthrough_case_in_switch);
            }
        }
        if (caseBlock.Locals() is not null)
            RegisterForUnusedIdentifiersCheck(caseBlock);
    }

    private void CheckLabeledStatement(Node node)
    {
        var labelNode = node.LabelSlot!;
        var labelText = labelNode.Text;
        if (!CheckGrammarStatementInAmbientContext(node))
        {
            for (var current = node.Parent; current is not null && !IsFunctionLike(current); current = current.Parent)
            {
                if (current.Kind == Kind.LabeledStatement && current.LabelSlot!.Text == labelText)
                {
                    GrammarErrorOnNode(labelNode, Diagnostic.Duplicate_label_0, labelText);
                    break;
                }
            }
        }
        if ((labelNode.Flags & NodeFlags.Unreachable) != 0 && compilerOptions.AllowUnusedLabels != true)
            ErrorOrSuggestion(compilerOptions.AllowUnusedLabels == false, labelNode, Diagnostic.Unused_label);
        CheckSourceElement(node.StatementSlot);
    }

    private void CheckThrowStatement(Node node)
    {
        var throwExpr = node.Expression()!;
        if (!CheckGrammarStatementInAmbientContext(node))
        {
            if (IsIdentifier(throwExpr) && throwExpr.Text.Length == 0)
                GrammarErrorAtPos(node, throwExpr.Pos, 0, Diagnostic.Line_break_not_permitted_here);
        }
        CheckExpression(throwExpr);
    }

    private void CheckTryStatement(Node node)
    {
        CheckGrammarStatementInAmbientContext(node);
        CheckBlock(node.BodySlot!);
        if (node.CatchClauseSlot is { } catchClause)
            CheckCatchClause(catchClause);
        if (node.FinallyBlockSlot is { } finallyBlock)
            CheckBlock(finallyBlock);
    }

    private void CheckCatchClause(Node node)
    {
        var declaration = node.VariableDeclarationSlot;
        if (declaration is not null)
        {
            CheckVariableLikeDeclaration(declaration);
            var typeNode = declaration.Type();
            if (typeNode is not null)
            {
                var t = GetTypeFromTypeNode(typeNode);
                if ((t.Flags & TypeFlags.AnyOrUnknown) == 0)
                    GrammarErrorOnFirstToken(typeNode, Diagnostic.Catch_clause_variable_type_annotation_must_be_any_or_unknown_if_specified);
            }
            else if (declaration.Initializer() is { } initializer)
            {
                GrammarErrorOnFirstToken(initializer, Diagnostic.Catch_clause_variable_cannot_have_an_initializer);
            }
            else
            {
                var blockLocals = node.BodySlot!.Locals();
                if (blockLocals is not null)
                {
                    foreach (var (caughtName, _) in node.Locals()?.All() ?? [])
                    {
                        if (blockLocals.Get(caughtName) is { ValueDeclaration: { } valueDeclaration } blockLocal && (blockLocal.Flags & SymbolFlags.BlockScopedVariable) != 0)
                            GrammarErrorOnNode(valueDeclaration, Diagnostic.Cannot_redeclare_identifier_0_in_catch_clause, caughtName);
                    }
                }
            }
        }
        CheckBlock(node.BodySlot!);
    }

    private void CheckExpressionStatement(Node node)
    {
        // Grammar checking
        CheckGrammarStatementInAmbientContext(node);
        CheckExpression(node.Expression()!);
    }

    // ---- truthiness ------------------------------------------------------------------------------

    internal Type CheckTruthinessExpression(Node node, CheckMode checkMode) => CheckTruthinessOfType(CheckExpressionEx(node, checkMode), node);

    internal Type CheckTruthinessOfType(Type t, Node node)
    {
        if ((t.Flags & TypeFlags.Void) != 0)
        {
            Error(node, Diagnostic.An_expression_of_type_void_cannot_be_tested_for_truthiness);
            return t;
        }
        var semantics = GetSyntacticTruthySemantics(node);
        if (semantics != PredicateSemantics.Sometimes)
            Error(node, semantics == PredicateSemantics.Always ? Diagnostic.This_kind_of_expression_is_always_truthy : Diagnostic.This_kind_of_expression_is_always_falsy);
        return t;
    }

    private PredicateSemantics GetSyntacticTruthySemantics(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        node = SkipOuterExpressions(node, OuterExpressionKinds.All);
        switch (node.Kind)
        {
            case Kind.NumericLiteral:
                // Allow `while(0)` or `while(1)`
                if (node.Text is "0" or "1")
                    return PredicateSemantics.Sometimes;
                return PredicateSemantics.Always;
            case Kind.ArrayLiteralExpression or Kind.ArrowFunction or Kind.BigIntLiteral or Kind.ClassExpression or Kind.FunctionExpression or
                Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.ObjectLiteralExpression or Kind.RegularExpressionLiteral:
                return PredicateSemantics.Always;
            case Kind.VoidExpression or Kind.NullKeyword:
                return PredicateSemantics.Never;
            case Kind.NoSubstitutionTemplateLiteral or Kind.StringLiteral:
                return node.Text != "" ? PredicateSemantics.Always : PredicateSemantics.Never;
            case Kind.ConditionalExpression:
                return GetSyntacticTruthySemantics(node.WhenTrueSlot!) | GetSyntacticTruthySemantics(node.WhenFalseSlot!);
            case Kind.Identifier:
                if (GetResolvedSymbol(node) == undefinedSymbol)
                    return PredicateSemantics.Never;
                break;
        }
        return PredicateSemantics.Sometimes;
    }

    internal void CheckNullishCoalesceOperands(Node left, Node right)
    {
        if (IsBinaryExpression(left.Parent!.Parent))
        {
            var grandparentLeft = left.Parent!.Parent!.LeftSlot!;
            var grandparentOperatorToken = left.Parent.Parent.OperatorTokenSlot!;
            if (IsBinaryExpression(grandparentLeft) && grandparentOperatorToken.Kind == Kind.BarBarToken)
                GrammarErrorOnNode(grandparentLeft, Diagnostic.X_0_and_1_operations_cannot_be_mixed_without_parentheses, TokenToString(Kind.QuestionQuestionToken), TokenToString(grandparentOperatorToken.Kind));
        }
        else if (IsBinaryExpression(left))
        {
            var operatorToken = left.OperatorTokenSlot!;
            if (operatorToken.Kind is Kind.BarBarToken or Kind.AmpersandAmpersandToken)
                GrammarErrorOnNode(left, Diagnostic.X_0_and_1_operations_cannot_be_mixed_without_parentheses, TokenToString(operatorToken.Kind), TokenToString(Kind.QuestionQuestionToken));
        }
        else if (IsBinaryExpression(right))
        {
            var operatorToken = right.OperatorTokenSlot!;
            if (operatorToken.Kind == Kind.AmpersandAmpersandToken)
                GrammarErrorOnNode(right, Diagnostic.X_0_and_1_operations_cannot_be_mixed_without_parentheses, TokenToString(Kind.QuestionQuestionToken), TokenToString(operatorToken.Kind));
        }
        CheckNullishCoalesceOperandLeft(left);
    }

    private void CheckNullishCoalesceOperandLeft(Node left)
    {
        var leftTarget = SkipOuterExpressions(left, OuterExpressionKinds.All);
        var nullishSemantics = GetSyntacticNullishnessSemantics(leftTarget);
        if (nullishSemantics != PredicateSemantics.Sometimes)
        {
            if (nullishSemantics == PredicateSemantics.Always)
                Error(leftTarget, Diagnostic.This_expression_is_always_nullish);
            else
                Error(leftTarget, Diagnostic.Right_operand_of_is_unreachable_because_the_left_operand_is_never_nullish);
        }
    }

    private PredicateSemantics GetSyntacticNullishnessSemantics(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        node = SkipOuterExpressions(node, OuterExpressionKinds.All);
        switch (node.Kind)
        {
            case Kind.AwaitExpression or Kind.CallExpression or Kind.TaggedTemplateExpression or Kind.ElementAccessExpression or
                Kind.MetaProperty or Kind.NewExpression or Kind.PropertyAccessExpression or Kind.YieldExpression or Kind.ThisKeyword:
                return PredicateSemantics.Sometimes;
            case Kind.BinaryExpression:
                // List of operators that can produce null/undefined:
                // || ||= && &&= ?? ??=
                switch (node.OperatorTokenSlot!.Kind)
                {
                    case Kind.BarBarToken or Kind.BarBarEqualsToken or Kind.AmpersandAmpersandToken or Kind.AmpersandAmpersandEqualsToken:
                        return PredicateSemantics.Sometimes;
                    // For these operator kinds, the right operand is effectively controlling
                    case Kind.CommaToken or Kind.EqualsToken:
                        return GetSyntacticNullishnessSemantics(node.RightSlot!);
                    case Kind.QuestionQuestionToken or Kind.QuestionQuestionEqualsToken:
                    {
                        var leftSemantics = GetSyntacticNullishnessSemantics(node.LeftSlot!);
                        // The non-null path (left is non-null): left branch taken, result has Never bit
                        var result = leftSemantics & PredicateSemantics.Never;
                        // The null path (left is null/undefined): right branch taken, result inherits right's semantics
                        if ((leftSemantics & PredicateSemantics.Always) != 0)
                            result |= GetSyntacticNullishnessSemantics(node.RightSlot!);
                        return result;
                    }
                }
                return PredicateSemantics.Never;
            case Kind.ConditionalExpression:
                return GetSyntacticNullishnessSemantics(node.WhenTrueSlot!) | GetSyntacticNullishnessSemantics(node.WhenFalseSlot!);
            case Kind.NullKeyword:
                return PredicateSemantics.Always;
            case Kind.Identifier:
                if (GetResolvedSymbol(node) == undefinedSymbol)
                    return PredicateSemantics.Always;
                return PredicateSemantics.Sometimes;
        }
        return PredicateSemantics.Never;
    }

    internal bool IsTypeEqualityComparableTo(Type source, Type target) =>
        (target.Flags & TypeFlags.Nullable) != 0 || IsTypeComparableTo(source, target);

    // The adapter refuses a file with parse errors.
    private static bool HasParseDiagnostics(SourceFile sourceFile) => false;

    internal static Node? GetContainingFunctionOrClassStaticBlock(Node node) =>
        FindAncestor(node.Parent, static n => IsFunctionLike(n) || IsClassStaticBlockDeclaration(n));
}
