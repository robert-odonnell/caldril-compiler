using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Caldril.Backend.Links;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.Source;
using Caldril.TypeScript.Frontend;

namespace Caldril.TypeScript.Frontend.Tests;

internal sealed class TypeScriptCorpus(string name, string environmentPrefix, string artifactPrefix, string knownFailuresHeader, bool recordTraps = false)
{
    // Measured on 87d1e961: of 150 projects, 148 compiled. chess-perft used
    // 183,135,845 boundaries, the largest. 1,000,000,000 leaves a 5.46x margin.
    internal const int InstructionBudget = 1_000_000_000;

    // A program recorded as exhausting a budget is not run to that end again, which takes minutes: it must only still
    // be running at this one, a fraction of a second. Re-recording runs it under the whole budget.
    internal const int KnownExhaustionBudget = 20_000_000;
    private const string KnownFailuresFile = "known-failures.txt";
    internal const string Original = "original";
    internal const string Profile = "profile";
    private const string DiagnosticsFile = "expected-diagnostics.txt";
    private const string RuntimeFailureFile = "expected-runtime-failure.txt";
    private static readonly SemaphoreSlim RecordLock = new(1, 1);

    private readonly Lazy<string> directoryPath = new(() => FindDirectory(name));
    private string RecordVariable => environmentPrefix + "_RECORD";

    private static string FindDirectory(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "Caldril.TypeScript.Frontend.Tests", name);
            if (Directory.Exists(candidate))
                return candidate;
            candidate = Path.Combine(directory.FullName, name);
            if (directory.Name == "Caldril.TypeScript.Frontend.Tests" && Directory.Exists(candidate))
                return candidate;
        }
        throw new DirectoryNotFoundException($"The {name} corpus (components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/{name}) was not found.");
    }

    internal string ProgramDirectory(string program, string? variant = null) =>
        Path.Combine(directoryPath.Value, program, variant ?? "");

    internal string[] ProgramNames(string? variant = null) =>
        [.. Directory.EnumerateDirectories(directoryPath.Value)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(program => Directory.Exists(ProgramDirectory(program, variant)) &&
                Directory.EnumerateFiles(ProgramDirectory(program, variant), "*.rproj").Any())
            .Order(StringComparer.Ordinal)];

    // The programs as cases. The everyday tier runs the named ones; the rest are the weekly tier's (TestGate).
    internal TheoryData<string> Cases(string? variant, string[] everyday, string[]? except = null)
    {
        var data = new TheoryData<string>();
        foreach (var name in ProgramNames(variant).Except(except ?? []))
        {
            var row = new TheoryDataRow<string>(name);
            if (!everyday.Contains(name))
                row.WithTrait("Tier", "Weekly");
            data.Add(row);
        }
        return data;
    }

    internal async Task CheckOriginalAsync(TestLevel level, string program)
    {
        var directory = ProgramDirectory(program, Original);
        var project = await LoadProjectAsync(directory);
        var compilation = CompileObserved(level, project);
        var errors = compilation.Diagnostics.Items.Where(static d => d.IsError)
            .Select(diagnostic => DescribeError(diagnostic, compilation, project.Files)).ToArray();
        var runtimePath = Path.Combine(directory, RuntimeFailureFile);

        if (File.Exists(runtimePath))
        {
            Assert.True(compilation.Succeeded && errors.Length == 0, string.Join("\n", errors));
            var expectedOutput = Path.Combine(ProgramDirectory(program), "expected.txt");
            var cause = await CheckRunAsync(program, Original, compilation, project.Files, expectedOutput);
            Assert.StartsWith("run: exit 1: trap ", cause);
            await CheckBaselineAsync(runtimePath, cause + "\n");
        }
        // A published solution that needs no change, recorded by an empty list of diagnostics, prints what the exercise expects.
        else if (compilation.Succeeded)
        {
            // Some verbatim solutions also fail a case on Node. Keep their output
            // separate from the corrected exercise's expectation.
            var expected = Path.Combine(directory, "expected.txt");
            if (!File.Exists(expected)) expected = Path.Combine(ProgramDirectory(program), "expected.txt");
            Assert.Null(await CheckRunAsync(program, Original, compilation, project.Files, expected));
        }
        else
        {
            Assert.NotEmpty(errors);
            await DumpAsync($"{program}-{Original}", "compile refusal", string.Join("\n", errors) + "\n");
        }

        await CheckBaselineAsync(Path.Combine(directory, DiagnosticsFile),
            errors.Length == 0 ? "" : string.Join("\n", errors) + "\n");
    }

    internal async Task CheckProfileAsync(TestLevel level, string program)
    {
        Assert.True(File.Exists(Path.Combine(ProgramDirectory(program, Profile), "grants.txt")), "The profile program must declare its grants.");
        Assert.Null((await RunProgramAsync(level, program, Profile)).Cause);
    }

    private async Task CheckBaselineAsync(string path, string actual)
    {
        if (Environment.GetEnvironmentVariable(RecordVariable) is { Length: > 0 })
            await File.WriteAllTextAsync(path, actual);
        else
            Assert.Equal(Normalize(await File.ReadAllTextAsync(path)), actual);
    }

    internal async Task CheckAsync(TypeScriptCorpusRuns runs, string program)
    {
        var outcome = await runs.OutcomeAsync(program);
        if (Environment.GetEnvironmentVariable(RecordVariable) is { Length: > 0 })
        {
            await RecordAsync(program, outcome.Cause);
            return;
        }
        var known = ReadKnownFailures();
        if (outcome.Cause is null)
        {
            Assert.False(known.ContainsKey(program),
                $"{program} passes now: remove its line from {name}/{KnownFailuresFile} (or re-record with RILL_TEST_TIER=all {RecordVariable}=1).");
            return;
        }
        Assert.True(known.TryGetValue(program, out var recorded),
            $"{program} fails and is not in {name}/{KnownFailuresFile}: {outcome.Cause}");
        Assert.True(recorded == outcome.Cause,
            $"{program} fails differently from {name}/{KnownFailuresFile} (re-record with RILL_TEST_TIER=all {RecordVariable}=1).{Environment.NewLine}" +
            $"recorded: {recorded}{Environment.NewLine}now:      {outcome.Cause}");
    }

    // Every line of the list names a program of the corpus, once.
    internal void CheckFailureList(int minimumCount)
    {
        var names = ProgramNames().ToHashSet(StringComparer.Ordinal);
        Assert.True(names.Count >= minimumCount, $"The corpus has {names.Count} programs.");
        foreach (var failure in ReadKnownFailures().Keys)
            Assert.True(names.Contains(failure), $"{name}/{KnownFailuresFile} lists '{failure}', which is not a program of the corpus.");
    }

    internal sealed record Outcome(string? Cause, bool Observed);

    // Compiles the program's project as caldril-compile does (CompileToolApplication.CompileTypeScriptProjectAsync)
    // and runs it natively; null when it prints exactly expected.txt and exits cleanly, otherwise
    // its first cause, on one line.
    internal async Task<Outcome> RunProgramAsync(TestLevel level, string program, string? variant = null, CancellationToken? cancellation = null)
    {
        var directory = ProgramDirectory(program, variant);
        var libraries = await LibrariesAsync(level, directory, cancellation);
        if (libraries.Cause is { } refused)
        {
            await DumpAsync(RunName(program, variant), refused, refused + "\n");
            return new(refused, Observed: true);
        }
        var project = await LoadProjectAsync(directory, libraries.Built);
        var exhausts = variant is null && Environment.GetEnvironmentVariable(RecordVariable) is not { Length: > 0 } &&
            ReadKnownFailures().TryGetValue(program, out var recorded) && IsExhaustion(recorded) ? recorded : null;

        TypeScriptCompilation compilation;
        try
        {
            compilation = CompileObserved(level, project, cancellation);
        }
        catch (Exception crash) when (crash is not Xunit.Sdk.XunitException)
        {
            var cause = $"crash: {crash.GetType().Name}: {FirstLine(crash.Message)}";
            await DumpAsync(RunName(program, variant), cause, crash.ToString());
            return new(cause, Observed: false);
        }
        var output = Path.Combine(variant == Original ? ProgramDirectory(program) : directory, "expected.txt");
        return new(await CheckRunAsync(program, variant, compilation, project.Files, output, exhausts), Observed: true);
    }

    // The program's library projects: its manifest names `libraries/<name>/<name>.rhil` under `references:`, and the project is
    // in that folder. They are compiled in that order, each against those before it. The first one's error is the program's cause.
    private static async Task<(TypeScriptLibrary[] Built, string? Cause)> LibrariesAsync(TestLevel level, string directory, CancellationToken? cancellation = null)
    {
        var built = new List<TypeScriptLibrary>();
        foreach (var reference in (await LoadManifestAsync(directory)).References)
        {
            var name = Path.GetFileNameWithoutExtension(reference);
            var source = Path.GetDirectoryName(reference)!;
            var folder = Path.GetRelativePath(directory, source).Replace('\\', '/');
            var project = await LoadProjectAsync(source, [.. built]);
            var compilation = CompileObserved(level, project, cancellation);
            if (!compilation.Succeeded)
                return ([], compilation.Diagnostics.Items.FirstOrDefault(static d => d.IsError) is { } first
                    ? $"compile: {folder}/{Describe(first, project.Files)}" : $"compile: {folder} failed without an error diagnostic");
            var bytes = compilation.Library!.Bytes;
            var path = Path.Combine(Directory.CreateDirectory(Path.Combine(TestDirectories.Shared("program-libraries"), Guid.NewGuid().ToString("N"))).FullName, name + ".rhil");
            await File.WriteAllBytesAsync(path, bytes);
            built.Add(new(name, compilation.Library, path));
        }
        return ([.. built], null);
    }

    private static bool IsExhaustion(string cause) =>
        cause.StartsWith("budget: ", StringComparison.Ordinal) || cause.Contains("trap BudgetExhausted: ", StringComparison.Ordinal);

    // spec: TypeScript profile section 3. Even recording a refusal must fail on a compiler defect.
    private static TypeScriptCompilation CompileObserved(TestLevel level, TypeScriptProject project, CancellationToken? cancellation = null)
    {
        var before = CompilationDriftGuard.CompletedHere;
        var compilation = TypeScriptProjects.Compile(level, project, cancellation);
        Assert.Equal(before + 1, CompilationDriftGuard.CompletedHere);
        return compilation;
    }

    // The standalone drift test must include unlisted fixtures as well as
    // complete programs. Never turn a multi-file case into unrelated scripts.
    internal static async Task CheckAllSourcesAsync(TestLevel level)
    {
        var root = Directory.GetParent(FindDirectory("Programs"))!.FullName;
        var inputs = Directory.EnumerateDirectories(root)
            .Where(dir => Path.GetFileName(dir) is not ("bin" or "obj"))
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(root)).ToArray();
        var remaining = inputs.Where(path => Path.GetExtension(path) == ".ts").ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(remaining);

        foreach (var manifest in inputs.Where(path => Path.GetExtension(path) == ".rproj").Order(StringComparer.Ordinal))
        {
            var directory = Path.GetDirectoryName(manifest)!;
            var (libraries, _) = await LibrariesAsync(level, directory);
            var project = await LoadProjectAsync(directory, libraries);
            CompileObserved(level, project);
            foreach (var file in project.Files)
                remaining.Remove(Path.GetFullPath(file.Path, directory));
        }

        foreach (var path in remaining.Order(StringComparer.Ordinal))
        {
            var file = new TypeScriptSourceFile(Path.GetRelativePath(root, path).Replace('\\', '/'), await File.ReadAllTextAsync(path));
            CompileObserved(level, new TypeScriptProject("fixture", [file], file.Path, [])
            {
                RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
            });
        }
    }

    private static async Task<ProjectManifest> LoadManifestAsync(string directory)
    {
        var manifestPath = Directory.EnumerateFiles(directory, "*.rproj").Single();
        var manifestDiagnostics = new DiagnosticBag();
        var manifest = ProjectManifestParser.Parse(manifestPath, await File.ReadAllTextAsync(manifestPath), manifestDiagnostics);
        Assert.True(manifest is not null,
            $"{manifestPath}: {string.Join("; ", manifestDiagnostics.Freeze().Items.Select(static d => d.Message))}");
        return manifest;
    }

    internal static async Task<TypeScriptProject> LoadProjectAsync(string directory, TypeScriptLibrary[]? libraries = null)
    {
        var manifest = await LoadManifestAsync(directory);
        var files = ImmutableArray.CreateBuilder<TypeScriptSourceFile>();
        foreach (var path in manifest.SourceFiles)
            files.Add(new(Path.GetRelativePath(manifest.ProjectDirectory, path).Replace('\\', '/'), await File.ReadAllTextAsync(path)));
        var main = manifest.MainFile is { } mainPath ? Path.GetRelativePath(manifest.ProjectDirectory, mainPath).Replace('\\', '/') : null;
        return new TypeScriptProject(manifest.Module.Value, files.ToImmutable(), main, [.. (libraries ?? []).Select(static library => library.Module)])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        };
    }

    private static string RunName(string program, string? variant) => variant is null ? program : $"{program}-{variant}";

    private async Task<string?> CheckRunAsync(string program, string? variant, TypeScriptCompilation compilation,
        ImmutableArray<TypeScriptSourceFile> files, string expectedPath, string? knownExhaustion = null)
    {
        var runName = RunName(program, variant);
        var dump = new StringBuilder();
        foreach (var diagnostic in compilation.Diagnostics.Items)
            dump.Append(diagnostic.Severity).Append(": ").AppendLine(Describe(diagnostic, files));
        if (!compilation.Succeeded)
        {
            var first = compilation.Diagnostics.Items.FirstOrDefault(static d => d.IsError);
            var cause = first is null ? "compile: failed without an error diagnostic" : $"compile: {Describe(first, files)}";
            await DumpAsync(runName, cause, dump.ToString());
            return cause;
        }

        var run = await RunNativeAsync(compilation.Image!, runName, ProgramDirectory(program, variant),
            Path.Combine(ProgramDirectory(program), "fixtures"), knownExhaustion is null ? InstructionBudget : KnownExhaustionBudget);
        if (knownExhaustion is not null && run.BudgetDiagnostic(KnownExhaustionBudget) is not null)
            return knownExhaustion;
        if (!run.TimedOut && (run.Instructions != 0 || run.ExitCode == 0))
            dump.Append("instructions: ").AppendLine(run.Instructions.ToString(CultureInfo.InvariantCulture));
        dump.Append("exit ").Append(run.ExitCode).AppendLine(run.TimedOut ? " (timed out)" : "");
        dump.AppendLine("--- stdout");
        dump.Append(run.StandardOutput);
        dump.AppendLine("--- stderr");
        dump.Append(run.StandardError);
        var expected = Normalize(await File.ReadAllTextAsync(expectedPath));
        var outcome = Compare(expected, Normalize(run.StandardOutput), run);
        await DumpAsync(runName, outcome ?? "passes", dump.ToString());
        return outcome;
    }

    // The first difference: a printed line that differs; else a trap, a failing exit or a time-out;
    // else output missing or extra at the end.
    internal static string? Compare(string expected, string actual, ToolRun run, int budget = InstructionBudget)
    {
        // Only the budget is recorded: where a charge overdraws it varies with the code generated (VM-DIAG-014(3)).
        if (run.BudgetDiagnostic(budget) is not null)
            return FormattableString.Invariant($"budget: instruction budget {budget} exhausted");
        var want = Lines(expected);
        var got = Lines(actual);
        for (var line = 0; line < Math.Min(want.Length, got.Length); line++)
        {
            if (want[line] != got[line])
                return $"output: line {line + 1}: expected \"{Clip(want[line])}\", got \"{Clip(got[line])}\"";
        }
        if (run.TimedOut)
            return $"timeout: no exit within {HangBackstop.Text}, after {got.Length} lines";
        if (Failed(run))
            return $"run: exit {run.ExitCode}: {Clip(FirstLine(run.StandardError), 200)}";
        if (want.Length != got.Length)
            return $"output: {want.Length} lines expected, {got.Length} printed";
        if (expected != actual)
            return "output: the last line's newline differs";
        return null;
    }

    // The lines of a text, without the empty one after a final newline.
    private static string[] Lines(string text)
    {
        var lines = text.Split('\n');
        return lines[^1].Length == 0 ? lines[..^1] : lines;
    }

    private static bool Failed(ToolRun run) => run.TimedOut || run.ExitCode != 0 || run.StandardError.Length != 0;

    private static string Describe(Diagnostic diagnostic, ImmutableArray<TypeScriptSourceFile> files)
    {
        var id = diagnostic.Span.Source.Value;
        if (id < 1 || id > files.Length)
            return FirstLine(diagnostic.Message);
        var file = files[id - 1];
        var (line, column) = Position(file.Text, diagnostic.Span.Start);
        return $"{file.Path}:{line}:{column}: {FirstLine(diagnostic.Message)}";
    }

    private static string DescribeError(Diagnostic diagnostic, TypeScriptCompilation compilation,
        ImmutableArray<TypeScriptSourceFile> files)
    {
        var id = diagnostic.Span.Source.Value;
        var location = "<project>:0:0";
        if (id >= 1 && id <= compilation.SourcePaths.Length)
        {
            var path = compilation.SourcePaths[id - 1];
            var file = files.Single(file => file.Path == path);
            var position = SourceText.From(file.Text).GetLinePosition(diagnostic.Span.Start);
            location = FormattableString.Invariant($"{path}:{position.Line}:{position.Column}");
        }
        var code = diagnostic.ExternalCode ?? FormattableString.Invariant($"CALDRIL{(int)diagnostic.Code:D4}");
        var refusal = diagnostic.Refusal == DiagnosticRefusal.None ? "none" : diagnostic.Refusal.ToString();
        var guidance = diagnostic.Notes.Where(note => note.Message.StartsWith("TypeScript profile: ", StringComparison.Ordinal));
        var message = string.Join("\n", guidance.Select(note => note.Message).Prepend(diagnostic.Message))
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        return $"{location}: {code} {refusal} {message}";
    }

    private static (int Line, int Column) Position(string text, int offset)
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
        return (line, column);
    }

    private static string FirstLine(string text)
    {
        var trimmed = text.Replace("\r", "", StringComparison.Ordinal).Trim();
        var end = trimmed.IndexOf('\n');
        return end < 0 ? trimmed : trimmed[..end];
    }

    private static string Clip(string text, int limit = 100) => text.Length <= limit ? text : text[..limit] + "...";

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    // Runs the module on the native VM against Std with the declared grants (console by default),
    // under the shared instruction budget and wall-clock hang backstop. With RILL_TS_KEEP_DIR,
    // the module and its native output are
    // kept as Program-<name>.rmod and .native.txt for the WASM VM's re-run.
    private async Task<ToolRun> RunNativeAsync(ModuleImage image, string program, string directory, string fixtures, int budget = InstructionBudget)
    {
        Assert.Empty(image.References);
        var bytes = ModuleContentDigest.Serialize(image);
        using var ownDirectory = TestDirectories.Create("ts-program");
        var runDirectory = ownDirectory.FullName;
        var modulePath = Path.Combine(runDirectory, $"{program}.rmod");
        await File.WriteAllBytesAsync(modulePath, bytes);
        var grantsPath = Path.Combine(directory, "grants.txt");
        var grants = File.Exists(grantsPath) ? await File.ReadAllLinesAsync(grantsPath) : ["console"];
        if (Directory.Exists(fixtures))
        {
            foreach (var source in Directory.EnumerateFiles(fixtures, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(runDirectory, "fixtures", Path.GetRelativePath(fixtures, source));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target);
            }
        }
        var argsPath = Path.Combine(directory, "args.txt");
        string[] args = File.Exists(argsPath) ? ["--", .. await File.ReadAllLinesAsync(argsPath)] : [];
        var inputPath = Path.Combine(directory, "stdin.txt");
        var input = File.Exists(inputPath) ? await File.ReadAllTextAsync(inputPath) : null;
        var run = await Toolchain.RunVmAsync(modulePath,
            [.. grants.SelectMany(static grant => new[] { "--allow", grant }), .. args],
            budget, report: true, recordTraps: recordTraps, input: input);
        // A run stopped at a budget has no whole output to compare on the WASM VM.
        if (!run.TimedOut && run.BudgetDiagnostic(budget) is null)
            await Toolchain.KeepAsync($"{artifactPrefix}-{program}", bytes, run, [], grants, args.Length == 0 ? [] : args[1..], input, fixtures);
        return run;
    }

    // The coverage baseline's run of a compiled program, as the corpus runs it: the program's
    // grants, arguments and input from `directory`, its fixtures from `fixtures`.
    internal Task<ToolRun> RunImageAsync(ModuleImage image, string runName, string directory, string fixtures) =>
        RunNativeAsync(image, runName, directory, fixtures);

    internal IReadOnlyDictionary<string, string> KnownFailures() => ReadKnownFailures();

    private Dictionary<string, string> ReadKnownFailures()
    {
        var path = Path.Combine(directoryPath.Value, KnownFailuresFile);
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path))
            return known;
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var colon = line.IndexOf(": ", StringComparison.Ordinal);
            Assert.True(colon > 0, $"{name}/{KnownFailuresFile}: '{line}' is not '<program>: <cause>'.");
            Assert.True(known.TryAdd(line[..colon], line[(colon + 2)..]), $"{name}/{KnownFailuresFile} lists '{line[..colon]}' twice.");
        }
        return known;
    }

    private async Task RecordAsync(string program, string? cause)
    {
        await RecordLock.WaitAsync();
        try
        {
            var known = ReadKnownFailures();
            known.Remove(program);
            if (cause is not null)
                known[program] = cause;
            var programs = ProgramNames().ToHashSet(StringComparer.Ordinal);
            var text = new StringBuilder();
            text.Append(knownFailuresHeader.ReplaceLineEndings("\n")).Append('\n');
            foreach (var (exercise, recorded) in known.Where(entry => programs.Contains(entry.Key)).OrderBy(static entry => entry.Key, StringComparer.Ordinal))
                text.Append(exercise).Append(": ").Append(recorded).Append('\n');
            await File.WriteAllTextAsync(Path.Combine(directoryPath.Value, KnownFailuresFile), text.ToString());
        }
        finally
        {
            RecordLock.Release();
        }
    }

    private async Task DumpAsync(string program, string cause, string details)
    {
        if (Environment.GetEnvironmentVariable(environmentPrefix + "_DUMP") is not { Length: > 0 } directory)
            return;
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, $"{program}.txt"), $"{cause}\n{details}");
    }
}

// The corpus's runs, one for the class. A case that asks for its program's outcome starts its
// program, if no case has, and the programs after it in name order (around to the first),
// until RunAhead programs are in flight; so the next cases find theirs running or done.
//
// What it keeps: a program is compiled and run once, by RunProgramAsync, whichever case
// starts it and in whatever order the cases run; no run reads another's result; and a case
// holds its own program to its line or its expected output, and nothing else. The runs still
// in flight when the class is done (when a filter selects some of the cases) are awaited
// there, so that no run outlives the tests.
public abstract class TypeScriptCorpusRuns : IAsyncDisposable
{
    // A third of the processors and at most four, since the other classes' cases run at the
    // same time; with fewer than six processors, one, which is a program per case as before.
    private static readonly int RunAhead = Math.Clamp(Environment.ProcessorCount / 3, 1, 4);

    // A prefetched compilation can outlive the case that started it.
    private readonly CancellationToken cancellation = TestContext.Current.CancellationToken;
    private readonly Lock gate = new();
    private readonly TypeScriptCorpus corpus;
    private readonly Func<string, TestLevel> level;
    private readonly string[] names;
    private readonly Dictionary<string, Task<TypeScriptCorpus.Outcome>> started = new(StringComparer.Ordinal);

    internal TypeScriptCorpusRuns(TypeScriptCorpus corpus, Func<string, TestLevel> level)
    {
        this.corpus = corpus;
        this.level = level;
        // Only the programs this run's cases ask for: a filter or a tier can leave a few of the corpus.
        var asked = Caldril.Tests.GatedRun.ArgumentsOf(GetType().DeclaringType!.FullName!);
        names = [.. corpus.ProgramNames().Where(asked.Contains)];
    }

    internal Task<TypeScriptCorpus.Outcome> OutcomeAsync(string program)
    {
        lock (gate)
        {
            var own = Start(program);
            var next = Array.IndexOf(names, program) + 1;
            for (var offset = 0; offset < names.Length && started.Values.Count(static run => !run.IsCompleted) < RunAhead; offset++)
                Start(names[(next + offset) % names.Length]);
            return own;
        }
    }

    // On the thread pool: a project's compilation is synchronous, and would otherwise run on
    // the asking case's thread.
    private Task<TypeScriptCorpus.Outcome> Start(string program)
    {
        if (!started.TryGetValue(program, out var run))
            started.Add(program, run = Task.Run(() => corpus.RunProgramAsync(level(program), program, cancellation: cancellation)));
        return run;
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        Task<TypeScriptCorpus.Outcome>[] all;
        lock (gate)
            all = [.. started.Values];
        foreach (var run in all)
        {
            try
            {
                await run;
            }
            catch (Exception)
            {
                // The program's own case reports it, when that case is one of the run's.
            }
        }
    }
}

