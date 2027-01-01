using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Ast;

// A conditional's branches read again (TypeScript.ebnf, ConditionalSuffix): BranchExpression
// is an entry of the Expressions table like SingleExpression, so its levels and suffix rules
// build what SingleExpression's do (Expression, Operation, SuffixName); its `?` production,
// BranchConditionalSuffix, builds a conditional. Only its operand differs from PrimaryOperand:
//   BranchAtom = "(", Expression, ")"          a parenthesised expression a `:` follows
//              | Identifier                      `async` called, `async (c) : d`
//              | BranchArrowFunction             an arrow function: ArrowHead, BranchArrowBody
//              | PrimaryOperand                  any other atom
internal sealed partial class AstBuilder
{
    private Node BranchAtom(SyntaxNode node)
    {
        var elements = Elements(node);
        if (elements[0] is { Node: null } open && open.Token.Text == "(")
        {
            var parenthesized = New(Kind.ParenthesizedExpression, node);
            parenthesized.ExpressionSlot = Add(parenthesized, Expression(elements[1].Node!));
            return parenthesized;
        }
        var inner = elements[0].Node!;
        return inner.Kind switch
        {
            NodeKind.Identifier => Identifier(OnlyToken(inner)),
            NodeKind.BranchArrowFunction => Arrow(inner),
            NodeKind.PrimaryOperand => Expression(inner),
            _ => throw Unsupported(inner),
        };
    }
}
