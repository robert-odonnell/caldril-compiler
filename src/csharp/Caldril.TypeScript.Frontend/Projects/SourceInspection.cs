using System.Collections.Immutable;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Projects;

// Paths here are logical source names. Only the invoking host knows their physical paths.
public record TypeScriptSourceMetadata(string Path, ImmutableArray<string> Closure, bool DefaultExport,
    string? DefaultName, ImmutableArray<TypeScriptExportMetadata> Exports, ImmutableArray<TypeScriptClassMetadata> Classes);

public sealed record TypeScriptExportMetadata(string Export, string? Identity);
public sealed record TypeScriptClassMetadata(string Identity, bool Abstract);

internal static class SourceInspection
{
    public static ImmutableArray<TypeScriptSourceMetadata> Read(ProjectLayout layout, CheckedView checker)
    {
        var imports = layout.Files.ToDictionary(static file => file.Path, file => ModuleResolution.Specifiers(file.File)
            .Select(layout.Resolved.GetValueOrDefault)
            .OfType<ProjectFile>().Select(static file => file.Path).ToArray(), StringComparer.Ordinal);

        string? Identity(Node? declaration)
        {
            if (declaration?.Name() is not { Kind: Kind.Identifier } name)
                return null;
            var source = Utilities.GetSourceFileOfNode(declaration);
            var scope = layout.FileOf(source)?.Path ??
                (source == null ? null : layout.HilScopes?.GetValueOrDefault(source));
            return scope is null ? null : scope + "." + name.Text;
        }

        var rows = ImmutableArray.CreateBuilder<TypeScriptSourceMetadata>();
        foreach (var file in layout.Files)
        {
            var exports = ImmutableArray.CreateBuilder<TypeScriptExportMetadata>();
            if (file.File.Symbol() is { } module)
            {
                foreach (var (name, symbol) in checker.GetExportsOfModuleOf(module).All())
                {
                    if (name == InternalSymbolName.ExportStar)
                        continue;
                    var target = (symbol.Flags & SymbolFlags.Alias) == 0 ? symbol : checker.ResolveAliasOf(symbol);
                    exports.Add(new(name, Identity(target?.ValueDeclaration ?? target?.Declarations?.FirstOrDefault())));
                }
            }
            var entry = exports.FirstOrDefault(item => item.Export == "default");
            rows.Add(new(file.Path, Closure(imports, file.Path), entry is not null, entry?.Identity, exports.ToImmutable(),
                [.. file.File.Statements().Where(s => s.Kind == Kind.ClassDeclaration && s.Name() is not null)
                    .Select(s => new TypeScriptClassMetadata(file.Path + "." + s.Name()!.Text,
                        Utilities.HasSyntacticModifier(s, ModifierFlags.Abstract)))]));
        }
        return rows.ToImmutable();
    }

    // spec: CMP-HIL-001(6)
    // A check that stops before it has a checker, such as on a reference it cannot read, still knows what each
    // file imports. A host compiles a file with its closure alone, so one that left out an import would turn
    // the real failure into a missing module. A file that cannot be read may import any other.
    public static ImmutableArray<TypeScriptSourceMetadata> Unchecked(TypeScriptProject project, CancellationToken cancellation)
    {
        var listed = project.Files.Select(static file => file.Path).ToHashSet(StringComparer.Ordinal);
        var imports = project.Files.ToDictionary(static file => file.Path, file =>
            ParsedSources.RelativeImports(file, project.AllocationLimit, cancellation) is { } names
                ? names.SelectMany(name => ModuleResolution.RelativeCandidates(file.Path, name)).Where(listed.Contains).ToArray()
                : [.. listed], StringComparer.Ordinal);
        return [.. project.Files.Select(file =>
            new TypeScriptSourceMetadata(file.Path, Closure(imports, file.Path), false, null, [], []))];
    }

    private static ImmutableArray<string> Closure(Dictionary<string, string[]> imports, string root)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var paths = ImmutableArray.CreateBuilder<string>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var file))
        {
            if (!seen.Add(file))
                continue;
            paths.Add(file);
            var children = imports[file];
            for (var i = children.Length - 1; i >= 0; --i)
                pending.Push(children[i]);
        }
        return paths.ToImmutable();
    }
}
