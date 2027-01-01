using System.Text.Json;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend;
using CompilerOptions = Caldril.TypeScript.Frontend.Checking.CompilerOptions;

namespace Caldril.Tools.IndexTool;

// spec: CMP-DRIVER-008(7). Resolves a non-relative module specifier to one of the listed
// sources through what the project declares: tsconfig `paths` and `baseUrl`, a package's own
// name, and its workspace and directory dependencies. It never looks in node_modules, so the
// answer is the same whether or not the project's dependencies are installed.
internal sealed class ProjectModules
{
    // Missing lets the next rule try. Stop ends the search: the specifier names a file that is
    // not an input, a path its package does not export, or more than one file.
    private readonly record struct Answer(string? File, bool Stops)
    {
        internal static Answer Missing => default;
        internal static readonly Answer Stop = new(null, true);
        internal bool IsMissing => File is null && !Stops;
    }

    private readonly ProjectConfiguration project;
    private readonly Dictionary<string, string> inputs = new(ProjectConfiguration.PathComparer);
    private readonly Dictionary<string, string> origins = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (TypeScriptConfig? Config, bool Usable)> governing = new(StringComparer.Ordinal);
    private readonly Dictionary<(string From, string Specifier, TypeScriptImportMode Mode), TypeScriptModuleTarget> resolved = [];

    // Each input is its full path and the logical path the index gives it.
    internal ProjectModules(ProjectConfiguration project, IEnumerable<(string Path, string LogicalPath)> files)
    {
        this.project = project;
        foreach (var (path, logical) in files)
        {
            var full = ProjectConfiguration.Slashes(path);
            inputs[full] = logical;
            origins[logical] = full;
        }
    }

    internal TypeScriptModuleTarget Resolve(string from, string specifier, TypeScriptImportMode mode)
    {
        if (!origins.TryGetValue(from, out var source) || !ProjectConfiguration.IsWithin(source, project.Root))
            return TypeScriptModuleTarget.Undeclared;
        if (resolved.TryGetValue((from, specifier, mode), out var known))
            return known;
        var answer = Find(source, specifier, mode);
        return resolved[(from, specifier, mode)] = answer.File is { } file ? TypeScriptModuleTarget.At(inputs[file])
            : answer.Stops ? TypeScriptModuleTarget.Unresolved : TypeScriptModuleTarget.Undeclared;
    }

    private Answer Find(string source, string specifier, TypeScriptImportMode mode)
    {
        if (!governing.TryGetValue(source, out var governed))
            governing.Add(source, governed = project.Governing(source));
        // Its settings could send any specifier elsewhere, and they are unknown.
        if (!governed.Usable)
            return Answer.Stop;
        var config = governed.Config;
        if (config is not null)
        {
            if (Mapped(config, specifier) is { IsMissing: false } mapped)
                return mapped;
            if (config.BaseUrl is { } baseUrl &&
                Locate(ProjectConfiguration.Combine(baseUrl, specifier)) is { IsMissing: false } based)
                return based;
        }

        var resolution = config?.ModuleResolution?.ToLowerInvariant();
        var (name, rest) = SplitPackageName(specifier);
        if (name is null || resolution == "classic")
            return Answer.Missing;
        var legacy = resolution is "node" or "node10";
        var exports = config?.UsesExports ?? !legacy;
        var directory = ProjectConfiguration.DirectoryOf(source);
        var scope = project.PackageAround(directory);
        var conditions = Conditions(config, source, scope, mode);
        // A package can import itself by name, but only what it exports.
        if (exports && scope?.Name == name && PackageManifest.Field(scope.Json, "exports") is not null)
            return InPackage(scope, rest, exports, conditions);
        return OwnPackage(project, directory, name) switch
        {
            { Package: { } package } => InPackage(package, rest, exports, conditions),
            { Declared: true } => Answer.Stop,
            _ => Answer.Missing,
        };
    }

    // `@scope/name/rest` and `name/rest`; no name for what cannot be a package's.
    internal static (string? Name, string Subpath) SplitPackageName(string specifier)
    {
        var segments = specifier.Split('/');
        var length = specifier.StartsWith('@') ? 2 : 1;
        if (specifier.StartsWith('#') || specifier.Contains('\\') || specifier.Contains(':') || segments.Length < length ||
            segments.Take(length).Any(static segment => segment is "" or "@") || segments.Any(static segment => segment is "." or ".."))
            return (null, "");
        return (string.Join('/', segments.Take(length)), string.Join('/', segments.Skip(length)));
    }

    // The project's own package a name stands for in a directory: a `file:`, `link:` or
    // `portal:` dependency on a directory, or a member of the `workspaces` of a package around
    // it, innermost first. Declared without a package means the name is taken by something
    // that is not one directory of this project.
    internal static (PackageManifest? Package, bool Declared) OwnPackage(ProjectConfiguration project, string directory, string name)
    {
        foreach (var around in project.Around(directory))
        {
            if (project.PackageAt(around) is not { } owner)
                continue;
            foreach (var kind in new[] { "dependencies", "devDependencies", "optionalDependencies" })
            {
                if (PackageManifest.Field(owner.Json, kind) is not { } dependencies || PackageManifest.Text(dependencies, name) is not { } version)
                    continue;
                if (version.StartsWith("workspace:", StringComparison.Ordinal))
                    continue;
                var scheme = version.IndexOf(':');
                if (scheme > 0 && version[..scheme] is "file" or "link" or "portal")
                {
                    var target = ProjectConfiguration.Combine(around, version[(scheme + 1)..]);
                    return ProjectConfiguration.IsWithin(target, project.Root) ? (project.PackageAt(target), true) : (null, true);
                }
                // An alias, a repository, a URL or an archive is another package of that name.
                if (scheme >= 0 || version.Contains('/'))
                    return (null, true);
            }
            var members = project.Workspaces(owner)[name].ToArray();
            if (members.Length != 0)
                return (members.Length == 1 ? members[0] : null, true);
        }
        return default;
    }

    private static HashSet<string> Conditions(TypeScriptConfig? config, string source, PackageManifest? scope, TypeScriptImportMode mode)
    {
        var options = CompilerOptions.Profile with { Module = config?.Module ?? "esnext", ModuleResolution = config?.ModuleResolution };
        var node = options.GetModuleResolutionKind() is "node16" or "nodenext";
        // Only Node's resolution gives a file a format, from its extension or its package.
        var esm = mode switch
        {
            TypeScriptImportMode.Import => true,
            TypeScriptImportMode.Require => false,
            _ => !node || Path.GetExtension(source) switch
            {
                ".mts" => true,
                ".cts" => false,
                _ => scope?.Text("type") == "module",
            },
        };
        var conditions = new HashSet<string>(config?.Conditions ?? [], StringComparer.Ordinal) { "types", "default", esm ? "import" : "require" };
        if (node)
            conditions.Add("node");
        return conditions;
    }

    // An exact `paths` key wins, then the pattern with the longest text before its `*`. Its
    // targets are tried in order.
    private Answer Mapped(TypeScriptConfig config, string specifier)
    {
        if (Match(config.Paths.Select(static entry => entry.Pattern), specifier) is not var (key, star))
            return Answer.Missing;
        foreach (var target in config.Paths.First(entry => entry.Pattern == key).Targets)
            if (Locate(target.Replace("*", star, StringComparison.Ordinal)) is { IsMissing: false } found)
                return found;
        return Answer.Missing;
    }

    private static (string Key, string Star)? Match(IEnumerable<string> keys, string text)
    {
        string? best = null;
        foreach (var key in keys)
        {
            var star = key.IndexOf('*');
            if (star < 0 ? key == text : text.Length >= key.Length - 1 && text.StartsWith(key[..star], StringComparison.Ordinal) &&
                text.EndsWith(key[(star + 1)..], StringComparison.Ordinal))
            {
                if (star < 0)
                    return (key, "");
                if (best is null || star > best.IndexOf('*') || star == best.IndexOf('*') && key.Length > best.Length)
                    best = key;
            }
        }
        if (best is null)
            return null;
        var prefix = best.IndexOf('*');
        return (best, text[prefix..(text.Length - (best.Length - prefix - 1))]);
    }

    // ---- packages ----------------------------------------------------------------------

    // The package is the project's own, so a path it does not provide is unresolved.
    private Answer InPackage(PackageManifest package, string rest, bool useExports, HashSet<string> conditions)
    {
        var answer = Answer.Missing;
        if (useExports && PackageManifest.Field(package.Json, "exports") is { } exports)
            answer = Exported(package, exports, rest.Length == 0 ? "." : "./" + rest, conditions);
        else if (rest.Length != 0)
            answer = Locate(ProjectConfiguration.Combine(package.Directory, rest));
        else
            answer = Main(package);
        return answer.IsMissing ? Answer.Stop : answer;
    }

    private Answer Main(PackageManifest package)
    {
        foreach (var field in new[] { "types", "typings", "main" })
            if (package.Text(field) is { Length: > 0 } path &&
                Locate(ProjectConfiguration.Combine(package.Directory, path), manifest: false) is { IsMissing: false } found)
                return found;
        return Index(package.Directory);
    }

    private Answer Exported(PackageManifest package, JsonElement exports, string subpath, HashSet<string> conditions)
    {
        if (exports.ValueKind != JsonValueKind.Object || !exports.EnumerateObject().Any(static entry => entry.Name.StartsWith('.')))
            return subpath == "." ? Target(package, exports, "", conditions) : Answer.Stop;
        return Match(exports.EnumerateObject().Select(static entry => entry.Name), subpath) is var (key, star)
            ? Target(package, exports.GetProperty(key), star, conditions) : Answer.Stop;
    }

    private Answer Target(PackageManifest package, JsonElement target, string star, HashSet<string> conditions)
    {
        switch (target.ValueKind)
        {
            case JsonValueKind.String:
                var path = target.GetString()!.Replace("*", star, StringComparison.Ordinal);
                // A target stays inside its package and names a file in full.
                return path.StartsWith("./", StringComparison.Ordinal) &&
                    !path[2..].Split('/').Any(static segment => segment is "" or "." or ".." or "node_modules")
                    ? Locate(ProjectConfiguration.Combine(package.Directory, path), complete: true) : Answer.Missing;
            case JsonValueKind.Array:
                foreach (var item in target.EnumerateArray())
                    if (Target(package, item, star, conditions) is { IsMissing: false } first)
                        return first;
                return Answer.Missing;
            case JsonValueKind.Object:
                foreach (var condition in target.EnumerateObject())
                    if (conditions.Contains(condition.Name) &&
                        Target(package, condition.Value, star, conditions) is { IsMissing: false } chosen)
                        return chosen;
                return Answer.Missing;
            default:
                // null withdraws a path that a wider pattern exports.
                return Answer.Stop;
        }
    }

    // ---- files -------------------------------------------------------------------------

    // The input a path names. `complete` paths are exact but for an output extension; others
    // can also omit the extension or name a directory. A published path is looked up as the
    // source it is built from first, since the output may not exist or may be stale.
    private Answer Locate(string path, bool complete = false, bool manifest = true)
    {
        if (Built(path, complete) is { IsMissing: false } source)
            return source;
        var found = First(FileForms(path, complete));
        if (complete || !found.IsMissing)
            return found;
        if (manifest && ProjectConfiguration.IsWithin(path, project.Root) && project.PackageAt(path) is { } package)
            return Main(package);
        return Index(path);
    }

    private Answer Index(string directory)
    {
        var path = ProjectConfiguration.Combine(directory, "index");
        return Built(path, complete: false) is { IsMissing: false } source ? source : First(FileForms(path, complete: false));
    }

    // The source a path under a declared `outDir` or `declarationDir` is built from: the same
    // path under that project's `rootDir`. The nearest tsconfig.json, with the projects it
    // references, whose output holds the path decides.
    private Answer Built(string path, bool complete)
    {
        foreach (var directory in project.Around(ProjectConfiguration.DirectoryOf(path)))
        {
            var config = directory + "/tsconfig.json";
            if (!File.Exists(config))
                continue;
            var sources = new Dictionary<string, Answer>(ProjectConfiguration.PathComparer);
            foreach (var candidate in project.WithReferences(config))
            {
                var output = IsDeclaration(path) ? candidate.DeclarationDir : candidate.OutDir;
                if (output is null || candidate.RootDir is not { } rootDir || output.Equals(path, ProjectConfiguration.PathComparison) ||
                    !ProjectConfiguration.IsWithin(path, output))
                    continue;
                foreach (var form in SourceForms(ProjectConfiguration.Combine(rootDir, path[(output.TrimEnd('/').Length + 1)..]), complete))
                    if (State(form) is { IsMissing: false } state)
                    {
                        sources[form] = state;
                        break;
                    }
            }
            if (sources.Count > 1)
            {
                project.Report(config, $"The output '{ProjectConfiguration.Slashes(Path.GetRelativePath(project.Root, path))}' has several " +
                    "sources among this project and those it references. An import of it stays unresolved.", DiagnosticSeverity.Warning);
                return Answer.Stop;
            }
            if (sources.Count == 1)
                return sources.Values.First();
        }
        return Answer.Missing;
    }

    private static bool IsDeclaration(string path) => path.EndsWith(".d.ts", StringComparison.Ordinal) ||
        path.EndsWith(".d.mts", StringComparison.Ordinal) || path.EndsWith(".d.cts", StringComparison.Ordinal);

    private static readonly (string Output, string[] Sources)[] OutputExtensions =
    [
        (".d.ts", [".ts", ".tsx"]), (".d.mts", [".mts"]), (".d.cts", [".cts"]),
        (".js", [".ts", ".tsx"]), (".jsx", [".tsx"]), (".mjs", [".mts"]), (".cjs", [".cts"]),
    ];

    private static IEnumerable<string> SourceForms(string path, bool complete)
    {
        foreach (var (output, sources) in OutputExtensions)
            if (path.EndsWith(output, StringComparison.Ordinal))
                return sources.Select(source => path[..^output.Length] + source);
        return complete ? [] : [path + ".ts", path + ".tsx"];
    }

    // TypeScript's extension substitution: a JavaScript extension stands for its source or
    // declaration, and the formats stay apart.
    private static IEnumerable<string> FileForms(string path, bool complete)
    {
        switch (Path.GetExtension(path))
        {
            case ".ts" or ".tsx" or ".mts" or ".cts":
                return [path];
            case ".js":
                return [path[..^3] + ".ts", path[..^3] + ".tsx", path[..^3] + ".d.ts"];
            case ".jsx":
                return [path[..^4] + ".tsx", path[..^4] + ".d.ts"];
            case ".mjs":
                return [path[..^4] + ".mts", path[..^4] + ".d.mts"];
            case ".cjs":
                return [path[..^4] + ".cts", path[..^4] + ".d.cts"];
            default:
                return complete ? [] : [path + ".ts", path + ".tsx", path + ".d.ts"];
        }
    }

    private Answer First(IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if (State(path) is { IsMissing: false } state)
                return state;
        return Answer.Missing;
    }

    // A file that exists but is not an input ends the search: the specifier means that file,
    // and a later candidate would be a wrong answer. Outside the root, or in an installed
    // package, nothing is looked at.
    private Answer State(string path) => inputs.ContainsKey(path) ? new(path, false)
        : !project.IsOwn(path) || File.Exists(path) ? Answer.Stop : Answer.Missing;
}
