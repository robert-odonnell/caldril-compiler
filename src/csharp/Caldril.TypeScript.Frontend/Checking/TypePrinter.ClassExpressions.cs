// Ported from microsoft/TypeScript (revision 502a981):
// tsc/internal/printer/printer.go (emitClassExpression, emitPropertyDeclaration,
// LFClassMembers) and tsc/internal/checker/printer.go (typeToStringEx,
// signatureToStringEx).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: emit the member list directly when a computed name reads a
// property of a class expression. Preserve source spelling for other expressions.
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

internal sealed partial class Checker
{
    private sealed partial class NodeBuilder
    {
        private string ComputedNameExpressionText(Node expression)
        {
            if (forAnnotation)
                return ExpressionText(expression);

            var receiver = expression;
            while (receiver.Kind is Kind.PropertyAccessExpression or Kind.ElementAccessExpression or Kind.ParenthesizedExpression &&
                receiver.Expression() is { } inner)
                receiver = inner;
            if (receiver.Kind != Kind.ClassExpression)
                return ExpressionText(expression);

            var source = GetSourceFileOfNode(expression).SourceText;
            var start = SkipTriviaAt(source, expression.Pos);
            var result = new StringBuilder();
            result.Append(source.AsSpan(start, SkipTriviaAt(source, receiver.Pos) - start));
            foreach (var modifier in receiver.Modifiers() ?? [])
                result.Append(ExpressionText(modifier)).Append(' ');
            result.Append("class");
            if (receiver.Name() is { } name)
                result.Append(' ').Append(ExpressionText(name));
            if (receiver.TypeParameters().Count > 0)
                result.Append('<').AppendJoin(", ", receiver.TypeParameters().Select(ExpressionText)).Append('>');
            foreach (var clause in receiver.HeritageClausesList ?? [])
                result.Append(' ').Append(ExpressionText(clause));
            result.Append(" {");

            // The signature writer turns each line break into a space. The
            // type writer always indents, even when its newline string is empty.
            var line = writingSignature ? " " : (flags & TypeFormatFlags.MultilineObjectLiterals) != 0 ? "\n" : "";
            foreach (var member in receiver.Members())
            {
                result.Append(line);
                if (!writingSignature)
                    result.Append("    ");
                if (member.Kind != Kind.PropertyDeclaration || member.Name() is not { } field)
                {
                    result.Append(ExpressionText(member));
                    continue;
                }
                foreach (var modifier in member.Modifiers() ?? [])
                    result.Append(ExpressionText(modifier)).Append(' ');
                result.Append(ExpressionText(field));
                if (member.PostfixToken() is { } postfix)
                    result.Append(ExpressionText(postfix));
                if (member.Type() is { } type)
                    result.Append(": ").Append(ExpressionText(type));
                if (member.Initializer() is { } value)
                    result.Append(" = ").Append(ExpressionText(value));
                result.Append(';');
            }
            return result.Append(line).Append('}').Append(source.AsSpan(receiver.End, expression.End - receiver.End)).ToString();
        }
    }
}
