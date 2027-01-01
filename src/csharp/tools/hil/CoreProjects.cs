using System.Collections.Immutable;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.Hil;

internal static partial class Core
{
    // spec: CMP-HIL-022(4), TS-TOKEN-010(1). A declaration can require a manifest.
    // In particular a provider belongs to the module that supplies it.
    private static bool NeedsProject(Case one, Caldril.Hil.Program program) =>
        program.Ops.Any(pair => pair.Op.Target is Target.Library { Name: "provide" or "providers" }) ||
        one.Files.Exists(file => file.Text.Contains("@intrinsic", StringComparison.Ordinal) ||
            file.Text.Contains("@library", StringComparison.Ordinal));

    // spec: CMP-HIL-024(7). Compile each library against the preceding
    // ones. The program consumes their HIL and the VM receives one image.
    private static string[] CompileModules(Case one, int level, ImmutableArray<TypeScriptSourceFile> library,
        TypeScriptLibrary runtime, string path)
    {
        List<TypeScriptLibrary> links = [];
        var groups = one.Files.GroupBy(file => file.Path.IndexOf('/') is > 0 and var end ? file.Path[..end] : "",
            StringComparer.Ordinal);
        foreach (var group in groups.OrderBy(g => g.Key.Length == 0))
        {
            var main = group.Key.Length == 0;
            var name = main ? "core" : group.Key;
            var files = group.Select(file => new TypeScriptSourceFile(main ? file.Path : file.Path[(name.Length + 1)..], file.Text));
            var project = new TypeScriptProject(name, [.. files], main ? one.Files[0].Path : null, [.. links])
            {
                RuntimeLibrary = runtime,
            };
            var built = TypeScriptCompiler.CompileHil(project, level, library, default);
            if (built.Diagnostics.HasErrors)
                return [.. built.Diagnostics.Items.Select(d => d.Message.ReplaceLineEndings(" ").Replace('\t', ' '))];
            if (main && built.Image is { } image) File.WriteAllBytes(path, ModuleContentDigest.Serialize(image));
            else if (!main && built.Library is { } linked) links.Add(linked);
            else return ["a project without its expected output"];
        }
        return [];
    }
}
