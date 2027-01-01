using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

// An invalid escape is a syntax error except in a tagged template, where it
// makes the cooked string undefined. Callers choose the diagnostic.
internal static class LiteralEscapes
{
    internal static void Template(string text, SyntaxNode node, Action<int, int, int, string> error)
    {
        // Each piece of text between the backticks and the holes, escapes and all: the
        // atoms (TemplateAtom, TemplateTypeAtom) that hold a text token.
        var pieceStart = -1;
        var pieceEnd = -1;
        foreach (var part in node.Parts)
        {
            var token = part.Node is { } atom && atom.Children is [{ Node: null } only] ? only.Token : part.Node is null ? part.Token : default;
            if (token.Kind is TokenKind.TemplateStringAtom or TokenKind.TemplateStringEscapeAtom)
            {
                if (pieceStart < 0)
                    pieceStart = token.Span.Start;
                pieceEnd = token.Span.Start + token.Span.Length;
                continue;
            }
            FinishPiece();
        }
        FinishPiece();

        void FinishPiece()
        {
            if (pieceStart < 0)
                return;
            TypeScriptLexer.CheckEscapes(text.AsSpan(pieceStart, pieceEnd - pieceStart), pieceStart, false,
                (code, start, length) => error(start, length, code, TypeScriptLexer.EscapeMessage(code, text.AsSpan(start, length))));
            pieceStart = -1;
        }
    }
}
