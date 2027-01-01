using System.Collections.Immutable;
using System.Text;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Function = Caldril.Hil.Function;
using Op = Caldril.Hil.Op;

namespace Caldril.Tools.Hil;

internal static partial class Visualization
{
    // A library is compiled again from its project, so its source can be shown.
    // An object file has the HIL and the places, and no source text.
    private sealed class References(TypeScriptLibrary runtime, ImmutableArray<TypeScriptSourceFile> declarations, int level)
    {
        internal Dictionary<string, TypeScriptLibrary> Libraries { get; } = new(StringComparer.Ordinal);
        internal Dictionary<string, string> Sources { get; } = new(StringComparer.Ordinal);

        internal void Add(string path)
        {
            if (path.EndsWith(".rproj", StringComparison.OrdinalIgnoreCase))
            {
                var project = Project(path);
                if (project.MainFile != null) throw new InvalidDataException($"{path} is a program. Only a library can be referenced.");
                var made = TypeScriptCompiler.CompileHil(project, level, declarations, default);
                if (made.Library == null) throw new InvalidDataException($"Cannot compile {path}. " + string.Join("\n", Messages(project, made)));
                Libraries[project.ModuleName] = made.Library;
                foreach (var file in project.Files) Sources[project.ModuleName + "/" + file.Path] = file.Text;
                return;
            }
            var library = TypeScriptLibrary.Load(path);
            Libraries.TryAdd(library.Name, library);
        }

        // spec: CMP-SOURCE-005(6). A manifest names object files. One given as a
        // project stands for the file of the same name, which need not be built.
        internal TypeScriptProject Project(string path)
        {
            path = Path.GetFullPath(path);
            var errors = new DiagnosticBag();
            if (ProjectManifestParser.Parse(path, File.ReadAllText(path), errors) is not { } manifest)
                throw new InvalidDataException($"{path}: " + string.Join("\n", errors.Freeze().Items.Select(item => item.Message)));
            foreach (var reference in manifest.References)
                if (!Libraries.ContainsKey(Path.GetFileNameWithoutExtension(reference))) Add(reference);
            string Named(string file) => Path.GetRelativePath(manifest.ProjectDirectory, file).Replace('\\', '/');
            return Program(manifest.Module.Value,
                [.. manifest.SourceFiles.Select(file => TypeScriptSourceFile.FromBytes(Named(file), File.ReadAllBytes(file)))],
                manifest.MainFile is { } main ? Named(main) : null);
        }

        internal TypeScriptProject Program(string name, ImmutableArray<TypeScriptSourceFile> files, string? main) =>
            new(name, [.. files.Select(file => file.WithoutLeadingBom())], main, [.. Libraries.Values]) { RuntimeLibrary = runtime };
    }

    private static IEnumerable<string> Messages(TypeScriptProject project, TypeScriptCompilation result) =>
        result.Diagnostics.Items.Where(item => item.IsError).Select(item =>
        {
            if (item.Span.Source.Value is not (> 0 and var id) || id > project.Files.Length) return item.Message;
            var file = project.Files[id - 1];
            var line = file.Text.AsSpan(0, Math.Min(item.Span.Start, file.Text.Length)).Count('\n') + 1;
            return $"{file.Path}:{line}: {item.Message}";
        });

    private static (TypeScriptProject Project, TypeScriptCompilation Result, HilRecording Recording, Dictionary<string, string> Texts) Link(
        string input, IReadOnlyList<string> references, ImmutableArray<TypeScriptSourceFile> declarations,
        string? runtime, string? entry, int level, ProjectSources? sources, bool debug)
    {
        runtime ??= RuntimePath();
        if (!File.Exists(runtime)) throw new InvalidDataException("Supply Caldril.TypeScript.Runtime.rhil with --runtime to link a project.");
        var linked = new References(TypeScriptLibrary.Load(runtime), declarations, level);
        foreach (var reference in references) linked.Add(reference);
        TypeScriptProject project;
        if (sources == null) project = linked.Project(input);
        else
        {
            var files = sources.Own.Where(file => !ProjectSources.IsDeclaration(file.Path)).ToImmutableArray();
            project = linked.Program(Path.GetFileNameWithoutExtension(input), files,
                entry ?? files.FirstOrDefault(file => file.Path == "main.ts")?.Path ?? files[0].Path);
        }
        if (entry != null && project.Files.All(file => file.Path != entry))
            throw new InvalidDataException($"Unknown entry module {entry}. Select one with --entry.");
        if (entry != null) project = project with { MainFile = entry };
        var recording = new HilRecording();
        var result = TypeScriptCompiler.CompileHil(project with { Recording = recording, Debug = debug || project.Debug }, level, declarations, default);
        return (project, result, recording, linked.Sources);
    }

    internal sealed record Examined(IReadOnlyList<Recording.Use> Uses, IReadOnlyList<Recording.Needless> Needless, int Passes, string? Refused, IReadOnlyList<Recording> Runs);

    // What the audit finds in one program, or why it was not compiled, with a recording for each observation.
    internal static Examined Examine(string input, IReadOnlyList<string> references, ImmutableArray<TypeScriptSourceFile> declarations,
        string? runtime, int level, ProjectSources? sources = null, IReadOnlyList<Observation>? observations = null)
    {
        try
        {
            var (project, result, recording, texts) = Link(input, references, declarations, runtime, null, level, sources, observations != null);
            if (Audited(recording) is not ({ } uses, var needless) || observations != null && result.Image == null)
                return new([], [], 0, Messages(project, result).FirstOrDefault() ?? "The project was not lowered.", []);
            AddSources(project, texts);
            return new(uses, needless, recording.Storage!.Passes.Count, null, [.. (observations ?? []).Select(one =>
                Recording.Read(Path.GetFileName(input), one.Read(result.Image!), texts))]);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException or ArgumentException)
        {
            return new([], [], 0, error.Message, []);
        }
    }

    // Null where the program was not lowered, so nothing is known.
    private static (Recording.Use[]? Uses, Recording.Needless[] Needless) Audited(HilRecording recording)
    {
        if (recording.Storage?.Accepted is not { } pass) return (null, []);
        var reader = new CheckReader(pass);
        var code = recording.Emitted.Concat(LibraryCode(recording)).ToList();
        // A region comes before its owner here, and each test belongs to the first that has it.
        var checks = new Dictionary<Op, IReadOnlyList<RuntimeCheck>>();
        foreach (var (_, op) in code)
            if (pass.Code.ContainsKey(op)) checks[op] = [.. reader.Of(op)];
        return ([.. Audit.Run(code, op => checks.GetValueOrDefault(op))
            .Select(one => new Recording.Use(one.From.ToString(), one.At.ToString(), one.Use, one.Holds, one.Expected))],
            [.. Audit.Unneeded(code, op => checks.GetValueOrDefault(op))
            .Select(one => new Recording.Needless(one.At.ToString(), one.Holds, one.Expected, one.Certain))]);
    }

    private static void AddSources(TypeScriptProject project, Dictionary<string, string> texts)
    {
        var prefix = project.MainFile == null ? project.ModuleName + "/" : "";
        foreach (var file in project.Files) texts[prefix + file.Path] = file.Text;
    }

    // The project as caldril-compile compiles it, with its libraries.
    internal static int WriteLinked(string input, IReadOnlyList<string> references, ImmutableArray<TypeScriptSourceFile> declarations,
        string output, string? runtime = null, string? entry = null, int level = 4, ProjectSources? sources = null, Observation? observation = null)
    {
        try
        {
            var (project, result, recording, texts) = Link(input, references, declarations, runtime, entry, level, sources, observation != null);
            var problems = Messages(project, result).ToArray();
            if (recording.Program == null || recording.Emitted.Count == 0)
            {
                foreach (var problem in problems) Console.Error.WriteLine(problem);
                if (problems.Length == 0) Console.Error.WriteLine("No HIL operations to visualize.");
                return 1;
            }

            AddSources(project, texts);
            var status = recording.Storage?.Accepted != null ? null
                : problems.Length == 0 ? "The project was not lowered." : string.Join("\n", problems.Take(5));
            if (observation != null && result.Image == null)
                throw new InvalidDataException("No executable image for the VM. " + string.Join("\n", problems.Take(5)));
            var exitCode = Write(Path.GetFileName(input), recording, project.MainFile ?? project.ModuleName, status,
                texts.GetValueOrDefault, output, observation?.Read(result.Image!));
            if (exitCode == 0 && observation?.Live != null)
                return observation.Debug(result, Directory.Exists(input) ? input : Path.GetDirectoryName(Path.GetFullPath(input))!);
            return exitCode;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException or ArgumentException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    // The library code that this program compiles, in the order it is reached.
    // Print a region before its owner, as the builder emits the project's own.
    private static List<(Function Function, Op Op)> LibraryCode(HilRecording recording)
    {
        var files = recording.Libraries.SelectMany(unit => unit.Files.Keys).ToHashSet(StringComparer.Ordinal);
        var code = new List<(Function, Op)>();
        if ((recording.Storage?.Accepted ?? recording.Storage?.Passes.LastOrDefault()) is not { } pass) return code;
        foreach (var function in pass.Reached.Select(one => one.Function).Distinct())
            if (files.Contains(function.File)) Visit(function, function.Body);
        return code;

        void Visit(Function function, List<Op> body)
        {
            foreach (var op in body)
            {
                foreach (var region in op.Regions) Visit(function, region.Body);
                code.Add((function, op));
            }
        }
    }
}
