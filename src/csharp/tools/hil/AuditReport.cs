using System.Collections.Immutable;
using System.Text.Json;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.Hil;

// Each command answers 0 for a pass, 1 for a finding and 2 where it could not
// look. 3 is for a recording that stops early: nothing was found in it, which
// says nothing of the rest.
// spec: CMP-HIL-005(3,4)
internal static class AuditReport
{
    internal sealed record Settings(IReadOnlyList<string> References, ImmutableArray<TypeScriptSourceFile> Library, string? Runtime,
        int Level, Visualization.Observation? Observation);
    internal sealed record Entry(string Program, int Passes, string? Refused, string[] Findings, string? Limits, int Needless = 0, int Unsure = 0);

    internal static int Check(string path, Settings settings)
    {
        Recording recording;
        IReadOnlyList<Recording.Use>? uses;
        IReadOnlyList<Recording.Needless> needless;
        try
        {
            if (Recording.Is(path)) (uses, needless) = ((recording = Recording.Load(path)).Uses, recording.Unneeded);
            else
            {
                if (!File.Exists(path)) throw new InvalidDataException($"No such file: {path}");
                var made = Examine(path, settings, settings.Observation is { } one ? [one] : null);
                if (made.Refused != null) throw new InvalidDataException($"{path}: not compiled at level {settings.Level}: {made.Refused}");
                (uses, needless) = (made.Uses, made.Needless);
                recording = made.Runs.Count > 0 ? made.Runs[0] : new() { Name = Path.GetFileName(path) };
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
        if (uses == null && !recording.HasMachine)
        {
            Console.Error.WriteLine($"{path} has neither compiled checks nor an execution.");
            return 2;
        }
        var problems = recording.Problems();
        foreach (var use in uses ?? []) Console.WriteLine($"  {use}");
        foreach (var one in needless) Console.WriteLine($"  {one}");
        foreach (var problem in problems.Take(20)) Console.WriteLine($"  {problem}");
        if (problems.Count > 20) Console.WriteLine($"  and {problems.Count - 20} more");
        Console.WriteLine(uses == null ? "Checks are not known" : $"{uses.Count} uses without a check, {needless.Count(one => one.Certain)} checks for nothing");
        if (recording.HasMachine) Console.WriteLine($"{recording.Functions.Count(one => one.Error == null)} of {recording.Functions.Count} functions verified");
        if (recording.Execution is { } run) Console.WriteLine($"{run.Events.Length} instructions checked, outcome: {run.Outcome}");
        return Verdict(uses is { Count: > 0 } || needless.Any(one => one.Certain) || problems.Count > 0, "problems", recording.Execution?.Events.Length ?? 0, recording.Limits());
    }

    internal static int Diff(string left, string right, bool behaviour, IReadOnlyList<string> ignored)
    {
        Comparison.Result result;
        try
        {
            var (a, b) = (Recording.Load(left), Recording.Load(right));
            result = behaviour ? Comparison.Behaviour(a, b, ignored.Contains("checks")) : Comparison.Exact(a, b, ignored.Contains("gc"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
        if (!behaviour)
        {
            Console.WriteLine($"{result.Compared} instructions compared");
            Console.WriteLine($"{result.Allocations} allocations matched");
            if (ignored.Contains("gc")) Console.WriteLine($"{result.Excluded} collections left out");
        }
        Console.WriteLine($"{result.Differences.Count} differences");
        foreach (var one in result.Differences) Console.WriteLine($"  {Text(one)}");
        return Verdict(result.Differences.Count > 0, "differences", result.Compared, result.Limits);
    }

    private static string Text(Comparison.Difference one) => $"{one.What}\n    {one.Left}\n    {one.Right}";

    private static int Verdict(bool found, string what, int instructions, string? limits)
    {
        Console.WriteLine(Verdict(found, what, instructions, limits, out var code));
        return code;
    }

    internal static string Verdict(bool found, string what, int instructions, string? limits, out int code)
    {
        code = found ? 1 : limits == null ? 0 : 3;
        return found ? "FAIL" : limits == null ? "PASS" : $"INCOMPLETE: no {what} in the first {instructions} instructions. {limits}.";
    }

    internal static int Batch(IReadOnlyList<string> given, Settings settings, int atOnce, string? json, string? known)
    {
        // Named from the directory that was given, so that two checkouts can be compared.
        var programs = new List<(string Path, string Name)>();
        foreach (var path in given.Select(Path.GetFullPath))
            if (File.Exists(path)) programs.Add((path, Path.GetFileName(path)));
            else if (Directory.Exists(path)) programs.AddRange(Programs(path).Select(one => (one, Path.GetRelativePath(path, one).Replace('\\', '/'))));
            else
            {
                Console.Error.WriteLine($"No such file or directory: {path}");
                return 2;
            }
        Dictionary<string, Entry> before = new(StringComparer.Ordinal);
        try
        {
            if (known != null)
                foreach (var one in JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(known), JsonSerializerOptions.Web)!) before[one.Program] = one;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"Cannot read {known}. {error.Message}");
            return 2;
        }
        // Collecting often must not change what a program does.
        Visualization.Observation[]? observations = settings.Observation is not { } asked ? null
            : asked.GcEvery == 0 ? [asked] : [asked with { GcEvery = 0 }, asked];
        var entries = new Entry[programs.Count];
        Parallel.For(0, programs.Count, new() { MaxDegreeOfParallelism = atOnce }, i =>
        {
            var made = Examine(programs[i].Path, settings, observations);
            var findings = made.Uses.Select(use => use.ToString()).Concat(made.Needless.Where(one => one.Certain).Select(one => one.ToString())).ToList();
            foreach (var run in made.Runs) findings.AddRange(run.Problems().Take(20));
            if (made.Runs is [{ Execution: not null } often, { Execution: not null } seldom])
                findings.AddRange(Comparison.Exact(often, seldom, true).Differences.Select(one => "With more collections: " + Text(one)));
            entries[i] = new(programs[i].Name, made.Passes, made.Refused, [.. findings.Distinct()], made.Runs.Select(run => run.Limits()).FirstOrDefault(one => one != null),
                made.Needless.Count(one => one.Certain), made.Needless.Count(one => !one.Certain));
        });

        int found = 0, refused = 0, old = 0;
        foreach (var entry in entries)
        {
            var was = before.GetValueOrDefault(entry.Program);
            var added = entry.Findings.Except(was?.Findings ?? []).ToArray();
            found += added.Length;
            old += entry.Findings.Length - added.Length;
            if (added.Length > 0) Console.WriteLine(entry.Program);
            foreach (var one in added) Console.WriteLine($"  {one}");
            if (entry.Refused != null && (was == null || was.Refused == null))
            {
                // One that compiled before is a finding of its own.
                if (was != null) refused++;
                (was != null ? Console.Out : Console.Error).WriteLine($"{entry.Program}: not compiled at level {settings.Level}: {entry.Refused}");
            }
            if (entry.Passes > Math.Max(1, was?.Passes ?? 1)) Console.WriteLine($"{entry.Program}: lowered in {entry.Passes} passes");
        }
        // These are no findings, and no passes.
        foreach (var entry in entries)
            if (entry.Limits != null && entry.Findings.Length == 0) Console.WriteLine($"{entry.Program}: INCOMPLETE. {entry.Limits}.");
        if (json != null) File.WriteAllText(json, JsonSerializer.Serialize(entries, JsonSerializerOptions.Web));
        int compiled = entries.Count(one => one.Refused == null), part = entries.Count(one => one.Limits != null);
        Console.WriteLine($"{compiled} programs examined at level {settings.Level}, {entries.Length - compiled} not compiled" +
            (observations == null ? "" : $", {part} incomplete"));
        Console.WriteLine($"{entries.Sum(one => one.Needless)} checks for nothing in {entries.Count(one => one.Needless > 0)} programs, {entries.Sum(one => one.Unsure)} that cannot be told");
        Console.WriteLine(known == null ? $"{found} findings" : $"{found} new findings, {old} known, {refused} that compiled before");
        return compiled == 0 ? 2 : found + refused > 0 ? 1 : 0;
    }

    private static Visualization.Examined Examine(string path, Settings settings, IReadOnlyList<Visualization.Observation>? observations) =>
        Visualization.Examine(path, settings.References, settings.Library, settings.Runtime, settings.Level,
            path.EndsWith(".rproj", StringComparison.OrdinalIgnoreCase) ? null
                : new ProjectSources(Path.GetDirectoryName(Path.GetFullPath(path))!, [], [Path.GetFullPath(path)]), observations);

    private static IEnumerable<string> Programs(string directory)
    {
        var projects = Directory.EnumerateFiles(directory, "*.rproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        return projects.Count > 0 ? projects : Directory.EnumerateFiles(directory, "*.ts", SearchOption.AllDirectories)
            .Where(file => !ProjectSources.IsDeclaration(file)).Order(StringComparer.Ordinal);
    }
}
