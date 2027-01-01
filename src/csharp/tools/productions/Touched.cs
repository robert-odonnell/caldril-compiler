using System.Text;
using System.Text.Json;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.Productions;

// Which forms of the grammar the steps of a program sit on: from it comes how much of each production a ban takes. The
// steps are those that the hil tool wrote for the files it counts (Steps.cs), found again here by their place. A step
// belongs to the innermost production that is all it covers; one that says who asks for a value belongs to what is around
// that. What is written in a production and only makes sense in it, such as the `of` in a `for`, is part of the same step.
internal sealed class Touched(Grammar grammar)
{
    private sealed class Row
    {
        internal int Uses;
    }

    internal static readonly JsonSerializerOptions AsWritten = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Lock key = new();
    private readonly List<string> files = [];
    private readonly Dictionary<string, int> kinds = [];
    private readonly List<(int Places, List<int> Files, int Size, string[] Shown, string At)> ofKind = [];
    private readonly Dictionary<(int, int), (int Uses, List<int> Files)> ofLine = [];
    // A production with what was taken of it, and the kinds of step that are on it.
    private readonly Dictionary<(string Lines, string Kinds), Row> rows = [];
    internal int Steps { get; private set; }
    internal int Unplaced { get; private set; }

    // For each file, its steps as (kind, start, end).
    internal static (List<(string File, List<(int Kind, int Start, int End)> Steps)> Files, List<string> Kinds) Load(string path)
    {
        using var from = new BinaryReader(File.OpenRead(path), Encoding.UTF8);
        List<(string, List<(int, int, int)>)> files = [];
        while (from.ReadString() is { Length: > 0 } name)
        {
            List<(int, int, int)> steps = new(from.Read7BitEncodedInt());
            for (var left = steps.Capacity; left > 0; left--)
            {
                var (kind, start) = (from.Read7BitEncodedInt(), from.Read7BitEncodedInt());
                steps.Add((kind, start, start + from.Read7BitEncodedInt()));
            }
            files.Add((name, steps));
        }
        List<string> kinds = new(from.Read7BitEncodedInt());
        while (kinds.Count < kinds.Capacity) kinds.Add(from.ReadString());
        return (files, kinds);
    }

    // What is used in many places stands for itself: a step of a call says nothing of the types or the block inside it.
    private bool StandsAlone(int kind) => grammar.Operators.Contains(kind) || grammar.PartOf.TryGetValue(kind, out var uses) && uses.Count >= 5;

    internal void Add(string name, string text, Counter counter, IReadOnlyList<(int Kind, int Start, int End)> steps, IReadOnlyList<string> kindsHere)
    {
        List<Made> all = [];
        var at = new Dictionary<(int, int), Made>();
        var on = new Dictionary<Made, List<int>>();
        var todo = new Stack<Made>(counter.Whole.Inner);
        while (todo.TryPop(out var made))
        {
            all.Add(made);
            // The innermost comes last.
            at[(made.Start, made.End)] = made;
            foreach (var inner in made.Inner) todo.Push(inner);
        }
        var whole = counter.Whole.Inner[0];
        var unplaced = 0;
        foreach (var (kind, start, end) in steps)
        {
            if (!at.TryGetValue((start, end), out var made))
            {
                unplaced++;
                made = Around(whole, start, end);
            }
            var traits = kindsHere[kind].Split('\n');
            if (Array.Exists(traits, static trait => trait.StartsWith("in ", StringComparison.Ordinal)))
                while (made.Around is { } around && made.Start <= start && made.End >= end && (made.Start, made.End) == (start, end)) made = around;
            // `export class A` is one thing to TypeScript, and an export with a class in it to the grammar.
            else if (Array.Find(traits, static trait => trait.StartsWith("form ", StringComparison.Ordinal)) is { } form && grammar.Names.GetValueOrDefault(made.Kind) != form[5..] && Named(made, form[5..]) is { } inside) made = inside;
            (on.TryGetValue(made, out var here) ? here : on[made] = []).Add(kind);
        }
        var used = all.Select(made => (made, lines: string.Join(' ', LinesOf(made).Order().Select(static line => $"{line.Rule}:{line.Alternative}")), kinds: On(made))).ToList();
        lock (key)
        {
            var file = files.Count;
            files.Add(name);
            Steps += steps.Count;
            Unplaced += unplaced;
            var ids = new Dictionary<int, int>();
            foreach (var (kind, start, end) in steps)
            {
                if (!kinds.TryGetValue(kindsHere[kind], out var id))
                {
                    kinds[kindsHere[kind]] = id = kinds.Count;
                    ofKind.Add((0, [], int.MaxValue, [], ""));
                }
                ids[kind] = id;
                var (places, seen, size, shown, where) = ofKind[id];
                if (seen.Count == 0 || seen[^1] != file) seen.Add(file);
                if (Tally.SizeOf(text, start, end) is var here && here < size) (size, shown, where) = (here, Tally.Lines(text, start, end), $"{name}:{text.AsSpan(0, Math.Min(start, text.Length)).Count('\n') + 1}");
                ofKind[id] = (places + 1, seen, size, shown, where);
            }
            foreach (var (made, lines, kindsOn) in used)
            {
                var row = (lines, string.Join(' ', kindsOn.Select(kind => ids[kind]).Order()));
                (rows.TryGetValue(row, out var known) ? known : rows[row] = new()).Uses++;
                foreach (var line in LinesOf(made))
                {
                    var (uses, seen) = ofLine.TryGetValue(line, out var taken) ? taken : (0, []);
                    if (seen.Count == 0 || seen[^1] != file) seen.Add(file);
                    ofLine[line] = (uses + 1, seen);
                }
            }
        }

        IEnumerable<int> On(Made made)
        {
            IEnumerable<int> found = on.TryGetValue(made, out var own) ? own : [];
            for (var part = made; part.Around is { } around && !StandsAlone(part.Kind); part = around)
                if (on.TryGetValue(around, out var more)) found = found.Concat(more);
            return found.Distinct();
        }
    }

    private static IEnumerable<(int Rule, int Alternative)> LinesOf(Made made) => made.Lines.Select(static line => (line.Rule, line.Alternative)).Distinct();

    private static Made Around(Made whole, int start, int end)
    {
        while (whole.Inner.Find(inner => inner.Start <= start && inner.End >= end) is { } inside) whole = inside;
        return whole;
    }

    private Made? Named(Made made, string name)
    {
        var end = made.End;
        for (var next = made; next is not null; next = next.Inner.FindLast(inner => inner.End == end))
            if (grammar.Names.GetValueOrDefault(next.Kind) == name) return next;
        return null;
    }

    internal void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new
    {
        files,
        kinds = kinds.OrderBy(static at => at.Value).Select(at => new object[] { at.Key, ofKind[at.Value].Places, ofKind[at.Value].Files, ofKind[at.Value].Size, ofKind[at.Value].Shown, ofKind[at.Value].At }),
        lines = ofLine.Select(static at => new object[] { at.Key.Item1, at.Key.Item2, at.Value.Uses, at.Value.Files }),
        rows = rows.Select(static at => new object[] { at.Key.Lines, at.Key.Kinds, at.Value.Uses }),
    }, AsWritten));

    internal string Summary => $"{files.Count:N0} files, {Steps:N0} steps of {kinds.Count:N0} kinds, {Unplaced:N0} of them on no production of their own, {rows.Count:N0} rows, {ofKind.Sum(static at => (long)at.Files.Count):N0} and {ofLine.Values.Sum(static at => (long)at.Files.Count):N0} in files";
}
