// Ported in part from microsoft/TypeScript 502a981, tsc/internal/ast/utilities.go
// (IsCallLikeExpression) and checker/services.go (GetTypeArgumentsForResolvedSignature).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: project the queries into the same records as tscheck/facts.go.

using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

internal static partial class NativeFacts
{
    // tsc/internal/testutil/harnessutil/harnessutil.go queryNodes and
    // checkorderfuzz.go fuzzBasicQueryKinds. These are editor queries which
    // can force resolution before diagnostics, including at declaration names.
    internal static void QueryNodes(Checker checker, SourceFile file)
    {
        foreach (var node in SymbolLocator.Preorder(file).Reverse())
        {
            if (node.Kind != Kind.Identifier && !Utilities.IsDeclarationName(node) && !TypeWriter.IsBaselineExpression(node))
                continue;
            if (node.Kind != Kind.OmittedExpression)
            {
                _ = checker.TypeToString(checker.GetTypeAtLocation(node));
                if (IsExpression(node) && checker.GetContextualTypeOf(node) is { } context)
                    _ = checker.TypeToString(context);
            }
            if (checker.GetSymbolAtLocationOf(node) is { } symbol)
                _ = checker.SymbolToString(symbol);
            if (Checker.IsCallLikeExpression(node))
                _ = checker.SignatureToString(checker.GetResolvedSignatureAt(node));
        }

        static bool IsExpression(Node node) => Utilities.IsLeftHandSideExpression(node) || node.Kind is
            Kind.PrefixUnaryExpression or Kind.PostfixUnaryExpression or Kind.DeleteExpression or Kind.TypeOfExpression or
            Kind.VoidExpression or Kind.AwaitExpression or Kind.TypeAssertionExpression or Kind.ConditionalExpression or
            Kind.YieldExpression or Kind.ArrowFunction or Kind.BinaryExpression or Kind.SpreadElement or
            Kind.AsExpression or Kind.SatisfiesExpression;
    }

    // Each row identifies the exact occurrence, including trivia. In particular
    // a call and its callee can start at the same position and have different types.
    internal static object Capture(Checker checker, SourceFile file, bool hadErrors)
    {
        var types = new List<object[]>();
        var symbols = new List<object?[]>();
        var signatures = new List<object?[]>();
        var errors = new List<object[]>();
        var cache = new Dictionary<Symbol, object[]>();
        object[] Describe(Symbol symbol)
        {
            if (!cache.TryGetValue(symbol, out var row))
            {
                row = [StableName(symbol.Name), symbol.Declarations?.Select(Declaration).ToArray() ?? []];
                cache.Add(symbol, row);
            }
            return row;
        }

        // Match the order of the upstream walks. Record failed queries at
        // their original sites so the other probes are still measurable.
        foreach (var node in TypeWriter.Nodes(file))
        {
            try
            {
                if (TypeWriter.WriteType(checker, file, node, hadErrors) is { } type)
                    types.Add([node.Pos, node.End, (int)node.Kind, type.Text]);
            }
            catch (Exception error) when (IsProbeFailure(error))
            {
                errors.Add(Failure("type", node, error));
            }
        }
        foreach (var node in TypeWriter.Nodes(file, symbols: true))
        {
            try
            {
                if (checker.GetSymbolAtLocationOf(node) is not { } symbol)
                    continue;
                var target = (symbol.Flags & SymbolFlags.Alias) == 0 ? null : Describe(checker.ResolveAlias(symbol));
                symbols.Add([node.Pos, node.End, (int)node.Kind, Describe(symbol), target]);
            }
            catch (Exception error) when (IsProbeFailure(error))
            {
                errors.Add(Failure("symbol", node, error));
            }
        }
        foreach (var node in SymbolLocator.Preorder(file))
        {
            if (!Checker.IsCallLikeExpression(node))
                continue;
            Signature signature;
            try
            {
                signature = checker.GetResolvedSignatureAt(node);
            }
            catch (Exception error) when (IsProbeFailure(error))
            {
                errors.Add(Failure("signature", node, error));
                continue;
            }

            // A failure to print a complex type does not invalidate overload
            // selection. Keep the declaration and any successful formatting.
            string? text = null;
            string[]? typeArguments = null;
            try
            {
                text = checker.SignatureToString(signature);
            }
            catch (Exception error) when (IsProbeFailure(error))
            {
                errors.Add(Failure("signature", node, error));
            }
            try
            {
                var arguments = signature.Mapper is null ? null :
                    checker.InstantiateTypes((signature.Target ?? signature).TypeParameters, signature.Mapper);
                const TypeFormatFlags format = TypeFormatFlags.NoTruncation | TypeFormatFlags.AllowUniqueESSymbolType;
                typeArguments = arguments?.Select(t => checker.TypeToString(t, null, format)).ToArray() ?? [];
            }
            catch (Exception error) when (IsProbeFailure(error))
            {
                errors.Add(Failure("signature", node, error));
            }
            signatures.Add([node.Pos, node.End, (int)node.Kind, Declaration(signature.Declaration), text, typeArguments]);
        }
        return new { types, symbols, signatures, errors };
    }

    private static bool IsProbeFailure(Exception error) =>
        error is not (OperationCanceledException or OutOfMemoryException or InsufficientExecutionStackException);

    private static object[] Failure(string query, Node node, Exception error) =>
        [query, node.Pos, node.End, (int)node.Kind, error.GetType().Name + ": " + error.Message];

    private static object[]? Declaration(Node? declaration)
    {
        if (declaration is null)
            return null;
        var root = declaration;
        while (root.Parent is { } parent)
            root = parent;
        var path = root is SourceFile source ? source.FileName : "";
        return [path, declaration.Pos, declaration.End, (int)declaration.Kind];
    }

    // Private names, unique symbols and pattern modules contain compiler-local
    // allocation IDs. Their declarations identify their owners across runs.
    private static string StableName(string name)
    {
        if (!name.StartsWith(InternalSymbolName.Prefix, StringComparison.Ordinal))
            return name;
        var separator = name.LastIndexOf('@');
        if (separator > 2)
        {
            if (name[1] == '#' && name.AsSpan(2, separator - 2).IndexOfAnyExceptInRange('0', '9') < 0)
                name = name[..2] + name[separator..];
            else if ((name[1] == '@' || name.AsSpan(1, separator - 1).EndsWith("\"pattern", StringComparison.Ordinal)) &&
                separator < name.Length - 1 && name.AsSpan(separator + 1).IndexOfAnyExceptInRange('0', '9') < 0)
                name = name[..separator];
        }
        return InternalSymbolName.EscapeAll(name);
    }
}
