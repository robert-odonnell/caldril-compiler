using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Binding;
using Caldril.TypeScript.Frontend.Syntax;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// A type's annotation text as a type node at a place in the program.
internal static class PrintedType
{
    // Names added for publication may be outside the destination scope.
    internal static Node? Resolve(string annotation, Node destination, SymbolTable? names = null)
    {
        var parsing = new DiagnosticBag();
        var text = $"type __RillInferred = {annotation};";
        var tree = SyntaxParser.Parse(new SourceId(0), text, parsing);
        if (tree is null || parsing.HasErrors)
            return null;
        try
        {
            var source = AstBuilder.Build("<inferred type>.ts", text, tree);
            if (DeclarationSyntax.DeclarationProblem(tree, source) is not null)
                return null;
            Binder.BindSourceFile(source);
            if (source.BindDiagnostics.Count != 0 || source.Statements() is not [var alias] || alias.Type() is not { } type)
                return null;
            // Keep the parsed text for template literal types, which recover their
            // raw pieces by span, while resolving external names at destination.
            type.ProjectionSourceText = text;
            var top = type;
            if (names is not null)
            {
                top = new Node(Kind.Block, destination.Pos, destination.End) { LocalsSlot = names };
                type.Parent = top;
            }
            top.Parent = destination;
            // An inferred result stands where the function's result annotation would.
            // That position sees the function's own type parameters, as a written one
            // does (the resolver admits a synthesized node there, as tsc's emit does).
            if (IsFunctionLike(destination))
                top.Flags |= NodeFlags.Synthesized;
            return type;
        }
        catch (UnsupportedSyntaxException)
        {
            return null;
        }
    }
}
