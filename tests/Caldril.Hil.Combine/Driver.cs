using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Caldril.Hosting;

namespace Caldril.Hil.Combine;

internal static class Driver
{
    // spec: CMP-HIL-028(8)
    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var given = Array.IndexOf(args, "--with");
        var options = given < 0 ? [] : args[(given + 1)..];
        if (given >= 0) args = args[..given];
        if (args is ["--show", var number])
        {
            foreach (var file in Sample.From(int.Parse(number, CultureInfo.InvariantCulture)).Sources())
                Console.WriteLine($"// {file.Path}\n{file.Text}");
            return 0;
        }
        if (args is [var vm, var std, "--node", var programs, var answers, var at, var many, .. var order] && order.Length < 2)
            return NodePrograms.Run(vm, std, programs, answers, int.Parse(at, CultureInfo.InvariantCulture), int.Parse(many, CultureInfo.InvariantCulture),
                order is [var seed] ? int.Parse(seed, CultureInfo.InvariantCulture) : null, options);
        if (args is [var machine, var object_, "--plans", var compared, var differences, var depth, var threads])
            return NodePrograms.ComparePlans(machine, object_, compared, differences, int.Parse(depth, CultureInfo.InvariantCulture), int.Parse(threads, CultureInfo.InvariantCulture));
        var replay = args is [_, _, "--replay", _];
        if (replay) args = [args[0], args[1], "0", "0", args[3]];
        if (args is not [var host, var runtime, var first, var count, var directory, ..] || args.Length > 7)
        {
            Console.Error.WriteLine("Usage: combine HOST_DIRECTORY RUNTIME FIRST COUNT OUTPUT [SECONDS [BATCH]] or HOST_DIRECTORY RUNTIME --replay OUTPUT or HOST_DIRECTORY RUNTIME --node PROGRAMS ANSWERS LEVEL AT_ONCE [ORDER] [--with COMPILER_OPTIONS] or HOST_DIRECTORY RUNTIME --plans PROGRAMS DIFFERENCES LEVEL AT_ONCE or --show SEED");
            return 2;
        }
        int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
        var start = Number(first);
        var saved = replay ? File.ReadLines(Path.Combine(AppContext.BaseDirectory, "replay.txt")).Select(Number).ToArray() : null;
        var stop = saved?.Length ?? checked(start + Number(count));
        var seconds = args.Length >= 6 ? Number(args[5]) : int.MaxValue;
        var batch = args.Length >= 7 ? Number(args[6]) : 128;
        ArgumentOutOfRangeException.ThrowIfLessThan(batch, 1);
        Directory.CreateDirectory(directory);
        RillRuntime.UseLibraryDirectory(Path.GetFullPath(host));
        var compare = new Compare(runtime);
        var timer = Stopwatch.StartNew();
        var totals = new Dictionary<(int Level, string Kind, string Reason), int>();
        var next = start;
        using var log = new StreamWriter(Path.Combine(directory, "runs.tsv"));
        log.WriteLine("Seed\tComponents\tLevel\tResult\tReason");
        while (next < stop && timer.Elapsed.TotalSeconds < seconds)
        {
            var samples = Enumerable.Range(next, Math.Min(batch, stop - next)).Select(i => Sample.From(saved?[i] ?? i)).ToArray();
            foreach (var (sample, result) in compare.Batch(samples))
            {
                Record(sample, result.Two, 2);
                Record(sample, result.Four, 4);
                if (result.Two.Differs || result.Four.Differs)
                {
                    var level = result.Four.Differs ? 4 : 2;
                    var (small, reduced) = Reduce.Smallest(compare, sample, level, result.At(level));
                    Save(directory, small, reduced, result);
                }
                else if (result.Two.Kind != "match" || result.Four.Kind != "match")
                    Save(directory, sample, result);
                next++;
                if (timer.Elapsed.TotalSeconds >= seconds) break;
            }
            log.Flush();
            if (!replay) Console.WriteLine($"Next seed {next} after {timer.Elapsed.TotalSeconds:F1}s");
        }
        foreach (var ((level, kind, reason), n) in totals.OrderBy(p => p.Key.Level).ThenByDescending(p => p.Value))
            Console.WriteLine($"{level}\t{n}\t{kind}\t{reason}");
        var range = replay ? "Replay" : $"{start}..{next - 1}";
        Console.WriteLine($"{range}  {next - start} programs in {timer.Elapsed.TotalSeconds:F1}s");
        return 0;

        void Record(Sample sample, Observation run, int level)
        {
            var reason = run.Reason.ReplaceLineEndings(" ").Replace('\t', ' ');
            log.WriteLine($"{sample.Seed}\t{sample.Label}\t{level}\t{run.Kind}\t{reason}");
            foreach (var item in run.Kind == "ban" ? reason.Split(',') : [reason])
            {
                var key = (level, run.Kind, item);
                totals[key] = totals.GetValueOrDefault(key) + 1;
            }
        }
    }

    private static void Save(string directory, Sample sample, Comparison result, Comparison? original = null)
    {
        var path = Path.Combine(directory, sample.Seed.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(path);
        if (original != null)
            File.WriteAllText(Path.Combine(path, "original.json"), JsonSerializer.Serialize(original));
        foreach (var file in sample.Sources()) File.WriteAllText(Path.Combine(path, file.Path), file.Text + "\n");
        File.WriteAllText(Path.Combine(path, "result.json"), JsonSerializer.Serialize(result));
    }
}
