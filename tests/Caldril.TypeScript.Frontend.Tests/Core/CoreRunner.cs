using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Core;

// Runs the cases of an area together: one compile and one run for all that print, one compile for all that are
// refused, and one compile for all that trap, with a run for each. A case is a file of the shared program, so what it
// declares is its own. A case that fails there is run by itself, as the program file it is written as, before it is
// reported: the failure is then its own, and the cases after it still run. Cases that hold by themselves and not
// together fail too: the runner looks for the fewest that do, and each of them names the others and the error.
internal sealed partial class CoreRunner(string area, IReadOnlyList<CoreCase> cases, Func<TypeScriptProject, TypeScriptCompilation>? compile = null)
{
    private const char Mark = '\u0001';
    private readonly Dictionary<CoreCase, string?> results = [];

    internal int Compilations { get; private set; }

    internal int Runs { get; private set; }

    internal TimeSpan Time { get; private set; }

    // What is wrong with each case, or null.
    internal async Task<IReadOnlyDictionary<CoreCase, string?>> RunAsync()
    {
        var watch = Stopwatch.StartNew();
        foreach (var kind in cases.Where(static @case => !@case.Alone).GroupBy(static @case => @case.Outcome))
            await TogetherAsync([.. kind]);
        foreach (var @case in cases.Where(static @case => @case.Alone))
            results[@case] = await AloneAsync(@case);
        Time = watch.Elapsed;
        return results;
    }

    private async Task TogetherAsync(CoreCase[] group)
    {
        try
        {
            await SharedAsync(group);
        }
        // An internal error of the compiler, or a guard that watches every compile (CompilationDriftGuard,
        // ProfilePlanGuard), names no case: each half is then run without the other.
        catch (Exception problem)
        {
            CoreCase[] rest = [.. group.Where(@case => !results.ContainsKey(@case))];
            if (rest.Length == 1)
                results[rest[0]] = await AloneAsync(rest[0]) ?? $"holds by itself, but not as a file of the program of '{area}':\n{problem.Message}";
            else if (rest.Length > 1)
            {
                await TogetherAsync(rest[..(rest.Length / 2)]);
                await TogetherAsync(rest[(rest.Length / 2)..]);
                if (!rest.All(@case => results[@case] is null))
                    return;
                if (problem.Message.Contains("exceeds the allocation budget", StringComparison.Ordinal))
                    return;   // the program was too large, and each half of it holds
                var fewest = await FewestAsync([], rest);
                var error = await ProblemAsync(fewest) ?? problem.Message;
                foreach (var @case in fewest)
                    results[@case] = $"holds by itself, but not in one program with {string.Join(", ", fewest.Where(other => other != @case).Select(other => $"'{other.Name}' (Core/{area}.ts:{other.Line})"))}:\n{error}";
            }
        }
    }

    private Task SharedAsync(CoreCase[] group) => group[0].Outcome switch
    {
        CoreOutcome.Prints => PrintsAsync([.. group]),
        CoreOutcome.Refused => RefusedAsync([.. group]),
        _ => TrapsAsync([.. group]),
    };

    // The fewest of the cases that still end a shared compile or run in an error when they stand with the others.
    private async Task<CoreCase[]> FewestAsync(CoreCase[] others, CoreCase[] from)
    {
        if (from.Length == 1)
            return from;
        var (first, second) = (from[..(from.Length / 2)], from[(from.Length / 2)..]);
        if (await ProblemAsync([.. others, .. first]) is not null)
            return await FewestAsync(others, first);
        if (await ProblemAsync([.. others, .. second]) is not null)
            return await FewestAsync(others, second);
        var needed = await FewestAsync([.. others, .. second], first);
        return [.. needed, .. await FewestAsync([.. others, .. needed], second)];
    }

    // The error that ends the shared compile or run of the cases, or null.
    private async Task<string?> ProblemAsync(CoreCase[] group)
    {
        var trial = new CoreRunner(area, group, compile);
        try
        {
            await trial.SharedAsync([.. group.OrderBy(static @case => @case.Line)]);
            return null;
        }
        catch (Exception problem)
        {
            return problem.Message;
        }
        finally
        {
            Compilations += trial.Compilations;
            Runs += trial.Runs;
        }
    }

    private async Task<string?> AloneAsync(CoreCase @case)
    {
        try
        {
            if (@case.MultiModule) return await ModulesAsync(@case);
            return await (@case.Outcome switch
            {
                CoreOutcome.Prints => PrintsAloneAsync(@case),
                CoreOutcome.Compiles => CompilesAloneAsync(@case),
                CoreOutcome.Refused => RefusedAloneAsync(@case),
                _ => TrapsAloneAsync(@case),
            });
        }
        catch (Exception problem)
        {
            return problem.Message;
        }
    }

    private async Task<string?> CompilesAloneAsync(CoreCase item)
    {
        var (_, compilation) = await CompileAsync([item], alone: true);
        return compilation.Succeeded ? Compiles(item, compilation.Image!) : "does not compile:\n" + TypeScriptProjects.Describe(compilation);
    }

    private async Task PrintsAsync(List<CoreCase> group)
    {
        while (group.Count > 1)
        {
            var (program, compilation) = await CompileAsync(group);
            if (!compilation.Succeeded)
            {
                // Without the cases it reports, the others compile.
                if (await SetAsideAsync(group, program.Blamed(compilation), TypeScriptProjects.Describe(compilation)))
                    continue;
                throw new InvalidOperationException(TypeScriptProjects.Describe(compilation));
            }
            Runs++;
            var run = await Toolchain.RunImageAsync(compilation.Image!, area, [], expectedTrap: null, instructionLimit: null, grantClock: true, grantSpawn: true);
            var printed = Sections(run.StandardOutput);
            var wrong = group.Where(@case => printed.GetValueOrDefault(program.Number(@case)) != Text(@case)).ToList();
            if (run.ExitCode != 0)
            {
                if (wrong.Count == 0)
                    throw new InvalidOperationException($"Every case prints what it should, but the program ends with exit code {run.ExitCode}: {run.StandardError}");
                // The case that ended the program hides those after it.
                await SetAsideAsync(group, [wrong[0]], $"exit code {run.ExitCode}, {run.StandardError}{printed.GetValueOrDefault(program.Number(wrong[0]))}");
                continue;
            }
            foreach (var @case in group)
                results[@case] = null;
            foreach (var @case in wrong)
                results[@case] = await AloneAsync(@case) ??
                    $"prints what it should by itself, but not beside the other cases of '{area}':\n{printed.GetValueOrDefault(program.Number(@case))}";
            return;
        }
        foreach (var @case in group)
            results[@case] = await AloneAsync(@case);
    }

    private async Task<string?> PrintsAloneAsync(CoreCase @case)
    {
        var (_, compilation) = await CompileAsync([@case], alone: true);
        if (!compilation.Succeeded)
            return "does not compile:\n" + TypeScriptProjects.Describe(compilation);
        Runs++;
        var run = await Toolchain.RunImageAsync(compilation.Image!, area, [], expectedTrap: null, instructionLimit: null, grantClock: true, grantSpawn: true);
        var text = run.StandardOutput;
        return run.ExitCode != 0 ? $"ends with exit code {run.ExitCode}: {run.StandardError}"
            : text != Text(@case) ? $"prints\n{text}and not\n{Text(@case)}" : null;
    }

    private async Task RefusedAsync(List<CoreCase> group)
    {
        // A stage of the compiler that refuses something keeps the next stage from being asked: syntax, then TypeScript's
        // rules, then the profile's. What was refused as it should be is taken out, and the others are compiled again.
        while (group.Count != 0)
        {
            var (program, compilation) = await CompileAsync(group);
            var refused = group.Where(@case => Refuses(@case, program.Of(@case, compilation)) is null).ToList();
            foreach (var @case in refused)
                results[@case] = null;
            if (refused.Count == 0)
                throw new InvalidOperationException("None is refused as it should be:\n" + TypeScriptProjects.Describe(compilation));
            group.RemoveAll(refused.Contains);
        }
    }

    private async Task<string?> RefusedAloneAsync(CoreCase @case)
    {
        var (program, compilation) = await CompileAsync([@case], alone: true);
        return Refuses(@case, program.Of(@case, compilation));
    }

    private sealed record Failure(string Message, string? Rule, string? ExternalCode, bool OutOfProfile, string[] Notes);

    private static string? Refuses(CoreCase @case, IReadOnlyList<Diagnostic> diagnostics) =>
        Refuses(@case, diagnostics.Where(static d => d.IsError).Select(static d =>
            new Failure(d.Message, d.Rule, d.ExternalCode, d.Refusal == DiagnosticRefusal.OutOfProfile,
                [.. d.Notes.Select(note => note.Message)])).ToList());

    private static string? Refuses(CoreCase @case, List<Failure> found)
    {
        // Advice stays attached to its error and never counts as another refusal.
        const string prefix = "note: ";
        var notes = found.SelectMany(d => d.Notes).ToList();
        foreach (var advice in @case.Expected.Where(part => part.StartsWith(prefix, StringComparison.Ordinal)))
            if (!notes.Remove(advice[prefix.Length..])) return $"missing {advice} among [{string.Join(", ", notes)}]";
        @case = @case with { Expected = [.. @case.Expected.Where(part => !part.StartsWith(prefix, StringComparison.Ordinal))] };
        // By rule and code, a program is refused with these, as often as they are listed, and no others. Words are looked for in the messages.
        // CMP-HIL-006(3,4). Count each level exclusion and check its advice as well as its reason.
        if (@case.Expected.All(static part => part.Contains("not in Caldril at level ", StringComparison.Ordinal)))
        {
            if (found.All(static error => error.OutOfProfile) &&
                found.Select(static error => error.Message).Order(StringComparer.Ordinal).SequenceEqual(@case.Expected.Order(StringComparer.Ordinal)))
                return null;
            return $"expected level exclusions [{string.Join("; ", @case.Expected)}], got [{string.Join("; ", found.Select(static error => error.Message))}]";
        }
        // A case is not the program file, which alone may wait at the top level.
        var ids = found.Select(static diagnostic => diagnostic.Rule ?? diagnostic.ExternalCode ?? "= " + diagnostic.Message).Where(id => id != "top-level-await" || @case.Expected.Contains(id)).Order(StringComparer.Ordinal);
        // "//! = message" counts a project diagnostic with neither a rule nor a TypeScript code.
        static bool Words(string part) => part.Contains(' ', StringComparison.Ordinal) && !part.StartsWith("= ", StringComparison.Ordinal);
        var words = @case.Expected.Where(Words).ToList();
        var holds = words.All(part => found.Any(diagnostic => diagnostic.Message.Contains(part, StringComparison.Ordinal))) &&
            (words.Count == @case.Expected.Count ? found.Count != 0 : ids.SequenceEqual(@case.Expected.Where(static part => !Words(part)).Order(StringComparer.Ordinal)));
        return holds ? null
            : $"is not refused with '{string.Join("', '", @case.Expected)}' but with [{string.Join("; ", found.Select(static diagnostic => $"{diagnostic.Rule ?? diagnostic.ExternalCode}: {diagnostic.Message}"))}]";
    }

    private async Task TrapsAsync(List<CoreCase> group)
    {
        while (group.Count > 1)
        {
            var (program, compilation) = await CompileAsync(group);
            if (!compilation.Succeeded)
            {
                if (await SetAsideAsync(group, program.Blamed(compilation), TypeScriptProjects.Describe(compilation)))
                    continue;
                throw new InvalidOperationException(TypeScriptProjects.Describe(compilation));
            }
            foreach (var @case in group)
                results[@case] = await TrapsAsync(@case, compilation.Image!, [], program.Number(@case));
            return;
        }
        foreach (var @case in group)
            results[@case] = await AloneAsync(@case);
    }

    private async Task<string?> TrapsAloneAsync(CoreCase @case)
    {
        var (program, compilation) = await CompileAsync([@case], alone: true);
        return compilation.Succeeded ? await TrapsAsync(@case, compilation.Image!, [], program.Number(@case))
            : "does not compile:\n" + TypeScriptProjects.Describe(compilation);
    }

    private async Task<string?> TrapsAsync(CoreCase @case, Caldril.Modules.ModuleImage image, string[] libraries, int number)
    {
        Runs++;
        var run = await Toolchain.RunTrapAsync(image, libraries, number.ToString(CultureInfo.InvariantCulture));
        return run.ExitCode != 0 && @case.Expected.All(part => run.StandardError.Contains(part, StringComparison.Ordinal)) ? null
            : $"does not trap with '{string.Join("', '", @case.Expected)}': exit code {run.ExitCode}, {run.StandardError}{run.StandardOutput}";
    }

    // Runs the cases by themselves and takes them out of the group. False where none was named.
    private async Task<bool> SetAsideAsync(List<CoreCase> group, IReadOnlyList<CoreCase> named, string beside)
    {
        foreach (var @case in named)
        {
            group.Remove(@case);
            results[@case] = await AloneAsync(@case) ?? $"passes by itself, but not beside the other cases of '{area}': {beside}";
        }
        return named.Count != 0;
    }

    private static string Text(CoreCase @case) => string.Concat(@case.Expected.Select(static line => line + "\n"));

    private static Dictionary<int, string> Sections(string output)
    {
        var sections = new Dictionary<int, string>();
        foreach (var section in output.Split(Mark).Skip(1))
        {
            var end = section.IndexOf('\n');
            var number = int.Parse(section.AsSpan(0, end), CultureInfo.InvariantCulture);
            sections[number] = sections.GetValueOrDefault(number) + section[(end + 1)..];
        }
        return sections;
    }

    private async Task<(Program Program, TypeScriptCompilation Compilation)> CompileAsync(List<CoreCase> group, bool alone = false)
    {
        var level = group[0].Level ?? TestLevel.Level4;
        var program = new Program(group);
        Compilations++;
        program.PrepareFiles(alone);
        var input = new TypeScriptProject("core", [.. program.Files.Select(static file => new TypeScriptSourceFile(file.Path, file.Text))],
            "main.ts", [])
        {
            RuntimeLibrary = await Toolchain.RuntimeLibraryAsync(),
            DiagnosticErrorLimit = 10_000,
        };
        var compilation = group[0].Level.HasValue ? TypeScriptProjects.Compile(level, input) : (compile ?? Toolchain.CompileProject)(input);
        return (program, compilation);
    }

    // The files of one project that holds the cases: case n in the directory cn, so that "./name.ts" names a file of
    // the case, and main.ts, which imports them in order.
    private sealed class Program
    {
        private readonly IReadOnlyList<CoreCase> cases;

        internal Program(IReadOnlyList<CoreCase> cases) => this.cases = cases;

        internal void PrepareFiles(bool alone)
        {
            if (alone)
            {
                Files.AddRange(cases[0].Files
                    .Select(file => (file.Path == CoreCase.Main ? "main.ts" : file.Path, file.Text)));
                return;
            }
            var traps = cases[0].Outcome == CoreOutcome.Traps;
            var main = new System.Text.StringBuilder(traps ? "import * as Args from \"caldril:args\";\n" : "");
            for (var n = 0; n < cases.Count; n++)
            {
                foreach (var (path, text) in cases[n].Files)
                {
                    // An auxiliary module can itself have top-level effects.
                    // Order it after the preceding case, just like its importer.
                    Files.Add(path != CoreCase.Main ? ($"c{n}/{path}",
                        cases[n].Outcome == CoreOutcome.Prints && path.EndsWith(".ts", StringComparison.Ordinal) &&
                        !path.EndsWith(".d.ts", StringComparison.Ordinal) ? Before(n, path) + text : text)
                        : ($"c{n}/case.ts", cases[n].Outcome switch
                        {
                            CoreOutcome.Prints when cases[n].Waits => $"{Imports(text)}export async function run(): Promise<void> {{ console.log(\"\\u0001{n}\");\n{Imports(text, others: true)}}}\n",
                            CoreOutcome.Prints => $"{Before(n)}console.log(\"\\u0001{n}\"); {text}export {{}};\n",
                            CoreOutcome.Traps => $"{Imports(text)}export function run(): void {{\n{Imports(text, others: true)}}}\n",
                            _ => text + "export {};\n",
                        }));
                }
                main.Append(CultureInfo.InvariantCulture, $"import {(traps || cases[n].Waits ? $"{{ run as c{n} }} from " : "")}\"./c{n}/case.ts\";\n");
            }
            for (var n = 0; n < cases.Count; n++)
                if (!traps && cases[n].Waits)
                    main.Append(CultureInfo.InvariantCulture, $"await c{n}();\nawait new Promise<void>((done) => {{ setTimeout(done, 0); }});\n");
                else if (traps)
                    main.Append(CultureInfo.InvariantCulture, $"if (Args.get(1) === \"{n}\") c{n}();\n");
            Files.Add(("main.ts", main.ToString()));
        }

        internal List<(string Path, string Text)> Files { get; } = [];

        // The effects of files run in a stated order only where one imports the other.
        private string Before(int n, string path = "")
        {
            var prefix = string.Concat(Enumerable.Repeat("../", path.Count(c => c == '/') + 1));
            while (--n >= 0)
                if (!cases[n].Waits)
                    return $"import \"{prefix}c{n}/case.ts\"; ";
            return "";
        }

        // The imports of a case whose other lines stand in a function, or those lines.
        private static string Imports(string text, bool others = false) =>
            string.Concat(text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(line => line.StartsWith("import ", StringComparison.Ordinal) != others).Select(static line => line + "\n"));

        internal int Number(CoreCase @case) => cases.ToImmutableArray().IndexOf(@case);

        internal IReadOnlyList<Diagnostic> Of(CoreCase @case, TypeScriptCompilation compilation) =>
            [.. cases.Count == 1 ? compilation.Diagnostics.Items : compilation.Diagnostics.Items.Where(diagnostic => Path(diagnostic, compilation).StartsWith($"c{Number(@case)}/", StringComparison.Ordinal))];

        internal IReadOnlyList<CoreCase> Blamed(TypeScriptCompilation compilation) => [.. cases.Where(@case => Of(@case, compilation).Any(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error))];

        private static string Path(Diagnostic diagnostic, TypeScriptCompilation compilation) =>
            diagnostic.Span.Source.Value is var id && id > 0 && id <= compilation.SourcePaths.Length ? compilation.SourcePaths[id - 1] : "";
    }
}
