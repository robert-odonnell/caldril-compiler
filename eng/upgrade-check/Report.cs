namespace UpgradeCheck;

internal static class Report
{
    private static readonly (FindingKind Kind, string Title)[] Titles =
    [
        (FindingKind.Test, "a test for one absent value"),
        (FindingKind.Comparison, "null and undefined compared"),
        (FindingKind.Default, "a default that null took"),
        (FindingKind.Key, "null and undefined as keys or elements"),
        (FindingKind.TypeOf, "typeof of null"),
        (FindingKind.Text, "the text of null"),
        (FindingKind.SetOrder, "the order of an intersection"),
        (FindingKind.JsonOrder, "the order of keys in JSON text"),
        (FindingKind.NegativeZero, "the text of a negative zero"),
    ];

    internal static int Write(CheckedInputs program, IReadOnlyList<Finding> findings, bool all, bool zero, TextWriter output)
    {
        var lines = program.Texts.ToDictionary(static file => file.Key, static file => file.Value.Split('\n'), StringComparer.Ordinal);
        var listed = findings.Where(finding => finding.Reached || (finding.Kind == FindingKind.NegativeZero ? zero : all)).ToList();
        foreach (var finding in listed)
        {
            var (line, column) = program.Spans.LineAndColumn(finding.At);
            output.WriteLine($"{finding.Path}:{line}:{column}: {Titles.Single(title => title.Kind == finding.Kind).Title}{(finding.Reached || finding.Kind == FindingKind.NegativeZero ? "" : " (not used so in these projects)")}");
            output.WriteLine($"    {lines[finding.Path][line - 1].Trim()}");
            output.WriteLine($"  {char.ToUpperInvariant(finding.Reason[0])}{finding.Reason[1..]}.");
            output.WriteLine($"  {finding.Correction}.");
            if (finding.Also.Count != 0)
                output.WriteLine($"  Also at line {string.Join(", ", finding.Also.Select(node => program.Spans.LineAndColumn(node).Line).Distinct())}.");
            output.WriteLine();
        }

        output.WriteLine($"{Count(listed.Count, "place")} in {Count(program.Files.Count, "file")} can give another answer.");
        foreach (var (kind, title) in Titles)
            if (listed.Count(finding => finding.Kind == kind) is > 0 and var count)
                output.WriteLine($"  {count,5}  {title}");
        if (!all && findings.Count(static finding => !finding.Reached && finding.Kind != FindingKind.NegativeZero) is > 0 and var unused)
            output.WriteLine($"Not listed: {Count(unused, "place")} in generic code that no given project uses with null or undefined (--all).");
        if (!zero && findings.Count(static finding => !finding.Reached && finding.Kind == FindingKind.NegativeZero) is > 0 and var numbers)
            output.WriteLine($"Not listed: {Count(numbers, "place")} where a number becomes text, which differs only for a negative zero (--zero).");

        if (program.Problems.Count == 0)
            return listed.Count == 0 ? 0 : 1;
        output.WriteLine();
        output.WriteLine($"NOT COMPLETE: {Count(program.Problems.Count, "problem")} can hide places. Fix them and run the check again.");
        foreach (var problem in program.Problems.Take(50))
            output.WriteLine($"  {problem}");
        if (program.Problems.Count > 50)
            output.WriteLine($"  … and {program.Problems.Count - 50} more");
        return 2;
    }

    private static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";
}
