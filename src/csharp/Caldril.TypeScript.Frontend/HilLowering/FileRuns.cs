using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<string, IrSpan?> importSpans = new(StringComparer.Ordinal);

    // spec: CMP-HIL-026(2). The synthetic call to the entry has no import.
    private IrStatement StartModule(Module module) =>
        Do(Call(IndexOf(module.Start), IrType.Void)) with { Span = importSpans.GetValueOrDefault(module.File) };

    // spec: CMP-HIL-024(2)
    private List<IrStatement> Starts(string? entry)
    {
        // The file passed to check a library body is not a program entry.
        if (project?.CheckingBodies == true) entry = null;
        entryFile = entry;
        var modules = InOrder(entry);
        if (entry != null || project?.IsHost == true) EarlyBindings(modules);
        var body = new List<IrStatement>();
        foreach (var module in modules)
            if (module.IsScript || module.IsCommonJs)
                Lacks(module.IsScript ? "a script" : "a CommonJS module", module.Start.At);
        var deferred = project?.DeferredStarts(modules);
        var imports = modules.Where(m => m.File != entry).ToList();
        var child = imports.Where(m => deferred?.Contains(m.File) != true).ToList();
        foreach (var module in child) childModules.Add(module.Start);
        AddStarts(imports, body);
        if (child.Count == imports.Count) childStart.AddRange(body);
        else AddStarts(child, childStart);
        if (entry != null) body.Add(StartModule(modules.Single(m => m.File == entry)));
        return body;

        void AddStarts(List<Module> files, List<IrStatement> target)
        {
            if (files.Count > 1 && files.Any(m => m.Start.IsAsync))
                target.Add(AsyncImports(files));
            else
                foreach (var file in files) target.Add(StartModule(file));
        }
    }
}
