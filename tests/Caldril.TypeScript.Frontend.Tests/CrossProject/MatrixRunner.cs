using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests.CrossProject;

// A cell's result. PASS carries the output; REFUSED the project that refused and its first
// error; TRAP the trap line; FAIL any other ending; N/A the validity table's reason.
internal sealed record Outcome(string Kind, string Detail)
{
    public static Outcome NotApplicable(string reason) => new("N/A", reason);
}

// Compiles and runs the generated cases, one batch per construct and boundary, on the native VM
// only (each cell once; boundary transparency does not re-prove native against WASM). A batch
// that compiles and runs cleanly gives every cell its output; otherwise each of its cells runs
// alone, so one refusal never hides another cell's result.
internal static partial class MatrixRunner
{
    public static async Task<IReadOnlyDictionary<string, Outcome>> RunAsync(IEnumerable<Cell> cells)
    {
        var results = new ConcurrentDictionary<string, Outcome>(StringComparer.Ordinal);
        var batches = new List<(Construct Construct, string Boundary, List<Position> Positions)>();
        foreach (var group in cells.GroupBy(static cell => (cell.Construct, cell.Boundary)))
        {
            var positions = new List<Position>();
            foreach (var cell in group)
            {
                if (MatrixAxes.NotApplicable(cell.Construct, cell.Position) is { } reason)
                    results[cell.Key] = Outcome.NotApplicable(reason);
                else
                    positions.Add(cell.Position);
            }
            if (positions.Count != 0)
                batches.Add((group.Key.Construct, group.Key.Boundary, positions));
        }

        using var gate = new SemaphoreSlim(Math.Max(1, Environment.ProcessorCount / 2));
        await Task.WhenAll(batches.Select(async batch =>
        {
            await gate.WaitAsync();
            try
            {
                foreach (var (key, outcome) in await RunBatchAsync(batch.Construct, batch.Boundary, batch.Positions))
                    results[key] = outcome;
            }
            finally
            {
                gate.Release();
            }
        }));
        return results;
    }

    private static async Task<List<(string Key, Outcome Outcome)>> RunBatchAsync(Construct construct, string boundary, List<Position> positions)
    {
        var whole = await RunCaseAsync(construct, boundary, positions);
        if (whole.Split is { } split)
            return [.. positions.Select(position => (new Cell(construct, position, boundary).Key, split[position.Id]))];
        if (positions.Count == 1)
            return [(new Cell(construct, positions[0], boundary).Key, whole.Outcome)];
        var each = new List<(string, Outcome)>();
        foreach (var position in positions)
        {
            var one = await RunCaseAsync(construct, boundary, [position]);
            each.Add((new Cell(construct, position, boundary).Key, one.Split?[position.Id] ?? one.Outcome));
        }
        return each;
    }

    // Split is set when the case compiled and ran cleanly, with each cell's output.
    private static async Task<(Outcome Outcome, Dictionary<string, Outcome>? Split)> RunCaseAsync(Construct construct, string boundary, List<Position> positions)
    {
        var projects = MatrixGenerator.Generate(construct, positions, boundary);
        var runtime = await Toolchain.RuntimeLibraryAsync();
        using var directory = TestDirectories.Create("matrix");
        var built = new Dictionary<string, ObjectLibrary>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            var isProgram = project.Name == "App";
            var source = new TypeScriptProject(
                project.Name,
                [.. project.Files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))],
                isProgram ? "app.ts" : null,
                [.. project.References.Select(reference => built[reference])])
            {
                RuntimeLibrary = runtime,
            };
            var compilation = TypeScriptCompiler.CompileProject(source);
            if (!compilation.Succeeded)
                return (new Outcome("REFUSED", $"{project.Name}: {FirstError(compilation)}"), null);
            if (isProgram)
                return await RunProgramAsync(compilation.Image!, positions);
            var path = Path.Combine(directory.FullName, project.Name + ".rhil");
            await File.WriteAllBytesAsync(path, compilation.Library!.Bytes);
            built[project.Name] = ObjectLibrary.Load(path);
        }
        throw new InvalidOperationException("A generated case has no program.");
    }

    private static async Task<(Outcome, Dictionary<string, Outcome>?)> RunProgramAsync(ModuleImage image, List<Position> positions)
    {
        using var directory = TestDirectories.Create("matrix-run");
        var modulePath = Path.Combine(directory.FullName, "App.rmod");
        await File.WriteAllBytesAsync(modulePath, ModuleContentDigest.Serialize(image));
        var run = await Toolchain.RunVmAsync(modulePath, ["--allow", "console"],
            ProgramCorpusTests.InstructionBudget, recordTraps: true);
        if (run.TimedOut)
            return (new Outcome("FAIL", "timed out"), null);
        if (run.ExitCode == 0 && run.StandardError.Length == 0)
            return (new Outcome("PASS", ""), Split(run.StandardOutput, positions));
        var trap = run.StandardError.Split('\n').FirstOrDefault(static line => line.StartsWith("trap ", StringComparison.Ordinal));
        var outcome = trap is not null
            ? new Outcome("TRAP", Normalize(trap))
            : new Outcome("FAIL", $"exit {run.ExitCode}: {Normalize(run.StandardError.Split('\n')[0])}");
        return (outcome, null);
    }

    private static Dictionary<string, Outcome> Split(string output, List<Position> positions)
    {
        var cells = new Dictionary<string, StringBuilder>(StringComparer.Ordinal);
        StringBuilder? current = null;
        foreach (var line in output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (line.StartsWith(MatrixGenerator.Marker, StringComparison.Ordinal))
                cells[line[MatrixGenerator.Marker.Length..]] = current = new StringBuilder();
            else
                current?.Append(line).Append('\n');
        }
        return positions.ToDictionary(static position => position.Id, position =>
            new Outcome("PASS", cells.TryGetValue(position.Id, out var text) ? text.ToString().TrimEnd('\n') : "<no output>"));
    }

    private static string FirstError(TypeScriptCompilation compilation)
    {
        var error = compilation.Diagnostics.Items.FirstOrDefault(static diagnostic => diagnostic.Severity == Caldril.Diagnostics.DiagnosticSeverity.Error)
            ?? compilation.Diagnostics.Items.FirstOrDefault();
        if (error is null)
            return "no diagnostic";
        var id = error.Span.Source.Value;
        var file = id > 0 && id <= compilation.SourcePaths.Length ? compilation.SourcePaths[id - 1] + ": " : "";
        return Normalize(file + (error.ExternalCode is { } code ? code + ": " : error.Code + ": ") + error.Message);
    }

    // Host paths and digests vary between runs; the recorded text must not.
    public static string Normalize(string text) => Digest().Replace(Paths().Replace(text.Replace('\n', ' ').Replace('\t', ' ').Trim(), "<path>"), "<hex>");

    [GeneratedRegex(@"(/[^\s'""]*)?/ts-frontend-[^\s'""]*")]
    private static partial Regex Paths();

    [GeneratedRegex("[0-9a-fA-F]{16,}")]
    private static partial Regex Digest();
}
