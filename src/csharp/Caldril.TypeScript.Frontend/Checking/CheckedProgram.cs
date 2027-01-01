using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Checking;

internal enum ProgramCheckState
{
    Unchecked,
    Complete,
    TypeLimit,
    Canceled,
}

// The gate of 03-profile.md section 1, rule 4: a program compiles only when the language checker,
// which has no profile rule, completes its check of the whole program and finds no error. The
// program is every file the checker was built over: the sources, the linked libraries' generated
// declarations and Caldril's own library.
internal sealed class CheckedProgram
{
    private readonly Action<Checker>? resolveAliases;
    private readonly IReadOnlySet<SourceFile> library;
    private CheckerDiagnostic[]? errors;

    internal Checker Checker { get; }
    internal IReadOnlyList<SourceFile> Sources { get; }
    internal ProgramCheckState State { get; private set; }

    // The errors of the completed check, whether or not a comment consumed them or a source has
    // them. A check that stopped has no error list, so it cannot be read as a program without errors.
    internal CheckerDiagnostic[] Errors => State == ProgramCheckState.Complete ? errors! :
        throw new InvalidOperationException($"The program's check is not complete ({State}).");

    // A type that could not be resolved, where the checker reported no error for it.
    internal (Node? Site, string Construct)? Circular { get; private set; }

    internal bool IsAccepted => Errors.Length == 0 && Circular is null;

    // The library is the fixed declarations a compiler brings along: without one, Caldril's own.
    internal CheckedProgram(Checker checker, IReadOnlyList<SourceFile> sources, Action<Checker>? resolveAliases = null, IReadOnlySet<SourceFile>? library = null)
    {
        this.library = library ?? new HashSet<SourceFile> { Library.ProfileLibrary.Instance.File };
        Checker = checker;
        Sources = sources;
        this.resolveAliases = resolveAliases;
    }

    // Forces everything a later question could still find, then freezes the checker.
    internal CheckedProgram Complete()
    {
        if (State != ProgramCheckState.Unchecked)
            throw new InvalidOperationException("A program is checked once.");
        try
        {
            Checker.ChecksImportTypeArguments = true;
            Checker.MergeModuleAugmentations();
            // A library has no error of its own (LanguageGateTests, HilTests.Library). Only a
            // declaration the program merges into one of its globals can give it one.
            var checksLibrary = Checker.IsMergedInto(library);
            foreach (var file in Checker.InDependencyOrder([.. Sources, .. Checker.Files.Except(Sources)
                .Where(file => checksLibrary || !library.Contains(file))]))
                Checker.GetDiagnostics(file);
            resolveAliases?.Invoke(Checker);
            // Also runs the deferred diagnostics.
            errors = ProgramDiagnostics.Errors(Checker, Sources, keepConsumed: true);
            Circular = Checker.UnresolvedCircularType;
            if (Checker.WasCanceled)
                throw new OperationCanceledException("The check was cancelled.");
        }
        catch (OperationCanceledException)
        {
            State = ProgramCheckState.Canceled;
            throw;
        }
        catch (Exception error) when (TypeScriptCompiler.ResourceFailure(error) is not null)
        {
            State = ProgramCheckState.TypeLimit;
            throw;
        }
        State = Checker.TypeLimitReached ? ProgramCheckState.TypeLimit : ProgramCheckState.Complete;
        Checker.Freeze();
        return this;
    }

    // The checker the profile and lowering read the program through: the language checker, unless the
    // program reads something at a type that may no longer be what it holds
    // (Profile/Checker.HeldReads.cs). What such a read gives reaches the variables, members and
    // calls inferred from it, so a second checker of the same files works those out.
    internal Checker ProfileChecker() => IsAccepted && Checker.HasHeldReads() ? Checker.HeldView() : Checker;

    // Asked again before emission. A question asked of the checker since must not have found an
    // error the gate did not see.
    internal void RequireStable()
    {
        if (!IsAccepted)
            throw new CheckerFailureException(Sources[0], new InvalidOperationException("A program TypeScript rejects reached the compiler's back half."));
        if (Checker.ErrorSinceFreeze is { } late)
            throw CheckerFailureException.FoundLate(late, Sources[0]);
        if (Checker.UnresolvedCircularType is { } cycle)
            throw new UnresolvedCircularTypeException(cycle.Site, cycle.Construct);
    }
}

internal sealed partial class Checker
{
    private IReadOnlyList<CheckerDiagnostic>? frozenDiagnostics;

    internal void Freeze() => frozenDiagnostics = Diagnostics;

    // TypeScript has no error for `import('./a').Box<{ x: Missing }>`, nor for the arguments of an
    // import type that it cannot resolve. A program that compiles names only what there is.
    internal bool ChecksImportTypeArguments { get; set; }

    internal CheckerDiagnostic? ErrorSinceFreeze => frozenDiagnostics is { } known ? ErrorBeside(known) : null;

    // The first error found since these were all. Diagnostics are in source order, so a new one can be anywhere.
    internal CheckerDiagnostic? ErrorBeside(IReadOnlyList<CheckerDiagnostic> known) => Diagnostics is { } current && current.Count > known.Count ?
        current.Except(known, ReferenceEqualityComparer.Instance).Cast<CheckerDiagnostic>().First() : null;

    // A rule or a merged declaration would change what the completed check answered.
    private void RequireUnfrozen()
    {
        if (frozenDiagnostics is not null)
            throw new InvalidOperationException("A completely checked program takes no further rule or declaration.");
    }

    // Whether another file adds a declaration to a global that this library declares.
    internal bool IsMergedInto(IReadOnlySet<SourceFile> library) => globals.All().Any(entry => entry.Value.Declarations is { Count: > 1 } declarations &&
        declarations.Any(node => library.Contains(Utilities.GetSourceFileOfNode(node)!)) && declarations.Any(node => !library.Contains(Utilities.GetSourceFileOfNode(node)!)));
}
