using System.Collections.Immutable;
using Caldril.Core;

namespace Caldril.Diagnostics;

public enum DiagnosticSeverity
{
    Note,
    Warning,
    Error
}

public enum DiagnosticRefusal
{
    None,
    OutOfProfile,
    NotBuiltYet,
    Limit
}

// CMP-SOURCE-006(2): the ranges are the phases'. A published number keeps its meaning, so a retired
// one is not used again: 0, 100-104, 106, 107, 109, 110, 300-302, 352, 401-404, 406, 407, 409-420,
// 450 and 500.
public enum DiagnosticCode
{
    MalformedNumber = 108,
    InputReadFailed = 111,
    ExpectedToken = 200,
    ParserNestingLimit = 201,
    ParserWorkLimit = 202,
    CompilationLimit = 203,
    HirLoweringError = 350,
    IneligibleGenerator = 351,
    NamedTypeExportWarning = 353,
    IndexFallbackWarning = 354,
    TypeCheckError = 400,
    InvalidIntrinsicContract = 408,
    ReferenceReadFailed = 600,
    OutputWriteFailed = 700,
    TooManyErrors = 900,
    InternalCompilerError = 901
}

public sealed record DiagnosticEdit(SourceSpan Span, string Replacement);

// CMP-SOURCE-006(3)
public sealed record DiagnosticFix(string Description, ImmutableArray<DiagnosticEdit> Edits)
{
    private readonly ImmutableArray<DiagnosticEdit> edits = Validate(Edits);

    // What names the fix among a diagnostic's fixes, such as "type-import"; null where the
    // language does not name its fixes.
    public string? Name { get; init; }

    // Whether the program means the same once the fix is applied. A fix that may change what the
    // program does, or the order it does it in, is only a suggestion.
    public bool PreservesMeaning { get; init; }

    public ImmutableArray<DiagnosticEdit> Edits
    {
        get => edits;
        init => edits = Validate(value);
    }

    private static ImmutableArray<DiagnosticEdit> Validate(ImmutableArray<DiagnosticEdit> edits)
    {
        if (edits.IsDefaultOrEmpty)
            throw new ArgumentException("A diagnostic fix requires at least one edit.", nameof(edits));

        SourceSpan? previous = null;
        foreach (var edit in edits.OrderBy(static edit => edit.Span.Source.Value)
                     .ThenBy(static edit => edit.Span.Start).ThenBy(static edit => edit.Span.Length))
        {
            var span = edit.Span;
            if (!span.IsValid)
                throw new ArgumentException("A diagnostic edit requires a valid source span.", nameof(edits));
            if (previous is { } prior && prior.Source == span.Source &&
                (span.Start < prior.End || span.Start == prior.Start && span.Length == 0))
                throw new ArgumentException("The edits of a diagnostic fix must not overlap.", nameof(edits));
            previous = span;
        }

        return edits;
    }
}

public sealed record DiagnosticNote(SourceSpan Span, string Message);

// CMP-SOURCE-009(5)
public abstract record DiagnosticData;

public sealed record CompositionDeclaration(string Path, int Line, int Column);

public sealed record CompositionDiagnosticData(
    string Class, CompositionDeclaration? Declaration, string Contract, string Reason,
    ImmutableArray<string> Route) : DiagnosticData;

// CMP-SOURCE-006(1)
public sealed record Diagnostic(
    DiagnosticCode Code,
    DiagnosticSeverity Severity,
    SourceSpan Span,
    string Message,
    ImmutableArray<DiagnosticNote> Notes)
{
    private const int ExternalCodeMaxLength = 32;
    private readonly string? externalCode;

    // The same problem's code in an external catalogue the frontend mirrors, such as
    // TypeScript's "TS2322". It is metadata: Code and Severity still decide
    // the phase range, the error budget and success, and the message never repeats it. Null,
    // or 1 to 32 ASCII characters: a letter, then letters, digits, '.', '_' or '-'. It is
    // declared here, outside the positional list, so that the constructor and Deconstruct
    // keep their five parameters; set it with `with { ExternalCode = ... }`. A malformed
    // code is a compiler defect, not a user diagnostic, and throws.
    public string? ExternalCode
    {
        get => externalCode;
        init => externalCode = value is null || IsWellFormedExternalCode(value)
            ? value
            : throw new ArgumentException(
                $"An external diagnostic code is 1 to {ExternalCodeMaxLength} ASCII characters: a letter, then letters, digits, '.', '_' or '-'.",
                nameof(value));
    }

    private readonly DiagnosticSeverity severity = Severity;
    private readonly DiagnosticRefusal refusal;

    public DiagnosticSeverity Severity
    {
        get => severity;
        init
        {
            ValidateRefusal(value, refusal);
            severity = value;
        }
    }

    // CMP-SOURCE-006(4)
    public DiagnosticRefusal Refusal
    {
        get => refusal;
        init
        {
            ValidateRefusal(severity, value);
            refusal = value;
        }
    }

    private static void ValidateRefusal(DiagnosticSeverity severity, DiagnosticRefusal refusal)
    {
        if (refusal is not (DiagnosticRefusal.None or DiagnosticRefusal.OutOfProfile or DiagnosticRefusal.NotBuiltYet or DiagnosticRefusal.Limit) ||
            refusal != DiagnosticRefusal.None && severity != DiagnosticSeverity.Error)
            throw new ArgumentException("Only errors can carry a valid refusal kind.", nameof(refusal));
    }

    // The id of the catalogue rule that refuses the construct, or null.
    public string? Rule { get; init; }

    public DiagnosticData? Data { get; init; }

    public ImmutableArray<DiagnosticFix> Fixes { get; init; } = [];

    public bool IsError => Severity == DiagnosticSeverity.Error;

    public static Diagnostic Error(
        DiagnosticCode code,
        SourceSpan span,
        string message,
        params DiagnosticNote[] notes) =>
        new(code, DiagnosticSeverity.Error, span, message, [.. notes]);

    private static bool IsWellFormedExternalCode(string code)
    {
        if (code.Length is 0 or > ExternalCodeMaxLength || !char.IsAsciiLetter(code[0]))
            return false;
        foreach (var character in code)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '-'))
                return false;
        }

        return true;
    }
}

public sealed record DiagnosticSnapshot(
    ImmutableArray<Diagnostic> Items,
    int ErrorCount,
    bool IsTruncated)
{
    public int SuppressedErrorCount { get; init; }

    public bool HasErrors => ErrorCount != 0;

    public static DiagnosticSnapshot FromError(
        DiagnosticCode code,
        SourceSpan span,
        string message) =>
        new([Diagnostic.Error(code, span, message)], 1, false);

    public static DiagnosticSnapshot Combine(IEnumerable<DiagnosticSnapshot> snapshots)
    {
        var items = ImmutableArray.CreateBuilder<Diagnostic>();
        var errorCount = 0;
        var isTruncated = false;
        var suppressedErrorCount = 0;
        foreach (var snapshot in snapshots)
        {
            items.AddRange(snapshot.Items);
            errorCount = checked(errorCount + snapshot.ErrorCount);
            suppressedErrorCount = checked(suppressedErrorCount + snapshot.SuppressedErrorCount);
            isTruncated |= snapshot.IsTruncated;
        }

        return new DiagnosticSnapshot(items.ToImmutable(), errorCount, isTruncated) { SuppressedErrorCount = suppressedErrorCount };
    }
}

public sealed class DiagnosticBag
{
    private readonly List<Diagnostic> items = [];
    private int errorCount;
    private int suppressedErrorCount;

    public DiagnosticBag(int errorLimit = 50)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(errorLimit);
        ErrorLimit = errorLimit;
    }

    public int ErrorLimit { get; }
    public int ErrorCount => errorCount;
    public bool HasErrors => errorCount != 0;
    public bool IsTruncated => suppressedErrorCount != 0;
    internal bool ResourceLimitReached { get; set; }

    public bool Report(Diagnostic diagnostic)
    {
        CompilationBudget.Checkpoint();
        ArgumentNullException.ThrowIfNull(diagnostic);
        ResourceLimitReached |= diagnostic.Code is DiagnosticCode.ParserNestingLimit or DiagnosticCode.ParserWorkLimit;
        if (diagnostic.IsError)
        {
            if (errorCount >= ErrorLimit)
            {
                if (suppressedErrorCount++ == 0)
                {
                    items.Add(new Diagnostic(
                        DiagnosticCode.TooManyErrors,
                        DiagnosticSeverity.Error,
                        SourceSpan.None,
                        $"Too many errors; suppressing further errors after {ErrorLimit}.",
                        []));
                }

                return false;
            }

            errorCount++;
        }

        items.Add(diagnostic);
        return true;
    }

    // Adds a note to the first diagnostic `about` accepts; false when there is none.
    internal bool AddNote(Predicate<Diagnostic> about, DiagnosticNote note)
    {
        var index = items.FindIndex(about);
        if (index < 0)
            return false;
        items[index] = items[index] with { Notes = items[index].Notes.Add(note) };
        return true;
    }

    public DiagnosticSnapshot Freeze() => new([.. items], errorCount, IsTruncated) { SuppressedErrorCount = suppressedErrorCount };
}
