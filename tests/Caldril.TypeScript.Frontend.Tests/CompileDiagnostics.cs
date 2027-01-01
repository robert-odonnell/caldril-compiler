using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Compile through the same checked HIL and link as a command-line project.
// A missing diagnostic must never be satisfied by an internal failure.
internal static class CompileDiagnostics
{
    internal static (HashSet<string> Names, DiagnosticSnapshot Diagnostics) Check(TypeScriptProject project)
    {
        var result = TypeScriptProjects.Compile(TestLevel.Level4, project);
        var diagnostics = result.Diagnostics;
        Assert.DoesNotContain(diagnostics.Items, static item => item.Code == DiagnosticCode.InternalCompilerError);
        return ([.. diagnostics.Items.Select(static item => item.Rule ?? item.ExternalCode).OfType<string>()], diagnostics);
    }

    internal static async Task<DiagnosticSnapshot> CheckAsync(string source) =>
        Check(new TypeScriptProject("app", [new("main.ts", source)], "main.ts", [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
        }).Diagnostics;
}
