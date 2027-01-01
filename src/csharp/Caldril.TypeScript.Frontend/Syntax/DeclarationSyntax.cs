using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

// What the profile leaves out of TypeScript's grammar and lexical rules, read from the parser's
// own tree and tokens, since the syntax tree no longer shows it. A place is a range of the file.
// These rules need no types and hold inside erroneous code too (CMP-SOURCE-006(4)).
internal static class DeclarationSyntax
{
    internal const string ComputedBaseContinuation =
        "A class extends another class by its name, as in 'extends Base' or 'extends m.Base', and this one is computed. Write the name of the class.";

    internal static string? DeclarationProblem(SyntaxTree tree, SourceFile file)
    {
        string? problem = null;
        Check(tree, file, (_, _, message, _) => problem ??= message);
        return problem;
    }

    internal static void Check(SyntaxTree tree, SourceFile file, Action<int, int, string, ProfileRule> report)
    {
        var reader = new Reader(file.SourceText, report);
        reader.Trivia(tree.Tokens);
        reader.Visit(tree.Root, null);
        Visit(file);

        void Visit(Node node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node.Kind)
            {
                case Kind.Identifier when node.End - node.Pos > node.Text.Length && node.Pos >= 0 &&
                    file.SourceText.AsSpan(node.Pos, node.End - node.Pos).Contains('\\') && SyntaxChecks.IsReservedWord(node.Text):
                    Refuse(node, $"Write the name '{node.Text}' without escapes.", Refusals.EscapedKeywordName);
                    break;
                case Kind.CatchClause when node.VariableDeclarationSlot is { TypeSlot: not null, InitializerSlot: { } initializer }:
                    Refuse(initializer, "Catch clause variable cannot have an initializer.", Refusals.CatchVariableInitializer);
                    break;
                case Kind.VariableDeclarationList when node.DeclarationsList is { Count: 0 } && node.Parent?.Kind is Kind.ForInStatement or Kind.ForOfStatement:
                    Refuse(node, "Variable declaration list cannot be empty.", Refusals.EmptyForDeclarationList);
                    break;
                case Kind.JsxElement or Kind.JsxSelfClosingElement or Kind.JsxFragment:
                    Refuse(node, "JSX cannot occur in library declarations.", Refusals.Jsx);
                    break;
                case Kind.WithStatement:
                    Refuse(node, "'with' cannot occur in library declarations.", Refusals.With);
                    break;
                case Kind.Decorator:
                    Refuse(node, "Decorators cannot occur in library declarations.", Refusals.Decorators);
                    break;
                case Kind.ExpressionWithTypeArguments when node.Parent?.Kind != Kind.HeritageClause:
                    Refuse(node, "An instantiation expression cannot occur in a library declaration.", Refusals.InstantiationExpression);
                    break;
            }
            foreach (var child in node.Children)
                Visit(child);
        }

        void Refuse(Node site, string message, ProfileRule rule)
        {
            var start = ErrorRanges.GetTokenPosOfNode(site, file);
            report(start, site.End - start, message, rule);
        }
    }

    private sealed class Reader(string text, Action<int, int, string, ProfileRule> report)
    {
        private void Refuse(int start, int length, string message, ProfileRule rule) => report(start, length, message, rule);

        private void Refuse(SyntaxNode node, string message, ProfileRule rule) => Refuse(node.Span.Start, node.Span.Length, message, rule);

        internal void Visit(SyntaxNode node, SyntaxNode? parent)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node.Kind)
            {
                case NodeKind.ExtendsContinuation:
                    Refuse(node, ComputedBaseContinuation, Refusals.ComputedBase);
                    break;
                case NodeKind.ModuleAttributes or NodeKind.ImportAttributes or NodeKind.ImportAttributeList:
                    Refuse(node, "An import takes no 'with { ... }': it names a TypeScript file or a module. Leave it out. To use a file of another kind, read it when the program runs, with 'readAllText' of \"caldril:fs\".", Refusals.ImportAttributes);
                    break;
                case NodeKind.PhasedImportClause or NodeKind.SideEffectImportPhase:
                    var phase = node.Parts.First().Token.Span;
                    Refuse(phase.Start, phase.Length, "'import defer' and 'import source' are refused: every import is loaded before the file runs. Write a plain import.", Refusals.ImportPhases);
                    break;
                case NodeKind.ImportExpression:
                    Refuse(node, "'import()' and 'import.meta' are refused: every module of a program is known when it is built. Write an import at the top of the file, as in 'import { x } from \"./x.ts\"'.", Refusals.DynamicImport);
                    break;
                case NodeKind.Identifier when parent?.Kind != NodeKind.IdentifierName:
                case NodeKind.KeywordName or NodeKind.ClassKeywordName:
                    ReservedName(node, node.Kind == NodeKind.KeywordName && parent?.Kind == NodeKind.PredicateSubject);
                    break;
                case NodeKind.TemplateLiteral when parent?.Kind is not (null or NodeKind.Atom or NodeKind.NewPrimary):
                    LiteralEscapes.Template(text, node, (at, length, _, message) =>
                        Refuse(at, length, message + " Write '\\\\' for a backslash that is part of the text.", Refusals.InvalidTemplateEscape));
                    break;
                case NodeKind.InferConditionalTail:
                    Refuse(parent ?? node, "Not supported yet: an 'infer' type with a constraint that is itself a conditional type.", Refusals.InferConditionalConstraint);
                    break;
            }

            foreach (ref readonly var child in node.Children.AsSpan())
                if (child.Node is { } inner)
                    Visit(inner, node.IsSynthetic ? parent : node);
        }

        private void ReservedName(SyntaxNode node, bool predicateKeyword)
        {
            if (node.Children is [{ Node: null } only] && (predicateKeyword || only.Token.Text is "await" or "yield"))
                Refuse(only.Token.Span.Start, only.Token.Span.Length, only.Token.Text == "await"
                    ? "'await' is a reserved word: every file is an ES module. Choose another name."
                    : $"'{only.Token.Text}' is a reserved word. Choose another name.", Refusals.ReservedWordName);
        }

        internal void Trivia(IReadOnlyList<SyntaxToken> tokens)
        {
            // Few files hold a separator at all: only they are read character by character.
            var separators = text.AsSpan().ContainsAny('\u0085', '\u2028', '\u2029');
            var from = 0;
            for (var index = 0; index < tokens.Count && (separators || index == 0); index++)
            {
                var token = tokens[index];
                if (separators)
                    Separators(from, token.Span.Start);
                if (index == 0)
                    ReferenceDirectives(token.Span.Start);
                from = token.Span.Start + token.Span.Length;
            }
        }

        private void Separators(int start, int end)
        {
            // NEXT LINE is plain text in comments. The two line separators
            // affect parsing even inside comments, including block comments.
            var line = false;
            var block = false;
            for (var position = start; position < end; position++)
            {
                var ch = text[position];
                if (ch is '\u2028' or '\u2029')
                {
                    var name = ch == '\u2028' ? "U+2028 LINE SEPARATOR" : "U+2029 PARAGRAPH SEPARATOR";
                    Refuse(position, 1, $"{name} does not end a line here. End the line with an ordinary line break. Inside a string or a template it is a character like any other.", Refusals.LineSeparators);
                }
                if (line)
                {
                    line = ch is not ('\n' or '\r' or '\u2028' or '\u2029');
                    continue;
                }
                var next = position + 1 < end ? text[position + 1] : '\0';
                if (block)
                {
                    if (ch == '*' && next == '/')
                    {
                        block = false;
                        position++;
                    }
                    continue;
                }
                if (ch == '/' && next == '/' || position == 0 && ch == '#' && next == '!')
                    line = true;
                else if (ch == '/' && next == '*')
                {
                    block = true;
                    position++;
                }
                else if (ch == '\u0085')
                    Refuse(position, 1, "U+0085 NEXT LINE is no space and does not end a line here. Write a space or an ordinary line break. Inside a string or a comment it is a character like any other.", Refusals.NextLine);
            }
        }

        private void ReferenceDirectives(int end)
        {
            var position = 0;
            while (position < end)
            {
                var lineEnd = text.IndexOf('\n', position, end - position);
                if (lineEnd < 0)
                    lineEnd = end;
                var line = text.AsSpan(position, lineEnd - position).TrimStart();
                if (line.StartsWith("///") && line[3..].TrimStart().StartsWith("<reference", StringComparison.Ordinal))
                    Refuse(lineEnd - line.Length, line.TrimEnd().Length, "'/// <reference ... />' is refused. Write an import of what the file needs, as in 'import { x } from \"./x.ts\"'.", Refusals.TripleSlash);
                position = lineEnd + 1;
            }
        }
    }
}
