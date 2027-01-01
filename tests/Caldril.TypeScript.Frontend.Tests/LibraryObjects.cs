using Caldril.Backend.Links;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using ObjectLibrary = Caldril.TypeScript.Frontend.TypeScriptLibrary;

namespace Caldril.TypeScript.Frontend.Tests;

// spec: CMP-OWNERSHIP-002(4)
// Re-encode a well-formed object after changing one source contract. Checking
// only a damaged content digest would not exercise the consumer's validation.
internal static class LibraryObjects
{
    // Link the TypeScript side first. Only the saved VM caller consumes an
    // RMOD dependency, for operations TypeScript cannot express.
    internal static async Task<ToolRun> RunCallerAsync(string program, TypeScriptLibrary library)
    {
        var host = TypeScriptProjects.Compile(TestLevel.Level3, new TypeScriptProject(library.Name, [], null, [library.Module])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
            Host = new(library.Name),
        });
        Assert.True(host.Succeeded, TypeScriptProjects.Describe(host));
        var bytes = ModuleContentDigest.Serialize(host.Image!);
        var path = Path.ChangeExtension(library.Path, ".rmod");
        await File.WriteAllBytesAsync(path, bytes);
        var caller = CaldrilPrograms.Linked(program, LinkedModule.Read(bytes));
        // Host entry scopes include the object's library prefix. Retain the
        // caller's own expected signature so the VM checks it on load.
        caller = caller with
        {
            Imports = [.. caller.Imports.Select(import => import is ModuleImport.Callable call &&
                call.TargetIdentity.Owner is SymbolOwnerIdentity.Namespace owner && owner.Module.Value == library.Name
                ? call with { TargetIdentity = host.Image!.Contract.Callables.Single(item => item.Identity.Name == call.TargetIdentity.Name).Identity }
                : import)],
        };
        return await Toolchain.RunImageAsync(caller, program, [path], grantSpawn: true);
    }

    internal static async Task<ObjectLibrary> ChangeAsync(ObjectLibrary library, Action<HilUnit> change)
    {
        var graph = HilLink.Create(await Toolchain.RuntimeLibraryAsync(), [library]);
        var unit = graph.Libraries.Single(item => item.Code.Name == library.Name);
        // The writer treats previously loaded rows as foreign. The unit
        // being rewritten must define its own rows again.
        foreach (var row in graph.Rows[unit.Code.Name])
            if (row != null) graph.Foreign.Remove(row);
        change(unit);
        return ObjectLibrary.Read(HilObject.Write(graph, library.Level, library.Header.Runtime));
    }

    internal static Task<ObjectLibrary> ChangeDeclarationAsync(ObjectLibrary library, string file, Func<string, string> change) =>
        ChangeAsync(library, unit =>
        {
            var index = unit.Scopes.FindIndex(scope => scope.Name == file);
            var scope = unit.Scopes[index];
            var text = change(scope.Text);
            Assert.NotEqual(scope.Text, text);
            unit.Scopes[index] = scope with { Text = text };
        });
}
