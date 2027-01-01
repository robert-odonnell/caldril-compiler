using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: CMP-HIL-001(3). Keep the source distinction that disappears
    // when a declaration is hoisted or a library method becomes a value.
    // spec: CMP-HIL-006(2)
    private string? Origin(Node node)
    {
        switch (node.Kind)
        {
            case Kind.ClassDeclaration or Kind.ClassExpression:
                // spec: CMP-HIL-006(8). A legacy setter parameter alone
                // has no application step. Keep its syntax for the ban.
                if (options.ExperimentalDecorators && node.Members().Any(static member =>
                    member.Kind == Kind.SetAccessor && member.Parameters().Any(static p =>
                        p.Modifiers()?.Any(static m => m.Kind == Kind.Decorator) == true)) && RulesOf(node) == null)
                    return "decorated parameter";
                return ClassOrigin(node);
            case Kind.CallExpression when node.ExpressionSlot is { Kind: Kind.PropertyAccessExpression or Kind.ElementAccessExpression } access:
                return Origin(access);
            case Kind.IfStatement when node.StatementSlot?.Kind == Kind.FunctionDeclaration ||
                node.ElseStatementSlot?.Kind == Kind.FunctionDeclaration:
            case Kind.LabeledStatement when node.StatementSlot?.Kind == Kind.FunctionDeclaration:
                return "legacy syntax";
            case Kind.TryStatement when node.CatchClauseSlot is { VariableDeclarationSlot.NameSlot: { Kind: Kind.Identifier } binding } clause &&
                Redeclared(clause, binding.Text):
                return "legacy syntax";
            case Kind.PropertyAccessExpression or Kind.ElementAccessExpression:
                var key = node.NameSlot?.Text ?? node.ArgumentExpression()?.Text;
                if (key is "__defineGetter__" or "__defineSetter__" or "__lookupGetter__" or "__lookupSetter__") return "accessor";
                if (key is not ("substr" or "anchor" or "big" or "blink" or "bold" or "fixed" or "fontcolor" or "fontsize" or
                    "italics" or "link" or "small" or "strike" or "sub" or "sup" or "trimLeft" or "trimRight" or "getYear" or
                    "setYear" or "toGMTString" or "compile" or "escape" or "unescape" or "SharedArrayBuffer" or "Atomics")) return null;
                if (MemberOf(node, checker.GetNonNullableType(TypeAt(node.ExpressionSlot!))) is not { } member || !IsLibrary(member)) return null;
                return (member.Parent?.Name, key) switch
                {
                    ("String", "substr") => "substr",
                    ("String", _) or ("Date", "getYear" or "setYear" or "toGMTString") or ("RegExp", "compile") => "legacy",
                    (_, "escape" or "unescape") => "legacy",
                    (_, "SharedArrayBuffer" or "Atomics") => "shared",
                    _ => null,
                };
            default:
                return null;
        }
    }

    private static bool Redeclared(Node clause, string name)
    {
        Stack<Node> pending = new();
        pending.Push(clause);
        while (pending.TryPop(out var node))
        {
            if (IsFunctionLike(node) || node.Kind is Kind.ClassDeclaration or Kind.ClassExpression) continue;
            if (node is { Kind: Kind.VariableDeclaration, Parent: { Kind: Kind.VariableDeclarationList } list } &&
                (list.Flags & NodeFlags.BlockScoped) == 0 && Binds(node.NameSlot!)) return true;
            foreach (var child in node.Children) pending.Push(child);
        }
        return false;

        bool Binds(Node binding) => binding.Kind == Kind.Identifier ? binding.Text == name :
            binding.Children.Any(part => part.NameSlot is { } nested && Binds(nested));
    }
}
