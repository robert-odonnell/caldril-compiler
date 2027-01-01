using Caldril.TypeScript.Frontend.Syntax;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // spec: INTRINSIC-014(2). Only the library constructor has these
    // rules. Leave the arguments and their evaluation order intact.
    private Fault? PatternError(Node node, Target? target)
    {
        if (target is not Target.Library { Name: "RegExp" or "globalThis.RegExp" }) return null;
        var args = node.ArgumentsList;
        if (args is not [var pattern, ..] || PatternText(pattern) is not { } source) return null;
        var flags = args.Count < 2 ? "" : PatternText(args[1]);
        return flags != null && UnitPatterns.Problem(source, flags) is { } message
            ? new(null, message, At(pattern)) : null;
    }

    private Operand.Temp PatternLiteral(Node node)
    {
        var token = GetSourceFileOfNode(node) is { } file ? file.SourceText[Start(node, file)..node.End] : node.Text;
        var (source, flags) = RegexSyntax.Literal(token);
        var at = At(node);
        var error = UnitPatterns.Problem(source, flags, out var legacy);

        return Emit(new Op(OpKind.Regex)
        {
            Name = token, At = at,
            PatternError = error == null ? null : new(legacy ? "legacy syntax" : null, error, at),
        }, T(TypeAt(node)));
    }

    // Follow only constants, never a literal type promised by a cast.
    // A null entry also ends a cycle. Bound doubling at the pattern limit.
    private string? PatternText(Node argument)
    {
        Dictionary<Node, string?> known = [];
        Stack<(Node Node, Node? Left, Node? Right)> work = new();
        work.Push((argument, null, null));
        while (work.TryPop(out var step))
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var (key, left, right) = step;
            if (left != null)
            {
                if (known[left] is { } a && (right == null || known[right] != null))
                    known[key] = right == null || a.Length > 16384 ? a : a + known[right];
                continue;
            }
            if (!known.TryAdd(key, null)) continue;
            var node = WithoutClaims(key);
            if (node.Kind is Kind.StringLiteral or Kind.NoSubstitutionTemplateLiteral)
                known[key] = node.Text;
            else if (node is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: Kind.PlusToken })
            {
                work.Push((key, node.LeftSlot!, node.RightSlot!));
                work.Push((node.RightSlot!, null, null));
                work.Push((node.LeftSlot!, null, null));
            }
            else if (node.Kind == Kind.Identifier && SymbolOf(node) is { } symbol && !changed.Contains(symbol) &&
                symbol.ValueDeclaration is { Kind: Kind.VariableDeclaration, NameSlot.Kind: Kind.Identifier, InitializerSlot: { } value } declaration &&
                (GetCombinedNodeFlags(declaration) & NodeFlags.BlockScoped) == NodeFlags.Const)
            {
                work.Push((key, value, null));
                work.Push((value, null, null));
            }
        }
        return known[argument];
    }
}
