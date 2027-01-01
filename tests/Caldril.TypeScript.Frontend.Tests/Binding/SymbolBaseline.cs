namespace Caldril.TypeScript.Frontend.Tests.Binding;

// One `>text : Symbol(...)` line of an upstream .symbols baseline, with the code line it
// belongs to (0-based, in the unit text the harness built).
internal sealed record BaselineRecord(int Line, string Text, string Symbol);

// Reads the records of one file's section from a .symbols baseline, in order. The
// baseline interleaves code lines and records, and inserts blank separator lines; the
// line a record belongs to is recovered by matching code lines against the unit text
// (testutil/tsbaseline/type_symbol_baseline.go iterateBaseline writes them).
internal static class SymbolBaseline
{
    private const string Marker = " : Symbol(";

    public static List<BaselineRecord>? Read(string baselinePath, string unitName, string content)
    {
        var lines = File.ReadAllText(baselinePath).Split("\r\n");
        var start = Array.IndexOf(lines, $"=== {unitName} ===");
        if (start < 0)
            return null;
        var codeLines = content.Split('\n');
        var next = 0;   // index of the next code line not yet seen
        var records = new List<BaselineRecord>();
        for (var index = start + 1; index < lines.Length; index++)
        {
            var line = lines[index];
            if (line.StartsWith("=== ", StringComparison.Ordinal) && line.EndsWith(" ===", StringComparison.Ordinal))
                break;
            if (line.StartsWith('>') && line.IndexOf(Marker, StringComparison.Ordinal) is var marker and > 0 &&
                !(next < codeLines.Length && codeLines[next] == line))
            {
                records.Add(new BaselineRecord(next - 1, line[1..marker], line[(marker + 3)..]));
                continue;
            }
            if (next < codeLines.Length && codeLines[next] == line)
                next++;
            // otherwise: a separator line the writer inserted
        }
        return records;
    }
}
