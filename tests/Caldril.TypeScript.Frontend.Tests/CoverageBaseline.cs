using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Findings;
using Caldril.TypeScript.Frontend.Measurement;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

// The coverage baseline of the TypeScript back half (the back-half design, stage S0): a frozen
// work set (Baseline/manifest.tsv) and what today's compiler does with each of its programs,
// recorded so that every later stage can be compared with it program by program.
//
// The manifest is fixed before any change to the gate, so that the S2 and S8 measurements run
// the same work. Its groups:
// - exercism: the 113 Exercism projects as the corpus compiles them (61 verbatim, 52 edited);
// - exercism-original: the 52 verbatim solutions kept beside the edited ones, kept apart from
//   them as a previously failing source is kept apart from its rewritten version;
// - programs: the 186 Programs projects with an .rproj;
// - upstream: 200 tests of the pinned upstream TypeScript checkout that tsc accepts (no
//   .errors.txt baseline), the first of UpstreamCorpus.Select's order;
// - usage: the usage tasks (Baseline/usage-tasks.txt), which usage agents carry out; the harness
//   only lists them.
// Each entry names its source and its revision (a git tree or blob id at the frozen commit).
// A later stage that rewrites a source adds an entry of its own; it never edits a frozen one.
//
// For each program, separately, the harness records (outcomes.tsv): the language checker's
// raw outcome under the effective options (CompilerOptions.Profile), whether the program is
// accepted, what it publishes, how its execution ends, whether its output matches the expected
// result, any limit it reached, the named exception the corpus lists for it, whether an
// expectation is available, and how many of its errors nobody has classified (no refusal kind
// and no TypeScript code). Beside them: every finding with its structural identity
// (findings.tsv; FindingIdentity, design 2.7), the language checker's errors (checker.tsv),
// the histogram of findings by originating branch and message template (histogram.tsv),
// and the differences between the profile view and the language checker (view-differences.tsv; design 1.6), with summary.txt over all of them.
//
// Each program is compiled twice, without and with the recorder (Measurement/
// CompilationRecorder.cs), and the two modules and diagnostic lists are compared ("neutral"):
// the harness only observes. Nothing it writes varies between runs of one tree: an instruction
// budget stop is recorded by its budget only, never by where the charge overdrew it.
//
// Run it: RILL_TS_BASELINE=1 dotnet test --filter FullyQualifiedName~CoverageBaselineTests.
// It compares with the committed files; RILL_TS_BASELINE_OUT=<dir> writes the run there
// instead, and RILL_TS_BASELINE_RECORD=1 rewrites Baseline/ (review the diff).
internal static partial class CoverageBaseline
{
    internal const string Folder = "Baseline";
    internal const string ManifestFile = "manifest.tsv";
    internal static readonly string[] Groups = ["exercism", "exercism-original", "programs", "upstream", "usage"];
    internal const int UpstreamSize = 200;

    internal sealed record Entry(string Group, string Program, string Source, string Revision, string Expectation);

    internal static string BaselineDirectory
    {
        get
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                var candidate = Path.Combine(directory.FullName, "tests", "Caldril.TypeScript.Frontend.Tests", Folder);
                if (Directory.Exists(candidate))
                    return candidate;
            }
            throw new DirectoryNotFoundException("The coverage baseline (tests/Caldril.TypeScript.Frontend.Tests/Baseline) was not found.");
        }
    }

    internal static string TestsDirectory => Path.GetDirectoryName(BaselineDirectory)!;

    internal static IReadOnlyList<Entry> ReadManifest()
    {
        var entries = new List<Entry>();
        foreach (var line in File.ReadAllLines(Path.Combine(BaselineDirectory, ManifestFile)))
        {
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var fields = line.Split('\t');
            Assert.True(fields.Length == 5, $"{ManifestFile}: '{line}' does not have five fields.");
            entries.Add(new Entry(fields[0], fields[1], fields[2], fields[3], fields[4]));
        }
        return entries;
    }

    // ---- one program ----------------------------------------------------------------------

    internal sealed record Finding(string Severity, string Branch, string Refusal, string Location, FindingIdentity Identity,
        string Template, string Message);

    internal sealed record Result(Entry Entry)
    {
        public string Checker { get; init; } = "not-run";
        public string Accepted { get; init; } = "not-run";
        public string Publication { get; init; } = "none";
        public string Execution { get; init; } = "not-run";
        public string Match { get; init; } = "unavailable";
        public string Limit { get; init; } = "none";
        public string Exception { get; init; } = "none";
        public string Expectation { get; init; } = "unavailable";
        public int Unclassified { get; init; }
        public string Neutral { get; init; } = "not-run";
        public string Defect { get; init; } = "none";
        public ImmutableArray<Finding> Findings { get; init; } = [];
        public ImmutableArray<string> LanguageErrors { get; init; } = [];
        public ImmutableArray<string> Differences { get; init; } = [];
        public ImmutableArray<string> DifferenceClasses { get; init; } = [];
        public string? Measurement { get; init; }
    }

    private static readonly TypeScriptCorpus Exercism = new("Exercism", "RILL_TS_BASELINE_EXERCISM", "Baseline-Exercism", "", recordTraps: true);
    private static readonly TypeScriptCorpus Programs = new("Programs", "RILL_TS_BASELINE_PROGRAMS", "Baseline-Program", "", recordTraps: true);

    internal static async Task<Result> RunAsync(Entry entry)
    {
        var result = new Result(entry);
        switch (entry.Group)
        {
            case "usage":
                return result with { Expectation = "unavailable: a usage task, carried out by a usage agent (usage-tasks.txt)" };
            case "upstream":
                return await RunUpstreamAsync(result);
            default:
                return await RunCorpusAsync(result);
        }
    }

    private static async Task<Result> RunCorpusAsync(Result result)
    {
        var entry = result.Entry;
        var corpus = entry.Group == "programs" ? Programs : Exercism;
        var variant = entry.Group == "exercism-original" ? TypeScriptCorpus.Original : null;
        // A published exercise that compiles and passes has no variant of its own any more: the exercise is it.
        if (variant is not null && !Directory.Exists(corpus.ProgramDirectory(entry.Program, variant)))
            variant = null;
        var directory = corpus.ProgramDirectory(entry.Program, variant);
        var project = await TypeScriptCorpus.LoadProjectAsync(directory);
        var expected = Path.Combine(corpus.ProgramDirectory(entry.Program), "expected.txt");
        var exception = "none";
        if (variant is not null)
        {
            exception = File.Exists(Path.Combine(directory, "expected-runtime-failure.txt"))
                ? "recorded runtime failure: " + FirstLine(await File.ReadAllTextAsync(Path.Combine(directory, "expected-runtime-failure.txt")))
                : "recorded compile refusal: original/expected-diagnostics.txt";
        }
        else if (corpus.KnownFailures().TryGetValue(entry.Program, out var known))
        {
            exception = "known failure: " + known;
        }
        result = result with
        {
            Exception = exception,
            Expectation = File.Exists(expected) ? "expected.txt" : "unavailable: no expected.txt",
        };
        return await CompileAndRunAsync(result, project, File.Exists(expected) ? expected : null,
            image => corpus.RunImageAsync(image, $"{entry.Program}-{variant ?? "main"}", directory,
                Path.Combine(corpus.ProgramDirectory(entry.Program), "fixtures")));
    }

    private static async Task<Result> RunUpstreamAsync(Result result)
    {
        var path = Path.Combine(UpstreamCorpus.TestData, result.Entry.Source["TypeScript:tsc/testdata/".Length..]);
        if (!UpstreamCorpus.IsAvailable || !File.Exists(path))
            return result with { Expectation = "unavailable: " + UpstreamCorpus.MissingMessage, Checker = "unavailable" };
        var (content, _) = UpstreamCorpus.BuildUnit(await File.ReadAllTextAsync(path));
        var file = new TypeScriptSourceFile(Path.GetFileName(path), content);
        var project = new TypeScriptProject("UpstreamCase", [file], file.Path, [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
        using var empty = TestDirectories.Create("baseline-upstream");
        result = result with
        {
            Expectation = "unavailable: an upstream test has no expected output",
        };
        return await CompileAndRunAsync(result, project, null,
            image => Exercism.RunImageAsync(image, "upstream", empty.FullName, Path.Combine(empty.FullName, "fixtures")));
    }

    private static async Task<Result> CompileAndRunAsync(Result result, TypeScriptProject project, string? expectedPath,
        Func<ModuleImage, Task<ToolRun>> run)
    {
        var (plain, defects, observed, recorder) = await Task.Run(() =>
        {
            var (plain, defects) = Compile(project);
            var recorder = new CompilationRecorder();
            TypeScriptCompilation observed;
            using (CompilationRecorder.Install(recorder))
                (observed, _) = Compile(project);
            return (plain, defects, observed, recorder);
        });
        var neutral = Neutrality(plain, observed);
        var compilation = plain;
        var pass = recorder.Passes.Count == 1 ? recorder.Passes[0] : null;

        var parsed = ParsedSources.Parse(project.Files, new DiagnosticBag());
        var findings = compilation.Diagnostics.Items.Select(d => Describe(d, compilation, project, parsed, pass)).ToImmutableArray();
        var unclassified = compilation.Diagnostics.Items.Count(static d => d.IsError && d.Refusal == DiagnosticRefusal.None &&
            d.ExternalCode is null && d.Code is not (DiagnosticCode.InternalCompilerError or DiagnosticCode.TooManyErrors));
        var limit = compilation.LimitExceeded || compilation.Diagnostics.Items.Any(static d => d.Refusal == DiagnosticRefusal.Limit)
            ? "compile: " + (findings.FirstOrDefault(static f => f.Refusal == "Limit")?.Message ??
                findings.FirstOrDefault(static f => f.Severity == "Error")?.Message ?? "limit")
            : "none";
        result = result with
        {
            Checker = CheckerOutcome(pass),
            Defect = defects,
            Accepted = compilation.Succeeded ? "yes" : "no",
            Publication = Publication(compilation.Image),
            Neutral = neutral,
            Findings = findings,
            Unclassified = unclassified,
            Limit = limit,
            LanguageErrors = pass is null ? [] : [.. pass.LanguageErrors.Select(e => LanguageError(e, project))],
            Differences = pass is null ? [] : [.. pass.Differences.Select(d => Difference(d, project))],
            DifferenceClasses = pass is null ? [] : [.. pass.Differences.Select(static d => d.Class)],
            Measurement = pass is null ? $"{recorder.Passes.Count} passes recorded" : pass.MeasurementFailure,
        };
        if (!compilation.Succeeded || compilation.Image is null)
            return result with { Execution = "not-run: not accepted", Match = expectedPath is null ? "unavailable" : "no: not accepted" };

        var tool = await run(compilation.Image);
        var budget = tool.BudgetDiagnostic(TypeScriptCorpus.InstructionBudget) is not null;
        var execution = budget ? "budget: instruction" : tool.TimedOut ? "timeout" :
            tool.ExitCode == 0 && tool.StandardError.Length == 0 ? "exit 0" :
            $"exit {tool.ExitCode}: {Clip(FirstLine(tool.StandardError), 200)}";
        if (!budget && tool.StandardError.Contains("budget exhausted", StringComparison.Ordinal))
            result = result with { Limit = "run: " + Clip(FirstLine(tool.StandardError), 200) };
        else if (budget)
            result = result with { Limit = $"run: instruction budget {TypeScriptCorpus.InstructionBudget}" };
        string match;
        if (expectedPath is null)
            match = "unavailable";
        else
        {
            var cause = TypeScriptCorpus.Compare(Normalize(await File.ReadAllTextAsync(expectedPath)), Normalize(tool.StandardOutput), tool);
            match = cause is null ? "yes" : "no: " + cause;
        }
        return result with { Execution = execution, Match = match };
    }

    // A compiler defect (an internal error, or a refusal or TypeScript error raised in lowering)
    // is a finding of the baseline: the passes are observed with the drift guard's rule
    // (CompilationDriftGuard.Violation) and the defect recorded, where an ordinary test fails.
    private static (TypeScriptCompilation Compilation, string Defects) Compile(TypeScriptProject project)
    {
        var defects = new List<string>();
        var observer = new CompilationObserver(static (_, _) => { }, pass =>
        {
            if (CompilationDriftGuard.Violation(pass) is { } violation)
                defects.Add($"{pass.Stage}: {FirstLine(violation)}");
        });
        var compilation = TypeScriptCompiler.CompileProject(project, metadataOnly: false, observer);
        return (compilation, defects.Count == 0 ? "none" : Clip(string.Join("; ", defects), 300));
    }

    // The recorder only reads: the two compilations agree on the module and every diagnostic.
    private static string Neutrality(TypeScriptCompilation plain, TypeScriptCompilation observed)
    {
        if (Render(plain.Diagnostics) != Render(observed.Diagnostics))
            return "no: the diagnostics differ";
        if ((plain.Image is null) != (observed.Image is null))
            return "no: one compilation has a module";
        if (plain.Image is not null && !ModuleContentDigest.Serialize(plain.Image).AsSpan().SequenceEqual(ModuleContentDigest.Serialize(observed.Image!)))
            return "no: the modules differ";
        return "yes";
    }

    private static string Render(DiagnosticSnapshot diagnostics)
    {
        var text = new StringBuilder();
        foreach (var d in diagnostics.Items)
        {
            text.Append(d.Severity).Append('|').Append(d.Code).Append('|').Append(d.ExternalCode).Append('|').Append(d.Refusal)
                .Append('|').Append(d.Span).Append('|').Append(d.Message);
            foreach (var note in d.Notes)
                text.Append("|note ").Append(note.Span).Append(' ').Append(note.Message);
            foreach (var fix in d.Fixes)
                text.Append("|fix ").Append(fix.Description).Append(' ').Append(string.Join(",", fix.Edits.Select(static e => $"{e.Span}={e.Replacement}")));
            text.Append('\n');
        }
        return text.ToString();
    }

    private static string CheckerOutcome(RecordedPass? pass)
    {
        if (pass is null)
            return "not-checked";
        var source = pass.LanguageErrors.Where(static e => e.IsSource).ToList();
        var other = pass.LanguageErrors.Count(static e => !e.IsSource);
        if (source.Count == 0 && other == 0)
            return "clean";
        var codes = string.Join(" ", source.GroupBy(static e => e.Code).OrderBy(static g => g.Key)
            .Select(static g => g.Count() == 1 ? $"TS{g.Key}" : $"TS{g.Key}x{g.Count()}"));
        return $"errors {source.Count}" + (codes.Length == 0 ? "" : $" ({codes})") + (other == 0 ? "" : $"; other files {other}");
    }

    private static string Publication(ModuleImage? image)
    {
        if (image is null)
            return "none";
        var contract = image.Contract;
        var text = $"module types={contract.Types.Length} callables={contract.Callables.Length} tokens={contract.Tokens.Length}";
        return image.Declarations is { } declarations
            ? text + $" declarations={declarations.Scopes.Length} ({declarations.Scopes.Sum(static s => s.Text.Length)} chars)"
            : text;
    }

    // ---- findings -------------------------------------------------------------------------

    [GeneratedRegex(@"'[^'\n]*'")]
    private static partial Regex SingleQuoted();

    private static Finding Describe(Diagnostic diagnostic, TypeScriptCompilation compilation, TypeScriptProject project,
        ParsedSources parsed, RecordedPass? pass)
    {
        var branch = Branch(diagnostic, pass);
        var message = FirstLine(diagnostic.Message);
        var template = Template(message);
        var id = diagnostic.Span.Source.Value;
        FindingIdentity identity;
        string location;
        if (id >= 1 && id <= compilation.SourcePaths.Length && diagnostic.Span != Caldril.Core.SourceSpan.None)
        {
            var path = compilation.SourcePaths[id - 1];
            var index = project.Files.IndexOf(project.Files.Single(f => f.Path == path));
            var file = parsed.Files[index];
            identity = FindingIdentity.Of(file, diagnostic.Span.Start, diagnostic.Span.Start + diagnostic.Span.Length, branch, message);
            location = Location(project.Files[index].Text, path, diagnostic.Span.Start);
        }
        else
        {
            identity = FindingIdentity.Unplaced("", branch, message);
            location = "<project>";
        }
        var refusal = diagnostic.Refusal == DiagnosticRefusal.None ? "none" : diagnostic.Refusal.ToString();
        return new Finding(diagnostic.Severity.ToString(), branch, refusal, location, identity, template, message);
    }

    // Where a diagnostic came from: the catalogue rule of a refusal; a TypeScript code, which
    // the language checker reported at that place ("language") or only the profile's own
    // checks did ("profile"); else the compiler's diagnostic code.
    private static string Branch(Diagnostic diagnostic, RecordedPass? pass)
    {
        if (diagnostic.Refusal != DiagnosticRefusal.None)
        {
            var rule = pass?.Rules.FirstOrDefault(r => r.Span == diagnostic.Span && r.Message == diagnostic.Message) ??
                pass?.Rules.FirstOrDefault(r => r.Message == diagnostic.Message);
            return rule is null ? $"refusal:{diagnostic.Refusal} (no rule recorded)" : "rule:" + rule.Rule;
        }
        if (diagnostic.ExternalCode is { } code)
        {
            var language = pass?.LanguageErrors.Any(e => e.IsSource && $"TS{e.Code}" == code &&
                e.Start <= diagnostic.Span.Start + diagnostic.Span.Length && diagnostic.Span.Start <= e.End) == true;
            return $"{code} ({(language ? "language" : "profile")})";
        }
        return "caldril:" + diagnostic.Code;
    }

    [GeneratedRegex("\"[^\"\\n]*\"")]
    private static partial Regex DoubleQuoted();

    [GeneratedRegex(@"\b\d+\b")]
    private static partial Regex Number();

    internal static string Template(string message) =>
        Number().Replace(DoubleQuoted().Replace(SingleQuoted().Replace(message, "'{}'"), "\"{}\""), "{n}");

    private static string LanguageError(LanguageError error, TypeScriptProject project)
    {
        var file = project.Files.FirstOrDefault(f => f.Path == error.File);
        var location = file is null ? $"{(error.File.Length == 0 ? "<program>" : error.File)}@{error.Start}" : Location(file.Text, file.Path, error.Start);
        return Row($"TS{error.Code}", error.IsSource ? "source" : "other", location, error.Template, FirstLine(error.Message));
    }

    private static string Difference(ViewDifference difference, TypeScriptProject project)
    {
        var file = project.Files.FirstOrDefault(f => f.Path == difference.File);
        var start = file is null ? difference.Start : SkipTrivia(file.Text, difference.Start);
        var location = file is null ? $"{difference.File}@{difference.Start}" : Location(file.Text, file.Path, start);
        return Row(difference.Kind, difference.Class,
            location, difference.NodeKind, difference.Language, difference.View);
    }

    // A node's position is its leading trivia's: report its first token's line.
    private static int SkipTrivia(string text, int position) =>
        Caldril.TypeScript.Frontend.Checking.Checker.SkipTriviaAt(text, Math.Clamp(position, 0, text.Length));

    private static string Location(string text, string path, int offset)
    {
        var line = 1;
        var column = 1;
        for (var index = 0; index < offset && index < text.Length; index++)
        {
            if (text[index] == '\n')
            {
                line++;
                column = 1;
            }
            else
            {
                column++;
            }
        }
        return FormattableString.Invariant($"{path}:{line}:{column}");
    }

    // ---- the run --------------------------------------------------------------------------

    internal static async Task<IReadOnlyList<Result>> RunAllAsync(IReadOnlyList<Entry> entries)
    {
        var results = new ConcurrentDictionary<int, Result>();
        var parallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        await Parallel.ForEachAsync(Enumerable.Range(0, entries.Count), new ParallelOptions { MaxDegreeOfParallelism = parallelism },
            async (index, _) => results[index] = await RunAsync(entries[index]));
        return [.. Enumerable.Range(0, entries.Count).Select(index => results[index])];
    }

    internal static Dictionary<string, string> Render(IReadOnlyList<Entry> entries, IReadOnlyList<Result> results)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var header = "# The coverage baseline (CoverageBaseline.cs). One row per program; see the class for each column.\n";

        var outcomes = new StringBuilder(header);
        outcomes.Append(Row("group", "program", "checker", "accepted", "publication", "execution", "match", "limit", "exception",
            "expectation", "unclassified", "neutral", "defect", "measurement")).Append('\n');
        foreach (var r in results)
            outcomes.Append(Row(r.Entry.Group, r.Entry.Program, r.Checker, r.Accepted, r.Publication, r.Execution, r.Match, r.Limit,
                r.Exception, r.Expectation, r.Unclassified.ToString(CultureInfo.InvariantCulture), r.Neutral, r.Defect, r.Neutral == "not-run" ? "not-run" : r.Measurement ?? "complete")).Append('\n');
        files["outcomes.tsv"] = outcomes.ToString();

        var findings = new StringBuilder(header);
        findings.Append(Row("group", "program", "severity", "branch", "refusal", "location", "container", "anchor", "message")).Append('\n');
        foreach (var r in results)
            foreach (var f in r.Findings)
                findings.Append(Row(r.Entry.Group, r.Entry.Program, f.Severity, f.Branch, f.Refusal, f.Location,
                    f.Identity.Container.Length == 0 ? "(file)" : f.Identity.Container, f.Identity.Anchor, f.Message)).Append('\n');
        files["findings.tsv"] = findings.ToString();

        var checker = new StringBuilder(header);
        checker.Append(Row("group", "program", "code", "file", "location", "template", "message")).Append('\n');
        foreach (var r in results)
            foreach (var e in r.LanguageErrors)
                checker.Append(Row(r.Entry.Group, r.Entry.Program)).Append('\t').Append(e).Append('\n');
        files["checker.tsv"] = checker.ToString();

        var histogram = new StringBuilder(header);
        histogram.Append(Row("group", "severity", "branch", "template", "findings", "programs")).Append('\n');
        foreach (var row in results.SelectMany(r => r.Findings.Select(f => (r.Entry.Group, r.Entry.Program, Finding: f)))
            .GroupBy(x => (x.Group, x.Finding.Severity, x.Finding.Branch, x.Finding.Template))
            .Select(g => (g.Key, Findings: g.Count(), Programs: g.Select(x => x.Program).Distinct().Count()))
            .OrderBy(x => Array.IndexOf(Groups, x.Key.Group)).ThenByDescending(x => x.Findings).ThenBy(x => x.Key.Branch, StringComparer.Ordinal)
            .ThenBy(x => x.Key.Template, StringComparer.Ordinal).ThenBy(x => x.Key.Severity, StringComparer.Ordinal))
            histogram.Append(Row(row.Key.Group, row.Key.Severity, row.Key.Branch, row.Key.Template,
                row.Findings.ToString(CultureInfo.InvariantCulture), row.Programs.ToString(CultureInfo.InvariantCulture))).Append('\n');
        files["histogram.tsv"] = histogram.ToString();

        var differences = new StringBuilder(header);
        differences.Append(Row("group", "program", "kind", "class", "location", "node", "language", "view")).Append('\n');
        foreach (var r in results)
            foreach (var d in r.Differences)
                differences.Append(Row(r.Entry.Group, r.Entry.Program)).Append('\t').Append(d).Append('\n');
        files["view-differences.tsv"] = differences.ToString();

        files["summary.txt"] = Summary(entries, results);
        return files;
    }

    private static string Summary(IReadOnlyList<Entry> entries, IReadOnlyList<Result> results)
    {
        var text = new StringBuilder();
        text.Append("# The coverage baseline's summary (CoverageBaseline.cs), from outcomes.tsv, histogram.tsv and view-differences.tsv.\n\n");
        text.Append("## Per group\n\n");
        text.Append(Row("group", "entries", "checker-clean", "accepted", "ran", "exit-0", "matching", "limits", "exceptions", "unclassified", "defects", "not-neutral")).Append('\n');
        foreach (var group in Groups)
        {
            var rs = results.Where(r => r.Entry.Group == group).ToList();
            string N(Func<Result, bool> p) => rs.Count(p).ToString(CultureInfo.InvariantCulture);
            text.Append(Row(group, rs.Count.ToString(CultureInfo.InvariantCulture), N(r => r.Checker == "clean"), N(r => r.Accepted == "yes"),
                N(r => !r.Execution.StartsWith("not-run", StringComparison.Ordinal)), N(r => r.Execution == "exit 0"), N(r => r.Match == "yes"),
                N(r => r.Limit != "none"), N(r => r.Exception != "none"), rs.Sum(r => r.Unclassified).ToString(CultureInfo.InvariantCulture),
                N(r => r.Defect != "none"), N(r => r.Neutral.StartsWith("no:", StringComparison.Ordinal)))).Append('\n');
        }

        text.Append("\n## Histogram, top 40 error rows over every group\n\n");
        text.Append(Row("findings", "programs", "branch", "template")).Append('\n');
        foreach (var row in results.SelectMany(r => r.Findings.Where(f => f.Severity == "Error").Select(f => (r.Entry.Program, f.Branch, f.Template)))
            .GroupBy(x => (x.Branch, x.Template))
            .Select(g => (g.Key, Findings: g.Count(), Programs: g.Select(x => x.Program).Distinct().Count()))
            .OrderByDescending(x => x.Findings).ThenBy(x => x.Key.Branch, StringComparer.Ordinal).ThenBy(x => x.Key.Template, StringComparer.Ordinal).Take(40))
            text.Append(Row(row.Findings.ToString(CultureInfo.InvariantCulture), row.Programs.ToString(CultureInfo.InvariantCulture), row.Key.Branch,
                Clip(row.Key.Template, 140))).Append('\n');

        text.Append("\n## Branches, every group\n\n");
        text.Append(Row("findings", "programs", "branch")).Append('\n');
        foreach (var row in results.SelectMany(r => r.Findings.Where(f => f.Severity == "Error").Select(f => (r.Entry.Program, Branch: BranchFamily(f.Branch))))
            .GroupBy(x => x.Branch).Select(g => (g.Key, Findings: g.Count(), Programs: g.Select(x => x.Program).Distinct().Count()))
            .OrderByDescending(x => x.Findings).ThenBy(x => x.Key, StringComparer.Ordinal))
            text.Append(Row(row.Findings.ToString(CultureInfo.InvariantCulture), row.Programs.ToString(CultureInfo.InvariantCulture), row.Key)).Append('\n');

        text.Append("\n## Profile view against the language checker (design 1.6)\n\n\"unexplained\" is every class but \"wider\".\n");
        var measured = results.Where(static r => r.Neutral != "not-run").ToList();
        var all = measured.SelectMany(r => r.Differences.Select(_ => r)).ToList();
        text.Append(FormattableString.Invariant($"\nDifferences in all: {measured.Sum(r => r.Differences.Length)} in {all.Distinct().Count()} programs; "));
        text.Append(FormattableString.Invariant($"programs printing their expected output with any unexplained difference: {measured.Count(r => r.Match == "yes" && r.DifferenceClasses.Any(static c => c != "wider"))}.\n"));
        text.Append("\nBy kind and class:\n\n");
        foreach (var g in measured.SelectMany(r => r.Differences.Select(d => d.Split('\t')[0] + " " + d.Split('\t')[1])).GroupBy(x => x).OrderBy(g => g.Key, StringComparer.Ordinal))
            text.Append(Row(g.Key, g.Count().ToString(CultureInfo.InvariantCulture))).Append('\n');
        var failures = results.Where(static r => r.Measurement is not null).ToList();
        if (failures.Count != 0)
        {
            text.Append("\nMeasurements that did not complete:\n\n");
            foreach (var r in failures)
                text.Append(Row(r.Entry.Group, r.Entry.Program, r.Measurement!)).Append('\n');
        }
        return text.ToString();
    }

    private static string BranchFamily(string branch) =>
        branch.StartsWith("rule:", StringComparison.Ordinal) ? "rule (catalogue)" :
        branch.EndsWith("(language)", StringComparison.Ordinal) ? "TypeScript (language checker)" :
        branch.EndsWith("(profile)", StringComparison.Ordinal) ? "TypeScript code (profile checks only)" :
        branch.StartsWith("refusal:", StringComparison.Ordinal) ? "refusal without a rule" : branch;

    // ---- text -----------------------------------------------------------------------------

    internal static string Row(params string[] fields) => string.Join('\t', fields.Select(Escape));

    private static string Escape(string field) => field.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);

    private static string FirstLine(string text)
    {
        var trimmed = text.Replace("\r", "", StringComparison.Ordinal).Trim();
        var end = trimmed.IndexOf('\n');
        return end < 0 ? trimmed : trimmed[..end];
    }

    private static string Clip(string text, int limit = 100) => text.Length <= limit ? text : text[..limit] + "...";

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    // ---- revisions ------------------------------------------------------------------------

    internal static string Git(string repository, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("-C");
        start.ArgumentList.Add(repository);
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} in {repository}: {process.StandardError.ReadToEnd()}");
        return output;
    }
}
