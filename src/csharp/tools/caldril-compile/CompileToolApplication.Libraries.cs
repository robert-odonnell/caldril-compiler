using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.CompileTool;

public sealed partial class CompileToolApplication
{
    // spec: CMP-SOURCE-005. An older project may still spell its reference
    // with .rmod. Only the object file is read, even if the old image exists.
    private async ValueTask<ImmutableArray<TypeScriptLibrary>> ReadReferencesAsync(IEnumerable<string> paths,
        DiagnosticBag diagnostics, CancellationToken cancellationToken)
    {
        var references = ImmutableArray.CreateBuilder<TypeScriptLibrary>();
        foreach (var path in paths)
        {
            var file = TypeScriptLibrary.ReferencePath(path);
            try
            {
                if (!file.EndsWith(".rhil", StringComparison.OrdinalIgnoreCase) || !Files.FileExists(file))
                    throw new InvalidDataException($"Missing HIL object '{file}'. Rebuild the library.");
                var bytes = await Files.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
                references.Add(TypeScriptLibrary.Read(bytes));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                diagnostics.Report(Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, SourceSpan.None,
                    $"Cannot read the reference '{path}'. Rebuild the library. {error.Message}"));
            }
        }
        return references.ToImmutable();
    }
}
