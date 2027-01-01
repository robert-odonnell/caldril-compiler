using Caldril.TypeScript.Frontend.Findings;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

// Contextual syntax checks. JSX names must agree, the meaning of a decoded
// keyword depends on its binding site, and only tagged templates admit an
// undefined cooked string. Token shape belongs to the generated lexer.
internal static class SyntaxChecks
{
    public static void Check(SourceId source, string text, SyntaxTree tree, DiagnosticBag diagnostics, int end)
    {
        var checks = new Walker(source, text, diagnostics, end);
        checks.Visit(tree.Root, null);
    }

    internal static bool IsReservedWord(string name) =>
        name.All(char.IsAsciiLetter) && !IsIdentifierToken((TokenKind)new TypeScriptLexer(name.AsMemory()).Next().Kind);

    // The grammar groups all @soft($Identifier) words together.
    private static bool IsIdentifierToken(TokenKind kind) =>
        kind is TokenKind.Identifier or >= TokenKind.Async and <= TokenKind.Out;

    private sealed class Walker(SourceId source, string text, DiagnosticBag diagnostics, int end)
    {
        private SyntaxToken previous;

        private void TypeScriptError(int start, int length, int code, string message)
        {
            if (start < end)
                diagnostics.Report(TypeScriptCodes.Syntax(new SourceSpan(source, start, length), code, message));
        }

        // ---- the tree -------------------------------------------------------------------------

        public void Visit(SyntaxNode node, SyntaxNode? parent, NodeKind? bindingSite = null)
        {
            if (node.Span.Start >= end)
                return;
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (node.IsBinaryChain)
            {
                var (first, chain) = node.UnrollBinaryChain();
                Visit(first, chain.Peek());
                while (chain.TryPop(out var binary))
                {
                    CompilationBudget.Checkpoint();
                    previous = binary.Children[1].Token;
                    Visit(binary.Children[2].Node!, binary);
                }
                return;
            }
            switch (node.Kind)
            {
                // Only a bare class element name introduces a constructor.
                // Computed and private names, generators, and accessor names
                // may spell the same identifier with escapes.
                case NodeKind.MemberBody when node.Parts.FirstOrDefault().Node is
                    { Kind: NodeKind.PropertyName, Unwrapped: { Kind: NodeKind.Identifier, Children.Length: 1 } } property &&
                    property.Span.End <= end:
                    var token = property.Unwrapped.Children[0].Token;
                    if (token.Text.Contains('\\') && Ast.AstBuilder.UnescapeIdentifier(token.Text) == "constructor")
                        TypeScriptError(token.Span.Start, token.Span.Length, 1260, "Keywords cannot contain escape characters.");
                    break;
                case NodeKind.TemplateLiteral when parent?.Kind is null or NodeKind.Atom or NodeKind.NewPrimary:
                case NodeKind.TemplateLiteralType:
                    LiteralEscapes.Template(text, node, TypeScriptError);
                    break;
                case NodeKind.JsxElement:
                    var names = node.PartNodes.Where(n => n.Kind == NodeKind.JsxTag).ToArray();
                    if (names.Length == 2)
                    {
                        var opening = string.Concat(names[0].Parts.Select(t => t.Token.Text));
                        if (opening != string.Concat(names[1].Parts.Select(t => t.Token.Text)))
                            TypeScriptError(names[1].Span.Start, names[1].Span.Length, 17002,
                                $"Expected corresponding JSX closing tag for '{opening}'.");
                    }
                    break;
            }

            foreach (ref readonly var child in node.Children.AsSpan())
            {
                if (child.Node is { } inner)
                {
                    // A BindingTarget wraps both parameters and variables.
                    // Keep the owning production across generated EBNF groups.
                    var site = node.IsSynthetic || node.Kind == NodeKind.BindingTarget ? bindingSite : node.Kind;
                    Visit(inner, node.IsSynthetic ? parent : node, site);
                }
                else
                {
                    if (child.Token.Span.End <= end && child.Token.Kind == TokenKind.Identifier && child.Token.Text.Contains('\\'))
                        EscapedKeyword(child.Token, bindingSite);
                    previous = child.Token;
                }
            }
        }

        private void EscapedKeyword(SyntaxToken token, NodeKind? site)
        {
            if (site == NodeKind.IdentifierName)
                return;
            var name = Ast.AstBuilder.UnescapeIdentifier(token.Text);
            // KeywordName is valid in the grammar. Strict mode and reserved
            // bindings are checked by TypeScript against the decoded name.
            if (!IsReservedWord(name) || name is "let" or "yield" or "await" or "static" or "public" or
                "private" or "protected" or "package" or "implements" or "interface")
                return;
            var span = token.Span;
            switch (site)
            {
                case NodeKind.VariableDeclaration when previous.Kind == TokenKind.Let:
                    TypeScriptError(previous.Span.Start, previous.Span.Length, 1440, "Variable declaration not allowed at this location.");
                    break;
                case NodeKind.VariableDeclaration:
                    TypeScriptError(span.Start, span.Length, 1389, $"'{name}' is not allowed as a variable declaration name.");
                    break;
                case NodeKind.ParameterName:
                    if (name != "this")
                        TypeScriptError(span.Start, span.Length, 1390, $"'{name}' is not allowed as a parameter name.");
                    break;
                case NodeKind.FunctionName:
                case NodeKind.DefaultFunctionDeclaration:
                case NodeKind.EnumDeclaration:
                    TypeScriptError(span.Start, span.Length, 1359, $"Identifier expected. '{token.Text}' is a reserved word that cannot be used here.");
                    break;
                case NodeKind.ClassDeclaration:
                    TypeScriptError(span.Start, span.Length, 1005, "'{' expected.");
                    break;
                case NodeKind.InterfaceDeclaration:
                    TypeScriptError(span.Start, span.Length, 2427, $"Interface name cannot be '{name}'.");
                    break;
                case NodeKind.TypeAliasDeclaration:
                    TypeScriptError(span.Start, span.Length, 2457, $"Type alias name cannot be '{name}'.");
                    break;
                case NodeKind.ImportSpecifier:
                case NodeKind.NamespaceImport:
                case NodeKind.ImportClause:
                    TypeScriptError(span.Start, span.Length, 1003, "Identifier expected.");
                    break;
                case NodeKind.Atom:
                    if (name is "true" or "false" or "null" or "this" or "super")
                        TypeScriptError(span.Start, span.Length, 1260, "Keywords cannot contain escape characters.");
                    else
                        TypeScriptError(span.Start, span.Length, 1109, "Expression expected.");
                    break;
            }
        }
    }
}
