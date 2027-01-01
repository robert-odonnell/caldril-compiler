using System.Globalization;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class DiagnosticWriterTests
{
    // spec: CMP-SOURCE-009(1), CMP-SOURCE-009(3), CMP-SOURCE-006(1)
    [Fact]
    public void Stage1DiagnosticContractRendersStableSeverityCodeLocationAndNotes()
    {
        var source = new SourceId(2);
        var diagnostic = Diagnostic.Error(
            DiagnosticCode.TypeCheckError,
            new SourceSpan(source, 8, 3),
            "Expected i32.",
            new DiagnosticNote(new SourceSpan(source, 1, 2), "Declared here."));
        var snapshot = new DiagnosticSnapshot([diagnostic], 1, false);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        DiagnosticWriter.Write(
            snapshot,
            writer,
            id => id == source ? "source.caldril" : null);

        Assert.Equal(
            "error RILL0400 [source.caldril@8+3]: Expected i32." + Environment.NewLine +
            "  note [source.caldril@1+2]: Declared here." + Environment.NewLine,
            writer.ToString());
    }

    // spec: CMP-SOURCE-009(1)
    [Fact]
    public void FixDescriptionsFollowTheNotesInOrder()
    {
        var span = new SourceSpan(new SourceId(1), 12, 3);
        var diagnostic = Diagnostic.Error(DiagnosticCode.TypeCheckError, span, "Unused import.", new DiagnosticNote(span, "Imported here."))
            with
            {
                Fixes =
                [
                    new("Delete the import.", [new(span, "")]),
                    new("Mark it 'import type'.", [new(span with { Length = 0 }, "type ")])
                ]
            };
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        DiagnosticWriter.Write(new([diagnostic], 1, false), writer, _ => "app.ts");

        Assert.Equal(
            [
                "error RILL0400 [app.ts@12+3]: Unused import.",
                "  note [app.ts@12+3]: Imported here.",
                "  fix: Delete the import.",
                "  fix: Mark it 'import type'.",
                ""
            ],
            writer.ToString().Split(Environment.NewLine));
    }

    // spec: CMP-SOURCE-009(1), CMP-SOURCE-009(2)
    [Fact]
    public void Stage1DiagnosticContractOmitsALocationForDriverFailures()
    {
        var snapshot = new DiagnosticSnapshot(
            [Diagnostic.Error(DiagnosticCode.InputReadFailed, SourceSpan.None, "Missing input.")],
            1,
            false);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        DiagnosticWriter.Write(snapshot, writer);

        Assert.Equal(
            "error RILL0111: Missing input." + Environment.NewLine,
            writer.ToString());
    }

    // An external code reads before the message, where TypeScript's
    // own tools print it; notes are unchanged. Without one, the lines are the goldens above.
    [Fact]
    public void AnExternalCodeIsRenderedBeforeTheMessage()
    {
        var source = new SourceId(1);
        var located = Diagnostic.Error(
            DiagnosticCode.TypeCheckError,
            new SourceSpan(source, 12, 3),
            "Type 'number' is not assignable to type 'string'.",
            new DiagnosticNote(new SourceSpan(source, 1, 2), "Declared here.")) with { ExternalCode = "TS2322" };
        var unlocated = Diagnostic.Error(
            DiagnosticCode.TypeCheckError,
            SourceSpan.None,
            "Cannot find global type 'IterableIterator'.") with { ExternalCode = "TS2318" };
        var snapshot = new DiagnosticSnapshot([located, unlocated], 2, false);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);

        DiagnosticWriter.Write(snapshot, writer, id => id == source ? "a.ts" : null);

        var lines = writer.ToString().Split(Environment.NewLine);
        Assert.Equal(
            [
                "error RILL0400 [a.ts@12+3]: TS2322: Type 'number' is not assignable to type 'string'.",
                "  note [a.ts@1+2]: Declared here.",
                "error RILL0400: TS2318: Cannot find global type 'IterableIterator'.",
                ""
            ],
            lines);
    }
}
