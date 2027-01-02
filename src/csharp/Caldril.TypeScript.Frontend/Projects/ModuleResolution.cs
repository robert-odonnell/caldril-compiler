using Caldril.TypeScript.Frontend.Findings;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend.Projects;

internal sealed record ImportProblem(string Message, bool IsLink = false, ProfileRule? Rule = null);

// Module specifiers resolve against listed files and linked modules (27-modules.md section 3;
// profile section 8.1):
// - a relative specifier, `./` or `../`, is a `/`-separated path from the importing file's
//   directory that names a listed file: `x.ts` itself, the `.ts` source of an emitted `x.js`,
//   `x.ts` for an extensionless `x`, or the directory's `x/index.ts`, and is refused where several
//   are listed (RelativeCandidates). Only listed files are candidates, and no path leaves the root;
// - a bare specifier `M/<file>` names a file of a listed reference, another TypeScript project,
//   by its module identity, whose declarations its module carries (ProjectImports.cs, section 16),
//   found as a relative path is, so `M/x` names `x.ts` too. An identity can contain a '/', and the
//   longest one that begins the specifier is its module. A file the module does not have is an
//   error listing those it has;
// - `caldril:fs` names a file of the runtime library, the built-in modules (RuntimeModule.FileSpecifier);
// - anything else is an error listing the available files and modules.
// A single source can import linked modules only. caldril-compile makes a single source with relative
// imports the program file of a project of the sources they name (CMP-SOURCE-003(4)).
internal static class ModuleResolution
{
    public static void ResolveAll(ProjectLayout layout)
    {
        var listed = layout.Files.ToDictionary(static file => file.Path, StringComparer.Ordinal);
        foreach (var file in layout.Files)
        {
            foreach (var specifier in Specifiers(file.File))
                if (Resolve(layout, listed, file, specifier) is { } target)
                    layout.Resolved[specifier] = target;
        }
    }

    // Every specifier of a file that names a module: its import and export statements', then its
    // import types'. An import type only names a type: it initializes nothing, so
    // FileOrder reads the statements alone.
    internal static IEnumerable<Node> Specifiers(SourceFile file) =>
        file.Statements().Where(static statement => statement.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration)
            .Select(static statement => statement.ModuleSpecifierSlot)
            .Concat(file.ImportTypes.Select(static type => type.Type()?.ExpressionSlot))
            .OfType<Node>().Where(static specifier => specifier.Kind == Kind.StringLiteral);

    private static ProjectFile? Resolve(ProjectLayout layout, Dictionary<string, ProjectFile> listed, ProjectFile from, Node specifier)
    {
        if (RuntimeModule.FileSpecifier(specifier.Text) is not { } text)
        {
            layout.Unresolved[specifier] = new($"The built-in modules are {RuntimeModule.Modules}.");
            return null;
        }
        if (layout.IsSingleSource && (text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal)))
        {
            layout.Unresolved[specifier] = new("Relative imports require a project manifest (.rproj) listing the source files.");
            return null;
        }
        if (text.StartsWith("./", StringComparison.Ordinal) || text.StartsWith("../", StringComparison.Ordinal))
            return ResolveRelative(layout, listed, from, specifier, text);
        if (text.Length == 0 || text.StartsWith('/') || text.Contains('\\') || text.Contains(':') || text is "." or "..")
        {
            layout.Unresolved[specifier] = new(Offered(layout));
            return null;
        }
        // Bare names are resolved against the declaration scopes in the
        // object graph, after the relative source edges have been bound.
        var module = text.StartsWith(layout.ModuleName + "/", StringComparison.Ordinal)
            ? layout.ModuleName : text.Split('/')[0];
        if (module == RuntimeModule.Identity && module != layout.ModuleName)
        {
            layout.Unresolved[specifier] = new($"A program imports the built-in modules {RuntimeModule.Modules}. The rest of the TypeScript runtime library is the compiler's.");
            return null;
        }
        if (module == layout.ModuleName)
        {
            layout.Unresolved[specifier] = new($"A project's own files are imported by relative specifiers, such as './{(text.Length > module.Length + 1 ? text[(module.Length + 1)..] : "file.ts")}'.");
            return null;
        }
        layout.Unresolved[specifier] = new(Offered(layout));
        return null;
    }

    private static ProjectFile? ResolveRelative(ProjectLayout layout, Dictionary<string, ProjectFile> listed, ProjectFile from, Node specifier, string text)
    {
        var named = RelativeCandidates(from.Path, text).Where(listed.ContainsKey).ToArray();
        if (named is [var file])
            return listed[file];
        layout.Unresolved[specifier] = named.Length == 0 ? new(Offered(layout)) : Ambiguous(text, named.Select(name => (name, RelativeSpecifier(from.Path, name))));
        return null;
    }

    // spec: TS-PROJECT-002(2)
    // Were the first one taken, a new file would change what an import means that was written before it.
    internal static ImportProblem Ambiguous(string specifier, IEnumerable<(string File, string Specifier)> named)
    {
        var files = named.ToArray();
        return new($"'{specifier}' fits more than one file: {string.Join(" and ", files.Select(static file => $"'{file.File}'"))}. Name the one that is meant, as in {string.Join(" or ", files.Select(static file => $"'{file.Specifier}'"))}.",
            Rule: Refusals.AmbiguousModule);
    }

    // The CLI's entry-file discovery and the project binder must agree about
    // both normalization and precedence. Names here are logical project paths.
    internal static IEnumerable<string> RelativeCandidates(string from, string text)
    {
        if ((!text.StartsWith("./", StringComparison.Ordinal) && !text.StartsWith("../", StringComparison.Ordinal)) ||
            text.Contains('\\') || text.Contains(':') || text.Contains('\0'))
            yield break;
        var segments = new List<string>();
        var directory = from.LastIndexOf('/') is var slash && slash >= 0 ? from[..slash] : "";
        foreach (var segment in (directory.Length == 0 ? [] : directory.Split('/')).Concat(text.Split('/')))
        {
            switch (segment)
            {
                case "" or ".":
                    continue;
                case "..":
                    if (segments.Count == 0)
                        yield break;
                    else
                        segments.RemoveAt(segments.Count - 1);
                    continue;
                default:
                    segments.Add(segment);
                    continue;
            }
        }
        var isDirectory = text.EndsWith('/') || text.EndsWith("/.", StringComparison.Ordinal) || text.EndsWith("/..", StringComparison.Ordinal);
        foreach (var candidate in FileCandidates(string.Join('/', segments) + (isDirectory && segments.Count != 0 ? "/" : "")))
            yield return candidate;
    }

    // The files a path from a project's root can name. One that ends in '/', or is
    // empty, is a directory.
    internal static IEnumerable<string> FileCandidates(string path)
    {
        var target = path.TrimEnd('/');
        if (target.Length == path.Length && target.Length != 0)
        {
            if (target.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) ||
                target.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase))
            {
                if (!target.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase))
                    yield return target;
                yield break;
            }
            if (target.EndsWith(".js", StringComparison.Ordinal))
            {
                yield return target[..^3] + ".ts";
                yield return target[..^3] + ".tsx";
            }
            if (target.EndsWith(".jsx", StringComparison.Ordinal))
                yield return target[..^4] + ".tsx";
            yield return target + ".ts";
            yield return target + ".tsx";
        }
        yield return target.Length == 0 ? "index.ts" : target + "/index.ts";
        yield return target.Length == 0 ? "index.tsx" : target + "/index.tsx";
    }

    internal static string RelativeSpecifier(string from, string to)
    {
        var fromParts = from.Split('/')[..^1];
        var toParts = to.Split('/');
        var common = 0;
        while (common < fromParts.Length && common < toParts.Length - 1 && fromParts[common] == toParts[common])
            common++;
        var up = string.Concat(Enumerable.Repeat("../", fromParts.Length - common));
        return (up.Length == 0 ? "./" : up) + string.Join('/', toParts[common..]);
    }

    private static string Offered(ProjectLayout layout) =>
        $"The project lists the files {string.Join(", ", layout.Files.Select(static file => file.Path))}" +
        (layout.ReferenceIdentities.IsEmpty ? "." : $" and references the modules {string.Join(", ", layout.ReferenceIdentities)}.");
}
