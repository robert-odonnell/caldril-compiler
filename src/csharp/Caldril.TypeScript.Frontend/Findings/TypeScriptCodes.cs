using System.Globalization;
using Caldril.Core;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Findings;

// A diagnostic whose text is TypeScript's own carries TypeScript's code in the Core diagnostic's
// external code (phase-3/12a-checker-backed-seam.md section 4), "TS2322", and
// keeps Caldril's RILL0400 (DiagnosticCode.TypeCheckError) as its code. The message is TypeScript's
// text alone: caldril-compile prints the code before it, `error RILL0400 [a.ts@12+3]: TS2322: Type ...`,
// as TypeScript's CLI does. The profile's refusals and lowering's limitations carry no external
// code and keep their Caldril codes.
//
// Only the syntax and the checker have TypeScript errors to report. DiagnosticOriginTests holds the
// one exception.
internal static class TypeScriptCodes
{
    public static string Of(int code) => string.Create(CultureInfo.InvariantCulture, $"TS{code}");

    // An error of the scanner, the parser or the grammar.
    public static Diagnostic Syntax(SourceSpan span, int code, string message) => Error(span, code, message);

    // An error the checker found, at `span` and, where the message is worked over, as `message`.
    public static Diagnostic Checker(Checking.CheckerDiagnostic error, SourceSpan span, string? message = null)
    {
        var (code, text) = WithoutLibraryOption(error);
        return Error(span, code, message is null || message == error.Message ? text : message);
    }

    // TypeScript has a second code for a name or a member that another 'lib' or another package
    // would declare, and advises the option. Caldril has neither: the name is just not declared.
    // A module specifier keeps its code, which says that the module is Node's.
    public static (int Code, string Message) WithoutLibraryOption(Checking.CheckerDiagnostic error)
    {
        var code = error.Code switch
        {
            2550 => 2339,
            2580 or 2583 or 2584 => 2304,
            2591 when error.Node?.Kind != Ast.Kind.StringLiteral => 2304,
            var own => own,
        };
        return error.Code is not (2550 or 2580 or 2583 or 2584 or 2591) ||
            error.Message.IndexOf(" Do you need to", StringComparison.Ordinal) is not (> 0 and var advice)
            ? (code, error.Message) : (code, error.Message[..advice]);
    }

    private static Diagnostic Error(SourceSpan span, int code, string message) =>
        Diagnostic.Error(DiagnosticCode.TypeCheckError, span, message)
            .Refused(Checking.Diagnostic.IsTypeLimit(code) ? Refusals.CheckerLimit : null) with { ExternalCode = Of(code) };
}
