using System.Text.RegularExpressions;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// An expected diagnostic as the tests write it. TypeScript's own errors are written as
// TypeScript's CLI prints them, "TS2322: Type 'number' is not assignable to type 'string'.",
// and matched against the diagnostic's external code, never a prefix of its
// message: the code is the external code, RILL0400 is the Caldril code, and the message holds the
// rest and does not repeat the code. "TS1308" alone matches the code alone. Any other
// expectation is a fragment of the message of a refusal that carries no external code.
internal static partial class DiagnosticExpectation
{
    [GeneratedRegex(@"^(TS[0-9]+)(?:: (.*))?$", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TypeScriptForm();

    // The profile's remedy is the message of its own refusal, or a note of TypeScript's error about the same mistake.
    public static bool Says(this Diagnostic diagnostic, string text) => diagnostic.Message.Contains(text, StringComparison.Ordinal) ||
        diagnostic.Notes.Any(note => note.Message.Contains(text, StringComparison.Ordinal));

    public static bool Matches(this Diagnostic diagnostic, string expected)
    {
        if (TypeScriptForm().Match(expected) is not { Success: true } form)
            return diagnostic.Message.Contains(expected, StringComparison.Ordinal);
        var code = form.Groups[1].Value;
        return diagnostic.ExternalCode == code &&
            diagnostic.Code == DiagnosticCode.TypeCheckError &&
            !diagnostic.Message.StartsWith(code, StringComparison.Ordinal) &&
            (!form.Groups[2].Success || diagnostic.Message.Contains(form.Groups[2].Value, StringComparison.Ordinal));
    }
}
