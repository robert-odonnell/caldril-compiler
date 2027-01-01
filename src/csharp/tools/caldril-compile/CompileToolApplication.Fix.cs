using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend;

namespace Caldril.Tools.CompileTool;

// spec: CMP-DRIVER-009. `caldril-compile fix`: the repairs of a TypeScript program (RepairSession). Only a repair that was
// checked by compiling the edited program is written, and only over the text it was checked with.
public sealed partial class CompileToolApplication
{
    // Compilations of the edited program that one command may make.
    private const int FixBudget = 200;

    private const string FixHelp =
        """
        Usage:
          caldril-compile fix <input.ts|input.rproj> [options]

        Lists the repairs the compiler has for the program's errors. Each was checked by
        compiling the changed program: it holds if its error is gone and nothing new appears.
        A repair that keeps the program's meaning, and is the only one that does, is the fix.

        Options:
              --level 2|3|4         Check the program and every edit at this level (default 4).
              --apply <id>          Apply this repair; repeatable. Writes nothing unless all of them hold.
              --all                 Apply every fix that holds together with the others.
              --dry-run             Say what --apply or --all would write, and write nothing.
              --diagnostics-out <file>  Write the program's diagnostics as JSON, as 'caldril-compile compile' does,
                                    each fix with its id and what checking it showed.
          -r, --reference, --lang, --source-root and --allocation-limit are as in 'caldril-compile help compile'.
          -h, --help                Show this help.
        """;

    private async Task<int> FixAsync(FixCommand command, CancellationToken cancellationToken)
    {
        if (command.DiagnosticsPath is not { } path)
            return await FixCoreAsync(command, published: null, cancellationToken).ConfigureAwait(false);
        var published = new List<PartDiagnostic>();
        var result = await FixCoreAsync(command, published, cancellationToken).ConfigureAwait(false);
        return await SaveDiagnosticsAsync(path, published, cancellationToken).ConfigureAwait(false) ? result : (int)CompileToolExitCode.CompilationFailed;
    }

    private async Task<int> FixCoreAsync(FixCommand command, List<PartDiagnostic>? published, CancellationToken cancellationToken)
    {
        var program = command.Program;
        var (manifest, failed) = program.Request.Input is CompilerInput.ProjectFile file
            ? await ReadTypeScriptProjectAsync(file.Path, cancellationToken, published).ConfigureAwait(false) : default;
        if (failed)
            return (int)CompileToolExitCode.CompilationFailed;
        if (await ReadTypeScriptInputsAsync(program, manifest, published, cancellationToken).ConfigureAwait(false) is not { } inputs)
            return (int)CompileToolExitCode.CompilationFailed;

        // spec: CMP-DRIVER-009(2), CMP-HIL-001(5)
        RepairSession session;
        try
        {
            var level = new TypeScriptLevel(program.Level!.Value, await LoadDeclarationsAsync().ConfigureAwait(false));
            session = new(inputs.Project, level, cancellationToken);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            PublishDiagnostics(DiagnosticSnapshot.FromError(DiagnosticCode.InputReadFailed, Caldril.Core.SourceSpan.None,
                $"Restore the typescript directory shipped with caldril-compile. {failure.Message}"), published);
            return (int)CompileToolExitCode.CompilationFailed;
        }
        if (session.Incomplete is { } reason)
        {
            PublishDiagnostics(session.Compilation.Diagnostics, published, inputs.SourcePath, inputs.Document);
            error.WriteLine($"caldril-compile: no repair of this program can be checked: {reason}.");
            return (int)CompileToolExitCode.CompilationFailed;
        }
        var budget = new RepairBudget(FixBudget);
        if (command.All || command.Apply.Length != 0)
            return await ApplyRepairsAsync(command, inputs, session, budget, cancellationToken).ConfigureAwait(false);
        ListRepairs(session, budget);
        // spec: CMP-DRIVER-009(5)
        published?.AddRange(session.Compilation.Diagnostics.Items.Select(diagnostic =>
            DiagnosticWriter.Publish(diagnostic, inputs.SourcePath, inputs.Document, fix => Checked(session, budget, diagnostic, fix))));
        return (int)CompileToolExitCode.Success;
    }

    private void ListRepairs(RepairSession session, RepairBudget budget)
    {
        var fixes = 0;
        foreach (var repair in session.Repairs)
        {
            var result = session.Check(repair, budget);
            var isTheFix = session.IsTheFix(repair, budget);
            fixes += isTheFix ? 1 : 0;
            output.WriteLine($"{repair.Id}: {(isTheFix ? "the fix" : State(repair, result))}");
            output.WriteLine($"  {repair.Finding.Message}");
            output.WriteLine($"  {repair.Description}");
            foreach (var found in result.New)
                output.WriteLine($"  New error: {found.Message}");
        }
        var errors = session.Compilation.Diagnostics.ErrorCount;
        var without = errors - session.Repairs.Select(static repair => repair.Finding).Distinct(ReferenceEqualityComparer.Instance).Count();
        output.WriteLine(errors == 0 ? "The program has no errors."
            : $"{Count(errors, "error")}, {Count(session.Repairs.Length, "repair")}, {Count(fixes, "fix", "fixes")}." +
              (without == 0 ? "" : $" 'caldril-compile compile' shows the {Count(without, "error")} without a repair."));
        if (fixes != 0)
            output.WriteLine("Apply every fix with --all, or choose repairs with --apply <id>.");
        else if (session.Repairs.Length != 0)
            output.WriteLine("Choose repairs with --apply <id>.");
    }

    // What the list says of the fix, in the words of the published format. An error of a generated
    // source has no repair in the session, and a warning's fix is not a repair.
    private static (string Id, string State)? Checked(RepairSession session, RepairBudget budget, Diagnostic diagnostic, DiagnosticFix fix)
    {
        if (session.Repairs.FirstOrDefault(repair => ReferenceEquals(repair.Finding, diagnostic) && repair.Edits == fix.Edits &&
                repair.Description == fix.Description) is not { } repair)
            return null;
        return (repair.Id, session.IsTheFix(repair, budget) ? "the-fix" : session.Check(repair, budget).State switch
        {
            RepairState.Valid => "holds",
            RepairState.Declined => "declined",
            _ => "not-checked",
        });
    }

    private static string State(Repair repair, RepairResult result) => result.State switch
    {
        RepairState.Valid when repair.PreservesMeaning => "holds, and another repair of the same error may hold too",
        RepairState.Valid => "holds, and may change what the program does",
        RepairState.Declined => $"does not hold. {result.Reason}",
        _ => result.Reason,
    };

    private async Task<int> ApplyRepairsAsync(FixCommand command, TypeScriptInputs inputs, RepairSession session,
        RepairBudget budget, CancellationToken cancellationToken)
    {
        ImmutableArray<Repair> chosen;
        if (command.All)
            chosen = [.. session.Repairs.Where(repair => session.IsTheFix(repair, budget))];
        else
        {
            var unknown = command.Apply.Where(id => session.Repairs.All(repair => repair.Id != id)).ToList();
            if (unknown.Count != 0)
            {
                foreach (var id in unknown)
                    error.WriteLine($"caldril-compile: the program has no repair '{id}'. Run 'caldril-compile fix' without --apply for the repairs it has now.");
                return (int)CompileToolExitCode.CompilationFailed;
            }
            chosen = [.. command.Apply.Select(id => session.Repairs.First(repair => repair.Id == id))];
        }
        if (chosen.IsEmpty)
        {
            output.WriteLine("No fix to apply.");
            return (int)CompileToolExitCode.Success;
        }

        var batch = session.Apply(chosen, budget);
        // A repair that someone chose and that does not hold leaves the sources as they are.
        var refused = !command.All && batch.Left.Length != 0;
        foreach (var (repair, reason) in batch.Left)
            (refused ? error : output).WriteLine($"Not applied: {repair.Id}. {reason}");
        if (refused)
        {
            error.WriteLine("caldril-compile: nothing was written.");
            return (int)CompileToolExitCode.CompilationFailed;
        }
        if (!command.DryRun && !await WriteSourcesAsync(inputs, session, batch, cancellationToken).ConfigureAwait(false))
            return (int)CompileToolExitCode.CompilationFailed;
        foreach (var repair in batch.Applied)
            output.WriteLine($"{(command.DryRun ? "Would apply" : "Applied")}: {repair.Id}. {repair.Description}");
        return (int)CompileToolExitCode.Success;
    }

    // Every file is read again before the first is written. Each is replaced whole.
    private async Task<bool> WriteSourcesAsync(TypeScriptInputs inputs, RepairSession session, RepairBatch batch, CancellationToken cancellationToken)
    {
        var written = new List<string>();
        var path = "";
        try
        {
            // A repair was checked with every file of the program, so every one has to be the same still.
            for (var i = 0; i < session.Files.Length; i++)
            {
                path = inputs.Paths[i];
                var bytes = await Files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
                if (!bytes.Span.SequenceEqual(Bytes(session.Files[i])))
                {
                    error.WriteLine($"caldril-compile: '{path}' changed while its repairs were checked. Nothing was written; run the command again.");
                    return false;
                }
            }
            for (var i = 0; i < session.Files.Length; i++)
            {
                if (batch.Files[i].Text == session.Files[i].Text)
                    continue;
                path = inputs.Paths[i];
                await Artifacts.WriteSourceAsync(Files.CanonicalPath(path), Bytes(batch.Files[i]), cancellationToken).ConfigureAwait(false);
                written.Add(path);
            }
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error.WriteLine($"caldril-compile: cannot write '{path}': {failure.Message} " +
                (written.Count == 0 ? "Nothing was written." : $"These files were written: {string.Join(", ", written)}."));
            return false;
        }
    }

    private static byte[] Bytes(TypeScriptSourceFile file) =>
        file.BomLength == 0 ? Encoding.UTF8.GetBytes(file.Text) : [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(file.Text)];

    private static string Count(int count, string one, string? many = null) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many ?? one + "s")}");
}
