using System.Text;
using System.Text.Json;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.Tools.IndexTool;

// spec: CMP-DRIVER-008(7). The package.json and tsconfig files of one project directory. Each
// is read at most once and only inside that directory, and one that cannot be used is a
// diagnostic naming it. Paths are absolute, with forward slashes.
internal sealed class ProjectConfiguration
{
    private readonly PhysicalCompilerFileSystem fs = new();
    private readonly string canonicalRoot;
    private readonly Dictionary<string, JsonElement?> documents = new(PathComparer);
    private readonly Dictionary<string, TypeScriptConfig?> configs = new(PathComparer);
    private readonly Dictionary<string, PackageManifest?> packages = new(PathComparer);
    private readonly Dictionary<string, ILookup<string, PackageManifest>> workspaces = new(PathComparer);
    private readonly SortedSet<string> readFiles = new(StringComparer.Ordinal);
    private readonly SortedDictionary<(string File, string Message), DiagnosticSeverity> problems = [];

    internal static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    internal static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal ProjectConfiguration(string root)
    {
        Root = Slashes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
        if (!Directory.Exists(Root))
            throw new InvalidDataException($"The project root '{root}' is not a directory.");
        canonicalRoot = Slashes(fs.CanonicalPath(Root));
    }

    internal string Root { get; }

    // The files read, relative to the root, in ordinal order.
    internal IEnumerable<string> Files => readFiles;

    internal IEnumerable<Diagnostic> Diagnostics => problems.Select(static problem => new Diagnostic(
        DiagnosticCode.InputReadFailed, problem.Value, SourceSpan.None, $"{problem.Key.File}: {problem.Key.Message}", []));

    internal static string Slashes(string path) => path.Replace('\\', '/');

    internal static string Combine(string directory, string path) =>
        Slashes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(directory, path))));

    internal static bool IsWithin(string path, string directory) => path.Equals(directory, PathComparison) ||
        path.StartsWith(directory.EndsWith('/') ? directory : directory + "/", PathComparison);

    internal static string DirectoryOf(string path) => Slashes(Path.GetDirectoryName(path)!);

    // The directory and those around it, innermost first, up to the root.
    internal IEnumerable<string> Around(string directory)
    {
        for (; IsWithin(directory, Root); directory = DirectoryOf(directory))
        {
            yield return directory;
            if (directory.Equals(Root, PathComparison))
                yield break;
        }
    }

    // Inside the root and not in an installed package.
    internal bool IsOwn(string path) => IsWithin(path, Root) &&
        !path[Root.Length..].Contains("/node_modules/", StringComparison.Ordinal);

    private string Relative(string path) => Slashes(Path.GetRelativePath(Root, path));

    internal void Report(string file, string message, DiagnosticSeverity severity = DiagnosticSeverity.Error) =>
        problems.TryAdd((Relative(file), message), severity);

    // A configuration file's object, or null when there is none or it cannot be used. The
    // second case has been reported.
    private JsonElement? Read(string path, bool comments)
    {
        if (documents.TryGetValue(path, out var known))
            return known;
        documents.Add(path, null);
        // A link can leave the project even where its own path does not.
        if (!IsOwn(path) || !File.Exists(path))
            return null;
        if (!IsWithin(Slashes(fs.CanonicalPath(path)), canonicalRoot))
        {
            Report(path, "This file is a link to a file outside the project root, which is not read.");
            return null;
        }
        readFiles.Add(Relative(path));
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path, new UTF8Encoding(false, throwOnInvalidBytes: true)), new()
            {
                AllowTrailingCommas = comments,
                CommentHandling = comments ? JsonCommentHandling.Skip : JsonCommentHandling.Disallow,
            });
            if (document.RootElement.ValueKind == JsonValueKind.Object)
                return documents[path] = document.RootElement.Clone();
            Report(path, "This configuration file is not usable: it does not hold a JSON object.");
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException or IOException or UnauthorizedAccessException)
        {
            Report(path, $"This configuration file is not usable: {error.Message}");
        }
        return null;
    }

    // ---- package.json ------------------------------------------------------------------

    // The package whose manifest is directly in the directory, or null.
    internal PackageManifest? PackageAt(string directory)
    {
        if (packages.TryGetValue(directory, out var known))
            return known;
        var json = Read(directory + "/package.json", comments: false);
        return packages[directory] = json is { } manifest ? new(directory, manifest) : null;
    }

    // The nearest package.json at or around a directory decides its package. An unusable one
    // still ends the search: nothing further out speaks for its files.
    internal PackageManifest? PackageAround(string directory)
    {
        foreach (var around in Around(directory))
            if (PackageAt(around) is { } package)
                return package;
            else if (File.Exists(around + "/package.json"))
                return null;
        return null;
    }

    // The packages a manifest's `workspaces` names, by name.
    internal ILookup<string, PackageManifest> Workspaces(PackageManifest owner)
    {
        if (workspaces.TryGetValue(owner.Directory, out var known))
            return known;
        var members = new SortedDictionary<string, PackageManifest>(StringComparer.Ordinal);
        var declared = PackageManifest.Field(owner.Json, "workspaces");
        if (declared is { ValueKind: JsonValueKind.Object } options)
            declared = PackageManifest.Field(options, "packages");
        if (declared is { } value)
        {
            if (Strings(value) is not { } patterns)
                Report(owner.Directory + "/package.json", "`workspaces` must be an array of path patterns.");
            else
            {
                foreach (var pattern in patterns)
                {
                    var excluded = pattern.StartsWith('!');
                    foreach (var directory in Expand(owner.Directory, (excluded ? pattern[1..] : pattern).Split('/',
                        StringSplitOptions.RemoveEmptyEntries), 0))
                        if (excluded)
                            members.Remove(directory);
                        else if (PackageAt(directory) is { Name: not null } member)
                            members[directory] = member;
                }
            }
        }
        var result = members.Values.ToLookup(static member => member.Name!, StringComparer.Ordinal);
        foreach (var same in result.Where(static same => same.Count() > 1))
            Report(owner.Directory + "/package.json", $"Several workspace packages are named '{same.Key}': " +
                $"{string.Join(", ", same.Select(package => Relative(package.Directory)))}. An import of that name stays unresolved.");
        return workspaces[owner.Directory] = result;
    }

    // The project's directories a workspace pattern names. Installed packages are never members.
    private IEnumerable<string> Expand(string directory, string[] segments, int next)
    {
        for (; next < segments.Length && !segments[next].Contains('*') && !segments[next].Contains('?'); next++)
            directory = Combine(directory, segments[next]);
        if (!IsWithin(directory, Root) || !Directory.Exists(directory))
            yield break;
        if (next == segments.Length)
        {
            yield return directory;
            yield break;
        }
        var deep = segments[next] == "**";
        if (deep)
            foreach (var found in Expand(directory, segments, next + 1))
                yield return found;
        var name = deep ? null : new PathPattern(segments[next]);
        foreach (var child in new DirectoryInfo(directory).EnumerateDirectories()
            .Where(static child => child.Name != "node_modules" && child.LinkTarget is null)
            .Select(static child => child.Name).Order(StringComparer.Ordinal))
            if (name is null ? !child.StartsWith('.') : name.Matches(child))
                foreach (var found in Expand(directory + "/" + child, segments, deep ? next : next + 1))
                    yield return found;
    }

    // ---- tsconfig ----------------------------------------------------------------------

    // The configuration that governs a source: the nearest tsconfig.json at or around it that
    // selects it, or that references a project selecting it. `Usable` is false when an
    // unusable file is met first, for what governs the source is then unknown.
    internal (TypeScriptConfig? Config, bool Usable) Governing(string source)
    {
        foreach (var directory in Around(DirectoryOf(source)))
        {
            var path = directory + "/tsconfig.json";
            if (!File.Exists(path))
                continue;
            if (Config(path) is null)
                return (null, false);
            foreach (var config in WithReferences(path))
                if (config.Selects(source))
                    return (config, true);
        }
        return (null, true);
    }

    // A configuration and, in declared order, the projects it references.
    internal IEnumerable<TypeScriptConfig> WithReferences(string path)
    {
        var seen = new HashSet<string>(PathComparer) { path };
        var pending = new Queue<string>([path]);
        while (pending.TryDequeue(out var next))
        {
            if (Config(next) is not { } config)
                continue;
            yield return config;
            foreach (var reference in config.References)
                if (seen.Add(reference))
                    pending.Enqueue(reference);
        }
    }

    internal TypeScriptConfig? Config(string path)
    {
        if (configs.TryGetValue(path, out var known))
            return known;
        var settings = Settings(path, default);
        return configs[path] = settings is null ? null : new(path, settings, References(path));
    }

    private List<string> References(string path)
    {
        var result = new List<string>();
        if (Read(path, comments: true) is not { } json || PackageManifest.Field(json, "references") is not { ValueKind: JsonValueKind.Array } references)
            return result;
        foreach (var reference in references.EnumerateArray())
        {
            if (PackageManifest.Text(reference, "path") is not { } name)
            {
                Report(path, "Each of `references` must have a `path`.");
                continue;
            }
            // A reference names a configuration file, or a directory with a tsconfig.json.
            var target = Combine(DirectoryOf(path), name);
            if (!target.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                target += "/tsconfig.json";
            if (IsWithin(target, Root) && File.Exists(target))
                result.Add(target);
            else
                Report(path, $"The referenced project '{name}' is not a configuration file inside the project root.");
        }
        return result;
    }

    // Every setting with the directory of the file that writes it, for a relative path belongs
    // to that file. Later bases override earlier ones, and the file overrides its bases.
    private Dictionary<string, ConfigSetting>? Settings(string path, ReadingChain within)
    {
        if (within.Contains(path))
        {
            Report(path, "`extends` leads back to this file.");
            return null;
        }
        if (Read(path, comments: true) is not { } json)
            return null;
        var directory = DirectoryOf(path);
        var settings = new Dictionary<string, ConfigSetting>(StringComparer.Ordinal);
        if (PackageManifest.Field(json, "extends") is { } extends)
        {
            if ((extends.ValueKind == JsonValueKind.String ? [extends.GetString()!] : Strings(extends)) is not { } bases)
                return Unusable("`extends` must be a string or an array of strings.");
            foreach (var name in bases)
            {
                if (BaseConfig(directory, name) is not { } found)
                {
                    if (IsPathName(name))
                        return Unusable($"`extends` names '{name}', which is not a file inside the project root.");
                    // Only the project's own files are read, never an installed package.
                    Report(path, $"`extends` names '{name}', which is not one of the project's own packages. " +
                        "It is not read, and only the settings written in the project's files apply.", DiagnosticSeverity.Warning);
                    continue;
                }
                // The unusable base has its own diagnostic; this one says what else it affects.
                if (Settings(found, within.Push(path)) is not { } inherited)
                    return Unusable($"`extends` names '{name}', which is not usable.");
                foreach (var (key, setting) in inherited)
                    settings[key] = setting;
            }
        }
        foreach (var key in new[] { "files", "include", "exclude" })
            if (PackageManifest.Field(json, key) is { } list)
            {
                if (Strings(list) is null)
                    return Unusable($"`{key}` must be an array of strings.");
                settings[key] = new(list, directory);
            }
        if (PackageManifest.Field(json, "compilerOptions") is { } options)
        {
            if (options.ValueKind != JsonValueKind.Object)
                return Unusable("`compilerOptions` must be an object.");
            foreach (var option in options.EnumerateObject())
            {
                if (option.Value.ValueKind == JsonValueKind.Null)
                {
                    settings.Remove(option.Name);
                    continue;
                }
                var expected = option.Name switch
                {
                    "baseUrl" or "rootDir" or "outDir" or "declarationDir" or "module" or "moduleResolution" =>
                        option.Value.ValueKind == JsonValueKind.String ? null : "a string",
                    "composite" or "resolvePackageJsonExports" =>
                        option.Value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "true or false",
                    "customConditions" => Strings(option.Value) is not null ? null : "an array of strings",
                    "paths" => option.Value.ValueKind == JsonValueKind.Object && option.Value.EnumerateObject().All(static entry =>
                        entry.Name.Count(static c => c == '*') <= 1 && Strings(entry.Value) is { } targets &&
                        targets.All(static target => target.Count(static c => c == '*') <= 1))
                        ? null : "an object of arrays of strings, each with at most one `*`",
                    _ => null,
                };
                if (expected is not null)
                    return Unusable($"`compilerOptions.{option.Name}` must be {expected}.");
                settings[option.Name] = new(option.Value, directory);
            }
        }
        return settings;

        Dictionary<string, ConfigSetting>? Unusable(string message)
        {
            Report(path, message);
            return null;
        }
    }

    private static bool IsPathName(string name) => name is "." or ".." || name.StartsWith("./", StringComparison.Ordinal) ||
        name.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(name);

    private string? BaseConfig(string directory, string name)
    {
        if (IsPathName(name))
            return ConfigFile(Combine(directory, name));
        // A shared configuration can be a package of the project's own.
        var (package, rest) = ProjectModules.SplitPackageName(name);
        if (package is null || ProjectModules.OwnPackage(this, directory, package).Package is not { } own)
            return null;
        return ConfigFile(rest.Length != 0 ? Combine(own.Directory, rest)
            : Combine(own.Directory, own.Text("tsconfig") ?? "tsconfig.json"));

        string? ConfigFile(string path) =>
            !IsWithin(path, Root) ? null : File.Exists(path) ? path : File.Exists(path + ".json") ? path + ".json" : null;
    }

    internal static string[]? Strings(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(static item => item.ValueKind == JsonValueKind.String)
            ? [.. value.EnumerateArray().Select(static item => item.GetString()!)] : null;
}

// A path pattern of a `workspaces`, `include` or `exclude` list. `*` and `?` stay within one
// segment, and a `**` segment stands for any number of directories.
internal sealed class PathPattern(string pattern)
{
    private readonly string[] segments = pattern.Split('/');

    internal bool Matches(string path) => Matches(path.Split('/'));

    // Whether the pattern names the path or a directory around it.
    internal bool Contains(string path)
    {
        var parts = path.Split('/');
        for (var length = parts.Length; length > 0; length--)
            if (Matches(parts.AsSpan(0, length)))
                return true;
        return false;
    }

    private bool Matches(ReadOnlySpan<string> path) =>
        Wildcard<string>(segments, path, static segment => segment == "**", static (segment, part) =>
            Wildcard<char>(segment, part, static c => c == '*', static (expected, actual) => expected == '?' || (OperatingSystem.IsWindows()
                ? char.ToUpperInvariant(expected) == char.ToUpperInvariant(actual) : expected == actual)));

    // Going back only to the last wildcard passed keeps this within pattern times text.
    private static bool Wildcard<T>(ReadOnlySpan<T> pattern, ReadOnlySpan<T> text, Func<T, bool> isWildcard, Func<T, T, bool> same)
    {
        int next = 0, at = 0, wildcard = -1, resume = 0;
        while (at < text.Length)
        {
            if (next < pattern.Length && isWildcard(pattern[next]))
                (wildcard, resume) = (next++, at);
            else if (next < pattern.Length && same(pattern[next], text[at]))
                (next, at) = (next + 1, at + 1);
            else if (wildcard >= 0)
                (next, at) = (wildcard + 1, ++resume);
            else
                return false;
        }
        while (next < pattern.Length && isWildcard(pattern[next]))
            next++;
        return next == pattern.Length;
    }
}

// A configured value and the directory of the file that writes it.
internal readonly record struct ConfigSetting(JsonElement Value, string Directory);

// The files an `extends` chain is reading.
internal readonly record struct ReadingChain(System.Collections.Immutable.ImmutableList<string>? Paths)
{
    internal bool Contains(string path) => Paths?.Contains(path, ProjectConfiguration.PathComparer) == true;
    internal ReadingChain Push(string path) => new((Paths ?? []).Add(path));
}

internal sealed class PackageManifest(string directory, JsonElement json)
{
    internal string Directory { get; } = directory;
    internal JsonElement Json { get; } = json;
    internal string? Name { get; } = Text(json, "name");

    internal string? Text(string name) => Text(Json, name);

    internal static JsonElement? Field(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    internal static string? Text(JsonElement json, string name) =>
        Field(json, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
}

// One tsconfig file with its bases applied.
internal sealed class TypeScriptConfig
{
    private const string OwnDirectory = "${configDir}";
    private readonly Dictionary<string, ConfigSetting> settings;
    private readonly string directory;
    private readonly HashSet<string>? files;
    private readonly List<PathPattern> include;
    private readonly List<PathPattern> exclude;

    internal TypeScriptConfig(string path, Dictionary<string, ConfigSetting> settings, List<string> references)
    {
        this.settings = settings;
        directory = ProjectConfiguration.DirectoryOf(path);
        References = references;
        OutDir = PathOf("outDir");
        DeclarationDir = PathOf("declarationDir") ?? OutDir;
        // A composite project's root is its own directory unless it says otherwise. Any other
        // project's undeclared root depends on its whole program, so nothing is inferred.
        RootDir = PathOf("rootDir") ?? (settings.TryGetValue("composite", out var composite) &&
            composite.Value.ValueKind == JsonValueKind.True ? directory : null);
        BaseUrl = PathOf("baseUrl");
        if (settings.TryGetValue("paths", out var paths))
            Paths = [.. paths.Value.EnumerateObject().Select(entry => (entry.Name, ProjectConfiguration.Strings(entry.Value)!
                .Select(target => Absolute(target, BaseUrl ?? paths.Directory)).ToArray()))];
        Module = Text("module");
        ModuleResolution = Text("moduleResolution");
        Conditions = settings.TryGetValue("customConditions", out var conditions) ? ProjectConfiguration.Strings(conditions.Value)! : [];
        UsesExports = settings.TryGetValue("resolvePackageJsonExports", out var exports) ? exports.Value.ValueKind == JsonValueKind.True : null;
        files = settings.TryGetValue("files", out var listed) ? List("files", listed).ToHashSet(ProjectConfiguration.PathComparer) : null;
        include = settings.TryGetValue("include", out var included) ? [.. List("include", included).Select(static pattern =>
            // A last segment with neither a wildcard nor an extension names a directory.
            new PathPattern(pattern[(pattern.LastIndexOf('/') + 1)..].AsSpan().IndexOfAny('*', '?', '.') < 0 ? pattern + "/**/*" : pattern))]
            : files is null ? [new PathPattern(directory + "/**/*")] : [];
        exclude = [.. (settings.TryGetValue("exclude", out var excluded) ? List("exclude", excluded)
            : new[] { directory + "/**/node_modules", directory + "/**/bower_components", directory + "/**/jspm_packages", OutDir, DeclarationDir }
                .OfType<string>()).Select(static pattern => new PathPattern(pattern))];

        IEnumerable<string> List(string name, ConfigSetting setting) =>
            ProjectConfiguration.Strings(setting.Value)!.Select(item => Absolute(item, setting.Directory));
        string? Text(string name) => settings.TryGetValue(name, out var setting) ? setting.Value.GetString() : null;
    }

    internal IReadOnlyList<string> References { get; }
    internal string? BaseUrl { get; }
    internal string? RootDir { get; }
    internal string? OutDir { get; }
    internal string? DeclarationDir { get; }
    internal string? Module { get; }
    internal string? ModuleResolution { get; }
    internal string[] Conditions { get; }
    internal bool? UsesExports { get; }
    internal (string Pattern, string[] Targets)[] Paths { get; } = [];

    // Whether the project's `files`, `include` and `exclude` select a source.
    internal bool Selects(string source) => files?.Contains(source) == true ||
        include.Any(pattern => pattern.Matches(source)) && !exclude.Any(pattern => pattern.Contains(source));

    private string? PathOf(string name) =>
        settings.TryGetValue(name, out var setting) ? Absolute(setting.Value.GetString()!, setting.Directory) : null;

    // ${configDir} is the directory of this file, wherever a base writes it.
    private string Absolute(string path, string origin) => path.StartsWith(OwnDirectory, StringComparison.OrdinalIgnoreCase)
        ? ProjectConfiguration.Combine(directory, "." + path[OwnDirectory.Length..]) : ProjectConfiguration.Combine(origin, path);
}
