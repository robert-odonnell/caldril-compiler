using System.Collections.Immutable;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Findings;

// One entry of the refusal catalogue: a construct the compiler refuses, with its id, its kind
// (CMP-SOURCE-006(4): out of the profile, not built yet, or past a limit), where the rule is
// stated (a section of the TypeScript profile, engineering/typescript-evolution/phase-3/
// 03-profile.html, or the specification clause of a limit) and the rule's text. The profile's
// "Differences from JavaScript" names the rules it covers (DifferencesFromJavaScript.cs, in the tests).
//
// A named rule supplies its own kind. HIL also reports exclusions by
// language level (Bans.txt) and missing representations (MissingFeature).
internal sealed record ProfileRule
{
    public ProfileRule(string id, DiagnosticRefusal kind, string section, string text)
    {
        if (kind is not (DiagnosticRefusal.OutOfProfile or DiagnosticRefusal.NotBuiltYet or DiagnosticRefusal.Limit))
            throw new ArgumentException($"The refusal rule {id} needs a refusal kind.", nameof(kind));
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(section) || string.IsNullOrWhiteSpace(text))
            throw new ArgumentException("A refusal rule has an id, a section and a text.", nameof(id));
        (Id, Kind, Section, Text) = (id, kind, section, text);
    }

    public string Id { get; }

    public DiagnosticRefusal Kind { get; }

    public string Section { get; }

    public string Text { get; }

    // TypeScript's own errors about the same mistake. One of them at the same place is the only
    // report, with what this rule says as its note.
    public ImmutableArray<int> TypeScript { get; init; } = [];

    public override string ToString() => Id;
}

// The refusal catalogue: its entries are the public static fields of this class's parts
// (Refusals.*.cs), one part per area of the profile (RefusalCatalogueTests reads them).
internal static partial class Refusals
{
    private const DiagnosticRefusal Out = DiagnosticRefusal.OutOfProfile;
    private const DiagnosticRefusal NotBuilt = DiagnosticRefusal.NotBuiltYet;
    private const DiagnosticRefusal Limit = DiagnosticRefusal.Limit;

    // spec: CMP-SOURCE-006(4). A missing representation can be supplied
    // in the future. A level exclusion follows the selected language rules.
    internal static Diagnostic AtLevel(this Diagnostic error, ProfileRule? rule = null) =>
        rule != null ? error.Refused(rule) : error with { Refusal = Out };

    internal static Diagnostic Unavailable(this Diagnostic error) => error with { Refusal = NotBuilt };

    // Whether TypeScript has reported the mistake `rule` refuses at `span`: its error then has the message as a note.
    // The mistake can be about a part of what is refused, which `within` then gives.
    public static bool IsReported(this DiagnosticBag diagnostics, ProfileRule rule, SourceSpan span, string message, SourceSpan? within = null) =>
        !rule.TypeScript.IsEmpty && diagnostics.HasErrors && diagnostics.AddNote(error => error.ExternalCode is not null &&
            error.Span.Source == span.Source && (within is { } range ? error.Span.Start >= range.Start && error.Span.Start < range.End : error.Span.Start == span.Start) && rule.TypeScript.Any(code => error.ExternalCode == TypeScriptCodes.Of(code)),
            new(span, "TypeScript profile: " + message));

    // A diagnostic refused under `rule`, or a plain error where there is none. A measurement
    // run records which rule it was (Measurement/CompilationRecorder.cs).
    public static Diagnostic Refused(this Diagnostic diagnostic, ProfileRule? rule)
    {
        if (rule is null)
            return diagnostic;
        var refused = diagnostic with { Refusal = rule.Kind, Rule = rule.Id };
        Measurement.CompilationRecorder.Current?.Refused(refused, rule);
        return refused;
    }
}
