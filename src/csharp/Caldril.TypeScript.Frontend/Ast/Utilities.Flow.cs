// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/ast/utilities.go,
// tsc/internal/ast/ast.go and tsc/internal/ast/ast_generated.go: the predicates the binder's
// control flow half calls (NodeIsMissing, NodeIsPresent, IsAssignmentOperator,
// IsLogicalOrCoalescingAssignmentOperator, IsLogicalBinaryOperator,
// IsLogicalOrCoalescingBinaryOperator, IsLogicalOrCoalescingBinaryExpression,
// IsLogicalOrCoalescingAssignmentExpression, IsLogicalExpression, IsAssignmentExpression,
// IsDestructuringAssignment, IsAssignmentTarget, GetAssignmentTarget, IsOptionalChainRoot,
// IsOutermostOptionalChain, IsExpressionOfOptionalChainRoot, isLeftHandSideExpressionKind,
// IsLeftHandSideExpression, IsDottedName, IsPushOrUnshiftIdentifier, IsBooleanLiteral,
// IsAccessExpression, IsForInOrOfStatement, IsPotentiallyExecutableNode,
// Node.CanHaveStatements, IsFunctionOrModuleBlock, and the kind predicates they use).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#; SkipPartiallyEmittedExpressions is the identity (the AST has
// no transformer nodes).

namespace Caldril.TypeScript.Frontend.Ast;

internal static partial class Utilities
{
    public static bool IsBlock(Node? node) => node?.Kind == Kind.Block;
    public static bool IsVariableStatement(Node? node) => node?.Kind == Kind.VariableStatement;
    public static bool IsEnumDeclaration(Node? node) => node?.Kind == Kind.EnumDeclaration;
    public static bool IsPrefixUnaryExpression(Node? node) => node?.Kind == Kind.PrefixUnaryExpression;
    public static bool IsTypeOfExpression(Node? node) => node?.Kind == Kind.TypeOfExpression;
    public static bool IsNonNullExpression(Node? node) => node?.Kind == Kind.NonNullExpression;

    public static bool IsForInOrOfStatement(Node? node) => node is not null && node.Kind is Kind.ForInStatement or Kind.ForOfStatement;

    public static bool IsAccessExpression(Node node) => node.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression;

    public static bool IsBooleanLiteral(Node node) => node.Kind is Kind.TrueKeyword or Kind.FalseKeyword;

    // Determines if a node is missing (either `nil` or empty)
    public static bool NodeIsMissing(Node? node) =>
        node is null || node.Pos == node.End && node.Pos >= 0 && node.Kind != Kind.EndOfFile;

    // Determines if a node is present
    public static bool NodeIsPresent(Node? node) => !NodeIsMissing(node);

    public static bool IsAssignmentOperator(Kind kind) => kind is
        Kind.EqualsToken or Kind.PlusEqualsToken or Kind.MinusEqualsToken or Kind.AsteriskAsteriskEqualsToken or
        Kind.AsteriskEqualsToken or Kind.SlashEqualsToken or Kind.PercentEqualsToken or Kind.AmpersandEqualsToken or
        Kind.BarEqualsToken or Kind.CaretEqualsToken or Kind.LessThanLessThanEqualsToken or
        Kind.GreaterThanGreaterThanGreaterThanEqualsToken or Kind.GreaterThanGreaterThanEqualsToken or
        Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken or Kind.QuestionQuestionEqualsToken;

    public static bool IsLogicalOrCoalescingAssignmentOperator(Kind kind) =>
        kind is Kind.AmpersandAmpersandEqualsToken or Kind.BarBarEqualsToken or Kind.QuestionQuestionEqualsToken;

    public static bool IsLogicalBinaryOperator(Kind token) => token is Kind.BarBarToken or Kind.AmpersandAmpersandToken;

    public static bool IsLogicalOrCoalescingBinaryOperator(Kind token) => IsLogicalBinaryOperator(token) || token == Kind.QuestionQuestionToken;

    public static bool IsLogicalOrCoalescingBinaryExpression(Node expr) =>
        IsBinaryExpression(expr) && IsLogicalOrCoalescingBinaryOperator(expr.OperatorTokenSlot!.Kind);

    public static bool IsLogicalOrCoalescingAssignmentExpression(Node expr) =>
        IsBinaryExpression(expr) && IsLogicalOrCoalescingAssignmentOperator(expr.OperatorTokenSlot!.Kind);

    public static bool IsLogicalExpression(Node node)
    {
        while (true)
        {
            if (node.Kind == Kind.ParenthesizedExpression)
                node = node.Expression()!;
            else if (node.Kind == Kind.PrefixUnaryExpression && node.OperatorKind == Kind.ExclamationToken)
                node = node.Expression()!;   // operand
            else
                return IsLogicalOrCoalescingBinaryExpression(node);
        }
    }

    public static bool IsAssignmentExpression(Node node, bool excludeCompoundAssignment)
    {
        if (node.Kind == Kind.BinaryExpression)
        {
            var operatorKind = node.OperatorTokenSlot!.Kind;
            return (operatorKind == Kind.EqualsToken || !excludeCompoundAssignment && IsAssignmentOperator(operatorKind)) &&
                IsLeftHandSideExpression(node.LeftSlot!);
        }
        return false;
    }

    public static bool IsDestructuringAssignment(Node node)
    {
        if (IsAssignmentExpression(node, excludeCompoundAssignment: true))
        {
            var kind = node.LeftSlot!.Kind;
            return kind is Kind.ObjectLiteralExpression or Kind.ArrayLiteralExpression;
        }
        return false;
    }

    // A node is an assignment target if it is on the left hand side of an '=' token, if it is parented by a property
    // assignment in an object literal that is an assignment target, or if it is parented by an array literal that is
    // an assignment target. Examples include 'a = xxx', '{ p: a } = xxx', '[{ a }] = xxx'.
    // (Note that `p` is not a target in the above examples, only `a`.)
    public static bool IsAssignmentTarget(Node node) => GetAssignmentTarget(node) is not null;

    // Returns the BinaryExpression, PrefixUnaryExpression, PostfixUnaryExpression, or ForInOrOfStatement that references
    // the given node as an assignment target
    public static Node? GetAssignmentTarget(Node node)
    {
        while (true)
        {
            var parent = node.Parent!;
            switch (parent.Kind)
            {
                case Kind.BinaryExpression:
                    return IsAssignmentOperator(parent.OperatorTokenSlot!.Kind) && parent.LeftSlot == node ? parent : null;
                case Kind.PrefixUnaryExpression:
                case Kind.PostfixUnaryExpression:
                    return parent.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken ? parent : null;
                case Kind.ForInStatement:
                case Kind.ForOfStatement:
                    return parent.Initializer() == node ? parent : null;
                case Kind.ParenthesizedExpression:
                case Kind.ArrayLiteralExpression:
                case Kind.SpreadElement:
                case Kind.NonNullExpression:
                    node = parent;
                    break;
                case Kind.SpreadAssignment:
                    node = parent.Parent!;
                    break;
                case Kind.ShorthandPropertyAssignment:
                    if (parent.Name() != node)
                        return null;
                    node = parent.Parent!;
                    break;
                case Kind.PropertyAssignment:
                    if (parent.Name() == node)
                        return null;
                    node = parent.Parent!;
                    break;
                default:
                    return null;
            }
        }
    }

    // Determines if node is the root expression of an OptionalChain
    public static bool IsOptionalChainRoot(Node? node) =>
        node is not null && IsOptionalChain(node) && !IsNonNullExpression(node) && node.QuestionDotToken() is not null;

    // Determines whether a node is the outermost `OptionalChain` in an ECMAScript `OptionalExpression`:
    //
    //  1. For `a?.b.c`, the outermost chain is `a?.b.c` (`c` is the end of the chain starting at `a?.`)
    //  2. For `a?.b!`, the outermost chain is `a?.b` (`b` is the end of the chain starting at `a?.`)
    //  3. For `(a?.b.c).d`, the outermost chain is `a?.b.c` (`c` is the end of the chain starting at `a?.` since parens end the chain)
    //  4. For `a?.b.c?.d`, both `a?.b.c` and `a?.b.c?.d` are outermost (`c` is the end of the chain starting at `a?.`, and `d` is
    //     the end of the chain starting at `c?.`)
    //  5. For `a?.(b?.c).d`, both `b?.c` and `a?.(b?.c)d` are outermost (`c` is the end of the chain starting at `b`, and `d` is
    //     the end of the chain starting at `a?.`)
    public static bool IsOutermostOptionalChain(Node node)
    {
        var parent = node.Parent!;
        return !IsOptionalChain(parent) || // cases 1, 2, and 3
            IsOptionalChainRoot(parent) || // case 4
            node != parent.Expression(); // case 5
    }

    // Determines whether a node is the expression preceding an optional chain (i.e. `a` in `a?.b`).
    public static bool IsExpressionOfOptionalChainRoot(Node node) =>
        IsOptionalChainRoot(node.Parent) && node.Parent!.Expression() == node;

    private static bool IsLeftHandSideExpressionKind(Kind kind) => kind is
        Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.NewExpression or Kind.CallExpression or
        Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxFragment or Kind.TaggedTemplateExpression or
        Kind.ArrayLiteralExpression or Kind.ParenthesizedExpression or Kind.ObjectLiteralExpression or Kind.ClassExpression or
        Kind.FunctionExpression or Kind.Identifier or Kind.PrivateIdentifier or Kind.RegularExpressionLiteral or
        Kind.NumericLiteral or Kind.BigIntLiteral or Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or
        Kind.TemplateExpression or Kind.FalseKeyword or Kind.NullKeyword or Kind.ThisKeyword or Kind.TrueKeyword or
        Kind.SuperKeyword or Kind.NonNullExpression or Kind.ExpressionWithTypeArguments or Kind.MetaProperty or
        Kind.ImportKeyword;

    // Determines whether a node is a LeftHandSideExpression based only on its kind.
    public static bool IsLeftHandSideExpression(Node node) => IsLeftHandSideExpressionKind(node.Kind);

    public static bool IsDottedName(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        return node.Kind switch
        {
            Kind.Identifier or Kind.ThisKeyword or Kind.SuperKeyword or Kind.MetaProperty => true,
            Kind.PropertyAccessExpression or Kind.ParenthesizedExpression => IsDottedName(node.Expression()!),
            _ => false,
        };
    }

    public static bool IsPushOrUnshiftIdentifier(Node node) => node.Text is "push" or "unshift";

    // Returns true for nodes that are considered executable for the purposes of unreachable code detection.
    public static bool IsPotentiallyExecutableNode(Node node)
    {
        if (Kind.FirstStatement <= node.Kind && node.Kind <= Kind.LastStatement)
        {
            if (IsVariableStatement(node))
            {
                var declarationList = node.DeclarationListSlot!;
                if ((GetCombinedNodeFlags(declarationList) & NodeFlags.BlockScoped) != 0)
                    return true;
                return (declarationList.DeclarationsList ?? []).Any(static d => d.Initializer() is not null);
            }
            return true;
        }
        return IsClassDeclaration(node) || IsEnumDeclaration(node) || IsModuleDeclaration(node);
    }

    // Node.CanHaveStatements.
    public static bool CanHaveStatements(Node node) =>
        node.Kind is Kind.SourceFile or Kind.Block or Kind.ModuleBlock or Kind.CaseClause or Kind.DefaultClause;

    public static bool IsFunctionOrModuleBlock(Node node) =>
        IsSourceFile(node) || IsModuleBlock(node) || IsBlock(node) && IsFunctionLike(node.Parent);
}
