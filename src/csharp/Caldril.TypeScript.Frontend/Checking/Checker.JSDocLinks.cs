// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/checker/checker.go:
// checkJSDocComments, checkJSDocComment, resolveJSDocMemberName and
// tsc/internal/parser/jsdoc.go: parseJSDocLink, parseJSDocLinkPrefix.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: read attached comment trivia and resolve only the root of each link.
// This is the part that records a use of a local or imported name.

using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private void CheckJSDocComments(Node node)
    {
        var text = node.ProjectionSourceText ?? GetSourceFileOfNode(node).SourceText;
        if ((uint)node.Pos >= (uint)text.Length)
            return;
        var end = ErrorRanges.SkipTrivia(text, node.Pos);
        var trivia = text.AsSpan(node.Pos, end - node.Pos);
        var host = node.Kind == Kind.PropertySignature && IsFunctionLike(node.Type()) ? node.Type()! : node;
        while (AstBuilder.TakeJsDocComment(ref trivia) is { IsEmpty: false } comment)
        {
            if (!comment.Contains("{@link", StringComparison.Ordinal))
                continue;
            var close = end - trivia.Length;
            CheckJSDocLinks(host, text, close - comment.Length + 3, close - 2);
        }
    }

    private void CheckJSDocLinks(Node host, string text, int start, int end)
    {
        var fenced = false;
        for (var pos = start; pos < end; pos++)
        {
            if (text[pos] == '`')
            {
                var first = pos;
                while (pos + 1 < end && text[pos + 1] == '`')
                    pos++;
                if (pos - first >= 2)
                    fenced = !fenced;
                continue;
            }
            if (fenced || text[pos] != '{' || !text.AsSpan(pos, end - pos).StartsWith("{@link", StringComparison.Ordinal))
                continue;
            var afterTag = ErrorRanges.ScanTokenEnd(text, pos + 2);
            if (text.AsSpan(pos + 2, afterTag - pos - 2) is not ("link" or "linkcode" or "linkplain"))
                continue;
            pos = afterTag;
            while (pos < end && char.IsWhiteSpace(text[pos]) && text[pos] is not ('\n' or '\r' or '\u2028' or '\u2029'))
                pos++;
            if (pos < end && (ErrorRanges.IsIdentifierStart(text, pos) || text[pos] == '\\'))
            {
                var nameEnd = ErrorRanges.ScanTokenEnd(text, pos);
                var name = text[pos..nameEnd];
                if (name.Contains('\\'))
                    name = AstBuilder.UnescapeIdentifier(name);
                // The first part of a qualified name resolves in namespace
                // space first, even when a parameter has the same spelling.
                if (nameEnd >= end || text[nameEnd] is not ('.' or '#') ||
                    ResolveName(host, name, SymbolFlags.Namespace, null, true, false) is null)
                    ResolveName(host, name, SymbolFlags.Type | SymbolFlags.Namespace | SymbolFlags.Value, null, true, false);
                pos = nameEnd;
            }
            // A display label belongs to this link, and unresolved links are silent.
            while (pos < end && text[pos] is not ('}' or '\n' or '\r' or '\u2028' or '\u2029'))
                pos++;
        }
    }
}
