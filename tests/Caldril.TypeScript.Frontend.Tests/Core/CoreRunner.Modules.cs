using System.Globalization;
using System.Text;
using System.Text.Json;
using Caldril.Backend.Links;
using Caldril.Compiler.Driver;
using Caldril.Modules;
using Caldril.Tools.CompileTool;

namespace Caldril.TypeScript.Frontend.Tests.Core;

internal sealed partial class CoreRunner
{
    // Source names belong to the test project. Some are intentionally
    // illegal filenames on the test host. Let the compiler diagnose them
    // while still writing and rereading real object files and images.
    private sealed class ProjectSources : ICompilerFileSystem
    {
        private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);
        private readonly PhysicalCompilerFileSystem disk = new();

        internal void Add(string path, string text) => sources.Add(Path.GetFullPath(path), text);
        public bool FileExists(string path) => sources.ContainsKey(path) || disk.FileExists(path);

        public ValueTask<string> ReadAllTextAsync(string path, CancellationToken cancellationToken) =>
            sources.TryGetValue(path, out var text) ? ValueTask.FromResult(text) : disk.ReadAllTextAsync(path, cancellationToken);

        public ValueTask<ReadOnlyMemory<byte>> ReadAllBytesAsync(string path, CancellationToken cancellationToken) =>
            sources.TryGetValue(path, out var text) ? ValueTask.FromResult<ReadOnlyMemory<byte>>(Encoding.UTF8.GetBytes(text)) :
                disk.ReadAllBytesAsync(path, cancellationToken);
    }

    private static string? Compiles(CoreCase item, ModuleImage image)
    {
        var imports = image.Imports.OfType<ModuleImport.Native>()
            .Select(import => $"{import.Library} {import.Symbol}").ToHashSet(StringComparer.Ordinal);
        return item.Expected.FirstOrDefault(name => !imports.Contains(name)) is { } missing
            ? $"missing native import '{missing}' among [{string.Join(", ", imports)}]" : null;
    }

    // Publish actual object files through the driver and run only the linked image.
    private async Task<string?> ModulesAsync(CoreCase item)
    {
        using var root = TestDirectories.Create("core-modules");
        using var error = new StringWriter(CultureInfo.InvariantCulture);
        var runtime = await Toolchain.RuntimeLibraryBuild.Value;
        var sources = new ProjectSources();
        var driver = new CompileToolApplication(TextWriter.Null, error, root.FullName, Path.GetDirectoryName(runtime.Path)) { Files = sources };
        var libraries = item.Files.Where(static file => file.Path.Contains('/'))
            .GroupBy(static file => file.Path[..file.Path.IndexOf('/')]).ToList();
        var references = new List<string>();
        // Preserve the case-local names used by existing diagnostics.
        string Named(string text)
        {
            foreach (var group in libraries)
                text = text.Replace($"\"{group.Key}/", $"\"{group.Key}_0/", StringComparison.Ordinal);
            return text;
        }

        foreach (var group in libraries)
        {
            var name = group.Key + "_0";
            if (!await CompileAsync(name, false, group.Select(file => (file.Path[(group.Key.Length + 1)..], file.Text))))
                return await FailureAsync();
            references.Add(name + ".rhil");
        }
        if (!await CompileAsync("core", true, item.Files.Where(static file => !file.Path.Contains('/'))))
            return await FailureAsync();
        if (item.Outcome == CoreOutcome.Refused) return "compiled successfully but expected " + string.Join(", ", item.Expected);
        var image = LinkedModule.Load(Path.Combine(root.FullName, "core.rmod")).Image;
        Assert.Empty(image.References);
        if (item.Outcome == CoreOutcome.Compiles) return Compiles(item, image);
        if (item.Outcome == CoreOutcome.Traps) return await TrapsAsync(item, image, [], 0);
        Runs++;
        var run = await Toolchain.RunImageAsync(image, area, [], grantClock: true, grantSpawn: true);
        return run.ExitCode != 0 ? $"ends with exit code {run.ExitCode}: {run.StandardError}"
            : run.StandardOutput != Text(item) ? $"prints\n{run.StandardOutput}and not\n{Text(item)}" : null;

        async Task<bool> CompileAsync(string name, bool main, IEnumerable<(string Path, string Text)> files)
        {
            var directory = Directory.CreateDirectory(Path.Combine(root.FullName, name)).FullName;
            var manifest = new List<string> { "module: " + name };
            if (main) manifest.Add("main: main.ts");
            manifest.Add("files:");
            foreach (var (path, text) in files)
            {
                var relative = path == CoreCase.Main ? "main.ts" : path;
                sources.Add(Path.Combine(directory, relative), Named(text));
                manifest.Add("  " + relative);
            }
            await File.WriteAllLinesAsync(Path.Combine(directory, "p.rproj"), manifest);
            var level = ((int)(item.Level ?? TestLevel.Level4)).ToString(CultureInfo.InvariantCulture);
            Compilations++;
            return await driver.RunAsync(["compile", name + "/p.rproj", "--level", level, "-o", name + (main ? ".rmod" : ".rhil"),
                "--diagnostics-out", "diagnostics.json",
                .. references.SelectMany(static path => new[] { "--reference", path })], TestContext.Current.CancellationToken) == 0;
        }

        async Task<string?> FailureAsync()
        {
            if (item.Outcome != CoreOutcome.Refused) return "does not compile:\n" + error;
            var json = await File.ReadAllTextAsync(Path.Combine(root.FullName, "diagnostics.json"));
            var diagnostics = JsonSerializer.Deserialize<PartDiagnostic[]>(json, JsonSerializerOptions.Web)!;
            return Refuses(item, diagnostics.Where(static d => d.Severity == "error")
                .Select(static d => new Failure(d.Message, d.Rule, d.ExternalCode, d.Refusal == "out-of-profile",
                    [.. (d.Notes ?? []).Select(note => note.Message)])).ToList());
        }
    }
}
