using Caldril.TypeScript.Frontend.Findings;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using static Caldril.TypeScript.Frontend.Ast.Utilities;
using Kind = Caldril.TypeScript.Frontend.Ast.Kind;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // spec: CMP-OWNERSHIP-002(4). Keep the import that reached a declaration
    // even for a transitive dependency. A library file is not a user location.
    private readonly Dictionary<SourceFile, Node> contractSites = [];
    private Node ContractSite(Node specifier) =>
        GetSourceFileOfNode(specifier) is { } file && contractSites.TryGetValue(file, out var site) ? site : specifier;

    private static string Rebuild(HilUnit unit, string key, string detail) =>
        $"The TypeScript project '{unit.Code.Name}' cannot be imported: rebuild '{unit.Code.Name}' with this compiler. The declarations of '{key}' {detail}";

    internal void CheckContracts(Checker checker, DiagnosticBag diagnostics)
    {
        // Client augmentations can themselves invalidate a library. Their own
        // language/profile refusal takes precedence over blaming the library.
        if (Contracts.Count == 0 || layout.Files.Any(file => file.File.Statements().Any(IsAmbientModule))) return;
        foreach (var (file, (unit, module)) in Contracts)
        {
            if (unit.Project.IsRuntimeLibrary) continue;
            var site = contractSites[file];
            foreach (var declaration in file.Statements())
            {
                if (IsAmbientModule(declaration))
                {
                    var global = IsGlobalScopeAugmentation(declaration);
                    var target = global ? "the global types" : "another module";
                    spans.Error(diagnostics, site,
                        $"A library cannot add to {target}, since an import of it would change other files. Export the type from the library, and import it.",
                        global ? Refusals.LibraryGlobalAugmentation : Refusals.AmbientNamespaceValues);
                    return;
                }
                if (declaration.Kind == Kind.ClassDeclaration && declaration.Name()?.Text is { } name &&
                    module.Exports.Any(export => export.Name == name && export.Value is Operand.Made) &&
                    unit.Definitions.GetValueOrDefault((module.File, name)) is not Operand.Made)
                {
                    spans.LinkError(diagnostics, site, Rebuild(unit, module.File, $"have no class definition for '{name}'."));
                    return;
                }
            }
            if (checker.GetDiagnostics(file).FirstOrDefault(problem => problem.Category == DiagnosticCategory.Error) is { } error)
            {
                spans.LinkError(diagnostics, site, Rebuild(unit, module.File, "do not check."),
                    new DiagnosticNote(default, $"TS{error.Code}: {error.Flatten()}"));
                return;
            }
        }
    }
}
