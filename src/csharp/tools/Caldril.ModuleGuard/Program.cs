using System.Text.Json;
using System.Text.Json.Nodes;
using Caldril.Modules;

namespace Caldril.ModuleGuard;

// The command-line entry point for inspecting or comparing RMOD projections.
internal static class Program
{
    private const string Usage = """
        Usage:
          project <module.rmod>
              Print the module's index-free contract projection.
          compare <before> <after> [--json <file>] [--debug] [--all-differences]
              Compare contract projections: two modules, two observation directories (paired by
              case and module), or two directories of modules (paired by relative path). With
              --debug, also compare each pair's debug information: which functions have debug
              spans, and the stored source names the spans name.
              With --all-differences, report every differing field of each pair.
        """;

    internal static int Main(string[] args)
    {
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        try
        {
            return args switch
            {
                ["project", var module] => Project(module),
                ["compare", var before, var after, .. var rest] => Compare(before, after,
                    Option([.. rest.Where(static item => item is not ("--debug" or "--all-differences"))], "--json"),
                    rest.Contains("--debug"), rest.Contains("--all-differences")),
                _ => throw new ArgumentException(Usage),
            };
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or
            InvalidOperationException or KeyNotFoundException or JsonException or FormatException or
            UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine("module guard: " + error.Message);
            return 2;
        }
    }

    private static int Project(string module)
    {
        Console.Out.Write(ContractProjection.Render(ContractProjection.Project(ModuleReader.Read(File.ReadAllBytes(module)))));
        return 0;
    }

    private static string? Option(string[] rest, string name)
    {
        string? value = null;
        for (var i = 0; i < rest.Length; i += 2)
        {
            if (i + 1 >= rest.Length || rest[i] != name)
                throw new ArgumentException($"Unexpected argument '{rest[i]}'.{Environment.NewLine}{Usage}");
            value = rest[i + 1];
        }
        return value;
    }

    private static int Compare(string before, string after, string? json, bool debug, bool allDifferences)
    {
        var pairs = new List<(string Name, string? Before, string? After)>();
        if (File.Exists(before) && File.Exists(after)) pairs.Add((Path.GetFileName(after), before, after));
        else if (Directory.Exists(before) && Directory.Exists(after)) pairs.AddRange(Pairs(before, after));
        else throw new ArgumentException("compare takes two modules or two directories.");
        var differences = 0;
        var results = new JsonArray();
        foreach (var (name, left, right) in pairs)
        {
            var findings = ComparePair(left, right, debug);
            var countBefore = results.Count;
            foreach (var (observable, difference) in allDifferences ? findings : findings.Take(1))
            {
                Console.Out.WriteLine($"DIFFERENT {name}: {difference}");
                results.Add(new JsonObject
                {
                    ["name"] = name, ["observable"] = observable, ["path"] = difference.Path, ["before"] = difference.Before, ["after"] = difference.After,
                    ["beforeModule"] = left, ["afterModule"] = right,
                });
            }
            if (results.Count != countBefore) differences++;
        }
        Console.Out.WriteLine($"Compared {pairs.Count} contract projections: {pairs.Count - differences} equal, {differences} different.");
        if (json is not null)
            File.WriteAllText(json, ContractProjection.Render(new JsonObject { ["compared"] = pairs.Count, ["differences"] = results }));
        return differences == 0 ? 0 : 1;
    }

    private static IEnumerable<(string Observable, JsonDifference Difference)> ComparePair(string? left, string? right, bool debug)
    {
        if (left is null || right is null)
        {
            yield return ("contract projection", new("$", left is null ? JsonDifference.Absent : "present",
                right is null ? JsonDifference.Absent : "present"));
            yield break;
        }
        foreach (var difference in JsonDifference.All(Projection(left), Projection(right)))
            yield return ("contract projection", difference);
        if (debug)
            foreach (var difference in JsonDifference.All(DebugView(left), DebugView(right)))
                yield return ("debug information", difference);
    }

    private static JsonObject Projection(string path) => ContractProjection.Project(ModuleReader.Read(File.ReadAllBytes(path)));

    private static JsonObject DebugView(string path) => DebugInformation.Project(ModuleReader.Read(File.ReadAllBytes(path)));

    // Observation directories pair first by identical bytes, so that a shared module labelled
    // with whichever test built it first still pairs; the rest pair by case and module identity,
    // the images of one module in one case by equal projection first, as a bag. Other
    // directories pair their modules by relative path.
    private static IEnumerable<(string, string?, string?)> Pairs(string before, string after)
    {
        if (!Inventory.IsObservation(before) || !Inventory.IsObservation(after))
        {
            static Dictionary<string, string> Modules(string root) => Directory.EnumerateFiles(root, "*.rmod", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(root, file).Replace('\\', '/'), StringComparer.Ordinal);
            var older = Modules(before);
            var newer = Modules(after);
            foreach (var name in older.Keys.Union(newer.Keys).Order(StringComparer.Ordinal))
                yield return (name, older.GetValueOrDefault(name), newer.GetValueOrDefault(name));
            yield break;
        }
        static Dictionary<string, Observed> Distinct(List<Observed> images) => images
            .OrderBy(i => i.Case, StringComparer.Ordinal).ThenBy(i => i.Digest, StringComparer.Ordinal)
            .DistinctBy(i => i.Digest).ToDictionary(i => i.Digest, StringComparer.Ordinal);
        var left = Distinct(Inventory.ReadAll(before));
        var right = Distinct(Inventory.ReadAll(after));
        foreach (var digest in left.Keys.Intersect(right.Keys).Order(StringComparer.Ordinal))
            yield return (left[digest].Case + " [" + left[digest].Module + "]", left[digest].Path, right[digest].Path);
        var a = left.Values.Where(i => !right.ContainsKey(i.Digest)).ToLookup(i => (i.Case, i.Module));
        var b = right.Values.Where(i => !left.ContainsKey(i.Digest)).ToLookup(i => (i.Case, i.Module));
        foreach (var key in a.Select(g => g.Key).Union(b.Select(g => g.Key)).OrderBy(k => k.Case, StringComparer.Ordinal).ThenBy(k => k.Module, StringComparer.Ordinal))
        {
            var name = key.Case + " [" + key.Module + "]";
            var remaining = b[key].OrderBy(i => i.Digest, StringComparer.Ordinal)
                .Select(i => (Image: i, Text: ContractProjection.Text(Projection(i.Path)))).ToList();
            foreach (var image in a[key].OrderBy(i => i.Digest, StringComparer.Ordinal))
            {
                var text = ContractProjection.Text(Projection(image.Path));
                var match = remaining.FindIndex(r => r.Text == text);
                if (match < 0 && remaining.Count != 0) match = 0;
                if (match < 0)
                {
                    yield return (name, image.Path, null);
                    continue;
                }
                yield return (name, image.Path, remaining[match].Image.Path);
                remaining.RemoveAt(match);
            }
            foreach (var extra in remaining) yield return (name, null, extra.Image.Path);
        }
    }
}
