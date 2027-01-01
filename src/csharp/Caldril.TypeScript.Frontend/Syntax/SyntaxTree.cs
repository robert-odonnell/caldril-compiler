using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using System.Text;
using Rdpg.Runtime;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Syntax;

internal readonly record struct SyntaxToken(TokenKind Kind, SourceSpan Span, string Text, bool NewlineBefore);

// A node of the parse tree exactly as the grammar built it: its rule, its span,
// and its children in source order, each a node or a token. Nothing is
// collapsed or renamed; the reading layer above decides what a shape means.
internal sealed class SyntaxNode
{
    internal SyntaxNode(NodeKind kind, SourceSpan span, ImmutableArray<SyntaxElement> children)
    {
        Kind = kind;
        Span = span;
        Children = children;
        // Pratt parsing closes each left operand before opening the next operator.
        // The adapter also walks that binary chain iteratively. Count it as one
        // level for the recursive budget, retaining the real height for consumers
        // that still walk the tree recursively.
        Height = NestedHeight = 1;
        foreach (ref readonly var child in children.AsSpan())
            if (child.Node is { } node)
            {
                Height = Math.Max(Height, node.Height + 1);
                var chain = node == children[0].Node && IsBinaryChain;
                NestedHeight = Math.Max(NestedHeight, node.NestedHeight + (chain ? 0 : 1));
            }
    }

    internal int Height { get; }
    internal int NestedHeight { get; }
    private bool IsBinaryOperation =>
        Kind is NodeKind.SingleExpression or NodeKind.ForInExpression or NodeKind.BranchExpression &&
        Children is [{ Node: not null }, { Node: null }, { Node: not null }];

    internal bool IsBinaryChain => IsBinaryOperation && Children[0].Node!.IsBinaryOperation;

    // The leftmost operand followed by operations in evaluation order. The
    // grammar already decided precedence and grouping, including right operands.
    internal (SyntaxNode First, Stack<SyntaxNode> Operations) UnrollBinaryChain()
    {
        var operations = new Stack<SyntaxNode>();
        var node = this;
        while (node.IsBinaryOperation)
        {
            CompilationBudget.Checkpoint();
            operations.Push(node);
            node = node.Children[0].Node!;
        }
        return (node, operations);
    }

    public NodeKind Kind { get; }

    public SourceSpan Span { get; }

    public ImmutableArray<SyntaxElement> Children { get; }

    public IEnumerable<SyntaxToken> Tokens => Children.Where(static child => child.Node is null).Select(static child => child.Token);

    // The children with the grammar's synthetic grouping nodes (`__syn…`, an
    // optional, repetition or group the generator introduced) replaced by
    // their own parts, recursively: what the rule's production reads as.
    public IEnumerable<SyntaxElement> Parts
    {
        get
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            return Children.SelectMany(static child => child.Node is { } node && node.IsSynthetic ? node.Parts : [child]);
        }
    }

    public IEnumerable<SyntaxNode> PartNodes => Parts.Where(static part => part.Node is not null).Select(static part => part.Node!);

    public bool IsSynthetic => IsSyntheticKind(Kind);

    // By number, because every walk of the tree asks it of every node.
    private static readonly bool[] Synthetic = [.. Enumerable.Range(0, Enum.GetValues<NodeKind>().Max(static kind => (int)kind) + 1)
        .Select(static kind => ((NodeKind)kind).ToString().StartsWith("__syn", StringComparison.Ordinal))];

    internal static bool IsSyntheticKind(NodeKind kind) => (int)kind < Synthetic.Length && Synthetic[(int)kind];

    // The node itself, or the first descendant that is more than a wrapper (a
    // node with exactly one child node and no tokens).
    public SyntaxNode Unwrapped
    {
        get
        {
            var node = this;
            while (node.Children.Length == 1 && node.Children[0].Node is { } only)
                node = only;
            return node;
        }
    }

    public string Dump()
    {
        var text = new StringBuilder();
        Dump(text, 0);
        return text.ToString();
    }

    private void Dump(StringBuilder text, int depth)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        text.Append(' ', depth * 2).Append(Kind).Append('\n');
        foreach (var child in Children)
        {
            if (child.Node is { } node)
                node.Dump(text, depth + 1);
            else
                text.Append(' ', (depth + 1) * 2).Append(child.Token.Kind).Append(' ').Append(child.Token.Text).Append('\n');
        }
    }
}

internal readonly record struct SyntaxElement(SyntaxNode? Node, SyntaxToken Token);

// The project computes these inputs before the first parse. The token
// reparse for top-level await and the AST must agree on module detection.
internal readonly record struct ExternalModuleIndicatorOptions(bool Force, bool Jsx)
{
    internal static ExternalModuleIndicatorOptions Auto(string? path, bool jsx = false) => new(
        path?.EndsWith(".mts", StringComparison.OrdinalIgnoreCase) == true ||
        path?.EndsWith(".cts", StringComparison.OrdinalIgnoreCase) == true ||
        path?.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase) == true ||
        path?.EndsWith(".cjs", StringComparison.OrdinalIgnoreCase) == true, jsx);
}

internal sealed record SyntaxTree(SyntaxNode Root, ImmutableArray<SyntaxToken> Tokens, ExternalModuleIndicatorOptions ModuleOptions)
{
    // What JavaScript takes only where it is not strict.
    public ImmutableArray<Diagnostic> Sloppy { get; init; } = [];
}

internal static class SyntaxParser
{
    internal const int NestingLimit = 512;
    private const int TreeHeightLimit = 8192;

    internal static bool IsJavaScript(string path) => Path.GetExtension(path).ToLowerInvariant() is ".js" or ".jsx" or ".mjs" or ".cjs";

    public static SyntaxTree? Parse(SourceId source, string text, DiagnosticBag diagnostics, long? workLimit = null, string? path = null,
        ExternalModuleIndicatorOptions? moduleOptions = null)
    {
        try
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            var javaScript = path is not null && IsJavaScript(path);
            var jsx = javaScript || path?.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) == true;
            var modules = moduleOptions ?? ExternalModuleIndicatorOptions.Auto(path);
            // Use the grammar to establish function boundaries. A contextual
            // identifier can change the next lexical goal (await / 2), so
            // defer diagnostics until the final reading and give each trial
            // an independent guard cache. Both parses share the work budget.
            var contextual = text.Contains("await", StringComparison.Ordinal) || text.Contains("yield", StringComparison.Ordinal);
            // The scanner sees the entire file first. Merge this reading's
            // diagnostics in source order before the caller applies its cap.
            var trial = new DiagnosticBag(int.MaxValue);
            HashSet<int>? identifiers = null;
            var tokens = Scan(trial);
            var remaining = workLimit ?? ParseLimits.WorkFor(tokens.Length);
            identifiers = contextual ? ContextualWords.TrialNames(tokens) : null;
            var root = ParseTokens(trial, out var intactEnd);
            if (root is not null && identifiers is not null)
            {
                var trialNames = identifiers;
                identifiers = ContextualWords.IdentifierStarts(root, tokens, modules);
                // The trial already read the computed names as identifiers.
                // When the final reading is the same set, only the scanner's
                // slash goal after one of them can still change the parse.
                // Reparse only when the reading or the rescanned tokens differ.
                if (identifiers.SetEquals(trialNames))
                {
                    if (identifiers.Count != 0)
                    {
                        var rescan = new DiagnosticBag(int.MaxValue);
                        var final = Scan(rescan);
                        if (!final.SequenceEqual(tokens))
                        {
                            (trial, tokens) = (rescan, final);
                            root = ParseTokens(trial, out intactEnd);
                        }
                    }
                }
                else
                {
                    trial = new DiagnosticBag(int.MaxValue);
                    tokens = Scan(trial);
                    root = ParseTokens(trial, out intactEnd);
                }
            }
            var tree = root is null ? null : new SyntaxTree(root, tokens, modules);
            // A scanner diagnostic on a complete token (e.g. an octal)
            // leaves the tree intact. Stop only at actual parser damage.
            if (tree is not null)
                SyntaxChecks.Check(source, text, tree, trial, intactEnd);
            if (trial.HasErrors)
            {
                // JavaScript permits a private name anywhere in an optional chain.
                var said = trial.Freeze().Items.Where(error => !javaScript || error.ExternalCode != "TS18030").OrderBy(error => error.Span.Start).ToLookup(error => javaScript && IsSloppy(error, tokens));
                foreach (var error in said[false]) diagnostics.Report(error);
                if (said[true].Any()) tree = tree is null ? null : tree with { Sloppy = [.. said[true]] };
            }
            return tree;

            ImmutableArray<SyntaxToken> Scan(DiagnosticBag output) => jsx
                ? TsxScanner.Lex(source, text, output, identifiers) : Lex(source, text, output, identifiers);

            SyntaxNode? ParseTokens(DiagnosticBag output, out int end)
            {
                var sink = new TreeSink(tokens, source, text, output);
                var stream = tokens.Select(token => new LexToken(
                    (ushort)(identifiers?.Contains(token.Span.Start) == true ? TokenKind.Identifier
                        // `f(a < b, c > (d))` has no type arguments in JavaScript. The parser is shown `<=`, which binds as `<` does
                        // and begins none; the tree is made of the tokens as they are. JSX has a token of its own.
                        : javaScript && token.Kind == TokenKind.LessThan ? TokenKind.LessThanEquals
                        // JavaScript has no such words: they are names, and no names in strict code.
                        : javaScript && token.Kind is TokenKind.Public or TokenKind.Private or TokenKind.Protected or TokenKind.Interface or TokenKind.Implements or TokenKind.Package ? TokenKind.Identifier : token.Kind),
                    token.Span.Start, token.Span.Length, token.NewlineBefore)).ToArray();
                var buffer = new TokenBuffer(stream, (ushort)TokenKind.EndOfInput);
                var parser = new TypeScriptParser(buffer, sink)
                {
                    NestingLimit = NestingLimit,
                    WorkLimit = remaining
                };
                parser.Parse();
                end = sink.IntactEnd;
                if (remaining > 0)
                    remaining = Math.Max(1, remaining - parser.Work);
                return sink.Root;
            }
        }
        catch (Exception error) when (error is NestingLimitException or InsufficientExecutionStackException)
        {
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.ParserNestingLimit, new SourceSpan(source, 0, 0),
                "The Parse stage cannot represent this program: Input nesting exceeds the compiler execution stack budget.").Refused(Refusals.ParserNesting));
            return null;
        }
        catch (WorkLimitException)
        {
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.ParserNestingLimit, new SourceSpan(source, 0, 0),
                "The Parse stage cannot represent this program: Input exceeds the parser work budget.").Refused(Refusals.ParserWork));
            return null;
        }
    }

    // `010`, `09` and `"\101"`, which JavaScript that is not strict can have. They are read like any other number and text.
    private static bool IsSloppy(Diagnostic error, ImmutableArray<SyntaxToken> tokens) => error.ExternalCode is "TS1121" or "TS1489" ||
        error.ExternalCode is "TS1487" or "TS1488" && tokens.Any(token => token.Kind == TokenKind.StringLiteral && token.Span.Start <= error.Span.Start && error.Span.Start < token.Span.End);

    internal static ImmutableArray<SyntaxToken> Lex(SourceId source, string text, DiagnosticBag diagnostics, HashSet<int>? identifiers = null)
    {
        var lexer = new TypeScriptLexer(text.AsMemory());
        var slash = new SlashContext();
        var tokens = ImmutableArray.CreateBuilder<SyntaxToken>();
        LexToken token;
        do
        {
            CompilationBudget.Checkpoint();
            token = slash.Scan(lexer, identifiers);
            tokens.Add(new SyntaxToken(
                (TokenKind)token.Kind,
                new SourceSpan(source, token.Start, token.Length),
                TokenText.Of(text.AsSpan(token.Start, token.Length)),
                token.NewlineBefore));
        }
        while (token.Kind != (ushort)TokenKind.EndOfInput);

        foreach (var error in lexer.Errors)
            diagnostics.Report(LexicalError(source, text, error));
        return tokens.ToImmutable();
    }

    // Translate generated lexer errors to TypeScript diagnostics (RDPG-LEX-014(3)).
    internal static Diagnostic LexicalError(SourceId source, string text, LexError error) =>
        TypeScriptLexer.DiagnosticFor(text, error) is { } diagnostic
            ? TypeScriptCodes.Syntax(new SourceSpan(source, diagnostic.Start, diagnostic.Length), diagnostic.Code, diagnostic.Message)
            : Diagnostic.Error(DiagnosticCode.MalformedNumber, new SourceSpan(source, error.Start, error.Length), "Malformed numeric literal.");

    // Builds the tree from the parser's events. A skipped token is not part of
    // any node; the error that caused the skip is already reported.
    private sealed class TreeSink(ImmutableArray<SyntaxToken> tokens, SourceId source, string text, DiagnosticBag diagnostics) : IParseSink
    {
        // Where the lexer reported an error: the parser's complaint about the token it made
        // there says nothing more.
        private readonly HashSet<int> lexicalErrors = [.. diagnostics.Freeze().Items.Where(d => d.Severity == DiagnosticSeverity.Error && d.Span.Source == source).Select(static d => d.Span.Start)];

        // The children of every open node in one stack, the outermost node's
        // first: a node's own begin where it was opened, and end where the next
        // open node's begin. A child that is not part of the tree (a skipped
        // token, a missing one, the end of input) keeps its place as a hole,
        // because the parser counts it.
        private SyntaxElement[] children = new SyntaxElement[256];
        private int count;
        private int holes;
        private (NodeKind Kind, int Start, int First)[] open = new (NodeKind, int, int)[64];
        private int depth;
        private int lastErrorPosition = -1;

        public SyntaxNode? Root { get; private set; }
        public int IntactEnd { get; private set; } = int.MaxValue;

        private static bool IsHole(in SyntaxElement child) => child.Node is null && child.Token.Kind == TokenKind.EndOfInput;

        private void Add(in SyntaxElement child)
        {
            if (count == children.Length)
                Array.Resize(ref children, count * 2);
            children[count++] = child;
        }

        private void AddHole()
        {
            holes++;
            Add(new SyntaxElement(null, new SyntaxToken(TokenKind.EndOfInput, default, "", false)));
        }

        private void Open(ushort kind, int start, int first)
        {
            if (depth == open.Length)
                Array.Resize(ref open, depth * 2);
            open[depth++] = ((NodeKind)kind, start, first);
        }

        public void StartNode(ushort kind, int start) => Open(kind, start, count);

        public void StartNodeAt(int firstChild, ushort kind, int start) =>
            Open(kind, start, (depth == 0 ? 0 : open[depth - 1].First) + firstChild);

        public void FinishNode(int endOffset)
        {
            CompilationBudget.Checkpoint();
            var (kind, start, first) = open[--depth];
            var node = new SyntaxNode(kind, new SourceSpan(source, start, Math.Max(0, endOffset - start)), TakeFrom(first));
            if (node.NestedHeight > NestingLimit || node.Height > TreeHeightLimit)
                throw new NestingLimitException("The syntax tree exceeds its nesting budget.");
            CheckExponentiation(node);
            Add(new SyntaxElement(node, default));
            Root = node;
        }

        // Takes the children from `first` on off the stack, without the holes.
        private ImmutableArray<SyntaxElement> TakeFrom(int first)
        {
            var taken = children.AsSpan(first, count - first);
            count = first;
            if (holes > 0)
            {
                var kept = 0;
                foreach (ref readonly var child in taken)
                    if (!IsHole(child))
                        taken[kept++] = child;
                holes -= taken.Length - kept;
                taken = taken[..kept];
            }
            return ImmutableArray.Create((ReadOnlySpan<SyntaxElement>)taken);
        }

        // The callee already parsed of the innermost `new` expression.
        private SyntaxNode? NewCallee()
        {
            var end = count;
            for (var frame = depth - 1; frame >= 0 && open[frame].Kind != NodeKind.NewExpression; frame--)
            {
                for (var index = open[frame].First; index < end; index++)
                    if (children[index].Node is { Kind: NodeKind.NewCallee } callee)
                        return callee;
                end = open[frame].First;
            }
            return null;
        }

        // parser.reportInvalidExponentiationLeftOperand checks the expression
        // exposed after erasing as/satisfies. Parentheses and updates are valid.
        private void CheckExponentiation(SyntaxNode expression)
        {
            if (expression.Children is not [{ Node: { } left }, { Node: null, Token.Kind: TokenKind.Power }, _])
                return;
            var operand = left.Unwrapped;
            while (operand.Children is [{ Node: { } inner }, { Node.Kind: NodeKind.CastSuffix }])
                operand = inner.Unwrapped;

            const string suggestion = " Consider enclosing the expression in parentheses.";
            if (operand.Kind == NodeKind.TypeAssertion)
                diagnostics.Report(TypeScriptCodes.Syntax(operand.Span, 17007,
                    "A type assertion expression is not allowed in the left-hand side of an exponentiation expression." + suggestion));
            else if (operand.Children is [{ Node: null, Token: var op }, { Node: not null }] &&
                op.Text is "+" or "-" or "~" or "!" or "delete" or "typeof" or "void" or "await")
                diagnostics.Report(TypeScriptCodes.Syntax(operand.Span, 17006,
                    $"An unary expression with the '{op.Text}' operator is not allowed in the left-hand side of an exponentiation expression." + suggestion));
        }

        public void Token(in TokenEvent token)
        {
            CompilationBudget.Checkpoint();
            if ((TokenKind)token.Kind == TokenKind.EndOfInput)
                AddHole();
            else
                Add(new SyntaxElement(null, View(token)));
        }

        public void Skipped(in TokenEvent token, int run, SkipKind kind) => AddHole();

        public void Missing(MissingKind kind, ushort[] expected, int position) => AddHole();

        public void Problem(in ParseProblem problem)
        {
            if (problem.Kind is ProblemKind.NestingLimit or ProblemKind.WorkLimit)
                return; // Parse reports the budget diagnostic when RDPG unwinds.
            var found = View(problem.Found);
            IntactEnd = Math.Min(IntactEnd, problem.Code > 0 ? problem.Start : found.Span.Start);
            if (found.Span.Start == lastErrorPosition || lexicalErrors.Contains(found.Span.Start))
                return;
            lastErrorPosition = found.Span.Start;
            if (problem.Code > 0 && problem.Message is { } message)
            {
                message = TypeScriptParser.RejectionMessage(problem.Code, message, text, NewCallee);
                diagnostics.Report(TypeScriptCodes.Syntax(new SourceSpan(source, problem.Start, problem.Length), problem.Code, message));
                return;
            }
            var shown = found.Kind == TokenKind.EndOfInput ? "end of input" : $"'{found.Text}'";
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.ExpectedToken, found.Span, problem.Kind switch
            {
                ProblemKind.ExpectedToken => $"Expected {(TokenKind)problem.Expected[0]}, found {shown}.",
                _ => $"Unexpected {shown}."
            }));
        }

        // The token as the parser read it: the lexer's token, or the part of
        // it a split presented.
        private SyntaxToken View(in TokenEvent token)
        {
            var physical = tokens[token.Index];
            if (!token.IsPart)
                return physical;
            var offset = token.Start - physical.Span.Start;
            return new SyntaxToken(
                (TokenKind)token.Kind,
                new SourceSpan(source, token.Start, token.Length),
                physical.Text.Substring(Math.Min(offset, physical.Text.Length), Math.Min(token.Length, Math.Max(0, physical.Text.Length - offset))),
                token.NewlineBefore);
        }
    }
}
