using Caldril.TypeScript.Frontend.Findings;
using System.Collections.Immutable;
using Caldril.Diagnostics;
using Caldril.Core;
using Diagnostic = Caldril.Diagnostics.Diagnostic;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Measurement;

// A measurement run's record of the compilations on one thread, for the coverage baseline that
// the back half's stages are measured against (the TypeScript back-half design, stage S0;
// Caldril.TypeScript.Frontend.Tests/CoverageBaseline.cs reads it). Per pass it keeps:
// - the language checker's errors, every file of the checked program, as CheckedProgram found
//   them under the effective options (CompilerOptions.Profile), with the message template;
// - the catalogue rule (Findings/Refusals.cs) of each refusal, which the diagnostic itself
//   names only by its kind (CMP-SOURCE-006(4));
// - where the profile view and the language checker answer a question the profile check or
//   lowering asked differently (ViewDifferences.cs).
//
// The recorder only reads. Without one installed on the compiling thread every entry point here
// is one null test. With one, both checkers are queried only after the pass has its result, so
// nothing the pass decides or reports depends on the recorder (the baseline compiles each
// program with and without one and compares the modules and diagnostics).
internal sealed class CompilationRecorder
{
    [ThreadStatic] private static CompilationRecorder? current;

    private readonly List<RecordedPass> passes = [];
    private readonly Stack<PassState> open = new();

    internal static CompilationRecorder? Current => current;

    internal IReadOnlyList<RecordedPass> Passes => passes;

    // Installs the recorder on this thread until the result is disposed.
    internal static IDisposable Install(CompilationRecorder recorder)
    {
        if (current is not null)
            throw new InvalidOperationException("A compilation recorder is already installed on this thread.");
        current = recorder;
        return new Uninstall();
    }

    private sealed class Uninstall : IDisposable
    {
        public void Dispose() => current = null;
    }

    internal void BeginPass() => open.Push(new PassState());

    // The pass's checked program and the checker the profile reads it through, before its first program
    // query.
    internal void Checked(CheckedProgram program, Checker view)
    {
        if (!open.TryPeek(out var pass))
            return;
        pass.Language = program.Checker;
        pass.View = view;
        pass.Sources = program.Sources;
        var sources = new HashSet<SourceFile>(program.Sources, ReferenceEqualityComparer.Instance);
        pass.LanguageErrors = [.. program.Errors.Select(error => new LanguageError(
            error.File?.FileName ?? "", error.File is { } file && sources.Contains(file), error.Code, error.Pos, error.End,
            error.MessageKey?.Text ?? error.Message, error.Message))];
    }

    internal void Asked(Node node)
    {
        if (open.TryPeek(out var pass) && pass.View is not null)
            pass.Asked.Add(node);
    }

    internal void Refused(Diagnostic diagnostic, ProfileRule rule)
    {
        if (open.TryPeek(out var pass))
            pass.Rules.Add(new RuleReport(rule.Id, rule.Kind, diagnostic.Span, diagnostic.Message));
    }

    // After the pass has its result: compares the two checkers over what was asked.
    internal void EndPass()
    {
        if (!open.TryPop(out var pass))
            return;
        var differences = ImmutableArray<ViewDifference>.Empty;
        var compared = 0;
        string? failure = null;
        if (pass.Language is { } language && pass.View is { } view)
        {
            try
            {
                (differences, compared) = ViewDifferences.Measure(language, view, pass.Sources, pass.Asked);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                failure = $"{error.GetType().Name}: {error.Message}";
            }
        }
        passes.Add(new RecordedPass(pass.LanguageErrors, [.. pass.Rules], differences, compared, failure));
    }

    private sealed class PassState
    {
        internal Checker? Language;
        internal Checker? View;
        internal IReadOnlyList<SourceFile> Sources = [];
        internal ImmutableArray<LanguageError> LanguageErrors = [];
        internal readonly List<RuleReport> Rules = [];
        internal readonly HashSet<Node> Asked = new(ReferenceEqualityComparer.Instance);
    }
}

// One error of the language checker. Start and End are the checker's offsets in File's text;
// IsSource tells a project source from Caldril's library or a generated declaration file.
internal sealed record LanguageError(string File, bool IsSource, int Code, int Start, int End, string Template, string Message);

internal sealed record RuleReport(string Rule, DiagnosticRefusal Kind, SourceSpan Span, string Message);

internal sealed record RecordedPass(
    ImmutableArray<LanguageError> LanguageErrors,
    ImmutableArray<RuleReport> Rules,
    ImmutableArray<ViewDifference> Differences,
    int ComparedNodes,
    string? MeasurementFailure);
