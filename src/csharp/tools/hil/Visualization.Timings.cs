using System.Runtime;
using System.Collections.Immutable;
using System.Diagnostics;
using Caldril.Core;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.Hil;

// Where the time of a compilation goes once the process is warm, and how often its lowering starts again.
internal static partial class Visualization
{
    private static readonly (int From, int To)[] Settled = [(0, 5), (5, 15), (15, 30), (30, 60), (60, 100), (100, 200), (200, 400)];

    internal static int Timings(IReadOnlyList<string> given, IReadOnlyList<string> references, ImmutableArray<TypeScriptSourceFile> declarations,
        string? runtime, int level, int times, bool calledOnly, string planned)
    {
        runtime ??= RuntimePath();
        if (!File.Exists(runtime)) throw new InvalidDataException("Supply Caldril.TypeScript.Runtime.rhil with --runtime.");
        List<(string Name, Func<TypeScriptCompilation> Compile)> programs = [];
        foreach (var path in given.Select(Path.GetFullPath).SelectMany(static IEnumerable<string> (path) => Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*.rproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal) : [path]))
            try
            {
                var linked = new References(TypeScriptLibrary.Load(runtime), declarations, level);
                foreach (var reference in references) linked.Add(reference);
                var project = linked.Project(path) with { CalledOnly = calledOnly };
                if (project.MainFile != null) programs.Add((Path.GetFileNameWithoutExtension(path), () => TypeScriptCompiler.CompileHil(project, level, declarations, default)));
            }
            catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException) { Console.Error.WriteLine($"{path}: {error.Message.Split('\n')[0]}"); }
        List<LoweringTimes> passes = [];
        var kept = 0;
        string[] parts = ["link", "check", "build", "refuse", "lower", "check ir", "async", "write", "code", "tables", "image", "finish", "verify"];
        List<(string Part, long At, long Bytes)> started = [];
        CompilationParts.Started += part => started.Add((part, Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread()));
        List<string> byPart = [], memory = [], settling = [];
        TypeScriptCompiler.LoweringTimed += (_, one) => passes.Add(one);
        TypeScriptCompiler.ConflictKept += _ => kept++;
        // The first ones pay for starting up.
        List<(string Part, long At, long Bytes)> firstParts = [];
        foreach (var (name, compile) in programs)
        {
            List<string> early = [];
            for (var i = 0; i < 10; i++)
            {
                if (i == 1) firstParts = [.. started];
                var (waited, all, methods) = (JitInfo.GetCompilationTime(true), JitInfo.GetCompilationTime(), JitInfo.GetCompiledMethodCount());
                var from = Stopwatch.GetTimestamp();
                compile();
                early.Add($"{i + 1,4}{Stopwatch.GetElapsedTime(from).TotalMilliseconds,9:F0}{(JitInfo.GetCompilationTime(true) - waited).TotalMilliseconds,11:F0}{(JitInfo.GetCompilationTime() - all).TotalMilliseconds,11:F0}{JitInfo.GetCompiledMethodCount() - methods,9}");
            }
            // The JIT's time on this thread is part of the compilation. The rest goes on beside it.
            Console.WriteLine($"{name}\n   #       ms  JIT waited    JIT all  methods");
            foreach (var line in early) Console.WriteLine(line);
            Console.WriteLine($"{"",-28}{string.Join(", ", firstParts.Zip(firstParts.Skip(1)).Select(static pair => $"{pair.First.Part} {Stopwatch.GetElapsedTime(pair.First.At, pair.Second.At).TotalMilliseconds:F0}"))}");
        }
        if (planned == "recorded")
            programs = [.. programs.Select(one =>
            {
                var all = TypeScriptCompiler.RuntimePlan.Value = new(null);
                one.Compile();
                return (one.Name, (Func<TypeScriptCompilation>)(() =>
                {
                    TypeScriptCompiler.RuntimePlan.Value = new(all.Reached);
                    return one.Compile();
                }));
            })];
        else if (planned == "json") TypeScriptCompiler.RuntimePlan.Value = new(TypeScriptCompiler.RuntimeOfJson);
        else if (planned == "all") TypeScriptCompiler.RuntimePlan.Value = new(null);
        Console.WriteLine($"{"milliseconds",-28}{"all",8}{"lowering",10}{"plan",8}{"bodies",8}{"complete",10}{"rest",8}{"passes",8}{"rounds",8}{"functions",11}{"lowered",9}{"kept",6}");
        foreach (var (name, compile) in programs)
        {
            List<(double All, LoweringTimes[] Passes)> runs = [];
            var spent = parts.ToDictionary(static part => part, static _ => new List<double>());
            var taken = parts.ToDictionary(static part => part, static _ => 0L);
            var bytes = 0.0;
            GC.Collect();
            var (paused, zero, one, two) = (GC.GetTotalPauseDuration(), GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
            (kept, var made) = (0, default(TypeScriptCompilation));
            for (var i = 0; i < times; i++)
            {
                passes.Clear();
                started.Clear();
                var from = Stopwatch.GetTimestamp();
                made = compile();
                if (made.Image is { } finished)
                {
                    var serial = Stopwatch.GetTimestamp();
                    Caldril.Modules.ModuleContentDigest.Serialize(finished);
                    bytes += Stopwatch.GetElapsedTime(serial).TotalMilliseconds;
                }
                for (var at = 1; at < started.Count; at++) taken[started[at - 1].Part] += started[at].Bytes - started[at - 1].Bytes;
                for (var at = 1; at < started.Count; at++)
                    spent[started[at - 1].Part].Add(Stopwatch.GetElapsedTime(started[at - 1].At, started[at].At).TotalMilliseconds);
                runs.Add((Stopwatch.GetElapsedTime(from).TotalMilliseconds, [.. passes]));
            }
            if (made!.Image == null)
            {
                Console.WriteLine($"{name,-28}refused");
                continue;
            }
            double Median(Func<(double All, LoweringTimes[] Passes), double> of) => runs.Select(of).Order().ElementAt(runs.Count / 2);
            double Part(Func<LoweringTimes, TimeSpan> of) => Median(run => run.Passes.Sum(one => of(one).TotalMilliseconds));
            var last = runs[^1].Passes;
            Console.WriteLine($"{name,-28}{Median(static run => run.All),8:F1}{Part(static one => one.Whole),10:F1}{Part(static one => one.Plan),8:F1}{Part(static one => one.Bodies),8:F1}{Part(static one => one.Complete),10:F1}" +
                $"{Part(static one => one.Whole - one.Plan - one.Bodies - one.Complete),8:F1}{last.Length,8}{last.Sum(static one => one.Rounds),8}{last[^1].Functions,11}{last[^1].Lowered,9}{kept / times,6}");
            memory.Add($"{name,-28}{string.Concat(parts.Select(part => $"{taken[part] / 1048576.0 / times,9:F2}"))}   pauses {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds / times:F1} ms in {(GC.CollectionCount(0) - zero) / (double)times:F2} collections a compile ({GC.CollectionCount(1) - one} and {GC.CollectionCount(2) - two} older in all); to bytes {bytes / times:F1} ms");
            // .NET keeps optimising a process for a while, so the first hundred are not like the last.
            settling.Add($"{name,-28}{string.Concat(Settled.Where(at => at.To <= times).Select(at => $"{runs[at.From..at.To].Select(static run => run.All).Order().ElementAt((at.To - at.From) / 2),10:F1}"))}");
            Console.WriteLine($"{name,-28}then {string.Join(' ', runs.Take(9).Select(static run => $"{run.All:F0}"))}");
            byPart.Add($"{name,-28}{string.Concat(parts.Select(part => $"{spent[part].Sum() / times,9:F1}"))}");
        }
        Console.WriteLine($"\n{"milliseconds",-28}{string.Concat(parts.Select(static part => $"{part,9}"))}");
        foreach (var line in byPart) Console.WriteLine(line);
        Console.WriteLine($"\n{"median of compiles",-28}{string.Concat(Settled.Where(at => at.To <= times).Select(static at => $"{$"{at.From + 1}-{at.To}",10}"))}");
        foreach (var line in settling) Console.WriteLine(line);
        Console.WriteLine("\nmegabytes allocated");
        foreach (var line in memory) Console.WriteLine(line);
        return 0;
    }
}
