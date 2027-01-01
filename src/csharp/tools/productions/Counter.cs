using Rdpg.Runtime;

namespace Caldril.Tools.Productions;

// A production as it was read in one place, with what was taken of it there: its own line in the list, its alternatives,
// its parts and its operators, each with the place it covers. A rule without a name is a part of the one it is written in.
internal sealed class Made(int kind, int start)
{
    internal int Kind { get; } = kind;
    internal int Start { get; } = start;
    internal int End { get; set; }
    internal Made? Around { get; set; }
    internal List<Made> Inner { get; } = [];
    internal List<(int Rule, int Alternative, int Start, int End)> Lines { get; } = [];
    // What the parser reported while it read it.
    internal List<(int Rule, int Alternative)> Seen { get; } = [];
}

// What one parse committed to: the nodes it built, the way each was read and the operators in them. Trials are not counted.
internal sealed class Counter(Grammar grammar) : IParseSink, IParseObserver
{
    private readonly record struct Child(Piece Piece, Made? Made, List<Child>? Parts);
    private readonly Stack<(Made Made, List<Child> Children)> open = new([(new(-1, 0), [])]);
    // By rule and alternative, -1 for the rule itself: how often, and the place of the first. For an operator the rule is
    // its token, below zero.
    internal Dictionary<(int Rule, int Alternative), (int Times, int Start, int End)> Taken { get; } = [];
    // What was read in the outermost, which is not itself a production.
    internal Made Whole => open.Peek().Made;
    internal int Nodes { get; private set; }
    // How many nodes there are of each kind, those of rules without a name among them.
    internal Dictionary<int, int> Kinds { get; } = [];
    internal bool IsWhole { get; private set; } = true;
    // Productions whose children fit no way through them: there should be none.
    internal List<int> Unknown { get; } = [];

    internal const int Prefix = -1, Infix = -2;

    private static void Take(Made made, int rule, int alternative, int start, int end) => made.Lines.Add((rule, alternative, start, end));

    public void StartNode(ushort kind, int start) => StartNodeAt(open.Peek().Children.Count, kind, start);

    public void StartNodeAt(int firstChild, ushort kind, int start)
    {
        var around = open.Peek().Children;
        var moved = around.GetRange(firstChild, around.Count - firstChild);
        around.RemoveRange(firstChild, moved.Count);
        open.Push((new(kind, start), moved));
        Nodes++;
        Kinds[kind] = Kinds.GetValueOrDefault(kind) + 1;
    }

    public void FinishNode(int endOffset)
    {
        var (made, children) = open.Pop();
        made.End = endOffset;
        var (outer, siblings) = open.Peek();
        var place = new Piece(made.Kind, int.MinValue, made.Start, endOffset);
        if (grammar.Unnamed.Contains(made.Kind))
        {
            outer.Seen.AddRange(made.Seen);
            siblings.Add(new(place, null, children));
        }
        else
        {
            List<Child> flat = [];
            Flatten(children);
            foreach (var inner in flat.Select(static child => child.Made).OfType<Made>())
            {
                inner.Around = made;
                made.Inner.Add(inner);
            }
            Take(made, made.Kind, -1, made.Start, endOffset);
            // An expression with an operator has it as a token of its own, and its operands are of any kind.
            if (grammar.Operators.Contains(made.Kind))
            {
                foreach (var (child, at) in flat.Select(static (child, at) => (child, at)).Where(static one => one.child.Piece.Id < 0 && one.child.Made is null)) Take(made, child.Piece.Id, at == 0 ? Prefix : Infix, made.Start, endOffset);
            }
            else if (IsWhole)
            {
                var pieces = flat.ConvertAll(static child => child.Piece);
                if (grammar.Shapes.Of(made.Kind, pieces, made.Seen) is not { } way) Unknown.Add(made.Kind);
                else
                    foreach (var (rule, alternative, from, to) in way)
                    {
                        if (!grammar.Listed.Contains((rule, alternative))) continue;
                        // The whole rule is its own place, and a part is where its children are.
                        if (rule == made.Kind) Take(made, rule, alternative, made.Start, endOffset);
                        else Take(made, rule, alternative, from < pieces.Count ? pieces[from].Start : endOffset, to > from ? pieces[to - 1].End : from < pieces.Count ? pieces[from].Start : endOffset);
                    }
            }
            foreach (var (rule, alternative, start, end) in made.Lines) Taken[(rule, alternative)] = Taken.TryGetValue((rule, alternative), out var known) ? known with { Times = known.Times + 1 } : (1, start, end);
            if (open.Count == 1) outer.Inner.Add(made);
            siblings.Add(new(place, made, null));

            void Flatten(List<Child> among)
            {
                foreach (var child in among)
                    if (child.Parts is { } parts) Flatten(parts);
                    else flat.Add(child);
            }
        }
    }

    public void Token(in TokenEvent token) => open.Peek().Children.Add(new(new(~token.Accepted, ~token.Kind, token.Start, token.End), null, null));

    public void Skipped(in TokenEvent token, int run, SkipKind kind) => IsWhole = false;

    public void Missing(MissingKind kind, ushort[] expected, int position) => IsWhole = false;

    public void Problem(in ParseProblem problem) => IsWhole = false;

    public void Observe(in ParseObservation observation)
    {
        if (observation is { Kind: "choice", Speculative: false, Alternative: >= 0 }) open.Peek().Made.Seen.Add((observation.Rule, observation.Alternative));
    }
}
