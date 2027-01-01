using System.Text;
namespace Caldril.Hil.Run;

internal sealed partial class Pattern
{
    private const string Punctuation = "!#%&,:;<=>@~" + "\x60";
    private sealed record Set(Func<int, bool> Test, int? Single = null, HashSet<string>? Strings = null, bool Ignore = false)
    {
        internal Node ToNode()
        {
            if (Strings == null) return new Character(Test);
            List<Node> choices = [];
            foreach (var word in Strings.Where(x => x.Length > 0).OrderByDescending(x => x.EnumerateRunes().Count()))
            {
                List<Node> sequence = [];
                for (int i = 0; i < word.Length; i = Next(word, i, true))
                {
                    int point = Point(word, i, true);
                    sequence.Add(new Character(c => (Ignore ? Unicode.Fold(c) : c) == point));
                }
                choices.Add(new Sequence(sequence));
            }
            choices.Add(new Character(Test));
            if (Strings.Contains("")) choices.Add(new Sequence([]));
            return new Either(choices);
        }

        internal Set Complement() => Strings != null ? throw new Syntax() : new(c => !Test(c));
        internal Set Combine(char op, Set rhs)
        {
            Func<int, bool> test = op switch
            {
                '&' => c => Test(c) && rhs.Test(c),
                '-' => c => Test(c) && !rhs.Test(c),
                _ => c => Test(c) || rhs.Test(c)
            };
            HashSet<string>? strings = Strings == null ? null : [.. Strings];
            if (op == '&')
            {
                if (rhs.Strings == null) strings = null;
                else strings?.IntersectWith(rhs.Strings);
            }
            else if (op == '-') strings?.ExceptWith(rhs.Strings ?? []);
            else if (rhs.Strings != null) (strings ??= []).UnionWith(rhs.Strings);
            return new(test, Strings: strings, Ignore: Ignore || rhs.Ignore);
        }
    }

    private Set Literal(int n, Mode mode) => new(mode.Ignore ? c => Canon(c) == Canon(n) : c => c == n, n);
    private Set FoldSet(Func<int, bool> test, Mode mode)
    {
        if (!mode.Ignore) return new(test);
        return new(c =>
        {
            if (test(c)) return true;
            if (Unicode.Variants(c) is { } variants)
                foreach (int v in variants)
                    if (Canon(c) == Canon(v) && test(v)) return true;
            return false;
        });
    }

    private Set Words(IEnumerable<string> words, Mode mode)
    {
        HashSet<string>? many = null;
        HashSet<int> one = [];
        foreach (var word in words)
        {
            tick();
            if (word.Length > 0 && Next(word, 0, true) == word.Length)
            {
                int c = Point(word, 0, true);
                one.Add(mode.Ignore ? Canon(c) : c);
            }
            else
            {
                var b = new System.Text.StringBuilder();
                for (int i = 0; i < word.Length; i = Next(word, i, true))
                {
                    var point = Point(word, i, true);
                    b.Append(Text(mode.Ignore ? Canon(point) : point));
                }
                (many ??= []).Add(b.ToString());
            }
        }
        return new(c => one.Contains(mode.Ignore ? Canon(c) : c), Strings: many, Ignore: mode.Ignore);
    }
    private static string Text(int c) => c < 65536 ? ((char)c).ToString() : char.ConvertFromUtf32(c);

    private Set Escape(Mode mode, bool inside, bool quoted = false)
    {
        char ch = (char)Read(false);
        if (ch is 'd' or 'D' or 'w' or 'W' or 's' or 'S')
        {
            if (quoted) throw new Syntax();
            var set = char.ToLowerInvariant(ch) switch
            {
                'd' => new Set(c => c is >= '0' and <= '9'),
                'w' => FoldSet(Word, mode),
                _ => new Set(c => c < 65536 && Machine.White.Contains((char)c))
            };
            return ch < 'a' ? set.Complement() : set;
        }
        if (Full && ch is 'p' or 'P')
        {
            if (quoted) throw new Syntax();
            Need('{');
            int end = Source.IndexOf('}', pos);
            if (end < 0) throw new Syntax();
            string name = Source[pos..end];
            pos = end + 1;
            if (sets && ch == 'p' && Unicode.Sequences.TryGetValue(name, out var words)) return Words(words, mode);
            var test = Unicode.Property(name) ?? throw new Syntax();
            if (ch == 'p') return FoldSet(test, mode);
            return sets ? FoldSet(test, mode).Complement() : FoldSet(c => !test(c), mode);
        }
        if (inside && sets && ch == 'q' && !quoted)
        {
            Need('{');
            List<string> words = [];
            do
            {
                var word = new System.Text.StringBuilder();
                while (Peek() is not ('|' or '}'))
                    word.Append(Text(ClassAtom(mode, true).Single ?? throw new Syntax()));
                words.Add(word.ToString());
            } while (Take('|'));
            Need('}');
            return Words(words, mode);
        }
        if (ch == 'c')
        {
            if (char.IsAsciiLetter(Peek()) || !Full && inside && (char.IsAsciiDigit(Peek()) || Peek() == '_'))
                return Literal(Read(false) % 32, mode);
            if (Full) throw new Syntax();
            pos--;
            return Literal('\\', mode);
        }
        if (ch == '0' && !char.IsAsciiDigit(Peek())) return Literal(0, mode);
        if (!Full && ch is >= '0' and <= '7')
        {
            int oct = ch - '0';
            for (int i = 1; i < 3 && oct < 32 && Peek() is >= '0' and <= '7'; i++) oct = 8 * oct + Read(false) - '0';
            return Literal(oct, mode);
        }
        int? value = ch switch
        {
            't' => 9, 'n' => 10, 'v' => 11, 'f' => 12, 'r' => 13, 'b' when inside => 8,
            'x' => Hex(2), 'u' => UnicodeEscape(Full),
            _ when "^$\\.*+?()[]{}|/".Contains(ch) || inside && (ch == '-' || sets && Punctuation.Contains(ch)) => ch,
            _ => null
        };
        if (value == null && (Full || named && ch == 'k')) throw new Syntax();
        return Literal(value ?? ch, mode);
    }

    private Set ClassAtom(Mode mode, bool quoted = false)
    {
        if (Take('\\')) return Escape(mode, true, quoted);
        if (sets)
        {
            if (!quoted && Take('[')) return Class(mode) with { Single = null };
            if ("()[]{}/-|".Contains(Peek()) || Peek() == Peek(1) && (Punctuation + "$*+.?^").Contains(Peek()))
                throw new Syntax();
        }
        return Literal(Read(Full), mode);
    }

    private Set Class(Mode mode)
    {
        bool invert = Take('^');
        List<Set> parts = [];
        char op = '\0';
        bool range = false;
        while (!Take(']'))
        {
            tick();
            if (sets && parts.Count > 0)
            {
                char next = Peek() is '&' or '-' && Peek(1) == Peek() ? Peek() : '|';
                if (op != 0 && op != next || range && next != '|') throw new Syntax();
                op = next;
                if (op != '|')
                {
                    pos += 2;
                    if (op == '&' && Peek() == '&') throw new Syntax();
                }
            }
            var a = ClassAtom(mode);
            if (Peek() == '-' && Peek(1) != ']' && !(sets && Peek(1) == '-'))
            {
                if (op is '&' or '-') throw new Syntax();
                range = true;
                pos++;
                var b = ClassAtom(mode);
                if (a.Single is int lo && b.Single is int hi)
                {
                    if (lo > hi) throw new Syntax();
                    parts.Add(FoldSet(c => c >= lo && c <= hi, mode));
                }
                else if (Full) throw new Syntax();
                else parts.AddRange([a, Literal('-', mode), b]);
            }
            else parts.Add(a);
        }
        Set result;
        if (parts.Count == 0) result = new(_ => false);
        else if (op is '&' or '-') result = parts.Aggregate((a, b) => a.Combine(op, b));
        else
        {
            HashSet<string>? strings = null;
            foreach (var part in parts)
                if (part.Strings != null) (strings ??= []).UnionWith(part.Strings);
            result = new(c =>
            {
                foreach (var part in parts)
                    if (part.Test(c)) return true;
                return false;
            }, Strings: strings, Ignore: mode.Ignore);
        }
        return invert ? result.Complement() : result;
    }
}
