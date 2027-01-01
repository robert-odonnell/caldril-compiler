using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Ast;

internal sealed partial class AstBuilder
{
    private Node Decorator(SyntaxNode node)
    {
        var syntax = Nodes(node).Single();
        var parts = Nodes(syntax);
        Node expression;
        if (syntax.Kind == NodeKind.GeneralDecoratorExpression)
            expression = Expression(parts.Single());
        else
        {
            if (parts[0].Kind == NodeKind.Expression)
            {
                // Preserve the parens in @(expr) and @(factory)(arg).
                // A parenthesized decorator can explicitly ignore its arguments.
                var elements = Elements(syntax);
                expression = New(Kind.ParenthesizedExpression, Pos(elements[0].Token), End(elements[2].Token));
                expression.ExpressionSlot = Add(expression, Expression(parts[0]));
            }
            else
                expression = Identifier(OnlyToken(parts[0]));
            foreach (var part in parts.Skip(1))
            {
                if (part.Kind == NodeKind.Arguments)
                {
                    var call = New(Kind.CallExpression, expression.Pos, End(part));
                    call.ExpressionSlot = Add(call, expression);
                    call.ArgumentsList = AddList(call, Arguments(part));
                    expression = call;
                }
                else
                    expression = PropertyAccess(expression, [new(part, default)], End(part), questionDot: false);
            }
        }
        var decorator = New(Kind.Decorator, node);
        decorator.ExpressionSlot = Add(decorator, expression);
        return decorator;
    }

    private Node DecoratedClass(SyntaxNode node, List<Node> modifiers, int? pos)
    {
        var elements = Elements(node);
        var collected = new List<Node>(modifiers);
        collected.AddRange(Nodes(elements[0].Node!).Select(Decorator));
        foreach (var element in elements[1..^1])
            collected.Add(Modifier(element.Token));
        if (node.Kind == NodeKind.DecoratedClassDeclaration)
            return Declaration(elements[^1].Node!, collected, pos ?? Pos(node));
        var expression = Class(elements[^1].Node!, Kind.ClassExpression);
        SetModifiers(expression, collected);
        return expression;
    }
}
