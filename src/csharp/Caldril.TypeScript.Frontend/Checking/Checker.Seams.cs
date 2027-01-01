// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// getNarrowableTypeForReference, isConstraintPosition, isGenericTypeWithUnionConstraint,
// hasContextualTypeWithNoGenericTypes, getNonUndefinedType, isGenericTypeWithUndefinedConstraint,
// getTypeOfInitializer, isTypeDerivedFrom, isMemberOfStringMapping, findMatchingSignatures,
// findMatchingSignature, getESSymbolLikeTypeForNode; flow.go: the typeofNEFacts table;
// tsc/internal/ast: SymbolName, IsStatement,
// isStatementKindButNotDeclarationKind, isBlockStatement, IsAssertionExpression,
// SkipTypeParentheses, WalkUpParenthesizedTypes, WalkUpBindingElementsAndPatterns,
// GetPropertyNameForPropertyNameNode, GetExtendsHeritageClauseElements, IsPropertyName,
// HasQuestionToken, GetFirstIdentifier, SkipOuterExpressions, OuterExpressionKinds,
// IsLiteralKind, IsExpressionKind.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. The wave-1 seams have moved out: flow analysis is in
// Checker.Flow.cs, the awaited types in Checker.Async.cs, the iteration types in
// Checker.Iteration.cs and reverse mapped types in Checker.Inference.cs.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum OuterExpressionKinds
{
    Parentheses = 1 << 0,
    TypeAssertions = 1 << 1,
    NonNullAssertions = 1 << 2,
    Satisfies = 1 << 3,
    Assertions = TypeAssertions | NonNullAssertions | Satisfies,
    All = Parentheses | Assertions,
}

internal sealed partial class Checker
{
    internal static readonly Dictionary<string, TypeFacts> TypeofNEFacts = new(StringComparer.Ordinal)
    {
        ["string"] = TypeFacts.TypeofNEString,
        ["number"] = TypeFacts.TypeofNENumber,
        ["bigint"] = TypeFacts.TypeofNEBigInt,
        ["boolean"] = TypeFacts.TypeofNEBoolean,
        ["symbol"] = TypeFacts.TypeofNESymbol,
        ["undefined"] = TypeFacts.NEUndefined,
        ["object"] = TypeFacts.TypeofNEObject,
        ["function"] = TypeFacts.TypeofNEFunction,
    };

    // ---- flow (wave 2) -----------------------------------------------------------------------------------

    // getFlowTypeOfReference, getFlowTypeOfReferenceEx and isConstantReference: Checker.Flow.cs.

    internal Type GetNarrowableTypeForReference(Type t, Node reference, CheckMode checkMode)
    {
        if (IsNoInferType(t))
            t = t.AsSubstitutionType().BaseType;
        var substituteConstraints = (checkMode & CheckMode.Inferential) == 0 && SomeType(t, IsGenericTypeWithUnionConstraint) &&
            (IsConstraintPosition(t, reference) || HasContextualTypeWithNoGenericTypes(reference, checkMode));
        return substituteConstraints ? MapType(t, GetBaseConstraintOrType)! : t;
    }

    private bool IsConstraintPosition(Type t, Node node)
    {
        var parent = node.Parent!;
        return parent.Kind is Kind.PropertyAccessExpression or Kind.QualifiedName ||
            parent.Kind is Kind.CallExpression or Kind.NewExpression && parent.Expression() == node ||
            parent.Kind == Kind.ElementAccessExpression && parent.Expression() == node &&
            !(SomeType(t, IsGenericTypeWithoutNullableConstraint) && IsGenericIndexType(GetTypeOfExpression(parent.ArgumentExpression()!)));
    }

    private bool IsGenericTypeWithUnionConstraint(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().Any(IsGenericTypeWithUnionConstraint);
        return (t.Flags & TypeFlags.Instantiable) != 0 && (GetBaseConstraintOrType(t).Flags & (TypeFlags.Nullable | TypeFlags.Union)) != 0;
    }

    private bool IsGenericTypeWithoutNullableConstraint(Type t)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((t.Flags & TypeFlags.Intersection) != 0)
            return t.Types().Any(IsGenericTypeWithoutNullableConstraint);
        return (t.Flags & TypeFlags.Instantiable) != 0 && !MaybeTypeOfKind(GetBaseConstraintOrType(t), TypeFlags.Nullable);
    }

    private bool HasContextualTypeWithNoGenericTypes(Node node, CheckMode checkMode)
    {
        // Computing the contextual type for a child of a JSX element involves resolving the type of the
        // element's tag name, so we exclude that here to avoid circularities.
        // If check mode has `CheckMode.RestBindingElement`, we skip binding pattern contextual types,
        // as we want the type of a rest element to be generic when possible.
        if (node.Kind is Kind.Identifier or Kind.PropertyAccessExpression or Kind.ElementAccessExpression)
        {
            var contextualType = GetContextualType(node, (checkMode & CheckMode.RestBindingElement) != 0 ? ContextFlags.SkipBindingPatterns : ContextFlags.None);
            if (contextualType is not null)
                return !IsGenericType(contextualType);
        }
        return false;
    }

    internal Type GetNonUndefinedType(Type t)
    {
        var typeOrConstraint = SomeType(t, IsGenericTypeWithUndefinedConstraint)
            ? MapType(t, u => (u.Flags & TypeFlags.Instantiable) != 0 ? GetBaseConstraintOrType(u) : u)!
            : t;
        return GetTypeWithFacts(typeOrConstraint, TypeFacts.NEUndefined);
    }

    private bool IsGenericTypeWithUndefinedConstraint(Type t)
    {
        if ((t.Flags & TypeFlags.Instantiable) != 0)
        {
            var constraint = GetBaseConstraintOfType(t);
            if (constraint is not null)
                return MaybeTypeOfKind(constraint, TypeFlags.Undefined);
        }
        return false;
    }

    private Type GetTypeOfInitializer(Node node) =>
        TypeNodeLinksOf(node).ResolvedType ?? GetTypeOfExpression(node);

    internal string? GetPropertyNameForKnownSymbolName(string symbolName)
    {
        var ctorType = getGlobalESSymbolConstructorSymbolOrNil() is { } ctorSymbol ? GetTypeOfSymbol(ctorSymbol) : null;
        var uniqueType = ctorType is not null ? GetTypeOfPropertyOfType(ctorType, symbolName) : null;
        return uniqueType is not null && IsTypeUsableAsPropertyName(uniqueType) ? GetPropertyNameFromType(uniqueType) : null;
    }

    // ---- relation helpers -------------------------------------------------------------------------------------

    internal bool IsTypeDerivedFrom(Type source, Type target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((source.Flags & TypeFlags.Union) != 0)
            return source.Types().All(t => IsTypeDerivedFrom(t, target));
        if ((target.Flags & TypeFlags.Union) != 0)
            return target.Types().Any(t => IsTypeDerivedFrom(source, t));
        if ((source.Flags & TypeFlags.Intersection) != 0)
            return source.Types().Any(t => IsTypeDerivedFrom(t, target));
        if ((source.Flags & TypeFlags.InstantiableNonPrimitive) != 0)
            return IsTypeDerivedFrom(GetBaseConstraintOfType(source) ?? UnknownType, target);
        if (IsEmptyAnonymousObjectType(target))
            return (source.Flags & (TypeFlags.Object | TypeFlags.NonPrimitive)) != 0;
        if (target == globalObjectType)
            return (source.Flags & (TypeFlags.Object | TypeFlags.NonPrimitive)) != 0 && !IsEmptyAnonymousObjectType(source);
        if (target == globalFunctionType)
            return (source.Flags & TypeFlags.Object) != 0 && IsFunctionObjectType(source);
        return HasBaseType(source, GetTargetType(target)) || IsArrayType(target) && !IsReadonlyArrayType(target) && IsTypeDerivedFrom(source, globalReadonlyArrayType);
    }

    private bool IsMemberOfStringMapping(Type source, Type target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if ((target.Flags & TypeFlags.Any) != 0)
            return true;
        if ((target.Flags & (TypeFlags.String | TypeFlags.TemplateLiteral)) != 0)
            return IsTypeAssignableTo(source, target);
        if ((target.Flags & TypeFlags.StringMapping) != 0)
        {
            var (mapped, inner) = ApplyTargetStringMappingToSource(source, target);
            return mapped == source && IsMemberOfStringMapping(source, inner);
        }
        return false;
    }

    // relater.go applyTargetStringMappingToSource. For analysis the
    // composition, e.g. Uppercase<Lowercase<string>>, must fix the literal.
    private (Type Mapped, Type Inner) ApplyTargetStringMappingToSource(Type source, Type target)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var inner = target.AsStringMappingType().TargetType;
        if ((inner.Flags & TypeFlags.StringMapping) != 0)
            (source, inner) = ApplyTargetStringMappingToSource(source, inner);
        return (GetStringMappingType(target.Symbol!, source), inner);
    }

    private Signature? FindMatchingSignature(IReadOnlyList<Signature> signatureList, Signature signature, bool partialMatch, bool ignoreThisTypes, bool ignoreReturnTypes)
    {
        Func<Type, Type, Ternary> compareTypes = partialMatch
            ? (s, t) => IsTypeRelatedTo(s, t, RelationKind.Subtype) ? Ternary.True : Ternary.False
            : CompareTypesIdentical;
        foreach (var s in signatureList)
        {
            if (CompareSignaturesIdentical(s, signature, partialMatch, ignoreThisTypes, ignoreReturnTypes, compareTypes) != Ternary.False)
                return s;
        }
        return null;
    }

    private List<Signature>? FindMatchingSignatures(List<IReadOnlyList<Signature>> signatureLists, Signature signature, int listIndex)
    {
        if (signature.TypeParameters is { Count: > 0 })
        {
            if (listIndex > 0)
                return null;
            for (var i = 1; i < signatureLists.Count; i++)
            {
                if (FindMatchingSignature(signatureLists[i], signature, false, false, false) is null)
                    return null;
            }
            return [signature];
        }
        var result = new List<Signature>();
        for (var i = 0; i < signatureLists.Count; i++)
        {
            var match = i == listIndex
                ? signature
                : FindMatchingSignature(signatureLists[i], signature, false, false, true) ?? FindMatchingSignature(signatureLists[i], signature, true, false, true);
            if (match is null)
                return null;
            if (!result.Contains(match))
                result.Add(match);
        }
        return result;
    }

    // ---- AST helpers -----------------------------------------------------------------------------------------

    private static string SymbolName(Symbol symbol) =>
        symbol.ValueDeclaration is { } d && IsPrivateIdentifierClassElementDeclaration(d) ? d.Name()!.Text : symbol.Name;

    private static bool IsStatementKindButNotDeclarationKind(Kind kind) => kind is Kind.BreakStatement or Kind.ContinueStatement or
        Kind.DebuggerStatement or Kind.DoStatement or Kind.ExpressionStatement or Kind.EmptyStatement or Kind.ForInStatement or
        Kind.ForOfStatement or Kind.ForStatement or Kind.IfStatement or Kind.LabeledStatement or Kind.ReturnStatement or
        Kind.SwitchStatement or Kind.ThrowStatement or Kind.TryStatement or Kind.VariableStatement or Kind.WhileStatement or
        Kind.WithStatement or Kind.NotEmittedStatement;

    private static bool IsStatement(Node node) =>
        IsStatementKindButNotDeclarationKind(node.Kind) || IsDeclarationStatementKind(node.Kind) || IsBlockStatement(node);

    private static bool IsBlockStatement(Node node)
    {
        if (node.Kind != Kind.Block)
            return false;
        if (node.Parent?.Kind is Kind.TryStatement or Kind.CatchClause)
            return false;
        return !(node.Parent is { } parent && IsFunctionLike(parent) && parent.Body() == node);
    }

    internal static bool IsAssertionExpression(Node node) => node.Kind is Kind.TypeAssertionExpression or Kind.AsExpression;

    internal static Node SkipTypeParentheses(Node node)
    {
        while (node.Kind == Kind.ParenthesizedType)
            node = node.Type()!;
        return node;
    }

    internal static Node? WalkUpParenthesizedTypes(Node? node)
    {
        while (node is not null && node.Kind == Kind.ParenthesizedType)
            node = node.Parent;
        return node;
    }

    internal static Node WalkUpBindingElementsAndPatterns(Node binding)
    {
        var node = binding.Parent!;
        while (node.Parent!.Kind == Kind.BindingElement)
            node = node.Parent.Parent!;
        return node.Parent;
    }

    internal static string GetPropertyNameForPropertyNameNode(Node name)
    {
        switch (name.Kind)
        {
            case Kind.Identifier:
            case Kind.PrivateIdentifier:
            case Kind.StringLiteral:
            case Kind.NoSubstitutionTemplateLiteral:
            case Kind.NumericLiteral:
            case Kind.BigIntLiteral:
            case Kind.JsxNamespacedName:
                return name.Text;
            case Kind.ComputedPropertyName:
                var nameExpression = name.Expression()!;
                if (IsStringOrNumericLiteralLike(nameExpression))
                    return nameExpression.Text;
                if (IsSignedNumericLiteral(nameExpression))
                {
                    var text = nameExpression.Expression()!.Text;
                    return nameExpression.OperatorKind == Kind.MinusToken ? "-" + text : text;
                }
                return InternalSymbolName.Missing;
        }
        throw new InvalidOperationException("Unhandled case in getPropertyNameForPropertyNameNode");
    }

    internal static IReadOnlyList<Node> GetExtendsHeritageClauseElements(Node node) =>
        node.HeritageClausesList?.Where(static c => c.OperatorKind == Kind.ExtendsKeyword).SelectMany(static c => c.TypesList ?? []).ToList() ?? [];

    internal static bool IsPropertyName(Node node) =>
        node.Kind is Kind.Identifier or Kind.PrivateIdentifier or Kind.StringLiteral or Kind.NumericLiteral or Kind.ComputedPropertyName;

    internal static bool HasQuestionToken(Node node) =>
        node.QuestionTokenSlot?.Kind == Kind.QuestionToken || node.PostfixTokenSlot?.Kind == Kind.QuestionToken;

    internal static Node GetFirstIdentifier(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return node.Kind switch
        {
            Kind.Identifier => node,
            Kind.QualifiedName => GetFirstIdentifier(node.LeftSlot!),
            Kind.PropertyAccessExpression => GetFirstIdentifier(node.Expression()!),
            _ => throw new InvalidOperationException("Unhandled case in GetFirstIdentifier"),
        };
    }

    internal static Node SkipOuterExpressions(Node node, OuterExpressionKinds kinds)
    {
        while (true)
        {
            var next = node.Kind switch
            {
                Kind.ParenthesizedExpression when (kinds & OuterExpressionKinds.Parentheses) != 0 => node.Expression(),
                Kind.TypeAssertionExpression or Kind.AsExpression when (kinds & OuterExpressionKinds.TypeAssertions) != 0 => node.Expression(),
                Kind.SatisfiesExpression when (kinds & OuterExpressionKinds.Satisfies) != 0 => node.Expression(),
                Kind.NonNullExpression when (kinds & OuterExpressionKinds.NonNullAssertions) != 0 => node.Expression(),
                _ => null,
            };
            if (next is null)
                return node;
            node = next;
        }
    }

    internal static bool IsLiteralExpressionKind(Kind kind) =>
        kind is Kind.NumericLiteral or Kind.BigIntLiteral or Kind.StringLiteral or Kind.RegularExpressionLiteral or Kind.NoSubstitutionTemplateLiteral;

    internal static bool IsExpressionKind(Kind kind) => kind switch
    {
        Kind.ConditionalExpression or Kind.YieldExpression or Kind.ArrowFunction or Kind.BinaryExpression or Kind.SpreadElement or
        Kind.AsExpression or Kind.OmittedExpression or Kind.PartiallyEmittedExpression or Kind.SatisfiesExpression or
        Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression or Kind.DeleteExpression or Kind.TypeOfExpression or Kind.VoidExpression or
        Kind.AwaitExpression or Kind.TypeAssertionExpression => true,
        _ => IsLeftHandSideExpressionKind(kind),
    };
}
