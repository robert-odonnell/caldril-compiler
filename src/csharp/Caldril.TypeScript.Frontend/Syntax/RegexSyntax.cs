using System.Text;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Syntax;

// INTRINSIC-012(2). The portable corpus is also read by the
// VM tests. Validate syntax and the expanded program's limit without .NET regex.
internal static class RegexSyntax
{
    internal enum Error { None, Syntax, Flag, Backreference, Property = 5, Limit, Unicode, NeedsUnicode }
    internal readonly record struct Diagnostic(Error Code, int Position)
    {
        public string Message => (Code switch
        {
            Error.Flag => "Invalid or duplicate regular expression flag. Use g, i, m, s, u or y.",
            Error.Backreference => "A pattern cannot refer back to one of its groups, as '\\1' does. Put the second part into a group of its own, and compare the two texts after the match.",
            Error.Property => "Unknown Unicode property in regular expression.",
            Error.Limit => "Regular expression exceeds the program size limit.",
            Error.Unicode => "Unsupported Unicode in regular expression.",
            _ => "Invalid regular expression syntax.",
        }) + $" Code-point position {Position}.";
    }

    internal static (string Pattern, string Flags) Literal(string token)
    {
        var slash = token.LastIndexOf('/');
        return (token[1..slash], token[(slash + 1)..]);
    }

    internal static Diagnostic Validate(string pattern, string flags) =>
        Inspect(pattern, flags).Diagnostic;

    internal static (Diagnostic Diagnostic, int Captures, bool Named) Inspect(string pattern, string flags, bool byUnits = false)
    {
        if (byUnits && pattern.Length > 4 * Limit)
            return (new(Error.Limit, 0), 0, false);
        var mask = 0;
        var index = 0;
        foreach (var ch in flags.EnumerateRunes())
        {
            var flag = byUnits && ch.Value == 'd' ? 6 : ch.IsAscii ? "gimsuy".IndexOf((char)ch.Value) : -1;
            if (flag < 0 || (mask & (1 << flag)) != 0)
                return (new(Error.Flag, index), 0, false);
            mask |= 1 << flag;
            index++;
        }
        try
        {
            var parser = new Parser(pattern, byUnits, byUnits && !flags.Contains('u'));
            parser.Validate();
            return (default, parser.Captures, parser.Named);
        }
        catch (InvalidPattern invalid)
        {
            return (invalid.Diagnostic, 0, false);
        }
    }

    private const int Limit = 4096;
    private const int End = 0x110000;
    private enum Kind { Empty, Cat, Alt, Repeat, Group, Atom }
    private sealed record Node(Kind Kind, Node? Left, Node? Right, int First, int After,
        int Min = 0, int Max = 0, int Members = 0, bool Assertion = false, bool Capture = false);

    private sealed class InvalidPattern(Diagnostic diagnostic) : Exception
    {
        public Diagnostic Diagnostic { get; } = diagnostic;
    }

    // spec: INTRINSIC-014(2). Without u, a pair makes two atoms.
    // Keep unpaired halves even in Unicode mode, notably in ranges.
    private static int[] Characters(string pattern, bool split)
    {
        List<int> result = new(pattern.Length);
        for (var i = 0; i < pattern.Length; ++i)
            if (!split && char.IsSurrogatePair(pattern, i))
                result.Add(char.ConvertToUtf32(pattern, i++));
            else
                result.Add(pattern[i]);
        return [.. result];
    }

    private sealed class Parser(string pattern, bool byUnits, bool split)
    {
        private readonly int[] text = byUnits ? Characters(pattern, split) : [.. pattern.EnumerateRunes().Select(r => r.Value)];
        private readonly List<(string Name, (int Disjunction, int Branch)[] Path)> names = [];
        private readonly List<(int Disjunction, int Branch)> branches = [];
        private readonly List<Node> lookarounds = [];
        private int nextDisjunction;
        private int position;
        private int groups = 1;
        private int nodes;
        private int weight;
        private int expandedVisits;

        internal int Captures => groups - 1;
        internal bool Named => names.Count != 0;

        internal void Validate()
        {
            if (Encoding.UTF8.GetByteCount(pattern) > 4 * Limit)
                throw Fail(Error.Limit);
            var root = Alternatives(0);
            if (Peek != End) throw Fail();
            foreach (var body in lookarounds)
            {
                AddWeight(1);
                Expand(body, 0, 0);
            }
            AddWeight(2);
            Expand(root, 0, 0);
            AddWeight(1);
        }

        private int Peek => position == text.Length ? End : text[position];
        private int Take() => position == text.Length ? End : text[position++];
        private InvalidPattern Fail(Error error = Error.Syntax) => new(new(error, position));
        private bool Eat(int ch)
        {
            if (Peek != ch) return false;
            position++;
            return true;
        }
        private void Expect(int ch)
        {
            if (!Eat(ch)) throw Fail();
        }

        private void AddWeight(int size)
        {
            weight += size;
            if (weight > Limit) throw Fail(Error.Limit);
        }

        private Node Make(Node item)
        {
            if (++nodes > Limit) throw Fail(Error.Limit);
            return item;
        }

        private Node Pair(Kind kind, Node left, Node right) =>
            Make(new(kind, left, right, left.First, right.After));

        private void Insert(Node?[] pieces, Kind kind, Node node)
        {
            for (var i = 0; i < pieces.Length; i++)
            {
                if (pieces[i] is not { } prior)
                {
                    pieces[i] = node;
                    return;
                }
                node = Pair(kind, prior, node);
                pieces[i] = null;
            }
            throw Fail(Error.Limit);
        }

        private Node Finish(Node?[] pieces, Kind kind)
        {
            Node? result = null;
            for (var i = pieces.Length - 1; i >= 0; i--)
                if (pieces[i] is { } next)
                    result = result is null ? next : Pair(kind, result, next);
            return result ?? Make(new(Kind.Empty, null, null, groups, groups));
        }

        private Node Alternatives(int depth)
        {
            var pieces = new Node?[13];
            branches.Add((nextDisjunction++, 0));
            Insert(pieces, Kind.Alt, Sequence(depth));
            while (Eat('|'))
            {
                var current = branches[^1];
                branches[^1] = (current.Disjunction, current.Branch + 1);
                Insert(pieces, Kind.Alt, Sequence(depth));
            }
            branches.RemoveAt(branches.Count - 1);
            return Finish(pieces, Kind.Alt);
        }

        private Node Sequence(int depth)
        {
            var pieces = new Node?[13];
            while (Peek is not (End or '|' or ')'))
                Insert(pieces, Kind.Cat, Quantified(depth));
            return Finish(pieces, Kind.Cat);
        }

        private static bool Digit(int ch) => ch is >= '0' and <= '9';

        private int Number()
        {
            if (!Digit(Peek)) throw Fail();
            var value = 0;
            while (Digit(Peek)) value = Math.Min(Limit + 1, value * 10 + Take() - '0');
            return value;
        }

        private Node Quantified(int depth)
        {
            var child = Atom(depth);
            var min = 0;
            var max = -1;
            if (Eat('*')) { }
            else if (Eat('+')) min = 1;
            else if (Eat('?')) max = 1;
            else if (Eat('{'))
            {
                min = Number();
                max = min;
                if (Eat(',')) max = Digit(Peek) ? Number() : -1;
                Expect('}');
                if (max >= 0 && min > max) throw Fail();
                if (min > Limit || max > Limit) throw Fail(Error.Limit);
            }
            else return child;
            if (child.Assertion) throw Fail();
            Eat('?');
            return Make(new(Kind.Repeat, child, null, child.First, child.After, min, max));
        }

        private Node Atom(int depth)
        {
            var ch = Take();
            if (ch == '(') return Group(depth);
            if (ch == '[') return AtomNode(CharacterClass());
            if (ch == '.') return AtomNode();
            if (ch is '^' or '$') return AtomNode(assertion: true);
            if (ch is '*' or '+' or '?' or '{' or '}' or ']') throw Fail();
            if (ch == '\\')
            {
                if (Eat('b') || Eat('B')) return AtomNode(assertion: true);
                Escape(false);
            }
            AddWeight(1);
            return AtomNode(1);
        }

        private Node AtomNode(int members = 0, bool assertion = false) =>
            Make(new(Kind.Atom, null, null, groups, groups,
                Members: members, Assertion: assertion));

        private Node Group(int depth)
        {
            if (depth == 128) throw Fail(Error.Limit);
            var first = groups;
            var capture = false;
            if (!Eat('?'))
            {
                groups++;
                capture = true;
            }
            else if (Eat('<'))
            {
                if (Peek is '=' or '!') return Lookaround(depth);
                groups++;
                capture = true;
                AddName();
            }
            else if (!Eat(':'))
                return Peek is '=' or '!' ? Lookaround(depth) : throw Fail();
            var body = Alternatives(depth + 1);
            Expect(')');
            return Make(new(Kind.Group, body, null, first, groups, Capture: capture));
        }

        // The VM keeps one machine for a lookaround, however many copies of it a repetition makes.
        private Node Lookaround(int depth)
        {
            Take();
            var first = groups;
            lookarounds.Add(Alternatives(depth + 1));
            Expect(')');
            return Make(new(Kind.Atom, null, null, first, groups, Assertion: true));
        }

        private void AddName()
        {
            var name = new StringBuilder();
            while (Peek is not ('>' or End))
            {
                var cp = Take();
                if (cp == '\\')
                {
                    Expect('u');
                    cp = UnicodeEscape();
                }
                else if (split && cp is >= 0xd800 and <= 0xdbff && Peek is >= 0xdc00 and <= 0xdfff)
                    cp = char.ConvertToUtf32((char)cp, (char)Take());
                if (!RegexIdentifiers.Accepts(cp, name.Length == 0)) throw Fail();
                AddWeight(1);
                name.Append(new Rune(cp));
            }
            if (name.Length == 0) throw Fail();
            Expect('>');
            var spelling = name.ToString();
            foreach (var prior in names)
                if (prior.Name == spelling && !DistinctBranches(prior.Path))
                    throw Fail();
            names.Add((spelling, [.. branches]));
        }

        private bool DistinctBranches((int Disjunction, int Branch)[] left)
        {
            int i = 0, j = 0;
            while (i < left.Length && j < branches.Count)
            {
                if (left[i].Disjunction < branches[j].Disjunction) i++;
                else if (branches[j].Disjunction < left[i].Disjunction) j++;
                else if (left[i++].Branch != branches[j++].Branch) return true;
            }
            return false;
        }

        private int CharacterClass()
        {
            Eat('^');
            var count = 0;
            while (!Eat(']'))
            {
                var first = ClassMember();
                if (Eat('-'))
                {
                    if (Peek == ']')
                    {
                        AddWeight(1);
                        count++;
                    }
                    else
                    {
                        var last = ClassMember();
                        if (first < 0 || last < first) throw Fail();
                    }
                }
                AddWeight(1);
                count++;
            }
            return count;
        }

        private int ClassMember()
        {
            var ch = Take();
            if (ch == End) throw Fail();
            return ch == '\\' ? Escape(true) : ch;
        }

        private int Hex(int exact)
        {
            var value = 0;
            var count = 0;
            while (exact == 0 || count < exact)
            {
                var digit = Peek switch
                {
                    >= '0' and <= '9' => Peek - '0',
                    >= 'a' and <= 'f' => Peek - 'a' + 10,
                    >= 'A' and <= 'F' => Peek - 'A' + 10,
                    _ => -1,
                };
                if (digit < 0) break;
                Take();
                count++;
                value = value * 16 + digit;
                if (value >= End) throw Fail(Error.Unicode);
            }
            if (count == 0 || exact != 0 && count != exact) throw Fail();
            return value;
        }

        private int UnicodeEscape(bool whole = true)
        {
            if (!whole && Peek == '{') throw Fail(Error.NeedsUnicode);
            if (whole && Eat('{'))
            {
                var value = Hex(0);
                Expect('}');
                return value;
            }
            var cp = Hex(4);
            if (whole && cp is >= 0xd800 and <= 0xdbff && text.Length - position >= 6 &&
                text[position] == '\\' && text[position + 1] == 'u' &&
                text[position + 2] is 'd' or 'D' &&
                text[position + 3] < 128 && "cdefCDEF".Contains((char)text[position + 3]))
            {
                Expect('\\');
                Expect('u');
                return 0x10000 + ((cp - 0xd800) << 10) + Hex(4) - 0xdc00;
            }
            return cp;
        }

        private string PropertyWord()
        {
            var start = position;
            while (Peek < 128 && (char.IsAsciiLetterOrDigit((char)Peek) || Peek == '_')) position++;
            return string.Concat(text[start..position].Select(static ch => (char)ch));
        }

        // The names are those of the VM's table, which the corpus lists.
        private void Property()
        {
            Expect('{');
            var name = PropertyWord();
            string? value = null;
            if (Eat('=') && (value = PropertyWord()).Length == 0 || name.Length == 0) throw Fail();
            Expect('}');
            var known = (name, value) switch
            {
                (_, null) => RegexUnicodeProperties.Categories.Contains(name) || RegexUnicodeProperties.Binary.Contains(name),
                ("gc" or "General_Category", _) => RegexUnicodeProperties.Categories.Contains(value),
                ("sc" or "Script" or "scx" or "Script_Extensions", _) => RegexUnicodeProperties.Scripts.Contains(value),
                _ => false,
            };
            if (!known) throw Fail(Error.Property);
        }

        private int Escape(bool inClass)
        {
            var ch = Take();
            switch (ch)
            {
                case 'd': case 'D': case 'w': case 'W': case 's': case 'S': return -1;
                case 'n': return 10;
                case 'r': return 13;
                case 't': return 9;
                case 'f': return 12;
                case 'v': return 11;
                case 'b': return 8;
                case '0': return Digit(Peek) ? throw Fail(Error.Backreference) : 0;
                case 'x': return Hex(2);
                case 'u': return UnicodeEscape(!split);
                case 'c' when byUnits:
                    if (Peek >= 128 || !char.IsAsciiLetter((char)Peek)) throw Fail();
                    return Take() % 32;
                case 'p': case 'P':
                    if (split) throw Fail(Error.NeedsUnicode);
                    Property();
                    return -1;
                case 'k': throw Fail(Error.Backreference);
                default:
                    if (Digit(ch)) throw Fail(Error.Backreference);
                    if (split && ch != End && !RegexIdentifiers.Accepts(ch, false)) return ch;
                    if (ch >= 128 || (!"^$\\.*+?()[]{}|/".Contains((char)ch) && !(inClass && ch == '-'))) throw Fail();
                    return ch;
            }
        }

        private void Expand(Node node, int depth, int recursion)
        {
            if (recursion == 512 || ++expandedVisits > 4 * Limit) throw Fail(Error.Limit);
            var variants = depth + 1;
            switch (node.Kind)
            {
                case Kind.Cat:
                    Expand(node.Right!, depth, recursion + 1);
                    Expand(node.Left!, depth, recursion + 1);
                    break;
                case Kind.Alt:
                    Expand(node.Left!, depth, recursion + 1);
                    Expand(node.Right!, depth, recursion + 1);
                    AddWeight(variants);
                    break;
                case Kind.Group:
                    if (node.Capture) AddWeight(variants);
                    Expand(node.Left!, depth, recursion + 1);
                    if (node.Capture) AddWeight(variants);
                    break;
                case Kind.Atom:
                    AddWeight(variants * (1 + node.Members));
                    break;
                case Kind.Repeat:
                    var optional = node.Max < 0 ? 1 : node.Max - node.Min;
                    var clears = 2 * (node.After - node.First);
                    for (var i = 0; i < optional; i++)
                    {
                        AddWeight(2 * variants + 1);
                        Expand(node.Left!, depth + 1, recursion + 1);
                        AddWeight(clears * (variants + 1));
                    }
                    for (var i = 0; i < node.Min; i++)
                    {
                        Expand(node.Left!, depth, recursion + 1);
                        AddWeight(clears * variants);
                    }
                    break;
            }
        }
    }
}
