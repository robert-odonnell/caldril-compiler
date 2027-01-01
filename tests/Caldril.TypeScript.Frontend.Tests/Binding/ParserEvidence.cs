namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Sparse output of ParserEvidence.go at 502a981. Only positive parser evidence
// is stored. A missing row never attributes a diagnostic to a later phase.
internal static class ParserEvidence
{
    private static readonly Dictionary<string, string[]> Rows = File.ReadLines(
        Path.Combine(AppContext.BaseDirectory, "Binding", "ParserEvidence.tsv"))
        .Select(line => line.Split('\t')).ToDictionary(row => row[0], StringComparer.Ordinal);

    public static string[] For(UpstreamCorpus.Case unit)
    {
        if (!Rows.TryGetValue(unit.RelativePath, out var row))
            return [];
        if (row[1] != UpstreamCorpus.Sha256(unit.Content))
            throw new InvalidDataException("Stale pinned parser evidence for " + unit.RelativePath);
        return row[2..];
    }

    public static bool Matches(string[] evidence, int code, int line, int column) =>
        evidence.Contains($"{code}:{line}:{column}", StringComparer.Ordinal);
}
