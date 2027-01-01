using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

// The modules that one lowering reads: those of the program and of its libraries, and the files of the runtime that they need.
// Rules such as "only one place uses this list" hold for what the plan read and nothing else, so nothing outside it may become
// part of the program later. When the lowering reaches a runtime file that was not planned it stops, and starts again with it.
internal sealed class ReachableModules
{
    private readonly Program whole;
    private readonly IReadOnlyDictionary<string, Module> runtime;
    private readonly HashSet<Module> planned = [];
    private readonly RuntimePlan? given = TypeScriptCompiler.RuntimePlan.Value;

    internal ReachableModules(Program whole, IReadOnlyDictionary<string, Module> runtime)
    {
        this.whole = whole;
        this.runtime = runtime;
        foreach (var module in whole.Modules)
            if (!IsRuntime(module)) Add(module);
        // A start with too many files costs less than another start. JSON takes the same files for nearly every value,
        // and most programs without it need few or none.
        foreach (var file in given != null ? given.Files ?? runtime.Keys : UsesJson() ? TypeScriptCompiler.RuntimeOfJson : [])
            if (runtime.TryGetValue(file, out var module)) Add(module);
        Program = Selected();
    }

    internal Program Program { get; private set; }

    // spec: CMP-HIL-022(4). A file that is not of the shared runtime object is always part of the program.
    internal void Reach(string file)
    {
        if (!runtime.TryGetValue(file, out var module)) return;
        given?.Reached.Add(file);
        if (!planned.Contains(module)) throw new UnplannedModuleException(file);
    }

    internal void ReachType(string file) => given?.Types.Add(file);

    internal void Include(string file)
    {
        Add(runtime[file]);
        Program = Selected();
    }

    private bool UsesJson() => planned.Any(static module => module.Functions.Any(static function => Program.Walk(function.Body)
        .Any(static op => op.Target is Target.Library { Name: { } name } && name.StartsWith("JSON.", StringComparison.Ordinal))));

    private bool IsRuntime(Module module) => runtime.TryGetValue(module.File, out var known) && known == module;

    private void Add(Module module)
    {
        if (!planned.Add(module)) return;
        foreach (var request in module.Requests)
            if (request.File is { } file && runtime.TryGetValue(file, out var asked)) Add(asked);
    }

    // The order stays that of the whole program.
    private Program Selected() => whole with { Modules = [.. whole.Modules.Where(planned.Contains)] };
}

// Not a form that cannot be built: this lowering began without the file.
internal sealed class UnplannedModuleException(string file) : Exception("A file of the runtime was not planned.")
{
    internal string File => file;
}
