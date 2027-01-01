using System.Collections.Immutable;
using System.Globalization;
using Caldril.Core;
using Caldril.Source;

namespace Caldril.Diagnostics;

public sealed record PublishedDiagnostic(int Code, string PublishedCode, DiagnosticSeverity Severity, DiagnosticRefusal Refusal,
    string Message, string? Path, int? Line, int? Column, int? Start, int? Length,
    ImmutableArray<PublishedDiagnosticNote> Notes, ImmutableArray<PublishedDiagnosticFix> Fixes)
{
    public string? ExternalCode { get; init; }
    public string? Rule { get; init; }
    public DiagnosticData? Data { get; init; }
}

public sealed record PublishedDiagnosticNote(string Message, string? Path, int? Line, int? Column, int? Start, int? Length);

public sealed record PublishedDiagnosticFix(string Description, ImmutableArray<PublishedDiagnosticEdit> Edits, string? Name, bool PreservesMeaning);

public sealed record PublishedDiagnosticEdit(string Path, int Start, int Length, string Replacement);

public static class DiagnosticPublication
{
    // CMP-SOURCE-009(4)
    public static PublishedDiagnostic Project(Diagnostic diagnostic, Func<SourceId, string?>? textPath,
        Func<SourceId, SourceDocument?>? document)
    {
        var location = Locate(diagnostic.Span, diagnostic.Message);
        return new((int)diagnostic.Code, "RILL" + ((int)diagnostic.Code).ToString("D4", CultureInfo.InvariantCulture),
            diagnostic.Severity, diagnostic.Refusal, diagnostic.Message,
            location.Path, location.Line, location.Column, location.Start, location.Length,
            diagnostic.Notes.IsDefaultOrEmpty ? [] : [.. diagnostic.Notes.Select(note => Locate(note.Span, note.Message))],
            diagnostic.Fixes.IsDefaultOrEmpty ? [] : [.. diagnostic.Fixes.Select(fix =>
                new PublishedDiagnosticFix(fix.Description, [.. fix.Edits.Select(Edit)], fix.Name, fix.PreservesMeaning))])
        {
            ExternalCode = diagnostic.ExternalCode,
            Rule = diagnostic.Rule,
            Data = diagnostic.Data
        };

        PublishedDiagnosticNote Locate(SourceSpan span, string message)
        {
            if (!span.IsValid)
                return new(message, null, null, null, null, null);
            var source = document?.Invoke(span.Source);
            LinePosition? position = source is not null && span.Start <= source.Text.Length
                ? source.Text.GetLinePosition(span.Start) : null;
            return new(message, ResolvePath(span.Source, source), position?.Line, position?.Column, span.Start, span.Length);
        }

        PublishedDiagnosticEdit Edit(DiagnosticEdit edit) =>
            new(ResolvePath(edit.Span.Source, document?.Invoke(edit.Span.Source)),
                edit.Span.Start, edit.Span.Length, edit.Replacement);

        string ResolvePath(SourceId id, SourceDocument? source) => source?.Path ?? DiagnosticText.PathOf(id, textPath);
    }
}
