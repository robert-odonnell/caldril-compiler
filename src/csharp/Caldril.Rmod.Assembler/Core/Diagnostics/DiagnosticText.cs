using System.Globalization;
using Caldril.Core;

namespace Caldril.Diagnostics;

public static class DiagnosticText
{
    // CMP-SOURCE-009(1)
    public static void Write(DiagnosticSnapshot diagnostics, TextWriter writer, Func<SourceId, string?>? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(writer);

        foreach (var diagnostic in diagnostics.Items)
        {
            var severity = diagnostic.Severity.ToString().ToLowerInvariant();
            var code = ((int)diagnostic.Code).ToString("D4", CultureInfo.InvariantCulture);
            var external = diagnostic.ExternalCode is { } externalCode ? externalCode + ": " : "";
            writer.WriteLine($"{severity} RILL{code}{Location(diagnostic.Span)}: {external}{diagnostic.Message}");
            if (!diagnostic.Notes.IsDefaultOrEmpty)
                foreach (var note in diagnostic.Notes)
                    writer.WriteLine($"  note{Location(note.Span)}: {note.Message}");
            if (!diagnostic.Fixes.IsDefaultOrEmpty)
                foreach (var fix in diagnostic.Fixes)
                    writer.WriteLine($"  fix: {fix.Description}");
        }

        string Location(SourceSpan span) =>
            span.IsValid ? $" [{PathOf(span.Source, sourcePath)}@{span.Start}+{span.Length}]" : "";
    }

    public static string PathOf(SourceId source, Func<SourceId, string?>? sourcePath)
    {
        var path = sourcePath?.Invoke(source);
        return string.IsNullOrWhiteSpace(path) ? $"source#{source.Value}" : path;
    }
}
