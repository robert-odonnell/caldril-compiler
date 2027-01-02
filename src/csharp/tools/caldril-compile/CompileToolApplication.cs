using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Caldril.Compiler.Driver;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Modules;
using Caldril.Source;

namespace Caldril.Tools.CompileTool;

// caldril-compile's commands. It links the toolchain's Caldril.TypeScript.Runtime.rhil and nothing else of its own: a
// program names the TypeScript libraries it uses with --reference.
public sealed partial class CompileToolApplication
{
    private readonly TextWriter output;
    private readonly TextWriter error;
    private readonly string currentDirectory;
    private readonly string? libraryDirectory;

    // The browser has no directory tree, so its host supplies both of these.
    public ICompilerFileSystem Files { get; init; } = new PhysicalCompilerFileSystem();
    public IRmodV6ArtifactWriter Artifacts { get; init; } = new RmodV6ArtifactWriter();

    // libraryDirectory holds the toolchain's Caldril.TypeScript.Runtime.rhil.
    public CompileToolApplication(TextWriter output, TextWriter error, string currentDirectory, string? libraryDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentDirectory);

        this.output = output;
        this.error = error;
        this.currentDirectory = Path.GetFullPath(currentDirectory);
        this.libraryDirectory = libraryDirectory is null ? null : Path.GetFullPath(libraryDirectory, this.currentDirectory);
    }

    public static CompileToolApplication CreateDefault(TextWriter output, TextWriter error, string currentDirectory) =>
        new(output, error, currentDirectory, CompileToolToolchainPaths.ResolveLibraryDirectory(AppContext.BaseDirectory));

    public async Task<int> RunAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken = default)
    {
        var parsed = CompileToolCommandLine.Parse(arguments, currentDirectory);
        if (!parsed.Succeeded)
        {
            error.WriteLine($"caldril-compile: {parsed.Error}");
            error.WriteLine("Run 'caldril-compile --help' for usage.");
            return (int)CompileToolExitCode.UsageError;
        }

        try
        {
            return parsed.Command switch
            {
                HelpCommand help => ShowHelp(help.Topic),
                StatusCommand => ShowStatus(),
                CompileCommand compile => await CompileAsync(
                    compile,
                    cancellationToken).ConfigureAwait(false),
                LinkCommand link => await LinkAsync(link, cancellationToken).ConfigureAwait(false),
                FixCommand fix => await FixAsync(fix, cancellationToken).ConfigureAwait(false),
                _ => throw new CompilerInvariantException("The command-line parser returned no known command."),
            };
        }
        catch (CompilerInvariantException invariant)
        {
            error.WriteLine($"caldril-compile: internal compiler error: {invariant.Message}");
            return (int)CompileToolExitCode.InternalError;
        }
    }

    private sealed class CompilationDiagnostics(string path)
    {
        internal string Path { get; } = path;
        internal List<PartDiagnostic> Rows { get; } = [];
        internal bool Written { get; set; }
    }

    private async Task<int> CompileAsync(
        CompileCommand command,
        CancellationToken cancellationToken)
    {
        var diagnostics = command.DiagnosticsPath is { } path ? new CompilationDiagnostics(path) : null;
        int result;
        try
        {
            result = await CompileCoreAsync(command, diagnostics, cancellationToken).ConfigureAwait(false);
        }
        catch (CompilerInvariantException) when (diagnostics is not null)
        {
            await SaveDiagnosticsAsync(diagnostics.Path, diagnostics.Rows, cancellationToken).ConfigureAwait(false);
            throw;
        }
        if (diagnostics is { Written: false } &&
            !await SaveDiagnosticsAsync(diagnostics.Path, diagnostics.Rows, cancellationToken).ConfigureAwait(false))
            return (int)CompileToolExitCode.CompilationFailed;
        return result;
    }

    // CMP-SOURCE-009(4)
    private async Task<bool> SaveDiagnosticsAsync(string path, List<PartDiagnostic> diagnostics, CancellationToken cancellationToken)
    {
        try
        {
            await Artifacts.WriteDiagnosticsAsync(path,
                JsonSerializer.Serialize(diagnostics, MetadataJsonContext.Default.ListPartDiagnostic), cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            DiagnosticWriter.Write(DiagnosticSnapshot.FromError(DiagnosticCode.OutputWriteFailed, SourceSpan.None,
                $"Could not write diagnostic output '{path}': {failure.Message}"), error);
            return false;
        }
    }

    private PartDiagnostic[] PublishDiagnostics(DiagnosticSnapshot snapshot, List<PartDiagnostic>? published,
        Func<SourceId, string?>? textPath = null, Func<SourceId, SourceDocument?>? document = null, bool metadata = false)
    {
        DiagnosticWriter.Write(snapshot, error, textPath);
        if (published is null && !metadata)
            return [];
        var rows = snapshot.Items.Select(diagnostic => DiagnosticWriter.Publish(diagnostic, textPath, document)).ToArray();
        published?.AddRange(rows);
        return rows;
    }

    private async Task<int> CompileCoreAsync(CompileCommand command, CompilationDiagnostics? diagnostics,
        CancellationToken cancellationToken)
    {
        var (manifest, failed) = command.Request.Input is CompilerInput.ProjectFile project
            ? await ReadTypeScriptProjectAsync(project.Path, cancellationToken, diagnostics?.Rows, command.RewriteHil).ConfigureAwait(false) : default;
        if (failed)
        {
            if (command.Request.Options.MetadataOnly)
                output.WriteLine("[]");
            return (int)CompileToolExitCode.CompilationFailed;
        }
        return await CompileTypeScriptAsync(command, manifest, diagnostics, cancellationToken).ConfigureAwait(false);
    }

    private async Task<(ProjectManifest? Manifest, bool Failed)> ReadTypeScriptProjectAsync(
        string projectPath, CancellationToken cancellationToken, List<PartDiagnostic>? published = null, bool rewriteHil = false)
    {
        var path = Path.GetFullPath(projectPath, currentDirectory);
        var diagnostics = new DiagnosticBag();
        SourceDocument? document = null;
        try
        {
            if (!Files.FileExists(path))
                throw new FileNotFoundException("it does not exist.");
            var text = await Files.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            document = new SourceDocument(ProjectManifestParser.ManifestSource, path, SourceText.From(text));
            if (ProjectManifestParser.Parse(path, text, diagnostics, Files, rewriteHil) is { } manifest)
                return (manifest, false);
        }
        catch (Exception readError) when (readError is IOException or UnauthorizedAccessException)
        {
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.InputReadFailed, SourceSpan.None,
                $"Cannot read the project '{path}': {readError.Message}"));
        }
        PublishDiagnostics(diagnostics.Freeze(), published, _ => path, _ => document);
        return (null, true);
    }

    private sealed record TypeScriptInputs(TypeScriptProject Project, ImmutableArray<string> Paths, DiagnosticSnapshot Diagnostics)
    {
        private readonly Dictionary<SourceId, SourceDocument> documents = [];

        public string? SourcePath(SourceId id) => id.Value >= 1 && id.Value <= Paths.Length ? Paths[id.Value - 1] : null;

        public SourceDocument? Document(SourceId id)
        {
            if (documents.TryGetValue(id, out var document))
                return document;
            if (SourcePath(id) is not { } path || id.Value > Project.Files.Length)
                return null;
            document = new SourceDocument(id, path, SourceText.From(Project.Files[id.Value - 1].Text));
            documents.Add(id, document);
            return document;
        }
    }

    // Null when the inputs cannot be read, which is reported.
    private async Task<TypeScriptInputs?> ReadTypeScriptInputsAsync(CompileCommand command, ProjectManifest? manifest,
        List<PartDiagnostic>? published, CancellationToken cancellationToken)
    {
        var request = command.Request;
        var single = request.Input as CompilerInput.SourceFile;
        var moduleName = manifest?.Module.Value ?? Path.GetFileNameWithoutExtension(request.OutputPath!);
        var paths = (manifest?.SourceFiles ?? [Path.GetFullPath(single!.Path, currentDirectory)]).ToBuilder();
        var sourceRoot = manifest?.ProjectDirectory ?? Path.GetDirectoryName(paths[0])!;
        string StoredName(string path) => Path.GetRelativePath(sourceRoot, path).Replace('\\', '/');
        var diagnosticLimit = Math.Min(request.Options.DiagnosticErrorLimit, TypeScriptCompiler.MaximumDiagnosticErrorLimit);
        var inputDiagnostics = new DiagnosticBag(diagnosticLimit);
        var allocationLimit = command.AllocationLimit ?? TypeScriptCompiler.DefaultAllocationLimit;
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        // spec: CMP-SOURCE-003(4) A single source with relative imports is the program file of an
        // implicit project: the sources its imports name, found the way the project binder
        // resolves them (ModuleResolution.RelativeCandidates), rooted at --source-root or else at
        // the entry's own directory. Without relative imports it stays a standalone source
        // (CMP-EMIT-013(2)).
        var implicitProject = false;
        var discovered = new HashSet<string>(StringComparer.Ordinal);
        var physicalInputs = new HashSet<string>(comparer);
        var files = ImmutableArray.CreateBuilder<TypeScriptSourceFile>();
        for (var i = 0; i < paths.Count; i++)
        {
            var path = paths[i];
            try
            {
                var bytes = await Files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
                var file = TypeScriptSourceFile.FromBytes(StoredName(path), bytes.Span);
                if (manifest is null && (i == 0 || implicitProject))
                {
                    var imports = ParsedSources.RelativeImports(file, ref allocationLimit, cancellationToken);
                    if (allocationLimit <= 0)
                    {
                        files.Add(file);
                        inputDiagnostics.Report(Diagnostic.Error(DiagnosticCode.ParserWorkLimit,
                            new SourceSpan(new SourceId(i + 1), 0, 0), "Import discovery exceeded the compilation resource limit.")
                            .Refused(Refusals.ImportDiscoveryLimit));
                        break;
                    }
                    if (i == 0 && imports.Length > 0)
                    {
                        implicitProject = true;
                        sourceRoot = request.Options.SourceRoot ?? sourceRoot;
                        file = file with { Path = StoredName(path) };
                    }
                    if (implicitProject)
                    {
                        // A discovered source stays inside the root, through links too, and no
                        // physical file enters the project under two names.
                        if (OutsideRoot(file.Path) ||
                            OutsideRoot(Path.GetRelativePath(Files.CanonicalPath(sourceRoot), Files.CanonicalPath(path))))
                            throw new IOException($"The source is outside the source root '{sourceRoot}'.");
                        if (!physicalInputs.Add(Files.SourcePathComparisonKey(Files.CanonicalPath(path))))
                            throw new IOException("Two different imports name the same physical source.");
                        discovered.Add(file.Path);
                        foreach (var specifier in imports)
                        {
                            foreach (var candidate in ModuleResolution.RelativeCandidates(file.Path, specifier))
                            {
                                var dependency = Path.Combine(sourceRoot, candidate);
                                if (!Files.FileExists(dependency))
                                    continue;
                                // Where several exist, the project binder refuses the import (TS-PROJECT-002(2)).
                                if (discovered.Add(candidate))
                                    paths.Add(dependency);
                            }
                        }
                    }
                }
                files.Add(file);
            }
            catch (Exception readError) when (readError is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                var reason = readError is DecoderFallbackException
                    ? "TypeScript source must be well-formed UTF-8, optionally with a leading UTF-8 BOM."
                    : readError.Message;
                inputDiagnostics.Report(Diagnostic.Error(DiagnosticCode.InputReadFailed,
                    new SourceSpan(new SourceId(i + 1), 0, 0), $"Cannot read the source '{path}': {reason}"));
            }
        }
        // CMP-SOURCE-003(3): inspection and compilation require a readable source set.
        if (inputDiagnostics.HasErrors)
        {
            PublishDiagnostics(inputDiagnostics.Freeze(), published, SourcePath);
            if (request.Options.MetadataOnly)
                output.WriteLine("[]");
            return null;
        }

        var referencePaths = (manifest?.References ?? []).AddRange(request.ReferencePaths);
        var references = await ReadReferencesAsync(referencePaths.Distinct(comparer), inputDiagnostics, cancellationToken).ConfigureAwait(false);
        string? SourcePath(SourceId id) => id.Value >= 1 && id.Value <= paths.Count ? paths[id.Value - 1] : null;
        var buildRuntime = moduleName == Caldril.TypeScript.Runtime.RuntimeModule.Identity;
        var runtimeLibrary = buildRuntime ? null :
            await ReadRuntimeLibraryAsync(inputDiagnostics, cancellationToken).ConfigureAwait(false);
        if (!buildRuntime && runtimeLibrary is null && libraryDirectory is not null && !inputDiagnostics.HasErrors)
            inputDiagnostics.Report(Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, SourceSpan.None,
                $"Missing TypeScript runtime library '{Path.Combine(libraryDirectory, Caldril.TypeScript.Runtime.RuntimeModule.FileName)}'."));
        if (inputDiagnostics.HasErrors && !request.Options.MetadataOnly)
        {
            PublishDiagnostics(inputDiagnostics.Freeze(), published, SourcePath);
            return null;
        }
        var project = new TypeScriptProject(moduleName, files.ToImmutable(),
            manifest is null ? files[0].Path : manifest.MainFile is { } main ? StoredName(main) : null,
            references)
        {
            RuntimeLibrary = runtimeLibrary,
            DiagnosticErrorLimit = diagnosticLimit,
            AllocationLimit = allocationLimit,
            Debug = command.Debug, ReleaseNames = command.ReleaseNames, CalledOnly = command.CalledOnly,
            RewriteHil = command.RewriteHil,
        };
        return new(project, paths.ToImmutable(), inputDiagnostics.Freeze());
    }

    private async Task<int> CompileTypeScriptAsync(CompileCommand command, ProjectManifest? manifest,
        CompilationDiagnostics? diagnostics, CancellationToken cancellationToken)
    {
        var published = diagnostics?.Rows;
        if (await ReadTypeScriptInputsAsync(command, manifest, published, cancellationToken).ConfigureAwait(false) is not { } inputs)
            return (int)CompileToolExitCode.CompilationFailed;
        var request = command.Request;
        var project = inputs.Project;
        var library = project.MainFile == null;
        if (!library && request.OutputPath!.EndsWith(".rhil", StringComparison.OrdinalIgnoreCase))
        {
            PublishDiagnostics(DiagnosticSnapshot.FromError(DiagnosticCode.OutputWriteFailed, SourceSpan.None,
                "A project with a main file produces a .rmod program. Choose a .rmod output path."), published);
            return (int)CompileToolExitCode.CompilationFailed;
        }
        var result = project.ModuleName == Caldril.TypeScript.Runtime.RuntimeModule.Identity
            ? TypeScriptCompiler.CompileHil(project, 2, default, cancellationToken, request.Options.MetadataOnly)
            : await CompileHilAsync(project, command.Level ?? 4, request.Options.MetadataOnly, cancellationToken).ConfigureAwait(false);
        if (inputs.Diagnostics.ErrorCount != 0)
            result = result with { Diagnostics = DiagnosticSnapshot.Combine([inputs.Diagnostics, result.Diagnostics]) };
        var rows = PublishDiagnostics(result.Diagnostics, published, inputs.SourcePath, inputs.Document, request.Options.MetadataOnly);
        if (request.Options.MetadataOnly)
        {
            TypeScriptMetadataWriter.Write(output, result, inputs.Paths, rows);
            return result.Succeeded ? (int)CompileToolExitCode.Success : (int)CompileToolExitCode.CompilationFailed;
        }
        if (!result.Succeeded)
            return (int)CompileToolExitCode.CompilationFailed;
        try
        {
            if (library)
            {
                // A failed diagnostic output must leave the prior library intact.
                if (diagnostics != null)
                {
                    diagnostics.Written = true;
                    if (!await SaveDiagnosticsAsync(diagnostics.Path, diagnostics.Rows, cancellationToken).ConfigureAwait(false))
                        return (int)CompileToolExitCode.CompilationFailed;
                }
                await Artifacts.WriteLibraryAsync(Path.ChangeExtension(request.OutputPath!, ".rhil"), result.Library!.Bytes,
                    cancellationToken).ConfigureAwait(false);
                return (int)CompileToolExitCode.Success;
            }
            await Artifacts.WriteAsync(request.OutputPath!, result.Image!, cancellationToken).ConfigureAwait(false);
            // spec: CMP-DRIVER-005(9) After the module, which is complete without them.
            if (result.DebugNames is { } names)
                await Artifacts.WriteDebugNamesAsync(request.OutputPath!, names.Render(ModuleContentDigest.Serialize(result.Image!)), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception writeError) when (writeError is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            if (diagnostics != null) diagnostics.Written = false;
            // CMP-DRIVER-004: report a publication failure through the CLI diagnostic stream.
            PublishDiagnostics(DiagnosticSnapshot.FromError(DiagnosticCode.OutputWriteFailed, SourceSpan.None,
                $"Could not write RMOD output '{request.OutputPath}': {writeError.Message}"), published);
            return (int)CompileToolExitCode.CompilationFailed;
        }
        return (int)CompileToolExitCode.Success;
    }

    // spec: CMP-HIL-001(5). Only the toolchain host supplies this immutable snapshot.
    public Func<Task<byte[]>>? FetchDeclarations { get; init; }
    private ImmutableArray<TypeScriptSourceFile> packedDeclarations;

    private async ValueTask<ImmutableArray<TypeScriptSourceFile>> LoadDeclarationsAsync()
    {
        if (FetchDeclarations is null)
            return Declarations.Load(Path.Combine(AppContext.BaseDirectory, "typescript"));
        if (packedDeclarations.IsDefault)
            packedDeclarations = Declarations.Unpack(await FetchDeclarations().ConfigureAwait(false));
        return packedDeclarations;
    }

    private async Task<TypeScriptCompilation> CompileHilAsync(TypeScriptProject project, int level, bool metadata, CancellationToken cancellation)
    {
        try
        {
            var declarations = await LoadDeclarationsAsync().ConfigureAwait(false);
            return TypeScriptCompiler.CompileHil(project, level, declarations, cancellation, metadata,
                prepareLibrary: FetchDeclarations is null ? ReadEmbeddedTrees : null);

            void ReadEmbeddedTrees()
            {
                using var input = typeof(CompileToolApplication).Assembly.GetManifestResourceStream("caldril-compile.declarations")
                    ?? throw new InvalidDataException("Missing declaration trees.");
                ParsedSources.ReadLibrary(input, declarations, Declarations.Expected);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new(null, DiagnosticSnapshot.FromError(DiagnosticCode.InputReadFailed, SourceSpan.None,
                $"Restore the typescript directory shipped with caldril-compile. {error.Message}"));
        }
    }

    private static bool OutsideRoot(string relative) =>
        Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) ||
        relative.StartsWith("..\\", StringComparison.Ordinal);

    // A process may create a new driver for each command. Share at most
    // one immutable snapshot and compare every byte on each read, including
    // when a host has replaced the file without changing its path.
    private static TypeScriptLibrary? verifiedRuntimeLibrary;

    /// <summary>
    /// Does the work a host's first command does once, before there is one: verifies the runtime library and reads
    /// the profile's declarations. Later commands find it done. A failure is thrown and leaves nothing behind, so a
    /// command meets it again.
    /// </summary>
    public async Task WarmTypeScriptAsync(CancellationToken cancellationToken = default)
    {
        var diagnostics = new DiagnosticBag();
        if (await ReadRuntimeLibraryAsync(diagnostics, cancellationToken).ConfigureAwait(false) is null)
            throw new InvalidDataException(diagnostics.Freeze().Items.FirstOrDefault()?.Message ?? "The toolchain has no TypeScript runtime library.");
        Caldril.TypeScript.Frontend.Library.ProfileLibrary.Initialize();
        // spec: CMP-HIL-001(5). Warm the same library cache a level command uses.
        if (FetchDeclarations is not null)
            ParsedSources.WarmLibrary(await LoadDeclarationsAsync().ConfigureAwait(false));
    }

    // The toolchain's TypeScript runtime library, std/Caldril.TypeScript.Runtime.rhil
    // (engineering/typescript-evolution/phase-3/34-runtime-library-in-typescript.html): linked for
    // every TypeScript program, and referenced by one exactly when its code calls one of the
    // library's exports. None for the runtime library's own project, which is compiled without
    // itself, and none when the toolchain has none: a program that needs it is then refused, naming
    // the build step.
    private async ValueTask<TypeScriptLibrary?> ReadRuntimeLibraryAsync(DiagnosticBag diagnostics, CancellationToken cancellationToken)
    {
        if (libraryDirectory is null)
            return null;
        var path = Path.Combine(libraryDirectory, Caldril.TypeScript.Runtime.RuntimeModule.FileName);
        if (!Files.FileExists(path))
            return null;
        try
        {
            var bytes = await Files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            if (Volatile.Read(ref verifiedRuntimeLibrary) is { } verified && bytes.Span.SequenceEqual(verified.Bytes.Span))
                return verified;
            var runtimeLibrary = TypeScriptLibrary.Read(bytes);
            if (runtimeLibrary.Name != Caldril.TypeScript.Runtime.RuntimeModule.Identity)
                throw new InvalidDataException($"The module identity is '{runtimeLibrary.Name}'.");
            Volatile.Write(ref verifiedRuntimeLibrary, runtimeLibrary);
            return runtimeLibrary;
        }
        catch (Exception readError) when (readError is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or NotSupportedException)
        {
            diagnostics.Report(Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, SourceSpan.None,
                $"Cannot read the TypeScript runtime library '{path}': {readError.Message}"));
            return null;
        }
    }

    private int ShowHelp(string? topic)
    {
        output.WriteLine(topic switch
        {
            "compile" => CompileHelp,
            "link" => LinkHelp,
            "fix" => FixHelp,
            _ => GeneralHelp
        });
        return (int)CompileToolExitCode.Success;
    }

    private int ShowStatus()
    {
        output.WriteLine(StatusText);
        return (int)CompileToolExitCode.Success;
    }

    private const string GeneralHelp =
        """
        caldril-compile - compile TypeScript to RMOD v10 for the Caldril VM

        Usage:
          caldril-compile <input.ts|input.rproj> [options]
          caldril-compile compile <input.ts|input.rproj> [options]
          caldril-compile link --host <library> -o <output.rmod> -r <library.rhil> [options]
          caldril-compile fix <input.ts|input.rproj> [options]
          caldril-compile status
          caldril-compile help [compile|link|fix]

        Run 'caldril-compile help compile', 'caldril-compile help link' or 'caldril-compile help fix' for the options.
        Use caldril-run to run the compiled program.
        """;

    private static readonly string CompileHelp =
        $$"""
        Usage:
          caldril-compile <input.ts|input.rproj> [options]
          caldril-compile compile <input.ts|input.rproj> [options]

        Options:
          -o, --output <path>       Program .rmod or library .rhil. Defaults beside the input.
          -r, --reference <path>    Link a library .rhil. Repeat for each library in the graph.
              --lang <ts|typescript>  Read the source as TypeScript, the only language.
              --error-limit <n>     Positive per-stage diagnostic error limit (maximum {{TypeScriptCompiler.MaximumDiagnosticErrorLimit}}).
              --allocation-limit <bytes|unlimited>
                                    Compilation allocation budget, counted as the bytes it allocates in
                                    total (default {{TypeScriptCompiler.DefaultAllocationLimit}}, 1 GiB). unlimited lifts the budget.
              --level 2|3|4         Select the TypeScript level (default 4).
              --rewrite-hil         Replace excluded operations with proven equivalents in HIL. Leave source files unchanged.
                                    Accept .tsx for classic JSX with a known factory and checked arguments.
                                    HIL reads and builds libraries and checks import signatures.
                                    Unsupported exports are refused. HIL never falls back.
                                    --metadata checks the selected level without emitting.
              --debug               Write a debugger module and a .rdbg file.
                                    The module is not a release build.
              --names               Write a .rdbg file for the release build: its types, fields and
                                    functions, no variables. The module is the same without it.
              --called-only         Leave out the methods of linked libraries that nothing calls.
                                    Saves a little compile time. Off by default.
              --source-root <path>  The root an entry file's relative imports stay in (default: its directory).
              --metadata            Check and report source metadata without emitting.
              --diagnostics-out <file>  Write compiler diagnostics as JSON.
          -h, --help                Show this help.

        """;

    private const string StatusText =
        """
        caldril-compile implementation status
          TypeScript checking    available
          RMOD v10 emission       available

        caldril-compile emits verified RMOD v10 modules and never embeds or runs the VM.
        """;
}
