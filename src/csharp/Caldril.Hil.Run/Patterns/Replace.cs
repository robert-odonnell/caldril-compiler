using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private string Replace(string s, object? change, IEnumerable<Obj> matches)
    {
        string? replacement = Callable(change) ? null : Str(change);
        int start = 0;
        var b = new StringBuilder();
        foreach (var match in matches)
        {
            long count = LengthOf(match);
            string text = Str(Get(match, "0"));
            int position = (int)Math.Clamp(Int(Get(match, "index")), 0, s.Length);
            List<object?> captures = [text];
            for (long i = 1; i < count; i++)
            {
                Tick();
                var value = Get(match, Index(i));
                captures.Add(value == U ? U : Str(value));
            }
            var groups = Get(match, "groups");
            string result;
            if (replacement == null)
            {
                captures.Add((double)position);
                captures.Add(s);
                if (groups != U) captures.Add(groups);
                result = Str(Call(change, U, [.. captures]));
            }
            else result = Substitute(replacement, position, s, captures, groups == U ? null : Box(groups));
            if (position < start) continue;
            b.Append(s, start, position - start).Append(result);
            start = (int)Math.Min((long)position + text.Length, s.Length);
        }
        return b.Append(s.AsSpan(start)).ToString();
    }

    private string Substitute(string text, int pos, string input, List<object?> captures, Obj? groups)
    {
        var b = new StringBuilder();
        string match = (string)captures[0]!;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '$' || i == text.Length - 1) { b.Append(text[i]); continue; }
            char next = text[++i];
            if (next == '$') b.Append('$');
            else if (next == '&') b.Append(match);
            else if (next == (char)96) b.Append(input.AsSpan(0, pos));
            else if (next == (char)39) b.Append(input.AsSpan((int)Math.Min((long)pos + match.Length, input.Length)));
            else if (next == '<' && groups != null && text.IndexOf('>', i + 1) is int end && end >= 0)
            {
                var value = Get(groups, text[(i + 1)..end]);
                if (value != U) b.Append(Str(value));
                i = end;
            }
            else if (char.IsAsciiDigit(next))
            {
                int n = next - '0';
                if (i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]) &&
                    (n != 0 || text[i + 1] != '0') && 10 * n + text[i + 1] - '0' < captures.Count)
                    n = 10 * n + text[++i] - '0';
                if (n == 0 || n >= captures.Count) b.Append('$').Append(next);
                else if (captures[n] != U) b.Append(captures[n]);
            }
            else b.Append('$').Append(next);
        }
        return b.ToString();
    }
}
