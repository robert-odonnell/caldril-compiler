using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Binding;

// spec: TS-LIBRARY-002(3)
// `Error("x")` and `Array(n)` mean what they mean with `new`, for the library's own classes, so each such call becomes the
// construction itself before the program is checked: the types, the rules and the code are those of `new`.
// `Date()` gives a text and `RegExp(r)` gives r itself, so they are no such calls.
internal static class ConstructedCalls
{
    internal static void Rewrite(SourceFile file)
    {
        if (!file.SourceText.Contains("Error", StringComparison.Ordinal) && !file.SourceText.Contains("Array", StringComparison.Ordinal))
            return;
        var pending = new Stack<Node>([file.AsNode()]);
        while (pending.TryPop(out var node))
        {
            if (node is { Kind: Kind.CallExpression, QuestionDotTokenSlot: null } && (node.Flags & NodeFlags.OptionalChain) == 0 &&
                node.Expression() is { Kind: Kind.Identifier, Text: "Array" or "Error" or "TypeError" or "RangeError" or "SyntaxError" or "AggregateError" or "SuppressedError" } name && !IsDeclared(name))
                node.BecomeConstruction();
            foreach (var child in node.Children)
                pending.Push(child);
        }
    }

    // Whether the file gives the name a meaning of its own there.
    private static bool IsDeclared(Node name)
    {
        for (var around = name.Parent; around is not null; around = around.Parent)
            if (around.Locals()?.Get(name.Text) is not null || around.Kind == Kind.ModuleDeclaration && around.Symbol()?.Exports?.Get(name.Text) is not null ||
                around.Kind is Kind.FunctionExpression or Kind.ClassExpression && around.Name()?.Text == name.Text)
                return true;
        return false;
    }
}
