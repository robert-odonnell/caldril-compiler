using System.Collections.Immutable;
using Caldril.Core;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

// See parser.go, isAwaitExpression, isYieldExpression and reparseTopLevelAwait.
// A word followed by an identifier or literal on its own line is unambiguous.
// For the remaining cases use the enclosing function, including its parameter
// defaults. Only the parser's view changes. The physical tokens remain available
// to the syntax checks, diagnostics and the Caldril profile.
internal static class ContextualWords
{
    // At module scope an ambiguous await becomes an operator on a statement
    // reparse. In an async function it is already an operator on the first pass.
    private readonly record struct Context(bool Await, bool Yield, bool MayReparse = false);
    private enum AwaitScope { Statement, PropertyName, Local }

    internal static bool Candidate(ImmutableArray<SyntaxToken> tokens, int i)
    {
        if (tokens[i].Kind is not (TokenKind.Await or TokenKind.Yield) ||
            i > 0 && tokens[i - 1].Kind is TokenKind.Dot or TokenKind.QuestionMarkDot or TokenKind.Hashtag or TokenKind.For)
            return false;
        var next = tokens[i + 1];
        return next.NewlineBefore || next.Kind is TokenKind.In or TokenKind.Instanceof or TokenKind.Of or TokenKind.Extends ||
            next.Kind is not (TokenKind.Identifier or TokenKind.StringLiteral or
            >= TokenKind.DecimalLiteral and <= TokenKind.BigBinaryIntegerLiteral or
            >= TokenKind.True and <= TokenKind.Out);
    }

    // Preserve computed names during the trial. In particular, "get [await]()"
    // loses its accessor boundary if the method-head guard sees a missing operand.
    internal static HashSet<int>? TrialNames(ImmutableArray<SyntaxToken> tokens)
    {
        HashSet<int>? names = null;
        for (var i = 0; i < tokens.Length - 1; i++)
        {
            if (!Candidate(tokens, i))
                continue;
            names ??= [];
            if (i > 0 && tokens[i - 1].Kind is TokenKind.OpenBracket or TokenKind.At)
                names.Add(tokens[i].Span.Start);
        }
        return names;
    }

    internal static HashSet<int> IdentifierStarts(SyntaxNode root, ImmutableArray<SyntaxToken> tokens,
        ExternalModuleIndicatorOptions options)
    {
        var module = options.Force || options.Jsx && tokens.Any(static t => t.Kind == TokenKind.JsxOpen) ||
            root.PartNodes.Any(n => n.PartNodes.Any(s => s.Kind is NodeKind.ExportDeclaration or NodeKind.ImportDeclaration)) ||
            HasImportMeta(tokens);
        var index = 0;
        var names = new HashSet<int>();
        var top = new Context(Await: module, Yield: false, MayReparse: module);
        var computed = new List<int>();
        var reparse = false;
        var exported = false;
        Visit(root, top, null, AwaitScope.Statement);
        Consume(int.MaxValue, top, false, AwaitScope.Local);
        return names;

        // Walk in source order, including tokens skipped during recovery. E.g.
        // the second await of f(await = await) has no operand in the trial.
        void Visit(SyntaxNode node, Context context, SyntaxNode? parent, AwaitScope scope, Context? nameContext = null)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            CompilationBudget.Checkpoint();
            var statement = module && node.Kind == NodeKind.Statement && parent?.Kind == NodeKind.Program;
            if (statement)
            {
                reparse = false;
                computed.Clear();
                exported = node.PartNodes.Any(n => n.Kind == NodeKind.ExportDeclaration);
            }
            switch (node.Kind)
            {
                case NodeKind.PropertyName:
                    // parsePropertyName restores statementHasAwaitIdentifier.
                    // The name participates if another identifier in this
                    // statement triggers the module reparse.
                    scope = AwaitScope.PropertyName;
                    if (nameContext is { } outer)
                        context = outer;
                    break;
                case NodeKind.FunctionBody:
                    scope = AwaitScope.Local;
                    break;
                case NodeKind.DefaultExpression:
                case NodeKind.ExportBody when node.Tokens.Any(t => t.Kind == TokenKind.Assign):
                case NodeKind.ClassDeclaration when exported:
                    // Export assignments and exported class bodies start in
                    // await context even before a possible module reparse.
                    context = context with { MayReparse = false };
                    break;
                case NodeKind.FunctionDeclaration or NodeKind.DefaultFunctionDeclaration or NodeKind.FunctionExpression:
                    context = new(parent?.Kind is NodeKind.AsyncFunctionDeclaration or NodeKind.DefaultAsyncFunctionDeclaration
                            or NodeKind.AsyncFunctionExpression,
                        node.Parts.Any(p => p.Node is null && p.Token.Kind == TokenKind.Multiply));
                    break;
                case NodeKind.ArrowFunction or NodeKind.BranchArrowFunction or NodeKind.ConditionalArrow:
                    context = new(node.PartNodes.Any(n => n.Kind == NodeKind.ArrowHead &&
                        n.PartNodes.Any(p => p.Kind == NodeKind.AsyncArrowModifier)), false);
                    break;
                case NodeKind.MethodProperty:
                    nameContext = context;
                    context = new(node.PartNodes.Any(n => n.Kind == NodeKind.AsyncMethodModifier),
                        node.Parts.Any(p => p.Node is null && p.Token.Kind == TokenKind.Multiply));
                    break;
                case NodeKind.MemberTail when node.PartNodes.Any(n => n.Kind == NodeKind.CallSignature):
                    context = context with { Yield = parent?.Parts.Any(p => p.Node is null && p.Token.Kind == TokenKind.Multiply) == true };
                    break;
                case NodeKind.ClassElement:
                    nameContext = context;
                    context = new(node.PartNodes.Any(n => n.Kind == NodeKind.MemberModifier &&
                        n.PartNodes.Any(p => p.Tokens.Any(t => t.Kind == TokenKind.Async))), false);
                    break;
                case NodeKind.GetAccessor or NodeKind.SetAccessor:
                    nameContext ??= context;
                    context = default;
                    break;
                case NodeKind.StaticBlock:
                    context = new(true, false);
                    break;
            }
            var keep = node.Kind is NodeKind.KeywordName or NodeKind.ClassKeywordName or NodeKind.ReservedWord or NodeKind.UsingModifier;
            foreach (var child in node.Children)
            {
                if (child.Node is not { } inner)
                    continue;
                Consume(inner.Span.Start, context, keep, scope);
                // The computed name is evaluated outside its method or accessor.
                var passNameContext = inner.IsSynthetic || inner.Kind is NodeKind.MemberBody or
                    NodeKind.PropertyName or NodeKind.GetAccessor or NodeKind.SetAccessor;
                Visit(inner, context, node.IsSynthetic ? parent : node, scope, passNameContext ? nameContext : null);
            }
            Consume(node.Span.Start + node.Span.Length, context, keep, scope);
            if (statement && !reparse && computed.Count != 0)
                names.UnionWith(computed);
        }

        void Consume(int end, Context context, bool keep, AwaitScope scope)
        {
            for (; index < tokens.Length - 1 && tokens[index].Span.Start < end; index++)
            {
                var candidate = !keep && Candidate(tokens, index);
                var token = tokens[index];
                // A dotted name such as obj.await also calls newIdentifier,
                // even though it can never become an await expression.
                if (token.Kind == TokenKind.Await && module && scope == AwaitScope.Statement &&
                    (context.MayReparse || !context.Await) &&
                    (candidate || index > 0 && tokens[index - 1].Kind is TokenKind.Dot or TokenKind.QuestionMarkDot))
                    reparse = true;
                if (!candidate)
                    continue;
                if (token.Kind == TokenKind.Await && context.MayReparse && scope == AwaitScope.PropertyName)
                    computed.Add(token.Span.Start);
                else if (!(token.Kind == TokenKind.Await ? context.Await : context.Yield))
                    names.Add(token.Span.Start);
            }
        }
    }

    private static bool HasImportMeta(ImmutableArray<SyntaxToken> tokens)
    {
        for (var i = 0; i + 2 < tokens.Length; i++)
            if (tokens[i].Kind == TokenKind.Import && tokens[i + 1].Kind == TokenKind.Dot && tokens[i + 2].Text == "meta")
                return true;
        return false;
    }
}
