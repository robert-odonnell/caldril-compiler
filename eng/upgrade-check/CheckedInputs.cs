using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Source;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;

namespace UpgradeCheck;

// The given projects as one checked program. Each file is `<module>/<path>`, the name that another
// project imports it by, so an import of a given project reaches its source and not a built module.
// A type parameter of a library is then the same one in the library and in the programs that use it.
internal sealed class CheckedInputs
{
    internal required Checker Checker { get; init; }
    internal required IReadOnlyList<SourceFile> Files { get; init; }
    internal required IReadOnlyDictionary<string, string> Texts { get; init; }
    internal required SourceSpans Spans { get; init; }
    // What keeps the check from seeing everything: a file that cannot be read, or an error in the program.
    internal required IReadOnlyList<string> Problems { get; init; }

    private static readonly Lazy<TypeScriptLibrary> Runtime = new(static () =>
    {
        var manifest = Path.Combine(AppContext.BaseDirectory, "runtime", "Caldril.TypeScript.Runtime.rproj");
        var files = ProjectManifestParser.Parse(manifest, File.ReadAllText(manifest), new DiagnosticBag())!.SourceFiles
            .Select(static path => TypeScriptSourceFile.FromBytes(Path.GetFileName(path), File.ReadAllBytes(path))).ToImmutableArray();
        var built = TypeScriptCompiler.CompileProject(new TypeScriptProject(RuntimeModule.Identity, files, null, []));
        return built.Succeeded ? built.Library!
            : throw new InvalidOperationException("The runtime library does not compile: " + string.Join("; ", built.Diagnostics.Items.Select(static item => item.Message)));
    });

    internal static CheckedInputs Read(IEnumerable<string> inputs, IEnumerable<string> references)
    {
        var problems = new List<string>();
        var sources = new List<TypeScriptSourceFile>();
        var modules = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs.Select(Path.GetFullPath).Distinct())
        {
            if (!File.Exists(input))
                problems.Add($"{input}: it does not exist.");
            else if (input.EndsWith(".rproj", StringComparison.OrdinalIgnoreCase))
                ReadProject(input);
            else
                ReadProgram(input);
        }
        var linked = new List<TypeScriptLibrary>();
        foreach (var path in references)
        {
            try
            {
                var module = TypeScriptLibrary.Load(path);
                if (!modules.Contains(module.Name))
                    linked.Add(module);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or FormatException)
            {
                problems.Add($"{path}: {error.Message}");
            }
        }
        return Check(sources, linked, modules, problems);

        void ReadProject(string path)
        {
            var diagnostics = new DiagnosticBag();
            // The install line's own key, which main does not know.
            var text = string.Join('\n', File.ReadAllLines(path).Select(static line => line.StartsWith("package-view:", StringComparison.Ordinal) ? "" : line));
            var manifest = ProjectManifestParser.Parse(path, text, diagnostics);
            problems.AddRange(diagnostics.Freeze().Items.Select(item => $"{path}: {item.Message}"));
            if (manifest is null || !Add(manifest.Module.Value, path))
                return;
            foreach (var file in manifest.SourceFiles)
                ReadSource(manifest.Module.Value, manifest.ProjectDirectory, file);
        }

        // A single file, with the files that its relative imports name.
        void ReadProgram(string path)
        {
            var module = Path.GetFileNameWithoutExtension(path);
            if (!Add(module, path))
                return;
            var root = Path.GetDirectoryName(path)!;
            var pending = new Queue<string>([Path.GetFileName(path)]);
            var seen = new HashSet<string>(pending, StringComparer.Ordinal);
            while (pending.TryDequeue(out var name))
            {
                if (ReadSource(module, root, Path.Combine(root, name)) is not { } source)
                    continue;
                var budget = TypeScriptCompiler.DefaultAllocationLimit;
                foreach (var import in ParsedSources.RelativeImports(source, ref budget, default))
                    if (ModuleResolution.RelativeCandidates(name, import).FirstOrDefault(candidate => File.Exists(Path.Combine(root, candidate))) is { } found && seen.Add(found))
                        pending.Enqueue(found);
            }
        }

        bool Add(string module, string path)
        {
            if (modules.Add(module))
                return true;
            problems.Add($"{path}: another input is module '{module}' too, so it was left out.");
            return false;
        }

        TypeScriptSourceFile? ReadSource(string module, string root, string path)
        {
            try
            {
                var source = TypeScriptSourceFile.FromBytes($"{module}/{Path.GetRelativePath(root, path).Replace('\\', '/')}", File.ReadAllBytes(path)).WithoutLeadingBom();
                sources.Add(source);
                return source;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                problems.Add($"{path}: {error.Message}");
                return null;
            }
        }
    }

    // `path` to text, as one program: what the tests check.
    internal static CheckedInputs Of(params (string Path, string Text)[] files) =>
        Check([.. files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))], [], [.. files.Select(static file => file.Path.Split('/')[0])], []);

    private static CheckedInputs Check(List<TypeScriptSourceFile> sources, List<TypeScriptLibrary> linked, HashSet<string> modules, List<string> problems)
    {
        if (sources.Count == 0)
            sources.Add(new("empty.ts", ""));
        var diagnostics = new DiagnosticBag(int.MaxValue);
        // A project supplied as source wins over a binary of the same
        // name. Other projects contribute their published HIL declarations.
        if (!modules.Contains(RuntimeModule.Identity) && linked.All(library => library.Name != RuntimeModule.Identity))
            linked.Add(Runtime.Value);
        var declarations = linked.SelectMany(library => library.Declarations.Select(file =>
            new TypeScriptSourceFile(library.Name + "/" + file.Path + ".d.ts", file.Text))).ToArray();
        var parsed = ParsedSources.ParseForAnalysis([.. sources, .. declarations], diagnostics);
        parsed.Bind();
        var own = parsed.Files.Take(sources.Count).ToArray();
        var given = own.ToDictionary(static file => file.FileName, StringComparer.Ordinal);
        foreach (var file in parsed.Files.Skip(sources.Count))
            given.TryAdd(file.FileName[..^5], file);
        var checker = new Checker([ProfileLibrary.Instance.File, .. parsed.Files], CompilerOptions.Profile, moduleHost: new ModuleHost(Resolve));
        var program = new CheckedProgram(checker, own).Complete();

        problems.AddRange(diagnostics.Freeze().Items.Where(static item => item.IsError)
            .Select(item => $"{parsed.Files[item.Span.Source.Value - 1].FileName}: {item.Message}"));
        if (program.State != ProgramCheckState.Complete)
            problems.Add("The projects reach the checker's type limit.");
        else
            problems.AddRange(program.Errors.Select(error => error.Node is { } node
                ? $"{Place(parsed.Spans, node)}: TS{error.Code}: {error.Message}" : $"{error.File?.FileName}: TS{error.Code}: {error.Message}").Distinct());
        return new() { Checker = checker, Files = own, Texts = sources.ToDictionary(static file => file.Path, static file => file.Text, StringComparer.Ordinal), Spans = parsed.Spans, Problems = problems };

        SourceFile? Resolve(Node specifier)
        {
            var name = specifier.Text;
            var candidates = name.StartsWith('.')
                ? ModuleResolution.RelativeCandidates(Utilities.GetSourceFileOfNode(specifier).FileName, name)
                : ModuleResolution.FileCandidates(RuntimeModule.FileSpecifier(name) ?? name);
            return candidates.Select(path => given.GetValueOrDefault(path)).FirstOrDefault(file => file != null);
        }
    }

    internal static string Place(SourceSpans spans, Node node)
    {
        var (line, column) = spans.LineAndColumn(node);
        return $"{Utilities.GetSourceFileOfNode(node).FileName}:{line}:{column}";
    }
}
