using System.Collections.Immutable;
using System.Diagnostics;
using Caldril.Core;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.Hil;

// Where the time of a compilation goes once the process is warm, and how often its lowering starts again.
internal static partial class Visualization
{
    internal static int Timings(IReadOnlyList<string> given, IReadOnlyList<string> references, ImmutableArray<TypeScriptSourceFile> declarations,
        string? runtime, int level, int times, bool calledOnly)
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
        TypeScriptCompiler.LoweringTimed += (_, one) => passes.Add(one);
        TypeScriptCompiler.ConflictKept += _ => kept++;
        // The first ones pay for starting up.
        foreach (var (_, compile) in programs) compile();
        Console.WriteLine($"{"milliseconds",-28}{"all",8}{"lowering",10}{"plan",8}{"bodies",8}{"complete",10}{"rest",8}{"passes",8}{"rounds",8}{"functions",11}{"lowered",9}{"kept",6}");
        foreach (var (name, compile) in programs)
        {
            List<(double All, LoweringTimes[] Passes)> runs = [];
            (kept, var made) = (0, default(TypeScriptCompilation));
            for (var i = 0; i < times; i++)
            {
                passes.Clear();
                var from = Stopwatch.GetTimestamp();
                made = compile();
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
        }
        return 0;
    }
}
