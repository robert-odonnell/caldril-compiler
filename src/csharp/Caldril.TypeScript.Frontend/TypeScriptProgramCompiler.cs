using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using System.Text;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.Source;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend;

// RuntimeLibrary is the toolchain's Caldril.TypeScript.Runtime.rhil. References are the TypeScript libraries the
// sources may import and what those reference.
public sealed record TypeScriptProgramCompilerOptions(
    TypeScriptLibrary RuntimeLibrary, ImmutableArray<TypeScriptLibrary> References = default)
{
    public TypeScriptLevel? Level { get; init; }
    public TypeScriptProgramLimits Limits { get; init; } = new();
}

public sealed record TypeScriptProgramLimits(
    int MaxSourceBytes = 1024 * 1024,
    int DiagnosticErrorLimit = TypeScriptCompiler.DefaultDiagnosticErrorLimit,
    long MaxAllocatedBytes = TypeScriptCompiler.DefaultAllocationLimit);

public sealed record TypeScriptProgramInput(
    string ModuleName, ImmutableArray<TypeScriptSourceFile> Files, string? MainFile = null);

public enum TypeScriptProgramOutcome
{
    Succeeded,
    Refused,
    LimitExceeded,
    Cancelled
}

public sealed record TypeScriptProgramResult(TypeScriptProgramOutcome Outcome, ReadOnlyMemory<byte> Module,
    ImmutableArray<PublishedDiagnostic> Diagnostics, int SuppressedErrorCount);

// CMP-DRIVER-008(1), CMP-DRIVER-008(5)
public sealed class TypeScriptProgramCompiler
{
    private readonly TypeScriptProgramCompilerOptions options;
    private readonly TypeScriptLevel level;

    public TypeScriptProgramCompiler(TypeScriptProgramCompilerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Limits);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Limits.MaxSourceBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(options.Limits.MaxAllocatedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Limits.DiagnosticErrorLimit);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Limits.DiagnosticErrorLimit, TypeScriptCompiler.MaximumDiagnosticErrorLimit);

        var references = options.References.IsDefault ? [] : options.References;
        try
        {
            _ = HilLink.Create(options.RuntimeLibrary, references);
        }
        catch (InvalidDataException error)
        {
            throw new ArgumentException(error.Message, nameof(options), error);
        }

        // Verify declarations before starting a compilation budget.
        level = options.Level ?? TypeScriptCompiler.DefaultLevel;
        this.options = options with { References = references };

    }

    public TypeScriptProgramResult Compile(TypeScriptProgramInput input, CancellationToken cancellationToken = default) =>
        CompileInput(input, cancellationToken);

    public TypeScriptProgramResult Compile(string moduleName, string path, string text, CancellationToken cancellationToken = default) =>
        CompileInput(new TypeScriptProgramInput(moduleName, [new TypeScriptSourceFile(path, text)], path), cancellationToken);

    // CMP-DRIVER-008(2), CMP-DRIVER-008(3), CMP-DRIVER-008(6)
    /// <summary>
    /// Checks a source library, then links its object into a host module with the requested
    /// exports. Both stages share the caller's cancellation and allocation budget. Entry names
    /// use the same file-qualified spelling as the command-line host linker.
    /// </summary>
    public TypeScriptProgramResult CompileHost(TypeScriptProgramInput library, string moduleName,
        ImmutableArray<string> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentException.ThrowIfNullOrWhiteSpace(moduleName);
        if (library.MainFile is not null)
            throw new ArgumentException("A host link takes a library with no main file.", nameof(library));
        if (entries.IsDefaultOrEmpty || entries.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Select at least one host entry.", nameof(entries));
        return CompileInput(library, cancellationToken, moduleName, entries);
    }

    private TypeScriptProgramResult CompileInput(TypeScriptProgramInput input, CancellationToken cancellationToken,
        string? hostModule = null, ImmutableArray<string> entries = default)
    {
        using var budget = new CompilationBudget(options.Limits.MaxAllocatedBytes, cancellationToken);
        try
        {
            CompilationBudget.Checkpoint();
            ArgumentNullException.ThrowIfNull(input);
            ArgumentException.ThrowIfNullOrWhiteSpace(input.ModuleName);
            if (input.Files.IsDefaultOrEmpty)
                throw new ArgumentException("A program has at least one source file.", nameof(input));

            long remaining = options.Limits.MaxSourceBytes;
            foreach (var file in input.Files)
            {
                ArgumentNullException.ThrowIfNull(file);
                ArgumentNullException.ThrowIfNull(file.Text);

                // Each UTF-16 code unit requires at least one UTF-8 byte. Reject overlong
                // strings before scanning them. Keep a BOM already removed by FromBytes.
                if (file.Text.Length > remaining ||
                    (remaining -= (long)Encoding.UTF8.GetByteCount(file.Text) + file.BomLength) < 0)
                {
                    CompilationBudget.Checkpoint();
                    return Limit($"TypeScript sources exceed the UTF-8 size limit of {options.Limits.MaxSourceBytes} bytes.");
                }
                CompilationBudget.Checkpoint();
            }
            var files = input.Files.Select(static file => file.WithoutLeadingBom()).ToImmutableArray();
            var project = new TypeScriptProject(input.ModuleName, files, input.MainFile, options.References)
            {
                RuntimeLibrary = options.RuntimeLibrary,
                DiagnosticErrorLimit = options.Limits.DiagnosticErrorLimit,
            };
            var compilation = level.Compile(project with { AllocationLimit = options.Limits.MaxAllocatedBytes },
                cancellationToken: cancellationToken);
            if (hostModule is not null && compilation.Succeeded && compilation.Library is { } guest)
            {
                CompilationBudget.Checkpoint();
                var host = new TypeScriptProject(hostModule, [], null, [guest, .. options.References])
                {
                    Host = new TypeScriptHost(input.ModuleName, entries),
                    RuntimeLibrary = options.RuntimeLibrary,
                    DiagnosticErrorLimit = options.Limits.DiagnosticErrorLimit,
                    AllocationLimit = options.Limits.MaxAllocatedBytes,
                };
                compilation = TypeScriptCompiler.CompileHil(host, 4, default, cancellationToken);
            }

            var documents = new Dictionary<SourceId, SourceDocument>();
            var diagnostics = compilation.Diagnostics.Items.Select(diagnostic =>
            {
                CompilationBudget.Checkpoint();
                return DiagnosticPublication.Project(diagnostic, null, Document);
            }).ToImmutableArray();
            var outcome = compilation.LimitExceeded ? TypeScriptProgramOutcome.LimitExceeded :
                compilation.Succeeded ? TypeScriptProgramOutcome.Succeeded : TypeScriptProgramOutcome.Refused;
            var bytes = outcome == TypeScriptProgramOutcome.Succeeded
                ? compilation.Library?.Bytes ?? ModuleContentDigest.Serialize(compilation.Image!) : default;
            var result = new TypeScriptProgramResult(outcome, bytes, diagnostics, compilation.Diagnostics.SuppressedErrorCount);
            CompilationBudget.Checkpoint();
            return result;

            SourceDocument? Document(SourceId id)
            {
                if (id.Value < 1 || id.Value > files.Length)
                    return null;
                if (!documents.TryGetValue(id, out var document))
                {
                    var file = files[id.Value - 1];
                    document = new SourceDocument(id, file.Path, SourceText.From(file.Text));
                    documents.Add(id, document);
                }
                return document;
            }
        }
        catch (Exception error) when (CompilationBudget.IsAbort(error))
        {
            for (Exception? cause = error; cause is not null; cause = cause.InnerException)
            {
                if (cancellationToken.IsCancellationRequested || cause is OperationCanceledException)
                    return new(TypeScriptProgramOutcome.Cancelled, default, [], 0);
                if (cause is CompilationAllocationLimitException limit)
                    return Limit(limit.Message);
            }
            throw;
        }
        catch (Exception error) when (TypeScriptCompiler.ResourceFailure(error) is { } limit)
        {
            if (cancellationToken.IsCancellationRequested)
                return new(TypeScriptProgramOutcome.Cancelled, default, [], 0);
            var reason = limit is InsufficientExecutionStackException
                ? "Input nesting exceeds the compiler execution stack budget." : limit.Message;
            return Limit($"The Emit stage cannot represent this program: {reason}", DiagnosticCode.ParserNestingLimit);
        }
    }

    private static TypeScriptProgramResult Limit(string message, DiagnosticCode code = DiagnosticCode.CompilationLimit) =>
        new(TypeScriptProgramOutcome.LimitExceeded, default,
            [DiagnosticPublication.Project(Diagnostic.Error(code, SourceSpan.None, message).Refused(Refusals.CompilationLimit), null, null)], 0);
}
