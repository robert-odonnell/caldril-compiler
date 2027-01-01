using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Diagnostics;
using Caldril.Backend.Emission;
using Caldril.Hil;
using Caldril.Hil.Run;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;

namespace Caldril.Tools.Hil;

// The programs that say what the VM does today, run by the interpreter: tests/Caldril.TypeScript.Frontend.Tests/Core has many small cases in one
// file (its README has the format), and Programs a directory for each with `expected.txt`. It says at which level each stands, and where the
// interpreter, which does what JavaScript does, gives something else than the VM.
internal static partial class Core
{
    // spec: TS-TEXT-009(2). Compare the same run on both machines.
    private static readonly Host ComparisonHost = new() { Seed = 1 };

    private sealed record Case(string Name, List<(string Path, string Text)> Files, List<string> Prints, List<string> Refusals, string? Trap);
    private sealed record Outcome(Case Case, int Level, string Found, string? Got, string? Error);

    internal static int Run(string directory, ImmutableArray<TypeScriptSourceFile> library, int atOnce, string? only, string? output, string? vm)
    {
        if (vm is not null) return OnTheVm(directory, library, atOnce, only, output, vm);
        var cases = Directory.EnumerateFiles(directory, "*.ts").Order(StringComparer.Ordinal).SelectMany(Cases).Concat(Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal).Select(Whole).OfType<Case>())
            .Where(one => only is null || one.Name.Contains(only, StringComparison.Ordinal)).ToList();
        var outcomes = new ConcurrentBag<Outcome>();
        var queue = new ConcurrentQueue<Case>(cases);
        Thread[] workers = [.. Enumerable.Range(0, atOnce).Select(_ => new Thread(() =>
        {
            while (queue.TryDequeue(out var one)) outcomes.Add(Try(one, library));
        }, 256 << 20))];
        foreach (var worker in workers) worker.Start();
        foreach (var worker in workers) worker.Join();

        var ran = outcomes.Where(static one => one.Case.Refusals.Count == 0).ToList();
        var same = ran.Where(IsSame).ToList();
        Console.WriteLine($"{cases.Count} programs. {ran.Count} are to run, and {same.Count} of them print the same here.");
        foreach (var level in ran.GroupBy(static one => one.Level).OrderByDescending(static some => some.Key)) Console.WriteLine($"  level {level.Key}: {level.Count(IsSame)} of {level.Count()}");
        Console.WriteLine("What keeps those that run in the VM from level 4:");
        foreach (var rule in ran.SelectMany(static one => one.Found.Split("; ", StringSplitOptions.RemoveEmptyEntries)).GroupBy(static rule => rule).OrderByDescending(static some => some.Count())) Console.WriteLine($"{rule.Count(),6}  {rule.Key}");
        if (output is not null)
            // A program may print half of a surrogate pair, which this writes as U+FFFD.
            File.WriteAllLines(output, outcomes.OrderBy(static one => one.Case.Name, StringComparer.Ordinal).Select(static one =>
                $"{(one.Case.Refusals.Count > 0 ? "refused" : IsSame(one) ? "same" : "differs")}\t{one.Level}\t{one.Case.Name}\t{one.Found}\t{one.Error}\t{Line(one.Case.Trap)}\t{Line(string.Join("|", one.Case.Prints))}\t{Line(one.Got)}\t{string.Join(' ', one.Case.Refusals)}"), new System.Text.UTF8Encoding(false));
        return 0;

        static string Line(string? text) => (text ?? "").ReplaceLineEndings("|").Replace('\t', ' ');
    }

    // The cases by way of the HIL on the VM: `vm` is a directory with `caldril-run` and `std`. What the lowering does not take yet is counted by
    // its reason, and the rest has to agree with the interpreter.
    private static int OnTheVm(string directory, ImmutableArray<TypeScriptSourceFile> library, int atOnce, string? only, string? output, string vm)
    {
        var runtime = TypeScriptLibrary.Load(Path.Combine(vm, "std", Caldril.TypeScript.Runtime.RuntimeModule.FileName));
        var scratch = Directory.CreateTempSubdirectory("hil-vm-");
        var most = int.TryParse(Environment.GetEnvironmentVariable("RILL_HIL_LINE"), CultureInfo.InvariantCulture, out var given) ? given : 160;
        var cases = Directory.EnumerateFiles(directory, "*.ts").Order(StringComparer.Ordinal).SelectMany(Cases).Concat(Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal).Select(Whole).OfType<Case>())
            .Where(one => one.Refusals.Count == 0 && (only is null || one.Name.Contains(only, StringComparison.Ordinal))).ToList();
        // Classify the same HIL that goes to lowering, including every refusal.
        var inventory = Environment.GetEnvironmentVariable("RILL_HIL_LEVELS");
        // A single materialized array can otherwise exhaust the process before the interpreter reports its limit.
        var bytes = long.TryParse(Environment.GetEnvironmentVariable("RILL_HIL_BYTES"), CultureInfo.InvariantCulture, out var bound) ? bound : long.MaxValue;
        var levels = new string?[cases.Count];
        ConcurrentBag<(Case Case, string Said, IReadOnlyList<string> Lacks)> outcomes = [];
        ConcurrentQueue<(Case Case, int At)> queue = new(cases.Select(static (one, at) => (one, at)));
        Thread[] workers = [.. Enumerable.Range(0, atOnce).Select(_ => new Thread(() =>
        {
            while (queue.TryDequeue(out var next)) outcomes.Add(Sent(next.Case, next.At));
        }, 64 << 20))];
        foreach (var worker in workers) worker.Start();
        foreach (var worker in workers) worker.Join();
        scratch.Delete(recursive: true);
        if (inventory is not null)
            File.WriteAllLines(inventory, cases.Select((one, at) => levels[at] ?? $"unknown\t0\t{one.Name}"));

        var sent = outcomes.Where(static one => one.Lacks.Count == 0).ToList();
        Console.WriteLine($"{cases.Count} programs. {sent.Count} went to the VM, and {sent.Count(static one => one.Said == "same")} of them print what they should.");
        foreach (var one in sent.Where(static one => one.Said != "same").OrderBy(static one => one.Case.Name, StringComparer.Ordinal).Take(40)) Console.WriteLine($"  {one.Case.Name}: {one.Said}");
        Console.WriteLine("What stands in the way of the others, and of how many it is the only thing:");
        var reasons = outcomes.SelectMany(static one => one.Lacks.Select(what => (what, IsOnly: one.Lacks.Count == 1))).GroupBy(static one => one.what).OrderByDescending(static some => some.Count());
        foreach (var reason in reasons.Take(60)) Console.WriteLine($"{reason.Count(),6} {reason.Count(static one => one.IsOnly),6}  {reason.Key}");
        if (output is not null) File.WriteAllLines(output, outcomes.OrderBy(static one => one.Case.Name, StringComparer.Ordinal).Select(static one => $"{(one.Lacks.Count > 0 ? "not yet" : one.Said)}\t{one.Case.Name}\t{string.Join("; ", one.Lacks)}"), new System.Text.UTF8Encoding(false));
        return 0;

        (Case, string, IReadOnlyList<string>) Sent(Case one, int at)
        {
            try
            {
                var program = HilCompiler.Compile(one.Name, [.. one.Files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))], library, Finds(one), HilCompiler.Ordinary with { VerbatimModuleSyntax = true });
                if (inventory is not null)
                {
                    var (level, found) = LevelOf(program);
                    levels[at] = $"level\t{level}\t{one.Name}\t{found}";
                }
                var path = Path.Combine(scratch.FullName, at + ".rmod");
                if (NeedsProject(one, program))
                {
                    var issues = CompileModules(one, LevelOf(program).Level, library, runtime, path);
                    if (issues.Length > 0) return (one, "", issues);
                }
                else
                {
                    var (typed, notYet) = ProgramLowering.Lower(program, one.Files[0].Path, runtime);
                    if (typed is null) return (one, "", [.. notYet.Keys]);
                    File.WriteAllBytes(path, ModuleContentDigest.Serialize(ModuleEmitter.Emit(typed)));
                }
                var start = new ProcessStartInfo(Path.Combine(vm, "caldril-run"),
                    [path, "--allow", "console",
                     "--seed", ComparisonHost.Seed.ToString(CultureInfo.InvariantCulture)]) { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
                using var ran = Process.Start(start)!;
                var errors = ran.StandardError.ReadToEndAsync();
                var lines = ran.StandardOutput.ReadToEndAsync();
                if (!ran.WaitForExit(180_000))
                {
                    ran.Kill(entireProcessTree: true);
                    return (one, "VM timeout", []);
                }
                var printed = lines.Result;
                File.Delete(path);
                using var written = new StringWriter(CultureInfo.InvariantCulture);
                var result = Runner.Run(program, written, new(Steps: 2_000_000_000, Bytes: bytes, Seconds: 120), entry: one.Files[0].Path, host: ComparisonHost);
                // Half of a pair leaves both as U+FFFD: the interpreter's writer still has it.
                var wanted = System.Text.Encoding.UTF8.GetString(System.Text.Encoding.UTF8.GetBytes(written.ToString()));
                return (one, printed == wanted && ran.ExitCode == 0 && result.Error is null ? "same" : $"prints {Line(printed)} for {Line(wanted + result.Error)}{(ran.ExitCode == 0 ? "" : ", and stops: " + Line(errors.Result))}", []);
            }
            catch (Exception error) when (error is not OutOfMemoryException) { return (one, "", ["fault: " + Line(error.Message)]); }
        }

        // RILL_HIL_LINE: how much of what a program printed is shown where it is not what it should be.
        string Line(string text) => text.ReplaceLineEndings("|") is var line && line.Length > most ? line[..most] + "..." : line;
    }

    // A library is imported by its name and the file in it, and a program keeps its own in `libraries`.
    private static TypeScriptModuleResolver Finds(Case one) => (from, specifier, mode) =>
        new[] { specifier, specifier + ".ts", specifier + "/index.ts", "libraries/" + specifier }.FirstOrDefault(name => one.Files.Exists(file => file.Path == name)) is { } found ? TypeScriptModuleTarget.At(found) : TypeScriptModuleTarget.Undeclared;

    // A trap ends the program in the VM, and what is printed before it counts.
    private static bool IsSame(Outcome one) => one.Got is { } got && got == string.Concat(one.Case.Prints.Select(static line => line + "\n")) && (one.Error is null) == (one.Case.Trap is null);

    private static (int Level, string Found) LevelOf(Caldril.Hil.Program program)
    {
        var found = Bans.All.Where(ban => ban.Level is not null && program.Ops.Any(at => ban.Finds(at.Op))).ToList();
        return (found.Count == 0 ? 4 : found.Min(static ban => ban.Level!.Value) - 1, string.Join("; ", found.Select(static ban => ban.Name)));
    }

    private static Outcome Try(Case one, ImmutableArray<TypeScriptSourceFile> library)
    {
        try
        {
            // In the VM an import runs its file, also where the names are used only as types or not at all.
            var program = HilCompiler.Compile(one.Name, [.. one.Files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))], library, Finds(one), HilCompiler.Ordinary with { VerbatimModuleSyntax = true });
            var (level, found) = LevelOf(program);
            if (one.Refusals.Count > 0) return new(one, level, found, null, null);
            using var written = new StringWriter(CultureInfo.InvariantCulture);
            var result = Runner.Run(program, written, new(Steps: 2_000_000_000, Seconds: 120), entry: one.Files[0].Path, host: ComparisonHost);
            return new(one, level, found, written.ToString().ReplaceLineEndings("\n"), result.Error);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return new(one, 0, "", null, $"{error.GetType().Name}: {error.Message}");
        }
    }

    private static IEnumerable<Case> Cases(string path)
    {
        var lines = File.ReadAllLines(path);
        var starts = Enumerable.Range(0, lines.Length).Where(at => lines[at].StartsWith("//# ", StringComparison.Ordinal)).ToList();
        for (var at = 0; at < starts.Count; at++)
        {
            var one = new Case($"{Path.GetFileName(path)}:{starts[at] + 1}", [], [], [], null);
            var (file, text, trap, files) = ("main.ts", new List<string>(), (string?)null, new List<(string, string)>());
            foreach (var line in lines[(starts[at] + 1)..(at + 1 < starts.Count ? starts[at + 1] : lines.Length)])
                if (line.StartsWith("//@ ", StringComparison.Ordinal))
                {
                    files.Add((file, string.Join('\n', text)));
                    (file, text) = (line[4..].Trim(), []);
                }
                else if (line.StartsWith("//=", StringComparison.Ordinal)) one.Prints.Add(line.Length > 4 ? line[4..] : "");
                else if (line.StartsWith("//! ", StringComparison.Ordinal)) one.Refusals.Add(line[4..]);
                else if (line.StartsWith("//^ ", StringComparison.Ordinal)) trap = line[4..];
                else text.Add(line);
            files.Add((file, string.Join('\n', text)));
            yield return one with { Files = files, Trap = trap };
        }
    }

    private static Case? Whole(string directory)
    {
        var expected = Path.Combine(directory, "expected.txt");
        if (!File.Exists(expected)) return null;
        var files = Directory.EnumerateFiles(directory, "*.ts", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(directory, file)).OrderBy(static file => file != "main.ts").ThenBy(static file => file, StringComparer.Ordinal).ToList();
        return files.Count == 0 ? null : new(Path.GetFileName(directory), [.. files.Select(file => (file, File.ReadAllText(Path.Combine(directory, file))))], [.. File.ReadAllText(expected).ReplaceLineEndings("\n").TrimEnd('\n').Split('\n')], [], null);
    }
}
