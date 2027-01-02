using Caldril.Compiler.Driver;

namespace Caldril.Tools.CompileTool;

public sealed record CompileCommand(CompilationRequest Request) : CompileToolCommand
{
    public long? AllocationLimit { get; init; }
    public string? DiagnosticsPath { get; init; }

    // Compile for a debugger: keep every variable and write the names beside the module.
    public int? Level { get; init; }
    public bool Debug { get; init; }

    // spec: CMP-DRIVER-005(13). Write the names of the ordinary release module.
    public bool ReleaseNames { get; init; }
    public bool CalledOnly { get; init; }
    public bool RewriteHil { get; init; }
}
