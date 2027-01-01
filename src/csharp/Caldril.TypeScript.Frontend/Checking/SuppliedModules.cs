// Ported in part from microsoft/TypeScript (revision 502a981), tsc/internal/module/resolver.go:
// loadModuleFromNearestNodeModulesDirectoryWorker, loadModuleFromImmediateNodeModulesDirectory
// and tryAddingExtensions.
// Copyright (c) Microsoft Corporation. Licensed under the Apache License, Version 2.0.
// Modified: only the supplied source and declaration paths participate in lookup.
using Caldril.TypeScript.Frontend.Ast;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Checking;

// TypeScript lookup for analysis and project checking. A result here is
// never a linkable import. The project manifest independently defines those.
internal static class SuppliedModules
{
    // The host only sees supplied logical files. Resolve relative paths and
    // declaration files without consulting the process directory or disk.
    internal static SourceFile? Resolve(IReadOnlyDictionary<string, SourceFile> files, Node specifier)
    {
        var name = specifier.Text;
        if (name.Length == 0 || name.StartsWith('/') || name.Contains('\\') || name.Contains(':'))
            return null;
        var from = GetSourceFileOfNode(specifier).FileName;
        if (name is not ("." or "..") && !name.StartsWith("./", StringComparison.Ordinal) && !name.StartsWith("../", StringComparison.Ordinal))
            return Package(files, from, name);

        var parts = new List<string>(from.Split('/')[..^1]);
        var segments = name.Split('/');
        foreach (var part in segments)
        {
            if (part is "." or "")
                continue;
            if (part == "..")
            {
                if (parts.Count == 0)
                    return null;
                parts.RemoveAt(parts.Count - 1);
            }
            else
                parts.Add(part);
        }
        return Find(files, string.Join('/', parts), segments[^1] is "" or "." or "..");
    }

    private static SourceFile? Package(IReadOnlyDictionary<string, SourceFile> files, string from, string name)
    {
        // A bare specifier never designates an arbitrary project-relative
        // path. Package import maps would require a separate host.
        if (name.StartsWith('#') || name.Split('/').Any(static part => part is "." or ".."))
            return null;
        var directory = name.EndsWith('/');
        name = name.TrimEnd('/');
        var slash = name.IndexOf('/');
        var types = name.StartsWith('@') && slash > 1 ? name[1..slash] + "__" + name[(slash + 1)..] : name;
        for (var end = from.LastIndexOf('/'); ; end = from.AsSpan(0, end).LastIndexOf('/'))
        {
            Caldril.Core.CompilationBudget.Checkpoint();
            var root = from[..(end + 1)];
            if (root != "node_modules/" && !root.EndsWith("/node_modules/", StringComparison.Ordinal))
            {
                var modules = root + "node_modules/";
                // Prefer the package's own types, then its @types declarations,
                // before looking for a dependency in the parent directory.
                var found = Find(files, modules + name, directory) ??
                    Find(files, modules + "@types/" + types, directory, declarationsOnly: true);
                if (found is not null)
                    return found;
            }
            if (end < 0)
                return null;
        }
    }

    private static SourceFile? Find(IReadOnlyDictionary<string, SourceFile> files, string key, bool directory, bool declarationsOnly = false)
    {
        // TypeScript's extension substitution keeps ESM and CommonJS separate.
        // An extensionless lookup never guesses .mts or .cts. A directory
        // index is considered only after the corresponding file candidates.
        if (!directory)
        {
            var candidate = Path.GetExtension(key) switch
            {
                ".mjs" => Source(key[..^4] + ".mts") ?? files.GetValueOrDefault(key[..^4] + ".d.mts"),
                ".cjs" => Source(key[..^4] + ".cts") ?? files.GetValueOrDefault(key[..^4] + ".d.cts"),
                // An explicit TS extension can still designate a sibling
                // source extension. A supplied declaration remains available
                // by its exact path when the caller also supplied the source.
                ".ts" when key.EndsWith(".d.ts", StringComparison.Ordinal) =>
                    files.GetValueOrDefault(key) ?? Plain(key[..^5]),
                ".js" or ".ts" => Plain(key[..^3]),
                ".jsx" or ".tsx" => Source(key[..^4] + ".tsx") ?? Plain(key[..^4]),
                ".cts" or ".mts" or "" => null,
                var extension => files.GetValueOrDefault(key[..^extension.Length] + ".d" + extension + ".ts"),
            };
            candidate ??= Source(key) ?? Plain(key);
            if (candidate is not null)
                return candidate;
        }
        return Plain(key.Length == 0 ? "index" : key + "/index");

        SourceFile? Plain(string stem) => Source(stem + ".ts") ?? Source(stem + ".tsx") ?? files.GetValueOrDefault(stem + ".d.ts") ??
            Source(stem + ".js") ?? Source(stem + ".jsx");

        SourceFile? Source(string path) => declarationsOnly ? null : files.GetValueOrDefault(path);
    }
}
