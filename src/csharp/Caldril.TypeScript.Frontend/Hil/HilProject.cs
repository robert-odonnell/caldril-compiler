using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Hil;

// The checked declarations and source positions belong to one project.
// HIL links use the identity of the defining file and binding.
internal sealed partial class HilProject(TypeScriptProject project)
{
    internal bool Level4 { get; init; }
    internal int? RewriteLevel { get; init; }
    internal Dictionary<Op, TypeRef> RestPlaces { get; } = new(ReferenceEqualityComparer.Instance);

    // spec: CMP-HIL-007(4). Once all bodies are accepted, a failure is a compiler defect.
    internal string? EmissionStage { get; set; }
    private ProjectLayout layout = null!;
    private SourceSpans spans = null!;

    // spec: CMP-HIL-023(2)
    internal ProjectLayout Resolve(ParsedSources parsed)
    {
        spans = parsed.Spans;
        layout = new(project.ModuleName, [.. project.Files.Select((file, i) =>
            new ProjectFile(i, file.Path, file.Text, parsed.Files[i], file.Path == project.MainFile, [file.Path]))],
            false, [.. project.References.Select(link => link.Name)]);
        ModuleResolution.ResolveAll(layout);
        ResolveContracts();
        return layout;
    }

    // spec: CMP-HIL-001(6), CMP-HIL-023(5)
    internal ImmutableArray<TypeScriptSourceMetadata> Inspect(TypeScriptAnalysis analysis) =>
        SourceInspection.Read(layout, new(analysis.Language));

    internal bool IsLinked(SourceFile file) => Contracts.ContainsKey(file);
}

internal sealed partial class HilBuilder
{
    internal HilProject? Project { get; init; }
}
