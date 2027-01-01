using System.Text;

namespace Caldril.Hil.Run;

internal sealed partial class Machine
{
    private string EscapePattern(object? value)
    {
        if (value is not string text) throw Fail("Expected a string");
        var b = new StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsSurrogatePair(text, i)) b.Append(c).Append(text[++i]);
            else if ("^$\\.*+?()[]{}|/".Contains(c)) b.Append('\\').Append(c);
            else if (c is >= '\t' and <= '\r') b.Append('\\').Append("tnvfr"[c - '\t']);
            else if (i == 0 && char.IsAsciiLetterOrDigit(c) || White.Contains(c) || char.IsSurrogate(c) ||
                ",-=<>#&!%:;@~'\"\x60".Contains(c))
                b.Append(c < 256 ? "\\x" : "\\u").Append(((int)c).ToString(c < 256 ? "x2" : "x4", InvariantCulture));
            else b.Append(c);
        }
        return b.ToString();
    }
}
