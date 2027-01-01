using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Syntax.Generated;

namespace Caldril.TypeScript.Frontend.Findings;

// Source positions for AST nodes. Upstream's Pos is a node's full start, leading trivia
// included; a diagnostic belongs at its first token, the first token starting at or after
// Pos. Also the raw text of a node, which literals are read from (the AST keeps only their
// cooked values).
internal sealed class SourceSpans
{
    private readonly FileSpans primary;

    // A project's other files (TypeScriptCompiler.CompileProject): a node of one of them is
    // located in its own source. A node of any other file (the profile's library) is located in
    // the primary source, as a single source's are.
    private readonly Dictionary<SourceFile, FileSpans> files = new(ReferenceEqualityComparer.Instance);

    public SourceSpans(SourceId source, string text, ImmutableArray<SyntaxToken> tokens) => primary = new FileSpans(source, text, StartsOf(tokens), 0);

    public SourceSpans(SourceId source, TypeScriptSourceFile input, ImmutableArray<int> tokenStarts) => primary = new FileSpans(source, input.Text, tokenStarts, input.BomLength);

    public void Add(SourceFile file, SourceId source, TypeScriptSourceFile input, ImmutableArray<int> tokenStarts) =>
        files[file] = source == primary.Source ? primary : new FileSpans(source, input.Text, tokenStarts, input.BomLength);

    // Where the tokens of a source begin, which is all that is asked of them here.
    internal static ImmutableArray<int> StartsOf(ImmutableArray<SyntaxToken> tokens) =>
        [.. tokens.Where(static token => token.Kind != TokenKind.EndOfInput).Select(static token => token.Span.Start)];

    private FileSpans For(Node node) =>
        files.Count != 0 && Utilities.GetSourceFileOfNode(node) is { } file && files.TryGetValue(file, out var spans) ? spans : primary;

    public int Start(Node node) => For(node).Start(node);

    public int? EndOfParameterList(Node function) => For(function).EndOfParameterList(function);

    // Whether the file is one of the compilation's own sources.
    internal bool IsSource(SourceFile file) => files.ContainsKey(file);

    // A checker defect can refer to detached or library nodes. Never use
    // their offsets as offsets in the primary source.
    internal SourceSpan DiagnosticSite(Node? node)
    {
        if (node is null)
            return Whole;
        var visited = new HashSet<Node>(ReferenceEqualityComparer.Instance);
        for (var parent = node; parent is not null && visited.Add(parent); parent = parent.Parent)
            if (parent is SourceFile file && files.TryGetValue(file, out var source))
                return OfRange(file, source.Start(node), node.End);
        return Whole;
    }

    public SourceSpan Of(Node node)
    {
        var spans = For(node);
        var start = spans.Start(node);
        return new SourceSpan(spans.Source, start, Math.Max(0, node.End - start));
    }

    internal IrSpan DebugSpan(SourceFile file, int from, int to)
    {
        var spans = files[file];
        var start = Math.Clamp(from, 0, spans.Text.Length);
        var end = Math.Clamp(to, start, spans.Text.Length);
        var byteStart = spans.ByteOffset(start);
        return new IrSpan(spans.Source.Value - 1, byteStart, spans.ByteOffset(end) - byteStart);
    }

    // spec: RMOD-SECTIONS-012(2). Invert the same BOM-aware table used for debug spans.
    internal int Position(SourceFile file, uint offset) => files[file].Position(offset);

    // A range of a file, in the checker's offsets (a node's positions).
    public SourceSpan OfRange(SourceFile file, int pos, int end)
    {
        var spans = files.Count != 0 && files.TryGetValue(file, out var own) ? own : primary;
        var start = Math.Clamp(pos, 0, spans.Text.Length);
        return new SourceSpan(spans.Source, start, Math.Clamp(end, start, spans.Text.Length) - start);
    }

    public SourceSpan Whole => new(primary.Source, 0, primary.Text.Length);

    // The whole of the file a node is in.
    public SourceSpan WholeOf(Node node) => For(node) is var spans ? new(spans.Source, 0, spans.Text.Length) : Whole;

    public string Text(Node node)
    {
        var spans = For(node);
        return spans.Text[spans.Start(node)..Math.Max(spans.Start(node), node.End)];
    }

    // The one-based line and column of a node's first token, for messages that quote a place.
    public (int Line, int Column) LineAndColumn(Node node)
    {
        CompilationBudget.Checkpoint();
        var spans = For(node);
        var start = spans.Start(node);
        var line = 1;
        var lineStart = 0;
        for (var index = 0; index < start && index < spans.Text.Length; index++)
        {
            if (spans.Text[index] == '\n')
            {
                line++;
                lineStart = index + 1;
            }
        }
        return (line, start - lineStart + 1);
    }

    // The program at `node` is refused under `rule` (Refusals.cs).
    public void Error(DiagnosticBag diagnostics, Node node, string message, ProfileRule rule)
    {
        if (!diagnostics.IsReported(rule, Of(node), message))
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, Of(node), message).Refused(rule));
    }

    // A module the program links is missing, was built another way or does not fit with the others:
    // nothing in the source is at fault. At the import that brings it in, where there is one.
    public void LinkError(DiagnosticBag diagnostics, Node? node, string message, params ReadOnlySpan<DiagnosticNote> notes) =>
        diagnostics.Report(Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, node is null ? Whole : Of(node), message) with { Notes = [.. notes] });

    private sealed class FileSpans
    {
        private readonly ImmutableArray<int> tokenStarts;
        private readonly uint bomLength;
        private uint[]? byteOffsets;

        public FileSpans(SourceId source, string text, ImmutableArray<int> tokenStarts, int bomLength)
        {
            Source = source;
            Text = text;
            this.bomLength = (uint)bomLength;
            this.tokenStarts = tokenStarts;
        }

        public SourceId Source { get; }

        public string Text { get; }

        public uint ByteOffset(int position)
        {
            if (byteOffsets is null)
            {
                byteOffsets = new uint[Text.Length + 1];
                byteOffsets[0] = bomLength;
                var offset = bomLength;
                for (var i = 0; i < Text.Length; i++)
                {
                    var c = Text[i];
                    // The lexer uses UTF-16 positions. Count a surrogate pair as one code point.
                    if (char.IsHighSurrogate(c) && i + 1 < Text.Length && char.IsLowSurrogate(Text[i + 1]))
                    {
                        byteOffsets[i + 1] = offset + 3u;
                        offset += 4u;
                        i++;
                    }
                    else
                        offset += c <= 0x7f ? 1u : c <= 0x7ff ? 2u : 3u;
                    byteOffsets[i + 1] = offset;
                }
            }
            return byteOffsets[position];
        }

        public int Position(uint offset)
        {
            _ = ByteOffset(0);
            var position = Array.BinarySearch(byteOffsets!, offset);
            return position >= 0 ? position : throw new InvalidOperationException("A source span must start at a character boundary.");
        }

        public int? EndOfParameterList(Node function)
        {
            var limit = function.Body() is { } body ? Start(body) : function.End;
            var index = tokenStarts.BinarySearch(limit);
            index = index >= 0 ? index - 1 : ~index - 1;
            if (index >= 0 && Text[tokenStarts[index]] == ';')
                index--;
            return index >= 0 && Text[tokenStarts[index]] == ')' ? tokenStarts[index] + 1 : null;
        }

        public int Start(Node node)
        {
            var index = tokenStarts.BinarySearch(node.Pos);
            if (index < 0)
                index = ~index;
            var start = index < tokenStarts.Length ? tokenStarts[index] : node.End;
            return Math.Clamp(start, node.Pos, Math.Max(node.Pos, node.End));
        }
    }
}
