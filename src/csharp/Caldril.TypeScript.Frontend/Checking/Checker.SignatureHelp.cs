// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/services.go
// (GetResolvedSignatureForSignatureHelp, getResolvedSignatureWorker,
// runWithoutResolvedSignatureCaching), ls/signaturehelp.go (getArgumentCount,
// getSpreadElementCount) and ast/utilities.go (IsCallLikeExpression).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: a checker query for arguments of parsed calls and new expressions.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private sealed class SignatureHelpRequest(bool trailingComma)
    {
        internal bool TrailingComma { get; } = trailingComma;
        internal IReadOnlyList<Signature> Candidates { get; set; } = [];
    }

    private int? apparentArgumentCount;

    internal static bool IsCallLikeExpression(Node node) =>
        node.Kind is Kind.CallExpression or Kind.NewExpression or Kind.TaggedTemplateExpression or Kind.Decorator or
            Kind.JsxOpeningElement or Kind.JsxOpeningFragment or Kind.JsxSelfClosingElement || IsInstanceOfExpression(node);

    internal (Signature Signature, IReadOnlyList<Signature> Candidates) GetResolvedSignatureForSignatureHelp(Node call)
    {
        if (call.Kind is not (Kind.CallExpression or Kind.NewExpression))
            throw new ArgumentException("Signature help requires a call or new expression.", nameof(call));

        var count = 0;
        var arguments = call.ArgumentsList;
        foreach (var argument in arguments ?? [])
        {
            if (argument.Kind != Kind.SpreadElement)
                count++;
            else if (GetTypeAtLocation(argument.Expression()!) is { } spread && IsTupleType(spread))
            {
                var tuple = spread.TargetTupleType();
                count += tuple.ElementInfos.Take(tuple.FixedLength).TakeWhile(static e => (e.Flags & ElementFlags.Required) != 0).Count();
            }
        }
        var text = GetSourceFileOfNode(call).SourceText;
        var end = arguments is { Count: > 0 } ? ErrorRanges.SkipTrivia(text, arguments[^1].End) : call.End;
        var trailingComma = end < call.End && text[end] == ',';
        var help = new SignatureHelpRequest(trailingComma);

        // Recompute candidates even for an already resolved call. A contextual
        // callback may depend on an outer signature, so save those links too.
        Dictionary<SignatureLinks, Signature?> signatures = [];
        Dictionary<IValueSymbolLinks, Type?> types = [];
        var savedCount = apparentArgumentCount;
        try
        {
            for (Node? node = call; node is not null; node = node.Parent)
            {
                var function = IsFunctionExpressionOrArrowFunction(node);
                if (!function && !IsCallLikeExpression(node))
                    continue;
                var signature = SignatureLinksOf(node);
                signatures.TryAdd(signature, signature.ResolvedSignature);
                signature.ResolvedSignature = null;
                if (function && GetSymbolOfDeclaration(node) is { } symbol)
                {
                    var value = ValueSymbolLinksOf(symbol);
                    types.TryAdd(value, value.ResolvedType);
                    value.ResolvedType = null;
                }
            }
            apparentArgumentCount = count + (trailingComma ? 1 : 0);
            var selected = GetResolvedSignature(call, CheckMode.IsForSignatureHelp, help);
            return (selected, help.Candidates);
        }
        finally
        {
            apparentArgumentCount = savedCount;
            foreach (var (links, signature) in signatures)
                links.ResolvedSignature = signature;
            foreach (var (links, type) in types)
                links.ResolvedType = type;
        }
    }
}
