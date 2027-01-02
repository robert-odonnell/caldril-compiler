using System.Text;
using Caldril.TypeScript.Frontend.Tests.Binding;
using static Caldril.TypeScript.Frontend.Tests.CoverageBaseline;

namespace Caldril.TypeScript.Frontend.Tests;

// The coverage baseline (CoverageBaseline.cs): the frozen manifest, the recorder's neutrality,
// and the baseline run itself, which runs only when asked (RILL_TS_BASELINE=1).
public sealed class CoverageBaselineTests
{
    private static readonly TypeScriptCorpus ExercismCorpus = new("Exercism", "RILL_TS_BASELINE_EXERCISM", "Baseline-Exercism", "");
    private static readonly TypeScriptCorpus ProgramCorpus = new("Programs", "RILL_TS_BASELINE_PROGRAMS", "Baseline-Program", "");

    // The S0 groups name exactly the corpus programs that existed when the manifest was frozen:
    // the 113 Exercism projects and 52 originals (ExercismCorpusTests), the 186 Programs projects
    // with an .rproj, 200 upstream tests and the usage tasks of usage-tasks.txt.
    // A rewritten source joins as an entry of its own and never replaces a frozen one.
    [Fact]
    public void ManifestFreezesTheWorkSet()
    {
        var entries = ReadManifest();
        Assert.Equal(entries.Count, entries.Select(static e => (e.Group, e.Program)).Distinct().Count());
        string[] Names(string group) => [.. entries.Where(e => e.Group == group).Select(static e => e.Program).Order(StringComparer.Ordinal)];

        Assert.Equal(113, Names("exercism").Length);
        Assert.Equal(ExercismCorpus.ProgramNames(), Names("exercism"));
        Assert.Equal(52, Names("exercism-original").Length);
        // The corpus's verbatim variants change after the freeze: one is added when its exercise needs an edit,
        // and is not measured; one is dropped when its exercise compiles and passes as published.
        Assert.Equal(ExercismCorpus.ProgramNames(TypeScriptCorpus.Original).Except(["acronym", "rna-transcription"]),
            Names("exercism-original").Except(["clock", "linked-list", "pig-latin", "word-count"]));
        Assert.Equal(186, Names("programs").Length);
        // Programs added after the freeze are outside this measurement. Check the exact
        // additions so neither a missing original nor an unexpected addition goes unnoticed.
        string[] added =
        [
            "access-log", "async-streams", "cached-repository", "config-loader",
            "context-pipeline", "expression-language", "notification-service",
            "number-theory", "observable-model",
            "order-aggregate", "png-chunks", "repository-layer", "request-schemas",
            "role-permissions", "schema-kit", "typed-router", "visitor-ast"
        ];
        Assert.Equal(Names("programs").Concat(added).Order(StringComparer.Ordinal),
            ProgramCorpus.ProgramNames().Where(static name => !name.StartsWith("library-", StringComparison.Ordinal)));
        Assert.Equal(UpstreamSize, Names("upstream").Length);
        Assert.Equal(UsageTaskIds(), Names("usage"));
        Assert.All(entries, e => Assert.Contains(e.Group, Groups));
        Assert.All(entries.Where(static e => e.Group == "upstream"), e => Assert.StartsWith($"{UpstreamCorpus.Revision[..8]}:", e.Revision));
        if (UpstreamCorpus.IsAvailable)
            Assert.All(entries.Where(static e => e.Group == "upstream"),
                e => Assert.True(File.Exists(Path.Combine(UpstreamCorpus.TestData, e.Source["TypeScript:tsc/testdata/".Length..])), e.Source));
    }

    private static string[] UsageTaskIds() =>
        [.. File.ReadAllLines(Path.Combine(BaselineDirectory, "usage-tasks.txt"))
            .Where(static line => line.StartsWith("## ", StringComparison.Ordinal)).Select(static line => line[3..].Trim())
            .Order(StringComparer.Ordinal)];

    // The recorder only reads (Measurement/CompilationRecorder.cs): with it installed, programs
    // that compile, programs refused by a catalogue rule and a library compile to the same
    // module and the same diagnostics as without it. A HIL exclusion must identify one ban.
    [Theory]
    [InlineData("exercism", "accumulate")]
    [InlineData("exercism-original", "allergies")]
    [InlineData("exercism-original", "bowling")]
    [InlineData("exercism", "list-ops")]
    [InlineData("programs", "absence-guards")]
    [InlineData("programs", "json-printer")]
    [InlineData("programs", "interlibrary-holds")]
    public async Task RecorderChangesNothing(string group, string program)
    {
        var entry = ReadManifest().Single(e => e.Group == group && e.Program == program);
        var result = await RunAsync(entry);
        Assert.Equal("yes", result.Neutral);
        Assert.Null(result.Measurement);
        Assert.NotEqual("not-checked", result.Checker);
        foreach (var finding in result.Findings.Where(static f => f.Refusal != "none"))
        {
            if (finding.Branch == "refusal:OutOfProfile (no rule recorded)")
            {
                // CMP-HIL-006(3). HIL reports the use, level and remedy instead of a catalogue id.
                Assert.Equal("OutOfProfile", finding.Refusal);
                Assert.Single(Caldril.Hil.Bans.All, ban => ban.IsRefusedAt(4) &&
                    finding.Message == $"{ban.Description} is not in Caldril at level 4. {ban.Instead}");
            }
            else
                Assert.StartsWith("rule:", finding.Branch);
        }
    }

    [Fact]
    public async Task BaselineReproducesTodaysResults()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("RILL_TS_BASELINE") == "1",
            "Set RILL_TS_BASELINE=1 to run the coverage baseline (every manifest program, compiled twice and run).");
        var entries = ReadManifest();
        var files = Render(entries, await RunAllAsync(entries));
        if (Environment.GetEnvironmentVariable("RILL_TS_BASELINE_OUT") is { Length: > 0 } output)
        {
            Directory.CreateDirectory(output);
            foreach (var (name, text) in files)
                await File.WriteAllTextAsync(Path.Combine(output, name), text);
        }
        if (Environment.GetEnvironmentVariable("RILL_TS_BASELINE_RECORD") == "1")
        {
            foreach (var (name, text) in files)
                await File.WriteAllTextAsync(Path.Combine(BaselineDirectory, name), text);
            return;
        }
        var differing = new StringBuilder();
        foreach (var (name, text) in files)
        {
            var path = Path.Combine(BaselineDirectory, name);
            var recorded = File.Exists(path) ? (await File.ReadAllTextAsync(path)).Replace("\r\n", "\n", StringComparison.Ordinal) : "";
            if (recorded == text)
                continue;
            var want = recorded.Split('\n');
            var got = text.Split('\n');
            var line = Enumerable.Range(0, Math.Min(want.Length, got.Length)).FirstOrDefault(i => want[i] != got[i], Math.Min(want.Length, got.Length));
            differing.Append(FormattableString.Invariant($"{name}: line {line + 1}: recorded \"{(line < want.Length ? want[line] : "")}\", now \"{(line < got.Length ? got[line] : "")}\"\n"));
        }
        Assert.True(differing.Length == 0, "The baseline differs from today's results (RILL_TS_BASELINE_RECORD=1 rewrites it):\n" + differing);
    }

    // Writes the manifest, once: RILL_TS_BASELINE_FREEZE=1, with no manifest yet.
    [Fact]
    public void FreezeTheManifest()
    {
        var path = Path.Combine(BaselineDirectory, ManifestFile);
        Assert.SkipUnless(Environment.GetEnvironmentVariable("RILL_TS_BASELINE_FREEZE") == "1" && !File.Exists(path),
            "The manifest is frozen; it is written once, at S0.");
        Assert.True(UpstreamCorpus.IsAvailable, UpstreamCorpus.MissingMessage);
        var compiler = Path.GetFullPath(Path.Combine(TestsDirectory, "..", ".."));
        var commit = Git(compiler, "rev-parse", "HEAD").Trim();
        var rows = new List<string>();
        string Tree(string repository, string revision, string relative) => Git(repository, "rev-parse", $"{revision}:{relative}").Trim();
        const string tests = "tests/Caldril.TypeScript.Frontend.Tests";
        foreach (var program in ExercismCorpus.ProgramNames())
            rows.Add(Row("exercism", program, $"caldril-compiler:{tests}/Exercism/{program}",
                $"{commit[..8]}:{Tree(compiler, commit, $"{tests}/Exercism/{program}")}", "expected.txt"));
        foreach (var program in ExercismCorpus.ProgramNames(TypeScriptCorpus.Original))
            rows.Add(Row("exercism-original", program, $"caldril-compiler:{tests}/Exercism/{program}/original",
                $"{commit[..8]}:{Tree(compiler, commit, $"{tests}/Exercism/{program}/original")}", "expected.txt, with the recorded refusal or trap"));
        foreach (var program in ProgramCorpus.ProgramNames())
            rows.Add(Row("programs", program, $"caldril-compiler:{tests}/Programs/{program}",
                $"{commit[..8]}:{Tree(compiler, commit, $"{tests}/Programs/{program}")}", "expected.txt"));

        // The first UpstreamSize tests of UpstreamCorpus.Select's order that tsc accepts: no
        // .errors.txt baseline for any of the test's configurations.
        var upstream = UpstreamCorpus.Select().Eligible.Where(static c => !HasErrorsBaseline(c)).Take(UpstreamSize).ToList();
        Assert.Equal(UpstreamSize, upstream.Count);
        foreach (var c in upstream)
        {
            var relative = c.RelativePath;
            rows.Add(Row("upstream", relative["tests/cases/".Length..], $"TypeScript:tsc/testdata/{relative}",
                $"{UpstreamCorpus.Revision[..8]}:{Tree(UpstreamCorpus.RootPath, UpstreamCorpus.Revision, $"tsc/testdata/{relative}")}",
                "none: tsc accepts it; no expected output"));
        }
        foreach (var id in UsageTaskIds())
            rows.Add(Row("usage", id, $"caldril-compiler:{tests}/Baseline/usage-tasks.txt#{id}", $"{commit[..8]}", "the task's output"));

        var text = new StringBuilder();
        text.Append("# The coverage baseline's frozen work set (CoverageBaseline.cs), written once at S0 from caldril-compiler ")
            .Append(commit[..8]).Append(".\n");
        text.Append("# group, program, source (repository:path), revision (commit:git object id of the source), expectation.\n");
        text.Append("# Never edited: a rewritten source is a new entry of its own, and the frozen one keeps its result.\n");
        foreach (var row in rows)
            text.Append(row).Append('\n');
        File.WriteAllText(path, text.ToString());
    }

    private static bool HasErrorsBaseline(UpstreamCorpus.Case c)
    {
        var directory = Path.GetDirectoryName(c.BaselinePath)!;
        var stem = Path.GetFileNameWithoutExtension(c.UnitName);
        return File.Exists(Path.Combine(directory, stem + ".errors.txt")) ||
            Directory.EnumerateFiles(directory, stem + "(*).errors.txt").Any();
    }
}
