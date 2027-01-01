using System.Collections.Immutable;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.CompileTool;

internal sealed record LinkCommand(TypeScriptHost Host, ImmutableArray<string> References, string OutputPath,
    string? DiagnosticsPath, int Level, int ErrorLimit, long? AllocationLimit, bool Debug, bool ReleaseNames, bool CalledOnly) : CompileToolCommand;

public sealed partial class CompileToolApplication
{
    private const string LinkHelp =
        """
        Usage:
          caldril-compile link --host <library> -r <library.rhil> -o <host.rmod> [options]

        Link a host module without a main program. Include the host library and
        each dependency using -r. Each --entry <file.ts.name> selects an exported
        function of the host library. Omit --entry to retain all its free exports.
        Providers are retained independently of the selected entries.

        Other options:
          --level 2|3|4, --allocation-limit <bytes|unlimited>, --error-limit <n>
          --debug, --names, --called-only, --diagnostics-out <file>
        """;

    private async Task<int> LinkAsync(LinkCommand command, CancellationToken cancellation)
    {
        var limit = Math.Min(command.ErrorLimit, TypeScriptCompiler.MaximumDiagnosticErrorLimit);
        var errors = new DiagnosticBag(limit);
        var runtime = await ReadRuntimeLibraryAsync(errors, cancellation).ConfigureAwait(false);
        if (runtime == null && !errors.HasErrors)
            errors.Report(Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, SourceSpan.None,
                $"Missing TypeScript runtime library '{Caldril.TypeScript.Runtime.RuntimeModule.FileName}'."));
        var references = await ReadReferencesAsync(command.References, errors, cancellation).ConfigureAwait(false);
        var name = Path.GetFileNameWithoutExtension(command.OutputPath);
        if (string.IsNullOrWhiteSpace(name))
            errors.Report(Diagnostic.Error(DiagnosticCode.OutputWriteFailed, SourceSpan.None, "The host output must have a module name."));
        var project = new TypeScriptProject(name, [], null, references)
        {
            Host = command.Host, RuntimeLibrary = runtime, DiagnosticErrorLimit = limit,
            AllocationLimit = command.AllocationLimit ?? TypeScriptCompiler.DefaultAllocationLimit,
            Debug = command.Debug, ReleaseNames = command.ReleaseNames, CalledOnly = command.CalledOnly,
        };
        var result = errors.HasErrors ? new TypeScriptCompilation(null, errors.Freeze()) :
            TypeScriptCompiler.CompileHil(project, command.Level, default, cancellation);
        List<PartDiagnostic>? rows = command.DiagnosticsPath == null ? null : [];
        PublishDiagnostics(result.Diagnostics, rows);
        if (command.DiagnosticsPath != null && !await SaveDiagnosticsAsync(command.DiagnosticsPath, rows!, cancellation).ConfigureAwait(false))
            return (int)CompileToolExitCode.CompilationFailed;
        if (!result.Succeeded) return (int)CompileToolExitCode.CompilationFailed;
        try
        {
            await Artifacts.WriteAsync(command.OutputPath, result.Image!, cancellation).ConfigureAwait(false);
            if (result.DebugNames is { } names)
                await Artifacts.WriteDebugNamesAsync(command.OutputPath, names.Render(ModuleContentDigest.Serialize(result.Image!)), cancellation)
                    .ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            PublishDiagnostics(DiagnosticSnapshot.FromError(DiagnosticCode.OutputWriteFailed, SourceSpan.None,
                $"Could not write host output '{command.OutputPath}': {failure.Message}"), rows);
            if (command.DiagnosticsPath != null)
                await SaveDiagnosticsAsync(command.DiagnosticsPath, rows!, cancellation).ConfigureAwait(false);
            return (int)CompileToolExitCode.CompilationFailed;
        }
        return (int)CompileToolExitCode.Success;
    }
}
