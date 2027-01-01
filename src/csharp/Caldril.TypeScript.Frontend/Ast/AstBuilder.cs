using System.Globalization;
using System.Text;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Ast;

// The adapter from the RDPG parse tree (Syntax/SyntaxTree.cs, rules of
// components/caldril-compiler/grammar/TypeScript.ebnf) to the upstream-shaped AST the ported binder reads.
// This file is ours, not a translation: it decides, rule by rule, which upstream node kind
// a grammar shape is, and computes what the grammar does not give directly:
//   - positions as upstream counts them (Pos is the full start, leading trivia included,
//     so it is the end of the previous token; End is the end of the node's last token);
//   - parent pointers (one pass at the end);
//   - node flags (Let, Const, Using, OptionalChain, Ambient) and modifier flags;
//   - constructors, shorthand properties, omitted array elements and optional chains;
//   - the external module indicator.
// The grammar's own wrapper rules (__syn_* groups, Statement, Declaration, Atom, ...) have
// no upstream counterpart and are looked through. Every successful conversion has a concrete upstream kind.
// A missing rule is an adapter defect, never a partially modelled subtree.
internal sealed partial class AstBuilder
{
    private readonly string text;
    private bool javaScript;
    private readonly int[] tokenStarts;
    private readonly int[] tokenEnds;

    private int lastToken;   // the index FullStart found last

    private AstBuilder(SyntaxTree tree, string text)
    {
        this.text = text;
        var tokens = tree.Tokens.Where(static token => token.Kind != TokenKind.EndOfInput).ToArray();
        tokenStarts = [.. tokens.Select(static token => token.Span.Start)];
        tokenEnds = [.. tokens.Select(static token => token.Span.Start + token.Span.Length)];
    }

    // `asWritten` leaves the calls of `Object.assign` as they are, for one who describes the source and does not lower it.
    public static SourceFile Build(string fileName, string text, SyntaxTree tree, bool asWritten = false)
    {
        var builder = new AstBuilder(tree, text) { javaScript = SyntaxParser.IsJavaScript(fileName) };
        var file = builder.Program(fileName, tree.Root);
        file.IsDeclarationFile = IsDeclarationFileName(fileName);
        if (!file.IsDeclarationFile && !asWritten)
            ObjectAssignCalls.Rewrite(file);
        SetParents(file);
        file.ExternalModuleIndicator = file.Statements().FirstOrDefault(IsAnExternalModuleIndicatorNode) ?? builder.firstImportMeta;
        // ast/parseoptions.go, getExternalModuleIndicator. A declaration
        // file remains ambient unless it has an explicit module indicator.
        if (file.ExternalModuleIndicator is null && !file.IsDeclarationFile)
        {
            if (tree.ModuleOptions.Jsx)
                file.ExternalModuleIndicator = builder.firstJsxTag;
            if (tree.ModuleOptions.Force)
                file.ExternalModuleIndicator ??= file;
        }
        builder.SetParserContext(file, tree);
        return file;
    }

    // Upstream parser's isAnExternalModuleIndicatorNode, for the statements the profile has.
    private static bool IsAnExternalModuleIndicatorNode(Node node) =>
        Utilities.HasSyntacticModifier(node, ModifierFlags.Export) ||
        node.Kind is Kind.ImportDeclaration or Kind.ExportAssignment or Kind.ExportDeclaration ||
        node.Kind == Kind.ImportEqualsDeclaration && node.ModuleSpecifierSlot?.Kind == Kind.ExternalModuleReference;

    private static void SetParents(Node node, int depth = 1)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        // Flat suffix lists in the grammar become nested AST nodes (for example, T[][]).
        if (depth > SyntaxParser.NestingLimit)
            throw new Caldril.Core.ResourceLimitException($"AST nesting exceeds the limit of {SyntaxParser.NestingLimit}.");
        // Follow exactly the binary left edges handled iteratively by Operation.
        // Comma lists become nested here, so keep charging them to the AST limit.
        while (true)
        {
            var left = node is { Kind: Kind.BinaryExpression, OperatorTokenSlot.Kind: not Kind.CommaToken,
                LeftSlot: { Kind: Kind.BinaryExpression } operand } ? operand : null;
            foreach (var child in node.Children)
            {
                child.Parent = node;
                if (child != left)
                    SetParents(child, depth + 1);
            }
            if (left is null)
                return;
            CompilationBudget.Checkpoint();
            node = left;
        }
    }

    // ---- positions and elements ----------------------------------------------------

    // The end of the last token before `start`, which is where upstream's scanner began
    // the token at `start` (its full start); 0 for the first token.
    private int FullStart(int start)
    {
        // The nodes are built nearly in source order, so the token is usually the
        // one found last or one just after it.
        var index = lastToken;
        for (var step = 0; step < 4 && index < tokenStarts.Length && tokenStarts[index] < start; step++)
            index++;
        if (index < tokenStarts.Length && tokenStarts[index] < start || index > 0 && tokenStarts[index - 1] >= start)
        {
            index = Array.BinarySearch(tokenStarts, start);
            if (index < 0)
                index = ~index;
        }
        lastToken = index;
        // Inside a split token (for example the second '<' in F<<T>() => T>),
        // the next logical token starts before the original lexer token ends.
        return index == 0 ? 0 : Math.Min(start, tokenEnds[index - 1]);
    }

    private int Pos(SyntaxNode node) => FullStart(node.Span.Start);

    private int Pos(SyntaxToken token) => FullStart(token.Span.Start);

    private static int End(SyntaxNode node) => node.Span.Start + node.Span.Length;

    private static int End(SyntaxToken token) => token.Span.Start + token.Span.Length;

    private static bool IsSynthetic(NodeKind kind) => SyntaxNode.IsSyntheticKind(kind);

    // The children of a node with the grammar's synthetic groups expanded in place.
    private static List<SyntaxElement> Elements(SyntaxNode node)
    {
        var result = new List<SyntaxElement>();
        Expand(node, result);
        return result;

        static void Expand(SyntaxNode node, List<SyntaxElement> result)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            foreach (ref readonly var child in node.Children.AsSpan())
            {
                if (child.Node is { } inner && IsSynthetic(inner.Kind))
                    Expand(inner, result);
                else
                    result.Add(child);
            }
        }
    }

    private static List<SyntaxNode> Nodes(SyntaxNode node)
    {
        var result = new List<SyntaxNode>();
        Expand(node, result);
        return result;

        static void Expand(SyntaxNode node, List<SyntaxNode> result)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            foreach (ref readonly var child in node.Children.AsSpan())
                if (child.Node is { } inner)
                {
                    if (IsSynthetic(inner.Kind))
                        Expand(inner, result);
                    else
                        result.Add(inner);
                }
        }
    }

    // Find and HasToken look through the same elements without making a list of them.
    private static SyntaxNode? Find(SyntaxNode node, NodeKind kind)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var child in node.Children)
            if (child.Node is { } inner && (IsSynthetic(inner.Kind) ? Find(inner, kind) : inner.Kind == kind ? inner : null) is { } found)
                return found;
        return null;
    }

    private static bool HasToken(SyntaxNode node, string spelling)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var child in node.Children)
            if (child.Node is { } inner ? IsSynthetic(inner.Kind) && HasToken(inner, spelling) : child.Token.Text == spelling)
                return true;
        return false;
    }

    private static SyntaxToken? FirstToken(SyntaxNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        foreach (var element in node.Children)
        {
            if (element.Node is null)
                return element.Token;
            if (FirstToken(element.Node) is { } token)
                return token;
        }
        return null;
    }

    // The single token under a name rule (Identifier, KeywordName, IdentifierName, ...).
    private static SyntaxToken OnlyToken(SyntaxNode node)
    {
        var token = FirstToken(node) ?? throw Unsupported(node, "empty name");
        return token;
    }

    // A grammar shape the adapter has no case for: every shape the grammar produces where these
    // stand is built, so reaching one is a defect of the adapter, reported as one.
    private static UnsupportedSyntaxException Unsupported(SyntaxNode node, string? detail = null) =>
        new(node.Kind.ToString(), detail) { Span = node.Span, Diagnostic = InternalDiagnostic(node.Kind.ToString(), detail) };

    private static string InternalDiagnostic(string rule, string? detail) =>
        $"Internal error in the new TypeScript compiler: the AST adapter has no case for the grammar's {rule}{(detail is null ? "" : $" ({detail})")}.";

    // Invalid TypeScript the grammar accepts and upstream's own checks refuse: refused here,
    // with TypeScript's error (TS1005), since the adapter would have no node to give the checks.
    private static UnsupportedSyntaxException Invalid(SyntaxNode node, string detail, string message) =>
        new(node.Kind.ToString(), detail) { Span = node.Span, Diagnostic = message, InvalidSource = true };

    private static Node New(Kind kind, int pos, int end) => new(kind, pos, end);

    private Node New(Kind kind, SyntaxNode node) => new(kind, Pos(node), End(node));

    private Node New(Kind kind, SyntaxToken token) => new(kind, Pos(token), End(token));

    private static Node Add(Node parent, Node child)
    {
        parent.Children.Add(child);
        return child;
    }

    private static Node? AddOptional(Node parent, Node? child)
    {
        if (child is not null)
            parent.Children.Add(child);
        return child;
    }

    private static List<Node> AddList(Node parent, List<Node> children)
    {
        parent.Children.AddRange(children);
        return children;
    }

    // ---- program and statements ----------------------------------------------------

    private SourceFile Program(string fileName, SyntaxNode program)
    {
        var file = new SourceFile(fileName, text);
        var statements = new List<Node>();
        foreach (var child in Nodes(program))
            statements.Add(Statement(child));
        file.StatementsList = AddList(file, statements);
        var lastEnd = tokenEnds.Length == 0 ? 0 : tokenEnds[^1];
        file.ImportTypes = importTypes;
        file.EndOfFileToken = Add(file, New(Kind.EndOfFile, lastEnd, text.Length));
        return file;
    }

    private Node Statement(SyntaxNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case NodeKind.Statement:
                return Statement(Nodes(node).Single());
            case NodeKind.Block:
            case NodeKind.FunctionBody:
            case NodeKind.ModuleBlock:
                return Block(node);
            case NodeKind.Declaration:
                return Declaration(Nodes(node).Single(), [], null);
            case NodeKind.ImportDeclaration:
                return ImportDeclaration(node, [], null);
            case NodeKind.ExportDeclaration:
                return ExportDeclaration(node, [], null);
            case NodeKind.EmptyStatement:
                return New(Kind.EmptyStatement, node);
            case NodeKind.ExpressionStatement:
            case NodeKind.KeywordExpressionStatement:
            {
                var statement = New(Kind.ExpressionStatement, node);
                statement.ExpressionSlot = Add(statement, Expression(Nodes(node)[0]));
                return statement;
            }
            case NodeKind.IfStatement:
            {
                var statement = New(Kind.IfStatement, node);
                var nodes = Nodes(node);
                statement.ExpressionSlot = Add(statement, Expression(nodes[0]));
                statement.StatementSlot = Add(statement, Statement(nodes[1]));
                if (nodes.Count > 2)
                    statement.ElseStatementSlot = Add(statement, Statement(nodes[2]));
                return statement;
            }
            case NodeKind.IterationStatement:
                return Iteration(node);
            case NodeKind.ContinueStatement:
            case NodeKind.BreakStatement:
            {
                var statement = New(node.Kind == NodeKind.ContinueStatement ? Kind.ContinueStatement : Kind.BreakStatement, node);
                if (Find(node, NodeKind.SameLineIdentifier) is { } label)
                    statement.LabelSlot = Add(statement, Identifier(OnlyToken(label)));
                return statement;
            }
            case NodeKind.ReturnStatement:
            {
                var statement = New(Kind.ReturnStatement, node);
                if (Find(node, NodeKind.SameLineExpression) is { } value)
                    statement.ExpressionSlot = Add(statement, Expression(Nodes(value).Single()));
                return statement;
            }
            case NodeKind.ThrowWithoutOperand:
            {
                // The checker recognizes the missing operand by its zero-width
                // identifier. Leave the following statement intact.
                var end = End(Elements(node)[0].Token);
                var statement = New(Kind.ThrowStatement, Pos(node), end);
                statement.ExpressionSlot = Add(statement, New(Kind.Identifier, end, end));
                return statement;
            }
            case NodeKind.ThrowStatement:
            {
                var statement = New(Kind.ThrowStatement, node);
                statement.ExpressionSlot = Add(statement, Expression(Nodes(node)[0]));
                return statement;
            }
            case NodeKind.TryStatement:
                return Try(node);
            case NodeKind.SwitchStatement:
                return Switch(node);
            case NodeKind.DebuggerStatement:
                return New(Kind.DebuggerStatement, node);
            case NodeKind.LabelledStatement:
            {
                var statement = New(Kind.LabeledStatement, node);
                var nodes = Nodes(node);
                var labelToken = Elements(node)[0] is { Node: null } first ? first.Token : OnlyToken(nodes[0]);
                statement.LabelSlot = Add(statement, Identifier(labelToken));
                statement.StatementSlot = Add(statement, Statement(nodes[^1]));
                return statement;
            }
            case NodeKind.WithStatement:
            {
                var statement = New(Kind.WithStatement, node);
                var parts = Nodes(node);
                statement.ExpressionSlot = Add(statement, Expression(parts[0]));
                statement.StatementSlot = Add(statement, Statement(parts[1]));
                return statement;
            }
            default:
                throw Unsupported(node);
        }
    }

    private Node Block(SyntaxNode node)
    {
        var block = New(node.Kind == NodeKind.ModuleBlock ? Kind.ModuleBlock : Kind.Block, node);
        block.StatementsList = AddList(block, [.. Nodes(node).Select(Statement)]);
        return block;
    }

    private Node Iteration(SyntaxNode node)
    {
        var elements = Elements(node);
        var keyword = elements[0].Token.Text;
        var nodes = Nodes(node);
        switch (keyword)
        {
            case "do":
            {
                var statement = New(Kind.DoStatement, node);
                statement.StatementSlot = Add(statement, Statement(nodes[0]));
                statement.ExpressionSlot = Add(statement, Expression(nodes[1]));
                return statement;
            }
            case "while":
            {
                var statement = New(Kind.WhileStatement, node);
                statement.ExpressionSlot = Add(statement, Expression(nodes[0]));
                statement.StatementSlot = Add(statement, Statement(nodes[1]));
                return statement;
            }
        }

        // for [await] ( ForHead ) Statement
        var head = nodes.Single(static child => child.Kind is NodeKind.ForHead or NodeKind.ForAwaitHead);
        var body = nodes[^1];
        var headNodes = Nodes(head);
        var tail = headNodes.FirstOrDefault(static child => child.Kind is NodeKind.ForTail or NodeKind.ForOfTail);
        Node? initializer = null;
        Node? statementNode;
        if (headNodes.FirstOrDefault() is { Kind: NodeKind.ForInHead } forIn)
        {
            statementNode = New(Kind.ForInStatement, node);
            var parts = Nodes(forIn);
            var start = Nodes(parts[0]);
            statementNode.InitializerSlot = Add(statementNode, start.Count == 2
                ? VariableDeclarationList(start[0], start[1]) : Expression(start.Single()));
            statementNode.ExpressionSlot = Add(statementNode, Expression(parts[1]));
            statementNode.StatementSlot = Add(statementNode, Statement(body));
            return statementNode;
        }
        if (headNodes.FirstOrDefault() is { Kind: NodeKind.ForInitializer } first)
        {
            var parts = Nodes(first);
            if (parts[0].Kind is NodeKind.ForUsingHead or NodeKind.ForEmptyHead)
                parts = Nodes(parts[0]);
            initializer = parts[0].Kind is NodeKind.VarModifier or NodeKind.UsingModifier
                ? VariableDeclarationList(parts[0], parts.ElementAtOrDefault(1))
                : CommaSequence(Elements(first));
        }
        if (tail is null)
            throw Unsupported(head, "for head without a tail");
        var tailElements = Elements(tail);
        var awaitModifier = elements.Any(static element => element.Node is null && element.Token.Text == "await");
        switch (tailElements[0].Token.Text)
        {
            case ";":
            {
                statementNode = New(Kind.ForStatement, node);
                statementNode.InitializerSlot = AddOptional(statementNode, initializer);
                // ";", [ Expression ], ";", [ Expression ]
                var second = tailElements.FindIndex(1, static element => element.Node is null && element.Token.Text == ";");
                statementNode.ConditionSlot = AddOptional(statementNode, CommaSequence(tailElements[1..second]));
                statementNode.IncrementorSlot = AddOptional(statementNode, CommaSequence(tailElements[(second + 1)..]));
                break;
            }
            case "in":
                statementNode = New(Kind.ForInStatement, node);
                statementNode.InitializerSlot = AddOptional(statementNode, initializer);
                statementNode.ExpressionSlot = Add(statementNode, CommaSequence(tailElements[1..])!);
                break;
            case "of":
                statementNode = New(Kind.ForOfStatement, node);
                if (awaitModifier)
                    Add(statementNode, New(Kind.AwaitKeyword, elements.First(static element => element.Node is null && element.Token.Text == "await").Token));
                statementNode.InitializerSlot = AddOptional(statementNode, initializer);
                statementNode.ExpressionSlot = Add(statementNode, CommaSequence(tailElements[1..])!);
                break;
            default:
                throw Unsupported(node);
        }
        statementNode.StatementSlot = Add(statementNode, Statement(body));
        return statementNode;
    }

    // Operands separated by commas (an Expression node, or one the parser inlined): the
    // left-associative comma expression, or null when there are none.
    private Node? CommaSequence(List<SyntaxElement> elements)
    {
        Node? result = null;
        SyntaxToken? comma = null;
        foreach (var element in elements)
        {
            if (element.Node is null)
            {
                comma = element.Token;
                continue;
            }
            var operand = Expression(element.Node);
            result = result is null ? operand : Binary(result, comma!.Value, operand);
        }
        return result;
    }

    private Node Try(SyntaxNode node)
    {
        var statement = New(Kind.TryStatement, node);
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.Block:
                    statement.BodySlot = Add(statement, Block(child));     // tryBlock
                    break;
                case NodeKind.CatchClause:
                {
                    var clause = New(Kind.CatchClause, child);
                    var parts = Nodes(child);
                    if (parts.FirstOrDefault(static part => part.Kind == NodeKind.BindingTarget) is { } target)
                    {
                        var variable = New(Kind.VariableDeclaration, Pos(target), End(target));
                        variable.NameSlot = Add(variable, BindingName(target));
                        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.TypeAnnotation) is { } annotation)
                        {
                            variable.TypeSlot = Add(variable, TypeAnnotation(annotation));
                            variable.End = variable.TypeSlot.End;
                        }
                        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.CatchInitializer) is { } initializer)
                        {
                            variable.InitializerSlot = Add(variable, InitializerExpression(Nodes(initializer).Single()));
                            variable.End = variable.InitializerSlot.End;
                        }
                        clause.VariableDeclarationSlot = Add(clause, variable);
                    }
                    clause.BodySlot = Add(clause, Block(parts[^1]));       // block
                    statement.CatchClauseSlot = Add(statement, clause);
                    break;
                }
                case NodeKind.FinallyClause:
                    statement.FinallyBlockSlot = Add(statement, Block(Nodes(child).Single()));
                    break;
            }
        }
        return statement;
    }

    private Node Switch(SyntaxNode node)
    {
        var statement = New(Kind.SwitchStatement, node);
        var elements = Elements(node);
        var nodes = Nodes(node);
        statement.ExpressionSlot = Add(statement, Expression(nodes[0]));
        var openBrace = elements.First(static element => element.Node is null && element.Token.Text == "{").Token;
        var caseBlock = New(Kind.CaseBlock, Pos(openBrace), End(node));
        var clauses = new List<Node>();
        foreach (var clauseSyntax in nodes.Skip(1))
        {
            var clauseElements = Elements(clauseSyntax);
            var isDefault = clauseElements[0].Token.Text == "default";
            var clause = New(isDefault ? Kind.DefaultClause : Kind.CaseClause, clauseSyntax);
            var clauseNodes = Nodes(clauseSyntax);
            var statements = clauseNodes;
            if (!isDefault)
            {
                clause.ExpressionSlot = Add(clause, Expression(clauseNodes[0]));
                statements = clauseNodes.Skip(1).ToList();
            }
            clause.StatementsList = AddList(clause, [.. statements.Select(Statement)]);
            clauses.Add(clause);
        }
        caseBlock.ClausesList = AddList(caseBlock, clauses);
        statement.BodySlot = Add(statement, caseBlock);   // caseBlock
        return statement;
    }

    // ---- declarations and modifiers ------------------------------------------------

    private Node Modifier(SyntaxToken token)
    {
        var kind = token.Text switch
        {
            "export" => Kind.ExportKeyword,
            "default" => Kind.DefaultKeyword,
            "declare" => Kind.DeclareKeyword,
            "abstract" => Kind.AbstractKeyword,
            "async" => Kind.AsyncKeyword,
            "public" => Kind.PublicKeyword,
            "private" => Kind.PrivateKeyword,
            "protected" => Kind.ProtectedKeyword,
            "static" => Kind.StaticKeyword,
            "readonly" => Kind.ReadonlyKeyword,
            "accessor" => Kind.AccessorKeyword,
            "override" => Kind.OverrideKeyword,
            "const" => Kind.ConstKeyword,
            "in" => Kind.InKeyword,
            "out" => Kind.OutKeyword,
            _ => throw new UnsupportedSyntaxException("Modifier", token.Text) { Span = token.Span, Diagnostic = InternalDiagnostic("Modifier", token.Text) },
        };
        return New(kind, token);
    }

    private static ModifierFlags ModifierToFlag(Kind kind) => kind switch
    {
        Kind.AbstractKeyword => ModifierFlags.Abstract,
        Kind.AccessorKeyword => ModifierFlags.Accessor,
        Kind.AsyncKeyword => ModifierFlags.Async,
        Kind.ConstKeyword => ModifierFlags.Const,
        Kind.DeclareKeyword => ModifierFlags.Ambient,
        Kind.DefaultKeyword => ModifierFlags.Default,
        Kind.Decorator => ModifierFlags.Decorator,
        Kind.ExportKeyword => ModifierFlags.Export,
        Kind.InKeyword => ModifierFlags.In,
        Kind.PublicKeyword => ModifierFlags.Public,
        Kind.PrivateKeyword => ModifierFlags.Private,
        Kind.ProtectedKeyword => ModifierFlags.Protected,
        Kind.ReadonlyKeyword => ModifierFlags.Readonly,
        Kind.OutKeyword => ModifierFlags.Out,
        Kind.OverrideKeyword => ModifierFlags.Override,
        Kind.StaticKeyword => ModifierFlags.Static,
        _ => ModifierFlags.None,
    };

    // Puts the modifiers first among the node's children and sets its modifier flags.
    private static void SetModifiers(Node node, List<Node> modifiers)
    {
        if (modifiers.Count == 0)
            return;
        node.ModifiersList = modifiers;
        node.Children.InsertRange(0, modifiers);
        foreach (var modifier in modifiers)
            node.SyntacticModifierFlags |= ModifierToFlag(modifier.Kind);
        node.Pos = Math.Min(node.Pos, modifiers[0].Pos);
    }

    // A declaration with the modifiers that precede it (export, default, declare, ...).
    private Node Declaration(SyntaxNode node, List<Node> modifiers, int? pos)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        Node result;
        switch (node.Kind)
        {
            case NodeKind.Declaration:
            case NodeKind.ModifiedBody:
            case NodeKind.DeclaredBody:
            case NodeKind.ExportDefaultBody:
                return Declaration(Nodes(node).Single(), modifiers, pos);
            case NodeKind.VariableStatement:
            {
                var parts = Nodes(node);
                result = New(Kind.VariableStatement, node);
                result.DeclarationListSlot = Add(result, VariableDeclarationList(parts[0], parts[1]));
                break;
            }
            case NodeKind.UsingStatement:
            {
                var parts = Nodes(node);
                result = New(Kind.VariableStatement, node);
                result.DeclarationListSlot = Add(result, VariableDeclarationList(parts[0], parts[1]));
                break;
            }
            case NodeKind.EmptyVariableStatement:
            {
                // `var;` / `const;`: upstream parses a VariableStatement whose list is empty.
                var keyword = Elements(node)[0].Token;
                result = New(Kind.VariableStatement, node);
                var list = New(Kind.VariableDeclarationList, keyword);
                list.Flags |= keyword.Text == "const" ? NodeFlags.Const : NodeFlags.None;
                list.DeclarationsList = [];
                result.DeclarationListSlot = Add(result, list);
                break;
            }
            case NodeKind.FunctionDeclaration:
            case NodeKind.DefaultFunctionDeclaration:
                result = Function(node, Kind.FunctionDeclaration);
                break;
            case NodeKind.AsyncFunctionDeclaration:
            case NodeKind.DefaultAsyncFunctionDeclaration:
            case NodeKind.AbstractClassDeclaration:
            {
                var keyword = Elements(node)[0].Token;
                return Declaration(Nodes(node).Single(), [.. modifiers, Modifier(keyword)], pos ?? Pos(keyword));
            }
            case NodeKind.ClassDeclaration:
                result = Class(node, Kind.ClassDeclaration);
                break;
            case NodeKind.InterfaceDeclaration:
                result = Interface(node);
                break;
            case NodeKind.TypeAliasDeclaration:
            case NodeKind.LineBrokenTypeAlias:
                result = TypeAlias(node);
                break;
            case NodeKind.EnumDeclaration:
                result = EnumDeclaration(node, ref modifiers);
                break;
            case NodeKind.DeclareDeclaration:
            {
                var keyword = Elements(node)[0].Token;
                return Declaration(Nodes(node).Single(), [.. modifiers, Modifier(keyword)], pos ?? Pos(keyword));
            }
            case NodeKind.ModifiedDeclaration:
            case NodeKind.ExportedModifiedDeclaration:
            {
                var parts = Nodes(node);
                var run = Elements(parts[0]);
                var collected = new List<Node>(modifiers);
                foreach (var element in run)
                {
                    if (element.Node is null || element.Node.Kind is NodeKind.SameLine or NodeKind.NoLineBreak)
                        continue;
                    var word = element.Node;
                    if (word.Kind == NodeKind.Decorator)
                    {
                        collected.Add(Decorator(word));
                        continue;
                    }
                    var token = OnlyToken(word);
                    collected.Add(Modifier(token));
                }
                var body = parts[1];
                if (Nodes(body).Single() is { Kind: NodeKind.ImportDeclaration or NodeKind.ExportDeclaration } inner)
                {
                    return inner.Kind == NodeKind.ImportDeclaration
                        ? ImportDeclaration(inner, collected, pos ?? collected[0].Pos)
                        : ExportDeclaration(inner, collected, pos ?? collected[0].Pos);
                }
                return Declaration(body, collected, pos ?? (collected.Count > 0 ? collected[0].Pos : null));
            }
            case NodeKind.DecoratedClassDeclaration:
                return DecoratedClass(node, modifiers, pos);
            case NodeKind.NamespaceDeclaration:
                result = ModuleDeclaration(node);
                break;
            case NodeKind.GlobalAugmentation:
                return Declaration(Nodes(node).Single(), modifiers, pos);
            case NodeKind.GlobalDeclaration:
                result = GlobalDeclaration(node);
                break;
            case NodeKind.ImportDeclaration:
                return ImportDeclaration(node, modifiers, pos);
            case NodeKind.ExportDeclaration:
                return ExportDeclaration(node, modifiers, pos);
            default:
                throw Unsupported(node);
        }
        SetModifiers(result, modifiers);
        if (pos is { } start)
            result.Pos = Math.Min(result.Pos, start);
        return result;
    }

    // NamespaceDeclaration = ( "namespace" | "module" ), ( NamespaceName | $StringLiteral, [ ModuleAttributes ] ),
    //                       ( ModuleBlock | ";" | ImplicitEos )
    // Upstream's parser (parseModuleOrNamespaceDeclaration) makes `namespace A.B.C { }` a chain
    // of ModuleDeclarations: each inner one starts after its dot, carries a zero-width implicit
    // `export` modifier, and has the next as its body; the last has the block. The keyword is
    // kept in OperatorKind (ModuleDeclaration.Keyword).
    private Node ModuleDeclaration(SyntaxNode node)
    {
        var elements = Elements(node);
        var keyword = elements[0].Token;
        var keywordKind = keyword.Text == "namespace" ? Kind.NamespaceKeyword : Kind.ModuleKeyword;
        var block = Find(node, NodeKind.ModuleBlock);
        if (Find(node, NodeKind.NamespaceName) is { } dotted)
        {
            if (block is null)
                throw Invalid(node, "namespace without a body", "'{' expected.");
            var parts = Elements(dotted);
            return NamespaceChain(parts, 0, Pos(keyword), End(node), keywordKind, block);
        }
        // Ambient external module: `module "m" { }` or `module "m";`.
        var declaration = New(Kind.ModuleDeclaration, node);
        declaration.OperatorKind = Kind.ModuleKeyword;
        var nameToken = elements.First(static element => element.Node is null && element.Token.Kind == TokenKind.StringLiteral).Token;
        declaration.NameSlot = Add(declaration, Literal(nameToken));
        if (Find(node, NodeKind.ModuleAttributes) is { } attributes)
            declaration.ModuleAttributesSlot = Add(declaration, Type(Nodes(attributes).Single()));
        if (block is not null)
            declaration.BodySlot = Add(declaration, Block(block));
        return declaration;
    }

    // One link of `A.B.C`: parts are the NamespaceName elements (names and dots).
    private Node NamespaceChain(List<SyntaxElement> parts, int index, int pos, int end, Kind keyword, SyntaxNode block)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var declaration = New(Kind.ModuleDeclaration, pos, end);
        declaration.OperatorKind = keyword;
        declaration.NameSlot = Add(declaration, Identifier(OnlyToken(parts[index].Node!)));
        if (index + 2 < parts.Count)
        {
            var dotEnd = End(parts[index + 1].Token);
            var inner = NamespaceChain(parts, index + 2, dotEnd, end, keyword, block);
            var implicitExport = New(Kind.ExportKeyword, dotEnd, dotEnd);
            implicitExport.Flags |= NodeFlags.Reparsed;
            SetModifiers(inner, [implicitExport]);
            declaration.BodySlot = Add(declaration, inner);
        }
        else
        {
            declaration.BodySlot = Add(declaration, Block(block));
        }
        return declaration;
    }

    // GlobalDeclaration = "global", ModuleBlock: upstream's parseAmbientExternalModuleDeclaration
    // with `global` parsed as the identifier name and GlobalKeyword as the keyword.
    private Node GlobalDeclaration(SyntaxNode node)
    {
        var declaration = New(Kind.ModuleDeclaration, node);
        declaration.OperatorKind = Kind.GlobalKeyword;
        declaration.NameSlot = Add(declaration, Identifier(Elements(node)[0].Token));
        declaration.BodySlot = Add(declaration, Block(Find(node, NodeKind.ModuleBlock)!));
        return declaration;
    }

    private Node VariableDeclarationList(SyntaxNode modifier, SyntaxNode? declarations)
    {
        var list = New(Kind.VariableDeclarationList, Pos(modifier), End(declarations ?? modifier));
        var words = Elements(modifier).Where(static element => element.Node is null).Select(static element => element.Token.Text).ToArray();
        list.Flags |= words switch
        {
            ["let"] => NodeFlags.Let,
            ["const"] => NodeFlags.Const,
            ["using"] => NodeFlags.Using,
            ["await", "using"] => NodeFlags.AwaitUsing,
            _ => NodeFlags.None,
        };
        list.DeclarationsList = declarations is null ? [] : AddList(list, [.. Nodes(declarations).Select(VariableDeclaration)]);
        return list;
    }

    private Node VariableDeclaration(SyntaxNode node)
    {
        var declaration = New(Kind.VariableDeclaration, node);
        foreach (var element in Elements(node))
        {
            if (element.Node is not { } child)
            {
                if (element.Token.Text == "!")
                    declaration.PostfixTokenSlot = Add(declaration, New(Kind.ExclamationToken, element.Token));
                continue;
            }
            switch (child.Kind)
            {
                case NodeKind.BindingTarget:
                    declaration.NameSlot = Add(declaration, BindingName(child));
                    break;
                case NodeKind.TypeAnnotation:
                    declaration.TypeSlot = Add(declaration, TypeAnnotation(child));
                    break;
                case NodeKind.Initializer or NodeKind.ForInValue:
                    declaration.InitializerSlot = Add(declaration, InitializerExpression(child));
                    break;
            }
        }
        return declaration;
    }

    private Node InitializerExpression(SyntaxNode initializer) => Expression(Nodes(initializer).Single());

    // BindingTarget = Identifier | ObjectBindingPattern | ArrayBindingPattern | KeywordName
    private Node BindingName(SyntaxNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (node.Kind is NodeKind.BindingTarget or NodeKind.ParameterName)
        {
            var nodes = Nodes(node);
            if (nodes.Count == 0)
                return Identifier(OnlyToken(node));     // "this" in ParameterName
            return BindingName(nodes[0]);
        }
        return node.Kind switch
        {
            NodeKind.Identifier or NodeKind.KeywordName => Identifier(OnlyToken(node)),
            NodeKind.ObjectBindingPattern => ObjectBindingPattern(node),
            NodeKind.ArrayBindingPattern => ArrayBindingPattern(node),
            _ => throw Unsupported(node),
        };
    }

    private Node ObjectBindingPattern(SyntaxNode node)
    {
        var pattern = New(Kind.ObjectBindingPattern, node);
        var elements = new List<Node>();
        var children = Elements(node);
        pattern.BindingHasTrailingComma = children is [.., { Node: null, Token.Kind: TokenKind.Comma }, _];
        foreach (var child in children)
        {
            if (child.Node is not { } property)
                continue;
            var element = New(Kind.BindingElement, property);
            var parts = Elements(property);
            if (parts[0] is { Node: null } first && first.Token.Text == "...")
            {
                element.DotDotDotTokenSlot = Add(element, New(Kind.DotDotDotToken, first.Token));
                var name = BindingName(parts[1].Node!);
                if (parts[^1].Node is { Kind: NodeKind.BindingElement } renamed)
                {
                    element.PropertyNameSlot = Add(element, name);
                    var binding = Nodes(renamed);
                    element.NameSlot = Add(element, BindingName(binding[0]));
                    if (binding.Count > 1)
                        element.InitializerSlot = Add(element, InitializerExpression(binding[1]));
                }
                else
                {
                    element.NameSlot = Add(element, name);
                    if (parts[^1].Node is { Kind: NodeKind.RestInitializer } rest)
                        element.InitializerSlot = Add(element, InitializerExpression(Nodes(rest).Single()));
                }
            }
            else
            {
                var name = PropertyName(parts[0].Node!);
                var bindingElement = parts.Select(static part => part.Node).FirstOrDefault(static part => part?.Kind == NodeKind.BindingElement);
                var initializer = parts.Select(static part => part.Node).FirstOrDefault(static part => part?.Kind == NodeKind.Initializer);
                if (bindingElement is not null)
                {
                    element.PropertyNameSlot = Add(element, name);
                    var bindingParts = Nodes(bindingElement);
                    element.NameSlot = Add(element, BindingName(bindingParts[0]));
                    if (bindingParts.Count > 1)
                        element.InitializerSlot = Add(element, InitializerExpression(bindingParts[1]));
                }
                else
                {
                    if (name.Kind != Kind.Identifier)
                        throw Invalid(property, "shorthand binding of a non-identifier", "':' expected.");
                    element.NameSlot = Add(element, name);
                    if (initializer is not null)
                        element.InitializerSlot = Add(element, InitializerExpression(initializer));
                }
            }
            elements.Add(element);
        }
        pattern.ElementsList = AddList(pattern, elements);
        return pattern;
    }

    private Node ArrayBindingPattern(SyntaxNode node)
    {
        var pattern = New(Kind.ArrayBindingPattern, node);
        var elements = new List<Node>();
        var sawElement = false;
        var children = Elements(node);
        pattern.BindingHasTrailingComma = children is [.., { Node: null, Token.Kind: TokenKind.Comma }, _];
        foreach (var part in children)
        {
            if (part.Node is null)
            {
                if (part.Token.Text == ",")
                {
                    if (!sawElement)
                        // parseArrayBindingElement creates a zero-width binding
                        // with no name. Only array literals use OmittedExpression.
                        elements.Add(New(Kind.BindingElement, Pos(part.Token), Pos(part.Token)));
                    sawElement = false;
                }
                continue;
            }
            sawElement = true;
            var item = part.Node;    // ArrayBindingItem
            var element = New(Kind.BindingElement, item);
            var itemParts = Elements(item);
            if (itemParts[0] is { Node: null } first && first.Token.Text == "...")
            {
                element.DotDotDotTokenSlot = Add(element, New(Kind.DotDotDotToken, first.Token));
                element.NameSlot = Add(element, BindingName(itemParts[1].Node!));
                if (itemParts.Count > 2 && itemParts[2].Node is { Kind: NodeKind.RestInitializer } rest)
                    element.InitializerSlot = Add(element, InitializerExpression(Nodes(rest).Single()));
            }
            else
            {
                var bindingParts = Nodes(itemParts[0].Node!);   // BindingElement = BindingTarget, [ Initializer ]
                element.NameSlot = Add(element, BindingName(bindingParts[0]));
                if (bindingParts.Count > 1)
                    element.InitializerSlot = Add(element, InitializerExpression(bindingParts[1]));
            }
            elements.Add(element);
        }
        pattern.ElementsList = AddList(pattern, elements);
        return pattern;
    }

    // A declaration needs FunctionName. An expression or default export
    // may supply the name directly or omit it.
    private Node Function(SyntaxNode node, Kind kind)
    {
        var function = New(kind, node);
        foreach (var element in Elements(node))
        {
            if (element.Node is not { } child)
            {
                if (element.Token.Text == "*")
                    function.AsteriskTokenSlot = Add(function, New(Kind.AsteriskToken, element.Token));
                continue;
            }
            switch (child.Kind)
            {
                case NodeKind.FunctionName:
                case NodeKind.Identifier:
                case NodeKind.KeywordName:
                    function.NameSlot = Add(function, Identifier(OnlyToken(child)));
                    break;
                case NodeKind.CallSignature:
                    Signature(function, child);
                    break;
                case NodeKind.FunctionBody:
                    function.BodySlot = Add(function, Block(child));
                    break;
            }
        }
        return function;
    }

    // CallSignature = [ TypeParameters ], "(", [ ParameterList ], ")", [ ReturnTypeAnnotation ],
    // or the parts of an accessor, arrow head, or function type head inlined.
    private void Signature(Node function, SyntaxNode signature)
    {
        foreach (var child in Nodes(signature))
        {
            switch (child.Kind)
            {
                case NodeKind.TypeParameters:
                case NodeKind.AccessorTypeParameters:
                    function.TypeParametersList = AddList(function, TypeParameters(child));
                    break;
                case NodeKind.ParameterList:
                case NodeKind.GetAccessorParameters:
                    function.ParametersList = AddList(function, ParameterList(child));
                    break;
                case NodeKind.ReturnTypeAnnotation:
                case NodeKind.SetAccessorReturnType:
                    function.TypeSlot = Add(function, ReturnType(child));
                    break;
                case NodeKind.TypeAnnotation:
                    function.TypeSlot = Add(function, TypeAnnotation(child));
                    break;
            }
        }
        function.ParametersList ??= [];
    }

    private List<Node> ParameterList(SyntaxNode node)
    {
        if (node.Kind == NodeKind.GetAccessorParameters)
            node = Nodes(node).Single();
        return [.. Nodes(node).Select(Parameter)];
    }

    // Parameter = { Decorator }, { ParameterModifier }, [ AccessibilityModifier ], ParameterBody
    private Node Parameter(SyntaxNode node)
    {
        var parameter = New(Kind.Parameter, node);
        var modifiers = new List<Node>();
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.Decorator:
                    modifiers.Add(Decorator(child));
                    break;
                case NodeKind.ParameterModifier:
                case NodeKind.AccessibilityModifier:
                    modifiers.Add(Modifier(OnlyToken(child)));
                    break;
                case NodeKind.ParameterBody:
                    ParameterBody(parameter, Nodes(child).Single(), modifiers);
                    break;
            }
        }
        SetModifiers(parameter, modifiers);
        return parameter;
    }

    private void ParameterBody(Node parameter, SyntaxNode body, List<Node> modifiers)
    {
        if (body.Kind == NodeKind.ReadonlyParameter)
        {
            modifiers.Add(Modifier(Elements(body)[0].Token));
            body = Nodes(body).Single();
        }
        foreach (var element in Elements(body))
        {
            if (element.Node is not { } child)
            {
                switch (element.Token.Text)
                {
                    case "...":
                        parameter.DotDotDotTokenSlot = Add(parameter, New(Kind.DotDotDotToken, element.Token));
                        break;
                    case "?":
                        parameter.QuestionTokenSlot = Add(parameter, New(Kind.QuestionToken, element.Token));
                        break;
                }
                continue;
            }
            switch (child.Kind)
            {
                case NodeKind.ParameterName:
                case NodeKind.BindingTarget:
                    parameter.NameSlot = Add(parameter, BindingName(child));
                    break;
                case NodeKind.RestOptionalMark:
                    parameter.QuestionTokenSlot = Add(parameter, New(Kind.QuestionToken, child));
                    break;
                case NodeKind.TypeAnnotation:
                    parameter.TypeSlot = Add(parameter, TypeAnnotation(child));
                    break;
                case NodeKind.Initializer:
                    parameter.InitializerSlot = Add(parameter, InitializerExpression(child));
                    break;
                case NodeKind.RestInitializer:
                    parameter.InitializerSlot = Add(parameter, InitializerExpression(Nodes(child).Single()));
                    break;
            }
        }
    }

    private List<Node> TypeParameters(SyntaxNode node)
    {
        if (node.Kind == NodeKind.AccessorTypeParameters)
            node = Nodes(node).Single();
        var result = new TypeParameterList(node.Span.Start, End(node));
        foreach (var child in Nodes(node))
        {
            if (child.Kind != NodeKind.TypeParameter)
                continue;
            var parameter = New(Kind.TypeParameter, child);
            var modifiers = new List<Node>();
            var afterExtends = false;
            var afterEquals = false;
            foreach (var element in Elements(child))
            {
                if (element.Node is not { } part)
                {
                    switch (element.Token.Text)
                    {
                        case "const":
                            modifiers.Add(Modifier(element.Token));
                            break;
                        case "extends":
                            afterExtends = true;
                            break;
                        case "=":
                            afterEquals = true;
                            break;
                    }
                    continue;
                }
                switch (part.Kind)
                {
                    case NodeKind.TypeParameterModifier:
                        modifiers.Add(Modifier(OnlyToken(part)));
                        break;
                    case NodeKind.Identifier:
                    case NodeKind.KeywordName:
                        parameter.NameSlot = Add(parameter, Identifier(OnlyToken(part)));
                        break;
                    case NodeKind.Type when afterEquals:
                        parameter.DefaultTypeSlot = Add(parameter, Type(part));
                        break;
                    case NodeKind.ExpressionConstraint:
                        parameter.ExpressionSlot = Add(parameter, Expression(Nodes(part).Single()));
                        break;
                    case NodeKind.Type when afterExtends:
                        parameter.ConstraintSlot = Add(parameter, Type(part));
                        break;
                }
            }
            SetModifiers(parameter, modifiers);
            result.Add(parameter);
        }
        return result;
    }

    // ---- classes, interfaces, aliases, enums ---------------------------------------

    private Node Class(SyntaxNode node, Kind kind)
    {
        var declaration = New(kind, node);
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.Identifier:
                case NodeKind.ClassKeywordName:
                    declaration.NameSlot = Add(declaration, Identifier(OnlyToken(child)));
                    break;
                case NodeKind.TypeParameters:
                    declaration.TypeParametersList = AddList(declaration, TypeParameters(child));
                    break;
                case NodeKind.ClassHeritage:
                    declaration.HeritageClausesList = AddList(declaration, ClassHeritage(child));
                    break;
                case NodeKind.ClassBody:
                    declaration.MembersList = AddList(declaration, [.. Nodes(child).Select(ClassMember)]);
                    break;
            }
        }
        return declaration;
    }

    // ClassHeritage = [ GeneralHeritage ], [ "extends", ExtendsTarget, { ",", HeritageElement } ],
    //                 [ "implements", TypeReference, { ",", TypeReference } ], { HeritageClause }
    private List<Node> ClassHeritage(SyntaxNode node)
    {
        var clauses = new List<Node>();
        Node? current = null;
        foreach (var element in Elements(node))
        {
            if (element.Node is null)
            {
                if (element.Token.Text is "extends" or "implements")
                {
                    current = New(Kind.HeritageClause, element.Token);
                    current.OperatorKind = element.Token.Text == "extends" ? Kind.ExtendsKeyword : Kind.ImplementsKeyword;
                    current.TypesList = [];
                    clauses.Add(current);
                }
                continue;
            }
            var child = element.Node;
            switch (child.Kind)
            {
                case NodeKind.GeneralHeritage:
                    clauses.AddRange(Nodes(child).Select(element => GeneralHeritageClause(element, isInterface: false)));
                    break;
                case NodeKind.HeritageClause:
                    clauses.Add(GeneralHeritageClause(child, isInterface: false));
                    break;
                case NodeKind.ExtendsTarget:
                    AddHeritageType(current!, ExtendsTarget(child));
                    break;
                case NodeKind.HeritageElement:
                    AddHeritageType(current!, HeritageElement(child));
                    break;
                case NodeKind.TypeReference:
                    AddHeritageType(current!, HeritageTypeReference(child));
                    break;
            }
        }
        return clauses;
    }

    // HeritageClause = ( "extends" | "implements" ), [ HeritageElement, { ",", HeritageElement }, [ "," ] ]
    private Node GeneralHeritageClause(SyntaxNode node, bool isInterface)
    {
        var keyword = Elements(node)[0].Token;
        var clause = New(Kind.HeritageClause, node);
        clause.OperatorKind = keyword.Text == "extends" ? Kind.ExtendsKeyword : Kind.ImplementsKeyword;
        clause.TypesList = [];
        var typeHeritage = isInterface == (clause.OperatorKind == Kind.ExtendsKeyword);
        foreach (var element in Nodes(node))
            AddHeritageType(clause, HeritageElement(element, typeHeritage));
        return clause;
    }

    private static void AddHeritageType(Node clause, Node type)
    {
        clause.TypesList!.Add(type);
        clause.Children.Add(type);
        // The general production already includes a possible trailing comma.
        clause.End = Math.Max(clause.End, type.End);
    }

    // ExtendsTarget = NamespaceName, [ Arguments ], [ TypeArguments ], [ ExtendsContinuation ]
    private Node ExtendsTarget(SyntaxNode node)
    {
        var parts = Nodes(node);
        var expression = NameExpression(parts[0]);
        SyntaxNode? typeArguments = null;
        foreach (var part in parts.Skip(1))
        {
            switch (part.Kind)
            {
                case NodeKind.Arguments:
                {
                    var call = New(Kind.CallExpression, expression.Pos, End(part));
                    call.ExpressionSlot = Add(call, expression);
                    call.ArgumentsList = AddList(call, Arguments(part));
                    expression = call;
                    break;
                }
                case NodeKind.TypeArguments:
                    typeArguments = part;
                    break;
                case NodeKind.ExtendsContinuation:
                    foreach (var access in Nodes(part))
                    {
                        if (access.Kind == NodeKind.TypeArguments)
                            typeArguments = access;
                        else
                        {
                            expression = Suffix(expression, access, typeArguments);
                            typeArguments = null;
                        }
                    }
                    break;
            }
        }
        var result = New(Kind.ExpressionWithTypeArguments, expression.Pos, End(node));
        result.ExpressionSlot = Add(result, expression);
        if (typeArguments is not null)
            result.TypeArgumentsList = AddList(result, TypeArguments(typeArguments));
        return result;
    }

    // HeritageElement = LeftHandSideExpression, [ TypeArguments ]
    // parseExpressionWithTypeArguments and parseTypeHeritageClauseElement
    // (microsoft/TypeScript 502a981, tsc/internal/parser/parser.go). A class
    // base is a value. An interface base or implemented interface is a type
    // when its expression names an entity, including a qualified name.
    private Node HeritageElement(SyntaxNode node, bool typeHeritage = false)
    {
        var parts = Nodes(node);
        var expression = Expression(parts[0]);
        List<Node>? arguments = null;
        if (expression.Kind == Kind.ExpressionWithTypeArguments && parts.Count == 1)
        {
            arguments = expression.TypeArgumentsList;
            expression = expression.ExpressionSlot!;
        }
        else if (parts.Count > 1)
            arguments = TypeArguments(parts[1]);

        Node result;
        if (typeHeritage && HeritageEntityName(expression) is { } name)
        {
            result = New(Kind.TypeReference, node);
            result.NameSlot = Add(result, name);
        }
        else
        {
            result = New(Kind.ExpressionWithTypeArguments, node);
            result.ExpressionSlot = Add(result, expression);
        }
        if (arguments is not null)
            result.TypeArgumentsList = AddList(result, arguments);
        return result;
    }

    private static Node? HeritageEntityName(Node expression)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        if (expression.Kind == Kind.Identifier)
            return expression;
        if (expression.Kind != Kind.PropertyAccessExpression || (expression.Flags & NodeFlags.OptionalChain) != 0 ||
            HeritageEntityName(expression.ExpressionSlot!) is not { } left)
            return null;
        var result = New(Kind.QualifiedName, expression.Pos, expression.End);
        result.LeftSlot = Add(result, left);
        result.RightSlot = Add(result, expression.NameSlot!);
        return result;
    }

    // In a heritage clause even a spelling like `string` names an entity.
    private Node HeritageTypeReference(SyntaxNode node)
    {
        var parts = Nodes(node);
        var result = New(Kind.TypeReference, node);
        result.NameSlot = Add(result, EntityName(parts[0]));
        if (parts.Count > 1)
            result.TypeArgumentsList = AddList(result, TypeArguments(parts[1]));
        return result;
    }

    // A dotted name (NamespaceName, TypeName) as an expression: Identifier or a chain of
    // PropertyAccessExpressions.
    private Node NameExpression(SyntaxNode node)
    {
        Node? result = null;
        foreach (var element in Elements(node))
        {
            if (element.Node is null)
                continue;
            var name = Identifier(OnlyToken(element.Node));
            if (result is null)
            {
                result = name;
                continue;
            }
            var access = New(Kind.PropertyAccessExpression, result.Pos, name.End);
            access.ExpressionSlot = Add(access, result);
            access.NameSlot = Add(access, name);
            result = access;
        }
        return result ?? throw Unsupported(node, "empty name");
    }

    private Node ClassMember(SyntaxNode node)
    {
        var nodes = Nodes(node);
        if (nodes.Count == 0)
            return New(Kind.SemicolonClassElement, node);
        var child = nodes.Single();
        switch (child.Kind)
        {
            case NodeKind.StaticBlock:
            {
                var block = New(Kind.ClassStaticBlockDeclaration, child);
                block.BodySlot = Add(block, Block(Nodes(child).Single()));
                return block;
            }
            case NodeKind.ModifiedStaticBlock:
            {
                var parts = Nodes(child);
                var block = New(Kind.ClassStaticBlockDeclaration, child);
                block.BodySlot = Add(block, Block(Nodes(parts[^1]).Single()));
                var modifiers = new List<Node>();
                foreach (var prefix in parts.Take(parts.Count - 1))
                {
                    var modifier = Nodes(prefix).Single();
                    modifiers.Add(modifier.Kind == NodeKind.Decorator ? Decorator(modifier) : Modifier(OnlyToken(modifier)));
                }
                SetModifiers(block, modifiers);
                return block;
            }
            case NodeKind.ClassElement:
                return ClassElement(child);
            default:
                throw Unsupported(child);
        }
    }

    // ClassElement = [ DecoratorList ], { MemberModifier | ExtraMemberModifier }, MemberBody
    private Node ClassElement(SyntaxNode node)
    {
        var modifiers = new List<Node>();
        SyntaxNode? body = null;
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.DecoratorList:
                    modifiers.AddRange(Nodes(child).Select(Decorator));
                    break;
                case NodeKind.MemberModifier:
                case NodeKind.ExtraMemberModifier:
                    modifiers.Add(Modifier(OnlyToken(child)));
                    break;
                case NodeKind.MemberBody:
                    body = child;
                    break;
            }
        }
        var member = MemberBody(body!, Pos(node), javaScript && modifiers.Any(static modifier => modifier.Kind == Kind.StaticKeyword));
        SetModifiers(member, modifiers);
        return member;
    }

    // MemberBody = GetAccessor | SetAccessor | GeneralIndexSignature, Eos | IndexSignature, Eos
    //            | [ "*" ], PropertyName, [ "?" | "!" ], MemberTail
    private Node MemberBody(SyntaxNode body, int pos, bool isStatic)
    {
        var elements = Elements(body);
        var first = elements[0];
        if (first.Node is { Kind: NodeKind.GetAccessor or NodeKind.SetAccessor } accessor)
            return Accessor(accessor, pos);
        if (first.Node is { Kind: NodeKind.IndexSignature or NodeKind.GeneralIndexSignature } index)
        {
            var signature = IndexSignature(index);
            signature.Pos = pos;
            signature.End = End(body);
            return signature;
        }
        Node? asterisk = null;
        Node? name = null;
        Node? postfix = null;
        SyntaxNode? tail = null;
        foreach (var element in elements)
        {
            if (element.Node is not { } child)
            {
                switch (element.Token.Text)
                {
                    case "*":
                        asterisk = New(Kind.AsteriskToken, element.Token);
                        break;
                    case "?":
                        postfix = New(Kind.QuestionToken, element.Token);
                        break;
                    case "!":
                        postfix = New(Kind.ExclamationToken, element.Token);
                        break;
                }
                continue;
            }
            if (child.Kind == NodeKind.PropertyName)
                name = PropertyName(child);
            else if (child.Kind == NodeKind.MemberTail)
                tail = child;
        }
        var tailNodes = Nodes(tail!);
        var signature0 = tailNodes.FirstOrDefault(static part => part.Kind == NodeKind.CallSignature);
        Node member;
        if (signature0 is not null)
        {
            var isConstructor = !isStatic && asterisk is null && name is { Kind: Kind.Identifier or Kind.StringLiteral, Text: "constructor" } &&
                (name.Kind == Kind.Identifier || postfix is null && Elements(signature0)[0] is { Node: null } open && open.Token.Text == "(");
            member = New(isConstructor ? Kind.Constructor : Kind.MethodDeclaration, pos, End(body));
            AddOptional(member, member.AsteriskTokenSlot = asterisk);
            if (!isConstructor)
                member.NameSlot = Add(member, name!);
            member.PostfixTokenSlot = AddOptional(member, postfix);
            Signature(member, signature0);
            if (tailNodes.FirstOrDefault(static part => part.Kind == NodeKind.FunctionBody) is { } functionBody)
                member.BodySlot = Add(member, Block(functionBody));
        }
        else
        {
            member = New(Kind.PropertyDeclaration, pos, End(body));
            member.NameSlot = Add(member, name!);
            member.PostfixTokenSlot = AddOptional(member, postfix);
            if (tailNodes.FirstOrDefault(static part => part.Kind == NodeKind.TypeAnnotation) is { } annotation)
                member.TypeSlot = Add(member, TypeAnnotation(annotation));
            if (tailNodes.FirstOrDefault(static part => part.Kind == NodeKind.Initializer) is { } initializer)
                member.InitializerSlot = Add(member, InitializerExpression(initializer));
        }
        return member;
    }

    // GetAccessor / SetAccessor = ( "get" | "set" ), PropertyName, [ TypeParameters ], "(", [ ParameterList ], ")",
    //                             [ ReturnTypeAnnotation ], ( FunctionBody | ";" | ImplicitEos )
    private Node Accessor(SyntaxNode node, int pos)
    {
        var accessor = New(Elements(node)[0].Token.Text == "get" ? Kind.GetAccessor : Kind.SetAccessor, pos, End(node));
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.PropertyName:
                    accessor.NameSlot = Add(accessor, PropertyName(child));
                    break;
                case NodeKind.FunctionBody:
                    accessor.BodySlot = Add(accessor, Block(child));
                    break;
            }
        }
        // Signature parts follow the name, before the body, in source order.
        var signatureParts = New(Kind.Unknown, 0, 0);
        Signature(signatureParts, node);
        var insertAt = accessor.NameSlot is null ? 0 : accessor.Children.IndexOf(accessor.NameSlot) + 1;
        accessor.Children.InsertRange(insertAt, signatureParts.Children);
        accessor.TypeParametersList = signatureParts.TypeParametersList;
        accessor.ParametersList = signatureParts.ParametersList;
        accessor.TypeSlot = signatureParts.TypeSlot;
        return accessor;
    }

    // IndexSignature = "[", IdentifierName, ":", Type, "]", TypeAnnotation
    // GeneralIndexSignature = "[", [ ParameterList ], "]", [ TypeAnnotation ]
    private Node IndexSignature(SyntaxNode node)
    {
        var signature = New(Kind.IndexSignature, node);
        var parts = Nodes(node);
        if (node.Kind == NodeKind.IndexSignature)
        {
            var nameToken = OnlyToken(parts[0]);
            var parameter = New(Kind.Parameter, Pos(nameToken), End(parts[1]));
            parameter.NameSlot = Add(parameter, Identifier(nameToken));
            parameter.TypeSlot = Add(parameter, Type(parts[1]));
            signature.ParametersList = AddList(signature, [parameter]);
            signature.TypeSlot = Add(signature, TypeAnnotation(parts[2]));
        }
        else
        {
            signature.ParametersList = AddList(signature,
                parts.FirstOrDefault(static part => part.Kind == NodeKind.ParameterList) is { } list ? ParameterList(list) : []);
            if (parts.FirstOrDefault(static part => part.Kind == NodeKind.TypeAnnotation) is { } annotation)
                signature.TypeSlot = Add(signature, TypeAnnotation(annotation));
        }
        return signature;
    }

    private Node Interface(SyntaxNode node)
    {
        var declaration = New(Kind.InterfaceDeclaration, node);
        Node? clause = null;
        foreach (var element in Elements(node))
        {
            if (element.Node is not { } child)
            {
                if (element.Token.Text == "extends")
                {
                    clause = New(Kind.HeritageClause, element.Token);
                    clause.OperatorKind = Kind.ExtendsKeyword;
                    clause.TypesList = [];
                    declaration.HeritageClausesList = [.. declaration.HeritageClausesList ?? [], clause];
                    Add(declaration, clause);
                }
                continue;
            }
            switch (child.Kind)
            {
                case NodeKind.Identifier:
                case NodeKind.KeywordName:
                    declaration.NameSlot = Add(declaration, Identifier(OnlyToken(child)));
                    break;
                case NodeKind.TypeParameters:
                    declaration.TypeParametersList = AddList(declaration, TypeParameters(child));
                    break;
                case NodeKind.GeneralInterfaceHeritage:
                    foreach (var general in Nodes(child).Select(element => GeneralHeritageClause(element, isInterface: true)))
                    {
                        declaration.HeritageClausesList = [.. declaration.HeritageClausesList ?? [], general];
                        Add(declaration, general);
                    }
                    break;
                case NodeKind.TypeReference:
                    AddHeritageType(clause!, HeritageTypeReference(child));
                    break;
                case NodeKind.ObjectType:
                    declaration.MembersList = AddList(declaration, TypeMembers(child));
                    break;
            }
        }
        return declaration;
    }

    private Node TypeAlias(SyntaxNode node)
    {
        var declaration = New(Kind.TypeAliasDeclaration, node);
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.Identifier:
                case NodeKind.LineBrokenAliasName:
                    declaration.NameSlot = Add(declaration, Identifier(OnlyToken(child.Unwrapped)));
                    break;
                case NodeKind.TypeParameters:
                    declaration.TypeParametersList = AddList(declaration, TypeParameters(child));
                    break;
                case NodeKind.Type:
                {
                    // parseTypeAliasDeclaration: `intrinsic` not followed by a dot is the intrinsic
                    // keyword (the lib's string mapping types and NoInfer), not a type reference.
                    var type = Type(child);
                    if (type is { Kind: Kind.TypeReference, TypeArgumentsList: null, NameSlot: { Kind: Kind.Identifier, Text: "intrinsic" } })
                        type = New(Kind.IntrinsicKeyword, child);
                    declaration.TypeSlot = Add(declaration, type);
                    break;
                }
            }
        }
        return declaration;
    }

    // EnumDeclaration = [ "const" ], "enum", name, "{", [ EnumMember, ... ], "}"
    private Node EnumDeclaration(SyntaxNode node, ref List<Node> modifiers)
    {
        var declaration = New(Kind.EnumDeclaration, node);
        var elements = Elements(node);
        if (elements[0] is { Node: null } first && first.Token.Text == "const")
            modifiers = [.. modifiers, Modifier(first.Token)];
        var members = new List<Node>();
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.Identifier:
                case NodeKind.KeywordName:
                    declaration.NameSlot = Add(declaration, Identifier(OnlyToken(child)));
                    break;
                case NodeKind.EnumMember:
                {
                    var member = New(Kind.EnumMember, child);
                    var parts = Nodes(child);
                    member.NameSlot = Add(member, PropertyName(parts[0]));
                    if (parts.Count > 1)
                        member.InitializerSlot = Add(member, InitializerExpression(parts[1]));
                    members.Add(member);
                    break;
                }
            }
        }
        declaration.MembersList = AddList(declaration, members);
        return declaration;
    }

    // PropertyName = IdentifierName | $StringLiteral | NumericLiteral | BigintLiteral
    //              | "[", SingleExpression, "]" | "#", IdentifierName
    private Node PropertyName(SyntaxNode node)
    {
        var elements = Elements(node);
        if (elements[0] is { Node: null } first)
        {
            switch (first.Token.Text)
            {
                case "[":
                {
                    var computed = New(Kind.ComputedPropertyName, node);
                    computed.ExpressionSlot = Add(computed, Expression(elements[1].Node!));
                    return computed;
                }
                case "#":
                {
                    var nameToken = OnlyToken(elements[1].Node!);
                    var name = New(Kind.PrivateIdentifier, Pos(first.Token), End(nameToken));
                    name.Text = "#" + UnescapeIdentifier(nameToken.Text);
                    return name;
                }
            }
            if (first.Token.Kind == TokenKind.StringLiteral)
                return Literal(first.Token);
        }
        var inner = elements[0].Node!;
        return inner.Kind switch
        {
            NodeKind.IdentifierName or NodeKind.Identifier => Identifier(OnlyToken(inner)),
            NodeKind.NumericLiteral or NodeKind.BigintLiteral => Literal(OnlyToken(inner)),
            _ => throw Unsupported(inner),
        };
    }

    // ---- imports and exports -------------------------------------------------------

    private Node ImportDeclaration(SyntaxNode node, List<Node> modifiers, int? pos)
    {
        var declaration = New(Kind.ImportDeclaration, node);
        var body = Nodes(node).Single();   // ImportBody
        var parts = Nodes(body);
        var bodyElements = Elements(body);
        if (bodyElements[0] is { Node: null } literal && literal.Token.Kind == TokenKind.StringLiteral)
        {
            declaration.ModuleSpecifierSlot = Add(declaration, Literal(literal.Token));
        }
        else if (bodyElements[0].Node is { Kind: NodeKind.SideEffectImportPhase } phaseWord)
        {
            var clause = New(Kind.ImportClause, phaseWord);
            clause.OperatorKind = OnlyToken(phaseWord).Text == "defer" ? Kind.DeferKeyword : Kind.SourceKeyword;
            declaration.ImportClauseSlot = Add(declaration, clause);
            declaration.ModuleSpecifierSlot = Add(declaration, Literal(bodyElements[1].Token));
        }
        else
        {
            var clauseSyntax = parts[0];
            var isTypeOnly = false;
            var phase = Kind.Unknown;
            switch (clauseSyntax.Kind)
            {
                case NodeKind.TypeOnlyImportClause:
                    isTypeOnly = true;
                    clauseSyntax = Nodes(clauseSyntax).Single();
                    break;
                case NodeKind.ImportAliasDeclaration:
                case NodeKind.TypeOnlyImportAlias:
                    return ImportEqualsDeclaration(node, clauseSyntax, modifiers, pos);
                case NodeKind.PhasedImportClause:
                {
                    phase = Elements(clauseSyntax)[0].Token.Text == "defer" ? Kind.DeferKeyword : Kind.SourceKeyword;
                    clauseSyntax = Nodes(clauseSyntax).Single();
                    break;
                }
            }
            var clause = New(Kind.ImportClause, clauseSyntax);
            clause.IsTypeOnly = isTypeOnly;
            clause.OperatorKind = phase;
            if (isTypeOnly || phase != Kind.Unknown)
                clause.Pos = Pos(FirstToken(parts[0])!.Value);
            foreach (var child in Nodes(clauseSyntax))
            {
                switch (child.Kind)
                {
                    case NodeKind.Identifier:
                    case NodeKind.KeywordName:
                        clause.NameSlot = Add(clause, Identifier(OnlyToken(child)));
                        break;
                    case NodeKind.NamespaceImport:
                    {
                        var namespaceImport = New(Kind.NamespaceImport, child);
                        namespaceImport.NameSlot = Add(namespaceImport, Identifier(OnlyToken(Nodes(child).Single())));
                        clause.NamedBindingsSlot = Add(clause, namespaceImport);
                        break;
                    }
                    case NodeKind.NamedImports:
                    {
                        var named = New(Kind.NamedImports, child);
                        named.ElementsList = AddList(named, [.. Nodes(child).Select(Specifier)]);
                        clause.NamedBindingsSlot = Add(clause, named);
                        break;
                    }
                }
            }
            declaration.ImportClauseSlot = Add(declaration, clause);
            var from = parts.First(static part => part.Kind == NodeKind.FromClause);
            declaration.ModuleSpecifierSlot = Add(declaration, ModuleSpecifier(from));
        }
        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.ImportAttributes) is { } attributes)
            declaration.ModuleAttributesSlot = Add(declaration, Attributes(attributes));
        SetModifiers(declaration, modifiers);
        if (pos is { } start)
            declaration.Pos = Math.Min(declaration.Pos, start);
        return declaration;
    }

    // ImportAliasDeclaration = ( Identifier | KeywordName ), "=", ( RequireCall | NamespaceName ), Eos ;
    // TypeOnlyImportAlias = "type", ImportAliasDeclaration. Upstream's ImportEqualsDeclaration:
    // the name and the module reference (an entity name, or an ExternalModuleReference
    // wrapping the argument expression), kept in ModuleSpecifierSlot. The
    // checker diagnoses a non-string argument with TS1141.
    private Node ImportEqualsDeclaration(SyntaxNode node, SyntaxNode alias, List<Node> modifiers, int? pos)
    {
        var declaration = New(Kind.ImportEqualsDeclaration, node);
        if (alias.Kind == NodeKind.TypeOnlyImportAlias)
        {
            declaration.IsTypeOnly = true;
            alias = Nodes(alias).Single();
        }
        var parts = Nodes(alias);
        declaration.NameSlot = Add(declaration, Identifier(OnlyToken(parts[0])));
        var reference = parts[1];
        if (reference.Kind == NodeKind.RequireCall)
        {
            var external = New(Kind.ExternalModuleReference, reference);
            var specifier = Elements(reference)[2];
            external.ExpressionSlot = Add(external, specifier.Node is { } expression
                ? Expression(Nodes(expression).Single()) : Literal(specifier.Token));
            declaration.ModuleSpecifierSlot = Add(declaration, external);
        }
        else
        {
            declaration.ModuleSpecifierSlot = Add(declaration, EntityName(reference));
        }
        SetModifiers(declaration, modifiers);
        if (pos is { } start)
            declaration.Pos = Math.Min(declaration.Pos, start);
        return declaration;
    }

    private Node ModuleSpecifier(SyntaxNode from)
    {
        var elements = Elements(from);
        if (elements[1] is { Node: null } literal && literal.Token.Kind == TokenKind.StringLiteral)
            return Literal(literal.Token);
        return Expression(Nodes(elements[1].Node!).Single());
    }

    // ImportSpecifier / ExportSpecifier = [ TypeModifier ], ModuleExportName, [ "as", name ]
    private Node Specifier(SyntaxNode node)
    {
        var specifier = New(node.Kind == NodeKind.ImportSpecifier ? Kind.ImportSpecifier : Kind.ExportSpecifier, node);
        var names = new List<Node>();
        foreach (var child in Nodes(node))
        {
            if (child.Kind == NodeKind.TypeModifier)
                specifier.IsTypeOnly = true;
            else
                names.Add(ModuleExportName(child));
        }
        if (names.Count == 2)
        {
            specifier.PropertyNameSlot = Add(specifier, names[0]);
            specifier.NameSlot = Add(specifier, names[1]);
        }
        else
        {
            specifier.NameSlot = Add(specifier, names[0]);
        }
        return specifier;
    }

    private Node ModuleExportName(SyntaxNode node)
    {
        var token = OnlyToken(node);
        return token.Kind == TokenKind.StringLiteral ? Literal(token) : Identifier(token);
    }

    private Node ExportDeclaration(SyntaxNode node, List<Node> modifiers, int? pos)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var exportToken = Elements(node)[0].Token;
        var start = pos ?? Pos(exportToken);
        var body = Nodes(node).Single();   // ExportBody
        var bodyElements = Elements(body);
        var bodyNodes = Nodes(body);
        var exportModifier = Modifier(exportToken);
        if (bodyElements[0] is { Node: null } first)
        {
            switch (first.Token.Text)
            {
                case "default":
                {
                    var defaultBody = bodyNodes.Single();
                    var inner = Nodes(defaultBody).Single();
                    if (inner.Kind == NodeKind.DefaultExpression)
                    {
                        var assignment = New(Kind.ExportAssignment, start, End(node));
                        assignment.ExpressionSlot = Add(assignment, Expression(Nodes(inner)[0]));
                        SetModifiers(assignment, modifiers);
                        return assignment;
                    }
                    return Declaration(inner, [.. modifiers, exportModifier, Modifier(first.Token)], start);
                }
                case "=":
                {
                    var assignment = New(Kind.ExportAssignment, start, End(node));
                    assignment.IsExportEquals = true;
                    assignment.ExpressionSlot = Add(assignment, Expression(bodyNodes[0]));
                    SetModifiers(assignment, modifiers);
                    return assignment;
                }
                case "*":
                    return ExportStar(body, start, End(node), modifiers, isTypeOnly: false);
            }
        }
        var head = bodyNodes[0];
        switch (head.Kind)
        {
            case NodeKind.NamedExports:
                return NamedExport(body, start, End(node), modifiers, isTypeOnly: false);
            case NodeKind.TypeOnlyExport:
            {
                var typeElements = Elements(head);
                return typeElements[1] is { Node: null } star && star.Token.Text == "*"
                    ? ExportStar(head, start, End(node), modifiers, isTypeOnly: true)
                    : NamedExport(head, start, End(node), modifiers, isTypeOnly: true);
            }
            case NodeKind.Declaration:
                return Declaration(head, [.. modifiers, exportModifier], start);
            case NodeKind.ExportedModifiedDeclaration:
                return Declaration(head, [.. modifiers, exportModifier], start);
            case NodeKind.ExportedImport:
                // `export import x = N.M;`: the declaration with an export modifier.
                return ImportDeclaration(Nodes(head).Single(), [.. modifiers, exportModifier], start);
            case NodeKind.ExportAsNamespace:
            {
                // Upstream's parser consumes `export` and parses a NamespaceExportDeclaration
                // with the modifiers before it (it reports them in the grammar checker).
                var declaration = New(Kind.NamespaceExportDeclaration, start, End(node));
                declaration.NameSlot = Add(declaration, Identifier(OnlyToken(Find(head, NodeKind.Identifier)!)));
                SetModifiers(declaration, modifiers);
                return declaration;
            }
            case NodeKind.ExportedExport:
                return ExportDeclaration(Nodes(head).Single(), [.. modifiers, exportModifier], start);
            default:
                throw Unsupported(node);
        }
    }

    private Node NamedExport(SyntaxNode body, int pos, int end, List<Node> modifiers, bool isTypeOnly)
    {
        var declaration = New(Kind.ExportDeclaration, pos, end);
        declaration.IsTypeOnly = isTypeOnly;
        var parts = Nodes(body);
        var namedSyntax = parts.First(static part => part.Kind == NodeKind.NamedExports);
        var named = New(Kind.NamedExports, namedSyntax);
        named.ElementsList = AddList(named, [.. Nodes(namedSyntax).Select(Specifier)]);
        declaration.ExportClauseSlot = Add(declaration, named);
        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.FromClause) is { } from)
            declaration.ModuleSpecifierSlot = Add(declaration, ModuleSpecifier(from));
        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.ImportAttributes) is { } attributes)
            declaration.ModuleAttributesSlot = Add(declaration, Attributes(attributes));
        SetModifiers(declaration, modifiers);
        return declaration;
    }

    private Node ExportStar(SyntaxNode body, int pos, int end, List<Node> modifiers, bool isTypeOnly)
    {
        var declaration = New(Kind.ExportDeclaration, pos, end);
        declaration.IsTypeOnly = isTypeOnly;
        var parts = Nodes(body);
        var elements = Elements(body);
        var asIndex = elements.FindIndex(static element => element.Node is null && element.Token.Text == "as");
        if (asIndex >= 0)
        {
            var nameSyntax = elements[asIndex + 1].Node!;
            var namespaceExport = New(Kind.NamespaceExport, Pos(elements[asIndex - 1].Token), End(nameSyntax));
            namespaceExport.NameSlot = Add(namespaceExport, ModuleExportName(nameSyntax));
            declaration.ExportClauseSlot = Add(declaration, namespaceExport);
        }
        declaration.ModuleSpecifierSlot = Add(declaration, ModuleSpecifier(parts.First(static part => part.Kind == NodeKind.FromClause)));
        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.ImportAttributes) is { } attributes)
            declaration.ModuleAttributesSlot = Add(declaration, Attributes(attributes));
        SetModifiers(declaration, modifiers);
        return declaration;
    }

    // ---- types ---------------------------------------------------------------------

    private Node TypeAnnotation(SyntaxNode annotation) => Type(Nodes(annotation).Single());

    private Node ReturnType(SyntaxNode node)
    {
        // ReturnTypeAnnotation = ":", ReturnType ; SetAccessorReturnType = ReturnTypeAnnotation
        while (node.Kind is NodeKind.ReturnTypeAnnotation or NodeKind.SetAccessorReturnType or NodeKind.ReturnType)
            node = Nodes(node).Single();
        return Type(node);
    }

    private static readonly Dictionary<string, Kind> KeywordTypes = new(StringComparer.Ordinal)
    {
        ["any"] = Kind.AnyKeyword,
        ["unknown"] = Kind.UnknownKeyword,
        ["string"] = Kind.StringKeyword,
        ["number"] = Kind.NumberKeyword,
        ["bigint"] = Kind.BigIntKeyword,
        ["symbol"] = Kind.SymbolKeyword,
        ["boolean"] = Kind.BooleanKeyword,
        ["undefined"] = Kind.UndefinedKeyword,
        ["never"] = Kind.NeverKeyword,
        ["object"] = Kind.ObjectKeyword,
    };

    private Node Type(SyntaxNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case NodeKind.Type:
            case NodeKind.UnconditionalType:
            {
                var parts = Nodes(node);
                var type = Type(parts[0]);
                if (parts.Count > 1 && parts[1].Kind == NodeKind.ConditionalTypeTail)
                {
                    var tail = Nodes(parts[1]);
                    var conditional = New(Kind.ConditionalType, type.Pos, End(node));
                    conditional.CheckTypeSlot = Add(conditional, type);
                    conditional.ExtendsTypeSlot = Add(conditional, Type(tail[0]));
                    conditional.TrueTypeSlot = Add(conditional, Type(tail[1]));
                    conditional.FalseTypeSlot = Add(conditional, Type(tail[2]));
                    return conditional;
                }
                return type;
            }
            case NodeKind.ReturnType:
                return Type(Nodes(node).Single());
            case NodeKind.TypePredicate:
            case NodeKind.AssertsPredicate:
            {
                // TypePredicate = PredicateSubject, "is", Type ; AssertsPredicate = "asserts", PredicateSubject, [ "is", Type ]
                var predicate = New(Kind.TypePredicate, node);
                var elements = Elements(node);
                if (elements[0] is { Node: null } asserts && asserts.Token.Text == "asserts")
                    Add(predicate, New(Kind.AssertsKeyword, asserts.Token));
                var parts = Nodes(node);
                var subject = OnlyToken(parts[0]);
                predicate.NameSlot = Add(predicate, subject.Text == "this" ? New(Kind.ThisType, subject) : Identifier(subject));   // parameterName
                if (parts.Count > 1)
                    predicate.TypeSlot = Add(predicate, Type(parts[1]));
                return predicate;
            }
            case NodeKind.UnionType:
            case NodeKind.UnconditionalUnionType:
            case NodeKind.IntersectionType:
            case NodeKind.UnconditionalIntersectionType:
            {
                var elements = Elements(node);
                var members = Nodes(node);
                var leading = elements[0].Node is null;
                if (members.Count == 1 && !leading)
                    return Type(members[0]);
                var isUnion = node.Kind is NodeKind.UnionType or NodeKind.UnconditionalUnionType;
                var composite = New(isUnion ? Kind.UnionType : Kind.IntersectionType, node);
                composite.TypesList = AddList(composite, [.. members.Select(Type)]);
                return composite;
            }
            case NodeKind.OperatorType:
            case NodeKind.UnconditionalOperatorType:
                return Type(Nodes(node).Single());
            case NodeKind.KeyOfType:
            case NodeKind.UnconditionalKeyOfType:
            case NodeKind.ReadonlyType:
            case NodeKind.UnconditionalReadonlyType:
            case NodeKind.UniqueSymbolType:
            case NodeKind.UnconditionalUniqueType:
            {
                var typeOperator = New(Kind.TypeOperator, node);
                typeOperator.OperatorKind = Elements(node)[0].Token.Text switch
                {
                    "keyof" => Kind.KeyOfKeyword,
                    "unique" => Kind.UniqueKeyword,
                    _ => Kind.ReadonlyKeyword,
                };
                typeOperator.TypeSlot = Add(typeOperator, Type(Nodes(node).Single()));
                return typeOperator;
            }
            case NodeKind.InferType:
            case NodeKind.ConstrainedInferType:
            {
                var infer = New(Kind.InferType, node);
                var parts = Nodes(node);
                var nameToken = OnlyToken(parts[0]);
                var parameter = New(Kind.TypeParameter, Pos(nameToken), End(parts.Count > 1 ? parts[1] : parts[0]));
                parameter.NameSlot = Add(parameter, Identifier(nameToken));
                if (parts.Count > 2)
                {
                    // The '?' makes this a conditional testing 'infer U' (TypeScript.ebnf).
                    infer.End = parameter.End = End(nameToken);
                    infer.TypeParameterSlot = Add(infer, parameter);
                    var conditional = New(Kind.ConditionalType, node);
                    var branches = Nodes(parts[2]);
                    conditional.CheckTypeSlot = Add(conditional, infer);
                    conditional.ExtendsTypeSlot = Add(conditional, Type(parts[1]));
                    conditional.TrueTypeSlot = Add(conditional, Type(branches[0]));
                    conditional.FalseTypeSlot = Add(conditional, Type(branches[1]));
                    return conditional;
                }
                if (parts.Count > 1)
                    parameter.ConstraintSlot = Add(parameter, Type(parts[1]));
                infer.TypeParameterSlot = Add(infer, parameter);
                return infer;
            }
            case NodeKind.PostfixType:
            {
                var parts = Nodes(node);
                var type = Type(parts[0]);
                foreach (var suffix in parts.Skip(1))
                {
                    if (suffix.Kind == NodeKind.JSDocTypeSuffix)
                    {
                        var wrapper = New(OnlyToken(suffix).Text == "?" ? Kind.JSDocNullableType : Kind.JSDocNonNullableType, type.Pos, End(suffix));
                        wrapper.TypeSlot = Add(wrapper, type);
                        type = wrapper;
                        continue;
                    }
                    var index = Nodes(suffix);
                    if (index.Count == 0)
                    {
                        var array = New(Kind.ArrayType, type.Pos, End(suffix));
                        array.TypeSlot = Add(array, type);     // elementType
                        type = array;
                    }
                    else
                    {
                        var access = New(Kind.IndexedAccessType, type.Pos, End(suffix));
                        access.TypeSlot = Add(access, type);   // objectType
                        access.ExpressionSlot = Add(access, Type(index[0]));   // indexType
                        type = access;
                    }
                }
                return type;
            }
            case NodeKind.PrimaryType:
                return PrimaryType(node);
            case NodeKind.FunctionType:
            case NodeKind.ConstructorType:
            case NodeKind.AbstractConstructorType:
            {
                var modifiers = new List<Node>();
                var current = node;
                if (current.Kind == NodeKind.AbstractConstructorType)
                {
                    modifiers.Add(Modifier(Elements(current)[0].Token));
                    current = Nodes(current).Single();
                }
                var function = New(current.Kind == NodeKind.FunctionType ? Kind.FunctionType : Kind.ConstructorType, node);
                var parts = Nodes(current);
                Signature(function, parts[0]);   // FunctionTypeHead
                function.TypeSlot = Add(function, ReturnType(parts[1]));
                SetModifiers(function, modifiers);
                return function;
            }
            case NodeKind.TypeReference:
                return TypeReference(node);
            case NodeKind.ObjectType:
            {
                var literal = New(Kind.TypeLiteral, node);
                literal.MembersList = AddList(literal, TypeMembers(node));
                return literal;
            }
            default:
                throw Unsupported(node);
        }
    }

    private Node PrimaryType(SyntaxNode node)
    {
        var elements = Elements(node);
        if (elements.Count == 1 && elements[0].Node is null)
        {
            var token = elements[0].Token;
            return token.Text switch
            {
                "this" => New(Kind.ThisType, token),
                "void" => New(Kind.VoidKeyword, token),
                "*" => New(Kind.JSDocAllType, token),
                _ => throw Unsupported(node),
            };
        }
        if (elements[0] is { Node: null } open && open.Token.Text == "(")
        {
            var parenthesized = New(Kind.ParenthesizedType, node);
            parenthesized.TypeSlot = Add(parenthesized, Type(elements[1].Node!));
            return parenthesized;
        }
        var inner = elements[0].Node!;
        switch (inner.Kind)
        {
            case NodeKind.AssertsPredicate:
                return Type(inner);
            case NodeKind.JSDocTypePrefix:
            {
                var token = Elements(inner)[0].Token;
                var wrapper = New(token.Text == "!" ? Kind.JSDocNonNullableType : Kind.JSDocNullableType, inner);
                var type = Type(Nodes(inner).Single());
                // The scanner keeps a coalescing token whole outside a type.
                if (token.Text == "??")
                {
                    var second = New(Kind.JSDocNullableType, token.Span.Start + 1, type.End);
                    second.TypeSlot = Add(second, type);
                    type = second;
                }
                wrapper.TypeSlot = Add(wrapper, type);
                return wrapper;
            }
            case NodeKind.KeywordType:
                return New(KeywordTypes[OnlyToken(inner).Text], inner);
            case NodeKind.TypeReference:
                return TypeReference(inner);
            case NodeKind.TypeQuery:
            {
                var query = New(Kind.TypeQuery, inner);
                var parts = Nodes(inner);
                if (parts[0].Kind != NodeKind.QueryName)
                    return ImportType(inner);
                query.ExpressionSlot = Add(query, EntityName(parts[0]));   // exprName
                if (parts.Count > 1)
                    query.TypeArgumentsList = AddList(query, TypeArguments(parts[1]));
                return query;
            }
            case NodeKind.ObjectType:
            {
                var literal = New(Kind.TypeLiteral, inner);
                literal.MembersList = AddList(literal, TypeMembers(inner));
                return literal;
            }
            case NodeKind.MappedType:
                return MappedType(inner);
            case NodeKind.TupleType:
            {
                var tuple = New(Kind.TupleType, inner);
                tuple.ElementsList = AddList(tuple, [.. Nodes(inner).Select(TupleElement)]);
                return tuple;
            }
            case NodeKind.TemplateLiteralType:
                return TemplateLiteralType(inner);
            case NodeKind.LiteralType:
                return LiteralType(inner);
            case NodeKind.ThisPredicateType:
            {
                var predicate = New(Kind.TypePredicate, inner);
                var thisToken = Elements(inner)[0].Token;
                predicate.NameSlot = Add(predicate, New(Kind.ThisType, thisToken));   // parameterName
                predicate.TypeSlot = Add(predicate, Type(Nodes(inner).Single()));
                return predicate;
            }
            case NodeKind.ImportType:
                return ImportType(inner);
            default:
                throw Unsupported(inner);
        }
    }

    // TypeReference = TypeName, [ TypeArguments ]
    private Node TypeReference(SyntaxNode node)
    {
        var parts = Nodes(node);
        var reference = New(Kind.TypeReference, node);
        reference.NameSlot = Add(reference, EntityName(parts[0]));   // typeName
        if (parts.Count > 1)
            reference.TypeArgumentsList = AddList(reference, TypeArguments(parts[1]));
        return reference;
    }

    // A dotted name in a type (TypeName, QueryName): Identifier or QualifiedName chain.
    private Node EntityName(SyntaxNode node) => EntityName(node, Elements(node));

    private Node EntityName(SyntaxNode node, List<SyntaxElement> elements)
    {
        Node? result = null;
        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            Node name;
            if (element.Node is null)
            {
                if (element.Token.Text == "this" && result is null)
                    name = Identifier(element.Token);
                else
                    continue;
            }
            else if (element.Node.Kind == NodeKind.PrivateQueryName)
            {
                // `typeof this.#x`: the checker resolves the private name in the enclosing class.
                var nameToken = OnlyToken(Nodes(element.Node).Single());
                name = New(Kind.PrivateIdentifier, element.Node);
                name.Text = "#" + UnescapeIdentifier(nameToken.Text);
            }
            else
            {
                name = Identifier(OnlyToken(element.Node));
            }
            if (result is null)
            {
                result = name;
                continue;
            }
            var qualified = New(Kind.QualifiedName, result.Pos, name.End);
            qualified.LeftSlot = Add(qualified, result);
            qualified.RightSlot = Add(qualified, name);
            result = qualified;
        }
        return result ?? throw Unsupported(node, "empty entity name");
    }

    private List<Node> TypeArguments(SyntaxNode node)
    {
        var parts = Elements(node);
        var result = new TypeArgumentList(node.Span.Start, End(node),
            parts.Count >= 2 && parts[^2] is { Node: null, Token.Kind: TokenKind.Comma } comma ? comma.Token.Span.Start : null);
        foreach (var part in parts)
            if (part.Node is { Kind: NodeKind.Type } type)
                result.Add(Type(type));
        return result;
    }

    // MappedType = "{", [ MappedReadonly ], "[", Identifier, "in", Type, [ "as", Type ], "]",
    //              [ MappedOptional ], [ TypeAnnotation ], separator, { TypeMember }, "}"
    private Node MappedType(SyntaxNode node)
    {
        var mapped = New(Kind.MappedType, node);
        var types = 0;
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.MappedReadonly:
                    mapped.ReadonlyTokenSlot = Add(mapped, MappedToken(child, Kind.ReadonlyKeyword));
                    break;
                case NodeKind.Identifier:
                {
                    var token = OnlyToken(child);
                    var parameter = New(Kind.TypeParameter, Pos(token), End(token));
                    parameter.NameSlot = Add(parameter, Identifier(token));
                    mapped.TypeParameterSlot = Add(mapped, parameter);
                    break;
                }
                case NodeKind.Type when types++ == 0:
                {
                    var constraint = Type(child);
                    mapped.TypeParameterSlot!.ConstraintSlot = Add(mapped.TypeParameterSlot, constraint);
                    mapped.TypeParameterSlot.End = constraint.End;
                    break;
                }
                case NodeKind.Type:
                    mapped.NameTypeSlot = Add(mapped, Type(child));
                    break;
                case NodeKind.MappedOptional:
                    mapped.QuestionTokenSlot = Add(mapped, MappedToken(child, Kind.QuestionToken));
                    break;
                case NodeKind.TypeAnnotation:
                    mapped.TypeSlot = Add(mapped, TypeAnnotation(child));
                    break;
            }
        }
        mapped.MembersList = AddList(mapped, TypeMembers(node));
        return mapped;
    }

    // parseMappedType retains the sign instead of the subsequent readonly / ?.
    private Node MappedToken(SyntaxNode node, Kind plain)
    {
        var token = OnlyToken(node);
        return New(token.Text switch { "+" => Kind.PlusToken, "-" => Kind.MinusToken, _ => plain }, token);
    }

    // TupleElement = [ "..." ], ( NamedTupleMember | Type )
    private Node TupleElement(SyntaxNode node)
    {
        var elements = Elements(node);
        var rest = elements[0] is { Node: null } first && first.Token.Text == "...";
        var inner = Nodes(node)[0];
        if (inner.Kind == NodeKind.NamedTupleMember)
        {
            var member = New(Kind.NamedTupleMember, node);
            if (rest)
                member.DotDotDotTokenSlot = Add(member, New(Kind.DotDotDotToken, elements[0].Token));
            var parts = Nodes(inner);
            member.NameSlot = Add(member, Identifier(OnlyToken(parts[0])));
            if (HasToken(inner, "?"))
                member.QuestionTokenSlot = Add(member, New(Kind.QuestionToken, Elements(inner).First(static e => e.Node is null && e.Token.Text == "?").Token));
            var type = TupleElementType(parts[1], HasToken(inner, "...") ? Elements(inner)[^2].Token : null);
            member.TypeSlot = Add(member, type);
            return member;
        }
        return TupleElementType(inner, rest ? elements[0].Token : null);
    }

    private Node TupleElementType(SyntaxNode node, SyntaxToken? dots)
    {
        var type = Type(node);
        if (dots is { } token)
        {
            var rest = New(Kind.RestType, Pos(token), type.End);
            rest.TypeSlot = Add(rest, type);
            return rest;
        }
        // A trailing ? applies to a tuple element only when it wraps the entire type.
        if (type is { Kind: Kind.JSDocNullableType, TypeSlot: { } inner } && type.Pos == inner.Pos)
        {
            var optional = New(Kind.OptionalType, type.Pos, type.End);
            optional.TypeSlot = Add(optional, inner);
            return optional;
        }
        return type;
    }

    private Node LiteralType(SyntaxNode node)
    {
        var type = New(Kind.LiteralType, node);
        var elements = Elements(node);
        Node literal;
        if (elements[0] is { Node: null } first)
        {
            if (first.Token.Text == "-")
            {
                literal = New(Kind.PrefixUnaryExpression, node);
                literal.OperatorKind = Kind.MinusToken;
                literal.ExpressionSlot = Add(literal, Literal(OnlyToken(elements[1].Node!)));   // operand
            }
            else
            {
                literal = Literal(first.Token);
            }
        }
        else
        {
            literal = Literal(OnlyToken(elements[0].Node!));
        }
        type.ExpressionSlot = Add(type, literal);   // literal
        return type;
    }

    private Node TemplateLiteralType(SyntaxNode node) => Template(node, isType: true);

    // parseTypeMemberSemicolon runs before finishNode. The grammar gives the
    // delimiter to the containing object, while the AST includes it in the
    // member's range. Automatic semicolon insertion consumes no trivia.
    private List<Node> TypeMembers(SyntaxNode objectType)
    {
        var members = new List<Node>();
        foreach (var element in Elements(objectType))
        {
            if (element.Node is { Kind: NodeKind.TypeMember } child)
                members.Add(TypeMember(child));
            else if (element.Node is null && element.Token.Text is ";" or "," && members.Count > 0)
                members[^1].End = End(element.Token);
        }
        return members;
    }

    // TypeMember = CallSignature | ConstructSignature | AccessorSignature
    //            | { TypeMemberModifier }, [ ReadonlyModifier ], MemberSignature
    private Node TypeMember(SyntaxNode node)
    {
        var modifiers = new List<Node>();
        Node? member = null;
        foreach (var child in Nodes(node))
        {
            switch (child.Kind)
            {
                case NodeKind.CallSignature:
                    member = New(Kind.CallSignature, node);
                    Signature(member, child);
                    break;
                case NodeKind.ConstructSignature:
                    member = New(Kind.ConstructSignature, node);
                    Signature(member, child);
                    break;
                case NodeKind.AccessorSignature:
                {
                    member = Accessor(child, Pos(node));
                    break;
                }
                case NodeKind.TypeMemberModifier:
                case NodeKind.ReadonlyModifier:
                    modifiers.Add(Modifier(OnlyToken(child)));
                    break;
                case NodeKind.MemberSignature:
                    member = MemberSignature(child, Pos(node), End(node));
                    break;
            }
        }
        SetModifiers(member!, modifiers);
        return member!;
    }

    // MemberSignature = GeneralIndexSignature | IndexSignature
    //                 | PropertyName, [ "?" ], [ CallSignature | TypeAnnotation ], [ SignatureInitializer ]
    private Node MemberSignature(SyntaxNode node, int pos, int end)
    {
        var parts = Nodes(node);
        if (parts[0].Kind is NodeKind.IndexSignature or NodeKind.GeneralIndexSignature)
        {
            var index = IndexSignature(parts[0]);
            index.Pos = pos;
            return index;
        }
        var signature = parts.FirstOrDefault(static part => part.Kind == NodeKind.CallSignature);
        var member = New(signature is null ? Kind.PropertySignature : Kind.MethodSignature, pos, End(node));
        member.NameSlot = Add(member, PropertyName(parts[0]));
        if (Elements(node).FirstOrDefault(static element => element.Node is null && element.Token.Text == "?") is { Node: null } question &&
            question.Token.Text == "?")
            member.PostfixTokenSlot = Add(member, New(Kind.QuestionToken, question.Token));
        if (signature is not null)
            Signature(member, signature);
        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.TypeAnnotation) is { } annotation)
            member.TypeSlot = Add(member, TypeAnnotation(annotation));
        if (parts.FirstOrDefault(static part => part.Kind == NodeKind.SignatureInitializer) is { } initializer)
            member.InitializerSlot = Add(member, InitializerExpression(Nodes(initializer).Single()));
        return member;
    }

    // ---- expressions ---------------------------------------------------------------

    private Node Expression(SyntaxNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node.Kind)
        {
            case NodeKind.Expression:
            {
                var elements = Elements(node);
                var result = Expression(elements[0].Node!);
                for (var index = 1; index + 1 < elements.Count; index += 2)
                {
                    var right = Expression(elements[index + 1].Node!);
                    result = Binary(result, elements[index].Token, right);
                }
                return result;
            }
            case NodeKind.SingleExpression:
            case NodeKind.ForInExpression:
            case NodeKind.UnaryExpression:
            case NodeKind.LeftHandSideExpression:
            case NodeKind.DecoratorOperand:
            case NodeKind.BranchExpression:
                return Operation(node);
            case NodeKind.KeywordOperandExpression:
            case NodeKind.SameLineExpression:
            case NodeKind.ArrowExpressionBody:
            case NodeKind.BranchArrowExpressionBody:
            case NodeKind.YieldOperand:
            case NodeKind.ModuleSpecifierExpression:
            case NodeKind.PrimaryOperand:
                return Expression(Nodes(node).Single());
            case NodeKind.Atom:
                return Atom(node);
            case NodeKind.BranchAtom:
                return BranchAtom(node);
            case NodeKind.ConditionalArrow:
                return Arrow(node);
            default:
                throw Unsupported(node);
        }
    }

    // An @op level node: an atom, a prefix operator and its operand, a binary operator and
    // its operands, or an operand and a suffix.
    private Node Operation(SyntaxNode node)
    {
        if (node.IsBinaryChain)
        {
            var (first, chain) = node.UnrollBinaryChain();
            var result = Expression(first);
            while (chain.TryPop(out var binary))
            {
                CompilationBudget.Checkpoint();
                result = Binary(result, binary.Children[1].Token, Expression(binary.Children[2].Node!));
            }
            return result;
        }
        var elements = Elements(node);
        if (elements.Count == 1)
            return elements[0].Node is { } only ? Expression(only) : TokenExpression(elements[0].Token);
        if (elements.Count == 2 && elements[0].Node is null)
            return Prefix(node, elements[0].Token, Expression(elements[1].Node!));
        if (elements.Count == 3 && elements[1].Node is null)
            return Binary(Expression(elements[0].Node!), elements[1].Token, Expression(elements[2].Node!));
        if (elements.Count == 2 && elements[0].Node is { } operandSyntax && elements[1].Node is { } suffix)
            return Suffix(Expression(operandSyntax), suffix);
        throw Unsupported(node);
    }

    private Node TokenExpression(SyntaxToken token) => token.Text switch
    {
        "this" => New(Kind.ThisKeyword, token),
        "super" => New(Kind.SuperKeyword, token),
        "null" => New(Kind.NullKeyword, token),
        "true" => New(Kind.TrueKeyword, token),
        "false" => New(Kind.FalseKeyword, token),
        _ => token.Kind == TokenKind.Identifier ? Identifier(token) : Literal(token),
    };

    private Node Prefix(SyntaxNode node, SyntaxToken operatorToken, Node operand)
    {
        var kind = operatorToken.Text switch
        {
            "delete" => Kind.DeleteExpression,
            "void" => Kind.VoidExpression,
            "typeof" => Kind.TypeOfExpression,
            "await" => Kind.AwaitExpression,
            _ => Kind.PrefixUnaryExpression,
        };
        var result = New(kind, Pos(operatorToken), operand.End);
        result.OperatorKind = operatorToken.Text switch
        {
            "+" => Kind.PlusToken,
            "-" => Kind.MinusToken,
            "~" => Kind.TildeToken,
            "!" => Kind.ExclamationToken,
            "++" => Kind.PlusPlusToken,
            "--" => Kind.MinusMinusToken,
            _ => Kind.Unknown,
        };
        result.ExpressionSlot = Add(result, operand);   // operand / expression
        return result;
    }

    private static readonly Dictionary<string, Kind> BinaryOperators = new(StringComparer.Ordinal)
    {
        ["="] = Kind.EqualsToken, ["+="] = Kind.PlusEqualsToken, ["-="] = Kind.MinusEqualsToken,
        ["*="] = Kind.AsteriskEqualsToken, ["**="] = Kind.AsteriskAsteriskEqualsToken, ["/="] = Kind.SlashEqualsToken,
        ["%="] = Kind.PercentEqualsToken, ["<<="] = Kind.LessThanLessThanEqualsToken, [">>="] = Kind.GreaterThanGreaterThanEqualsToken,
        [">>>="] = Kind.GreaterThanGreaterThanGreaterThanEqualsToken, ["&="] = Kind.AmpersandEqualsToken, ["|="] = Kind.BarEqualsToken,
        ["^="] = Kind.CaretEqualsToken, ["||="] = Kind.BarBarEqualsToken, ["&&="] = Kind.AmpersandAmpersandEqualsToken,
        ["??="] = Kind.QuestionQuestionEqualsToken, ["||"] = Kind.BarBarToken, ["&&"] = Kind.AmpersandAmpersandToken,
        ["??"] = Kind.QuestionQuestionToken, ["|"] = Kind.BarToken, ["^"] = Kind.CaretToken, ["&"] = Kind.AmpersandToken,
        ["=="] = Kind.EqualsEqualsToken, ["!="] = Kind.ExclamationEqualsToken, ["==="] = Kind.EqualsEqualsEqualsToken,
        ["!=="] = Kind.ExclamationEqualsEqualsToken, ["<"] = Kind.LessThanToken, [">"] = Kind.GreaterThanToken,
        ["<="] = Kind.LessThanEqualsToken, [">="] = Kind.GreaterThanEqualsToken, ["instanceof"] = Kind.InstanceOfKeyword,
        ["in"] = Kind.InKeyword, ["<<"] = Kind.LessThanLessThanToken, [">>"] = Kind.GreaterThanGreaterThanToken,
        [">>>"] = Kind.GreaterThanGreaterThanGreaterThanToken, ["+"] = Kind.PlusToken, ["-"] = Kind.MinusToken,
        ["*"] = Kind.AsteriskToken, ["/"] = Kind.SlashToken, ["%"] = Kind.PercentToken, ["**"] = Kind.AsteriskAsteriskToken,
        [","] = Kind.CommaToken,
    };

    private Node Binary(Node left, SyntaxToken operatorToken, Node right)
    {
        var binary = New(Kind.BinaryExpression, left.Pos, right.End);
        binary.LeftSlot = Add(binary, left);
        var kind = BinaryOperators.TryGetValue(operatorToken.Text, out var found)
            ? found
            : throw new UnsupportedSyntaxException("BinaryOperator", operatorToken.Text) { Span = operatorToken.Span, Diagnostic = InternalDiagnostic("BinaryOperator", operatorToken.Text) };
        binary.OperatorTokenSlot = Add(binary, New(kind, operatorToken));
        binary.RightSlot = Add(binary, right);
        return binary;
    }

    // Every entry of the Expressions table shares its suffix rules. BranchExpression and
    // ForInExpression read `?` with a production of their own, which builds a conditional.
    private static string SuffixName(NodeKind kind) => kind switch
    {
        NodeKind.BranchConditionalSuffix or NodeKind.ForInConditionalSuffix => nameof(NodeKind.ConditionalSuffix),
        _ => kind.ToString(),
    };

    private Node Suffix(Node operand, SyntaxNode suffix, SyntaxNode? leadingTypeArguments = null)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var end = End(suffix);
        var name = SuffixName(suffix.Kind);
        var elements = Elements(suffix);
        var nodes = Nodes(suffix);
        // A base beginning with a call has the same suffixes as any other
        // left-hand-side expression. Its grammar keeps the type arguments
        // before the first suffix separate to avoid trial parsing the call.
        if (suffix.Kind == NodeKind.ExtendsAccess)
        {
            name = elements[0] switch
            {
                { Node: null, Token.Text: "." } => "MemberDotSuffix",
                { Node: null, Token.Text: "[" } => "MemberIndexSuffix",
                { Node.Kind: NodeKind.OptionalChain } => "OptionalChainSuffix",
                { Node.Kind: NodeKind.Arguments } => "CallSuffix",
                { Node.Kind: NodeKind.TemplateLiteral } => "TaggedTemplateSuffix",
                { Node.Kind: NodeKind.ExtendsAssertion } => "NonNullSuffix",
                _ => name,
            };
            if (leadingTypeArguments is not null)
            {
                if (name is "CallSuffix" or "TaggedTemplateSuffix")
                {
                    nodes.Insert(0, leadingTypeArguments);
                    name = "TypeArgumentsSuffix";
                }
                else
                    operand = Instantiation(operand, leadingTypeArguments, End(leadingTypeArguments));
            }
        }
        switch (name)
        {
            case "MemberDotSuffix":
                return PropertyAccess(operand, elements, end, questionDot: false);
            case "MemberIndexSuffix":
            {
                var access = New(Kind.ElementAccessExpression, operand.Pos, end);
                access.ExpressionSlot = Add(access, operand);
                access.ArgumentsList = [Add(access, Expression(nodes.Single()))];
                PropagateOptionalChain(access, operand, questionDot: false);
                return access;
            }
            case "Arguments":
            case "CallSuffix":
            {
                var call = New(Kind.CallExpression, operand.Pos, end);
                call.ExpressionSlot = Add(call, operand);
                call.ArgumentsList = AddList(call, Arguments(suffix.Kind == NodeKind.Arguments ? suffix : UnwrapArguments(nodes.Single())));
                PropagateOptionalChain(call, operand, questionDot: false);
                return call;
            }
            case "OptionalChainSuffix":
            case "OptionalChain":
            {
                if (name == "OptionalChainSuffix" && nodes is [{ Kind: NodeKind.OptionalChain } chain])
                    return Suffix(operand, chain);
                return OptionalChainPart(operand, elements, end);
            }
            case "TaggedTemplateSuffix":
            {
                return TaggedCall(operand, UnwrapTemplate(nodes.Single()), end, []);
            }
            case "NonNullSuffix":
            {
                var nonNull = New(Kind.NonNullExpression, operand.Pos, end);
                nonNull.ExpressionSlot = Add(nonNull, operand);
                return nonNull;
            }
            case "TypeArgumentsSuffix":
            {
                var typeArguments = TypeArguments(nodes[0]);
                var rest = UnwrapCallOrTemplate(nodes[1]);
                if (rest.Kind == NodeKind.Arguments)
                {
                    var call = New(Kind.CallExpression, operand.Pos, end);
                    call.ExpressionSlot = Add(call, operand);
                    call.TypeArgumentsList = AddList(call, typeArguments);
                    call.ArgumentsList = AddList(call, Arguments(rest));
                    PropagateOptionalChain(call, operand, questionDot: false);
                    return call;
                }
                return TaggedCall(operand, rest, end, typeArguments);
            }
            case "InstantiationSuffix":
                return Instantiation(operand, nodes.Single(), end);
            case "PostIncrementSuffix":
            case "PostDecrementSuffix":
            {
                var postfix = New(Kind.PostfixUnaryExpression, operand.Pos, end);
                postfix.ExpressionSlot = Add(postfix, operand);   // operand
                postfix.OperatorKind = name == "PostIncrementSuffix" ? Kind.PlusPlusToken : Kind.MinusMinusToken;
                return postfix;
            }
            case "CastSuffix":
            {
                var cast = New(elements[0].Token.Text == "as" ? Kind.AsExpression : Kind.SatisfiesExpression, operand.Pos, end);
                cast.ExpressionSlot = Add(cast, operand);
                cast.TypeSlot = Add(cast, elements[1].Node is { } type ? Type(type) : ConstTypeReference(elements[1].Token));
                return cast;
            }
            case "ConditionalSuffix":
            {
                var conditional = New(Kind.ConditionalExpression, operand.Pos, end);
                conditional.ConditionSlot = Add(conditional, operand);
                conditional.QuestionTokenSlot = Add(conditional, New(Kind.QuestionToken, elements[0].Token));
                conditional.WhenTrueSlot = Add(conditional, Expression(nodes[0]));
                conditional.ColonTokenSlot = Add(conditional, New(Kind.ColonToken, elements[2].Token));
                conditional.WhenFalseSlot = Add(conditional, Expression(nodes[1]));
                return conditional;
            }
            default:
                throw Unsupported(suffix);
        }
    }

    private Node Instantiation(Node operand, SyntaxNode arguments, int end)
    {
        var instantiation = New(Kind.ExpressionWithTypeArguments, operand.Pos, end);
        instantiation.ExpressionSlot = Add(instantiation, operand);
        instantiation.TypeArgumentsList = AddList(instantiation, TypeArguments(arguments));
        return instantiation;
    }

    // `as const` / `<const>`: upstream parses `const` as a type reference named const.
    private Node ConstTypeReference(SyntaxToken token)
    {
        var reference = New(Kind.TypeReference, token);
        reference.NameSlot = Add(reference, Identifier(token));
        return reference;
    }

    private Node PropertyAccess(Node operand, List<SyntaxElement> elements, int end, bool questionDot)
    {
        var access = New(Kind.PropertyAccessExpression, operand.Pos, end);
        access.ExpressionSlot = Add(access, operand);
        if (elements is [{ Node: { Kind: NodeKind.PrivateChainName } hidden }, ..]) elements = Elements(hidden);
        var hash = elements.FirstOrDefault(static element => element.Node is null && element.Token.Text == "#");
        var nameSyntax = elements.Last(static element => element.Node is not null).Node!;
        var nameToken = OnlyToken(nameSyntax);
        Node name;
        if (hash.Node is null && hash.Token.Text == "#")
        {
            name = New(Kind.PrivateIdentifier, Pos(hash.Token), End(nameToken));
            name.Text = "#" + UnescapeIdentifier(nameToken.Text);
        }
        else
        {
            name = Identifier(nameToken);
        }
        access.NameSlot = Add(access, name);
        PropagateOptionalChain(access, operand, questionDot);
        return access;
    }

    // "?.", ( "[", Expression, "]" | Arguments | [ "#" ], IdentifierName | TypeArguments, Arguments | TemplateLiteral )
    private Node OptionalChainPart(Node operand, List<SyntaxElement> elements, int end)
    {
        // The grammar groups a trailing private name with the chain for
        // TypeScript diagnostics. JavaScript needs each intervening access.
        if (elements is [.., { Node: { Kind: NodeKind.ChainContinuation } tail }, _, { Node.Kind: NodeKind.PrivateChainName }])
        {
            var last = elements[^4];
            var current = OptionalChainPart(operand, elements[..^3], last.Node is { } node ? End(node) : End(last.Token));
            var steps = Elements(tail);
            for (var i = 0; i < steps.Count; i++)
            {
                if (steps[i].Node is { } step)
                {
                    current = step.Kind == NodeKind.ChainProperty
                        ? PropertyAccess(current, Elements(step), End(step), questionDot: false)
                        : Suffix(current, step);
                    continue;
                }
                var access = New(Kind.ElementAccessExpression, current.Pos, End(steps[i + 2].Token));
                access.ExpressionSlot = Add(access, current);
                access.ArgumentsList = [Add(access, Expression(steps[i + 1].Node!))];
                PropagateOptionalChain(access, current, questionDot: false);
                current = access;
                i += 2;
            }
            return PropertyAccess(current, elements[^1..], end, questionDot: false);
        }
        var part = OptionalChainPartWithoutToken(operand, elements, end);
        part.QuestionDotTokenSlot = New(Kind.QuestionDotToken, elements[0].Token);
        part.Children.Insert(1, part.QuestionDotTokenSlot);
        return part;
    }

    private Node OptionalChainPartWithoutToken(Node operand, List<SyntaxElement> elements, int end)
    {
        var rest = elements.Skip(1).ToList();
        if (rest[0] is { Node: null } open && open.Token.Text == "[")
        {
            var access = New(Kind.ElementAccessExpression, operand.Pos, end);
            access.ExpressionSlot = Add(access, operand);
            access.ArgumentsList = [Add(access, Expression(rest[1].Node!))];
            PropagateOptionalChain(access, operand, questionDot: true);
            return access;
        }
        var first = rest[0].Node;
        if (first is not null && UnwrapArgumentsOrNull(first) is { } arguments)
        {
            var call = New(Kind.CallExpression, operand.Pos, end);
            call.ExpressionSlot = Add(call, operand);
            call.ArgumentsList = AddList(call, Arguments(arguments));
            PropagateOptionalChain(call, operand, questionDot: true);
            return call;
        }
        if (first is { Kind: NodeKind.TypeArguments })
        {
            var call = New(Kind.CallExpression, operand.Pos, end);
            call.ExpressionSlot = Add(call, operand);
            call.TypeArgumentsList = AddList(call, TypeArguments(first));
            call.ArgumentsList = AddList(call, Arguments(UnwrapArguments(rest[1].Node!)));
            PropagateOptionalChain(call, operand, questionDot: true);
            return call;
        }
        if (first is { Kind: NodeKind.TemplateLiteral })
        {
            var call = TaggedCall(operand, first, end, []);
            PropagateOptionalChain(call, operand, questionDot: true);
            return call;
        }
        return PropertyAccess(operand, rest, end, questionDot: true);
    }

    private static void PropagateOptionalChain(Node node, Node operand, bool questionDot)
    {
        // parser.tryReparseOptionalChain: a trailing ! is outside the chain
        // unless a continuing access or call needs it as part of the chain.
        if (!questionDot && (operand.Flags & NodeFlags.OptionalChain) == 0)
        {
            if (node.Kind == Kind.TaggedTemplateExpression)
                return;
            var expression = operand;
            while (expression.Kind == Kind.NonNullExpression && (expression.Flags & NodeFlags.OptionalChain) == 0)
                expression = expression.ExpressionSlot!;
            if ((expression.Flags & NodeFlags.OptionalChain) == 0)
                return;
            for (var current = operand; current != expression; current = current.ExpressionSlot!)
                current.Flags |= NodeFlags.OptionalChain;
        }
        node.Flags |= NodeFlags.OptionalChain;
    }

    private static SyntaxNode UnwrapArguments(SyntaxNode node) =>
        UnwrapArgumentsOrNull(node) ?? throw Unsupported(node, "arguments");

    private static SyntaxNode? UnwrapArgumentsOrNull(SyntaxNode node)
    {
        while (node.Kind != NodeKind.Arguments)
        {
            if (node.Kind is not (NodeKind.CallArguments or NodeKind.CallSuffix))
                return null;
            node = Nodes(node).Single();
        }
        return node;
    }

    private static SyntaxNode UnwrapTemplate(SyntaxNode node)
    {
        while (node.Kind != NodeKind.TemplateLiteral)
            node = Nodes(node).Single();
        return node;
    }

    private static SyntaxNode UnwrapCallOrTemplate(SyntaxNode node)
    {
        while (node.Kind is not (NodeKind.Arguments or NodeKind.TemplateLiteral))
            node = Nodes(node).Single();
        return node;
    }

    // Arguments = "(", [ Argument, { ",", Argument }, [ "," ] ], ")" ; Argument = [ "..." ], SingleExpression
    private List<Node> Arguments(SyntaxNode node)
    {
        var result = new List<Node>();
        foreach (var argument in Nodes(node))
        {
            var parts = Elements(argument);
            var value = Expression(parts[^1].Node!);
            if (parts[0] is { Node: null } spread && spread.Token.Text == "...")
            {
                var element = New(Kind.SpreadElement, Pos(spread.Token), value.End);
                element.ExpressionSlot = Add(element, value);
                value = element;
            }
            result.Add(value);
        }
        return result;
    }

    private Node Atom(SyntaxNode node)
    {
        var elements = Elements(node);
        if (elements.Count == 1 && elements[0].Node is null)
            return TokenExpression(elements[0].Token);
        if (elements[0] is { Node: null } open && open.Token.Text == "(")
        {
            var parenthesized = New(Kind.ParenthesizedExpression, node);
            parenthesized.ExpressionSlot = Add(parenthesized, Expression(elements[1].Node!));
            return parenthesized;
        }
        var inner = elements[0].Node!;
        switch (inner.Kind)
        {
            case NodeKind.Identifier:
            case NodeKind.KeywordOperand:
                return Identifier(OnlyToken(inner));
            case NodeKind.Literal:
                return LiteralExpression(inner);
            case NodeKind.TemplateLiteral:
                return Template(inner);
            case NodeKind.ArrayLiteral:
                return ArrayLiteral(inner);
            case NodeKind.ObjectLiteral:
                return ObjectLiteral(inner);
            case NodeKind.ArrowFunction:
                return Arrow(inner);
            case NodeKind.FunctionExpression:
                return Function(inner, Kind.FunctionExpression);
            case NodeKind.AsyncFunctionExpression:
            {
                var function = Function(Nodes(inner).Single(), Kind.FunctionExpression);
                function.Pos = Pos(inner);
                SetModifiers(function, [Modifier(Elements(inner)[0].Token)]);
                return function;
            }
            case NodeKind.ClassExpression:
                return Class(inner, Kind.ClassExpression);
            case NodeKind.NewExpression:
                return New(inner);
            case NodeKind.YieldExpression:
            {
                var yield = New(Kind.YieldExpression, inner);
                foreach (var element in Elements(inner))
                {
                    if (element.Node is null && element.Token.Text == "*")
                        yield.AsteriskTokenSlot = Add(yield, New(Kind.AsteriskToken, element.Token));
                    else if (element.Node is { } operand)
                        yield.ExpressionSlot = Add(yield, Expression(operand));
                }
                return yield;
            }
            case NodeKind.JsxElement:
                return JsxElement(inner);
            case NodeKind.TypeAssertion:
            {
                var assertion = New(Kind.TypeAssertionExpression, inner);
                var parts = Nodes(inner);
                var head = Elements(parts[0]);
                assertion.TypeSlot = Add(assertion, head[1].Node is { } type ? Type(type) : ConstTypeReference(head[1].Token));
                assertion.ExpressionSlot = Add(assertion, Expression(parts[1]));
                return assertion;
            }
            case NodeKind.PrivateNameOperand:
            {
                var nameToken = OnlyToken(Nodes(inner).Single());
                var name = New(Kind.PrivateIdentifier, inner);
                name.Text = "#" + UnescapeIdentifier(nameToken.Text);
                return name;
            }
            case NodeKind.ImportExpression:
                return ImportExpression(inner);
            case NodeKind.DecoratedClassExpression:
                return DecoratedClass(inner, [], null);
            default:
                throw Unsupported(inner);
        }
    }

    // ArrowFunction = ArrowHead, ArrowBody ; ArrowHead = [ AsyncArrowModifier ], ArrowParameters, "=>"
    private Node Arrow(SyntaxNode node)
    {
        var arrow = New(Kind.ArrowFunction, node);
        var parts = Nodes(node);
        var head = parts[0];
        var modifiers = new List<Node>();
        foreach (var element in Elements(head))
        {
            if (element.Node is not { } child)
            {
                if (element.Token.Text == "=>")
                    Add(arrow, New(Kind.EqualsGreaterThanToken, element.Token));
                continue;
            }
            switch (child.Kind)
            {
                case NodeKind.AsyncArrowModifier:
                    modifiers.Add(Modifier(OnlyToken(child)));
                    break;
                case NodeKind.ArrowParameters:
                {
                    var arrowParts = Nodes(child);
                    if (arrowParts.Count == 1 && arrowParts[0].Kind == NodeKind.Identifier)
                    {
                        var token = OnlyToken(arrowParts[0]);
                        var parameter = New(Kind.Parameter, token);
                        parameter.NameSlot = Add(parameter, Identifier(token));
                        arrow.ParametersList = [Add(arrow, parameter)];
                    }
                    else
                    {
                        Signature(arrow, child);
                    }
                    break;
                }
            }
        }
        var body = Nodes(parts[1]).Single();
        arrow.BodySlot = Add(arrow, body.Kind == NodeKind.FunctionBody ? Block(body) : Expression(body));
        SetModifiers(arrow, modifiers);
        return arrow;
    }

    private Node New(SyntaxNode node)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var elements = Elements(node);
        if (elements[1] is { Node: null } dot && dot.Token.Text == ".")
        {
            var meta = New(Kind.MetaProperty, node);
            meta.OperatorKind = Kind.NewKeyword;   // keywordToken
            meta.NameSlot = Add(meta, Identifier(OnlyToken(elements[2].Node!)));
            return meta;
        }
        var expression = New(Kind.NewExpression, node);
        foreach (var element in elements.Skip(1))
        {
            if (element.Node is not { } child)
                continue;
            switch (child.Kind)
            {
                case NodeKind.NewCallee:
                    expression.ExpressionSlot = Add(expression, NewCallee(child));
                    break;
                case NodeKind.TypeArguments:
                    expression.TypeArgumentsList = AddList(expression, TypeArguments(child));
                    break;
                case NodeKind.NewShiftTypeArguments:
                    expression.TypeArgumentsList = AddList(expression, TypeArguments(Nodes(child).Single()));
                    break;
                case NodeKind.Arguments:
                    expression.ArgumentsList = AddList(expression, Arguments(child));
                    break;
            }
        }
        return expression;
    }

    // NewCallee = NewCalleeHead, { NewCalleeAccess }, [ NewCalleeTypedTemplate, { NewCalleeAccess } ]
    private Node NewCallee(SyntaxNode node)
    {
        Node? result = null;
        foreach (var part in Nodes(node))
        {
            switch (part.Kind)
            {
                case NodeKind.NewCalleeHead:
                {
                    var headElements = Elements(part);
                    if (headElements.Count == 1 && headElements[0].Node is null)
                        result = TokenExpression(headElements[0].Token);
                    else if (headElements[0] is { Node: null } open && open.Token.Text == "(")
                    {
                        result = New(Kind.ParenthesizedExpression, part);
                        result.ExpressionSlot = Add(result, Expression(headElements[1].Node!));
                    }
                    else
                    {
                        var head = headElements[0].Node!;
                        result = head.Kind switch
                        {
                            NodeKind.NewExpression => New(head),
                            NodeKind.Identifier => Identifier(OnlyToken(head)),
                            NodeKind.FunctionExpression => Function(head, Kind.FunctionExpression),
                            NodeKind.ClassExpression => Class(head, Kind.ClassExpression),
                            NodeKind.NewPrimary => NewPrimary(head),
                            _ => throw Unsupported(head),
                        };
                    }
                    break;
                }
                case NodeKind.NewCalleeAccess:
                {
                    var accessElements = Elements(part);
                    var first = accessElements[0];
                    if (first.Node is null && first.Token.Text == ".")
                        result = PropertyAccess(result!, accessElements, End(part), questionDot: false);
                    else if (first.Node is null && first.Token.Text == "[")
                    {
                        var access = New(Kind.ElementAccessExpression, result!.Pos, End(part));
                        access.ExpressionSlot = Add(access, result);
                        access.ArgumentsList = [Add(access, Expression(accessElements[1].Node!))];
                        result = access;
                    }
                    else if (first.Node is { Kind: NodeKind.NewCalleeAssertion })
                    {
                        var nonNull = New(Kind.NonNullExpression, result!.Pos, End(part));
                        nonNull.ExpressionSlot = Add(nonNull, result);
                        result = nonNull;
                    }
                    else
                    {
                        result = TaggedCall(result!, UnwrapTemplate(first.Node!), End(part), []);
                    }
                    break;
                }
                case NodeKind.NewCalleeTypedTemplate:
                {
                    // ``new A<B>`x`.C()``: the tag with its type arguments is the callee's head.
                    var typed = Nodes(part);
                    result = TaggedCall(result!, UnwrapTemplate(typed[1]), End(part), TypeArguments(typed[0]));
                    break;
                }
                default:
                    throw Unsupported(node);
            }
        }
        return result ?? throw Unsupported(node, "empty callee");
    }

    private Node NewPrimary(SyntaxNode node)
    {
        var inner = Nodes(node).Single();
        return inner.Kind switch
        {
            NodeKind.Literal => LiteralExpression(inner),
            NodeKind.TemplateLiteral => Template(inner),
            NodeKind.ArrayLiteral => ArrayLiteral(inner),
            NodeKind.ObjectLiteral => ObjectLiteral(inner),
            _ => throw Unsupported(inner),
        };
    }

    private Node LiteralExpression(SyntaxNode node)
    {
        var token = OnlyToken(node);
        return TokenExpression(token);
    }

    private Node ArrayLiteral(SyntaxNode node)
    {
        var array = New(Kind.ArrayLiteralExpression, node);
        var elements = new List<Node>();
        var sawElement = false;
        foreach (var part in Elements(node))
        {
            if (part.Node is null)
            {
                if (part.Token.Text == ",")
                {
                    if (!sawElement)
                        elements.Add(New(Kind.OmittedExpression, Pos(part.Token), Pos(part.Token)));
                    sawElement = false;
                }
                continue;
            }
            sawElement = true;
            var itemParts = Elements(part.Node);   // ArrayElement = [ "..." ], SingleExpression
            var value = Expression(itemParts[^1].Node!);
            if (itemParts[0] is { Node: null } spread && spread.Token.Text == "...")
            {
                var element = New(Kind.SpreadElement, Pos(spread.Token), value.End);
                element.ExpressionSlot = Add(element, value);
                value = element;
            }
            elements.Add(value);
        }
        array.ElementsList = AddList(array, elements);
        return array;
    }

    private Node ObjectLiteral(SyntaxNode node)
    {
        var literal = New(Kind.ObjectLiteralExpression, node);
        literal.PropertiesList = AddList(literal, [.. Nodes(node).Select(child => ObjectProperty(child, []))]);
        return literal;
    }

    // PropertyAssignment = "...", SingleExpression | GetAccessor | SetAccessor | ModifiedProperty
    //                    | MethodProperty | PropertyName, [ ObjectMemberMark ], [ ":", SingleExpression | Initializer ]
    private Node ObjectProperty(SyntaxNode node, List<Node> modifiers)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        var elements = Elements(node);
        Node property;
        if (elements[0] is { Node: null } spread && spread.Token.Text == "...")
        {
            property = New(Kind.SpreadAssignment, node);
            property.ExpressionSlot = Add(property, Expression(elements[1].Node!));
            SetModifiers(property, modifiers);
            return property;
        }
        var first = elements[0].Node!;
        switch (first.Kind)
        {
            case NodeKind.GetAccessor:
            case NodeKind.SetAccessor:
                property = Accessor(first, Pos(node));
                SetModifiers(property, modifiers);
                return property;
            case NodeKind.ModifiedProperty:
            {
                var parts = Elements(first);
                var modifier = Modifier(OnlyToken(parts[0].Node!));
                return ObjectProperty(parts[1].Node!, [.. modifiers, modifier]);
            }
            case NodeKind.MethodProperty:
            {
                var method = New(Kind.MethodDeclaration, node);
                var methodModifiers = new List<Node>(modifiers);
                foreach (var element in Elements(first))
                {
                    if (element.Node is not { } child)
                    {
                        if (element.Token.Text == "*")
                            method.AsteriskTokenSlot = Add(method, New(Kind.AsteriskToken, element.Token));
                        continue;
                    }
                    switch (child.Kind)
                    {
                        case NodeKind.AsyncMethodModifier:
                            methodModifiers.Add(Modifier(OnlyToken(child)));
                            break;
                        case NodeKind.PropertyName:
                            method.NameSlot = Add(method, PropertyName(child));
                            break;
                        case NodeKind.ObjectMemberMark:
                            method.PostfixTokenSlot = Add(method, New(OnlyToken(child).Text == "?" ? Kind.QuestionToken : Kind.ExclamationToken, child));
                            break;
                        case NodeKind.CallSignature:
                            Signature(method, child);
                            break;
                        case NodeKind.FunctionBody:
                            method.BodySlot = Add(method, Block(child));
                            break;
                    }
                }
                SetModifiers(method, methodModifiers);
                return method;
            }
            case NodeKind.PropertyName:
            {
                var name = PropertyName(first);
                var colon = elements.FindIndex(static element => element.Node is null && element.Token.Text == ":");
                if (colon >= 0)
                {
                    property = New(Kind.PropertyAssignment, node);
                    property.NameSlot = Add(property, name);
                    if (elements.FirstOrDefault(static element => element.Node?.Kind == NodeKind.ObjectMemberMark).Node is { } mark)
                        property.PostfixTokenSlot = Add(property, New(HasToken(mark, "!") ? Kind.ExclamationToken : Kind.QuestionToken, mark));
                    property.InitializerSlot = Add(property, Expression(elements[colon + 1].Node!));
                }
                else
                {
                    if (name.Kind != Kind.Identifier)
                        throw Invalid(node, "shorthand property with a non-identifier name", "':' expected.");
                    property = New(Kind.ShorthandPropertyAssignment, node);
                    property.NameSlot = Add(property, name);
                    if (elements.FirstOrDefault(static element => element.Node?.Kind == NodeKind.ObjectMemberMark).Node is { } mark)
                        property.PostfixTokenSlot = Add(property, New(HasToken(mark, "!") ? Kind.ExclamationToken : Kind.QuestionToken, mark));
                    if (elements.FirstOrDefault(static element => element.Node?.Kind == NodeKind.Initializer).Node is { } initializer)
                    {
                        property.EqualsTokenSlot = Add(property, New(Kind.EqualsToken, FirstToken(initializer)!.Value));
                        property.ObjectAssignmentInitializerSlot = Add(property, InitializerExpression(initializer));
                    }
                }
                SetModifiers(property, modifiers);
                return property;
            }
            default:
                throw Unsupported(node);
        }
    }

    private Node Identifier(SyntaxToken token)
    {
        var identifier = New(Kind.Identifier, token);
        identifier.Text = token.Text.Contains('\\') ? UnescapeIdentifier(token.Text) : token.Text;
        return identifier;
    }

    private Node Literal(SyntaxToken token)
    {
        Node literal;
        switch (token.Kind)
        {
            case TokenKind.StringLiteral:
                literal = New(Kind.StringLiteral, token);
                literal.Text = UnquoteString(token.Text);
                return literal;
            case TokenKind.RegularExpressionLiteral:
                literal = New(Kind.RegularExpressionLiteral, token);
                break;
            case TokenKind.BigDecimalIntegerLiteral or TokenKind.BigHexIntegerLiteral or TokenKind.BigOctalIntegerLiteral or TokenKind.BigBinaryIntegerLiteral:
                literal = New(Kind.BigIntLiteral, token);
                literal.Text = token.Kind is TokenKind.BigBinaryIntegerLiteral or TokenKind.BigOctalIntegerLiteral
                    ? Checking.JsNumber.ParsePseudoBigInt(token.Text, false) + "n"
                    : token.Text.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();
                return literal;
            case TokenKind.DecimalLiteral or TokenKind.HexIntegerLiteral or TokenKind.OctalIntegerLiteral or TokenKind.OctalIntegerLiteral2 or TokenKind.BinaryIntegerLiteral:
                literal = New(Kind.NumericLiteral, token);
                literal.Text = NumericText(token.Text);
                return literal;
            default:
                return token.Text switch
                {
                    "true" => New(Kind.TrueKeyword, token),
                    "false" => New(Kind.FalseKeyword, token),
                    "null" => New(Kind.NullKeyword, token),
                    _ => throw new UnsupportedSyntaxException("Literal", token.Kind.ToString()) { Span = token.Span, Diagnostic = InternalDiagnostic("Literal", token.Kind.ToString()) },
                };
        }
        literal.Text = token.Text;
        return literal;
    }

    // A numeric literal's value from its text: decimal, or hexadecimal, octal or binary
    // with a prefix; null for a legacy octal or other leading-zero form, which strict
    // TypeScript refuses.
    internal static double? NumberValue(string raw)
    {
        var text = raw.Replace("_", "", StringComparison.Ordinal);
        if (text.Length > 1 && text[0] == '0' && char.ToLowerInvariant(text[1]) is 'x' or 'o' or 'b')
        {
            if (text.Length < 3)
                return null;
            var radix = char.ToLowerInvariant(text[1]) switch { 'x' => 16, 'o' => 8, _ => 2 };
            var result = System.Numerics.BigInteger.Zero;
            foreach (var digit in text[2..])
            {
                if (!Uri.IsHexDigit(digit))
                    return null;
                var digitValue = Convert.ToInt32(digit.ToString(), 16);
                if (digitValue >= radix)
                    return null;
                result = result * radix + digitValue;
            }
            // BigInteger's direct conversion truncates. The decimal parser rounds
            // the exact integer once to binary64, including ties to even.
            return double.Parse(result.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }
        if (text.Length > 1 && text[0] == '0' && char.IsAsciiDigit(text[1]))
            return null;
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string NumericText(string raw) =>
        (NumberValue(raw) ?? Sloppy(raw)) is { } value ? Checking.JsNumber.ToString(value) : raw;

    // `010` is 8 and `09` is 9, in JavaScript that is not strict.
    private static double? Sloppy(string raw) => raw is not ['0', _, ..] || !raw.All(static digit => char.IsAsciiDigit(digit) || digit is '.' or 'e' or 'E' or '+' or '-') ? null
        : raw.All(static digit => digit is >= '0' and <= '7') ? raw.Aggregate(0.0, static (sum, digit) => sum * 8 + (digit - '0'))
        : double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string UnquoteString(string raw)
    {
        if (raw.Length < 2)
            return raw;
        var body = raw[1..^1];
        if (!body.Contains('\\'))
            return body;
        var result = new StringBuilder();
        for (var index = 0; index < body.Length; index++)
        {
            var character = body[index];
            if (character != '\\' || index + 1 >= body.Length)
            {
                result.Append(character);
                continue;
            }
            var next = body[++index];
            switch (next)
            {
                case 'n': result.Append('\n'); break;
                case 't': result.Append('\t'); break;
                case 'r': result.Append('\r'); break;
                case 'b': result.Append('\b'); break;
                case 'f': result.Append('\f'); break;
                case 'v': result.Append('\v'); break;
                // `\0`, and `\101` in JavaScript that is not strict: up to three digits that make no more than 255.
                case >= '0' and <= '7':
                    var octal = next - '0';
                    while (octal < 32 && index + 1 < body.Length && body[index + 1] is >= '0' and <= '7')
                        octal = octal * 8 + body[++index] - '0';
                    result.Append((char)octal);
                    break;
                case '\r':
                    if (index + 1 < body.Length && body[index + 1] == '\n')
                        index++;
                    break;
                case '\n' or '\u2028' or '\u2029': break;
                case 'x' when index + 2 < body.Length && int.TryParse(body.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex):
                    result.Append((char)hex);
                    index += 2;
                    break;
                case 'u':
                    index = AppendUnicodeEscape(body, index, result);
                    break;
                default: result.Append(next); break;
            }
        }
        return result.ToString();
    }

    internal static string UnescapeIdentifier(string raw)
    {
        var result = new StringBuilder();
        for (var index = 0; index < raw.Length; index++)
        {
            if (raw[index] == '\\' && index + 1 < raw.Length && raw[index + 1] == 'u')
                index = AppendUnicodeEscape(raw, index + 1, result);
            else
                result.Append(raw[index]);
        }
        return result.ToString();
    }

    // `index` is at the 'u'; returns the index of the escape's last character. A malformed
    // escape (the scanner reports it) is kept as written.
    private static int AppendUnicodeEscape(string text, int index, StringBuilder result)
    {
        if (index + 1 < text.Length && text[index + 1] == '{')
        {
            var close = text.IndexOf('}', index);
            if (close > index + 2 && int.TryParse(text.AsSpan(index + 2, close - index - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value) &&
                value is >= 0 and <= 0x10FFFF)
            {
                result.Append(value is >= 0xD800 and <= 0xDFFF ? ((char)value).ToString() : char.ConvertFromUtf32(value));
                return close;
            }
        }
        else if (index + 4 < text.Length && int.TryParse(text.AsSpan(index + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var unit))
        {
            result.Append((char)unit);
            return index + 4;
        }
        result.Append('\\').Append('u');
        return index;
    }
}

// A grammar shape the adapter does not build, named by its rule. The comparison harness
// reports these as skipped cases, by rule.
internal sealed class UnsupportedSyntaxException(string rule, string? detail)
    : Exception(detail is null ? $"The AST adapter does not build {rule}." : $"The AST adapter does not build {rule} ({detail}).")
{
    public string Rule { get; } = rule;

    public string? Detail { get; } = detail;

    // Where the shape is, for the compiler's diagnostic.
    public SourceSpan? Span { get; init; }

    // A malformed source or an inconsistent grammar shape. Profile policy
    // is applied on the checked tree, never by this exception.
    public bool InvalidSource { get; init; }
    public string? Diagnostic { get; init; }
}
