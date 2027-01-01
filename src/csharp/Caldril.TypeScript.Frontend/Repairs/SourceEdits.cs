using System.Collections.Immutable;
using System.Text;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend;

// Edits applied together to the files of one project, and where a range of the text before them
// is afterwards. Every range is one of the text before the edits.
internal sealed class SourceEdits
{
    // By source, in the order of the text.
    private readonly Dictionary<int, List<DiagnosticEdit>> bySource = [];

    private SourceEdits()
    {
    }

    public static SourceEdits None { get; } = new();

    // These edits and those of one more repair, or null where the two change the same text. An
    // edit that both make is made once.
    public SourceEdits? With(IEnumerable<DiagnosticEdit> more)
    {
        var result = new SourceEdits();
        foreach (var (source, edits) in bySource)
            result.bySource.Add(source, [.. edits]);
        foreach (var edit in more)
        {
            if (!result.bySource.TryGetValue(edit.Span.Source.Value, out var edits))
                result.bySource.Add(edit.Span.Source.Value, edits = []);
            if (edits.Contains(edit))
                continue;
            if (edits.Any(other => Conflicts(other.Span, edit.Span)))
                return null;
            edits.Add(edit);
            edits.Sort(static (a, b) => (a.Span.Start, a.Span.Length).CompareTo((b.Span.Start, b.Span.Length)));
        }
        return result;
    }

    // Two insertions at one place have no order.
    private static bool Conflicts(SourceSpan a, SourceSpan b) =>
        a.Start == b.Start && a.Length == b.Length || a.Start < b.End && b.Start < a.End;

    // The first input's source id is 1.
    public ImmutableArray<TypeScriptSourceFile> Apply(ImmutableArray<TypeScriptSourceFile> files)
    {
        var edited = files.ToBuilder();
        foreach (var (source, edits) in bySource)
        {
            var text = files[source - 1].Text;
            var written = new StringBuilder(text.Length);
            var at = 0;
            foreach (var edit in edits)
            {
                written.Append(text, at, edit.Span.Start - at).Append(edit.Replacement);
                at = edit.Span.End;
            }
            edited[source - 1] = files[source - 1] with { Text = written.Append(text, at, text.Length - at).ToString() };
        }
        return edited.MoveToImmutable();
    }

    // Whether `before` is at `after` once the edits are applied. A range that begins or ends inside
    // replaced text, or is that text, is nowhere. Text inserted exactly at an end of the range may
    // have become part of it: `new ` before `C()` belongs to a range that began at `C`.
    public bool Moves(SourceSpan before, SourceSpan after)
    {
        if (before.Source != after.Source)
            return false;
        if (!bySource.TryGetValue(before.Source.Value, out var edits))
            return before == after;
        if (edits.Any(edit => edit.Span.Length != 0 && edit.Span.Start <= before.Start && before.End <= edit.Span.End))
            return false;
        return Places(before.Start, edits).Contains(after.Start) && Places(before.End, edits).Contains(after.End);
    }

    private static IEnumerable<int> Places(int position, List<DiagnosticEdit> edits)
    {
        var moved = position;
        var inserted = 0;
        foreach (var edit in edits)
        {
            if (edit.Span.Start < position && position < edit.Span.End)
                yield break;
            var grows = edit.Replacement.Length - edit.Span.Length;
            if (edit.Span.Length == 0 && edit.Span.Start == position)
                inserted = grows;
            else if (edit.Span.End <= position)
                moved += grows;
        }
        yield return moved;
        if (inserted != 0)
            yield return moved + inserted;
    }
}
