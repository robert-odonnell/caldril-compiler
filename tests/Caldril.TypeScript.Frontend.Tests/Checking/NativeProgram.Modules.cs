// Adapted from microsoft/TypeScript (502a981), tsc/internal/module/resolver.go,
// compiler/fileloader.go and core/compileroptions.go.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: C# fixture host over an in-memory program. No host file system,
// package cache, module resolution answers or diagnostic baselines.
using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

internal static partial class NativeProgram
{
    private sealed partial class Modules
    {
        private readonly JsonElement settings;
        private readonly Dictionary<string, SourceFile> sources = new(StringComparer.Ordinal);
        private readonly Dictionary<string, JsonElement> packages = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> links = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, SourceFile>> packageCopies = new(StringComparer.Ordinal);
        private readonly record struct Resolution(string Path, SourceFile? Source, string? OriginalPath = null);

        private readonly HashSet<string> uncheckedJs = new(StringComparer.Ordinal);
        private readonly Dictionary<Node, Resolution?> cache = [];
        private readonly string? module;
        private readonly string resolution;
        private readonly string pathsBase;

        internal Modules(List<SourceFile> files, JsonElement settings, JsonElement config, string resolution)
        {
            this.settings = settings;
            pathsBase = Text(settings, "pathsBasePath") ?? Text(settings, "baseUrl") ?? Text(config, "currentDirectory") ?? "/";
            module = Text(settings, "module")?.ToLowerInvariant();
            this.resolution = resolution;
            if (Field(config, "symlinks") is { ValueKind: JsonValueKind.Object } symlinks)
                foreach (var link in symlinks.EnumerateObject())
                    links.Add(link.Name.TrimEnd('/'), Combine(DirectoryOf(link.Name), link.Value.GetString()!));
            if (Field(config, "uncheckedJs") is { ValueKind: JsonValueKind.Array } scripts)
                foreach (var item in scripts.EnumerateArray())
                    uncheckedJs.Add(RealPath(item.GetString()!));
            foreach (var file in files)
                sources.Add(file.FileName, file);
            if (links.Count != 0)
                foreach (var file in files)
                    sources.TryAdd(RealPath(file.FileName), file);
            if (Field(config, "packages") is { ValueKind: JsonValueKind.Object } manifests)
                foreach (var item in manifests.EnumerateObject())
                {
                    var path = RealPath(item.Name);
                    try
                    {
                        using var json = JsonDocument.Parse(item.Value.GetString()!.TrimStart('\uFEFF'),
                            new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                        packages[path] = json.RootElement.Clone();
                    }
                    catch (JsonException)
                    {
                        // A malformed manifest still forms a package boundary.
                        packages[path] = default;
                    }
                }
            IndexPackageCopies(files);
        }

        // Program.GetSourceFiles includes only one file for each PackageId.
        // Match copies by name, version, sorted peer versions and submodule
        // path (getPackageId, readPackageJsonPeerDependencies in resolver.go).
        private void IndexPackageCopies(List<SourceFile> files)
        {
            var roots = new Dictionary<(string Name, string Version, string Peers), string>();
            foreach (var (path, manifest) in packages)
            {
                if (Text(manifest, "name") is not { } name || Text(manifest, "version") is not { } version)
                    continue;
                var root = DirectoryOf(path);
                var peers = Field(manifest, "peerDependencies");
                var marker = root.LastIndexOf("/node_modules/", StringComparison.Ordinal);
                var peerVersions = "";
                if (marker >= 0 && peers.ValueKind == JsonValueKind.Object)
                {
                    var modules = root[..(marker + "/node_modules/".Length)];
                    foreach (var peer in peers.EnumerateObject().OrderBy(static p => p.Name, StringComparer.Ordinal))
                        if (packages.TryGetValue(RealPath(modules + peer.Name + "/package.json"), out var dependency))
                            peerVersions += "+" + peer.Name + "@" + Text(dependency, "version");
                }
                var id = (name, version, peerVersions);
                if (roots.TryAdd(id, root))
                    continue;
                var previous = roots[id];
                if (!packageCopies.TryGetValue(previous, out var copies))
                    packageCopies[previous] = copies = new(StringComparer.Ordinal);
                packageCopies[root] = copies;
            }
            if (packageCopies.Count == 0)
                return;
            foreach (var source in files)
            {
                var path = RealPath(source.FileName);
                if (Copies(path, out var submodule) is { } copies)
                    copies.TryAdd(submodule, source);
            }
        }

        private Dictionary<string, SourceFile>? Copies(string path, out string submodule)
        {
            var root = Scope(DirectoryOf(path)).Root;
            submodule = path[root.Length..];
            return packageCopies.GetValueOrDefault(root);
        }

        private Resolution? Lookup(string path)
        {
            var real = RealPath(path);
            var file = sources.GetValueOrDefault(path) ?? (real != path ? sources.GetValueOrDefault(real) : null);
            if (file is null && packageCopies.Count != 0)
                file = Copies(real, out var submodule)?.GetValueOrDefault(submodule);
            if (file is not null)
                return new Resolution(file.FileName, file, real != path ? path : null);
            return uncheckedJs.Contains(real) ? new Resolution(real, null) : null;
        }

        // fileLoader.loadSourceFileMetaData considers package type in Node
        // resolution and for dependencies under node_modules.
        internal string? PackageJsonType(SourceFile file) =>
            resolution != "bundler" || file.FileName.Contains("/node_modules/", StringComparison.Ordinal)
                ? Text(Scope(DirectoryOf(file.FileName)).Manifest, "type") : null;

        internal SourceFile? Resolve(Node specifier) => ResolutionOf(specifier)?.Source;

        internal bool ResolvesTypeReference(SourceFile file, string name, bool import) =>
            new Search(this, import, javascript: false, declarationsOnly: true)
                .Resolve(DirectoryOf(file.FileName), name) is not null;

        // Probe the exact candidate. Normal resolution would also try
        // declaration substitutes and directory indices, which the pin
        // excludes from import extension suggestions.
        internal bool RelativeFileExists(Node specifier, string extension)
        {
            var directory = DirectoryOf(Utilities.GetSourceFileOfNode(specifier).FileName);
            var path = Combine(directory, specifier.Text.Replace('\\', '/')) + extension;
            var real = RealPath(path);
            return sources.ContainsKey(path) || sources.ContainsKey(real) || uncheckedJs.Contains(real) || packages.ContainsKey(real);
        }

        internal string? UncheckedJavaScript(Node specifier) =>
            ResolutionOf(specifier) is { Source: null } script ? script.Path : null;

        private Resolution? ResolutionOf(Node specifier)
        {
            if (cache.TryGetValue(specifier, out var result))
                return result;
            var file = Utilities.GetSourceFileOfNode(specifier).FileName;
            var folder = DirectoryOf(file);
            var import = ImportMode(file, specifier);
            // Search all declaration candidates before accepting an untyped JS
            // implementation, including @types in a parent node_modules folder.
            result = new Search(this, import, javascript: false).Resolve(folder, specifier.Text) ??
                new Search(this, import, javascript: true).Resolve(folder, specifier.Text);
            cache.Add(specifier, result);
            return result;
        }

        private bool ImportMode(string file, Node specifier)
        {
            var parent = specifier.Parent!;
            if (parent.Kind == Kind.LiteralType)
                parent = parent.Parent!;
            // compiler/fileloader.go:getModeForUsageLocation and
            // ast/utilities.go:IsExclusivelyTypeOnlyImportOrExport. A type
            // modifier on each named specifier does not change the mode.
            if ((parent.Kind == Kind.ImportType || parent.IsTypeOnly || parent.ImportClauseSlot?.IsTypeOnly == true) &&
                Checker.ResolutionModeOverride(parent) is { } mode)
                return mode;
            if (parent.Kind == Kind.ExternalModuleReference || parent is { Kind: Kind.CallExpression, ExpressionSlot.Text: "require" })
                return false;
            if (parent is { Kind: Kind.CallExpression, ExpressionSlot.Kind: Kind.ImportKeyword })
                return module != "commonjs";
            if (Path.GetExtension(file) is ".mts" or ".mjs")
                return true;
            if (Path.GetExtension(file) is ".cts" or ".cjs")
                return false;
            return Text(Scope(DirectoryOf(file)).Manifest, "type") switch
            {
                "module" => true,
                "commonjs" => false,
                _ => module is not ("commonjs" or "node16" or "node18" or "node20" or "nodenext"),
            };
        }

        private static JsonElement Field(JsonElement item, string key) =>
            item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) ? value : default;

        private static string? Text(JsonElement item, string key) =>
            Field(item, key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

        private (string Root, JsonElement Manifest) Scope(string folder)
        {
            foreach (var root in Ancestors(folder))
            {
                if (root.EndsWith("/node_modules/", StringComparison.Ordinal))
                    break;
                if (packages.TryGetValue(RealPath(root + "package.json"), out var manifest))
                    return (root, manifest);
            }
            return (folder, default);
        }

        private static IEnumerable<string> Ancestors(string folder)
        {
            while (true)
            {
                yield return folder;
                if (folder.Length <= 1)
                    yield break;
                folder = DirectoryOf(folder[..^1]);
            }
        }

        private string RealPath(string path)
        {
            // Resolve file and directory links. A cycle has no real path.
            for (var hop = 0; hop < links.Count; hop++)
            {
                var prefix = path;
                string? target;
                while (!links.TryGetValue(prefix, out target))
                {
                    var slash = prefix.LastIndexOf('/');
                    if (slash <= 0)
                        return path;
                    prefix = prefix[..slash];
                }
                path = target + path[prefix.Length..];
            }
            return path;
        }

        private static string DirectoryOf(string path) => path[..(path.LastIndexOf('/') + 1)];

        private static string Combine(string folder, string name)
        {
            var joined = name.StartsWith('/') || name is [_, ':', '/', ..] ? name : folder + "/" + name;
            var parts = new List<string>();
            foreach (var segment in joined.Split('/'))
                if (segment == "..")
                {
                    if (parts.Count > 0 && !(parts.Count == 1 && parts[0] is [_, ':']))
                        parts.RemoveAt(parts.Count - 1);
                }
                else if (segment is not ("" or "."))
                    parts.Add(segment);
            return (joined.StartsWith('/') ? "/" : "") + string.Join('/', parts);
        }

        private sealed class Search(Modules host, bool import, bool javascript, bool declarationsOnly = false)
        {
            private bool Esm => import && host.resolution != "bundler";
            private readonly HashSet<(string Root, string Name)> seenImports = [];

            internal Resolution? Resolve(string folder, string name, int depth = 0)
            {
                if (name.Length == 0 || depth > 32)
                    return null;
                if (name is "." or ".." || name.StartsWith("./", StringComparison.Ordinal) || name.StartsWith("../", StringComparison.Ordinal))
                    return Relative(Combine(folder, name));

                var settings = host.settings;
                if (Mapped(Field(settings, "paths"), name, host.pathsBase) is { } mapped)
                    return mapped;
                if (name.StartsWith('/') || name is [_, ':', '/', ..])
                    return Relative(Combine(folder, name));

                var (scope, manifest) = host.Scope(folder);
                if (name.StartsWith('#'))
                {
                    if (name == "#" || name.StartsWith("#/", StringComparison.Ordinal) && host.resolution == "node16" ||
                        Field(settings, "resolvePackageJsonImports").ValueKind == JsonValueKind.False)
                        return null;
                    if (!seenImports.Add((scope, name)))
                        return null;
                    return LookupMap(scope, Field(manifest, "imports"), name, depth);
                }
                var slash = name.IndexOf('/', StringComparison.Ordinal);
                if (slash >= 0 && name.StartsWith('@'))
                    slash = name.IndexOf('/', slash + 1);
                var package = slash < 0 ? name : name[..slash];
                var rest = slash < 0 ? "" : name[(slash + 1)..];
                if (Text(manifest, "name") == package && Field(manifest, "exports") is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } exports)
                    return Export(scope, exports, rest);
                var typeName = package.StartsWith('@') ? package[1..].Replace("/", "__", StringComparison.Ordinal) : package;
                foreach (var root in Ancestors(folder))
                {
                    if (root.EndsWith("/node_modules/", StringComparison.Ordinal))
                        continue;
                    var modules = root + "node_modules/";
                    if (Package(modules + package, rest) is { } dependency)
                        return dependency;
                    if (!javascript && Package(modules + "@types/" + typeName, rest) is { } types)
                        return types;
                }
                if (!javascript && Field(settings, "typeRoots") is { ValueKind: JsonValueKind.Array } typeRoots)
                {
                    var declarations = new Search(host, import, javascript: false, declarationsOnly: true);
                    foreach (var entry in typeRoots.EnumerateArray())
                    {
                        var root = entry.GetString()!.TrimEnd('/');
                        var lookup = root.EndsWith("/node_modules/@types", StringComparison.Ordinal)
                            ? typeName + name[package.Length..] : name;
                        if (declarations.Find(Combine(root, lookup)) is { } typed)
                            return typed;
                    }
                }
                return null;
            }

            private Resolution? Relative(string path)
            {
                var result = Find(path, implicitExtensions: !Esm);
                if (result is not null || Field(host.settings, "rootDirs") is not { ValueKind: JsonValueKind.Array } roots)
                    return result;
                // Match the longest root first, then project the relative
                // path onto the other roots in configuration order.
                var prefix = roots.EnumerateArray().Select(static r => r.GetString()!.TrimEnd('/') + "/")
                    .Where(root => path.StartsWith(root, StringComparison.Ordinal)).MaxBy(static root => root.Length);
                if (prefix is not null)
                    foreach (var entry in roots.EnumerateArray())
                        if (Find(Combine(entry.GetString()!, path[prefix.Length..]), implicitExtensions: !Esm) is { } mapped)
                            return mapped;
                return null;
            }

            private Resolution? Package(string root, string rest)
            {
                var manifest = Manifest(root);
                var exports = Field(manifest, "exports");
                if (Field(host.settings, "resolvePackageJsonExports").ValueKind != JsonValueKind.False &&
                    exports.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.String)
                    return Export(root + "/", exports, rest);
                if (rest.Length == 0)
                    return (!Esm ? File(root) : null) ?? Directory(root, manifest);
                var path = Combine(root, rest);
                if (Manifest(path) is { ValueKind: JsonValueKind.Object } nested)
                    return File(path) ?? Directory(path, nested);
                return Versioned(manifest, root, rest) ?? Find(path, implicitExtensions: !Esm);
            }

            private JsonElement Manifest(string path) =>
                host.packages.GetValueOrDefault(host.RealPath(path + "/package.json"));

            private Resolution? Export(string root, JsonElement exports, string rest)
            {
                if (rest.Length != 0)
                    return LookupMap(root, exports, "./" + rest, null);
                if (exports.ValueKind == JsonValueKind.Object && exports.EnumerateObject().Any(static p => p.Name.StartsWith('.')))
                    exports = Field(exports, ".");
                TryTarget(root, exports, "", false, null, out var file);
                return file;
            }

            private Resolution? LookupMap(string root, JsonElement map, string name, int? importsDepth)
            {
                var (target, capture, pattern) = Match(map, name, packageMap: true);
                TryTarget(root, target, capture, pattern, importsDepth, out var file);
                return file;
            }

            // A null target explicitly blocks this branch. A missing file or
            // non-matching condition allows the following alternative to run.
            private bool TryTarget(string root, JsonElement target, string capture, bool pattern, int? importsDepth, out Resolution? file)
            {
                file = null;
                switch (target.ValueKind)
                {
                    case JsonValueKind.Null:
                        return true;
                    case JsonValueKind.Array:
                        foreach (var value in target.EnumerateArray())
                            if (TryTarget(root, value, capture, pattern, importsDepth, out file))
                                return true;
                        break;
                    case JsonValueKind.Object:
                        foreach (var item in target.EnumerateObject())
                            if (MatchesCondition(item.Name) && TryTarget(root, item.Value, capture, pattern, importsDepth, out file))
                                return true;
                        break;
                    case JsonValueKind.String:
                        var text = target.GetString()!;
                        if (!pattern && capture.Length > 0 && !text.EndsWith('/'))
                            return false;
                        var path = pattern ? text.Replace("*", capture, StringComparison.Ordinal) : text + capture;
                        if (!path.StartsWith("./", StringComparison.Ordinal))
                        {
                            if (importsDepth is int depth && !path.StartsWith('/') && !path.StartsWith("../", StringComparison.Ordinal))
                                file = Resolve(root, path, depth + 1);
                        }
                        else if (!path[2..].Split('/').Any(static part => part is "." or ".." or "node_modules"))
                        {
                            var fullPath = Combine(root, path);
                            if (TryInputForOutput(root, fullPath, out file))
                                return true;
                            file = FromManifest(fullPath);
                        }
                        return file is not null;
                }
                return false;
            }

            internal bool MatchesCondition(string condition) =>
                condition == "default" || condition == (import ? "import" : "require") ||
                condition == "node" && host.resolution != "bundler" ||
                !Enabled(host.settings, "noDtsResolution") && (condition == "types" ||
                    condition.StartsWith("types@", StringComparison.Ordinal) && MatchesVersion(condition[6..])) ||
                Field(host.settings, "customConditions") is { ValueKind: JsonValueKind.Array } custom &&
                    custom.EnumerateArray().Any(c => c.GetString() == condition);

            // tryLoadInputFileForPath. A package's own exports and
            // imports can refer to its build outputs. With an output
            // directory but no source root, the pin stops rather than
            // guessing a source from the package target. The program
            // reports TS2209/TS2210 independently of checker diagnostics.
            private bool TryInputForOutput(string packageRoot, string path, out Resolution? input)
            {
                input = null;
                var declarationDir = Text(host.settings, "declarationDir");
                var outDir = Text(host.settings, "outDir");
                var config = Text(host.settings, "configFilePath");
                if (declarationDir is null && outDir is null || path.Contains("/node_modules/", StringComparison.Ordinal) ||
                    config is not null && !config.StartsWith(packageRoot, StringComparison.Ordinal))
                    return false;
                var root = Text(host.settings, "rootDir") ?? (config is null ? null : DirectoryOf(config));
                if (root is null)
                    return true;
                input = Input(declarationDir) ?? Input(outDir);
                return input is not null;

                Resolution? Input(string? output) =>
                    output is not null && path.StartsWith(output + "/", StringComparison.Ordinal)
                        ? File(Combine(root, path[(output.Length + 1)..]), implicitExtensions: false) : null;
            }

            private Resolution? Versioned(JsonElement manifest, string root, string name)
            {
                if (!javascript && Field(manifest, "typesVersions") is { ValueKind: JsonValueKind.Object } versions)
                    foreach (var entry in versions.EnumerateObject())
                        if (MatchesVersion(entry.Name))
                            return Mapped(entry.Value, name, root, versioned: true);
                return null;
            }

            // The pin reports 7.1.0-dev. Support wildcard and comparator
            // ranges used by upstream typesVersions and types@ conditions.
            private static bool MatchesVersion(string range)
            {
                if (range == "*")
                    return true;
                var value = range.TrimStart('>', '<', '=');
                var op = range[..^value.Length];
                var digits = value.Split('-')[0];
                if (!Version.TryParse(digits.Contains('.') ? digits : digits + ".0", out var version))
                    return false;
                var compare = new Version(7, 1, 0).CompareTo(version);
                return op switch
                {
                    ">=" => compare >= 0,
                    ">" => compare > 0,
                    "<=" => compare <= 0,
                    "<" => compare < 0,
                    "" or "=" => version.Major == 7 && (!digits.Contains('.') || version.Minor == 1) && version.Build <= 0,
                    _ => false,
                };
            }

            private Resolution? Mapped(JsonElement paths, string name, string root, bool versioned = false)
            {
                var (patterns, capture, _) = Match(paths, name, packageMap: false);
                if (patterns.ValueKind == JsonValueKind.Array)
                    foreach (var pattern in patterns.EnumerateArray())
                    {
                        if (pattern.ValueKind != JsonValueKind.String)
                            continue;
                        var path = Combine(root, pattern.GetString()!.Replace("*", capture, StringComparison.Ordinal));
                        // Avoid reapplying a typesVersions map to its own output.
                        var file = versioned ? File(path) ?? Plain(path + "/index") : Find(path);
                        if (file is not null)
                            return file;
                    }
                return null;
            }

            private static (JsonElement Target, string Capture, bool Pattern) Match(JsonElement map, string name, bool packageMap)
            {
                if (map.ValueKind != JsonValueKind.Object)
                    return (default, "", false);
                if (map.TryGetProperty(name, out var exact) && (!packageMap || !name.EndsWith('/') && !name.Contains('*')))
                    return (exact, "", false);
                var bestPrefix = -1;
                var bestLength = -1;
                (JsonElement, string, bool) result = (default, "", false);
                foreach (var entry in map.EnumerateObject())
                {
                    var key = entry.Name;
                    var star = key.IndexOf('*', StringComparison.Ordinal);
                    // Only keys with a single star are package patterns.
                    if (packageMap && star >= 0 && key.LastIndexOf('*') != star && !key.EndsWith('/'))
                        continue;
                    var pattern = star >= 0;
                    if (!pattern && (!packageMap || !key.EndsWith('/')))
                        continue;
                    var prefix = pattern ? star : key.Length;
                    var suffix = pattern ? key[(star + 1)..] : "";
                    if (prefix < bestPrefix || prefix == bestPrefix && (!packageMap || key.Length <= bestLength) ||
                        name.Length < prefix + suffix.Length || !name.StartsWith(key[..prefix], StringComparison.Ordinal) ||
                        !name.EndsWith(suffix, StringComparison.Ordinal))
                        continue;
                    result = (entry.Value, name[prefix..^suffix.Length], pattern);
                    bestPrefix = prefix;
                    bestLength = key.Length;
                }
                return result;
            }

            private Resolution? Find(string path, bool implicitExtensions = true) =>
                File(path, implicitExtensions) ?? (implicitExtensions ? Directory(path, Manifest(path)) : null);

            private Resolution? Directory(string path, JsonElement manifest)
            {
                var entry = Text(manifest, "typings") ?? Text(manifest, "types") ?? Text(manifest, "main");
                if (Versioned(manifest, path, entry ?? "index.d.ts") is { } selected)
                    return selected;
                if (!string.IsNullOrEmpty(entry))
                {
                    var target = Combine(path, entry);
                    if ((FromManifest(target) ?? Plain(target) ?? Plain(target + "/index")) is { } found)
                        return found;
                }
                return Plain(path + "/index");
            }

            private Resolution? FromManifest(string path) =>
                !javascript && Path.GetExtension(path) is ".ts" or ".tsx" or ".mts" or ".cts"
                    ? Lookup(path) : File(path, implicitExtensions: false);

            private Resolution? File(string path, bool implicitExtensions = true)
            {
                var extension = Path.GetExtension(path);
                var stem = path[..^extension.Length];
                if (extension is ".ts" or ".mts" or ".cts" && stem.EndsWith(".d", StringComparison.Ordinal))
                    stem = stem[..^2];
                var candidate = extension switch
                {
                    ".mjs" or ".mts" => javascript ? Lookup(stem + ".mjs") : Lookup(stem + ".mts") ?? Lookup(stem + ".d.mts"),
                    ".cjs" or ".cts" => javascript ? Lookup(stem + ".cjs") : Lookup(stem + ".cts") ?? Lookup(stem + ".d.cts"),
                    ".jsx" or ".tsx" => Lookup(stem + (javascript ? ".jsx" : ".tsx")) ?? Plain(stem),
                    ".js" or ".ts" => Plain(stem),
                    ".json" when javascript => Lookup(path),
                    "" => null,
                    _ => javascript ? null : Lookup(stem + ".d" + extension + ".ts"),
                };
                return candidate ?? (implicitExtensions ? Plain(path) : null);
            }

            private Resolution? Plain(string stem) => javascript
                ? Lookup(stem + ".js") ?? Lookup(stem + ".jsx")
                : Lookup(stem + ".ts") ?? Lookup(stem + ".tsx") ?? Lookup(stem + ".d.ts");

            private Resolution? Lookup(string path)
            {
                var suffixes = Field(host.settings, "moduleSuffixes");
                if (suffixes.ValueKind != JsonValueKind.Array || suffixes.GetArrayLength() == 0)
                    return Candidate(path);
                var extension = Path.GetExtension(path);
                var split = path.Length - extension.Length;
                if (extension is ".ts" or ".mts" or ".cts" && path[..split].EndsWith(".d", StringComparison.Ordinal))
                    split -= 2;
                foreach (var suffix in suffixes.EnumerateArray())
                    if (Candidate(path.Insert(split, suffix.GetString()!)) is { } match)
                        return match;
                return null;
            }

            private Resolution? Candidate(string path)
            {
                var file = host.Lookup(path);
                return declarationsOnly && file is not { Source.IsDeclarationFile: true } ? null : file;
            }
        }
    }
}
