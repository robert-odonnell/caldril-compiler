using System.Collections.Immutable;
using System.Text;
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Projects;

// One tag of a documentation comment.
internal sealed record MarkerTag(string Name, string Text);

// The tags of a declaration's documentation comment, which is the last comment of the declaration's
// leading trivia when it is a `/** … */` block and only whitespace follows it. A tag is an `@` that
// begins a line of the comment (after its margin: the whitespace and one `*`), followed by an ASCII
// letter and letters, digits or `_`; its text is the rest of that line and the following lines up to
// the next tag or the comment's end, with every whitespace run collapsed to one space. Lines before
// the first tag are prose and carry no tag.
internal static class MarkerTags
{
    // Every tag of a declaration's own documentation comment, in comment order.
    // A printed type that was parsed again has a text of its own.
    internal static ImmutableArray<MarkerTag> Documented(Node declaration) =>
        (FindAncestor(declaration, static node => node.ProjectionSourceText is not null)?.ProjectionSourceText ??
            GetSourceFileOfNode(declaration)?.SourceText) is { } text && DocumentationComment(text, declaration.Pos, declaration.End) is { } comment
            ? Parse(comment) : [];

    // The tags of a file's own comment: its first documentation comment, before any statement, unless it
    // is a declaration's. It is the file's when a blank line, another comment or an import follows it.
    internal static ImmutableArray<MarkerTag> OfFile(SourceFile file)
    {
        var text = file.SourceText;
        var first = file.Statements() is [var statement, ..] ? statement : null;
        var limit = first?.End ?? text.Length;
        var index = text.StartsWith("#!", StringComparison.Ordinal) ? EndOfLine(0) : 0;
        while (true)
        {
            while (index < limit && (char.IsWhiteSpace(text[index]) || text[index] == '\uFEFF'))
                index++;
            if (index + 1 >= limit || text[index] != '/' || text[index + 1] is not ('/' or '*'))
                return [];
            if (text[index + 1] == '/')
            {
                index = EndOfLine(index);
                continue;
            }
            var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
            if (close < 0)
                return [];
            if (index + 2 >= close || text[index + 2] != '*')
            {
                index = close + 2;
                continue;
            }
            var after = close + 2;
            var lines = 0;
            for (; after < text.Length && char.IsWhiteSpace(text[after]); after++)
                if (text[after] is '\n' or '\u2028' or '\u2029' || text[after] == '\r' && (after + 1 == text.Length || text[after + 1] != '\n'))
                    lines++;
            var isFiles = lines > 1 || after >= limit || text[after] == '/' ||
                first!.Kind is Kind.ImportDeclaration or Kind.ImportEqualsDeclaration or Kind.ExportDeclaration;
            return isFiles ? Parse(text[(index + 3)..close]) : [];
        }

        int EndOfLine(int at)
        {
            while (at < limit && text[at] is not ('\n' or '\r' or '\u2028' or '\u2029'))
                at++;
            return at;
        }
    }

    // The role an exported class declares with the tag `@intrinsic role(Name)`, the spelling Caldril
    // source has for it (VM-LOAD-009(6)); null for a class without the tag.
    public static string? DeclaredRole(Node declaration) => IntrinsicTag(declaration) switch
    {
        null => null,
        var text when text.StartsWith("role(", StringComparison.Ordinal) && text.EndsWith(')') => text[5..^1],
        _ => "",
    };

    // The text of a declaration's tag `@intrinsic`: a class's role, or the name of the intrinsic a
    // function is (IntrinsicFunctions.cs).
    public static string? IntrinsicTag(Node declaration) =>
        Documented(declaration).FirstOrDefault(static tag => tag.Name == "intrinsic")?.Text;

    // The body of the documentation comment in text[pos..], before the first token.
    private static string? DocumentationComment(string text, int pos, int end)
    {
        string? last = null;
        var index = pos;
        var limit = Math.Min(end, text.Length);
        while (index < limit)
        {
            var ch = text[index];
            if (char.IsWhiteSpace(ch) || ch == '\uFEFF')
            {
                index++;
                continue;
            }
            if (ch == '/' && index + 1 < limit && text[index + 1] == '/')
            {
                while (index < limit && text[index] is not ('\n' or '\r' or '\u2028' or '\u2029'))
                    index++;
                last = null;
                continue;
            }
            if (ch == '/' && index + 1 < limit && text[index + 1] == '*')
            {
                var close = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (close < 0)
                    return null;
                // `/**/` is an empty ordinary comment, not documentation.
                last = index + 2 < close && text[index + 2] == '*' ? text[(index + 3)..close] : null;
                index = close + 2;
                continue;
            }
            break;
        }
        return last;
    }

    internal static ImmutableArray<MarkerTag> Parse(string body)
    {
        var tags = ImmutableArray.CreateBuilder<MarkerTag>();
        string? name = null;
        var text = new StringBuilder();
        void Close()
        {
            if (name is not null)
                tags.Add(new(name, Collapse(text.ToString())));
            name = null;
            text.Clear();
        }
        foreach (var raw in body.Split(["\r\n", "\n", "\r", "\u2028", "\u2029"], StringSplitOptions.None))
        {
            var line = raw.TrimStart();
            if (line.StartsWith('*'))
                line = line[1..].TrimStart();
            if (line.Length > 1 && line[0] == '@' && char.IsAsciiLetter(line[1]))
            {
                Close();
                var length = 1;
                while (length < line.Length && (char.IsAsciiLetterOrDigit(line[length]) || line[length] == '_'))
                    length++;
                name = line[1..length];
                text.Append(line[length..]);
            }
            else if (name is not null)
                text.Append(' ').Append(line);
        }
        Close();
        return tags.ToImmutable();
    }

    private static string Collapse(string text)
    {
        var result = new StringBuilder();
        foreach (var part in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (result.Length != 0)
                result.Append(' ');
            result.Append(part);
        }
        return result.ToString();
    }

    // The comment a library's declarations write before a declaration with owned tags: one tag a
    // line, so reading it back gives the same tags.
    public static string Comment(ImmutableArray<MarkerTag> tags)
    {
        if (tags.IsDefaultOrEmpty)
            return "";
        var text = new StringBuilder("/**\n");
        foreach (var tag in tags)
            text.Append(" * @").Append(tag.Name).Append(tag.Text.Length == 0 ? "" : " " + tag.Text).Append('\n');
        return text.Append(" */\n").ToString();
    }
}
