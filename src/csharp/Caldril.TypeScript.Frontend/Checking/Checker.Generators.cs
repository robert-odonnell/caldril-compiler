// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkYieldExpression, getYieldedTypeOfYieldExpression, checkAndAggregateYieldOperandTypes,
// getContextualIterationType, getContextualTypeForYieldOperand,
// checkGeneratorInstantiationAssignabilityToReturnType, unwrapReturnType,
// getWidenedLiteralLikeTypeForContextualIterationTypeIfNeeded, createGeneratorType;
// utilities.go: expressionResultIsUnused. grammarchecks.go: checkGrammarYieldExpression.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The async-delegator emit helper check is omitted.
// checkGeneratorInstantiationAssignabilityToReturnType reports through
// CheckTypeAssignableTo (Checker.ReportingSupport.cs).

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type CheckYieldExpression(Node node)
    {
        if ((node.Flags & NodeFlags.YieldContext) == 0)
            GrammarErrorOnFirstToken(node, Diagnostic.YieldOutsideGenerator);
        if (IsInParameterInitializerBeforeContainingFunction(node))
            Error(node, Diagnostic.YieldInParameterInitializer);
        // Always check the operand so its identifiers are resolved even when the yield is
        // outside a generator, keeping diagnostics stable regardless of traversal order.
        var yieldExpressionType = node.Expression() is { } expression ? CheckExpression(expression) : undefinedWideningType;
        var fn = GetContainingFunction(node);
        if (fn is null)
            return AnyType;
        var functionFlags = GetFunctionFlags(fn);
        if ((functionFlags & FunctionFlags.Generator) == 0)
        {
            // If the user's code is syntactically correct, the func should always have a star. After all, we are in a yield context.
            return AnyType;
        }
        var isAsync = (functionFlags & FunctionFlags.Async) != 0;
        // There is no point in doing an assignability check if the function
        // has no explicit return type because the return type is directly computed
        // from the yield expressions.
        var returnType = GetReturnTypeFromAnnotation(fn);
        if (returnType is not null && (returnType.Flags & TypeFlags.Union) != 0)
            returnType = FilterType(returnType, t => CheckGeneratorInstantiationAssignabilityToReturnType(t, functionFlags, null));
        var iterationTypes = returnType is not null ? GetIterationTypesOfGeneratorFunctionReturnType(returnType, isAsync) : default;
        var signatureYieldType = iterationTypes.YieldType ?? AnyType;
        var signatureNextType = iterationTypes.NextType ?? AnyType;
        var yieldedType = GetYieldedTypeOfYieldExpression(node, yieldExpressionType, signatureNextType, isAsync);
        if (returnType is not null && yieldedType is not null)
            CheckTypeAssignableToAndOptionallyElaborate(yieldedType, signatureYieldType, node.Expression() ?? node, node.Expression(), null, null);
        if (node.AsteriskTokenSlot is not null)
        {
            var use = isAsync ? IterationUse.AsyncYieldStar : IterationUse.YieldStar;
            return GetIterationTypeOfIterable(use, IterationTypeKind.Return, yieldExpressionType, node.Expression()) ?? AnyType;
        }
        if (returnType is not null)
            return GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Next, returnType, isAsync) ?? AnyType;
        var t = GetContextualIterationType(IterationTypeKind.Next, fn);
        if (t is null)
        {
            t = AnyType;
            if (noImplicitAny && !ExpressionResultIsUnused(node))
            {
                var contextualType = GetContextualType(node, ContextFlags.None);
                if (contextualType is null || IsTypeAny(contextualType))
                    Error(node, Diagnostic.X_yield_expression_implicitly_results_in_an_any_type_because_its_containing_generator_lacks_a_return_type_annotation);
            }
        }
        return t;
    }

    private Type? GetYieldedTypeOfYieldExpression(Node node, Type expressionType, Type sentType, bool isAsync)
    {
        var errorNode = node.Expression() ?? node;
        var isYieldStar = node.AsteriskTokenSlot is not null;
        // A `yield*` expression effectively yields everything that its operand yields
        var yieldedType = isYieldStar ? CheckIteratedTypeOrElementType(isAsync ? IterationUse.AsyncYieldStar : IterationUse.YieldStar, expressionType, sentType, errorNode) : expressionType;
        if (!isAsync)
            return yieldedType;
        return GetAwaitedTypeEx(yieldedType, errorNode, isYieldStar
            ? Diagnostic.Type_of_iterated_elements_of_a_yield_Asterisk_operand_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member
            : Diagnostic.Type_of_yield_operand_in_an_async_generator_must_either_be_a_valid_promise_or_must_not_contain_a_callable_then_member);
    }

    private (List<Type> YieldTypes, List<Type> NextTypes) CheckAndAggregateYieldOperandTypes(Node fn, CheckMode checkMode)
    {
        var yieldTypes = new List<Type>();
        var nextTypes = new List<Type>();
        var isAsync = (GetFunctionFlags(fn) & FunctionFlags.Async) != 0;
        ForEachYieldExpression(fn.Body()!, yieldExpr =>
        {
            var yieldExprType = undefinedWideningType;
            if (yieldExpr.Expression() is { } expression)
                yieldExprType = CheckExpressionEx(expression, checkMode & ~CheckMode.SkipGenericFunctions);
            if (yieldExpr.Expression() is { } e && IsConstContext(e))
                yieldExprType = GetRegularTypeOfLiteralType(yieldExprType);
            var yieldedType = GetYieldedTypeOfYieldExpression(yieldExpr, yieldExprType, AnyType, isAsync);
            // core.AppendIfUnique appends a nil element too; a nil yielded type has no union constituent.
            if (yieldedType is not null && !yieldTypes.Contains(yieldedType))
                yieldTypes.Add(yieldedType);
            Type? nextType;
            if (yieldExpr.AsteriskTokenSlot is not null)
            {
                var iterationTypes = GetIterationTypesOfIterable(yieldExprType, isAsync ? IterationUse.AsyncYieldStar : IterationUse.YieldStar, yieldExpr.Expression());
                nextType = iterationTypes.NextType;
            }
            else
            {
                nextType = GetContextualType(yieldExpr, ContextFlags.None);
            }
            if (nextType is not null && !nextTypes.Contains(nextType))
                nextTypes.Add(nextType);
        });
        return (yieldTypes, nextTypes);
    }

    internal Type? GetContextualIterationType(IterationTypeKind kind, Node functionDecl)
    {
        var isAsync = (GetFunctionFlags(functionDecl) & FunctionFlags.Async) != 0;
        var contextualReturnType = GetContextualReturnType(functionDecl, ContextFlags.None);
        if (contextualReturnType is not null)
            return GetIterationTypeOfGeneratorFunctionReturnType(kind, contextualReturnType, isAsync);
        return null;
    }

    internal bool CheckGeneratorInstantiationAssignabilityToReturnType(Type returnType, FunctionFlags functionFlags, Node? errorNode)
    {
        // Naively, one could check that Generator<any, any, any> is assignable to the return type annotation.
        // However, that would not catch the error in the following case.
        //
        //    interface BadGenerator extends Iterable<number>, Iterator<string> { }
        //    function* g(): BadGenerator { } // Iterable and Iterator have different types!
        //
        var isAsync = (functionFlags & FunctionFlags.Async) != 0;
        var generatorYieldType = GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Yield, returnType, isAsync) ?? AnyType;
        var generatorReturnType = GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Return, returnType, isAsync) ?? generatorYieldType;
        var generatorNextType = GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Next, returnType, isAsync) ?? UnknownType;
        var generatorInstantiation = CreateGeneratorType(generatorYieldType, generatorReturnType, generatorNextType, isAsync);
        return CheckTypeAssignableTo(generatorInstantiation, returnType, errorNode, null);
    }

    private Type? GetContextualTypeForYieldOperand(Node node, ContextFlags contextFlags)
    {
        var fn = GetContainingFunction(node);
        if (fn is not null)
        {
            var functionFlags = GetFunctionFlags(fn);
            var contextualReturnType = GetContextualReturnType(fn, contextFlags);
            if (contextualReturnType is not null)
            {
                var isAsyncGenerator = (functionFlags & FunctionFlags.Async) != 0;
                var isYieldStar = node.AsteriskTokenSlot is not null;
                if (!isYieldStar && (contextualReturnType.Flags & TypeFlags.Union) != 0)
                    contextualReturnType = FilterType(contextualReturnType, t => GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Return, t, isAsyncGenerator) is not null);
                if (isYieldStar)
                {
                    var iterationTypes = GetIterationTypesOfGeneratorFunctionReturnType(contextualReturnType, isAsyncGenerator);
                    var yieldType = iterationTypes.YieldType ?? silentNeverType;
                    var returnType = GetContextualType(node, contextFlags) ?? silentNeverType;
                    var nextType = iterationTypes.NextType ?? UnknownType;
                    var generatorType = CreateGeneratorType(yieldType, returnType, nextType, false);
                    if (isAsyncGenerator)
                    {
                        var asyncGeneratorType = CreateGeneratorType(yieldType, returnType, nextType, true);
                        return GetUnionType([generatorType, asyncGeneratorType]);
                    }
                    return generatorType;
                }
                return GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Yield, contextualReturnType, isAsyncGenerator);
            }
        }
        return null;
    }

    internal Type? UnwrapReturnType(Type returnType, FunctionFlags functionFlags)
    {
        var isGenerator = (functionFlags & FunctionFlags.Generator) != 0;
        var isAsync = (functionFlags & FunctionFlags.Async) != 0;
        if (isGenerator)
        {
            var returnIterationType = GetIterationTypeOfGeneratorFunctionReturnType(IterationTypeKind.Return, returnType, isAsync);
            if (returnIterationType is null)
                return ErrorType;
            if (isAsync)
                return GetAwaitedTypeNoAlias(UnwrapAwaitedType(returnIterationType));
            return returnIterationType;
        }
        if (isAsync)
            return GetAwaitedTypeNoAlias(returnType) ?? ErrorType;
        return returnType;
    }

    private Type? GetWidenedLiteralLikeTypeForContextualIterationTypeIfNeeded(Type? t, Type? contextualSignatureReturnType, IterationTypeKind kind, bool isAsyncGenerator)
    {
        if (t is not null && IsUnitType(t))
        {
            Type? contextualType = null;
            if (contextualSignatureReturnType is not null)
                contextualType = GetIterationTypeOfGeneratorFunctionReturnType(kind, contextualSignatureReturnType, isAsyncGenerator);
            t = GetWidenedLiteralLikeTypeForContextualType(t, contextualType);
        }
        return t;
    }

    private Type CreateGeneratorType(Type yieldType, Type returnType, Type nextType, bool isAsyncGenerator)
    {
        var resolver = isAsyncGenerator ? asyncIterationTypesResolver : syncIterationTypesResolver;
        var globalGeneratorType = resolver.GetGlobalGeneratorType();
        yieldType = resolver.ResolveIterationType(yieldType, null) ?? UnknownType;
        returnType = resolver.ResolveIterationType(returnType, null) ?? UnknownType;
        if (globalGeneratorType == emptyGenericType)
        {
            // Fall back to the global IterableIterator type.
            var globalIterableIteratorType = resolver.GetGlobalIterableIteratorType();
            if (globalIterableIteratorType != emptyGenericType)
                return CreateTypeFromGenericGlobalType(globalIterableIteratorType, [yieldType, returnType, nextType]);
            // The global Generator type doesn't exist, so report an error
            resolver.GetGlobalIterableIteratorTypeChecked();
            return emptyObjectType;
        }
        return CreateTypeFromGenericGlobalType(globalGeneratorType, [yieldType, returnType, nextType]);
    }

    // utilities.go
    private static bool ExpressionResultIsUnused(Node node)
    {
        while (true)
        {
            var parent = node.Parent!;
            // walk up parenthesized expressions, but keep a pointer to the top-most parenthesized expression
            if (parent.Kind == Kind.ParenthesizedExpression)
            {
                node = parent;
                continue;
            }
            // result is unused in an expression statement, `void` expression, or the initializer or incrementer of a `for` loop
            if (parent.Kind is Kind.ExpressionStatement or Kind.VoidExpression || parent.Kind == Kind.ForStatement && (parent.Initializer() == node || parent.IncrementorSlot == node))
                return true;
            if (parent.Kind == Kind.BinaryExpression && parent.OperatorTokenSlot?.Kind == Kind.CommaToken)
            {
                // left side of comma is always unused
                if (node == parent.LeftSlot)
                    return true;
                // right side of comma is unused if parent is unused
                node = parent;
                continue;
            }
            return false;
        }
    }
}
