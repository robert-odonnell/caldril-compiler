using System.Collections.Immutable;
using System.Globalization;
using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.Source;

namespace Caldril.TypeScript.Frontend;

// One way to change a program so that a diagnostic goes away. Id names it for a person or a
// script: the place of the diagnostic and the repair's name, `src/main.ts:12:5/type-import`.
public sealed record Repair(string Id, string Name, bool PreservesMeaning, string Description, ImmutableArray<DiagnosticEdit> Edits)
{
    // The diagnostic it repairs.
    public required Diagnostic Finding { get; init; }

    // A repair is of one snapshot of the sources: its edits are places in their text.
    internal RepairSession Session { get; init; } = null!;
}

public enum RepairState
{
    // The edited program no longer has the diagnostic, and has no error it did not have.
    Valid,
    // Not shown to be valid. Reason says why, and New holds the errors the edit brings up.
    Declined,
    // The budget ran out first.
    NotChecked,
}

public sealed record RepairResult(RepairState State, string Reason, ImmutableArray<Diagnostic> New)
{
    internal static RepairResult Valid { get; } = new(RepairState.Valid, "", []);
    internal static RepairResult NotChecked { get; } = new(RepairState.NotChecked, "It was not checked: the budget ran out.", []);

    internal static RepairResult Declined(string reason, ImmutableArray<Diagnostic> found = default) =>
        new(RepairState.Declined, reason, found.IsDefault ? [] : found);
}

// How many more times a request may compile the program.
public sealed class RepairBudget(int compilations)
{
    public int Left { get; private set; } = compilations;

    internal bool Take() => Left > 0 && Left-- > 0;
}

// Several repairs applied together. Files are the sources with every one of Applied, which hold
// together; Left has the others, each with the reason.
public sealed record RepairBatch(ImmutableArray<Repair> Applied, ImmutableArray<(Repair Repair, string Reason)> Left,
    ImmutableArray<TypeScriptSourceFile> Files);

// The repairs of one program (the back-half design, sections 2.6 and 2.7). The program is an
// immutable snapshot: its sources, its linked modules and its limits. A repair is valid when the
// edited program, compiled whole, no longer has the diagnostic and has no error that the program
// did not have before. Nothing here writes a file.
//
// An error of the edited program is one the program had before when its rule or TypeScript code and
// its message are the same, and its place is where the edits moved the old place to
// (SourceEdits.Moves). Each old error answers for one new one, so a second error of the same kind
// in the same function is not taken for the first.
public sealed class RepairSession
{
    private readonly Func<ImmutableArray<TypeScriptSourceFile>, TypeScriptCompilation> compile;
    private readonly Dictionary<string, RepairResult> results = new(StringComparer.Ordinal);

    // spec: CMP-DRIVER-009(1,2). Each edit uses the original level and declarations.
    public RepairSession(TypeScriptProject project, TypeScriptLevel? level = null, CancellationToken cancellationToken = default)
        : this(Require(project).Files, CompileWith(project, level, cancellationToken))
    {
    }

    private static Func<ImmutableArray<TypeScriptSourceFile>, TypeScriptCompilation> CompileWith(
        TypeScriptProject project, TypeScriptLevel? level, CancellationToken cancellationToken)
    {
        level ??= new TypeScriptLevel(4, Path.Combine(AppContext.BaseDirectory, "typescript"));
        return files => level.Compile(project with
        {
            Files = files,
            DiagnosticErrorLimit = TypeScriptCompiler.MaximumDiagnosticErrorLimit,
        }, cancellationToken: cancellationToken);
    }

    private RepairSession(ImmutableArray<TypeScriptSourceFile> files, Func<ImmutableArray<TypeScriptSourceFile>, TypeScriptCompilation> compile)
    {
        this.compile = compile;
        // A place in the text is counted after a byte order mark.
        Files = [.. files.Select(static file => file.WithoutLeadingBom())];
        Compilation = compile(Files);
        Repairs = Read();
    }

    public static RepairSession OfSource(TypeScriptProject project, TypeScriptLevel? level = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        _ = project.Files.Single();
        return new(project, level);
    }

    private static TypeScriptProject Require(TypeScriptProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project;
    }

    public ImmutableArray<TypeScriptSourceFile> Files { get; }

    // The program as it is, with every error.
    public TypeScriptCompilation Compilation { get; }

    // Why the program's errors may not be all of them, or null. No repair can be checked then.
    public string? Incomplete => WhyIncomplete(Compilation);

    // In the order of the diagnostics.
    public ImmutableArray<Repair> Repairs { get; }

    // The same program with other text, for the repairs that are left after some were applied.
    public RepairSession With(ImmutableArray<TypeScriptSourceFile> files) => new(files, compile);

    // Whether the repair holds on its own. Asked again, it answers without compiling.
    public RepairResult Check(Repair repair, RepairBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        Own(repair);
        if (results.TryGetValue(repair.Id, out var known))
            return known;
        var result = Check([repair], SourceEdits.None.With(repair.Edits)!, budget);
        if (result.State != RepairState.NotChecked)
            results.Add(repair.Id, result);
        return result;
    }

    // Whether the repair is the one to make without asking: it keeps the program's meaning, it is
    // valid, and every other repair of the diagnostic that keeps the meaning was checked and is not.
    public bool IsTheFix(Repair repair, RepairBudget budget) =>
        repair.PreservesMeaning && Check(repair, budget).State == RepairState.Valid &&
        Repairs.All(other => other == repair || !other.PreservesMeaning || !ReferenceEquals(other.Finding, repair.Finding) ||
            Check(other, budget).State == RepairState.Declined);

    // The repairs applied together. If they do not hold as a whole, they are added one at a time,
    // and one that does not hold with those before it is left out.
    public RepairBatch Apply(ImmutableArray<Repair> repairs, RepairBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var left = ImmutableArray.CreateBuilder<(Repair, string)>();
        var chosen = new List<Repair>();
        var edits = SourceEdits.None;
        foreach (var repair in repairs)
        {
            Own(repair);
            if (edits.With(repair.Edits) is { } more)
            {
                chosen.Add(repair);
                edits = more;
            }
            else
                left.Add((repair, "It changes the same text as another repair."));
        }
        if (chosen.Count == 0)
            return new([], left.ToImmutable(), Files);
        var whole = Check(chosen, edits, budget);
        if (whole.State == RepairState.Valid)
            return new([.. chosen], left.ToImmutable(), edits.Apply(Files));

        var applied = new List<Repair>();
        edits = SourceEdits.None;
        foreach (var repair in chosen)
        {
            var more = edits.With(repair.Edits)!;
            // One repair alone is what was just checked.
            var result = chosen.Count == 1 ? whole : Check([.. applied, repair], more, budget);
            if (result.State == RepairState.Valid)
            {
                applied.Add(repair);
                edits = more;
            }
            else
                left.Add((repair, result.Reason));
        }
        return new([.. applied], left.ToImmutable(), edits.Apply(Files));
    }

    private void Own(Repair repair)
    {
        ArgumentNullException.ThrowIfNull(repair);
        if (!ReferenceEquals(repair.Session, this))
            throw new ArgumentException($"The repair '{repair.Id}' was made for another version of the sources. Ask for the repairs again.", nameof(repair));
    }

    private RepairResult Check(IReadOnlyList<Repair> repairs, SourceEdits edits, RepairBudget budget)
    {
        if (Incomplete is { } unknown)
            return RepairResult.Declined($"No repair of this program can be checked: {unknown}.");
        if (!budget.Take())
            return RepairResult.NotChecked;
        var edited = compile(edits.Apply(Files));
        if (WhyIncomplete(edited) is { } reason)
            return RepairResult.Declined($"The edited program cannot be checked: {reason}.");

        var before = Errors(Compilation).Where(error => !repairs.Any(repair => ReferenceEquals(repair.Finding, error))).ToList();
        var found = ImmutableArray.CreateBuilder<Diagnostic>();
        foreach (var error in Errors(edited))
        {
            var partner = before.FindIndex(old => SameCause(old, error) &&
                (old.Span.IsValid && error.Span.IsValid ? edits.Moves(old.Span, error.Span) : old.Span.IsValid == error.Span.IsValid));
            if (partner >= 0)
                before.RemoveAt(partner);
            else
                found.Add(error);
        }
        if (found.Count == 0)
            return RepairResult.Valid;
        return found.Any(error => repairs.Any(repair => SameCause(repair.Finding, error)))
            ? RepairResult.Declined("The edited program still has the error, or has it in another place.", found.ToImmutable())
            : RepairResult.Declined("The edited program has an error that was not reported before.", found.ToImmutable());
    }

    private static bool SameCause(Diagnostic a, Diagnostic b) =>
        a.Code == b.Code && a.ExternalCode == b.ExternalCode && a.Rule == b.Rule && a.Message == b.Message;

    private static IEnumerable<Diagnostic> Errors(TypeScriptCompilation compilation) =>
        compilation.Diagnostics.Items.Where(static item => item.IsError);

    private static string? WhyIncomplete(TypeScriptCompilation compilation) =>
        compilation.LimitExceeded ? "it reaches a limit of the compiler"
        : compilation.Diagnostics.IsTruncated ? "it has too many errors"
        : compilation.Diagnostics.Items.Any(static item => item.Code == DiagnosticCode.InternalCompilerError) ? "the compiler failed on it"
        : null;

    private ImmutableArray<Repair> Read()
    {
        var repairs = ImmutableArray.CreateBuilder<Repair>();
        var texts = new Dictionary<int, SourceText>();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var finding in Errors(Compilation))
        {
            foreach (var fix in finding.Fixes)
            {
                // An edit of a generated source has nowhere to go.
                if (!finding.Span.IsValid ||
                    fix.Edits.Any(edit => edit.Span.Source.Value > Files.Length) || finding.Span.Source.Value > Files.Length)
                    continue;
                var name = fix.Name ?? "unnamed";
                var id = $"{Place(finding.Span)}/{name}";
                ids[id] = ids.GetValueOrDefault(id) + 1;
                if (ids[id] > 1)
                    id = $"{id}#{ids[id].ToString(CultureInfo.InvariantCulture)}";
                repairs.Add(new(id, name, fix.PreservesMeaning, fix.Description, fix.Edits) { Finding = finding, Session = this });
            }
        }
        return repairs.ToImmutable();

        string Place(SourceSpan span)
        {
            var source = span.Source.Value;
            if (!texts.TryGetValue(source, out var text))
                texts.Add(source, text = SourceText.From(Files[source - 1].Text));
            var position = text.GetLinePosition(span.Start);
            return string.Create(CultureInfo.InvariantCulture, $"{Files[source - 1].Path}:{position.Line}:{position.Column}");
        }
    }
}
