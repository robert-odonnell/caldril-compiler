using Caldril.Core;

namespace Caldril.Source;

public sealed class SourceText
{
    private readonly int[] lineStarts;

    private SourceText(string text, int[] lineStarts)
    {
        Text = text;
        this.lineStarts = lineStarts;
    }

    public string Text { get; }
    public int Length => Text.Length;

    public static SourceText From(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new SourceText(text, ComputeLineStarts(text));
    }

    // A line ends as ECMAScript says: at \n, \r, \r\n, U+2028 or U+2029.
    public static int[] ComputeLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                i++;
            if (ch is '\n' or '\r' or '\u2028' or '\u2029')
                starts.Add(i + 1);
        }
        return [.. starts];
    }

    public LinePosition GetLinePosition(int position)
    {
        if ((uint)position > (uint)Text.Length)
            throw new ArgumentOutOfRangeException(nameof(position));
        var line = Array.BinarySearch(lineStarts, position);
        if (line < 0)
            line = ~line - 1;
        return new LinePosition(line + 1, position - lineStarts[line] + 1);
    }
}
