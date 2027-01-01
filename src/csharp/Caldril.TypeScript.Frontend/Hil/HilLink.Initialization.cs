using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.Source;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilProject
{
    // spec: CMP-HIL-023(4,6), VM-LOAD-018(5). Only an initializer
    // reached by a value import, a provider or a host entry will run.
    // The dependency graph must order the libraries with such effects.
    internal Diagnostic? LibraryStartConflict(Program program)
    {
        var libraries = Link!.Libraries;
        if (libraries.Count(unit => unit.Project.Effectful) < 2) return null;

        var files = program.Modules.ToDictionary(module => module.File, StringComparer.Ordinal);
        var pending = new Stack<string>(HostFiles);
        if (project.MainFile != null) pending.Push(project.MainFile);
        foreach (var provider in Providers) pending.Push(provider.Code.File);
        var reached = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryPop(out var file))
        {
            CompilationBudget.Checkpoint();
            if (!reached.Add(file) || !files.TryGetValue(file, out var module)) continue;
            foreach (var request in module.Requests)
                if (request.File != null) pending.Push(request.File);
        }

        // Objects are loaded dependencies first. If all effects form a
        // chain, each new effect must depend on the preceding effect.
        // Pass its position through intervening dependencies in one walk.
        var last = new Dictionary<string, int>(StringComparer.Ordinal);
        int position = 0;
        string? previous = null;
        foreach (var unit in libraries)
        {
            CompilationBudget.Checkpoint();
            var through = unit.Dependencies.Select(name => last[name]).DefaultIfEmpty().Max();
            if (unit.Project.Effectful && unit.Code.Modules.Any(module =>
                reached.Contains(module.File) && unit.Project.deferred.Contains(module.Start)))
            {
                if (previous != null && through != position)
                    return Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, SourceSpan.None,
                        $"The TypeScript projects '{previous}' and '{unit.Code.Name}' both do something when they are loaded, " +
                        "and neither imports the other, directly or indirectly.") with
                    {
                        Notes = [new(SourceSpan.None, "Make one of them import the other, or move the code that runs in one of them into a function that the program calls.")],
                    };
                previous = unit.Code.Name;
                through = ++position;
            }
            last.Add(unit.Code.Name, through);
        }
        return null;
    }
}
