using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend;

// How a specifier asks for its module. File leaves the choice to the importing file's own
// format; import() and `resolution-mode: import` always import, and `import x = require()` and
// `resolution-mode: require` always require.
public enum TypeScriptImportMode : byte
{
    File,
    Import,
    Require,
}

// What a project's configuration says a specifier names. Undeclared leaves the specifier to
// the supplied files alone; Unresolved says that it names nothing the analysis was given.
public readonly record struct TypeScriptModuleTarget
{
    private TypeScriptModuleTarget(string? path, bool isDeclared) => (Path, IsDeclared) = (path, isDeclared);

    public string? Path { get; }
    public bool IsDeclared { get; }

    public static TypeScriptModuleTarget Undeclared => default;
    public static TypeScriptModuleTarget Unresolved => new(null, true);
    public static TypeScriptModuleTarget At(string path) => new(path ?? throw new ArgumentNullException(nameof(path)), true);
}

// Resolves a non-relative specifier written in the file at a logical path. The answer must be
// the same each time, and At names the logical path of a file given to the analysis.
public delegate TypeScriptModuleTarget TypeScriptModuleResolver(string path, string specifier, TypeScriptImportMode mode);

internal static class AnalysisModules
{
    // spec: CMP-DRIVER-008(7). The analysis host's resolution. Without a caller's resolver, and
    // for a relative specifier, only the supplied paths take part.
    internal static SourceFile? Resolve(IReadOnlyDictionary<string, SourceFile> files, Node specifier, TypeScriptModuleResolver? resolver)
    {
        if (resolver is not null && specifier.Text.Length != 0 && !Checker.IsExternalModuleNameRelative(specifier.Text))
        {
            var target = resolver(GetSourceFileOfNode(specifier).FileName, specifier.Text, ModeOf(specifier));
            if (target.IsDeclared)
                return target.Path is null ? null : files.GetValueOrDefault(target.Path) ??
                    throw new InvalidOperationException($"The module resolver named '{target.Path}', which is not an input.");
        }
        return SuppliedModules.Resolve(files, specifier);
    }

    private static TypeScriptImportMode ModeOf(Node specifier)
    {
        var host = FindAncestor(specifier, static node => node.Kind is Kind.ImportDeclaration or Kind.ExportDeclaration or Kind.ImportType);
        return Checker.ResolutionModeOverride(host) switch
        {
            true => TypeScriptImportMode.Import,
            false => TypeScriptImportMode.Require,
            null when specifier.Parent is { Kind: Kind.ExternalModuleReference } => TypeScriptImportMode.Require,
            null when specifier.Parent is { Kind: Kind.CallExpression } => TypeScriptImportMode.Import,
            _ => TypeScriptImportMode.File,
        };
    }
}
