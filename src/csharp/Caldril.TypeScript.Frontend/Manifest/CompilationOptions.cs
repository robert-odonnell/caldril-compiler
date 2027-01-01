namespace Caldril.Compiler.Driver;

public sealed record CompilationOptions
{
    public const int DefaultDiagnosticErrorLimit = 50;

    public CompilationOptions(
        int diagnosticErrorLimit = DefaultDiagnosticErrorLimit,
        string? sourceRoot = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(diagnosticErrorLimit);
        DiagnosticErrorLimit = diagnosticErrorLimit;
        SourceRoot = sourceRoot;
    }

    public int DiagnosticErrorLimit { get; }

    public string? SourceRoot { get; }
    public bool MetadataOnly { get; init; }
}
