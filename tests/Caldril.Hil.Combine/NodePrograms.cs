using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using Caldril.Backend.Emission;
using Caldril.Hosting;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Combine;

// Compiles and runs programs from a file, each with what Node prints for it, in one process (tests/node-programs).
internal static class NodePrograms
{
    private sealed record Sample(string Id, string Source, string Expect);

    // spec: CMP-HIL-028(5,6)
    internal static int Run(string host, string runtime, string programs, string answers, int level, int atOnce, int? order)
    {
        RillRuntime.UseLibraryDirectory(Path.GetFullPath(host));
        var library = TypeScriptLevel.ReadDeclarations(Path.Combine(AppContext.BaseDirectory, "typescript"));
        var linked = TypeScriptLibrary.Load(runtime);
        var samples = JsonSerializer.Deserialize<Sample[]>(File.ReadAllText(programs), JsonSerializerOptions.Web)!;
        int repeated = 0, conflicts = 0;
        TypeScriptCompiler.LoweringRepeated += _ => Interlocked.Increment(ref repeated);
        TypeScriptCompiler.ConflictKept += name => Interlocked.Increment(ref conflicts);
        using var output = new StreamWriter(answers);
        var timer = Stopwatch.StartNew();
        Parallel.ForEach(samples, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, sample =>
        {
            TypeScriptCompiler.DiscoveryOrder.Value = order;
            var (kind, reason, printed) = Answer(sample, library, linked, level);
            var line = JsonSerializer.Serialize(new { id = sample.Id, kind, reason, printed }, JsonSerializerOptions.Web);
            lock (output) output.WriteLine(line);
        });
        Console.WriteLine($"{samples.Length} programs at level {level} in {timer.Elapsed.TotalSeconds:F0} s. {repeated} more passes, {conflicts} conflicts kept");
        return 0;
    }

    private static Observation Answer(Sample sample, ImmutableArray<TypeScriptSourceFile> library, TypeScriptLibrary runtime, int level)
    {
        try
        {
            var built = TypeScriptCompiler.CompileHil(new TypeScriptProject("Program", [new("main.ts", sample.Source)], "main.ts", []) { RuntimeLibrary = runtime }, level, library, CancellationToken.None);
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
