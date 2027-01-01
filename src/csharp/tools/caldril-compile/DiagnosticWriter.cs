using System.Text.Json;
using Caldril.Compiler.Driver;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Source;

namespace Caldril.Tools.CompileTool;

public static class DiagnosticWriter
{
    public static void Write(DiagnosticSnapshot diagnostics, TextWriter writer, Func<SourceId, string?>? sourcePath = null) =>
        DiagnosticText.Write(diagnostics, writer, sourcePath);

    // CMP-SOURCE-009(4)
    internal static PartDiagnostic Publish(Diagnostic diagnostic, Func<SourceId, string?>? textPath,
        Func<SourceId, SourceDocument?>? document, Func<DiagnosticFix, (string Id, string State)?>? repair = null)
    {
        var entry = DiagnosticPublication.Project(diagnostic, textPath, document);
        return new(entry.Severity.ToString().ToLowerInvariant(), entry.PublishedCode, entry.Message,
            entry.Path, entry.Start, entry.Length)
        {
            ExternalCode = entry.ExternalCode,
            Refusal = entry.Refusal switch
            {
                DiagnosticRefusal.OutOfProfile => "out-of-profile",
                DiagnosticRefusal.NotBuiltYet => "not-built-yet",
                DiagnosticRefusal.Limit => "limit",
                _ => null
            },
            Rule = entry.Rule,
            Line = entry.Line,
            Column = entry.Column,
            Notes = entry.Notes.IsEmpty ? null : [.. entry.Notes.Select(note =>
                new PartDiagnosticNote(note.Message, note.Path, note.Start, note.Length, note.Line, note.Column))],
            Fixes = entry.Fixes.IsEmpty ? null : [.. entry.Fixes.Select((fix, index) =>
            {
                var known = repair?.Invoke(diagnostic.Fixes[index]);
                return new PartDiagnosticFix(fix.Description,
                    [.. fix.Edits.Select(edit => new PartDiagnosticEdit(edit.Path, edit.Start, edit.Length, edit.Replacement))],
                    fix.Name, fix.Name is null ? null : fix.PreservesMeaning)
                {
                    Id = known?.Id,
                    State = known?.State
                };
            })],
            Data = Data(entry.Data)
        };
    }

    private static JsonElement? Data(DiagnosticData? data) => data switch
    {
        CompositionDiagnosticData composition => JsonSerializer.SerializeToElement(
            new CompositionData(composition.Class, composition.Declaration, composition.Contract,
                composition.Reason, composition.Route.IsEmpty ? null : composition.Route.ToArray()),
            MetadataJsonContext.Default.CompositionData),
        _ => null
    };
}
