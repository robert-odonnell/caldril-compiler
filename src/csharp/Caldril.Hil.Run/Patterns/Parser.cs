using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Pattern
{
    internal sealed class Syntax : Exception;
    internal string Source { get; }
    internal string Flags { get; }
    internal bool Full { get; }
    internal Dictionary<string, List<int>> Names { get; } = [];
    private readonly Action tick;
    private readonly bool sets, named;
    private readonly Node root;
    private readonly int total;
    private int pos, count;
    private readonly List<string> references = [];
    private readonly record struct Mode(bool Ignore, bool Multi, bool Dot);

    internal Pattern(string source, string flags, Action step)
    {
        Source = source;
        Flags = new string([.. "dgimsuvy".Where(flags.Contains)]);
        tick = step;
        sets = flags.Contains('v');
        Full = sets || flags.Contains('u');
        if (Flags.Length != flags.Length || sets && flags.Contains('u')) throw new Syntax();
        // Decimal escapes depend on captures even to their right.
        int depth = 0;
        for (int i = 0; i < source.Length; i++)
        {
            tick();
            if (source[i] == '\\') i++;
            else if (source[i] == '[' && (depth == 0 || sets)) depth++;
            else if (source[i] == ']' && depth > 0) depth--;
            else if (depth == 0 && source[i] == '(')
            {
                var tail = source.AsSpan(i + 1);
                if (!tail.StartsWith("?", StringComparison.Ordinal)) total++;
                else if (tail.StartsWith("?<", StringComparison.Ordinal) && tail.Length > 2 && tail[2] is not ('=' or '!'))
                { total++; named = true; }
            }
        }
        root = Disjunction(new(flags.Contains('i'), flags.Contains('m'), flags.Contains('s')), []);
        if (pos != source.Length || references.Exists(name => !Names.ContainsKey(name))) throw new Syntax();
    }

    private char Peek(int n = 0) => pos + n < Source.Length ? Source[pos + n] : '\0';
    private bool Take(char c)
    {
        if (pos >= Source.Length || Source[pos] != c) return false;
        pos++;
        return true;
    }
    private void Need(char c) { if (!Take(c)) throw new Syntax(); }
    private int Read(bool full)
    {
        if (pos >= Source.Length) throw new Syntax();
        var c = Point(Source, pos, full);
        pos += c > 65535 ? 2 : 1;
        return c;
    }

    private Node Disjunction(Mode mode, HashSet<string> seen)
    {
        List<Node> arms = [];
        HashSet<string> union = [];
        do
        {
            HashSet<string> branch = [.. seen];
            List<Node> terms = [];
            while (pos < Source.Length && Peek() is not (')' or '|'))
            {
                tick();
                int first = count + 1;
                var node = Atom(mode, branch);
                if (Quantifier() is { } q)
                {
                    if (node is Anchor || node is Look look && (Full || look.Direction < 0)) throw new Syntax();
                    node = new Repeat(node, first, count + 1 - first, q.Min, q.Max, Take('?'));
                }
                terms.Add(node);
            }
            union.UnionWith(branch);
            arms.Add(terms.Count == 1 ? terms[0] : new Sequence(terms));
        } while (Take('|'));
        seen.UnionWith(union);
        return arms.Count == 1 ? arms[0] : new Either(arms);
    }

    private long Decimal()
    {
        int begin = pos;
        while (char.IsAsciiDigit(Peek())) pos++;
        return long.TryParse(Source.AsSpan(begin, pos - begin), InvariantCulture, out long value) ? value : long.MaxValue;
    }
    private (long Min, long Max)? Quantifier()
    {
        if (Take('*')) return (0, long.MaxValue);
        if (Take('+')) return (1, long.MaxValue);
        if (Take('?')) return (0, 1);
        int begin = pos;
        if (!Take('{')) return null;
        if (char.IsAsciiDigit(Peek()))
        {
            long min = Decimal();
            long max = !Take(',') ? min : char.IsAsciiDigit(Peek()) ? Decimal() : long.MaxValue;
            if (Take('}')) return min > max ? throw new Syntax() : (min, max);
        }
        pos = begin;
        return null;
    }

    private Node Atom(Mode mode, HashSet<string> branch)
    {
        if (Quantifier() != null || Full && Peek() is ']' or '{' or '}') throw new Syntax();
        if (Take('.')) return new Character(c => mode.Dot || !Line(c));
        if (Peek() is '^' or '$') return new Anchor(Source[pos++], mode);
        if (Take('[')) return Class(mode).ToNode();
        if (Take('('))
        {
            bool capturing = !Take('?');
            string? name = null;
            if (!capturing)
            {
                bool behind = Take('<');
                if (Peek() is '=' or '!')
                {
                    bool positive = Source[pos++] == '=';
                    var assertion = Disjunction(mode, branch);
                    Need(')');
                    return new Look(assertion, positive, behind ? -1 : 1);
                }
                if (behind) { name = Name(); capturing = true; }
                else if (!Take(':')) mode = Modifiers(mode);
            }
            int index = capturing ? ++count : 0;
            if (name != null)
            {
                if (!branch.Add(name)) throw new Syntax();
                if (!Names.TryGetValue(name, out var list)) Names[name] = list = [];
                list.Add(index);
            }
            var group = Disjunction(mode, branch);
            Need(')');
            return capturing ? new Capture(group, index) : group is Character ? group : new Sequence([group]);
        }
        if (!Take('\\')) return Literal(Read(Full), mode).ToNode();
        if (Peek() is 'b' or 'B' || Full && Peek() is 'A' or 'z' or 'Z') return new Anchor(Source[pos++], mode);
        if ((Full || named) && Take('k'))
        {
            Need('<');
            string name = Name();
            references.Add(name);
            return new Reference(0, name, mode.Ignore);
        }
        if (Peek() is >= '1' and <= '9')
        {
            int begin = pos;
            long index = Decimal();
            if (index <= total) return new Reference((int)index, null, mode.Ignore);
            if (Full) throw new Syntax();
            pos = begin;
        }
        return Escape(mode, false).ToNode();
    }

    private Mode Modifiers(Mode mode)
    {
        HashSet<char> used = [];
        bool on = true;
        while (!Take(':'))
        {
            if (on && Take('-')) { on = false; if (used.Count == 0 && Peek() == ':') throw new Syntax(); continue; }
            if (!used.Add(Peek())) throw new Syntax();
            mode = (char)Read(false) switch
            {
                'i' => mode with { Ignore = on }, 'm' => mode with { Multi = on },
                's' => mode with { Dot = on }, _ => throw new Syntax()
            };
        }
        return mode;
    }

    private string Name()
    {
        var b = new StringBuilder();
        while (!Take('>'))
        {
            int c;
            if (Take('\\')) { Need('u'); c = UnicodeEscape(true) ?? throw new Syntax(); }
            else c = Read(true);
            if (c is not ('$' or '_') && !(b.Length > 0 && c is 0x200c or 0x200d) &&
                !Unicode.Property(b.Length == 0 ? "ID_Start" : "ID_Continue")!(c)) throw new Syntax();
            b.Append(char.ConvertFromUtf32(c));
        }
        return b.Length == 0 ? throw new Syntax() : b.ToString();
    }

    private int? Hex(int digits)
    {
        if (Source.Length - pos < digits) return null;
        var text = Source.AsSpan(pos, digits);
        if (!int.TryParse(text, NumberStyles.AllowHexSpecifier, InvariantCulture, out var code)) return null;
        pos += digits;
        return code;
    }
    private int? UnicodeEscape(bool full)
    {
        if (full && Take('{'))
        {
            if (!char.IsAsciiHexDigit(Peek())) throw new Syntax();
            int n = 0;
            while (char.IsAsciiHexDigit(Peek()))
            {
                n = (n << 4) + Hex(1)!.Value;
                if (n > 0x10ffff) throw new Syntax();
            }
            Need('}');
            return n;
        }
        var x = Hex(4);
        if (full && x is >= 0xd800 and <= 0xdbff && Peek() == '\\' && Peek(1) == 'u')
        {
            int saved = pos;
            pos += 2;
            if (Hex(4) is int y and >= 0xdc00 and <= 0xdfff) return char.ConvertToUtf32((char)x.Value, (char)y);
            pos = saved;
        }
        return x;
    }
}
