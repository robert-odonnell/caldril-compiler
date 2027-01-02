using System.Diagnostics;
using System.Globalization;
using Caldril.Hil;
using Caldril.Tools.Hil;
using Caldril.TypeScript.Frontend.Hil;

// hil run <directory or file> [--eval]                  run the program and print its console output
// hil visualize <directory, file or project.rproj> --out <file.html>   replay HIL construction alongside the source, offline;
//                                               with --out <file.json> only the data of the page
//   --reference <library.rhil or library.rproj>   link a library and show the code of it that the program compiles, with
//                                               its source where it is given as a project; can be repeated
//   --level <2, 3 or 4>                         the level that a linked project is compiled at (4)
// hil audit check <file, project.rproj or recording>   what cannot be right in one program: a value used at a type it need not have,
//                                               with no check (Audit.cs), and with --observe what the VM recorded (Recording.cs)
// hil audit batch <directory, file or project.rproj>...   the same for many. In a directory each .rproj is a program, or each .ts where
//                                               there is none. With --gc-every each runs twice, and collecting must change nothing
//   --json <file>, --known <file>               writes what was found; reports only what such a file does not have yet
// hil audit diff <recording> <recording>        the first place where two executions part
//   --behaviour                                 or what differs in output, outcome and run-time checks, whatever the instructions
//   --ignore <gc or checks>                     leaves out when the VM collects, or the checks
//                                               0 is a pass, 1 a finding, 2 a failure to look, and 3 (INCOMPLETE) no finding in a recording that stops early. A batch names those and does not fail
// hil timings <directory or project.rproj>...   how long the parts of the lowering take, and how often it starts again
//   --times <n>, --called-only                  compiles each so often (9), or without the methods that are never called
//   --planned <all, recorded, json or found>          reads the whole runtime first, or the files that such a compilation reached (found)
// hil core <directory> [--vm <bin>]           run what is written for the VM here and say at which level it stands, or by way of the HIL on the VM of a build
// hil standard <test262>                       run the conformance tests of the standard, those that `--only` names
// hil emit <directory> --out <directory>        the high-level IL of each file of the project
// hil check <directory>...                      each is a project: what is unsupported, and what the verifier finds
// hil report <directory>... --out <file>        what each ban would cost over the projects (Bans.txt)
// hil places <directory>... --ban <name>        every place a ban finds
// hil cases <directory>                         TypeScript's own test cases, a program each (Cases.cs); --lines lists them
// hil repository <directory> --out <file>       a repository, each package of it a program; saves what it counts (Repository.cs)
//   --rewrite-hil                               counts too what each level refuses after its rewrites, in level-2 to level-4 beside it
// hil files <directory> <list> --out <directory>   only the files that the list names, as repository/path, of the repositories
//                                               in the directory; writes the HIL of each, and fails where one is not described
// hil together <directory>                      the report over what was saved there
// hil bans                                      the bans and the words they are made of (Traits.cs), as JSON
//   --lines                                     emit: ends each step with `@` and the line of the source it is from
//   --each                                      each directory inside the ones given is a project
//   --javascript                                files of JavaScript are sources too
//   --packages <node_modules>                   where to look for packages a project does not have installed
//   --library <directory>                       TypeScript's own lib.*.d.ts files
//   --at-once <n>                               how many projects are worked on together
//   --without <text>, --only <text>             leaves out, or takes only, the files whose path has the text in it
List<string> given = [];
var options = new Dictionary<string, List<string>>(StringComparer.Ordinal);
for (var i = 1; i < args.Length; i++)
    if (!args[i].StartsWith("--", StringComparison.Ordinal)) given.Add(args[i]);
    else
    {
        if (!options.TryGetValue(args[i], out var values)) options[args[i]] = values = [];
        if (args[i] is not ("--each" or "--lines" or "--javascript" or "--eval" or "--behaviour" or "--called-only" or "--rewrite-hil"))
        {
            if (i + 1 == args.Length)
            {
                Console.Error.WriteLine($"Missing value for {args[i]}");
                return 2;
            }
            values.Add(args[++i]);
        }
    }
string? Option(string name) => options.TryGetValue(name, out var values) ? values[0] : null;
if (args is ["bans"])
{
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new
    {
        words = Traits.Words.Select(static word => new[] { word.Word, word.Meaning }),
        facts = Enum.GetValues<Relies>().Where(static fact => fact != Relies.None).Select(Traits.Word),
        bans = Bans.All.Select(static ban => new { name = ban.Name, why = ban.Why, eg = ban.Example, check = ban.Kind == BanKind.Check, level = ban.Level, settles = ban.Settles == Relies.None ? null : Traits.Word(ban.Settles), when = ban.When.Select(static all => string.Join("; ", all)) }),
    }));
    return 0;
}
if (args.Length < 2 || args[0] is not ("run" or "visualize" or "emit" or "check" or "report" or "places" or "cases" or "repository" or "files" or "together" or "standard" or "core" or "audit" or "timings"))
{
    Console.Error.WriteLine("hil bans, or hil run|visualize|emit|check|report|places|cases|repository|files|together|standard|core|audit|timings <directory>... [--each] [--lines] [--javascript] [--out <directory>] [--packages <node_modules>] [--library <directory>] [--without <text>] [--only <text>] [--ban <name>]");
    return 2;
}

var without = options.GetValueOrDefault("--without") ?? [];
var only = options.GetValueOrDefault("--only") ?? [];
var library = ProjectSources.Library(Option("--library") ?? Caldril.TypeScript.Frontend.Hil.TypeScriptDeclarations.Directory, "lib.esnext.full.d.ts");
// What runs is read as it is.
ProjectSources.WithJavaScript = args[0] is "run" or "visualize" || options.ContainsKey("--javascript");
var atOnce = int.Parse(Option("--at-once") ?? "4", CultureInfo.InvariantCulture);
int? Level()
{
    if (Option("--level") is not { } asked) return 4;
    if (int.TryParse(asked, CultureInfo.InvariantCulture, out var level) && level is >= 2 and <= 4) return level;
    Console.Error.WriteLine("A project is compiled at level 2, 3 or 4.");
    return null;
}
bool Observed(bool wanted, out Visualization.Observation? observation)
{
    observation = null;
    if (!wanted || !options.Keys.Any(static one => one is "--observe" or "--execute" or "--function" or "--live" or "--gc-every")) return true;
    int limit = 0, gc = 0;
    var live = Option("--live");
    if (Option("--observe") is not { } tool || !File.Exists(tool) ||
        Option("--execute") is { } budget && (!int.TryParse(budget, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > 20000) ||
        live != null && !File.Exists(live) ||
        Option("--gc-every") is { } frequency && (!int.TryParse(frequency, CultureInfo.InvariantCulture, out gc) || gc < 1) ||
        (Option("--function") != null || gc != 0) && limit == 0)
    {
        Console.Error.WriteLine("Use --observe <caldril-observe executable> for verification. Add --execute <1..20000> to record instructions, optionally with --function <substring> and --gc-every <positive count>. Use --live <caldril-debug executable> for an interactive session.");
        return false;
    }
    observation = new(tool, limit, Option("--function"), gc, live);
    return true;
}
if (args[0] is "run" or "visualize")
{
    var visualize = args[0] == "visualize";
    if (given.Count != 1 || visualize && Path.GetExtension(Option("--out"))?.ToLowerInvariant() is not (".html" or ".json"))
    {
        Console.Error.WriteLine(visualize ? "Usage: hil visualize <directory, file or project.rproj> --out <file.html or file.json> [--reference <library.rhil or library.rproj>]... [--level <2, 3 or 4>] [--observe <caldril-observe> [--execute <1..20000> [--function <substring>] [--gc-every <allocations>]] [--live <caldril-debug>]] [--runtime <file.rhil>] [--entry <module>]" : "Usage: hil run <directory or file> [--eval]");
        return 2;
    }
    var path = Path.GetFullPath(given[0]);
    var file = File.Exists(path);
    var root = file ? Path.GetDirectoryName(path)! : path;
    if (!Directory.Exists(root))
    {
        Console.Error.WriteLine($"No such file or directory: {path}");
        return 2;
    }
    var references = options.GetValueOrDefault("--reference") ?? [];
    if (Level() is not { } level || !Observed(visualize, out var observation)) return 2;
    var project = visualize && file && path.EndsWith(".rproj", StringComparison.OrdinalIgnoreCase);
    if (project) return Visualization.WriteLinked(path, references, library, Option("--out")!, Option("--runtime"), Option("--entry"), level, observation: observation);
    var sources = new ProjectSources(root, options.GetValueOrDefault("--packages") ?? [], file ? [path] : ProjectSources.Sources(root));
    if (visualize && (references.Count > 0 || observation != null))
        return Visualization.WriteLinked(path, references, library, Option("--out")!, Option("--runtime"), Option("--entry"), level, sources, observation);
    if (visualize)
        return Visualization.Write(Path.GetFileName(path), sources, library, Option("--out")!, Option("--runtime"), Option("--entry"));
    var program = HilCompiler.Compile(Path.GetFileName(path), sources.Files, library, sources.Resolve);
    if (program.Modules.Count == 0 || program.Refused.Exists(static one => !ProjectSources.IsJavaScript(one.At.File)))
    {
        Console.Error.WriteLine(program.Refused.Count == 0 ? "No program" : program.Refused[0].Message);
        return 1;
    }
    var result = Caldril.Hil.Run.Runner.Run(program, Console.Out, entry: file ? Path.GetFileName(path) : null,
        host: options.ContainsKey("--eval") ? new(Compile: Standard.Compiler(library)) : null);
    if (result.Error == null) return 0;
    Console.Error.WriteLine($"{result.At}: {result.Error}");
    return 1;
}
if (args[0] == "timings")
    return Level() is not { } timed ? 2 : Visualization.Timings(given, options.GetValueOrDefault("--reference") ?? [], library, Option("--runtime"), timed,
        int.Parse(Option("--times") ?? "9", CultureInfo.InvariantCulture), options.ContainsKey("--called-only"), Option("--planned") ?? "found");
if (args[0] == "audit")
{
    var programs = given.Skip(1).ToArray();
    var ignored = options.GetValueOrDefault("--ignore") ?? [];
    if (given is not (["check", _] or ["batch", _, ..] or ["diff", _, _]) || ignored.Exists(static one => one is not ("gc" or "checks")))
    {
        Console.Error.WriteLine("Usage: hil audit check <file, project.rproj or recording>, hil audit batch <directory, file or project.rproj>... [--at-once <n>] [--json <file>] [--known <file>], both with [--reference <library>]... [--level <2, 3 or 4>] [--runtime <file.rhil>] [--observe <caldril-observe> --execute <1..20000> [--gc-every <allocations>]], or hil audit diff <recording> <recording> [--behaviour] [--ignore <gc or checks>]...");
        return 2;
    }
    if (given[0] == "diff") return AuditReport.Diff(programs[0], programs[1], options.ContainsKey("--behaviour"), ignored);
    if (Level() is not { } level || !Observed(true, out var observation)) return 2;
    var set = new AuditReport.Settings(options.GetValueOrDefault("--reference") ?? [], library, Option("--runtime"), level, observation);
    return given[0] == "check" ? AuditReport.Check(programs[0], set)
        : AuditReport.Batch(programs, set, atOnce, Option("--json"), Option("--known"));
}
if (args[0] == "core")
    return Core.Run(given[0], library, atOnce, Option("--only"), Option("--out"), Option("--vm"));
if (args[0] == "standard")
    return Standard.Run(given[0], library, atOnce, only, Option("--out"));
if (args[0] == "cases")
    return Cases.Run(given[0], library, atOnce, options.ContainsKey("--lines"), Option("--only"));
if (args[0] == "repository")
{
    Repository.Run(given[0], library, options.GetValueOrDefault("--packages") ?? [], atOnce, Option("--out")!, rewrites: options.ContainsKey("--rewrite-hil"));
    return 0;
}
if (args[0] == "files")
{
    // The library is read once for all of them.
    var status = 0;
    foreach (var chosen in File.ReadLines(given[1]).Where(static line => line.Length > 0 && line[0] != '#').GroupBy(static line => line.Split('/')[0]))
        status |= Repository.Run(Path.Combine(given[0], chosen.Key), library, [.. (options.GetValueOrDefault("--packages") ?? []).Select(place => place.Replace("{}", chosen.Key, StringComparison.Ordinal))], atOnce, Option("--out")!, chosen.Select(static line => line[(line.IndexOf('/', StringComparison.Ordinal) + 1)..]).ToHashSet(StringComparer.Ordinal));
    return status;
}
if (args[0] == "together")
{
    var together = new Report();
    foreach (var saved in Directory.EnumerateFiles(given[0], "*.json").Order(StringComparer.Ordinal)) together.Load(saved);
    Console.WriteLine(together.Text());
    return 0;
}
var projects = options.ContainsKey("--each") ? given.SelectMany(Directory.EnumerateDirectories).Order(StringComparer.Ordinal) : given.AsEnumerable();
var report = new Report();
var (failed, gate) = (0, new Lock());
// Programs are finished in any order, and reported in the order they were given.
var waiting = new SortedDictionary<long, Caldril.Hil.Program?>();
var next = 0L;
void Finished(long at, Caldril.Hil.Program? program)
{
    waiting.Add(at, program);
    while (waiting.Remove(next, out var ready))
    {
        if (ready is not null) report.Add(ready);
        next++;
    }
}
Parallel.ForEach(projects.ToList(), new ParallelOptions { MaxDegreeOfParallelism = atOnce }, (directory, _, index) =>
{
    var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)));
    var watch = Stopwatch.StartNew();
    var root = Path.GetFullPath(directory);
    var sources = new ProjectSources(directory, options.GetValueOrDefault("--packages") ?? [], ProjectSources.Sources(root).Where(path => Path.GetRelativePath(root, path) is var file && !without.Exists(text => file.Contains(text, StringComparison.Ordinal)) && (only.Count == 0 || only.Exists(text => file.Contains(text, StringComparison.Ordinal)))));
    if (sources.OwnFiles == 0)
    {
        lock (gate) Finished(index, null);
        return;
    }
    Caldril.Hil.Program program;
    try
    {
        program = HilCompiler.Compile(name, sources.Files, library, sources.Resolve);
    }
    catch (Exception error) when (error is not OutOfMemoryException)
    {
        lock (gate)
        {
            failed++;
            Finished(index, null);
            Console.WriteLine($"{name}: failed: {error.GetType().Name}: {error.Message}\n{string.Join('\n', (error.StackTrace ?? "").Split('\n').Take(12))}");
        }
        return;
    }
    var wrong = Verifier.Check(program);
    lock (gate)
    {
        switch (args[0])
        {
            case "report":
                Finished(index, program);
                if (wrong.Count == 0) return;
                break;
            case "places":
                foreach (var (_, op) in program.Ops)
                    foreach (var ban in Bans.All.Concat(Bans.Forms).Where(ban => options.GetValueOrDefault("--ban")?.Contains(ban.Name) == true && ban.Finds(op)))
                        Console.WriteLine($"[{ban.Name}] {name}/{op.At}: {Printer.Print(op)}");
                return;
            case "emit":
                foreach (var module in program.Modules)
                    if (Option("--out") is { } output)
                    {
                        var path = Path.Combine(output, name, module.File + ".hil");
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        File.WriteAllText(path, Printer.Print(module, options.ContainsKey("--lines")));
                    }
                    else Console.WriteLine(Printer.Print(module, options.ContainsKey("--lines")));
                break;
        }
        var ops = program.Ops.Select(static at => at.Op).ToList();
        Console.WriteLine($"{name}: {program.Modules.Count} files, {program.Functions.Count()} functions, {ops.Count} operations, {program.Modules.Sum(static m => m.Errors.Count)} TypeScript errors, {ops.Count(static op => op.Kind == OpKind.Unsupported)} unsupported, {wrong.Count} wrong, {watch.ElapsedMilliseconds} ms");
        foreach (var message in wrong.Take(20)) Console.WriteLine("  " + message);
        // What the parser could not read is left out of the program, with the statement that it is in.
        foreach (var (at, message) in program.Refused) Console.WriteLine($"  not read whole {at}: {message}");
        foreach (var module in program.Modules)
            if (module.Refusal is { } refusal && !program.Refused.Exists(one => one.At.File == module.File)) Console.WriteLine($"  refused by JavaScript {refusal.At}: {refusal.Message}");
        foreach (var op in ops.Where(static op => op.Kind == OpKind.Unsupported).Take(20)) Console.WriteLine($"  unsupported {op.Name} ({op.At})");
        foreach (var message in program.Modules.SelectMany(static module => module.Errors.Select(error => $"{module.File}: {error.Message}")).Take(args[0] == "check" ? int.Parse(Option("--errors") ?? "5", CultureInfo.InvariantCulture) : 0)) Console.WriteLine("  TypeScript: " + message);
    }
});
if (args[0] == "report")
    if (Option("--out") is { } file) File.WriteAllText(file, report.Text());
    else Console.WriteLine(report.Text());
return failed == 0 ? 0 : 1;
