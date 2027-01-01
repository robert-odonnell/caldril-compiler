using Caldril.Hil;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    internal List<(Function Code, string Name)> Functions { get; } = [];
    internal List<string> HostFiles { get; } = [];

    // A host supplies the roots instead of a TypeScript main. No wrapper
    // source is parsed and the functions retain their original file scopes.
    internal Program HostProgram(TypeScriptHost host)
    {
        var library = Link!.Libraries.SingleOrDefault(unit => unit.Code.Name == host.Library && !unit.Project.IsRuntimeLibrary)
            ?? throw new InvalidDataException($"Supply the host library '{host.Library}' as a reference.");
        layout = new(project.ModuleName, [], false, [.. project.References.Select(r => r.Name)]);
        var combined = Combine(new(project.ModuleName, []));
        var requests = host.Entries.IsDefaultOrEmpty ? null : host.Entries.ToHashSet(StringComparer.Ordinal);
        var modules = combined.Modules.ToDictionary(module => module.File, StringComparer.Ordinal);
        foreach (var module in library.Code.Modules)
        {
            var path = module.File[(host.Library.Length + 1)..];
            foreach (var export in module.Exports)
            {
                var name = path + "." + export.Name;
                if (requests != null && !requests.Contains(name)) continue;
                if (Resolve(export, []) is not Operand.Code code) continue;
                if (code.Function.Kind != FunctionKind.Function) continue;
                Functions.Add((code.Function, export.Name));
                HostFiles.Add(module.File);
                requests?.Remove(name);
            }
        }
        if (requests is { Count: > 0 })
            throw new InvalidDataException($"Missing host function '{requests.First()}' in '{host.Library}'. Use the exported file.ts.name.");
        return combined;

        Operand? Resolve(Export export, HashSet<Export> visited)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (export.Value != null) return export.Value;
            if (!visited.Add(export) || export.From?.File is not { } file || !modules.TryGetValue(file, out var source)) return null;
            return source.Exports.Find(e => e.Name == export.Of) is { } resolved ? Resolve(resolved, visited) : null;
        }
    }
}
