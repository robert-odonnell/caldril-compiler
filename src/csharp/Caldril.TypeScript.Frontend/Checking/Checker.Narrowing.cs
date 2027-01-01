// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getNarrowedTypeOfSymbol, isThisPropertyAccessInConstructor, getDeclaringConstructor,
// getTypePredicateFromBody, checkIfExpressionRefinesAnyParameter, checkIfExpressionRefinesParameter,
// isSomeSymbolAssigned, isSomeSymbolAssignedWorker, getFlowTypeOfDestructuring,
// getSyntheticElementAccess, getParentElementAccess, isUniformUnionType, computeIsUniformUnionType,
// getTypeOfPropertyOrIndexSignatureOfType, getSymbolForPrivateIdentifierExpression;
// tsc/internal/checker/utilities.go: isParameterOrMutableLocalVariable,
// isMutableLocalVariableDeclaration, hasOnlyExpressionInitializer, isThisProperty;
// tsc/internal/ast/utilities.go: IsFunctionOrSourceFile, TryGetTextOfPropertyName;
// tsc/internal/diagnostics/diagnostics_generated.go: the messages flow.go reports.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. isConstructorDeclaredThisProperty, which isThisPropertyAccessInConstructor
// asks first, answers only for the `this.x = ...` assignment declarations that JavaScript binding
// creates; the binder binds no JavaScript, so that branch is never taken and is not translated.
// The factory's synthetic nodes are ordinary nodes here, with their parent, flow node and
// children set as upstream sets them.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private Type GetNarrowedTypeOfSymbol(Symbol symbol, Node location)
    {
        var t = GetTypeOfSymbol(symbol);
        var declaration = symbol.ValueDeclaration;
        if (declaration is not null)
        {
            // If we have a non-rest binding element with no initializer declared as a const variable or a const-like
            // parameter (a parameter for which there are no assignments in the function body), and if the parent type
            // for the destructuring is a union type, one or more of the binding elements may represent discriminant
            // properties, and we want the effects of conditional checks on such discriminants to affect the types of
            // other binding elements from the same destructuring. Consider:
            //
            //   type Action =
            //       | { kind: 'A', payload: number }
            //       | { kind: 'B', payload: string };
            //
            //   function f({ kind, payload }: Action) {
            //       if (kind === 'A') {
            //           payload.toFixed();
            //       }
            //       if (kind === 'B') {
            //           payload.toUpperCase();
            //       }
            //   }
            //
            // Above, we want the conditional checks on 'kind' to affect the type of 'payload'. To facilitate this, we use
            // the binding pattern AST instance for '{ kind, payload }' as a pseudo-reference and narrow this reference
            // as if it occurred in the specified location. We then recompute the narrowed binding element type by
            // destructuring from the narrowed parent type.
            if (IsBindingElement(declaration) && declaration.Initializer() is null && declaration.DotDotDotTokenSlot is null && (declaration.Parent!.ElementsList?.Count ?? 0) >= 2)
            {
                var rootDeclaration = GetRootDeclaration(declaration);
                var rootInitializer = rootDeclaration.Initializer();
                // Avoid declaration circularity without blocking binding defaults or nested callbacks.
                if (rootInitializer is not null && IsNodeDescendantOf(location, rootInitializer) &&
                    GetControlFlowContainer(declaration) == GetControlFlowContainer(location))
                    return t;
                var parent = declaration.Parent.Parent!;
                if (IsVariableDeclaration(rootDeclaration) && (GetCombinedNodeFlags(rootDeclaration) & NodeFlags.Constant) != 0 || IsParameterDeclaration(rootDeclaration))
                {
                    var links = NodeLinksOf(parent);
                    if ((links.Flags & NodeCheckFlags.InCheckIdentifier) == 0)
                    {
                        links.Flags |= NodeCheckFlags.InCheckIdentifier;
                        var parentType = GetTypeForBindingElementParent(parent, CheckMode.Normal);
                        var parentTypeConstraint = parentType is not null ? MapType(parentType, GetBaseConstraintOrType) : null;
                        // Guard parent-type resolution only; flow analysis should allow re-entrant narrowing
                        links.Flags &= ~NodeCheckFlags.InCheckIdentifier;
                        if (parentTypeConstraint is not null && (parentTypeConstraint.Flags & TypeFlags.Union) != 0 &&
                            !(IsParameterDeclaration(rootDeclaration) && IsSomeSymbolAssigned(rootDeclaration)))
                        {
                            var pattern = declaration.Parent;
                            var narrowedType = GetFlowTypeOfReferenceEx(pattern, parentTypeConstraint, parentTypeConstraint, null, GetFlowNodeOfNode(location));
                            if ((narrowedType.Flags & TypeFlags.Never) != 0)
                            {
                                t = NeverType;
                            }
                            else
                            {
                                // Destructurings are validated against the parent type elsewhere. Here we disable tuple bounds
                                // checks because the narrowed type may have lower arity than the full parent type. For example,
                                // for the declaration [x, y]: [1, 2] | [3], we may have narrowed the parent type to just [3].
                                t = GetBindingElementTypeFromParentType(declaration, narrowedType, true);
                            }
                        }
                    }
                }
            }
            // If we have a const-like parameter with no type annotation or initializer, and if the parameter is contextually
            // typed by a signature with a single rest parameter of a union of tuple types, one or more of the parameters may
            // represent discriminant tuple elements, and we want the effects of conditional checks on such discriminants to
            // affect the types of other parameters in the same parameter list. Consider:
            //
            //   type Action = [kind: 'A', payload: number] | [kind: 'B', payload: string];
            //
            //   const f: (...args: Action) => void = (kind, payload) => {
            //       if (kind === 'A') {
            //           payload.toFixed();
            //       }
            //       if (kind === 'B') {
            //           payload.toUpperCase();
            //       }
            //   }
            //
            // Above, we want the conditional checks on 'kind' to affect the type of 'payload'. To facilitate this, we use
            // the arrow function AST node for '(kind, payload) => ...' as a pseudo-reference and narrow this reference as
            // if it occurred in the specified location. We then recompute the narrowed parameter type by indexing into the
            // narrowed tuple type.
            else if (IsParameterDeclaration(declaration) && declaration.Type() is null && declaration.Initializer() is null && declaration.DotDotDotTokenSlot is null)
            {
                var fn = declaration.Parent!;
                if (fn.Parameters().Count >= 2 && IsContextSensitiveFunctionOrObjectLiteralMethod(fn))
                {
                    var contextualSignature = GetContextualSignature(fn);
                    if (contextualSignature is not null && contextualSignature.Parameters.Count == 1 && SignatureHasRestParameter(contextualSignature))
                    {
                        var mapper = GetInferenceContext(fn)?.NonFixingMapper;
                        var restType = GetReducedApparentType(InstantiateType(GetTypeOfSymbol(contextualSignature.Parameters[0]), mapper)!);
                        if ((restType.Flags & TypeFlags.Union) != 0 && EveryType(restType, IsTupleType) && !fn.Parameters().Any(IsSomeSymbolAssigned))
                        {
                            var narrowedType = GetFlowTypeOfReferenceEx(fn, restType, restType, null, GetFlowNodeOfNode(location));
                            var index = IndexOfNode(fn.Parameters(), declaration) - (GetThisParameter(fn) is not null ? 1 : 0);
                            t = GetIndexedAccessType(narrowedType, GetNumberLiteralType(index));
                        }
                    }
                }
            }
        }
        return t;
    }

    private bool IsThisPropertyAccessInConstructor(Node node, Symbol prop)
    {
        Node? constructor = null;
        // isConstructorDeclaredThisProperty(prop) is thisAssignmentDeclarationNone: only JavaScript binding
        // declares a property by a `this.x = ...` assignment.
        if (IsThisProperty(node) && IsAutoTypedProperty(prop))
            constructor = GetDeclaringConstructor(prop);
        return GetThisContainer(node, true, false) == constructor;
    }

    private static Node? GetDeclaringConstructor(Symbol symbol)
    {
        foreach (var declaration in symbol.Declarations ?? [])
        {
            var container = GetThisContainer(declaration, false, false);
            if (container.Kind == Kind.Constructor)
                return container;
        }
        return null;
    }

    private static bool IsThisProperty(Node node) =>
        (IsPropertyAccessExpression(node) || IsElementAccessExpression(node)) && node.Expression()!.Kind == Kind.ThisKeyword;

    private TypePredicate? GetTypePredicateFromBody(Node fn)
    {
        switch (fn.Kind)
        {
            case Kind.Constructor:
            case Kind.GetAccessor:
            case Kind.SetAccessor:
                return null;
        }
        var functionFlags = GetFunctionFlags(fn);
        if (functionFlags != FunctionFlags.Normal)
            return null;
        // Only attempt to infer a type predicate if there's exactly one return.
        Node? singleReturn = null;
        var body = fn.Body();
        if (body is not null && !IsBlock(body))
        {
            // arrow function
            singleReturn = body;
        }
        else
        {
            var bailedEarly = body is not null && ForEachReturnStatement(body, returnStatement =>
            {
                if (singleReturn is not null || returnStatement.Expression() is null)
                    return true;
                singleReturn = returnStatement.Expression();
                return false;
            });
            if (bailedEarly || singleReturn is null || FunctionHasImplicitReturn(fn))
                return null;
        }
        return CheckIfExpressionRefinesAnyParameter(fn, singleReturn);
    }

    private TypePredicate? CheckIfExpressionRefinesAnyParameter(Node fn, Node expr)
    {
        expr = SkipParentheses(expr);
        var returnType = CheckExpressionCached(expr);
        if ((returnType.Flags & TypeFlags.Boolean) == 0)
            return null;
        var parameters = fn.Parameters();
        for (var i = 0; i < parameters.Count; i++)
        {
            var param = parameters[i];
            var initType = GetTypeOfSymbol(param.Symbol()!);
            if ((initType.Flags & TypeFlags.Boolean) != 0 || !IsIdentifier(param.Name()) || IsSymbolAssigned(param.Symbol()!) || param.DotDotDotTokenSlot is not null)
            {
                // Refining "x: boolean" to "x is true" or "x is false" isn't useful.
                continue;
            }
            var trueType = CheckIfExpressionRefinesParameter(fn, expr, param, initType);
            if (trueType is not null)
                return new TypePredicate(TypePredicateKind.Identifier, param.Name()!.Text, i, trueType);
        }
        return null;
    }

    private Type? CheckIfExpressionRefinesParameter(Node fn, Node expr, Node param, Type initType)
    {
        var antecedent = GetFlowNodeOfNode(expr);
        if (antecedent is null && expr.Parent?.Kind == Kind.ReturnStatement)
            antecedent = GetFlowNodeOfNode(expr.Parent);
        antecedent ??= new FlowNode(FlowFlags.Start);
        var trueCondition = new FlowNode(FlowFlags.TrueCondition) { Node = expr, Antecedent = antecedent };
        var trueType = GetFlowTypeOfReferenceEx(param.Name()!, initType, initType, fn, trueCondition);
        if (trueType == initType)
            return null;
        // The caller sees the value at the type that the test leaves, and reads it nowhere that could check it.
        NeedNulls(initType);
        // "x is T" means that x is T if and only if it returns true. If it returns false then x is not T.
        // This means that if the function is called with an argument of type trueType, there can't be anything left in the `else` branch. It must reduce to `never`.
        var falseCondition = new FlowNode(FlowFlags.FalseCondition) { Node = expr, Antecedent = antecedent };
        var falseSubtype = GetReducedType(GetFlowTypeOfReferenceEx(param.Name()!, initType, trueType, fn, falseCondition));
        if ((falseSubtype.Flags & TypeFlags.Never) != 0)
            return trueType;
        return null;
    }

    // Check if a parameter or catch variable (or their bindings elements) is assigned anywhere
    private bool IsSomeSymbolAssigned(Node rootDeclaration) => IsSomeSymbolAssignedWorker(rootDeclaration.Name()!);

    private bool IsSomeSymbolAssignedWorker(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Kind == Kind.Identifier)
            return IsSymbolAssigned(GetSymbolOfDeclaration(node.Parent!)!);
        return (node.ElementsList ?? []).Any(e => e.Name() is { } name && IsSomeSymbolAssignedWorker(name));
    }

    // Return the type of a binding element or destructuring assignment target, narrowed by control
    // flow through a synthetic element access expression corresponding to 'obj.x' (see upstream).
    private Type GetFlowTypeOfDestructuring(Node node, Type declaredType)
    {
        var reference = GetSyntheticElementAccess(node);
        if (reference is not null)
            return GetFlowTypeOfReference(reference, declaredType);
        return declaredType;
    }

    private Node? GetSyntheticElementAccess(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parentAccess = GetParentElementAccess(node);
        if (parentAccess is not null && GetFlowNodeOfNode(parentAccess) is { } parentFlowNode)
        {
            if (GetDestructuringPropertyName(node) is { } propName)
            {
                var literal = new Node(Kind.StringLiteral, node.Pos, node.End) { Text = propName };
                var lhsExpr = parentAccess;
                if (!IsLeftHandSideExpression(parentAccess))
                {
                    lhsExpr = new Node(Kind.ParenthesizedExpression, node.Pos, node.End);
                    lhsExpr.ExpressionSlot = parentAccess;
                    lhsExpr.Children.Add(parentAccess);
                }
                var result = new Node(Kind.ElementAccessExpression, node.Pos, node.End);
                result.ExpressionSlot = lhsExpr;
                result.ArgumentsList = [literal];
                result.Children.Add(lhsExpr);
                result.Children.Add(literal);
                literal.Parent = result;
                result.Parent = node;
                if (lhsExpr != parentAccess)
                    lhsExpr.Parent = result;
                result.FlowNodeData()!.FlowNode = parentFlowNode;
                return result;
            }
        }
        return null;
    }

    private Node? GetParentElementAccess(Node node)
    {
        var ancestor = node.Parent!.Parent!;
        switch (ancestor.Kind)
        {
            case Kind.BindingElement:
            case Kind.PropertyAssignment:
                return GetSyntheticElementAccess(ancestor);
            case Kind.ArrayLiteralExpression:
                return GetSyntheticElementAccess(node.Parent);
            case Kind.VariableDeclaration:
                return ancestor.Initializer();
            case Kind.BinaryExpression:
                return ancestor.RightSlot;
        }
        return null;
    }

    private bool IsUniformUnionType(Type t)
    {
        if ((t.ObjectFlags & ObjectFlags.PrimitiveUnion) != 0)
        {
            if ((t.ObjectFlags & ObjectFlags.IsUniformEnumComputed) == 0)
                t.ObjectFlags |= ObjectFlags.IsUniformEnumComputed | (ComputeIsUniformUnionType(t.Types()) ? ObjectFlags.IsUniformEnum : ObjectFlags.None);
            return (t.ObjectFlags & ObjectFlags.IsUniformEnum) != 0;
        }
        return false;
    }

    private bool ComputeIsUniformUnionType(IReadOnlyList<Type> types)
    {
        Symbol? enumSymbol = null;
        var hasStringOrNumberLiteral = false;
        foreach (var t in types)
        {
            if ((t.Flags & TypeFlags.EnumLike) != 0)
            {
                if (hasStringOrNumberLiteral)
                    return false;
                var parent = GetParentOfSymbol(t.Symbol!);
                if (enumSymbol is null)
                    enumSymbol = parent;
                else if (enumSymbol != parent)
                    return false;
            }
            else if ((t.Flags & TypeFlags.StringOrNumberLiteral) != 0)
            {
                if (enumSymbol is not null)
                    return false;
                hasStringOrNumberLiteral = true;
            }
        }
        return true;
    }

    private Symbol? GetSymbolForPrivateIdentifierExpression(Node node)
    {
        var links = SymbolNodeLinksOf(node);
        return links.ResolvedSymbol ??= LookupSymbolForPrivateIdentifierDeclaration(node.Text, node);
    }

    private static bool IsParameterOrMutableLocalVariable(Symbol symbol)
    {
        // Return true if symbol is a parameter, a catch clause variable, or a mutable local variable
        if (symbol.ValueDeclaration is not null)
        {
            var declaration = GetRootDeclaration(symbol.ValueDeclaration);
            return IsParameterDeclaration(declaration) ||
                IsVariableDeclaration(declaration) && (declaration.Parent!.Kind == Kind.CatchClause || IsMutableLocalVariableDeclaration(declaration));
        }
        return false;
    }

    private static bool IsMutableLocalVariableDeclaration(Node declaration) =>
        // Return true if symbol is a non-exported and non-global `let` variable
        (declaration.Parent!.Flags & NodeFlags.Let) != 0 &&
        !((GetCombinedModifierFlags(declaration) & ModifierFlags.Export) != 0 ||
            declaration.Parent.Parent!.Kind == Kind.VariableStatement && IsGlobalSourceFile(declaration.Parent.Parent.Parent!));

    private static bool HasOnlyExpressionInitializer(Node node) =>
        node.Kind is Kind.VariableDeclaration or Kind.Parameter or Kind.BindingElement or Kind.PropertyDeclaration or Kind.PropertyAssignment or Kind.EnumMember;

    private static bool IsFunctionOrSourceFile(Node node) => IsFunctionLike(node) || IsSourceFile(node);

    // TryGetTextOfPropertyName: the (text, ok) pair is a string, or null when not ok.
    private static string? TryGetTextOfPropertyName(Node name)
    {
        switch (name.Kind)
        {
            case Kind.Identifier:
            case Kind.PrivateIdentifier:
            case Kind.StringLiteral:
            case Kind.NumericLiteral:
            case Kind.BigIntLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
                return name.Text;
            case Kind.ComputedPropertyName:
                if (IsStringOrNumericLiteralLike(name.Expression()!))
                    return name.Expression()!.Text;
                break;
        }
        return null;
    }
}
