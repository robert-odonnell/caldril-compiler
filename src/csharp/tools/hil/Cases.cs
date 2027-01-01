using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Caldril.Hil;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Tools.Hil;

// The test cases of TypeScript itself: each file is a program, or several files with `// @filename:` before each.
// They use every form of the language, right and wrong, so they show what the HIL cannot say yet.
internal static partial class Cases
{
    [GeneratedRegex(@"^\s*//\s*@(?<name>\w+)\s*:\s*(?<value>[^\r\n]*?)\s*$")]
    private static partial Regex Directive();

    [GeneratedRegex(@"%\d+|'[^']*'|@\S+|\d+")]
    private static partial Regex Particular();

    [GeneratedRegex(@" at [^ ]+?:(?<line>\d+):\d+")]
    private static partial Regex Line();

    private sealed record Outcome(string Path, string Area, int Operations, List<string> Problems, int Errors);

    internal static int Run(string directory, ImmutableArray<TypeScriptSourceFile> library, int atOnce, bool lists, string? only)
    {
        var watch = Stopwatch.StartNew();
        var queue = new ConcurrentQueue<string>(Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories)
            .Where(file => (file.EndsWith(".ts", StringComparison.Ordinal) || file.EndsWith(".tsx", StringComparison.Ordinal)) && (only is null || file.Contains(only, StringComparison.Ordinal))).Order(StringComparer.Ordinal));
        var outcomes = new ConcurrentBag<Outcome>();
        var skipped = 0;
        var working = new ConcurrentDictionary<string, TimeSpan>();
        // One that does not stop when it is told to is named here.
        using var stuck = new Timer(_ =>
        {
            foreach (var (path, since) in working)
                if (watch.Elapsed - since > TimeSpan.FromSeconds(30)) Console.Error.WriteLine($"still at {Path.GetRelativePath(directory, path)} after {(watch.Elapsed - since).TotalSeconds:F0} s");
        }, null, 15000, 15000);
        // Deeply nested cases need more stack than a pool's thread has.
        Thread[] workers = [.. Enumerable.Range(0, atOnce).Select(worker => new Thread(() =>
        {
            while (queue.TryDequeue(out var path))
            {
                if (queue.Count % 1000 == 0) Console.Error.WriteLine($"{queue.Count} left, {watch.Elapsed.TotalSeconds:F0} s");
                working[path] = watch.Elapsed;
                if (Compile(directory, path, library) is { } outcome) outcomes.Add(outcome);
                else Interlocked.Increment(ref skipped);
                working.TryRemove(path, out _);
            }
        }, 256 << 20))];
        foreach (var worker in workers) worker.Start();
        foreach (var worker in workers) worker.Join();

        var all = outcomes.OrderBy(static outcome => outcome.Path, StringComparer.Ordinal).ToList();
        // What TypeScript itself refuses need not mean anything. What it takes has to be described.
        var valid = all.Where(static one => one.Errors == 0).ToList();
        Console.WriteLine($"{valid.Count(static one => one.Problems.Count == 0)} of the {valid.Count} programs that TypeScript finds nothing wrong with are described in full.\n");
        Console.WriteLine($"{all.Count} programs ({skipped} without TypeScript of their own), {all.Sum(static one => (long)one.Operations):N0} operations, {all.Count(static one => one.Problems.Count == 0)} described in full, {all.Count(static one => one.Errors > 0)} with errors of TypeScript's own, {watch.Elapsed.TotalSeconds:F0} s\n");
        Console.WriteLine("| Area | Valid | In full | With errors | In full |\n| --- | ---: | ---: | ---: | ---: |");
        foreach (var area in all.GroupBy(static one => one.Area).OrderBy(static area => area.Key, StringComparer.Ordinal))
            Console.WriteLine($"| {area.Key} | {area.Count(static one => one.Errors == 0)} | {area.Count(static one => one.Errors == 0 && one.Problems.Count == 0)} | {area.Count(static one => one.Errors > 0)} | {area.Count(static one => one.Errors > 0 && one.Problems.Count == 0)} |");
        Console.WriteLine("\n| Problem | Valid programs | With errors | First |\n| --- | ---: | ---: | --- |");
        foreach (var kind in all.SelectMany(static one => one.Problems.Select(problem => (Kind: Particular().Replace(problem, "_"), one.Path, IsValid: one.Errors == 0)).DistinctBy(static at => at.Kind)).GroupBy(static at => at.Kind).OrderByDescending(static kind => kind.Count(static at => at.IsValid)).ThenByDescending(static kind => kind.Count()))
            Console.WriteLine($"| {kind.Key.Replace("|", "\\|", StringComparison.Ordinal)} | {kind.Count(static at => at.IsValid)} | {kind.Count(static at => !at.IsValid)} | {string.Join("<br>", kind.OrderByDescending(static at => at.IsValid).Take(3).Select(static at => at.Path))} |");
        if (lists)
            foreach (var one in all.Where(static one => one.Problems.Count > 0 && one.Errors == 0))
                foreach (var problem in one.Problems)
                    Console.WriteLine($"    ! ({one.Path}:{(Line().Match(problem) is { Success: true } line ? line.Groups["line"].Value : "0")}:0): {problem}");
        return 0;
    }

    private static Outcome? Compile(string root, string path, ImmutableArray<TypeScriptSourceFile> library)
    {
        var relative = Path.GetRelativePath(root, path);
        var units = Units(Path.GetFileName(path), File.ReadAllText(path), out var options);
        if (!units.Exists(static unit => !unit.Path.EndsWith(".d.ts", StringComparison.Ordinal) && !unit.Path.EndsWith(".d.mts", StringComparison.Ordinal) && !unit.Path.EndsWith(".d.cts", StringComparison.Ordinal)))
            return null;
        List<string> problems = [];
        var (operations, errors) = (0, 0);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            var program = HilCompiler.Compile(relative, [.. units], library, options: HilCompiler.Ordinary with
            {
                ModuleDetection = "auto", Strict = !options.TryGetValue("strict", out var strict) || !strict.StartsWith("false", StringComparison.OrdinalIgnoreCase),
            }, cancellation: limit.Token);
            operations = program.Ops.Count();
            errors = program.Modules.Sum(static module => module.Errors.Count);
            foreach (var (_, op) in program.Ops)
                if (op.Kind == OpKind.Unsupported) problems.Add($"unsupported: {op.Name}");
            problems.AddRange(Verifier.Check(program).Select(static wrong => "wrong: " + wrong[(wrong.IndexOf("): ", StringComparison.Ordinal) + 3)..]));
            foreach (var module in program.Modules) Printer.Print(module);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            problems.Add("failed: more than twenty seconds");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            var at = (error.StackTrace ?? "").Split('\n').Select(static line => line.Trim()).FirstOrDefault(static line => line.Contains("Caldril.TypeScript.Frontend", StringComparison.Ordinal) || line.Contains("Caldril.Hil", StringComparison.Ordinal)) ?? "";
            problems.Add($"failed: {error.GetType().Name} {(error is InvalidOperationException or ArgumentException ? error.Message : "")} {at.Split(" in ")[0]}");
        }
        var parts = relative.Split('/');
        return new(relative, parts.Length > 2 ? $"{parts[0]}/{parts[1]}" : parts[0], operations, problems, errors);
    }

    internal static List<TypeScriptSourceFile> Units(string name, string text, out Dictionary<string, string> options)
    {
        options = new(StringComparer.OrdinalIgnoreCase);
        List<TypeScriptSourceFile> units = [];
        var lines = new List<string>();
        void Finish()
        {
            var path = string.Join('/', name.Replace('\\', '/').Split('/').Where(static part => part is not ("" or "." or "..")));
            if ((path.EndsWith("ts", StringComparison.Ordinal) || path.EndsWith(".tsx", StringComparison.Ordinal)) && Path.GetExtension(path) is ".ts" or ".tsx" or ".mts" or ".cts" && !path.Contains(':', StringComparison.Ordinal) && !units.Exists(unit => unit.Path == path))
                units.Add(new(path, string.Join('\n', lines)));
            lines.Clear();
        }
        var isFirst = true;
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (Directive().Match(line) is { Success: true } directive)
            {
                if (directive.Groups["name"].Value.Equals("filename", StringComparison.OrdinalIgnoreCase))
                {
                    if (!isFirst || lines.Exists(static written => written.Trim().Length > 0)) Finish();
                    (name, isFirst) = (directive.Groups["value"].Value, false);
                    lines.Clear();
                    continue;
                }
                options[directive.Groups["name"].Value] = directive.Groups["value"].Value;
            }
            lines.Add(line);
        }
        Finish();
        return units;
    }
}
