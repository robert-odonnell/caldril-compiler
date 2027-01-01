using Rdpg.Runtime;
using TsParse.Generated;

namespace TsParse;

public readonly record struct Token(TokenKind Kind, int Start, int Length, bool NewlineBefore)
{
    public int End => Start + Length;
}

public readonly record struct Span(int Start, int End);

public sealed record ParseError(int Start, int End, string Message);

// One child of a node: a nested node, a consumed token, or a token skipped while
// recovering from an error.
public readonly record struct SyntaxElement(SyntaxNode? Node, Token Token, bool Skipped);

public sealed record SyntaxNode(NodeKind Kind, Span Span, IReadOnlyList<SyntaxElement> Children);

// Builds tsparse's tree from the parse events and words its errors.
public sealed class TreeSink(string source) : IParseSink
{
    private readonly Stack<(NodeKind Kind, int Start, List<SyntaxElement?> Children)> open = new();
    private readonly List<SyntaxElement?> top = [];
    private readonly List<ParseError> errors = [];
    private int lastErrorPosition = -1;

    public IReadOnlyList<ParseError> Errors => errors;

    public int SkippedTokens { get; private set; }

    public SyntaxNode? Root => top.LastOrDefault(element => element?.Node is not null)?.Node;

    // An element per event the runtime counts as a child, so StartNodeAt's
    // index lines up; the placeholders (null) are dropped when a node closes.
    private List<SyntaxElement?> Children => open.Count == 0 ? top : open.Peek().Children;

    public void StartNode(ushort kind, int start) => open.Push(((NodeKind)kind, start, []));

    public void StartNodeAt(int firstChild, ushort kind, int start)
    {
        var children = Children;
        var taken = children.GetRange(firstChild, children.Count - firstChild);
        children.RemoveRange(firstChild, children.Count - firstChild);
        open.Push(((NodeKind)kind, start, taken));
    }

    public void FinishNode(int endOffset)
    {
        var (kind, start, children) = open.Pop();
        var node = new SyntaxNode(kind, new Span(start, endOffset), [.. children.OfType<SyntaxElement>()]);
        Children.Add(new SyntaxElement(node, default, false));
    }

    // The end-of-input token is not part of any node.
    public void Token(in TokenEvent token) =>
        Children.Add((TokenKind)token.Kind == TokenKind.EndOfInput ? null : new SyntaxElement(null, AsToken(token), false));

    public void Skipped(in TokenEvent token, int run, SkipKind kind)
    {
        SkippedTokens++;
        Children.Add(new SyntaxElement(null, AsToken(token), true));
    }

    public void Missing(MissingKind kind, ushort[] expected, int position) => Children.Add(null);

    public void Problem(in ParseProblem problem)
    {
        var found = problem.Found;
        // One error per position: the dispatch that failed and the Expect that
        // follows it describe the same fault.
        if (found.Start == lastErrorPosition)
            return;

        lastErrorPosition = found.Start;
        if (problem.Code > 0 && problem.Message is { } description)
        {
            var detail = TypeScriptParser.RejectionMessage(problem.Code, description, source, NewCallee);
            errors.Add(new ParseError(problem.Start, problem.Start + problem.Length, $"TS{problem.Code}: {detail}"));
            return;
        }

        var expected = problem.Expected.Select(kind => ((TokenKind)kind).ToString()).ToArray();
        var message = problem.Kind switch
        {
            ProblemKind.ExpectedToken => $"expected {expected[0]}, found {Describe(found)}",
            ProblemKind.NoAlternative when expected.Length == 0 => $"unexpected {Describe(found)}",
            ProblemKind.NoAlternative => $"unexpected {Describe(found)}; expected one of {Shown(expected)}",
            _ => "the parse nested too deeply"
        };

        errors.Add(new ParseError(found.Start, found.End, message));
    }

    // The callee already parsed of the innermost `new` expression.
    private SyntaxNode? NewCallee() => open.TakeWhile(frame => frame.Kind != NodeKind.NewExpression)
        .SelectMany(frame => frame.Children).Select(child => child?.Node)
        .FirstOrDefault(node => node?.Kind == NodeKind.NewCallee);

    private static string Shown(string[] expected) =>
        expected.Length > 8
            ? string.Join(", ", expected.Take(8)) + $", ... ({expected.Length} kinds)"
            : string.Join(", ", expected);

    private static string Describe(in TokenEvent token) =>
        (TokenKind)token.Kind == TokenKind.EndOfInput ? "end of input" : ((TokenKind)token.Kind).ToString();

    private static Token AsToken(in TokenEvent token) =>
        new((TokenKind)token.Kind, token.Start, token.Length, token.NewlineBefore);
}
