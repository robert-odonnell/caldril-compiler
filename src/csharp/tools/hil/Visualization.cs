using System.Collections.Immutable;
using System.Text.Json;
using Caldril.Hil;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Tools.Hil;

internal static partial class Visualization
{
    internal sealed record Step(int Function, string Kind, string Instruction, Place At, string? Result,
        string? Type, int[] Inputs, int? Parent, int? Region, string[] Regions);

    // Indices are zero-based throughout the recording. Temporary ids are local
    // to their function. Retain the emission order even when a region's owner
    // is emitted later, and print names and effects once they are settled.
    internal static Step[] Steps(List<(Function Function, Op Op)> emitted)
    {
        var parents = new Dictionary<Op, (int Index, int Region)>();
        var results = new Dictionary<(Function, int), int>();
        var steps = new Step[emitted.Count];
        var functions = Numbered(emitted);
        for (int i = 0; i < emitted.Count; i++)
        {
            var regions = emitted[i].Op.Regions;
            for (int j = 0; j < regions.Count; j++)
                foreach (var child in regions[j].Body)
                    parents[child] = (i, j);
        }

        for (int i = 0; i < emitted.Count; i++)
        {
            var (function, op) = emitted[i];
            var inputs = op.Uses.OfType<Operand.Temp>()
                .Select(input => results.GetValueOrDefault((function, input.Id), -1))
                .Where(index => index >= 0).Distinct().ToArray();
            var nested = parents.TryGetValue(op, out var parent);
            steps[i] = new(functions[function], op.Kind.ToString(), Printer.Print(op), op.At,
                op.Result?.ToString(), op.Result?.Type.Text, inputs, nested ? parent.Index : null,
                nested ? parent.Region : null, [.. op.Regions.Select(region => region.Role)]);
            if (op.Result is { } result) results[(function, result.Id)] = i;
        }
        return steps;
    }

    // An id is unique only inside one library.
    private static Dictionary<Function, int> Numbered(List<(Function Function, Op Op)> emitted)
    {
        var functions = new Dictionary<Function, int>();
        foreach (var (function, _) in emitted) functions.TryAdd(function, functions.Count);
        return functions;
    }

    internal static int Write(string name, ProjectSources sources, ImmutableArray<TypeScriptSourceFile> library, string output,
        string? runtime = null, string? entry = null)
    {
        var files = sources.Files;
        var recording = new HilRecording();
        var emitted = recording.Emitted;
        var (program, compare) = HilCompiler.Described(name, files, library, sources.Resolve,
            recording: recording);
        compare();
        if (program.Refused.Count != 0 || emitted.Count == 0)
        {
            foreach (var (at, message) in program.Refused) Console.Error.WriteLine($"{at}: {message}");
            if (emitted.Count == 0) Console.Error.WriteLine("No HIL operations to visualize.");
            return 1;
        }

        entry ??= program.Modules.FirstOrDefault(m => m.File == "main.ts")?.File ?? program.Modules[0].File;
        var status = Lower(program, recording, runtime, entry);
        var texts = files.ToDictionary(file => file.Path, file => file.Text, StringComparer.Ordinal);
        return Write(name, recording, entry, status, texts.GetValueOrDefault, output);
    }

    private static int Write(string name, HilRecording recording, string entry, string? status, Func<string, string?> text, string output, JsonElement? machine = null)
    {
        if (status != null) Console.Error.WriteLine($"Storage unavailable: {status}");
        var emitted = recording.Emitted.Concat(LibraryCode(recording)).ToList();
        var steps = Steps(emitted);
        var functions = Numbered(emitted);
        var libraries = recording.Libraries.SelectMany(unit => unit.Files.Keys.Select(file => (file, unit.Code.Name)))
            .ToDictionary(pair => pair.file, pair => pair.Name, StringComparer.Ordinal);
        var index = new Dictionary<Op, int>();
        for (int i = 0; i < emitted.Count; i++) index[emitted[i].Op] = i;
        // Keep the first request that has a step. A later one finds the function made.
        var reached = new Dictionary<Function, int>();
        foreach (var (function, by) in (recording.Storage?.Accepted ?? recording.Storage?.Passes.LastOrDefault())?.Reached ?? [])
            if (by != null && index.TryGetValue(by, out var at)) reached.TryAdd(function, at);
        var paths = steps.Select(s => s.At.File).ToHashSet(StringComparer.Ordinal);
        var (uses, needless) = Audited(recording);
        var data = new
        {
            name,
            files = paths.Where(path => path != null).Select(path => new { path, text = text(path), library = libraries.GetValueOrDefault(path) }),
            functions = functions.Select(pair => new { id = pair.Value, pair.Key.Name, pair.Key.File, kind = pair.Key.Kind.ToString(),
                library = libraries.GetValueOrDefault(pair.Key.File),
                by = reached.TryGetValue(pair.Key, out var at) ? at : (int?)null }),
            steps,
            machine,
            uses,
            needless,
            analysis = Analyze(emitted, recording, entry, status),
        };
        var path = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = File.CreateText(path);
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            writer.Write(JsonSerializer.Serialize(data, JsonSerializerOptions.Web));
            Console.WriteLine($"{steps.Length} HIL operations recorded in {path}");
            return 0;
        }
        writer.Write("""
            <!doctype html><html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Caldril · HIL explorer</title>
            <style>
            """);
        writer.Write(Resource("Visualization.css"));
        writer.Write("</style></head><body><script type=\"application/json\" id=\"recording\">");
        // Keep the default JSON encoder so user text cannot end the script element.
        writer.Write(JsonSerializer.Serialize(data, JsonSerializerOptions.Web));
        writer.Write("</script><script>");
        if (machine != null) writer.Write(Resource("Visualization.Vm.js"));
        writer.Write(Resource("Visualization.js"));
        writer.Write("</script></body></html>");
        Console.WriteLine($"{steps.Length} HIL operations recorded in {path}");
        return 0;
    }

    private static string Resource(string name)
    {
        using var stream = typeof(Visualization).Assembly.GetManifestResourceStream(typeof(Visualization), name);
        using var reader = new StreamReader(stream!);
        return reader.ReadToEnd();
    }
}
