using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Caldril.Backend.Emission;
using Caldril.Hosting;
using Caldril.Modules;
using Caldril.Tools.CompileTool;
using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Combine;

// Compiles and runs programs from a file, each with what Node prints for it, in one process (tests/node-programs).
internal static class NodePrograms
{
    private sealed record Sample(string Id, string Source, string Expect);

    // spec: CMP-HIL-028(5,6)
    internal static int Run(string host, string runtime, string programs, string answers, int level, int atOnce, int? order, string[] options)
    {
        if (Options(options, out var refused) is not { } command)
        {
            Console.Error.WriteLine(refused);
            return 2;
        }
        level = command.Level ?? level;
        RillRuntime.UseLibraryDirectory(Path.GetFullPath(host));
        var library = TypeScriptLevel.ReadDeclarations(Path.Combine(AppContext.BaseDirectory, "typescript"));
        var linked = TypeScriptLibrary.Load(runtime);
        var samples = JsonSerializer.Deserialize<Sample[]>(File.ReadAllText(programs), JsonSerializerOptions.Web)!;
        int repeated = 0, conflicts = 0;
        TypeScriptCompiler.LoweringRepeated += _ => Interlocked.Increment(ref repeated);
        var kept = new AsyncLocal<StrongBox<bool>>();
        TypeScriptCompiler.ConflictKept += _ => { Interlocked.Increment(ref conflicts); kept.Value!.Value = true; };
        using var output = new StreamWriter(answers);
        var timer = Stopwatch.StartNew();
        Parallel.ForEach(samples, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, sample =>
        {
            TypeScriptCompiler.DiscoveryOrder.Value = order;
            kept.Value = new(false);
            var (kind, reason, printed) = Answer(sample, library, linked, level, command);
            var line = JsonSerializer.Serialize(new { id = sample.Id, kind, reason, printed, conflict = kept.Value.Value }, JsonSerializerOptions.Web);
            lock (output) output.WriteLine(line);
        });
        Console.WriteLine($"{samples.Length} programs at level {level} in {timer.Elapsed.TotalSeconds:F0} s. {repeated} more passes, {conflicts} conflicts kept");
        return 0;
    }

    // Compiles each program with the whole runtime read first, with the files that this one reached, with those that JSON needs, and
    // with none, so that the lowering finds them by itself. Given the right files it never starts again, and what was left out changes nothing.
    internal static int ComparePlans(string host, string runtime, string programs, string differences, int level, int atOnce)
    {
        RillRuntime.UseLibraryDirectory(Path.GetFullPath(host));
        var library = TypeScriptLevel.ReadDeclarations(Path.Combine(AppContext.BaseDirectory, "typescript"));
        var linked = TypeScriptLibrary.Load(runtime);
        var samples = JsonSerializer.Deserialize<Sample[]>(File.ReadAllText(programs), JsonSerializerOptions.Web)!;
        ConcurrentDictionary<string, int> counts = [], again = [], sets = [];
        var mode = new AsyncLocal<string>();
        TypeScriptCompiler.PlannedAgain += (_, file, by) => again.AddOrUpdate($"{mode.Value}: {file} for {by?.Kind} {by?.Name} {(by?.Target as Caldril.Hil.Target.Library)?.Name}", 1, static (_, n) => n + 1);
        TypeScriptCompiler.LoweringTimed += (_, one) => counts.AddOrUpdate($"{mode.Value}: microseconds of lowering", (int)one.Whole.TotalMicroseconds, (_, n) => n + (int)one.Whole.TotalMicroseconds);
        using var output = new StreamWriter(differences);
        Parallel.ForEach(samples, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, sample =>
        {
            var all = Compile("all", new(null));
            var recorded = Compile("recorded", new(all.Plan.Reached));
            var guessed = Compile("guessed", new(TypeScriptCompiler.RuntimeOfJson));
            var found = Compile("found", new([]));
            sets.AddOrUpdate(string.Join(' ', all.Plan.Reached.Order(StringComparer.Ordinal).Select(static file => Path.GetFileNameWithoutExtension(file))), 1, static (_, n) => n + 1);
            Count($"refused {all.Image == null}");
            foreach (var file in all.Plan.Reached) Count("reached " + file);
            foreach (var file in all.Plan.Types.Except(all.Plan.Reached)) Count("only a type of " + file);
            foreach (var (name, one) in new[] { ("recorded", recorded), ("guessed", guessed), ("found", found) })
            {
                if (!one.Plan.Reached.SetEquals(all.Plan.Reached)) Differs(name, "files", string.Join(' ', all.Plan.Reached.Order()) + " | " + string.Join(' ', one.Plan.Reached.Order()));
                if (one.Messages != all.Messages) Differs(name, "messages", all.Messages + " | " + one.Messages);
                else if (!(one.Image ?? []).AsSpan().SequenceEqual(all.Image ?? []))
                {
                    var (before, after) = (new Machine().Run(all.Image!, smallHeap: false), new Machine().Run(one.Image!, smallHeap: false));
                    Differs(name, before == after ? "bytes, the same answer" : "answer", $"{all.Image!.Length} {one.Image!.Length} {before} | {after}");
                }
            }

            (RuntimePlan Plan, string Messages, byte[]? Image) Compile(string name, RuntimePlan plan)
            {
                mode.Value = name;
                TypeScriptCompiler.RuntimePlan.Value = plan;
                var built = TypeScriptCompiler.CompileHil(new TypeScriptProject("Program", [new("main.ts", sample.Source)], "main.ts", []) { RuntimeLibrary = linked }, level, library, CancellationToken.None);
                return (plan, string.Join("\n", built.Diagnostics.Items.Select(static error => error.Message)), built.Image is { } image ? ModuleContentDigest.Serialize(image) : null);
            }

            void Differs(string name, string what, string detail)
            {
                Count($"{name} differs: {what}");
                var line = JsonSerializer.Serialize(new { id = sample.Id, name, what, detail }, JsonSerializerOptions.Web);
                lock (output) output.WriteLine(line);
            }
        });
        foreach (var (what, n) in counts.OrderBy(static one => one.Key, StringComparer.Ordinal)) Console.WriteLine($"{n,12} {what}");
        Console.WriteLine($"{sets.Count,12} sets of files");
        foreach (var (what, n) in sets.OrderByDescending(static one => one.Value)) Console.WriteLine($"{n,12} {(what.Length == 0 ? "none" : what)}");
        foreach (var (what, n) in again.OrderByDescending(static one => one.Value).Take(40)) Console.WriteLine($"{n,12} started again, {what}");
        return 0;

        void Count(string what) => counts.AddOrUpdate(what, 1, static (_, n) => n + 1);
    }

    // The options of caldril-compile as it reads them itself, without those that name files: each program is one source in memory.
    private static CompileCommand? Options(string[] options, out string? refused)
    {
        string[] apply = ["--level", "--called-only", "--rewrite-hil", "--names", "--debug", "--allocation-limit", "--error-limit"];
        refused = options.FirstOrDefault(option => option.StartsWith('-') && !apply.Contains(option)) is { } other
            ? $"{other} does not apply to generated programs. These do: {string.Join(", ", apply)}." : null;
        if (refused is not null) return null;
        var read = CompileToolCommandLine.Parse(["compile", "main.ts", .. options], Environment.CurrentDirectory);
        refused = read.Error;
        return read.Command as CompileCommand;
    }

    private static Observation Answer(Sample sample, ImmutableArray<TypeScriptSourceFile> library, TypeScriptLibrary runtime, int level, CompileCommand command)
    {
        try
        {
            var built = TypeScriptCompiler.CompileHil(new TypeScriptProject("Program", [new("main.ts", sample.Source)], "main.ts", [])
            {
                RuntimeLibrary = runtime,
                DiagnosticErrorLimit = Math.Min(command.Request.Options.DiagnosticErrorLimit, TypeScriptCompiler.MaximumDiagnosticErrorLimit),
                AllocationLimit = command.AllocationLimit ?? TypeScriptCompiler.DefaultAllocationLimit,
                Debug = command.Debug, ReleaseNames = command.ReleaseNames, CalledOnly = command.CalledOnly, RewriteHil = command.RewriteHil,
            }, level, library, CancellationToken.None);
            if (!built.Succeeded || built.Image is not { } image)
                return new("refused", string.Join("\n", built.Diagnostics.Items.Select(static error => error.Message)));
            var ran = new Machine().Run(ModuleContentDigest.Serialize(image), smallHeap: false);
            if (ran.Kind != "returned") return ran;
            var lines = ran.Printed.ReplaceLineEndings("\n").TrimEnd('\n');
            return new("[" + lines.Replace("\n", ",", StringComparison.Ordinal) + "]" == sample.Expect ? "same" : "different", "", lines);
        }
        catch (Caldril.Core.CompilerInvariantException error) { return new("compiler", error.Message); }
        catch (RillException error) { return new("trap", "VM load or entry", error.Message); }
    }
}
