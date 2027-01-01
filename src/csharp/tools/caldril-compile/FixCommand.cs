using System.Collections.Immutable;

namespace Caldril.Tools.CompileTool;

// Lists the repairs of the program that Program compiles, or applies those named by Apply, or
// every fix. A dry run checks them and writes nothing. DiagnosticsPath takes the list as data.
public sealed record FixCommand(CompileCommand Program, ImmutableArray<string> Apply, bool All, bool DryRun) : CompileToolCommand
{
    public string? DiagnosticsPath => Program.DiagnosticsPath;
}
