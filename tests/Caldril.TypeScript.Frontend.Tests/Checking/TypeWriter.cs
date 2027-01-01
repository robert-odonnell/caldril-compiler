// Ported in part from microsoft/TypeScript (revision 502a981):
//   tsc/internal/testutil/tsbaseline/type_symbol_baseline.go: visitNode, forEachASTNode and the
//     type half of writeTypeOrSymbol (which nodes get a line, the `any` rule, the type alias
//     re-print), isImportStatementName, isExportStatementName;
//   tsc/internal/ast/utilities.go: GetMeaningFromDeclaration, IsLabelName,
//     IsLabelOfLabeledStatement, IsJumpStatementTarget, IsPropertyAccessOrQualifiedName.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: translated to C#. Nodes upstream marks Reparsed (JSDoc) do not occur, so the walk
// is the plain preorder of SymbolLocator.Preorder. Both the native and text comparisons use this walk.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Tests.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

// One `>text : type` line of a .types baseline, with its 0-based code line.
// AutoTyped: the node is a reference to a variable declared without a type annotation and
// without an initializer that fixes its type (`let x;`, `let x = null`, `let x = []`), whose
// type upstream gets from control flow analysis.
internal sealed record TypeRecord(int Line, string SourceText, string Type, Node? Node, Caldril.TypeScript.Frontend.Checking.Type? CheckerType, bool AutoTyped = false);

internal static class TypeWriter
{
    [Flags]
    private enum SemanticMeaning
    {
        None = 0,
        Value = 1 << 0,
        Type = 1 << 1,
        Namespace = 1 << 2,
        All = Value | Type | Namespace,
    }

    // visitNode: the nodes that get a line, in preorder.
    public static IEnumerable<Node> Nodes(SourceFile file, bool symbols = false)
    {
        foreach (var n in SymbolLocator.Preorder(file))
        {
            if (n.Kind == Kind.Identifier || IsDeclarationName(n) || IsBaselineExpression(n) ||
                n.Kind == Kind.QualifiedName && (symbols || n.Parent?.Kind == Kind.QualifiedName) && Checker.IsNameOfHeritageClauseTypeReference(n))
                yield return n;
        }
    }

    // The baseline visits the contents of JSX expressions and attributes.
    // Their wrappers have no type or symbol line. Likewise the phase in
    // import.source() or import.defer() has no separate expression line.
    internal static bool IsBaselineExpression(Node node) => node.Kind switch
    {
        Kind.JsxExpression or Kind.JsxAttributes => false,
        Kind.MetaProperty when node.OperatorKind == Kind.ImportKeyword && node.Name()?.Text is "source" or "defer" &&
            node.Parent?.Kind == Kind.CallExpression && node.Parent.Expression() == node => false,
        Kind.StringLiteral when node.Parent?.Kind is Kind.JsxAttribute or Kind.ImportAttribute => false,
        _ => IsExpressionNode(node),
    };

    // writeTypeOrSymbol, the type walk. Null when the node gets no line.
    public static TypeRecord? Write(Checker checker, SourceFile file, Node node, bool hadErrorBaseline, Func<int, int> lineOf)
    {
        if (WriteType(checker, file, node, hadErrorBaseline) is not { } result)
            return null;
        var text = file.SourceText;
        var actualPos = Checker.SkipTriviaAt(text, node.Pos);
        var line = lineOf(actualPos);
        var sourceText = text[actualPos..Math.Max(actualPos, node.End)];
        return new TypeRecord(line, sourceText.Replace("\r\n", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal),
            result.Text, node, result.Type, Checker.IsTypeAny(result.Type) && IsAutoTyped(checker, node));
    }

    // The native comparison uses UTF-16 spans and avoids allocating source
    // substrings for each nested expression on the same line.
    internal static (Caldril.TypeScript.Frontend.Checking.Type Type, string Text)? WriteType(
        Checker checker, SourceFile file, Node node, bool hadErrorBaseline)
    {
        if (IsPartOfTypeNode(node) ||
            node.Kind == Kind.Identifier && (GetMeaningFromDeclaration(node.Parent!) & SemanticMeaning.Value) == 0 &&
            !(node.Parent!.Kind is Kind.TypeAliasDeclaration or Kind.JSTypeAliasDeclaration && node == node.Parent.Name()))
            return null;
        if (node.Kind == Kind.OmittedExpression)
            return null;
        Caldril.TypeScript.Frontend.Checking.Type? t = null;
        if (node.Parent is { } parent && IsExpressionWithTypeArgumentsInClassExtendsClause(parent))
            t = checker.GetTypeAtLocation(parent);
        if (t is null || Checker.IsTypeAny(t))
            t = checker.GetTypeAtLocation(node);
        string typeString;
        if (!hadErrorBaseline && Checker.IsTypeAny(t) && !IsBindingElement(node.Parent!) && node.Parent!.Kind is not (Kind.PropertyAccessExpression or Kind.QualifiedName) &&
            !IsLabelName(node) && !IsGlobalScopeAugmentation(node.Parent) && node.Parent.Kind != Kind.MetaProperty && !IsImportStatementName(node) && !IsExportStatementName(node) &&
            !IsIntrinsicJsxTag(file, node))
        {
            typeString = ((IntrinsicType)t).IntrinsicName;
        }
        else
        {
            const TypeFormatFlags typeFormatFlags = TypeFormatFlags.NoTruncation | TypeFormatFlags.AllowUniqueESSymbolType | TypeFormatFlags.GenerateNamesForShadowedTypeParams;
            // Upstream re-prints a type alias's name with InTypeAlias when the node built is an
            // Identifier equal to the name; the builder makes a TypeReference there, never an
            // Identifier, so the re-print does not happen and is not translated.
            typeString = checker.TypeToString(t, node.Parent, typeFormatFlags);
        }
        return (t, typeString);
    }

    private static bool IsIntrinsicJsxTag(SourceFile file, Node node)
    {
        if (node.Parent?.Kind is not (Kind.JsxOpeningElement or Kind.JsxClosingElement or Kind.JsxSelfClosingElement) ||
            node.Parent.Expression() != node)
            return false;
        var start = Checker.SkipTriviaAt(file.SourceText, node.Pos);
        var tag = file.SourceText.AsSpan(start, node.End - start);
        return !tag.IsEmpty && (tag[0] is >= 'a' and <= 'z' || tag.Contains('-'));
    }

    private static bool IsAutoTyped(Checker checker, Node node)
    {
        if (node.Kind != Kind.Identifier)
            return false;
        var declaration = checker.GetSymbolAtLocationOf(node)?.ValueDeclaration;
        if (declaration is not { Kind: Kind.VariableDeclaration } || declaration.Type() is not null || (declaration.Flags & NodeFlags.Ambient) != 0)
            return false;
        var initializer = declaration.Initializer();
        return initializer is null || initializer.Kind == Kind.NullKeyword || initializer is { Kind: Kind.Identifier, Text: "undefined" } ||
            initializer.Kind == Kind.ArrayLiteralExpression && (initializer.ElementsList?.Count ?? 0) == 0;
    }

    private static SemanticMeaning GetMeaningFromDeclaration(Node node)
    {
        switch (node.Kind)
        {
            case Kind.VariableDeclaration:
            case Kind.Parameter:
            case Kind.BindingElement:
            case Kind.PropertyDeclaration:
            case Kind.PropertySignature:
            case Kind.PropertyAssignment:
            case Kind.ShorthandPropertyAssignment:
            case Kind.MethodDeclaration:
            case Kind.MethodSignature:
            case Kind.Constructor:
            case Kind.GetAccessor:
            case Kind.SetAccessor:
            case Kind.FunctionDeclaration:
            case Kind.FunctionExpression:
            case Kind.ArrowFunction:
            case Kind.CatchClause:
            case Kind.JsxAttribute:
                return SemanticMeaning.Value;
            case Kind.TypeParameter:
            case Kind.InterfaceDeclaration:
            case Kind.TypeAliasDeclaration:
            case Kind.JSTypeAliasDeclaration:
            case Kind.TypeLiteral:
                return SemanticMeaning.Type;
            case Kind.EnumMember:
            case Kind.ClassDeclaration:
                return SemanticMeaning.Value | SemanticMeaning.Type;
            case Kind.ModuleDeclaration:
                return IsAmbientModule(node) || GetModuleInstanceState(node) == ModuleInstanceState.Instantiated
                    ? SemanticMeaning.Namespace | SemanticMeaning.Value : SemanticMeaning.Namespace;
            case Kind.SourceFile:
                return SemanticMeaning.Namespace | SemanticMeaning.Value;
        }
        return SemanticMeaning.All;
    }

    private static bool IsLabelName(Node node) =>
        node.Kind == Kind.Identifier && node.Parent is { } parent &&
        (parent.Kind == Kind.LabeledStatement && parent.LabelSlot == node || parent.Kind is Kind.BreakStatement or Kind.ContinueStatement && parent.LabelSlot == node);

    private static bool IsImportStatementName(Node node)
    {
        var parent = node.Parent!;
        return parent.Kind == Kind.ImportSpecifier && (node == parent.Name() || node == parent.PropertyName()) ||
            parent.Kind is Kind.ImportClause or Kind.ImportEqualsDeclaration && node == parent.Name();
    }

    private static bool IsExportStatementName(Node node)
    {
        var parent = node.Parent!;
        return parent.Kind == Kind.ExportAssignment && node == parent.Expression() ||
            parent.Kind == Kind.ExportSpecifier && (node == parent.Name() || node == parent.PropertyName());
    }
}
