// Ported from microsoft/TypeScript (revision 502a981), tsc/internal/parser/parser.go,
// parser/jsdoc.go, scanner/scanner.go and tspath/extension.go. Copyright (c) Microsoft Corporation.
// Licensed under the Apache License, Version 2.0.
// Modified: apply the parser's inherited context to edges of the completed RDPG
// adapter tree. This is the context at finishNode, before binding adds any flags.

using Caldril.Core;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Ast;

internal sealed partial class AstBuilder
{
    private const NodeFlags ExpressionExcludesFlags = NodeFlags.DisallowInContext | NodeFlags.DecoratorContext;

    // tspath.getDeclarationFileExtensionFromNormalized also recognizes
    // arbitrary-extension declarations such as styles.d.css.ts.
    internal static bool IsDeclarationFileName(string path)
    {
        var name = path.AsSpan();
        name = name[(name.LastIndexOfAny('/', '\\') + 1)..];
        return name.EndsWith(".d.mts", StringComparison.Ordinal) || name.EndsWith(".d.cts", StringComparison.Ordinal) ||
            name.EndsWith(".ts", StringComparison.Ordinal) && name.Contains(".d.", StringComparison.Ordinal);
    }

    private void SetParserContext(SourceFile file, SyntaxTree tree)
    {
        if (file.IsDeclarationFile)
            file.Flags |= NodeFlags.Ambient;
        var hasJsDoc = text.Contains("/**", StringComparison.Ordinal);
        var reparseAwait = !file.IsDeclarationFile && file.ExternalModuleIndicator is not null &&
            text.Contains("await", StringComparison.Ordinal);
        var pending = new Stack<Node>();
        pending.Push(file);
        while (pending.TryPop(out var node))
        {
            CompilationBudget.Checkpoint();
            if (node.Kind is Kind.ImportType or Kind.ImportKeyword)
                file.Flags |= NodeFlags.PossiblyContainsDynamicImport;
            if (node.Kind == Kind.MetaProperty && node.OperatorKind == Kind.ImportKeyword)
            {
                if (node.NameSlot?.Text is not ("source" or "defer"))
                    file.Flags |= NodeFlags.PossiblyContainsImportMeta;
                else if (node.Parent?.Kind is Kind.CallExpression or Kind.ExpressionWithTypeArguments &&
                         node.Parent.ExpressionSlot == node)
                    file.Flags |= NodeFlags.PossiblyContainsDynamicImport;
            }
            if (hasJsDoc && CanHaveLeadingJsDoc(node.Kind))
                node.Flags |= JsDocFlags(node);
            foreach (var child in node.Children)
            {
                var context = ChildContext(node, child);
                if (reparseAwait && node == file && child != file.EndOfFileToken && NeedsAwaitReparse(child, tree))
                    context |= NodeFlags.AwaitContext;
                child.Flags |= context;
                pending.Push(child);
            }
        }
    }

    // parseToplevelStatement/reparseTopLevelAwait: only reparse the statements
    // in an external module that read 'await' as an identifier in the first pass.
    private bool NeedsAwaitReparse(Node statement, SyntaxTree tree)
    {
        if (!text.AsSpan(statement.Pos, statement.End - statement.Pos).Contains("await", StringComparison.Ordinal))
            return false;
        var pending = new Stack<Node>();
        pending.Push(statement);
        while (pending.TryPop(out var node))
        {
            CompilationBudget.Checkpoint();
            if (node.Kind == Kind.Identifier && node.Text == "await")
                return true;
            if (node.Kind == Kind.AwaitExpression)
            {
                // isAwaitExpression accepts a same-line identifier, keyword
                // or literal even before the module reparse.
                var token = Array.BinarySearch(tokenStarts, node.Pos);
                var start = token < 0 ? ~token : token;
                if (start < tree.Tokens.Length - 1 && ContextualWords.Candidate(tree.Tokens, start))
                    return true;
            }
            if (node.Kind is Kind.ImportDeclaration or Kind.ImportEqualsDeclaration or Kind.ExportDeclaration or
                Kind.ExportAssignment or Kind.EnumDeclaration or Kind.ModuleDeclaration or Kind.NamespaceExportDeclaration ||
                node.Kind == Kind.ClassDeclaration && (node.SyntacticModifierFlags & ModifierFlags.Ambient) != 0)
                continue;
            foreach (var child in node.Children)
            {
                if (node.BodySlot == child && child.Kind == Kind.Block && Utilities.IsFunctionLike(node))
                    continue;
                if ((ChildContext(node, child) & NodeFlags.AwaitContext) != 0)
                    continue;
                // parseBindingIdentifier and parsePropertyName save and
                // restore statementHasAwaitIdentifier. The initializer in
                // the same binding pattern can still trigger a reparse.
                if (node.PropertyNameSlot == child && node.Kind == Kind.BindingElement)
                    continue;
                if (node.NameSlot == child &&
                    (child.Kind == Kind.Identifier && node.Kind is Kind.Parameter or Kind.VariableDeclaration or
                        Kind.BindingElement or Kind.FunctionDeclaration or Kind.ClassDeclaration ||
                    node.Kind is Kind.MethodDeclaration or Kind.PropertyDeclaration or Kind.PropertyAssignment or
                        Kind.ShorthandPropertyAssignment or Kind.GetAccessor or Kind.SetAccessor or
                        Kind.MethodSignature or Kind.PropertySignature))
                    continue;
                pending.Push(child);
            }
        }
        return false;
    }

    private static NodeFlags SignatureContext(Node node)
    {
        if (node.Kind is not (Kind.ArrowFunction or Kind.FunctionDeclaration or Kind.FunctionExpression or Kind.MethodDeclaration))
            return NodeFlags.None;
        var flags = node.AsteriskTokenSlot is not null ? NodeFlags.YieldContext : NodeFlags.None;
        if ((node.SyntacticModifierFlags & ModifierFlags.Async) != 0)
            flags |= NodeFlags.AwaitContext;
        return flags;
    }

    private static NodeFlags ChildContext(Node parent, Node child)
    {
        // A dotted namespace's implicit export is synthesized outside finishNode.
        if ((child.Flags & NodeFlags.Reparsed) != 0)
            return NodeFlags.None;
        var flags = parent.Flags & NodeFlags.ContextFlags;
        if ((child.SyntacticModifierFlags & ModifierFlags.Ambient) != 0 &&
            child.Kind is Kind.PropertyDeclaration or Kind.MethodDeclaration or Kind.VariableStatement or
                >= Kind.FunctionDeclaration and <= Kind.ModuleDeclaration or Kind.ImportDeclaration or
                Kind.ImportEqualsDeclaration or Kind.ExportDeclaration or Kind.ExportAssignment or Kind.NamespaceExportDeclaration)
            flags |= NodeFlags.Ambient;
        switch (parent.Kind)
        {
            case Kind.ExportDeclaration or Kind.ExportAssignment:
                if (parent.ModifiersList?.Contains(child) != true)
                    flags |= NodeFlags.AwaitContext;
                break;
            case Kind.ClassDeclaration:
                if (parent.Parent?.Kind == Kind.SourceFile && (parent.SyntacticModifierFlags & ModifierFlags.Export) != 0 &&
                    (child.Kind == Kind.HeritageClause || Utilities.IsClassElement(child)))
                    flags |= NodeFlags.AwaitContext;
                break;
            case Kind.ClassStaticBlockDeclaration when child == parent.BodySlot:
                flags = (flags & ~NodeFlags.YieldContext) | NodeFlags.AwaitContext;
                break;
            case Kind.PropertyDeclaration when child == parent.InitializerSlot:
                flags &= ~(NodeFlags.TypeExcludesFlags | NodeFlags.DisallowInContext);
                break;
            case Kind.EnumDeclaration when child.Kind == Kind.EnumMember:
                flags &= ~NodeFlags.TypeExcludesFlags;
                break;
            case Kind.Parameter when parent.ModifiersList?.Contains(child) == true:
                // Parameter decorators are parsed in the outer await context.
                var function = parent.Parent!;
                flags &= ~NodeFlags.AwaitContext;
                if (function.Kind != Kind.IndexSignature)
                    flags |= function.Flags & NodeFlags.AwaitContext;
                if (function.Kind == Kind.FunctionDeclaration && (function.SyntacticModifierFlags & ModifierFlags.Export) != 0)
                    flags |= NodeFlags.AwaitContext;
                break;
            case Kind.WithStatement when child == parent.StatementSlot:
                flags |= NodeFlags.InWithStatement;
                break;
            case Kind.ForStatement or Kind.ForOfStatement or Kind.ForInStatement:
                if (child == parent.InitializerSlot && child.Kind != Kind.VariableDeclarationList)
                    flags |= NodeFlags.DisallowInContext;
                else if (child == parent.ExpressionSlot || child == parent.ConditionSlot || child == parent.IncrementorSlot)
                    flags &= ~ExpressionExcludesFlags;
                break;
            case Kind.VariableDeclarationList:
                if (parent.Parent?.Kind is Kind.ForStatement or Kind.ForInStatement or Kind.ForOfStatement)
                    flags |= NodeFlags.DisallowInContext;
                else
                    flags &= ~NodeFlags.DisallowInContext;
                break;
            case Kind.ObjectBindingPattern or Kind.ArrayBindingPattern:
            case Kind.EnumMember or Kind.PropertyAssignment when child == parent.InitializerSlot:
            case Kind.ShorthandPropertyAssignment when child == parent.ObjectAssignmentInitializerSlot:
            case Kind.ConditionalExpression when child == parent.WhenTrueSlot:
                flags &= ~NodeFlags.DisallowInContext;
                break;
            case Kind.Decorator:
                // A declare modifier applies to the decorator node, but its
                // expression is parsed before entering the new ambient context.
                if (parent.Parent is { } declaration && (declaration.SyntacticModifierFlags & ModifierFlags.Ambient) != 0 &&
                    declaration.Parent is { } container && (container.Flags & NodeFlags.Ambient) == 0)
                    flags &= ~NodeFlags.Ambient;
                flags |= NodeFlags.DecoratorContext;
                break;
            case Kind.ComputedPropertyName or Kind.ParenthesizedExpression:
            case Kind.ReturnStatement or Kind.ThrowStatement or Kind.WithStatement or Kind.IfStatement or
                Kind.DoStatement or Kind.WhileStatement or Kind.SwitchStatement or Kind.CaseClause when child == parent.ExpressionSlot:
            case Kind.ElementAccessExpression or Kind.CallExpression or Kind.NewExpression
                when child != parent.ExpressionSlot && child.Kind != Kind.QuestionDotToken && !Utilities.IsTypeNode(child):
            case Kind.TemplateSpan when child == parent.ExpressionSlot:
                flags &= ~ExpressionExcludesFlags;
                break;
            case Kind.ConditionalType when child == parent.ExtendsTypeSlot:
            case Kind.TypeParameter when parent.Parent?.Kind == Kind.InferType && child == parent.ConstraintSlot:
                flags |= NodeFlags.DisallowConditionalTypesContext;
                break;
        }

        if (Utilities.IsFunctionLike(parent) && parent.Kind != Kind.IndexSignature)
        {
            if (parent.Kind == Kind.FunctionExpression)
            {
                flags &= ~NodeFlags.DecoratorContext;
                if (child == parent.NameSlot)
                    flags |= SignatureContext(parent);
            }
            // Simple arrows create their one parameter from an identifier
            // parsed before consuming =>, without entering parseParameters.
            if (child == parent.BodySlot || child.Kind == Kind.Parameter && !IsSimpleArrowParameter(child))
            {
                flags = (flags & ~NodeFlags.TypeExcludesFlags) | SignatureContext(parent);
                if (child.Kind == Kind.Block)
                    flags &= ~NodeFlags.DecoratorContext;
            }
            if (child == parent.TypeSlot)
            {
                if (parent.Kind == Kind.FunctionDeclaration && (parent.SyntacticModifierFlags & ModifierFlags.Export) != 0)
                    flags |= NodeFlags.AwaitContext;
                flags &= ~NodeFlags.DisallowConditionalTypesContext;
            }
        }

        if (Utilities.IsTypeNode(child) && parent.Kind != Kind.HeritageClause)
        {
            // parseType clears Yield/Await. A predicate beginning with an
            // identifier parses that identifier before entering parseType.
            if (child.Kind != Kind.TypePredicate || child.Children.FirstOrDefault()?.Kind != Kind.Identifier)
                flags &= ~NodeFlags.TypeExcludesFlags;
            // parseTypeOperatorOrHigher clears the disallow flag on entry to
            // parsePostfixTypeOrHigher, even underneath an extends operand.
            if (child.Kind is not (Kind.UnionType or Kind.IntersectionType or Kind.InferType or
                Kind.TypeOperator or Kind.FunctionType or Kind.ConstructorType))
                flags &= ~NodeFlags.DisallowConditionalTypesContext;
        }
        return flags;
    }

    private static bool IsSimpleArrowParameter(Node node) =>
        node.Parent is { Kind: Kind.ArrowFunction, ParametersList.Count: 1 } arrow &&
        (node.Pos == arrow.Pos || arrow.ModifiersList is [var modifier] && node.Pos == modifier.End);

    private static bool CanHaveLeadingJsDoc(Kind kind) => kind is
        >= Kind.Block and <= Kind.VariableDeclaration or >= Kind.FunctionDeclaration and <= Kind.ModuleDeclaration or
        Kind.EndOfFile or Kind.CaseClause or Kind.DefaultClause or Kind.CaseBlock or Kind.ClassExpression or
        Kind.SemicolonClassElement or Kind.ClassStaticBlockDeclaration or Kind.PropertyDeclaration or Kind.EnumMember or
        Kind.ImportDeclaration or Kind.ImportEqualsDeclaration or Kind.ExportAssignment or Kind.NamespaceExportDeclaration or
        Kind.ExportDeclaration or Kind.ExportSpecifier or Kind.Parameter or Kind.PropertySignature or Kind.NamedTupleMember or
        Kind.ParenthesizedExpression or Kind.SpreadAssignment or Kind.PropertyAssignment or Kind.ShorthandPropertyAssignment ||
        Utilities.IsFunctionLikeKind(kind);

    private NodeFlags JsDocFlags(Node node)
    {
        var pos = node.Pos;
        // Scan only the leading trivia of eligible nodes. A comment inside a
        // string literal, a line comment or another block cannot attach.
        var index = Array.BinarySearch(tokenEnds, pos);
        // A node that starts where no token ends has no comment to look for.
        if (pos != 0 && index < 0)
            return NodeFlags.None;
        var next = pos == 0 ? 0 : index + 1;
        var end = next < tokenStarts.Length ? tokenStarts[next] : text.Length;
        if (end <= pos)
            return NodeFlags.None;
        // Parenthesized expression statements leave the comment on the
        // expression. Simple arrows never call parseParameter.
        if (node.Kind == Kind.ExpressionStatement && end < text.Length && text[end] == '(' ||
            node.Kind == Kind.Parameter && IsSimpleArrowParameter(node))
            return NodeFlags.None;
        var trivia = text.AsSpan(pos, end - pos);
        // The line that names the program to run it with comes before any comment.
        if (pos == 0 && trivia.StartsWith("#!", StringComparison.Ordinal))
            trivia = trivia.IndexOfAny('\n', '\r') is >= 0 and var line ? trivia[line..] : [];
        var result = NodeFlags.None;
        while (TakeJsDocComment(ref trivia) is { IsEmpty: false } comment)
        {
            result |= NodeFlags.HasJSDoc;
            while (comment.IndexOf("@deprecated", StringComparison.Ordinal) is var start && start >= 0)
            {
                comment = comment[(start + "@deprecated".Length)..];
                if (comment.IsEmpty || comment[0] is ' ' or '\t' or '\n' or '\r' or '}' or '*')
                    return result | NodeFlags.PossiblyContainsDeprecatedTag;
            }
        }
        return result;
    }

    // Read only actual documentation comments, both for the parser's flags
    // and for links resolved by the checker. The caller bounds the leading trivia.
    internal static ReadOnlySpan<char> TakeJsDocComment(ref ReadOnlySpan<char> trivia)
    {
        while (trivia.IndexOf('/') is var slash && slash >= 0)
        {
            trivia = trivia[slash..];
            if (trivia.StartsWith("//", StringComparison.Ordinal))
            {
                var newline = trivia.IndexOfAny("\r\n\u2028\u2029");
                if (newline < 0)
                    break;
                trivia = trivia[newline..];
                continue;
            }
            if (!trivia.StartsWith("/*", StringComparison.Ordinal))
                break;
            var close = trivia[2..].IndexOf("*/", StringComparison.Ordinal);
            if (close < 0)
                break;
            var comment = trivia[..(close + 4)];
            trivia = trivia[comment.Length..];
            if (comment.Length > 4 && comment[2] == '*')
                return comment;
        }
        return default;
    }
}
