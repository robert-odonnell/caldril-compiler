// Adapted from microsoft/TypeScript (502a981), tsc/internal/modulespecifiers/specifiers.go
// (getAllModulePathsWorker, tryGetModuleNameAsNodeModule, tryDirectoryWithPackageJson,
// tryGetModuleNameFromExportsOrImports), preferences.go, compiler/program.go (GetSymlinkCache),
// packagejson/packagejson.go (GetRuntimeDependencyNames) and checker/nodebuilderimpl.go
// (getSpecifierForModuleSymbol, tryGetModuleSpecifierFromDeclarationWorker).
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: reverse package exports in the fixture's in-memory module graph.
using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

internal static partial class NativeProgram
{
    private sealed partial class Modules
    {
        private readonly Dictionary<(SourceFile Context, SourceFile Target, bool ESM), string?> specifiers = [];

        internal string? PackageSpecifier(SourceFile context, SourceFile target, Node? enclosing)
        {
            if (packages.Count == 0 && links.Count == 0 || Field(settings, "resolvePackageJsonExports").ValueKind == JsonValueKind.False)
                return null;
            // An import's own mode can differ from the file's default. In
            // Preserve, for instance, types at the import and at an ordinary
            // use of the imported value can require different endings.
            var mode = ImpliedFormat(context);
            var forceImport = resolution != "bundler" && ImpliedFormat(target) == "module" && mode != "module";
            var esm = forceImport || (OriginalSpecifier(enclosing) is { Kind: Kind.StringLiteral } literal
                ? ImportMode(context.FileName, literal) : mode == "module");
            var key = (context, target, esm);
            if (!specifiers.TryGetValue(key, out var specifier))
                specifiers[key] = specifier = GetPackageSpecifier(context, target, esm,
                    forceImport || mode == "module" || mode is null && resolution == "bundler");
            return specifier;
        }

        private string? ImpliedFormat(SourceFile file) => Path.GetExtension(file.FileName) switch
        {
            ".mts" or ".mjs" => "module",
            ".cts" or ".cjs" => "commonjs",
            _ => PackageJsonType(file),
        };

        private static Node? OriginalSpecifier(Node? declaration) => declaration?.Kind switch
        {
            Kind.ImportDeclaration or Kind.ExportDeclaration => declaration.ModuleSpecifierSlot,
            Kind.ImportEqualsDeclaration when declaration.ModuleSpecifierSlot?.Kind == Kind.ExternalModuleReference =>
                declaration.ModuleSpecifierSlot.ExpressionSlot,
            Kind.ImportClause or Kind.NamespaceExport => declaration.Parent?.ModuleSpecifierSlot,
            Kind.ExportSpecifier or Kind.NamespaceImport => declaration.Parent?.Parent?.ModuleSpecifierSlot,
            Kind.ImportSpecifier => declaration.Parent?.Parent?.Parent?.ModuleSpecifierSlot,
            Kind.ImportType when declaration.TypeSlot?.Kind == Kind.LiteralType => declaration.TypeSlot.ExpressionSlot,
            Kind.VariableDeclaration or Kind.BindingElement when declaration.InitializerSlot is
                { Kind: Kind.CallExpression, ExpressionSlot: { Kind: Kind.ImportKeyword } or { Text: "require" },
                    ArgumentsList: [var first, ..] } => first,
            _ => null,
        };

        private string? GetPackageSpecifier(SourceFile context, SourceFile target, bool esm, bool defaultImport)
        {
            var folder = DirectoryOf(context.FileName);
            // A target with an explicit format selects its own condition even
            // if the file that needs to mention it has the opposite format.
            var import = Path.GetExtension(target.FileName) switch
            {
                ".mts" or ".mjs" => true,
                ".cts" or ".cjs" => false,
                _ => defaultImport,
            };

            const string modules = "/node_modules/";
            string? relative = null;
            foreach (var path in ModulePaths(folder, target.FileName))
            {
                var marker = path.LastIndexOf(modules, StringComparison.Ordinal);
                if (marker < 0)
                    continue;
                var start = marker + modules.Length;
                var end = path.IndexOf('/', start);
                if (end >= 0 && path[start] == '@')
                    end = path.IndexOf('/', end + 1);
                if (end < 0)
                    continue;
                var root = path[..end];
                var manifest = packages.GetValueOrDefault(RealPath(root + "/package.json"));
                var exports = Field(manifest, "exports");
                // Without an exports map the ordinary path is handled by
                // the checker. A known workspace link can add a name even
                // when the linked package has no manifest at all.
                var linked = path != target.FileName && links.ContainsKey(root) &&
                    (knownPackageLinks ??= CollectPackageLinks()).Contains(root);
                if (exports.ValueKind == JsonValueKind.Undefined && !linked)
                    continue;
                // An export is usable only if its package is reachable. Do
                // not promote a sibling project's local dependency to a
                // dependency of every project that references the sibling.
                relative ??= path;
                if (!folder.StartsWith(path[..(marker + 1)], StringComparison.Ordinal))
                    continue;
                var name = path[start..end];
                if (name.StartsWith("@types/", StringComparison.Ordinal))
                {
                    name = name["@types/".Length..];
                    var scope = name.IndexOf("__", StringComparison.Ordinal);
                    if (scope >= 0)
                        name = "@" + name[..scope] + "/" + name[(scope + 2)..];
                }
                var search = new Search(this, import, javascript: false);
                if (exports.ValueKind == JsonValueKind.Undefined)
                {
                    // The entry can be index.d.ts or the package's explicit
                    // types/typings/main. Verify the spelling from the caller.
                    if (search.Resolve(folder, name)?.Source == target)
                        return name;
                    var subpath = name + WithEnding(path[end..], esm || UsesExtensions(context));
                    if (search.Resolve(folder, subpath)?.Source == target)
                        return subpath;
                    continue;
                }
                if (ReverseExports(search, root, name, exports, path) is { } specifier &&
                    search.Resolve(folder, specifier)?.Source == target)
                    return specifier;
            }
            // A private subpath or unreachable package needs a relative
            // specifier. Ordinary paths are handled by the checker.
            if (relative is null)
                return null;
            return RelativeSpecifier(folder, relative, esm || UsesExtensions(context));
        }

        private HashSet<string>? knownPackageLinks;

        // GetSymlinkCache includes links seen during resolution and those
        // named in the runtime dependencies of an emitted source's package.
        // Collect once from the supplied program, independent of query order.
        private HashSet<string> CollectPackageLinks()
        {
            var result = new HashSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in sources.Values.Distinct())
            {
                var pending = new Stack<Node>();
                pending.Push(file);
                while (pending.TryPop(out var node))
                {
                    if (Checker.IsModuleSpecifierLiteral(node) && ResolutionOf(node)?.OriginalPath is { } original)
                        foreach (var directory in Ancestors(DirectoryOf(original)))
                            if (directory.Length > 1 && links.ContainsKey(directory[..^1]))
                                result.Add(directory[..^1]);
                    foreach (var child in node.Children)
                        pending.Push(child);
                }
                if (file.IsDeclarationFile)
                    continue;
                var (folder, manifest) = Scope(DirectoryOf(file.FileName));
                if (manifest.ValueKind != JsonValueKind.Object || !seen.Add(folder))
                    continue;
                foreach (var field in manifest.EnumerateObject())
                {
                    if (field.Name is not ("dependencies" or "peerDependencies" or "optionalDependencies") ||
                        field.Value.ValueKind != JsonValueKind.Object)
                        continue;
                    foreach (var dependency in field.Value.EnumerateObject())
                        foreach (var directory in Ancestors(folder))
                            if (links.ContainsKey(directory + "node_modules/" + dependency.Name))
                            {
                                result.Add(directory + "node_modules/" + dependency.Name);
                                break;
                            }
                }
            }
            return result;
        }

        private IEnumerable<string> ModulePaths(string folder, string file)
        {
            if (links.Count == 0)
                return [file];
            var target = RealPath(file);
            var paths = new HashSet<string>(StringComparer.Ordinal) { file };
            foreach (var (link, destination) in links)
            {
                var root = RealPath(destination) + "/";
                if (target.StartsWith(root, StringComparison.Ordinal) && !folder.StartsWith(root, StringComparison.Ordinal))
                    paths.Add(link + "/" + target[root.Length..]);
            }
            // Prefer the visible links over the physical package store,
            // then order names by proximity to the importing file.
            if (paths.Any(static path => !path.Contains("/node_modules/.", StringComparison.Ordinal)))
                paths.RemoveWhere(static path => path.Contains("/node_modules/.", StringComparison.Ordinal));
            return paths.OrderByDescending(path => Ancestors(folder).First(parent =>
                    path.StartsWith(parent, StringComparison.Ordinal) || parent.Length <= 1).Length)
                .ThenBy(static path => path.Count(static c => c == '/')).ThenBy(static path => path, StringComparer.Ordinal);
        }

        private static string? ReverseExports(Search search, string root, string name, JsonElement exports, string file)
        {
            var javascript = JavaScriptPath(file);
            if (exports.ValueKind == JsonValueKind.Object)
                foreach (var item in exports.EnumerateObject())
                {
                    if (item.Name != "." && !item.Name.StartsWith("./", StringComparison.Ordinal))
                        continue;
                    var specifier = item.Name == "." ? name : name + item.Name[1..];
                    if (Match(item.Value, specifier) is { } result)
                        return result;
                }
            return Match(exports, name);

            string? Match(JsonElement target, string specifier)
            {
                switch (target.ValueKind)
                {
                    case JsonValueKind.Object:
                        foreach (var item in target.EnumerateObject())
                            if (search.MatchesCondition(item.Name) && Match(item.Value, specifier) is { } conditional)
                                return conditional;
                        break;
                    case JsonValueKind.Array:
                        foreach (var item in target.EnumerateArray())
                            if (Match(item, specifier) is { } alternative)
                                return alternative;
                        break;
                    case JsonValueKind.String:
                        var text = target.GetString()!;
                        if (!text.StartsWith("./", StringComparison.Ordinal))
                            break;
                        var resolved = Combine(root, text);
                        if (specifier.EndsWith('/') && text.EndsWith('/'))
                            return javascript.StartsWith(resolved + "/", StringComparison.Ordinal)
                                ? specifier + javascript[(resolved.Length + 1)..] : null;
                        var star = resolved.IndexOf('*');
                        if (star < 0 || !specifier.Contains('*'))
                            return resolved == file || resolved == javascript ? specifier : null;
                        var prefix = resolved[..star];
                        var suffix = resolved[(star + 1)..];
                        return Substitute(javascript) ?? Substitute(file);

                        string? Substitute(string path) =>
                            path.Length >= prefix.Length + suffix.Length && path.StartsWith(prefix, StringComparison.Ordinal) &&
                            path.EndsWith(suffix, StringComparison.Ordinal)
                                ? specifier.Replace("*", path[prefix.Length..^suffix.Length], StringComparison.Ordinal) : null;
                }
                return null;
            }
        }

        private static string JavaScriptPath(string path)
        {
            var extension = Path.GetExtension(path);
            if (extension is not (".ts" or ".mts" or ".cts" or ".tsx"))
                return path;
            var stem = path[..^extension.Length];
            if (stem.EndsWith(".d", StringComparison.Ordinal))
                stem = stem[..^2];
            return stem + (extension switch { ".mts" => ".mjs", ".cts" => ".cjs", _ => ".js" });
        }

        private static bool UsesExtensions(SourceFile context)
        {
            foreach (var statement in context.Statements())
                if (statement.ModuleSpecifierSlot is { Kind: Kind.StringLiteral, Text: var text } &&
                    (text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)) &&
                    Path.GetExtension(text) is not (".cjs" or ".mjs" or ".cts" or ".mts"))
                    return Path.GetExtension(text) is ".ts" or ".tsx" or ".js" or ".jsx";
            return false;
        }

        private static string WithEnding(string file, bool js)
        {
            var path = JavaScriptPath(file);
            if (!js && path.EndsWith(".js", StringComparison.Ordinal))
            {
                path = path[..^3];
                if (path.EndsWith("/index", StringComparison.Ordinal))
                    path = path[..^6];
            }
            return path;
        }

        private static string RelativeSpecifier(string folder, string file, bool js)
        {
            var path = WithEnding(file, js);
            var levels = 0;
            foreach (var directory in Ancestors(folder))
            {
                if (path.StartsWith(directory, StringComparison.Ordinal))
                    return (levels == 0 ? "./" : string.Concat(Enumerable.Repeat("../", levels))) + path[directory.Length..];
                levels++;
            }
            return path;
        }
    }
}
