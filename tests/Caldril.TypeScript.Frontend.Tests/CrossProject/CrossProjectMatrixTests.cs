using System.Globalization;
using System.Text;

namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

// The cross-project conformance matrix (engineering/named-type-information-design.html, section 7;
// profile section 8.7): every construct at every position
// across every boundary, each cell compared with the same construct within one file (B0). The
// recorded result, baseline.txt, is the measuring stick: a change
// alters a recorded cell only where it says why, and names the register entry it removes.
//
// RILL_TS_MATRIX_RECORD=1, with RILL_TEST_TIER=all, rewrites baseline.txt and the generated profile tables
// (engineering/typescript-evolution/phase-3/cross-project-matrix.html) from the run instead of
// comparing. `rl run ts.crossproject` runs the slice; `--full` runs every cell.
public sealed class CrossProjectMatrixTests
{
    private static readonly string[] SliceBoundaries = ["B0", "B2"];

    private static string SourceDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "Caldril.TypeScript.Frontend.Tests", "CrossProject");
            if (File.Exists(Path.Combine(candidate, "MatrixAxes.cs")))
                return candidate;
        }
        throw new DirectoryNotFoundException("The matrix's source directory was not found above the test assembly.");
    }

    private static IEnumerable<Cell> AllCells() =>
        from construct in MatrixAxes.Constructs
        from position in MatrixAxes.Positions
        from boundary in MatrixAxes.Boundaries
        select new Cell(construct, position, boundary.Id);

    // One cell per construct, its first applicable position, at the oracle and at a library
    // boundary; the gate runs it with each change to cross-project code.
    private static IEnumerable<Cell> SliceCells() =>
        from construct in MatrixAxes.Constructs
        let position = MatrixAxes.Positions.First(position => MatrixAxes.NotApplicable(construct, position) is null)
        from boundary in SliceBoundaries
        select new Cell(construct, position, boundary);

    [Fact]
    public async Task TheSliceMatchesTheBaseline() => await CheckAsync(SliceCells().ToArray(), record: false);

    [Fact]
    [Trait("Tier", "Weekly")]
    public async Task EveryCellMatchesTheBaseline() =>
        await CheckAsync(AllCells().ToArray(), record: Environment.GetEnvironmentVariable("RILL_TS_MATRIX_RECORD") is { Length: > 0 });

    // The generator emits a case for every applicable cell, and the validity table gives every
    // other cell a reason.
    [Fact]
    public void EveryCellHasACaseOrAReason()
    {
        foreach (var cell in AllCells())
        {
            if (MatrixAxes.NotApplicable(cell.Construct, cell.Position) is { } reason)
                Assert.False(string.IsNullOrWhiteSpace(reason), cell.Key);
            else
                Assert.NotEmpty(MatrixGenerator.Generate(cell.Construct, [cell.Position], cell.Boundary));
        }
        Assert.Equal(MatrixAxes.Constructs.Length, MatrixAxes.Constructs.Select(static construct => construct.Id).Distinct().Count());
        Assert.Equal(MatrixAxes.Positions.Length, MatrixAxes.Positions.Select(static position => position.Id).Distinct().Count());
        Assert.Equal(RefusalRegister.Entries.Length, RefusalRegister.Entries.Select(static entry => entry.Id).Distinct().Count());
    }

    private static async Task CheckAsync(Cell[] cells, bool record)
    {
        // A cell's verdict needs its oracle.
        // RILL_TS_MATRIX_CONSTRUCTS (comma-separated ids) narrows a run to the cells a change claims.
        if (Environment.GetEnvironmentVariable("RILL_TS_MATRIX_CONSTRUCTS") is { Length: > 0 } only)
        {
            var ids = only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            cells = [.. cells.Where(cell => ids.Contains(cell.Construct.Id))];
        }
        if (Environment.GetEnvironmentVariable("RILL_TS_MATRIX_POSITIONS") is { Length: > 0 } positions)
        {
            var ids = positions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            cells = [.. cells.Where(cell => ids.Contains(cell.Position.Id))];
        }
        var needed = cells.Concat(cells.Select(static cell => cell with { Boundary = "B0" })).DistinctBy(static cell => cell.Key).ToArray();
        var outcomes = await MatrixRunner.RunAsync(needed);
        var lines = cells.Select(cell => Line(cell, outcomes)).ToArray();
        var path = Path.Combine(SourceDirectory(), "baseline.txt");
        var baseline = File.Exists(path)
            ? (await File.ReadAllLinesAsync(path)).Where(static line => line.Length != 0 && !line.StartsWith('#'))
                .ToDictionary(static line => string.Join('\t', line.Split('\t').Take(3)), StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        if (record)
        {
            foreach (var line in lines)
                baseline[string.Join('\t', line.Split('\t').Take(3))] = line;
            var ordered = AllCells().Select(static cell => cell.Key).Where(baseline.ContainsKey).Select(key => baseline[key]);
            await File.WriteAllTextAsync(path, Header + string.Concat(ordered.Select(static line => line + "\n")));
            var tables = Path.Combine(SourceDirectory(), "..", "..", "..", "..", "..", "engineering", "typescript-evolution", "phase-3", "cross-project-matrix.html");
            await File.WriteAllTextAsync(tables, ProfileTables.Write(baseline.Values.ToArray(), await File.ReadAllTextAsync(tables)));
            return;
        }
        var changed = new List<string>();
        foreach (var line in lines)
        {
            var key = string.Join('\t', line.Split('\t').Take(3));
            if (!baseline.TryGetValue(key, out var recorded))
                changed.Add("not in the baseline: " + line);
            // A registered refusal can surface earlier and quote the producer. Its
            // register entry identifies the reason independently of the diagnostic wording.
            else if (recorded != line && !SameRegisteredRefusal(recorded, line))
                changed.Add("recorded: " + recorded + "\n  now:      " + line);
        }
        var unregistered = lines.Where(static line => line.Split('\t')[4] == "unregistered").ToArray();
        Assert.True(changed.Count == 0, $"{changed.Count} cells changed from the baseline:\n" + string.Join("\n", changed.Take(60)));
        Assert.True(unregistered.Length == 0, $"{unregistered.Length} cells differ from B0 with no register entry:\n" + string.Join("\n", unregistered.Take(60)));
    }

    private static bool SameRegisteredRefusal(string recorded, string actual)
    {
        var fields = actual.Split('\t');
        return fields[3] == "REFUSED" && RefusalRegister.Entries.Any(entry => entry.Id == fields[4]) &&
            fields.Take(5).SequenceEqual(recorded.Split('\t').Take(5));
    }

    private const string Header =
        "# The cross-project conformance matrix's recorded result (CrossProjectMatrixTests).\n" +
        "# Generated by RILL_TS_MATRIX_RECORD=1; do not edit by hand. Columns: construct, position, boundary, outcome, verdict, detail.\n" +
        "# Verdict: oracle (B0), same (equals B0), a register entry's id, unregistered (a regression), or - (N/A).\n";

    internal static string Verdict(Cell cell, Outcome outcome, IReadOnlyDictionary<string, Outcome> outcomes)
    {
        if (outcome.Kind == "N/A")
            return "-";
        if (cell.Boundary == "B0")
            return "oracle";
        var oracle = outcomes[(cell with { Boundary = "B0" }).Key];
        if (oracle.Kind == outcome.Kind && (outcome.Kind != "PASS" || oracle.Detail == outcome.Detail))
            return "same";
        return RefusalRegister.Match(cell, outcome)?.Id ?? "unregistered";
    }

    private static string Line(Cell cell, IReadOnlyDictionary<string, Outcome> outcomes)
    {
        var outcome = outcomes[cell.Key];
        return $"{cell.Key}\t{outcome.Kind}\t{Verdict(cell, outcome, outcomes)}\t{Escape(outcome.Detail)}";
    }

    private static string Escape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);
}

// The profile's generated tables (design decision 12): what crosses at each boundary, and the
// register, so the written boundary is exactly what is tested. Written from the recorded lines.
internal static class ProfileTables
{
    private static readonly string[] Compared = ["B1", "B2", "B3", "B4"];

    // The document is in caldril-system's stored format: its ids are permanent, so everything up to
    // the first paragraph and each section's opening line are taken from the file as it is.
    public static string Write(IReadOnlyList<string> lines, string existing)
    {
        var rows = lines.Select(static line => line.Split('\t'))
            .Select(static parts => (Construct: parts[0], Position: parts[1], Boundary: parts[2], Kind: parts[3], Verdict: parts[4])).ToArray();
        existing = existing.Replace("\r\n", "\n", StringComparison.Ordinal);
        var text = new StringBuilder(existing[..existing.IndexOf("<p>", StringComparison.Ordinal)]);
        text.Append("<p>Generated by <code>CrossProjectMatrixTests</code> (<code>RILL_TS_MATRIX_RECORD=1</code>) from the checked-in axes, validity table and refusal register in ");
        text.Append("<code>components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/CrossProject/</code>, and its recorded result, <code>baseline.txt</code>.\n");
        text.Append("Do not edit by hand.\n");
        text.Append("The rule is profile section 8.7's: a construct crosses exactly as it works within one project, except as the register lists.</p>\n");

        Section("Boundaries");
        Table(["Boundary", "Meaning"], MatrixAxes.Boundaries.Select(static boundary => new[] { Text(boundary.Id), Text(boundary.Title) }));
        text.Append("</section>\n");

        Section("What crosses");
        text.Append("<p>Per construct: the cells B0 runs, out of those that apply, then per boundary the cells that equal B0 ");
        text.Append("(a cell B0 itself refuses counts as equal when the boundary refuses it too).</p>\n");
        Table(["Construct", "B0 runs", .. Compared], MatrixAxes.Constructs.Select(construct =>
        {
            var mine = rows.Where(row => row.Construct == construct.Id && row.Kind != "N/A").ToArray();
            var oracle = mine.Where(static row => row.Boundary == "B0").ToArray();
            return new[] { $"{Text(construct.Title)} (<code>{Text(construct.Id)}</code>)", Count(oracle.Count(static o => o.Kind == "PASS"), oracle.Length) }
                .Concat(Compared.Select(boundary =>
                {
                    var applied = mine.Where(row => row.Boundary == boundary).ToArray();
                    return Count(applied.Count(static row => row.Verdict == "same"), applied.Length);
                })).ToArray();
        }));
        text.Append("</section>\n");

        Section("Not yet: the refusal register");
        text.Append("<p>Each entry, the cells it covers, and the step that retires it.</p>\n");
        Table(["Entry", "Cells", "Outcome", "Reason", "Reference", "Retired by"], RefusalRegister.Entries.Select(entry => new[]
        {
            $"<code>{Text(entry.Id)}</code>", rows.Count(row => row.Verdict == entry.Id).ToString(CultureInfo.InvariantCulture),
            Text(entry.Kind), Text(entry.Reason), Text(entry.Reference), Text(entry.RetiredBy),
        }));
        text.Append(CultureInfo.InvariantCulture, $"<p>Cells that differ from B0 with no entry: {rows.Count(static row => row.Verdict == "unregistered")}.</p>\n</section>\n");

        Section("Negative cells");
        Table(["Cell", "Checked by", "Until then"], RefusalRegister.NegativeCells.Select(static cell => new[] { Text(cell.Title), Text(cell.Checked), Text(cell.Pending) }));
        return text.Append("</section>\n</article>\n").ToString();

        void Section(string title)
        {
            var heading = existing.IndexOf($"\n<h2>{title}</h2>\n", StringComparison.Ordinal);
            if (heading < 0)
                throw new InvalidDataException($"cross-project-matrix.html has no section '{title}' to take the id of.");
            var opening = existing.LastIndexOf('\n', heading - 1) + 1;
            text.Append(existing, opening, heading - opening).Append(CultureInfo.InvariantCulture, $"\n<h2>{title}</h2>\n");
        }

        void Table(string[] headings, IEnumerable<string[]> body)
        {
            text.Append("<table>\n<thead>\n<tr>").AppendJoin("", headings.Select(static heading => $"<th>{heading}</th>")).Append("</tr>\n</thead>\n<tbody>\n");
            foreach (var row in body)
                text.Append("<tr>").AppendJoin("", row.Select(static cell => $"<td>{cell}</td>")).Append("</tr>\n");
            text.Append("</tbody>\n</table>\n");
        }
    }

    private static string Count(int part, int whole) => string.Create(CultureInfo.InvariantCulture, $"{part}/{whole}");

    private static string Text(string text) => text.Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
}
