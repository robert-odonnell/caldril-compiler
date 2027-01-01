using System.Collections.Immutable;
using System.Text.Json;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;

namespace Caldril.Tools.IndexTool;

public static partial class IndexToolApplication
{
    private static bool IsObjectPath(string path) =>
        TypeScriptLibrary.ReferencePath(path).EndsWith(".rhil", StringComparison.OrdinalIgnoreCase);

    // spec: CMP-SOURCE-005(7). The editor and indexer use the same
    // verified declaration records, without decoding or lowering bodies.
    private static int Declarations(string path, TextWriter output, TextWriter error)
    {
        if (!IsObjectPath(path)) return ReportUsageError(error);
        try
        {
            var library = TypeScriptLibrary.Load(TypeScriptLibrary.ReferencePath(path));
            var files = PublicFiles(library).Select(file => new { path = file.Path, text = file.Text });
            output.WriteLine(JsonSerializer.Serialize(new { module = library.Name, digest = library.Digest, files }));
            return Success;
        }
        catch (Exception problem) when (problem is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or FormatException)
        {
            error.WriteLine($"caldril-index: cannot read the reference '{path}'. {problem.Message}");
            return FrontendFailure;
        }
    }

    private static IEnumerable<TypeScriptSourceFile> PublicFiles(TypeScriptLibrary library) =>
        library.Declarations.Where(file => library.Name != RuntimeModule.Identity || RuntimeModule.ProgramFiles.Contains(file.Path));

    private static ObjectDeclarations ReadObjects(IEnumerable<string> paths, Func<string, byte[]> read)
    {
        var objects = new Dictionary<string, TypeScriptLibrary>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            if (!IsObjectPath(path)) throw new InvalidDataException($"Expected a .rhil reference, got '{path}'.");
            var library = TypeScriptLibrary.Read(read(Path.GetFullPath(TypeScriptLibrary.ReferencePath(path))));
            if (!objects.TryAdd(library.Name, library) && objects[library.Name].Digest != library.Digest)
                throw new InvalidDataException($"Conflicting HIL objects for '{library.Name}'.");
        }
        var scopes = new Dictionary<string, string>(StringComparer.Ordinal);
        var files = ImmutableArray.CreateBuilder<TypeScriptSourceFile>();
        foreach (var library in objects.Values)
        {
            foreach (var (name, digest) in library.Header.Dependencies)
                if (!objects.TryGetValue(name, out var dependency) || dependency.Digest != digest)
                    throw new InvalidDataException($"'{library.Name}' requires a matching object for '{name}'.");
            foreach (var file in PublicFiles(library))
            {
                var scope = library.Name + "/" + file.Path;
                var path = "@rhil/" + scope + ".d.ts";
                if (!scopes.TryAdd(scope, path)) throw new InvalidDataException($"Ambiguous declaration scope '{scope}'.");
                files.Add(new(path, file.Text));
            }
        }
        return new(files.ToImmutable(), scopes, [.. objects.Keys.Select(name => name + "/")]);
    }

    private sealed record ObjectDeclarations(ImmutableArray<TypeScriptSourceFile> Files,
        Dictionary<string, string> Scopes, string[] Prefixes)
    {
        internal TypeScriptModuleTarget Resolve(string specifier)
        {
            if (Prefixes.Length == 0 || RuntimeModule.FileSpecifier(specifier) is not { } key)
                return TypeScriptModuleTarget.Undeclared;
            string? match = null;
            foreach (var prefix in Prefixes)
            {
                if (!key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                foreach (var candidate in ModuleResolution.FileCandidates(key[prefix.Length..]))
                    if (Scopes.TryGetValue(prefix + candidate, out var file))
                    {
                        if (match != null && match != file) return TypeScriptModuleTarget.Unresolved;
                        match = file;
                    }
            }
            return match == null ? TypeScriptModuleTarget.Undeclared : TypeScriptModuleTarget.At(match);
        }
    }
}
