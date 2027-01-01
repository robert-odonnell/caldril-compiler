// Ported from microsoft/TypeScript (revision 502a981): tsc/internal/ast/functionflags.go
// (FunctionFlags, GetFunctionFlags); tsc/internal/ast/utilities.go (IsAssignmentExpression,
// IsAssignmentTarget, GetAssignmentTarget, IsOptionalChainRoot, IsOutermostOptionalChain,
// IsExpressionOfOptionalChainRoot, IsAccessExpression, WalkUpParenthesizedExpressions,
// IsNodeDescendantOf, ForEachReturnStatement, IsLiteralComputedPropertyDeclarationName,
// IsThisParameter, TryGetClassImplementingOrExtendingHeritageClauseElement, IsThisInTypeQuery,
// GetThisParameter, IsTypeDeclaration, IsTypeDeclarationName, GetContainingFunction,
// IsAssignmentOperator, IsLogicalOrCoalescingAssignmentOperator, IsLeftHandSideExpression);
// tsc/internal/ast/ast.go (IsWriteOnlyAccess, IsWriteAccess, accessKind, reverseAccessKind);
// tsc/internal/checker/utilities.go (getAssignmentTargetKind, isInCompoundLikeAssignment,
// isCompoundLikeAssignment, isShiftOperatorOrHigher, forEachYieldExpression,
// isInRightSideOfImportOrExportAssignment); tsc/internal/checker/checker.go
// (getOptionalExpressionType, propagateOptionalTypeMarker, isSpreadArgument).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#, as private members of the checker so that they cannot collide
// with the AST's own utilities.

using System.Globalization;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

[Flags]
internal enum FunctionFlags : uint
{
    Normal = 0,
    Generator = 1 << 0,
    Async = 1 << 1,
    Invalid = 1 << 2,
    AsyncGenerator = Async | Generator,
}

internal enum AccessKind
{
    Read,
    Write,
    ReadWrite,
}

internal sealed partial class Checker
{
    internal static FunctionFlags GetFunctionFlags(Node? node)
    {
        if (node is null || !IsFunctionLikeKind(node.Kind) && node.Kind != Kind.ModuleDeclaration)
            return FunctionFlags.Invalid;
        var flags = FunctionFlags.Normal;
        switch (node.Kind)
        {
            case Kind.FunctionDeclaration:
            case Kind.FunctionExpression:
            case Kind.MethodDeclaration:
                if (node.AsteriskTokenSlot is not null)
                    flags |= FunctionFlags.Generator;
                if (HasSyntacticModifier(node, ModifierFlags.Async))
                    flags |= FunctionFlags.Async;
                break;
            case Kind.ArrowFunction:
                if (HasSyntacticModifier(node, ModifierFlags.Async))
                    flags |= FunctionFlags.Async;
                break;
        }
        if (node.Body() is null)
            flags |= FunctionFlags.Invalid;
        return flags;
    }

    // core.FirstOrNil
    internal static T? FirstOrNil<T>(IReadOnlyList<T> list) where T : class => list.Count > 0 ? list[0] : null;

    internal static Node? GetContainingFunction(Node node) => FindAncestor(node.Parent, IsFunctionLike);

    private static bool IsAssignmentOperatorKind(Kind kind) => kind >= Kind.FirstAssignment && kind <= Kind.LastAssignment;

    private static bool IsLogicalOrCoalescingAssignmentOperator(Kind kind) =>
        kind is Kind.BarBarEqualsToken or Kind.AmpersandAmpersandEqualsToken or Kind.QuestionQuestionEqualsToken;

    private static bool IsLeftHandSideExpressionKind(Kind kind) => kind switch
    {
        Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.NewExpression or Kind.CallExpression or
        Kind.TaggedTemplateExpression or Kind.ArrayLiteralExpression or Kind.ParenthesizedExpression or
        Kind.ObjectLiteralExpression or Kind.ClassExpression or Kind.FunctionExpression or Kind.Identifier or
        Kind.PrivateIdentifier or Kind.RegularExpressionLiteral or Kind.NumericLiteral or Kind.BigIntLiteral or
        Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral or Kind.TemplateExpression or Kind.FalseKeyword or
        Kind.NullKeyword or Kind.ThisKeyword or Kind.TrueKeyword or Kind.SuperKeyword or Kind.NonNullExpression or
        Kind.ExpressionWithTypeArguments or Kind.MetaProperty or Kind.ImportKeyword or Kind.MissingDeclaration => true,
        _ => false,
    };

    internal static bool IsAssignmentExpression(Node node, bool excludeCompoundAssignment) =>
        node.Kind == Kind.BinaryExpression &&
        (node.OperatorTokenSlot!.Kind == Kind.EqualsToken || !excludeCompoundAssignment && IsAssignmentOperatorKind(node.OperatorTokenSlot.Kind)) &&
        IsLeftHandSideExpressionKind(node.LeftSlot!.Kind);

    internal static bool IsAssignmentTarget(Node node) => GetAssignmentTarget(node) is not null;

    internal static Node? GetAssignmentTarget(Node node)
    {
        while (true)
        {
            var parent = node.Parent;
            if (parent is null)
                return null;
            switch (parent.Kind)
            {
                case Kind.BinaryExpression:
                    return IsAssignmentOperatorKind(parent.OperatorTokenSlot!.Kind) && parent.LeftSlot == node ? parent : null;
                case Kind.PrefixUnaryExpression:
                case Kind.PostfixUnaryExpression:
                    return parent.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken ? parent : null;
                case Kind.ForInStatement:
                case Kind.ForOfStatement:
                    return parent.InitializerSlot == node ? parent : null;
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

    internal static AssignmentKind GetAssignmentTargetKind(Node node)
    {
        var target = GetAssignmentTarget(node);
        if (target is null)
            return AssignmentKind.None;
        switch (target.Kind)
        {
            case Kind.BinaryExpression:
                var binaryOperator = target.OperatorTokenSlot!.Kind;
                return binaryOperator == Kind.EqualsToken || IsLogicalOrCoalescingAssignmentOperator(binaryOperator) ? AssignmentKind.Definite : AssignmentKind.Compound;
            case Kind.PrefixUnaryExpression:
            case Kind.PostfixUnaryExpression:
                return AssignmentKind.Compound;
            case Kind.ForInStatement:
            case Kind.ForOfStatement:
                return AssignmentKind.Definite;
        }
        throw new InvalidOperationException("Unhandled case in getAssignmentTargetKind");
    }

    private static bool IsInCompoundLikeAssignment(Node node)
    {
        var target = GetAssignmentTarget(node);
        return target is not null && IsAssignmentExpression(target, true) && IsCompoundLikeAssignment(target);
    }

    private static bool IsCompoundLikeAssignment(Node assignment)
    {
        var right = SkipParentheses(assignment.RightSlot!);
        return right.Kind == Kind.BinaryExpression && IsShiftOperatorOrHigher(right.OperatorTokenSlot!.Kind);
    }

    private static bool IsShiftOperatorOrHigher(Kind kind) => kind is Kind.LessThanLessThanToken or Kind.GreaterThanGreaterThanToken or
        Kind.GreaterThanGreaterThanGreaterThanToken or Kind.PlusToken or Kind.MinusToken or Kind.AsteriskToken or Kind.SlashToken or
        Kind.PercentToken or Kind.AsteriskAsteriskToken;

    internal static bool IsWriteOnlyAccess(Node node) => GetAccessKind(node) == AccessKind.Write;

    internal static bool IsWriteAccess(Node node) => GetAccessKind(node) != AccessKind.Read;

    private static AccessKind GetAccessKind(Node node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parent = node.Parent;
        if (parent is null)
            return AccessKind.Read;
        switch (parent.Kind)
        {
            case Kind.ParenthesizedExpression:
                return GetAccessKind(parent);
            case Kind.PrefixUnaryExpression:
            case Kind.PostfixUnaryExpression:
                return parent.OperatorKind is Kind.PlusPlusToken or Kind.MinusMinusToken ? AccessKind.ReadWrite : AccessKind.Read;
            case Kind.BinaryExpression:
                if (parent.LeftSlot == node)
                {
                    var op = parent.OperatorTokenSlot!.Kind;
                    if (IsAssignmentOperatorKind(op))
                        return op == Kind.EqualsToken ? AccessKind.Write : AccessKind.ReadWrite;
                }
                return AccessKind.Read;
            case Kind.PropertyAccessExpression:
                return parent.Name() != node ? AccessKind.Read : GetAccessKind(parent);
            case Kind.PropertyAssignment:
            {
                var parentAccess = GetAccessKind(parent.Parent!);
                return node == parent.Name() ? ReverseAccessKind(parentAccess) : parentAccess;
            }
            case Kind.ShorthandPropertyAssignment:
                return node == parent.ObjectAssignmentInitializerSlot ? AccessKind.Read : GetAccessKind(parent.Parent!);
            case Kind.ArrayLiteralExpression:
                return GetAccessKind(parent);
            case Kind.ForInStatement:
            case Kind.ForOfStatement:
                return node == parent.InitializerSlot ? AccessKind.Write : AccessKind.Read;
            default:
                return AccessKind.Read;
        }
    }

    private static AccessKind ReverseAccessKind(AccessKind a) => a switch
    {
        AccessKind.Read => AccessKind.Write,
        AccessKind.Write => AccessKind.Read,
        _ => AccessKind.ReadWrite,
    };

    internal static bool IsOptionalChainRoot(Node node) =>
        IsOptionalChain(node) && node.Kind != Kind.NonNullExpression && node.QuestionDotToken() is not null;

    internal static bool IsOutermostOptionalChain(Node node)
    {
        var parent = node.Parent!;
        return !IsOptionalChain(parent) || IsOptionalChainRoot(parent) || node != parent.Expression();
    }

    internal static bool IsExpressionOfOptionalChainRoot(Node node) =>
        node.Parent is { } parent && IsOptionalChainRoot(parent) && parent.Expression() == node;

    internal Type GetOptionalExpressionType(Type exprType, Node expression)
    {
        if (IsExpressionOfOptionalChainRoot(expression))
            return GetNonNullableType(exprType);
        if (IsOptionalChain(expression))
            return RemoveOptionalTypeMarker(exprType);
        return exprType;
    }

    internal Type PropagateOptionalTypeMarker(Type t, Node node, bool wasOptional)
    {
        if (wasOptional)
            return IsOutermostOptionalChain(node) ? GetOptionalType(t, false) : AddOptionalTypeMarker(t);
        return t;
    }

    internal static bool IsAccessExpression(Node node) => node.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression;

    internal static Node WalkUpParenthesizedExpressions(Node node)
    {
        while (node.Kind == Kind.ParenthesizedExpression && node.Parent is not null)
            node = node.Parent;
        return node;
    }

    internal static bool ForEachReturnStatement(Node body, Func<Node, bool> visitor)
    {
        bool Traverse(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node.Kind)
            {
                case Kind.ReturnStatement:
                    return visitor(node);
                case Kind.CaseBlock:
                case Kind.Block:
                case Kind.IfStatement:
                case Kind.DoStatement:
                case Kind.WhileStatement:
                case Kind.ForStatement:
                case Kind.ForInStatement:
                case Kind.ForOfStatement:
                case Kind.WithStatement:
                case Kind.SwitchStatement:
                case Kind.CaseClause:
                case Kind.DefaultClause:
                case Kind.LabeledStatement:
                case Kind.TryStatement:
                case Kind.CatchClause:
                    foreach (var child in node.Children)
                    {
                        if (Traverse(child))
                            return true;
                    }
                    return false;
            }
            return false;
        }
        return Traverse(body);
    }

    internal static void ForEachReturnStatement(Node body, Action<Node> visitor) =>
        ForEachReturnStatement(body, statement =>
        {
            visitor(statement);
            return false;
        });

    internal static void ForEachYieldExpression(Node body, Action<Node> visitor) =>
        ForEachYieldExpression(body, expression =>
        {
            visitor(expression);
            return false;
        });

    internal static bool ForEachYieldExpression(Node body, Func<Node, bool> visitor)
    {
        bool Traverse(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node.Kind)
            {
                case Kind.YieldExpression:
                    if (visitor(node))
                        return true;
                    return node.Expression() is { } operand && Traverse(operand);
                case Kind.EnumDeclaration:
                case Kind.InterfaceDeclaration:
                case Kind.ModuleDeclaration:
                case Kind.TypeAliasDeclaration:
                    return false;
            }
            if (IsFunctionLike(node))
            {
                if (node.Name() is { Kind: Kind.ComputedPropertyName } name)
                    return Traverse(name.Expression()!);
            }
            else if (!IsPartOfTypeNode(node))
            {
                foreach (var child in node.Children)
                {
                    if (Traverse(child))
                        return true;
                }
            }
            return false;
        }
        return Traverse(body);
    }

    private static bool IsLiteralComputedPropertyDeclarationName(Node node) =>
        IsStringOrNumericLiteralLike(node) && node.Parent?.Kind == Kind.ComputedPropertyName && node.Parent.Parent is { } p && IsDeclaration(p);

    internal static bool IsThisIdentifier(Node? node) => node is not null && node.Kind == Kind.Identifier && node.Text == "this";

    internal static bool IsThisParameter(Node node) => node.Kind == Kind.Parameter && IsThisIdentifier(node.Name());

    internal static Node? GetThisParameter(Node signature)
    {
        var parameters = signature.Parameters();
        return parameters.Count != 0 && IsThisParameter(parameters[0]) ? parameters[0] : null;
    }

    private static (Node? Class, bool IsImplements) TryGetClassImplementingOrExtendingHeritageClauseElement(Node node)
    {
        if (node.Kind is Kind.ExpressionWithTypeArguments or Kind.TypeReference && node.Parent is { } parent && IsHeritageClause(parent) && parent.Parent is { } grand && IsClassLike(grand))
            return (grand, parent.OperatorKind == Kind.ImplementsKeyword);
        return (null, false);
    }

    private static bool IsThisInTypeQuery(Node node)
    {
        if (!IsThisIdentifier(node) && node.Kind != Kind.ThisKeyword)
            return false;
        while (node.Parent?.Kind == Kind.QualifiedName && node.Parent.LeftSlot == node)
            node = node.Parent;
        return node.Parent?.Kind == Kind.TypeQuery;
    }

    private static bool IsTypeDeclaration(Node node) => node.Kind switch
    {
        Kind.TypeParameter or Kind.ClassDeclaration or Kind.InterfaceDeclaration or Kind.TypeAliasDeclaration or
        Kind.JSTypeAliasDeclaration or Kind.EnumDeclaration => true,
        Kind.ImportClause => node.IsTypeOnly && node.Name() is not null,
        Kind.ImportSpecifier or Kind.ExportSpecifier => node.Parent?.Parent?.IsTypeOnly ?? false,
        _ => false,
    };

    private static bool IsTypeDeclarationName(Node name) =>
        name.Kind == Kind.Identifier && name.Parent is { } parent && IsTypeDeclaration(parent) && GetNameOfDeclaration(parent) == name;

    private static bool IsInRightSideOfImportOrExportAssignment(Node node)
    {
        while (node.Parent?.Kind == Kind.QualifiedName)
            node = node.Parent;
        var p = node.Parent;
        return p is not null && (p.Kind == Kind.ImportEqualsDeclaration && p.ModuleSpecifierSlot == node || p.Kind == Kind.ExportAssignment && p.Expression() == node);
    }

    internal bool IsSpreadArgument(Node arg) =>
        arg.Kind == Kind.SpreadElement || arg.Kind == Kind.SyntheticExpression && syntheticExpressions.TryGetValue(arg, out var synthetic) && synthetic.IsSpread;

    // ---- source text -------------------------------------------------------------------------------------

    internal static int SkipTriviaAt(string text, int pos)
    {
        while (pos < text.Length)
        {
            var ch = text[pos];
            if (ch is ' ' or '\t' or '\n' or '\r' or '\v' or '\f' or '\u0085' or '\u00A0' or '\uFEFF' or '\u2028' or '\u2029' ||
                ch > 127 && CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.SpaceSeparator)
            {
                pos++;
                continue;
            }
            if (ch == '/' && pos + 1 < text.Length)
            {
                if (text[pos + 1] == '/')
                {
                    pos += 2;
                    while (pos < text.Length && text[pos] is not ('\n' or '\r' or '\u2028' or '\u2029'))
                        pos++;
                    continue;
                }
                if (text[pos + 1] == '*')
                {
                    var end = text.IndexOf("*/", pos + 2, StringComparison.Ordinal);
                    pos = end < 0 ? text.Length : end + 2;
                    continue;
                }
            }
            break;
        }
        return pos;
    }

    private static List<string> GetTemplateLiteralTypeTexts(Node node, List<Node> spans) =>
        [node.Children[0].Text, .. spans.Select(static span => span.Children[^1].Text)];

    private static IReadOnlyList<Node> GetTemplateSpans(Node node) =>
        [.. node.Children.Where(static child => child.Kind == Kind.TemplateSpan)];

    private static string GetTemplateHeadText(Node node) => node.Children[0].Text;

    private static string GetTemplateSpanLiteralText(Node span) => span.Children[^1].Text;
}
