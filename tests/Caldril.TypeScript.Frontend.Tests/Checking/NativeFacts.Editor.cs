// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/testutil/harnessutil/
// harnessutil.go (makeEditorRequests), checkorderfuzz.go (fuzzNodes) and
// tsc/internal/ls/{inlay_hints,hover}.go, pseudochecker/lookup.go (typeFromSingleReturnExpression)
// and checker/{nodebuilderimpl,pseudotypenodebuilder,nodecopy}.go (signature syntax reuse).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: issue the checker queries without an LSP server or rendering
// completion labels, documentation, or source maps.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Tests.Binding;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

internal static partial class NativeFacts
{
    internal static void QueryEditor(Checker checker, SourceFile file)
    {
        var nodes = SymbolLocator.Preorder(file).Where(static n =>
            n.Pos >= 0 && (n.Flags & NodeFlags.Reparsed) == 0 &&
            (n.Kind == Kind.Identifier || IsDeclarationName(n) || IsExpressionNode(n))).Reverse().ToArray();
        // One signature-help request per argument, including repeated
        // requests for the same invocation. Inner and later nodes go first.
        foreach (var node in nodes)
        {
            if (node.Parent is { Kind: Kind.CallExpression or Kind.NewExpression } call && call.Expression() != node)
            {
                var (_, candidates) = checker.GetResolvedSignatureForSignatureHelp(call);
                foreach (var signature in candidates)
                    _ = checker.SignatureToString(signature);
            }
        }
        QueryInlayHints(checker, file);
        foreach (var node in nodes)
            if (node.Kind == Kind.Identifier)
                QueryHover(checker, node);
    }

    private static void QueryInlayHints(Checker checker, SourceFile file)
    {
        var work = new Stack<Node>();
        work.Push(file);
        while (work.TryPop(out var node))
        {
            if (node.End == node.Pos || (node.Flags & NodeFlags.Reparsed) != 0 || IsTypeNode(node))
                continue;
            for (var i = node.Children.Count - 1; i >= 0; i--)
                work.Push(node.Children[i]);
            if (node.Kind is Kind.VariableDeclaration or Kind.PropertyDeclaration)
            {
                if (node.Initializer() is null && (node.Kind != Kind.PropertyDeclaration || Checker.IsTypeAny(checker.GetTypeAtLocation(node))) ||
                    IsBindingPattern(node.Name()) || node.Type() is not null || node.Kind == Kind.VariableDeclaration && !Hintable(node))
                    continue;
                _ = checker.TypeToString(checker.GetTypeAtLocation(node));
            }
            else if (node.Kind == Kind.EnumMember && node.Initializer() is null)
                _ = checker.GetEnumMemberValueOf(node);
            else if (node.Kind is Kind.CallExpression or Kind.NewExpression && node.ArgumentsList is { Count: > 0 } args)
            {
                var signature = checker.GetResolvedSignatureAt(node);
                foreach (var arg in args.Select(SkipParentheses))
                    if (arg.Kind == Kind.SpreadElement)
                        _ = checker.GetTypeAtLocation(arg.Expression()!);
                if (signature.HasRestParameter() && args.Count >= signature.Parameters.Count && signature.Parameters.Count != 0)
                    _ = checker.GetTypeOfSymbol(signature.Parameters[^1]);
            }
            else if (IsFunctionLikeDeclaration(node))
            {
                if (Checker.HasContextSensitiveParameters(node))
                {
                    var signature = checker.GetSignatureFromDeclarationOf(node);
                    foreach (var symbol in signature.Parameters)
                        if (symbol.ValueDeclaration is { Kind: Kind.Parameter } parameter && parameter.Type() is null && Hintable(parameter))
                            _ = checker.TypeToString(checker.GetTypeOfSymbol(symbol));
                }
                if (node.Type() is not null || node.Body() is null ||
                    node.Kind is not (Kind.ArrowFunction or Kind.FunctionExpression or Kind.FunctionDeclaration or Kind.MethodDeclaration or Kind.GetAccessor))
                    continue;
                if (node.Kind == Kind.ArrowFunction && node.Parameters() is [var first] &&
                    !file.SourceText.AsSpan(node.Pos, first.Pos - node.Pos).Contains('('))
                    continue;
                var function = checker.GetSignatureFromDeclarationOf(node);
                var result = checker.GetTypePredicateOfSignature(function)?.Type ?? checker.GetReturnTypeOfSignature(function);
                _ = checker.TypeToString(result);
            }
        }
    }

    private static bool Hintable(Node declaration)
    {
        if (declaration.Initializer() is not { } initializer ||
            declaration.Kind != Kind.Parameter && (GetCombinedNodeFlags(declaration) & NodeFlags.Constant) == 0)
            return true;
        var value = SkipParentheses(initializer);
        if (value.Kind is Kind.NewExpression or Kind.ObjectLiteralExpression or Kind.TrueKeyword or Kind.FalseKeyword or
            Kind.NullKeyword or Kind.TemplateExpression || Checker.IsAssertionExpression(value))
            return false;
        if (value is { Kind: Kind.Identifier, Text: "undefined" })
            return false;
        if (value.Kind == Kind.PrefixUnaryExpression)
            value = value.Expression()!;
        return !Checker.IsLiteralExpressionKind(value.Kind) && value is not { Kind: Kind.Identifier, Text: "Infinity" or "NaN" };
    }

    private static void QueryHover(Checker checker, Node node)
    {
        if (checker.GetSymbolAtLocationOf(node) is not { } symbol)
            return;
        _ = checker.SymbolToString(symbol);
        var parent = node.Parent!;
        var target = parent.Kind == Kind.PropertyAccessExpression && parent.Name() == node ? parent : node;
        var call = target.Parent is { Kind: Kind.CallExpression or Kind.NewExpression } invocation &&
            invocation.Expression() == target ? invocation : null;
        if ((symbol.Flags & (SymbolFlags.Method | SymbolFlags.Function)) != 0)
        {
            if (IsFunctionLike(parent) && parent.Name() == node)
                QueryHoverSignature(checker, checker.GetSignatureFromDeclarationOf(parent));
            else
            {
                var signatures = checker.GetSignaturesOfType(checker.GetTypeOfSymbol(symbol), SignatureKind.Call);
                if (call is not null && (signatures.Count > 1 || signatures is [{ TypeParameters.Count: > 0 }]))
                    QueryHoverSignature(checker, checker.GetResolvedSignatureAt(call));
                else
                    foreach (var signature in signatures)
                        QueryHoverSignature(checker, signature);
            }
        }
        if ((symbol.Flags & (SymbolFlags.Variable | SymbolFlags.Property | SymbolFlags.Accessor | SymbolFlags.EnumMember)) != 0)
        {
            if (call is not null)
                QueryHoverSignature(checker, checker.GetResolvedSignatureAt(call));
            else
                _ = checker.TypeToString(IsExpressionNode(target) ? checker.GetTypeOfExpressionAt(target) : checker.GetTypeOfSymbol(symbol));
        }
        if ((symbol.Flags & (SymbolFlags.Class | SymbolFlags.Interface | SymbolFlags.TypeAlias)) != 0)
            _ = checker.TypeToString(checker.GetDeclaredTypeOfSymbol(symbol));
        if ((symbol.Flags & SymbolFlags.TypeParameter) != 0)
        {
            if (parent.Kind == Kind.TypeReference)
                _ = checker.GetTypeAtLocation(parent);
            var type = checker.GetDeclaredTypeOfSymbol(symbol);
            if (checker.GetConstraintOfTypeParameter(type) is { } constraint)
                _ = checker.TypeToString(constraint);
            var declaration = symbol.Declarations?.FirstOrDefault(d => d.Kind == Kind.TypeParameter)?.Parent;
            if (declaration is not null && IsFunctionLike(declaration))
                QueryHoverSignature(checker, checker.GetSignatureFromDeclarationOf(declaration));
        }
    }

    private static void QueryHoverSignature(Checker checker, Signature signature)
    {
        _ = checker.SignatureToString(signature);
        // With an enclosing declaration, the hover node builder tries to
        // reuse the syntax of a single returned function. Copying its type
        // parameters calls trackExistingEntityName, which resolves their
        // names in the original scope. Ordinary type printing builds fresh
        // names and therefore does not make these queries.
        while (signature.Declaration is { } declaration && declaration.Type() is null &&
               Checker.GetFunctionFlags(declaration) == FunctionFlags.Normal && declaration.Body() is { } body)
        {
            Node? returned = null;
            if (IsBlock(body))
            {
                if (Checker.ForEachReturnStatement(body, statement =>
                    {
                        if (statement.Parent != body || returned is not null)
                            return true;
                        returned = statement.Expression();
                        return false;
                    }))
                    return;
            }
            else
                returned = body;
            if (returned is null || FindAncestor(returned.Parent, static n =>
                n.Kind is Kind.CallExpression or Kind.SatisfiesExpression or Kind.JsxElement or Kind.JsxExpression ||
                (n.Kind is Kind.VariableDeclaration or Kind.Parameter or Kind.PropertyDeclaration or Kind.PropertySignature ||
                    Checker.IsAssertionExpression(n)) && n.Type() is not null && !IsConstAssertion(n)) is not null)
                return;
            returned = SkipParentheses(returned);
            if (returned.Kind is not (Kind.FunctionExpression or Kind.ArrowFunction))
                return;
            // Limit reuse to the original, uninstantiated call signature.
            var target = checker.GetSingleCallSignature(checker.GetReturnTypeOfSignature(signature));
            if (target is null || target != checker.GetSignatureFromDeclarationOf(returned) ||
                checker.GetTypePredicateOfSignature(target) is not null && returned.Type()?.Kind != Kind.TypePredicate)
                return;
            foreach (var parameter in returned.TypeParameters())
                if (parameter.Name() is { Kind: Kind.Identifier } name)
                    _ = checker.ResolveEntityName(name, SymbolFlags.Type, ignoreErrors: true, dontResolveAlias: true, location: null);
            signature = target;
        }
    }
}
