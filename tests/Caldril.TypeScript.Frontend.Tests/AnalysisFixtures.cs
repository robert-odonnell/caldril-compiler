using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests;

// These fixtures check script globals, CommonJS aliases or JSX. The default
// compile settings force modules, target ES modules and do not enable JSX.
internal static class AnalysisFixtures
{
    internal static readonly TypeScriptAnalysisOptions Scripts =
        new(CompilerOptions: CompilerOptions.Profile with { ModuleDetection = "auto" });

    internal static readonly TypeScriptAnalysisOptions Jsx =
        new(CompilerOptions: CompilerOptions.Profile with { ModuleDetection = "auto", Jsx = "preserve" });

    internal static readonly TypeScriptAnalysisOptions Preserve =
        new(CompilerOptions: CompilerOptions.Profile with { Module = "preserve" });
}
