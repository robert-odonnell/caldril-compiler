using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Ast;

internal sealed partial class AstBuilder
{
    // The RDPG atom owns both delimiters around a substitution. TypeScript
    // includes each delimiter in the adjacent literal token instead. The
    // span starts after ${ and ends after the following middle or tail.
    private Node Template(SyntaxNode node, bool isType = false)
    {
        var substitutions = Nodes(node).Where(static part => Nodes(part).Count > 0).ToArray();
        var start = node.Span.Start + 1;
        var end = End(node);
        if (substitutions.Length == 0)
        {
            var literal = New(Kind.NoSubstitutionTemplateLiteral, node);
            var raw = text[start..(end - 1)];
            literal.Text = TemplateText.Cook(raw);
            literal.TemplatePieces = [raw];
            if (!isType)
                return literal;
            var type = New(Kind.LiteralType, node);
            type.ExpressionSlot = Add(type, literal);
            return type;
        }

        var template = New(isType ? Kind.TemplateLiteralType : Kind.TemplateExpression, node);
        var headEnd = substitutions[0].Span.Start;
        var head = Add(template, New(Kind.TemplateHead, template.Pos, headEnd + 2));
        var headText = text[start..headEnd];
        head.Text = TemplateText.Cook(headText);
        template.TemplatePieces = [headText];
        for (var i = 0; i < substitutions.Length; i++)
        {
            var atom = substitutions[i];
            var last = i == substitutions.Length - 1;
            var boundary = last ? end - 1 : substitutions[i + 1].Span.Start;
            var spanEnd = last ? end : boundary + 2;
            var span = Add(template, New(isType ? Kind.TemplateLiteralTypeSpan : Kind.TemplateSpan,
                atom.Span.Start + 2, spanEnd));
            var operand = Nodes(atom).Single();
            if (isType)
                span.TypeSlot = Add(span, Type(operand));
            else
                span.ExpressionSlot = Add(span, Expression(operand));
            var segment = New(last ? Kind.TemplateTail : Kind.TemplateMiddle, span.Children[0].End, spanEnd);
            var raw = text[End(atom)..boundary];
            template.TemplatePieces.Add(raw);
            segment.Text = TemplateText.Cook(raw);
            Add(span, segment);
        }
        return template;
    }

    private Node TaggedCall(Node tag, SyntaxNode template, int end, List<Node> typeArguments)
    {
        var tagged = New(Kind.TaggedTemplateExpression, tag.Pos, end);
        tagged.ExpressionSlot = Add(tagged, tag);
        if (typeArguments.Count != 0 || typeArguments is TypeArgumentList)
            tagged.TypeArgumentsList = AddList(tagged, typeArguments);
        tagged.TemplateSlotNode = Add(tagged, Template(template));
        PropagateOptionalChain(tagged, tag, questionDot: false);
        return tagged;
    }
}
