using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Ast;

internal sealed partial class AstBuilder
{
    private Node? firstImportMeta;

    private Node ImportExpression(SyntaxNode syntax)
    {
        var parts = Elements(syntax);
        if (parts[1].Node is { } first)
        {
            var arguments = parts[^1].Node is { Kind: NodeKind.Arguments } list ? list : null;
            var call = New(arguments is null ? Kind.ExpressionWithTypeArguments : Kind.CallExpression, syntax);
            call.ExpressionSlot = Add(call, New(Kind.ImportKeyword, parts[0].Token));
            if (first.Kind == NodeKind.TypeArguments)
                call.TypeArgumentsList = AddList(call, TypeArguments(first));
            if (arguments is not null)
                call.ArgumentsList = AddList(call, Arguments(arguments));
            return call;
        }

        var property = New(Kind.MetaProperty, syntax);
        property.OperatorKind = Kind.ImportKeyword;
        property.NameSlot = Add(property, Identifier(OnlyToken(parts[^1].Node!)));
        if (property.NameSlot.Text == "meta")
            firstImportMeta ??= property;
        return property;
    }

    private readonly List<Node> importTypes = [];

    private Node ImportType(SyntaxNode syntax)
    {
        var result = New(Kind.ImportType, syntax);
        importTypes.Add(result);
        result.IsTypeOf = syntax.Kind == NodeKind.TypeQuery;
        var body = result.IsTypeOf ? Nodes(Nodes(syntax)[0]).Single() : syntax;
        var names = new List<SyntaxElement>();
        foreach (var part in Elements(body))
        {
            if (part.Node is not { } child)
            {
                if (part.Token.Kind == TokenKind.StringLiteral)
                {
                    var literal = Add(result, New(Kind.LiteralType, part.Token));
                    literal.ExpressionSlot = Add(literal, Literal(part.Token));
                    result.TypeSlot = literal;
                }
                continue;
            }
            switch (child.Kind)
            {
                case NodeKind.ImportTypeArgument:
                    result.TypeSlot = Add(result, Type(Nodes(child).Single()));
                    break;
                case NodeKind.ImportTypeOptions:
                    result.ModuleAttributesSlot = Add(result, Attributes(Nodes(child).Single()));
                    break;
                case NodeKind.IdentifierName:
                    names.Add(part);
                    break;
            }
        }
        if (names.Count != 0)
            result.NameSlot = Add(result, EntityName(body, names));
        if ((Find(body, NodeKind.TypeArguments) ?? Find(syntax, NodeKind.TypeArguments)) is { } arguments)
            result.TypeArgumentsList = AddList(result, TypeArguments(arguments));
        return result;
    }

    private Node Attributes(SyntaxNode syntax)
    {
        var attributes = New(Kind.ImportAttributes, syntax);
        foreach (var item in Nodes(syntax))
        {
            var attribute = Add(attributes, New(Kind.ImportAttribute, item));
            var parts = Elements(item);
            attribute.NameSlot = Add(attribute, parts[0].Node is { } name
                ? Identifier(OnlyToken(name)) : Literal(parts[0].Token));
            attribute.ExpressionSlot = Add(attribute, Expression(parts[^1].Node!));
        }
        return attributes;
    }
}
