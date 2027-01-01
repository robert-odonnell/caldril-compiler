namespace Caldril.Hil.Run;

internal sealed partial class Pattern
{
    private abstract record Node;
    private sealed record Either(List<Node> Arms) : Node;
    private sealed record Sequence(List<Node> Terms) : Node;
    private sealed record Character(Func<int, bool> Accept) : Node;
    private sealed record Anchor(char Kind, Mode Mode) : Node;
    private sealed record Look(Node Body, bool Positive, int Direction) : Node;
    private sealed record Capture(Node Body, int Index) : Node;
    private sealed record Close(int Index, int Start) : Node;
    private sealed record Reference(int Index, string? Name, bool Ignore) : Node;
    private sealed record Repeat(Node Body, int First, int Count, long Min, long Max, bool Lazy) : Node;
    private sealed record Again(Repeat Loop, int Start, long Count) : Node;
    private sealed record Work(Node Node, Work? Next);
    internal sealed record Span(int Start, int End);
    private readonly record struct State(Work? Work, int At, Span?[] Captures, long Retries = 0, Character? Extend = null);

    private bool Consume(Character ch, string s, int direction, ref int pos)
    {
        int index = direction > 0 ? pos : Previous(s, pos);
        if (index < 0 || index >= s.Length || !ch.Accept(Point(s, index, Full))) return false;
        pos = direction > 0 ? Next(s, pos, Full) : index;
        return true;
    }

    private static Work? Terms(Sequence seq, int direction, Work? work)
    {
        for (int i = seq.Terms.Count - 1; i >= 0; i--)
            work = new(seq.Terms[direction > 0 ? i : seq.Terms.Count - 1 - i], work);
        return work;
    }

    internal static int Point(string text, int i, bool full) =>
        full && char.IsSurrogatePair(text, i) ? char.ConvertToUtf32(text, i) : text[i];
    internal static int Next(string text, int i, bool full) =>
        i + (full && i < text.Length && char.IsSurrogatePair(text, i) ? 2 : 1);
    private int Previous(string text, int i) => i - (Full && i >= 2 && char.IsSurrogatePair(text, i - 2) ? 2 : 1);
    private static bool Line(int c) => c is 10 or 13 or 0x2028 or 0x2029;
    private static bool Word(int c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_';
    private int Canon(int c)
    {
        if (Full) return Unicode.Fold(c);
        int upper = char.ToUpperInvariant((char)c);
        return c >= 128 && upper < 128 ? c : upper;
    }

    // A mandatory character after a repeat can rule out every path through it.
    // A positive assertion must find its characters in this same text too.
    private static Character? RequiredAfterRepeat(Node node)
    {
        if (node is Look { Positive: true } look) return RequiredAfterRepeat(look.Body);
        if (node is not Sequence seq) return null;
        for (int i = 0; i < seq.Terms.Count; ++i)
        {
            if (i > 0 && seq.Terms[i - 1] is Repeat { Body: not Character } && seq.Terms[i] is Character c) return c;
            if (seq.Terms[i] is Look assertion && RequiredAfterRepeat(assertion) is { } required) return required;
        }
        return null;
    }

    internal Span?[]? Find(string text, int start, bool sticky)
    {
        if (Full && start > 0 && start < text.Length && char.IsSurrogatePair(text, start - 1)) start--;
        if (text.Length > 64 && RequiredAfterRepeat(root) is { } required)
        {
            int at = 0;
            while (at < text.Length && !required.Accept(Point(text, at, Full)))
            {
                tick();
                at = Next(text, at, Full);
            }
            if (at == text.Length) return null;
        }
        Stack<State> choices = [];
        var initial = new Span?[count + 1];
        Work? first = root is Sequence seq ? Terms(seq, 1, null) : new(root, null);
        // Assertions do not move. A following end anchor rules out every earlier position.
        var after = first;
        while (after?.Node is Look) after = after.Next;
        if (!sticky && after?.Node is Anchor { Kind: '$', Mode.Multi: false } && start <= text.Length)
            start = text.Length;
        for (int i = start; i <= text.Length; i = Next(text, i, Full))
        {
            if (Run(text, i, 1, first, initial, choices) is { } match)
            {
                match.Captures[0] = new(i, match.At);
                return match.Captures;
            }
            if (sticky) break;
        }
        return null;
    }

    // The stack saves the exact continuation and captures at each choice.
    // An assertion has its own choices. Only its first success is visible.
    private State? Run(string s, int start, int direction, Work? first, Span?[] initial, Stack<State> choices)
    {
        choices.Push(new(first, start, initial));
        while (choices.TryPop(out var state))
        {
            var (work, pos, caps, retries, extend) = state;
            // A character changes no captures. All shorter matches share one continuation.
            // A lazy repeat only tests the next character when the continuation fails.
            if (retries > 0)
            {
                tick();
                if (extend == null) pos = direction > 0 ? Previous(s, pos) : Next(s, pos, Full);
                else if (!Consume(extend, s, direction, ref pos)) continue;
                if (retries > 1) choices.Push(new(work, pos, caps, retries - 1, extend));
            }
            while (work != null)
            {
                tick();
                var node = work.Node;
                work = work.Next;
                switch (node)
                {
                    case Either e:
                        for (int i = e.Arms.Count - 1; i > 0; i--)
                            choices.Push(new(new(e.Arms[i], work), pos, caps));
                        work = new(e.Arms[0], work);
                        break;
                    case Sequence seq:
                        work = Terms(seq, direction, work);
                        break;
                    case Character ch:
                        if (!Consume(ch, s, direction, ref pos)) goto Failed;
                        break;
                    case Repeat { Body: Character atom } run:
                        long taken = 0;
                        while (taken < (run.Lazy ? run.Min : run.Max))
                        {
                            tick();
                            if (!Consume(atom, s, direction, ref pos)) break;
                            taken++;
                        }
                        if (taken < run.Min) goto Failed;
                        long left = run.Lazy ? run.Max - taken : taken - run.Min;
                        if (left > 0) choices.Push(new(work, pos, caps, left, run.Lazy ? atom : null));
                        break;
                    case Anchor a:
                        bool IsWord(int i) => i >= 0 && i < s.Length && Word(a.Mode.Ignore && Full ? Canon(s[i]) : s[i]);
                        if (!(a.Kind switch
                        {
                            'A' => pos == 0,
                            'z' => pos == s.Length,
                            'Z' => pos == s.Length || pos == s.Length - 1 && Line(s[pos]) ||
                                pos == s.Length - 2 && s[pos] == '\r' && s[pos + 1] == '\n',
                            '^' => pos == 0 || a.Mode.Multi && Line(s[pos - 1]),
                            '$' => pos == s.Length || a.Mode.Multi && Line(s[pos]),
                            _ => (IsWord(pos - 1) != IsWord(pos)) == (a.Kind == 'b')
                        })) goto Failed;
                        break;
                    case Look look:
                        var found = Run(s, pos, look.Direction, new(look.Body, null), caps, []);
                        if ((found != null) != look.Positive) goto Failed;
                        if (found != null) caps = found.Value.Captures;
                        break;
                    case Capture c:
                        work = new(c.Body, new(new Close(c.Index, pos), work));
                        break;
                    case Close end:
                        caps = (Span?[])caps.Clone();
                        caps[end.Index] = new(Math.Min(pos, end.Start), Math.Max(pos, end.Start));
                        break;
                    case Reference r:
                        Span? span = null;
                        if (r.Name == null) span = caps[r.Index];
                        else foreach (int id in Names[r.Name])
                            if (caps[id] != null) { span = caps[id]; break; }
                        if (span == null) break;
                        int length = span.End - span.Start;
                        int from = direction > 0 ? pos : pos - length;
                        if (from < 0 || from > s.Length - length) goto Failed;
                        for (int i = 0; i < length;)
                        {
                            tick();
                            int x = Point(s, span.Start + i, Full), y = Point(s, from + i, Full);
                            if (x != y && (!r.Ignore || Canon(x) != Canon(y))) goto Failed;
                            i += x > 65535 ? 2 : 1;
                        }
                        pos += direction * length;
                        break;
                    case Repeat or Again:
                        var again = node as Again;
                        var loop = again?.Loop ?? (Repeat)node;
                        long n = again?.Count ?? 0;
                        if (again?.Start == pos && n > loop.Min) goto Failed;
                        if (n == loop.Max) break;
                        var more = new Work(loop.Body, new(new Again(loop, pos, n + 1), work));
                        var cleared = caps;
                        if (loop.Count > 0)
                        {
                            cleared = (Span?[])caps.Clone();
                            Array.Clear(cleared, loop.First, loop.Count);
                        }
                        if (n >= loop.Min)
                        {
                            if (loop.Lazy) { choices.Push(new(more, pos, cleared)); break; }
                            choices.Push(new(work, pos, caps));
                        }
                        work = more;
                        caps = cleared;
                        break;
                }
            }
            return new(null, pos, caps);
        Failed:;
        }
        return null;
    }
}
