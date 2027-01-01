using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.Hil;

// The files of one directory of TypeScript, the declarations of the packages they import, and TypeScript's own library.
internal sealed partial class ProjectSources
{
    private static readonly string[] Endings = [".ts", ".tsx", ".d.ts", "/index.ts", "/index.tsx", "/index.d.ts"];
    private static readonly string[] ScriptEndings = [".js", ".jsx", ".mjs", ".cjs", "/index.js"];
    private readonly Dictionary<string, string> files = new(StringComparer.Ordinal);
    private readonly List<string> order = [];
    private readonly Dictionary<string, List<(string Pattern, string[] Targets)>?> paths = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string?> libraries = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, string), string?> found = [];
    private readonly Dictionary<string, string> places = new(StringComparer.Ordinal);
    private readonly string root;
    private readonly IReadOnlyList<string> packages;
    private readonly IReadOnlyDictionary<string, string> workspace;
    private readonly HashSet<string> own;
    private readonly string[] conditions = [];
    // Where what JSX becomes comes from.
    private readonly string elements = "react";

    // `workspace` is where the packages of the repository are, by name. A file of one that is imported gives its types,
    // and is not a file of this project.
    internal ProjectSources(string root, IReadOnlyList<string> packages, IEnumerable<string> ownFiles, IReadOnlyDictionary<string, string>? workspace = null, string? package = null, IReadOnlyList<string>? declarations = null)
    {
        (this.root, this.packages, this.workspace) = (Path.GetFullPath(root), packages, workspace ?? new Dictionary<string, string>());
        if (workspace is null)
            foreach (var project in Directory.EnumerateFiles(this.root, "*.rproj", SearchOption.AllDirectories))
                libraries.TryAdd(Path.GetFileNameWithoutExtension(project), Path.GetDirectoryName(project));
        own = [.. ownFiles];
        foreach (var file in own.OrderBy(static file => file.EndsWith(".d.ts", StringComparison.Ordinal)).ThenBy(static file => file, StringComparer.Ordinal))
            Add(file);
        // Every project has the names of the runtime it is for.
        if (workspace is not null && packages.Select(static place => Path.Combine(place, "@types/node/index.d.ts")).FirstOrDefault(File.Exists) is { } node)
            Add(Path.GetFullPath(node));
        if (workspace is not null && File.Exists(Path.Combine(this.root, "deno.json")) && Package(Path.Combine(this.root, "deno.json"), "@types/deno") is { } deno)
            Add(deno);
        // What it has without importing it: what its settings name, and the types it asks for.
        if (package is not null)
        {
            var (named, near) = Around(package, declarations ?? []);
            foreach (var one in near) Add(one);
            foreach (var one in (named.Count > 0 ? named : Typed(package).Concat(Typed(this.root))).Distinct())
                if (Find(Path.Combine(package, "package.json"), one) is { } ambient && ambient.EndsWith(".ts", StringComparison.Ordinal))
                    Add(ambient);
            var given = Settings(package).ToList();
            elements = given.Select(static one => one.Json.TryGetProperty("compilerOptions", out var options) && options.ValueKind == JsonValueKind.Object && options.TryGetProperty("jsxImportSource", out var source) && source.ValueKind == JsonValueKind.String ? source.GetString() : null).FirstOrDefault(static source => source is not null) ?? elements;
            conditions = [.. given.SelectMany(static one => Texts(one.Json, "customConditions")).Distinct()];
        }
        // What the files name in turn, which is where the packages' declarations come from.
        for (var next = 0; next < order.Count; next++)
        {
            var text = files[order[next]];
            foreach (Match import in Imports().Matches(text))
                if (Find(order[next], import.Groups["name"].Value) is { } file)
                    Add(file);
            // What JSX becomes is imported without being written.
            if (order[next].EndsWith(".tsx", StringComparison.Ordinal) && Find(order[next], elements + "/jsx-runtime") is { } runtime)
                Add(runtime);
            if (order[next].EndsWith(".d.ts", StringComparison.Ordinal) || own.Contains(order[next]))
                foreach (Match reference in References().Matches(text))
                    if ((reference.Groups["path"] is { Success: true } path ? Exact(Path.GetFullPath(path.Value, Path.GetDirectoryName(order[next])!)) : Package(order[next], reference.Groups["types"].Value)) is { } file)
                        Add(Path.GetFullPath(file));
        }
    }

    // The settings beside a package and around it, up to the repository's own.
    private IEnumerable<(string Directory, JsonElement Json)> Settings(string package)
    {
        for (var at = package; at is not null && at.StartsWith(root, StringComparison.Ordinal); at = Path.GetDirectoryName(at))
            foreach (var file in Directory.EnumerateFiles(at, "tsconfig*.json").Order(StringComparer.Ordinal))
                if (Json(file) is { } json) yield return (at, json);
    }

    // A list of texts in the settings, by its name.
    private static IEnumerable<string> Texts(JsonElement json, string name) =>
        (json.TryGetProperty(name, out var own) || json.TryGetProperty("compilerOptions", out var options) && options.ValueKind == JsonValueKind.Object && options.TryGetProperty(name, out own)) && own.ValueKind == JsonValueKind.Array
            ? own.EnumerateArray().Where(static one => one.ValueKind == JsonValueKind.String).Select(static one => one.GetString()!) : [];

    // The packages of types and the declaration files that those settings name.
    private (List<string> Types, List<string> Files) Around(string package, IReadOnlyList<string> declarations)
    {
        var (types, near) = (new List<string>(), new HashSet<string>(StringComparer.Ordinal));
        foreach (var (directory, json) in Settings(package))
        {
            types.AddRange(Texts(json, "types"));
            foreach (var pattern in Texts(json, "include").Concat(Texts(json, "files")))
            {
                var place = Path.GetFullPath(pattern, directory);
                var isPlace = !pattern.Contains('*', StringComparison.Ordinal);
                var wanted = new Regex("^" + Regex.Escape(place).Replace(@"\*\*/", "(?:.*/)?", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal) + (isPlace && !place.EndsWith(".ts", StringComparison.Ordinal) || pattern.EndsWith('*') && !pattern.EndsWith("**/*", StringComparison.Ordinal) ? "(?:/.*)?$" : "$"));
                near.UnionWith(declarations.Where(file => wanted.IsMatch(file)));
            }
        }
        return (types, [.. near.Order(StringComparer.Ordinal)]);
    }

    private static readonly string[] Asked = ["dependencies", "devDependencies"];

    // The packages of types only that a package asks for.
    private static IEnumerable<string> Typed(string package) => Json(Path.Combine(package, "package.json")) is not { } json ? [] : Asked
        .Where(field => json.TryGetProperty(field, out var asked) && asked.ValueKind == JsonValueKind.Object).SelectMany(field => json.GetProperty(field).EnumerateObject()).Where(static one => one.Name.StartsWith("@types/", StringComparison.Ordinal)).Select(static one => one.Name);

    internal ImmutableArray<TypeScriptSourceFile> Files => Given(static _ => true);
    // The project's own, and what it only takes types from.
    internal ImmutableArray<TypeScriptSourceFile> Own => Given(own.Contains);
    internal ImmutableArray<TypeScriptSourceFile> Imported => Given(path => !own.Contains(path));
    private ImmutableArray<TypeScriptSourceFile> Given(Func<string, bool> isWanted) => [.. order.Where(isWanted).Select(path => new TypeScriptSourceFile(Logical(path), files[path]) { Format = FormatOf(path) })];
    internal int OwnFiles => own.Count(static path => !IsDeclaration(path));
    internal bool IsOwn(string logical) => own.Contains(places[logical]);
    internal static bool IsDeclaration(string path) => path.EndsWith(".d.ts", StringComparison.Ordinal) || path.EndsWith(".d.mts", StringComparison.Ordinal) || path.EndsWith(".d.cts", StringComparison.Ordinal);

    // Whether files of JavaScript are sources too.
    internal static bool WithJavaScript { get; set; }
    internal static bool IsJavaScript(string path) => Path.GetExtension(path) is ".js" or ".jsx" or ".mjs" or ".cjs";

    // Node goes by the `type` of the nearest package. Without a package a file is a script.
    private static JavaScriptFormat FormatOf(string path)
    {
        if (Path.GetExtension(path) is ".cjs") return JavaScriptFormat.CommonJs;
        if (Path.GetExtension(path) is ".mjs") return JavaScriptFormat.Module;
        if (!IsJavaScript(path)) return JavaScriptFormat.Unsaid;
        for (var directory = Path.GetDirectoryName(path); directory is not null; directory = Path.GetDirectoryName(directory))
            if (Json(Path.Combine(directory, "package.json")) is { } package)
                return package.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "module" ? JavaScriptFormat.Module : JavaScriptFormat.CommonJs;
        return JavaScriptFormat.Unsaid;
    }

    // The sources in a directory, those of its installed and built packages left out.
    internal static IEnumerable<string> Sources(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
            if ((Path.GetExtension(file) is ".ts" or ".tsx" or ".mts" or ".cts" || WithJavaScript && IsJavaScript(file)) && new FileInfo(file).LinkTarget is null) yield return file;
        foreach (var inner in Directory.EnumerateDirectories(directory))
            if (Path.GetFileName(inner) is not ("node_modules" or "dist" or "build" or ".git") && new DirectoryInfo(inner).LinkTarget is null)
                foreach (var file in Sources(inner)) yield return file;
    }

    internal static IEnumerable<string> Manifests(string directory)
    {
        foreach (var name in new[] { "package.json", "deno.json" })
            if (Path.Combine(directory, name) is var own && File.Exists(own)) yield return own;
        foreach (var inner in Directory.EnumerateDirectories(directory))
            if (Path.GetFileName(inner) is not ("node_modules" or "dist" or "build" or ".git") && new DirectoryInfo(inner).LinkTarget is null)
                foreach (var manifest in Manifests(inner)) yield return manifest;
    }

    [GeneratedRegex(@"(?:\bfrom|\bimport|\bimport\s*\(|\brequire\s*\()\s*['""](?<name>[^'""\r\n]+)['""]")]
    private static partial Regex Imports();

    [GeneratedRegex(@"^///\s*<reference\s+(?:path=""(?<path>[^""]+)""|types=""(?<types>[^""]+)"")", RegexOptions.Multiline)]
    private static partial Regex References();

    private void Add(string path)
    {
        if (files.ContainsKey(path)) return;
        files.Add(path, path.EndsWith(JsonTypes, StringComparison.Ordinal) && !File.Exists(path) ? Described(path[..^JsonTypes.Length] + ".json") : File.ReadAllText(path));
        places[Logical(path)] = path;
        order.Add(path);
    }

    // The path the analysis knows a file by: from the project's root, or from the directory its packages are in.
    private string Logical(string path)
    {
        path = path.Replace(Path.DirectorySeparatorChar, '/');
        if (path.StartsWith(root.Replace(Path.DirectorySeparatorChar, '/') + "/", StringComparison.Ordinal))
            return path[(root.Length + 1)..];
        // One package can be installed in more than one of the places.
        for (var at = 0; at < packages.Count; at++)
            if (Path.GetFullPath(packages[at]).Replace(Path.DirectorySeparatorChar, '/') is var place && path.StartsWith(place + "/", StringComparison.Ordinal))
                return $"installed{at}/node_modules{path[place.Length..]}";
        return "outside" + path.Replace(':', '_');
    }

    internal TypeScriptModuleTarget Resolve(string from, string specifier, TypeScriptImportMode mode) =>
        Find(places[from], specifier) is { } file ? files.ContainsKey(file) ? TypeScriptModuleTarget.At(Logical(file)) : TypeScriptModuleTarget.Unresolved : TypeScriptModuleTarget.Undeclared;

    private string? Find(string from, string specifier)
    {
        if (found.TryGetValue((from, specifier), out var known)) return known;
        string? file;
        if (specifier.StartsWith('.') && specifier.EndsWith(".json", StringComparison.Ordinal)) file = Path.GetFullPath(specifier, Path.GetDirectoryName(from)!) is var data && File.Exists(data) ? data[..^5] + JsonTypes : null;
        else if (specifier.StartsWith('#')) file = Mapped(from, specifier) ?? Inside(from, specifier);
        else if (specifier.StartsWith('.')) file = Exact(Path.GetFullPath(specifier, Path.GetDirectoryName(from)!));
        else if (Mapped(from, specifier) is { } mapped) file = mapped;
        else if (specifier.Split('/', 2) is [var name, var rest] && libraries.TryGetValue(name, out var library) && library is not null) file = Exact(Path.Combine(library, rest));
        else file = Package(from, specifier);
        return found[(from, specifier)] = file is null ? null : Path.GetFullPath(file);
    }

    // ---- data --------------------------------------------------------------------------------

    // What TypeScript makes of an imported JSON file: a value of the type that it shows.
    private const string JsonTypes = ".json.d.ts";

    private static string Described(string path)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path), new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return $"declare const value: {TypeOf(json.RootElement, 0)};\nexport = value;\n";
        }
        catch (JsonException)
        {
            return "declare const value: unknown;\nexport = value;\n";
        }
    }

    private static string TypeOf(JsonElement value, int depth) => value.ValueKind switch
    {
        _ when depth > 20 => "unknown",
        JsonValueKind.Object => "{ " + string.Concat(value.EnumerateObject().DistinctBy(static member => member.Name).Select(member => $"{JsonSerializer.Serialize(member.Name)}: {TypeOf(member.Value, depth + 1)}; ")) + "}",
        JsonValueKind.Array => value.EnumerateArray().Select(item => TypeOf(item, depth + 1)).Distinct().Take(50).ToList() is { Count: > 0 } items ? $"({string.Join(" | ", items)})[]" : "never[]",
        JsonValueKind.String => "string",
        JsonValueKind.Number => "number",
        JsonValueKind.True or JsonValueKind.False => "boolean",
        _ => "null",
    };

    // The file a path names, with or without its ending; `x.js` is what `x.ts` becomes.
    private static string? Exact(string path)
    {
        if (File.Exists(path) && (path.EndsWith(".ts", StringComparison.Ordinal) || path.EndsWith(".tsx", StringComparison.Ordinal) || path.EndsWith(".mts", StringComparison.Ordinal) || path.EndsWith(".cts", StringComparison.Ordinal))) return path;
        foreach (var (written, meant) in new[] { (".mjs", ".d.mts"), (".cjs", ".d.cts"), (".js", ".ts"), (".js", ".tsx"), (".js", ".d.ts"), (".jsx", ".tsx") })
            if (path.EndsWith(written, StringComparison.Ordinal) && File.Exists(path[..^written.Length] + meant)) return path[..^written.Length] + meant;
        if (Endings.Select(ending => path + ending).FirstOrDefault(File.Exists) is { } found) return found;
        if (WithJavaScript && (IsJavaScript(path) && File.Exists(path) ? path : ScriptEndings.Select(ending => path + ending).FirstOrDefault(File.Exists)) is { } script) return script;
        // What is built from sources that are here is those sources.
        if (path.Contains("/node_modules/", StringComparison.Ordinal)) return null;
        foreach (var output in new[] { "/dist/", "/lib/", "/build/", "/es/", "/esm/" })
            if (path.LastIndexOf(output, StringComparison.Ordinal) is >= 0 and var built)
            {
                var made = path[(built + output.Length)..];
                foreach (var ending in new[] { ".d.ts", ".d.mts", ".d.cts", ".mjs", ".cjs", ".js" })
                    if (made.EndsWith(ending, StringComparison.Ordinal))
                    {
                        made = made[..^ending.Length];
                        break;
                    }
                // `dist/types/x` is made from `src/x` or `lib/x`, and `dist/x` can be from `src/exports/x`.
                for (var rest = made; ; rest = rest[(rest.IndexOf('/', StringComparison.Ordinal) + 1)..])
                {
                    if ((Exact(path[..built] + "/src/exports/" + rest) ?? Exact(path[..built] + "/src/" + rest) ?? (output == "/lib/" ? null : Exact(path[..built] + "/lib/" + rest))) is { } source) return source;
                    if (!rest.Contains('/', StringComparison.Ordinal)) break;
                }
            }
        return null;
    }

    // ---- tsconfig `paths` --------------------------------------------------------------------

    private string? Mapped(string from, string specifier)
    {
        for (var directory = Path.GetDirectoryName(from); directory is not null && directory.StartsWith(root, StringComparison.Ordinal); directory = Path.GetDirectoryName(directory))
        {
            foreach (var (pattern, targets) in PathsAt(directory) ?? [])
            {
                var star = pattern.IndexOf('*', StringComparison.Ordinal);
                if (star < 0 ? pattern != specifier : !specifier.StartsWith(pattern[..star], StringComparison.Ordinal)) continue;
                foreach (var target in targets)
                    if (Exact(star < 0 ? target : target.Replace("*", specifier[star..], StringComparison.Ordinal)) is { } file) return file;
            }
        }
        return null;
    }

    private List<(string, string[])>? PathsAt(string directory)
    {
        if (paths.TryGetValue(directory, out var known)) return known;
        List<(string, string[])> all = [];
        foreach (var config in Directory.EnumerateFiles(directory, "tsconfig*.json"))
        {
            if (Json(config) is not { } json || !json.TryGetProperty("compilerOptions", out var options) || options.ValueKind != JsonValueKind.Object) continue;
            var hasBase = options.TryGetProperty("baseUrl", out var baseUrl) && baseUrl.ValueKind == JsonValueKind.String;
            var from = hasBase ? Path.GetFullPath(baseUrl.GetString()!, directory) : directory;
            if (options.TryGetProperty("paths", out var declared) && declared.ValueKind == JsonValueKind.Object)
                foreach (var entry in declared.EnumerateObject().Where(static entry => entry.Value.ValueKind == JsonValueKind.Array))
                    all.Add((entry.Name, [.. entry.Value.EnumerateArray().Where(static target => target.ValueKind == JsonValueKind.String).Select(target => Path.GetFullPath(target.GetString()!, from))]));
            // With a `baseUrl` any name can be a path from there.
            if (hasBase) all.Add(("*", [Path.Combine(from, "*")]));
        }
        return paths[directory] = all.Count == 0 ? null : all;
    }

    // The object in a configuration file, or null where it cannot be read as one.
    private static JsonElement? Json(string path)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path), new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            return json.RootElement.ValueKind == JsonValueKind.Object ? json.RootElement.Clone() : null;
        }
        catch (Exception error) when (error is JsonException or IOException)
        {
            return null;
        }
    }

    // The options of the nearest tsconfig.json at or around a directory, with those it extends: a file, or a package of the
    // repository or of `packages`. One that only refers to other projects has the options of the first of them that is not
    // for tests. IsWhole says that they are written, and all of what they extend was there to be read.
    internal static (Dictionary<string, JsonElement> Written, bool IsWhole) Options(string directory, string root, IReadOnlyDictionary<string, string> workspace, IReadOnlyList<string> packages)
    {
        for (var at = directory; at is not null && at.StartsWith(root, StringComparison.Ordinal); at = Path.GetDirectoryName(at))
            if (File.Exists(Path.Combine(at, "tsconfig.json")))
            {
                var isWhole = true;
                return (Settings(Path.Combine(at, "tsconfig.json"), 0, workspace, packages, ref isWhole), isWhole);
            }
        return ([], false);
    }

    private static Dictionary<string, JsonElement> Settings(string path, int depth, IReadOnlyDictionary<string, string> workspace, IReadOnlyList<string> packages, ref bool isWhole)
    {
        Dictionary<string, JsonElement> all = new(StringComparer.Ordinal);
        if (depth > 10 || Json(path) is not { } json)
        {
            isWhole = false;
            return all;
        }
        var directory = Path.GetDirectoryName(path)!;
        if (json.TryGetProperty("references", out var references) && references.ValueKind == JsonValueKind.Array)
        {
            var projects = references.EnumerateArray().Where(static one => one.ValueKind == JsonValueKind.Object && one.TryGetProperty("path", out var to) && to.ValueKind == JsonValueKind.String)
                .Select(one => Path.GetFullPath(one.GetProperty("path").GetString()!, directory)).Select(static to => Directory.Exists(to) ? Path.Combine(to, "tsconfig.json") : to).Where(File.Exists).ToList();
            if (projects.Find(to => Path.GetRelativePath(directory, to) is var near && !near.Contains("test", StringComparison.OrdinalIgnoreCase) && !near.Contains("spec", StringComparison.OrdinalIgnoreCase)) is { } first && first != path)
            {
                var others = true;
                foreach (var (name, value) in Settings(first, depth + 1, workspace, packages, ref others)) all[name] = value;
            }
        }
        if (json.TryGetProperty("extends", out var extends))
            foreach (var one in extends.ValueKind == JsonValueKind.Array ? extends.EnumerateArray().ToList() : [extends])
                if (one.ValueKind == JsonValueKind.String && Extended(one.GetString()!, directory, workspace, packages) is { } named)
                    foreach (var (name, value) in Settings(named, depth + 1, workspace, packages, ref isWhole)) all[name] = value;
                else isWhole = false;
        if (json.TryGetProperty("compilerOptions", out var options) && options.ValueKind == JsonValueKind.Object)
            foreach (var option in options.EnumerateObject()) all[option.Name] = option.Value;
        return all;
    }

    private static string? Extended(string name, string directory, IReadOnlyDictionary<string, string> workspace, IReadOnlyList<string> packages)
    {
        IEnumerable<string> places = [Path.GetFullPath(name, directory)];
        if (!name.StartsWith('.') && !name.StartsWith('/'))
        {
            var parts = name.Split('/');
            var length = Math.Min(parts.Length, name.StartsWith('@') ? 2 : 1);
            var (package, rest) = (string.Join('/', parts[..length]), string.Join('/', parts[length..]));
            places = (workspace.TryGetValue(package, out var near) ? new[] { near } : []).Concat(packages.Select(place => Path.Combine(place, package))).Select(place => Path.Combine(place, rest));
        }
        return places.SelectMany(static place => new[] { place, place + ".json", Path.Combine(place, "tsconfig.json") }).FirstOrDefault(File.Exists);
    }

    // ---- packages ----------------------------------------------------------------------------

    private string? Package(string from, string specifier)
    {
        var parts = specifier.Split('/');
        var length = specifier.StartsWith('@') ? 2 : 1;
        if (parts.Length < length || specifier.Contains(':', StringComparison.Ordinal)) return null;
        var (name, rest) = (string.Join('/', parts[..length]), string.Join('/', parts[length..]));
        List<string> around = [];
        for (var directory = Path.GetDirectoryName(from); directory is not null; directory = Path.GetDirectoryName(directory))
            around.Add(Path.Combine(directory, "node_modules"));
        around.AddRange(packages);
        if (workspace.TryGetValue(name, out var sibling) && (InPackage(sibling, rest, conditions) ?? Exact(Path.Combine(sibling, "src", rest))) is { } near)
            return Path.GetFullPath(near);
        foreach (var place in around)
            foreach (var package in new[] { Path.Combine(place, name), Path.Combine(place, "@types", name.TrimStart('@').Replace("/", "__", StringComparison.Ordinal)) })
                if (Directory.Exists(package) && InPackage(package, rest, conditions) is { } file)
                    return Path.GetFullPath(file);
        return null;
    }

    // `#name`: what the package around a file calls something of its own.
    private string? Inside(string from, string specifier)
    {
        for (var at = Path.GetDirectoryName(from); at is not null; at = Path.GetDirectoryName(at))
            if (Path.Combine(at, "package.json") is var manifest && File.Exists(manifest))
                return Json(manifest) is { } json && json.TryGetProperty("imports", out var imports) ? Exported(imports, specifier, conditions).Select(target => Exact(Path.GetFullPath(target, at))).FirstOrDefault(static file => file is not null) : null;
        return null;
    }

    private static string? InPackage(string package, string rest, string[] conditions)
    {
        // A package of the same repository is a link to where its sources are.
        if (new DirectoryInfo(package).ResolveLinkTarget(returnFinalTarget: true) is { } real) package = real.FullName;
        var manifest = Path.Combine(package, "package.json");
        // A package for Deno says the same in a file of another name.
        if (!File.Exists(manifest)) manifest = Path.Combine(package, "deno.json");
        if (!File.Exists(manifest)) return Exact(rest.Length == 0 ? package : Path.Combine(package, rest));
        if (Json(manifest) is not { } json) return Exact(rest.Length == 0 ? package : Path.Combine(package, rest));
        if (json.TryGetProperty("exports", out var exports) && Exported(exports, rest.Length == 0 ? "." : "./" + rest, conditions).Select(target => Exact(Path.GetFullPath(target, package))).FirstOrDefault(static file => file is not null) is { } exported)
            return exported;
        if (rest.Length > 0) return Exact(Path.Combine(package, rest));
        foreach (var field in new[] { "types", "typings", "main" })
            if (json.TryGetProperty(field, out var main) && main.ValueKind == JsonValueKind.String && Exact(Path.GetFullPath(main.GetString()!, package)) is { } found)
                return found;
        // A package that names only what it will be built into.
        return Exact(package) ?? Exact(Path.Combine(package, "src/index")) ?? Exact(Path.Combine(package, "src"));
    }

    // The files that a path of a package can stand for, the best first: one that is made when the package is built is not there.
    private static IEnumerable<string> Exported(JsonElement exports, string path, string[] conditions)
    {
        if (exports.ValueKind != JsonValueKind.Object || !exports.EnumerateObject().Any(static entry => entry.Name.StartsWith('.') || entry.Name.StartsWith('#')))
            return path == "." ? Meant(exports, conditions) : [];
        if (exports.TryGetProperty(path, out var exact)) return Meant(exact, conditions);
        return exports.EnumerateObject().SelectMany(entry => entry.Name.IndexOf('*', StringComparison.Ordinal) is >= 0 and var star && path.Length >= entry.Name.Length - 1 && path.StartsWith(entry.Name[..star], StringComparison.Ordinal) && path.EndsWith(entry.Name[(star + 1)..], StringComparison.Ordinal)
            ? Meant(entry.Value, conditions).Select(target => target.Replace("*", path[star..^(entry.Name.Length - star - 1)], StringComparison.Ordinal)) : []);
    }

    private static IEnumerable<string> Meant(JsonElement target, string[] conditions) => target.ValueKind switch
    {
        JsonValueKind.String => [target.GetString()!],
        JsonValueKind.Array => target.EnumerateArray().SelectMany(one => Meant(one, conditions)),
        JsonValueKind.Object => target.EnumerateObject().OrderBy(entry => conditions.Contains(entry.Name) ? 0 : entry.Name switch { "types" => 1, "import" or "default" or "browser" or "development" or "module" => 2, "require" or "node" => 4, _ => 3 }).SelectMany(entry => Meant(entry.Value, conditions)),
        _ => [],
    };

    internal static ImmutableArray<TypeScriptSourceFile> Library(string directory, string first) =>
        Caldril.TypeScript.Frontend.Hil.TypeScriptDeclarations.Read(directory, first);
}
