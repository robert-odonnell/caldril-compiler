using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.TypeScript.Frontend.Ast.Utilities;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal ProjectExports? Exports { get; private set; }
    // The writer asks the checker about source types. The bodies come from HIL.
    // spec: CMP-HIL-024(4)
    internal void Publish(TypeScriptAnalysis analysis, DiagnosticBag errors)
    {
        CompilerTags.Check(layout, spans, errors);
        CheckComposition(analysis.Language, errors);
        if (errors.HasErrors) return;
        var native = layout.Files.Select(file => file.File).Concat(Contracts.Keys)
            .Any(file => file.Statements().Any(NativeInterface.HasLibrary));
        var checksRoles = layout.Files.Any(file => file.File.Statements().Any(statement =>
            statement.Kind is Kind.ClassDeclaration or Kind.InterfaceDeclaration && MarkerTags.DeclaredRole(statement) != null));
        if (!layout.IsPublishing && !native && !checksRoles) return;
        // The pack is the one this compiler was built for (CMP-HIL-001(5)), and is checked again
        // only where a source or a linked library adds to it.
        var library = analysis.Language.Files.Except(analysis.ProjectFiles).Except(Contracts.Keys).ToHashSet();
        var original = new CheckedProgram(analysis.Language, [.. analysis.ProjectFiles], library: library).Complete();
        if (!original.IsAccepted)
            throw new NotSupportedException("A project boundary requires fully checked declarations, including types hidden by diagnostic comments.");
        if (checksRoles) IntrinsicRoleChecks.Check(layout, analysis.Language, spans, errors,
            (file, name, role) => IntrinsicRoles.Add((file, name), role));
        if (errors.HasErrors) return;
        if (native)
        {
            var nativeTypes = new NativeTypes(analysis.Language, layout, KnowsMap);
            NativeInterfaceChecks.Check(layout, nativeTypes, spans, errors);
            if (!errors.HasErrors && Link != null) DeclareNatives(nativeTypes);
        }
        if (!layout.IsPublishing || errors.HasErrors) return;
        Exports = ProjectDeclarations.Write(layout, new CheckedView(analysis.Language, new DefaultExportSymbol(analysis.Language).Of), spans, errors, node => BindingType(node, analysis.Language));
        if (errors.HasErrors) return;
    }
}

internal sealed partial class HilBuilder
{
    internal void Published()
    {
        if (Project == null) return;
        if (Project.Exports is { } surface)
            foreach (var binding in surface.Bindings)
                if (binding.ValueDeclaration is { } declaration && Project.IsProvision(declaration, checker))
                    Service(binding);
        CompositionFacts(Project);
        RecordDefinitions(Project);
    }
}
