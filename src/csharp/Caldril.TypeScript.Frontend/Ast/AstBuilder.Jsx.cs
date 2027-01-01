using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Ast;

internal sealed partial class AstBuilder
{
    private Node? firstJsxTag;

    private Node JsxElement(SyntaxNode syntax)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var parts = Elements(syntax);
        var i = 1; // '<'
        var fragment = parts[i].Node is null;
        var selfClosing = parts[^2] is { Node: null, Token.Kind: TokenKind.Divide };
        var opening = New(fragment ? Kind.JsxOpeningFragment :
            selfClosing ? Kind.JsxSelfClosingElement : Kind.JsxOpeningElement, syntax);
        if (!fragment)
        {
            firstJsxTag ??= opening;
            opening.ExpressionSlot = Add(opening, JsxTag(parts[i++].Node!));
            if (parts[i].Node is { Kind: NodeKind.TypeArguments } arguments)
            {
                opening.TypeArgumentsList = AddList(opening, TypeArguments(arguments));
                i++;
            }
            // The attribute list starts after the closing '>' of any
            // type arguments, including when there are no attributes.
            var start = End(parts[i - 1].Node!);
            var members = new List<Node>();
            while (parts[i].Node is { Kind: NodeKind.JsxAttribute } attribute)
            {
                members.Add(JsxAttribute(attribute));
                i++;
            }
            var attributes = New(Kind.JsxAttributes, start, members.LastOrDefault()?.End ?? start);
            attributes.PropertiesList = AddList(attributes, members);
            opening.InitializerSlot = Add(opening, attributes);
        }
        if (selfClosing)
            return opening;
        opening.End = End(parts[i++].Token);
        var element = New(fragment ? Kind.JsxFragment : Kind.JsxElement, syntax);
        firstJsxTag ??= element;
        Add(element, opening);
        var children = new List<Node>();
        while (parts[i].Node is { Kind: NodeKind.JsxChild } child)
        {
            var part = Elements(child).Single();
            if (part.Node is { } inner)
                children.Add(JsxValue(inner));
            else
            {
                var raw = New(Kind.JsxText, part.Token);
                raw.Text = part.Token.Text;
                children.Add(raw);
            }
            i++;
        }
        element.ElementsList = AddList(element, children);
        var closing = New(fragment ? Kind.JsxClosingFragment : Kind.JsxClosingElement, Pos(parts[i].Token), End(syntax));
        if (!fragment)
            closing.ExpressionSlot = Add(closing, JsxTag(parts[i + 1].Node!));
        Add(element, closing);
        return element;
    }

    private Node JsxTag(SyntaxNode tag)
    {
        var parts = Elements(tag);
        var first = parts[0].Token;
        if (parts.Count > 1 && parts[1].Token.Kind == TokenKind.Colon)
            return JsxNamespacedName(first, parts[2].Token);
        var value = first.Text == "this" ? New(Kind.ThisKeyword, first) : Identifier(first);
        for (var i = 2; i < parts.Count; i += 2)
        {
            var name = parts[i].Token;
            var access = New(Kind.PropertyAccessExpression, value.Pos, End(name));
            access.ExpressionSlot = Add(access, value);
            access.NameSlot = Add(access, Identifier(name));
            value = access;
        }
        return value;
    }

    private Node JsxNamespacedName(SyntaxToken prefix, SyntaxToken local)
    {
        var name = New(Kind.JsxNamespacedName, Pos(prefix), End(local));
        name.LeftSlot = Add(name, Identifier(prefix));
        name.NameSlot = Add(name, Identifier(local));
        name.Text = prefix.Text + ":" + local.Text;
        return name;
    }

    private Node JsxValue(SyntaxNode node)
    {
        if (node.Kind == NodeKind.JsxElement)
            return JsxElement(node);
        var value = New(Kind.JsxExpression, node);
        if (Elements(node).FirstOrDefault(p => p.Token.Kind == TokenKind.Ellipsis) is { Token.Kind: TokenKind.Ellipsis } dots)
            value.DotDotDotTokenSlot = Add(value, New(Kind.DotDotDotToken, dots.Token));
        if (node.PartNodes.SingleOrDefault() is { } expression)
            value.ExpressionSlot = Add(value, Expression(expression));
        return value;
    }

    private Node JsxAttribute(SyntaxNode node)
    {
        var parts = Elements(node);
        if (parts[0].Token.Kind == TokenKind.OpenBrace)
        {
            var spread = New(Kind.JsxSpreadAttribute, node);
            spread.ExpressionSlot = Add(spread, Expression(parts[2].Node!));
            return spread;
        }
        var attribute = New(Kind.JsxAttribute, node);
        var namespaced = parts.Count > 1 && parts[1].Token.Kind == TokenKind.Colon;
        attribute.NameSlot = Add(attribute, namespaced
            ? JsxNamespacedName(parts[0].Token, parts[2].Token)
            : Identifier(parts[0].Token));
        if (parts.Count > (namespaced ? 3 : 1))
        {
            if (parts[^1].Node is { } initializer)
                attribute.InitializerSlot = Add(attribute, JsxValue(initializer));
            else
            {
                var literal = New(Kind.StringLiteral, parts[^1].Token);
                // scanString(jsxAttributeString: true) preserves entity spellings.
                literal.Text = parts[^1].Token.Text[1..^1];
                attribute.InitializerSlot = Add(attribute, literal);
            }
        }
        return attribute;
    }
}
