global using RuntimeHelpers = Caldril.TypeScript.Frontend.CompilationRuntime;
using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using System.Text;
using Caldril.Backend.Debug;
using Caldril.Backend.Emission;
using Caldril.Backend.Ir;
using Caldril.Backend.Links;
using Caldril.Bytecode;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;
using CheckerTypeLimitException = Caldril.TypeScript.Frontend.Checking.CheckerTypeLimitException;

namespace Caldril.TypeScript.Frontend;

public sealed record TypeScriptCompilation(ModuleImage? Image, DiagnosticSnapshot Diagnostics)
{
    public bool Succeeded => !Diagnostics.HasErrors && (Image is not null || Library != null || !Sources.IsEmpty);

    // A library publishes its checked object. Only an executable produces an image.
    public TypeScriptLibrary? Library { get; init; }

    // Filled by source inspection, which stops before lowering.
    public ImmutableArray<TypeScriptSourceMetadata> Sources { get; init; } = [];

    // The path of each source a diagnostic's span names: source id n is SourcePaths[n - 1]. A
    // single in-memory source defaults to its module name with `.ts`.
    public ImmutableArray<string> SourcePaths { get; init; } = [];

    // What a debugger calls the module's variables and fields, when it was compiled for one.
    public IrDebugNames? DebugNames { get; init; }

    internal bool LimitExceeded { get; init; }
}

// A script shares its names with every other script. A module has its own, and so has CommonJS, which runs as the body of a
// function that has `module`, `exports` and `require`.
public enum JavaScriptFormat { Unsaid, Script, Module, CommonJs }

// One file of a TypeScript project, by its project-relative path as the manifest lists it
// (`/`-separated), and its text.
public sealed record TypeScriptSourceFile(string Path, string Text)
{
    // What a file of JavaScript is to its runtime. Unsaid goes by the ending, and by whether it imports or exports.
    public JavaScriptFormat Format { get; init; }

    private static readonly UTF8Encoding SourceEncoding = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    internal int BomLength { get; private init; }

    internal TypeScriptSourceFile WithoutLeadingBom() =>
        Text.StartsWith('\uFEFF') && BomLength == 0 ? this with { Text = Text[1..], BomLength = 3 } : this;

    // Profile section 2: debug offsets are UTF-8 byte positions in the original file.
    public static TypeScriptSourceFile FromBytes(string path, ReadOnlySpan<byte> bytes)
    {
        var bom = SourceEncoding.Preamble;
        var bomLength = bytes.StartsWith(bom) ? bom.Length : 0;
        return new(path, SourceEncoding.GetString(bytes[bomLength..])) { BomLength = bomLength };
    }
}

// With no main program the host selects the library whose free functions
// are callable by name. An empty entry list selects all its free exports.
public sealed record TypeScriptHost(string Library, ImmutableArray<string> Entries = default);

// A TypeScript project (27-modules.md section 3): its module
// name, its files in manifest order, the program file (`main:`), or null for a library, and the
// TypeScript libraries it references, whose files a bare specifier names as `Library/file.ts`.
public sealed record TypeScriptProject(
    string ModuleName,
    ImmutableArray<TypeScriptSourceFile> Files,
    string? MainFile,
    ImmutableArray<TypeScriptLibrary> References)
{
    // The trusted toolchain object, supplied separately from project references.
    public TypeScriptLibrary? RuntimeLibrary { get; init; }
    public TypeScriptHost? Host { get; init; }
    internal Hil.HilLink? Link { get; init; }
    // Only the explorer opts in.
    internal Hil.HilRecording? Recording { get; init; }

    public long AllocationLimit { get; init; } = TypeScriptCompiler.DefaultAllocationLimit;
    public int DiagnosticErrorLimit { get; init; } = TypeScriptCompiler.DefaultDiagnosticErrorLimit;

    // Compile for a debugger: every variable stays in its slot, and the compilation has the names
    // (TypeScriptCompilation.DebugNames). The module's bytes differ from those of a release build.
    public bool Debug { get; init; }

    // spec: CMP-DRIVER-005(13). Name the types, fields and functions of the ordinary release module, whose bytes stay
    // as they are. Debug names its variables too, at the price of another module.
    public bool ReleaseNames { get; init; }

    // Leave out the methods of linked libraries that nothing in the program calls. Off by default: such a method is
    // compiled late, after the other record layouts are known, and the time saved is small.
    public bool CalledOnly { get; init; }

    // Replace eligible level refusals with equivalent HIL before checking the selected level.
    public bool RewriteHil { get; init; }
}

// All compile APIs enter RunStages.
// Parsing and binding are shared with Analyze. The compiler adds its module
// host and profile. Lowering requires the project the profile stage accepted (ProfileStageReport.Run).
public static partial class TypeScriptCompiler
{
    public const int DefaultDiagnosticErrorLimit = 50;
    public const int MaximumDiagnosticErrorLimit = 100_000;
    // An allocation budget counts the bytes allocated in total, which bounds a compilation's
    // work as well as its memory (CMP-DRIVER-008(3)). Only the caller's explicit choice lifts it.
    public const long DefaultAllocationLimit = 1024L * 1024 * 1024;
    public const long UnlimitedAllocation = long.MaxValue;

    // A single source. The runtime library is the toolchain's Caldril.TypeScript.Runtime.rhil.
    public static TypeScriptCompilation Compile(string moduleName, string sourceText, TypeScriptLibrary? runtimeLibrary) =>
        Compile(moduleName, new TypeScriptSourceFile(moduleName + ".ts", sourceText), runtimeLibrary);

    public static TypeScriptCompilation Compile(string moduleName, TypeScriptSourceFile source, TypeScriptLibrary? runtimeLibrary) =>
        Compile(moduleName, source, runtimeLibrary, [], metadataOnly: false);

    public static TypeScriptCompilation Compile(string moduleName, TypeScriptSourceFile source, TypeScriptLibrary? runtimeLibrary,
        ImmutableArray<TypeScriptLibrary> references, bool metadataOnly,
        int diagnosticErrorLimit = DefaultDiagnosticErrorLimit, long allocationLimit = DefaultAllocationLimit, bool debug = false) =>
        CompileDefault(new TypeScriptProject(moduleName, [source], source.Path, references)
        {
            RuntimeLibrary = runtimeLibrary, DiagnosticErrorLimit = diagnosticErrorLimit,
            AllocationLimit = allocationLimit, Debug = debug,
        }, metadataOnly, singleSource: true);

    // A TypeScript project: every listed file, parsed, bound and checked as one program, its
    // import specifiers resolved against the listed files and linked modules, lowered into one RMOD.
    public static TypeScriptCompilation CompileProject(TypeScriptProject project) => CompileProject(project, metadataOnly: false);

    public static TypeScriptCompilation CompileProject(TypeScriptProject project, bool metadataOnly) =>
        CompileProject(project, metadataOnly, observer: null);

    internal static TypeScriptCompilation CompileProject(TypeScriptProject project, bool metadataOnly, CompilationObserver? observer) =>
        CompileDefault(project, metadataOnly, observer: observer);

    private static readonly Lazy<ImmutableArray<TypeScriptSourceFile>> DefaultDeclarations =
        new(() => TypeScriptLevel.ReadDeclarations(Path.Combine(AppContext.BaseDirectory, "typescript")));

    internal static TypeScriptLevel DefaultLevel => new(4, DefaultDeclarations.Value);

    private static TypeScriptCompilation CompileDefault(TypeScriptProject project, bool metadataOnly,
        bool singleSource = false, CompilationObserver? observer = null)
    {
        ValidateProject(project);
        ValidateSources(project.Files, project.DiagnosticErrorLimit, project.AllocationLimit);
        project = project with
        {
            Files = [.. project.Files.Select(static file => file.WithoutLeadingBom())],
            References = project.References.IsDefault ? [] : project.References,
        };
        if (project.Host != null || project.ModuleName == RuntimeModule.Identity)
            return CompileHil(project, project.Host != null ? 4 : 2, default, default, metadataOnly, observer: observer);
        try
        {
            return CompileHil(project, 4, DefaultDeclarations.Value, default, metadataOnly,
                observer: observer, singleSource: singleSource);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return InputFailure(error.Message);
        }
    }

    internal static void ValidateProject(TypeScriptProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(project.ModuleName);
        if (project.Host != null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(project.Host.Library);
            if (!project.Files.IsEmpty || project.MainFile != null)
                throw new ArgumentException("A host link takes libraries without a main program or sources.", nameof(project));
        }
        else if (project.Files.IsDefaultOrEmpty)
            throw new ArgumentException("A project has at least one file.", nameof(project));
        if (project.MainFile is { } main && !project.Files.Any(file => file.Path == main))
            throw new ArgumentException($"The program file '{main}' is not one of the project's files.", nameof(project));
    }

    internal static void ValidateSources(ImmutableArray<TypeScriptSourceFile> sources, int diagnosticErrorLimit, long allocationLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(allocationLimit);
        // Project API callers supply the same logical names as the manifest reader.
        // A physical path here would enter declaration scopes and trap messages.
        foreach (var file in sources)
        {
            CompilationBudget.Checkpoint();
            ArgumentNullException.ThrowIfNull(file);
            ArgumentNullException.ThrowIfNull(file.Text);
            if (file.Path.StartsWith('/') || file.Path.Contains('\\') ||
                (file.Path.Length >= 2 && char.IsAsciiLetter(file.Path[0]) && file.Path[1] == ':'))
                throw new ArgumentException("A TypeScript source name must be relative and use '/' separators.", nameof(sources));
        }
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(diagnosticErrorLimit);
    }

    private static TypeScriptCompilation InputFailure(string message) => new(null,
        DiagnosticSnapshot.FromError(DiagnosticCode.InputReadFailed, SourceSpan.None, message));

    private static bool Unexpected(Exception error) =>
        error is not OutOfMemoryException && !CompilationBudget.IsAbort(error) && ResourceFailure(error) is null;

    // CMP-SOURCE-006(4). A compiler fault cannot be suppressed by the user's
    // diagnostic limit or leave a partial image or inspection.
    internal static TypeScriptCompilation InternalFailure(ImmutableArray<TypeScriptSourceFile> sources, string stage,
        string construct, Exception error, SourceSpans? spans = null)
    {
        var site = error switch
        {
            Checking.CheckerFailureException failure => failure.Node,
            Checking.UnresolvedCircularTypeException circular => circular.Site,
            _ => null,
        };
        var at = (error as Checking.CheckerFailureException)?.Late is { File: { } file } late && spans?.IsSource(file) == true ? spans.OfRange(file, late.Pos, late.End) :
            spans?.DiagnosticSite(site) ?? SourceSpan.None;
        var subject = site is null ? construct : $"{site.Kind} in {construct}";
        var diagnostic = DiagnosticSnapshot.FromError(DiagnosticCode.InternalCompilerError, at,
            $"Internal compiler error in the TypeScript {stage} stage for {subject}: {error.GetType().Name}: {error.Message}");
        return new(null, diagnostic) { SourcePaths = [.. sources.Select(static source => source.Path)] };
    }

    private static TypeScriptCompilation LimitFailure(ImmutableArray<TypeScriptSourceFile> sources, string stage, Exception limit)
    {
        var reason = limit is InsufficientExecutionStackException
            ? "Input nesting exceeds the compiler execution stack budget." : limit.Message;
        var at = limit is ResourceLimitException resource ? resource.SourceSpan : SourceSpan.None;
        var code = at == SourceSpan.None ? DiagnosticCode.ParserNestingLimit : DiagnosticCode.HirLoweringError;
        var diagnostic = limit switch
        {
            CompilationAllocationLimitException => Diagnostic.Error(DiagnosticCode.ParserWorkLimit, at, limit.Message),
            CheckerTypeLimitException checker => TypeScriptCodes.Checker(checker.Diagnostic, at),
            TypeExpansionException expansion => ExpansionDiagnostic(expansion, at, stage),
            _ => Diagnostic.Error(code, at, $"The {stage} stage cannot represent this program: {reason}"),
        };
        var diagnostics = new DiagnosticSnapshot([diagnostic.Refused(Refusals.StageLimit)], 1, false);
        return new(null, diagnostics) { SourcePaths = [.. sources.Select(static source => source.Path)], LimitExceeded = true };
    }

    // Collection comparers wrap exceptions from recursive comparisons. Preserve a
    // resource refusal through those wrappers and through CheckerTypes.
    internal static Exception? ResourceFailure(Exception error)
    {
        for (Exception? cause = error; cause is not null; cause = cause.InnerException)
            if (cause is InsufficientExecutionStackException or ResourceLimitException or TypeExpansionException or CheckerTypeLimitException or CompilationAllocationLimitException)
                return cause;
        return null;
    }

    private static Diagnostic ExpansionDiagnostic(TypeExpansionException expansion, SourceSpan at, string stage)
    {
        var message = expansion.Nesting ? $"The {stage} stage cannot represent this program: {expansion.Message}" : expansion.Message;
        return Diagnostic.Error(DiagnosticCode.HirLoweringError, at, message).Refused(Refusals.TypeExpansionLimit);
    }

    // Stable ordering keeps diagnostics reported at the same site together,
    // with their notes and fixes. A source id is the one-based input ordinal.
    internal static DiagnosticSnapshot InSourceOrder(DiagnosticSnapshot diagnostics) =>
        diagnostics.Items.Length < 2 ? diagnostics : diagnostics with
        {
            Items = [.. diagnostics.Items
                .OrderBy(static item => item.Span.Source.Value > 0 ? item.Span.Source.Value : int.MaxValue)
                .ThenBy(static item => item.Span.Start)],
        };
}
