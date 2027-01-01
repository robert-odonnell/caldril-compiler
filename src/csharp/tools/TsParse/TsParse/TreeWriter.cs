using System.Text;
using TsParse.Generated;

namespace TsParse;

// Writes a syntax tree as indented text. By default the `__syn_*` nodes rdpg
// makes for groups, optionals and repeats are dissolved into their parent, and a
// chain of nodes with one child each is written on one line joined by ` > `.
public sealed class TreeWriter(string source, SourceLines lines, bool raw)
{
    public string Write(SyntaxNode root)
    {
        var output = new StringBuilder();
        WriteNode(output, root, 0);
        return output.ToString();
    }

    private void WriteNode(StringBuilder output, SyntaxNode node, int depth)
    {
        var chain = new List<SyntaxNode> { node };
        var children = Children(node);
        while (!raw && children.Count == 1 && children[0].Node is { } only)
        {
            chain.Add(only);
            children = Children(only);
        }

        output.Append(' ', depth * 2)
            .Append(string.Join(" > ", chain.Select(n => n.Kind)))
            .Append(' ')
            .Append(lines.Range(node.Span.Start, node.Span.End))
            .Append('\n');

        foreach (var child in children)
        {
            if (child.Node is { } nested)
            {
                WriteNode(output, nested, depth + 1);
                continue;
            }

            var token = child.Token;
            output.Append(' ', (depth + 1) * 2)
                .Append(child.Skipped ? "!skipped " : "")
                .Append(token.Kind)
                .Append(' ')
                .Append(Quote(source.Substring(token.Start, token.Length)))
                .Append(' ')
                .Append(lines.Position(token.Start))
                .Append('\n');
        }
    }

    private List<SyntaxElement> Children(SyntaxNode node)
    {
        var result = new List<SyntaxElement>();
        foreach (var child in node.Children)
        {
            if (!raw && child.Node is { } nested && nested.Kind.ToString().StartsWith("__syn_", StringComparison.Ordinal))
            {
                result.AddRange(Children(nested));
                continue;
            }

            result.Add(child);
        }

        return result;
    }

    private static string Quote(string text)
    {
        var escaped = text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
        return escaped.Length > 60 ? $"\"{escaped[..57]}...\"" : $"\"{escaped}\"";
    }
}

public sealed class SourceLines
{
    private readonly List<int> starts = [0];

    public SourceLines(string source)
    {
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }
    }

    public (int Line, int Column) LineColumn(int offset)
    {
        var index = starts.BinarySearch(offset);
        var line = index >= 0 ? index : ~index - 1;
        return (line + 1, offset - starts[line] + 1);
    }

    public string Position(int offset)
    {
        var (line, column) = LineColumn(offset);
        return $"{line}:{column}";
    }

    public string Range(int start, int end) => $"[{Position(start)}-{Position(end)}]";

    public string LineText(string source, int line)
    {
        var start = starts[line - 1];
        var end = line < starts.Count ? starts[line] : source.Length;
        return source[start..end].TrimEnd('\r', '\n');
    }
}
