using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Backend.Emission;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Hil;
using Caldril.Modules;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.HilLowering;
using Caldril.TypeScript.Frontend.Projects;
using Caldril.TypeScript.Runtime;

namespace Caldril.TypeScript.Frontend;

public static partial class TypeScriptCompiler
{
    // CMP-SOURCE-005(7). Neither a project name nor its location grants access
    // to the provider bindings. Compare the already-read project inputs, so a
    // file cannot be replaced between the check and compilation.
    private static bool IsRuntimeSourceSet(ImmutableArray<TypeScriptSourceFile> files)
    {
        const string prefix = "Caldril.TypeScript.Runtime.Library.";
        var assembly = typeof(TypeScriptCompiler).Assembly;
        var expected = assembly.GetManifestResourceNames()
            .Where(static name => name.StartsWith(prefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        if (files.Length != expected.Count)
            return false;
        foreach (var file in files)
        {
            var resource = prefix + file.Path;
            if (!expected.Remove(resource))
                return false;
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            if (reader.ReadToEnd() != file.Text)
                return false;
        }
        return true;
    }

    // spec: CMP-HIL-001(1). Check the sources first. In particular no
    // report about a lowering is a substitute for a TypeScript error.
    // spec: CMP-HIL-006(4)
    // spec: CMP-HIL-024(7)
    internal static TypeScriptCompilation CompileHil(TypeScriptProject project, int level,
        ImmutableArray<TypeScriptSourceFile> library, CancellationToken cancellation, bool metadata = false,
        Action? prepareLibrary = null, Action? beforeWrite = null, CompilationObserver? observer = null, bool singleSource = false)
    {
        TypeScriptCompilation? result = null;
        var stage = "Check";
        Measurement.CompilationRecorder.Current?.BeginPass();
        try
        {
            result = CompileHilCore(project, level, library, metadata, prepareLibrary, beforeWrite,
                observer, out stage, cancellation);
            // Object-internal paths include the owner to distinguish identically
            // named files. Inspection is indexed by the project's input paths.
            if (metadata && result.Sources.IsDefaultOrEmpty && !result.SourcePaths.IsDefaultOrEmpty)
                result = result with { Sources = SourceInspection.Unchecked(project, cancellation) };
            if (metadata && !result.Sources.IsDefaultOrEmpty)
                result = result with { SourcePaths = [.. project.Files.Select(file => file.Path)] };
            return result;
        }
        finally
        {
            Measurement.CompilationRecorder.Current?.EndPass();
            (observer?.Completed ?? PassCompleted)?.Invoke(new(project.ModuleName, project.Files.Length, singleSource,
                metadata, stage, result ?? InputFailure("Compilation aborted.")));
        }
    }

    // spec: CMP-HIL-007(3,4). Missing bodies are refusals until the module is complete.
    private static TypeScriptCompilation CompileHilCore(TypeScriptProject project, int level,
        ImmutableArray<TypeScriptSourceFile> library, bool metadata,
        Action? prepareLibrary, Action? beforeWrite, CompilationObserver? observer, out string stage, CancellationToken cancellation)
    {
        stage = "Check";
        var sources = project.Files;
        if (project.MainFile == null)
            sources = [.. sources.Select(file => file with { Path = project.ModuleName + "/" + file.Path })];
        for (var i = 0; i < sources.Length; i++)
        {
            var path = sources[i].Path;
            if (project.RewriteHil && level >= 2 && path.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase)) continue;
            if (path.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) && !Ast.AstBuilder.IsDeclarationFileName(path) &&
                !path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase)) continue;
            return new(null, DiagnosticSnapshot.FromError(DiagnosticCode.InputReadFailed, new(new SourceId(i + 1), 0, 0),
                $"A project lists only '.ts' source files, not '{path}'.")) { SourcePaths = [.. sources.Select(file => file.Path)] };
        }
        var runtime = project.ModuleName == RuntimeModule.Identity;
        if (runtime)
        {
            if (project.RuntimeLibrary != null || project.MainFile != null || !project.References.IsDefaultOrEmpty ||
                !IsRuntimeSourceSet(project.Files))
                return InputFailure($"The module name '{RuntimeModule.Identity}' is reserved for the complete, unmodified runtime library.");
            level = 2;
        }
        else if (project.RuntimeLibrary == null)
            return InputFailure($"The HIL compiler needs std/{RuntimeModule.FileName}. Build the runtime library with this toolchain.");
        HilProject links = null!;
        var construct = "source types";
        try
        {
            using var budget = new CompilationBudget(project.AllocationLimit, cancellation);
            try
            {
                Caldril.Core.CompilationParts.Start("link");
                project = project with
                {
                    Link = runtime ? new HilLink() : HilLink.Create(project.RuntimeLibrary!, project.References, project.Host == null ? project.ModuleName : null),
                    Debug = project.Debug || project.MainFile == null && project.Host == null,
                };
            }
            catch (InvalidDataException failure)
            {
                return new(null, DiagnosticSnapshot.FromError(DiagnosticCode.ReferenceReadFailed, SourceSpan.None, failure.Message))
                    { SourcePaths = [.. project.Files.Select(file => file.Path)] };
            }
            links = new HilProject(project)
            {
                Level4 = level == 4,
                RewriteLevel = project.RewriteHil && !runtime ? level : null,
            };
            if (project.Host is { } host)
            {
                if (metadata) return InputFailure("A host link has no source metadata.");
                var hosted = links.HostProgram(host);
                return Generate(project, links, hosted, [], new DiagnosticBag(project.DiagnosticErrorLimit),
                    new DiagnosticSnapshot([], 0, false), observer, beforeWrite, ref stage, ref construct);
            }
            // spec: CMP-HIL-001(1). Level 4 adds the four TypeScript flow checks,
            // independently of the runtime profile's override requirement.
            var options = runtime ? Checking.CompilerOptions.Profile : level == 4 ? HilCompiler.Ordinary with
            {
                NoImplicitReturns = true,
                NoFallthroughCasesInSwitch = true,
                AllowUnreachableCode = false,
                AllowUnusedLabels = false,
            } : HilCompiler.Ordinary;
            observer?.Enter(stage, construct);
            prepareLibrary?.Invoke();
            Caldril.Core.CompilationParts.Start("check");
            var analysis = runtime
                ? Analyze(sources, new TypeScriptAnalysisOptions(DiagnosticErrorLimit: project.DiagnosticErrorLimit,
                    QueryAllocationLimit: project.AllocationLimit, SourceAllocationLimit: project.AllocationLimit) { Project = links }, cancellation)
                : HilCompiler.Check(sources, library, options, project.DiagnosticErrorLimit, project.AllocationLimit, links, cancellation);
            // spec: CMP-HIL-006(39,40). A literal base choice or a proved
            // first iteration can change TypeScript's view of later code.
            // Bind a fresh tree and require the full check at this level.
            if (links.RewriteLevel is { } mode && links.AlternativeBindings(analysis) is { } prepare)
            {
                var revised = new HilProject(project) { Level4 = links.Level4, RewriteLevel = mode, BeforeBinding = prepare };
                var checkedAgain = HilCompiler.Check(sources, library, options, project.DiagnosticErrorLimit,
                    project.AllocationLimit, revised, cancellation);
                if (!checkedAgain.Diagnostics.HasErrors && !checkedAgain.LimitExceeded)
                    (links, analysis) = (revised, checkedAgain);
            }
            BeforeProfile?.Invoke(analysis.SourcePaths[..sources.Length], analysis.Diagnostics);
            if (analysis.Diagnostics.HasErrors || analysis.LimitExceeded)
                // spec: CMP-DRIVER-003(1), CMP-HIL-001(6). Inspect checked declarations even on source errors.
                return new(null, analysis.Diagnostics)
                {
                    SourcePaths = analysis.SourcePaths[..sources.Length],
                    LimitExceeded = analysis.LimitExceeded,
                    Sources = metadata && !analysis.LimitExceeded ? links.Inspect(analysis) : [],
                };
            CompilationBudget.Checkpoint();
            Caldril.Core.CompilationParts.Start("build");
            var errors = new DiagnosticBag(project.DiagnosticErrorLimit);
            var ids = sources.Select((source, index) => (source.Path, Id: new SourceId(index + 1)))
                .ToDictionary(pair => pair.Path, pair => pair.Id, StringComparer.Ordinal);
            SourceSpan Span(Place at) => at.File != null && ids.TryGetValue(at.File, out var id) ?
                new(id, at.Start, Math.Max(0, at.End - at.Start)) : SourceSpan.None;

            // spec: CMP-HIL-001(2). Several operations may describe one use.
            // Function bodies need not be visited in source order. Apply
            // the diagnostic limit only after putting uses in order.
            var uses = new List<Diagnostic>();
            HashSet<(string, int, string)> seen = [];
            // spec: CMP-HIL-007(1). A second profile check could pre-empt
            // the level diagnostic. Check decorators first.
            foreach (var op in links.DecoratorUses()) CheckUse(op);
            Program program;
            List<HilShapes.ViewCheck>? viewChecks = links.RewriteLevel >= 2 ? [] : null;
            try
            {
                links.CheckTokenUses(analysis.Language, errors);
                links.CheckForms(analysis.Language, level, errors);
                if (uses.Count == 0 && !errors.HasErrors) links.PrepareLink(analysis, errors);
                if (errors.HasErrors) return Stop();
                // Provider declarations can also be refused while building the HIL.
                // Preserve the checked dependency closure for those diagnostics.
                Action compare;
                (program, compare) = HilCompiler.Build(analysis, project.ModuleName, options, null, null, cancellation,
                    links, project.Recording, viewChecks: viewChecks);
                compare();
            }
            catch (NotSupportedException missing) when (metadata && ResourceFailure(missing) == null)
            {
                // A declaration can be refused before layout returns its diagnostics.
                return DeclarationFailure(missing) with { Sources = links.Inspect(analysis) };
            }
            Caldril.Core.CompilationParts.Start("refuse");
            var own = program with { Modules = program.Modules.TakeLast(sources.Length).ToArray() };
            // spec: CMP-HIL-006(21). The source comparison sees the original operations.
            // Check the actual replacement bodies before lowering or publishing them.
            if (links.RewriteLevel is { } selected)
                HilAlternatives.Rewrite(own, selected, project.MainFile, analysis.Language, project.Recording, project.Debug, viewChecks);
            project.Recording?.Linked(program, project.Link!);
            if (Verifier.Check(own, project.Link.VerifiedFunctions) is [var invalid, ..]) throw new InvalidOperationException(invalid);
            links.CheckStarts(own, Span, errors);
            foreach (var (_, op) in own.Ops) CheckUse(op);
            foreach (var view in links.ImplicitViews) CheckUse(view);

            void CheckUse(Op op)
            {
                CompilationBudget.Checkpoint();
                // spec: CMP-HIL-001(2). The typed emitter cannot use an
                // unsupported operation. Report it with its source span.
                if (op.Kind == OpKind.Unsupported)
                    uses.Add(Diagnostic.Error(DiagnosticCode.HirLoweringError, Span(op.At),
                        MissingFeature.Explain(op.Name ?? "this expression", op)).Unavailable());
                // spec: CMP-HIL-006(50). Level four has its own JSX ban.
                // Earlier levels also require every element to become a call.
                if (op.Kind == OpKind.Element && level < 4 && project.RewriteHil)
                    uses.Add(Diagnostic.Error(DiagnosticCode.TypeCheckError, Span(op.At),
                        "JSX requires a known classic factory and compatible arguments.").AtLevel());
                foreach (var ban in Bans.Refusals(op, level))
                {
                    // The same pattern may also use Annex B syntax.
                    var pattern = op.PatternError != null && ban.Name is "unsupported regular expression" or "Annex B syntax";
                    var at = pattern ? op.PatternError!.At : op.At;
                    if (seen.Add((at.File, at.Start, pattern ? "unsupported regular expression" : ban.Name)))
                        uses.Add(links.JsonPlacement(op, analysis.Language, Diagnostic.Error(DiagnosticCode.TypeCheckError, Span(at),
                            LevelMessages.Explain(ban, op, level)).AtLevel() with
                        {
                            Fixes = links.Repairs(op, ban.Name, analysis.Language),
                        }));
                }
            }
            foreach (var (at, message) in program.Refused)
                uses.Add(Diagnostic.Error(DiagnosticCode.HirLoweringError, Span(at), message).Unavailable());
            foreach (var use in uses.OrderBy(static item => item.Span.Source.Value).ThenBy(static item => item.Span.Start))
                errors.Report(use);
            // spec: CMP-HIL-001(6), CMP-HIL-023(5). Keep the checked source
            // rows on layout and level refusals. Stop before lowering.
            DiagnosticSnapshot Diagnostics() => links.Diagnostics(analysis.Diagnostics, errors, uses);
            TypeScriptCompilation Stop() =>
                new(null, Diagnostics())
                {
                    SourcePaths = metadata ? analysis.SourcePaths[..sources.Length] : analysis.SourcePaths,
                    Sources = metadata ? links.Inspect(analysis) : [],
                };
            if (errors.HasErrors) return Stop();

            if (metadata || links.Missing.Count != 0) return Refusals();

            if (project.MainFile == null)
            {
                // Check definitions even when no current client calls them.
                if (links.CheckingBodies)
                {
                    stage = "HilBodies";
                    var checkedBodies = ProgramLowering.Lower(program, program.Modules[^1].File, links, project.Recording?.Lowering());
                    if (links.Missing.Count != 0) return Refusals();
                    if (checkedBodies.Program == null)
                        throw new InvalidOperationException("Library body checking produced no result.");
                }
                links.FinishLibrary(program);
                stage = "HilPublication";
                var bytes = HilObject.Write(project.Link!, level, project.RuntimeLibrary?.Digest ?? "");
                return new(null, Diagnostics()) { SourcePaths = analysis.SourcePaths, Library = TypeScriptLibrary.Read(bytes) };
            }

            return Generate(project, links, program, analysis.SourcePaths[..sources.Length], errors, Diagnostics(),
                observer, beforeWrite, ref stage, ref construct);

            TypeScriptCompilation Refusals()
            {
                foreach (var ((at, reason), op) in links.Missing.OrderBy(use => Span(use.Key.At).Source.Value)
                    .ThenBy(use => use.Key.At.Start))
                    errors.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, Span(at), MissingFeature.Explain(reason, op))
                        .Unavailable());
                return Stop();
            }
        }
        catch (Exception error) when (ResourceFailure(error) is { } limit)
        {
            return LimitFailure(sources, "HIL", limit);
        }
        // spec: TS-LINK-001(5). A malformed dependency is a link
        // diagnostic. Keep the emitter's exact contract failure.
        catch (InvalidDataException mismatch) when (links?.EmissionStage == null)
        {
            return new(null, DiagnosticSnapshot.FromError(DiagnosticCode.ReferenceReadFailed, SourceSpan.None, mismatch.Message))
                { SourcePaths = [.. sources.Select(file => file.Path)] };
        }
        catch (ImportedClassContractException mismatch)
        {
            var failures = new DiagnosticBag();
            failures.Report(Diagnostic.Error(DiagnosticCode.ReferenceReadFailed, SourceSpan.None, mismatch.Message));
            return new(null, failures.Freeze()) { SourcePaths = [.. sources.Select(file => file.Path)] };
        }
        // spec: VM-LOAD-019(5). Allocation knows the final frame size.
        catch (Caldril.Bytecode.FrameLimitException limit)
        {
            return new(null, DiagnosticSnapshot.FromError(DiagnosticCode.CompilationLimit, SourceSpan.None, limit.Message))
                { SourcePaths = [.. sources.Select(file => file.Path)] };
        }
        // spec: CMP-HIL-007(4). Even NotSupportedException here is a compiler defect.
        catch (Exception error) when (links?.EmissionStage != null && Unexpected(error))
        {
            return InternalFailure(sources, stage + " " + links.EmissionStage, construct, error);
        }
        catch (NotYetException missing)
        {
            return Unsupported(MissingFeature.Explain(missing.Message, null));
        }
        catch (Caldril.Shapes.Pause)
        {
            return Unsupported(MissingFeature.Explain("a type that keeps growing", null));
        }
        catch (NotSupportedException missing)
        {
            return DeclarationFailure(missing);
        }
        catch (Exception error) when (Unexpected(error))
        {
            return InternalFailure(sources, stage, construct, error);
        }

        TypeScriptCompilation DeclarationFailure(NotSupportedException missing) =>
            missing is SourceRefusal { Rule: { } rule } source
                ? new(null, new DiagnosticSnapshot([Diagnostic.Error(DiagnosticCode.TypeCheckError,
                    links.SourceOf(source.Site), source.Message).Refused(rule)], 1, false)) { SourcePaths = [.. sources.Select(file => file.Path)] }
                :
            Unsupported(MissingFeature.Declaration(missing.Message),
                missing switch
                {
                    SourceRefusal issue => links.SourceOf(issue.Site),
                    FunctionEmissionException failure => failure.Declaration,
                    _ => SourceSpan.None,
                });

        TypeScriptCompilation Unsupported(string message, SourceSpan span = default)
        {
            var diagnostic = Diagnostic.Error(DiagnosticCode.HirLoweringError, span, message).Unavailable();
            var bag = new DiagnosticBag();
            bag.Report(diagnostic);
            return new(null, bag.Freeze()) { SourcePaths = [.. sources.Select(file => file.Path)] };
        }
    }

    private static TypeScriptCompilation Generate(TypeScriptProject project, HilProject links, Program program,
        ImmutableArray<string> paths, DiagnosticBag errors, DiagnosticSnapshot diagnostics,
        CompilationObserver? observer, Action? beforeWrite, ref string stage, ref string construct)
    {
        if (links.LibraryStartConflict(program) is { } conflict)
            return new(null, DiagnosticSnapshot.Combine([diagnostics, new([conflict], 1, false)])) { SourcePaths = paths };

        // spec: CMP-HIL-007(4). A requested level requires every body from HIL.
        stage = "HilBodies";
        construct = "executable program";
        observer?.Enter(stage, construct);
        Caldril.Core.CompilationParts.Start("lower");
        LoweringStarted?.Invoke(project.ModuleName, !errors.HasErrors && links.Missing.Count == 0);
        var typed = ProgramLowering.Lower(program, project.MainFile, links, project.Recording?.Lowering()).Program;
        if (typed == null)
        {
            if (links.EmissionStage != null || !errors.HasErrors && links.Missing.Count == 0)
                throw new InvalidOperationException(FailureMessage());
            foreach (var ((at, reason), op) in links.Missing)
            {
                var index = paths.IndexOf(at.File);
                var span = index < 0 ? SourceSpan.None : new(new SourceId(index + 1), at.Start, Math.Max(0, at.End - at.Start));
                errors.Report(Diagnostic.Error(DiagnosticCode.HirLoweringError, span, MissingFeature.Explain(reason, op))
                    .Unavailable());
            }
            return new(null, InSourceOrder(DiagnosticSnapshot.Combine([diagnostics, errors.Freeze()]))) { SourcePaths = paths };
        }

        string FailureMessage() => errors.Freeze().Items.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)?.Message
            ?? "The compiler returned no module or diagnostic.";

        stage = "Emit";
        links.EmissionStage = "module writer";
        var executable = typed with
        {
            Identity = new Caldril.Modules.ModuleIdentity(project.ModuleName),
            SourceNames = [.. links.SourceNames],
            DeferDebugDocuments = true, StatesVariables = project.Debug,
            CheckPosition = links.CheckPosition,
        };
        construct = "module image";
        observer?.Enter(stage, construct);
        beforeWrite?.Invoke();
        Caldril.Core.CompilationParts.Start("write");
        var compiled = project.Debug ? ModuleEmitter.Compile(executable) :
            project.ReleaseNames ? ModuleEmitter.EmitNamed(executable) : null;
        var image = compiled?.Image ?? ModuleEmitter.Emit(executable);
        links.EmissionStage = "module verification";
        Caldril.Core.CompilationParts.Start("verify");
        var check = ModuleVerifier.Verify(image);
        if (!check.IsValid) throw new InvalidOperationException(string.Join("\n", check.Errors));
        if (ModuleVerifier.VerifySymbolLinks(image, executable.References.Select(reference => reference.Image)) is { } mismatch)
            throw new InvalidOperationException(mismatch);
        CompilationBudget.Checkpoint();
        Caldril.Core.CompilationParts.Start("end");
        return new(image, diagnostics)
        {
            SourcePaths = paths, DebugNames = compiled?.DebugNames,
        };
    }
}
