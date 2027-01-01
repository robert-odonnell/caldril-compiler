using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Combine;

internal sealed partial class Compare
{
    // The interpreter resolves a local import. The VM client sees only
    // the declaration and HIL published by the library compiler.
    // spec: CMP-HIL-028(4)
    private Observation Project(Sample sample, string expected, int level)
    {
        var files = sample.Sources();
        TypeScriptCompilation Build(TypeScriptProject project) => TypeScriptCompiler.CompileHil(
            project with { RuntimeLibrary = linked }, level, library, CancellationToken.None);
        var part = Build(new("Parts", [files[1]], null, []));
        if (part.Library == null) return Refusal(part, "library");
        var source = files[0] with
        {
            Text = files[0].Text.Replace($"'./{sample.Library}'", $"'Parts/{sample.Library}'", StringComparison.Ordinal),
        };
        var app = Build(new("Client", [source], source.Path, [part.Library]));
        return app.Image == null ? Refusal(app, "client") : Run(app.Image, expected, sample.SmallHeap);

        static Observation Refusal(TypeScriptCompilation result, string part)
        {
            var error = result.Diagnostics.Items.First(d => d.IsError);
            return new("not built", part + " " + error.Message);
        }
    }
}
