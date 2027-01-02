using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using CompilerOptions = Caldril.TypeScript.Frontend.Checking.CompilerOptions;

namespace Caldril.Tools.Hil;

// A repository of any size, as it is: nothing installed, nothing run. Each package is a program of its own, and what it
// imports from another package of the repository gives its types.
internal static class Repository
{
    // With `rewrites`, what each level still refuses after its rewrites (CMP-HIL-006(21)) is counted too, in level-2 to level-4
    // beside `output`. Choose local bindings during each build just as the compiler does.
    //
    // With `only`, no more than those files of it are described, by their paths in the repository, and the HIL of each is
    // written under `output`: what one build of the compiler makes of them can be compared with what another does. The kinds of
    // step in them are beside it, which says whether they still show every form.
    internal static int Run(string directory, ImmutableArray<Caldril.TypeScript.Frontend.TypeScriptSourceFile> library, IReadOnlyList<string> packages, int atOnce, string output, IReadOnlySet<string>? only = null, bool rewrites = false)
    {
        var watch = Stopwatch.StartNew();
        var root = Path.GetFullPath(directory);
        var name = Path.GetFileName(root);
        var files = ProjectSources.Sources(root).ToList();
        var declarations = files.Where(ProjectSources.IsDeclaration).ToList();
        // The package a file is of is the nearest one around it.
        var workspace = new Dictionary<string, string>(StringComparer.Ordinal);
        var around = new Dictionary<string, string>(StringComparer.Ordinal);
        string PackageOf(string at)
        {
            if (around.TryGetValue(at, out var known)) return known;
            if (File.Exists(Path.Combine(at, "package.json")) || File.Exists(Path.Combine(at, "deno.json")))
            {
                if (NameIn(Path.Combine(at, File.Exists(Path.Combine(at, "package.json")) ? "package.json" : "deno.json")) is { } named) workspace.TryAdd(named, at);
                return around[at] = at;
            }
            return around[at] = at.Length <= root.Length ? root : PackageOf(Path.GetDirectoryName(at)!);
        }
        var packaged = files.GroupBy(file => PackageOf(Path.GetDirectoryName(file)!)).OrderBy(static group => group.Count()).ToList();
        // Some packages have nothing but the settings that the others extend.
        foreach (var manifest in ProjectSources.Manifests(root))
            PackageOf(Path.GetDirectoryName(manifest)!);
        // A package that is itself an example, a playground or a fixture is small and like the last one, and there are more
        // of them than of the others.
        var programs = packaged.Where(group => !IsTest(Path.GetRelativePath(root, group.Key) + "/package.json")).ToList();
        if (only is not null)
        {
            programs = [.. files.Where(file => only.Contains(Path.GetRelativePath(root, file))).GroupBy(file => PackageOf(Path.GetDirectoryName(file)!))];
            foreach (var lost in only.Except(files.Select(file => Path.GetRelativePath(root, file)))) Console.WriteLine($"! {name}/{lost} is not there");
        }
        var report = new Report();
        var rewritten = rewrites ? new SortedDictionary<int, Report> { [2] = new(), [3] = new(), [4] = new() } : [];
        if (only is not null) Directory.CreateDirectory(output);
        using var steps = new Steps(only is null ? Path.ChangeExtension(output, ".steps") : Path.Combine(output, name + ".steps"));
        // What a level still refuses is told by form of the grammar too, as what is written is.
        string PlaceOf(int level) => Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, $"level-{level}")).FullName;
        var stepsAt = rewritten.Keys.Where(_ => only is null).ToDictionary(static level => level, level => new Steps(Path.Combine(PlaceOf(level), Path.ChangeExtension(Path.GetFileName(output), ".steps"))));
        var gate = new Lock();
        var (failed, operations, unsupported, wrongs, refused) = (0, 0L, new Dictionary<string, int>(), 0, 0);
        Parallel.ForEach(programs, new ParallelOptions { MaxDegreeOfParallelism = atOnce }, group =>
        {
            var relative = Path.GetRelativePath(root, group.Key);
            var line = "";
            // The work needs more stack than a pool's thread has.
            var worker = new Thread(() => line = Compile(group.Key, [.. group]), 512 << 20);
            worker.Start();
            worker.Join();
            lock (gate) Console.WriteLine($"{name}/{relative}: {line}");

            string Compile(string package, List<string> own)
            {
                var clock = Stopwatch.StartNew();
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(20));
                try
                {
                    var options = Options(package, root, workspace, packages);
                    var sources = new ProjectSources(root, packages, own, workspace, package, declarations);
                    if (sources.OwnFiles == 0) return "no code";
                    // What a package imports is like the library to it: read once for all of them, and not checked again for each.
                    var (program, analysis) = HilCompiler.Analyzed(name, sources.Own, library.AddRange(sources.Imported), sources.Resolve, options, sources.IsOwn, limit.Token);
                    var wrong = Verifier.Check(program);
                    var ops = program.Ops.Count();
                    var missing = program.Ops.Where(static at => at.Op.Kind == OpKind.Unsupported && !at.Op.Name!.StartsWith(Op.Invalid, StringComparison.Ordinal)).Select(static at => at.Op).ToList();
                    lock (gate)
                    {
                        operations += ops;
                        refused += program.Refused.Count;
                        foreach (var op in missing) unsupported[op.Name!] = unsupported.GetValueOrDefault(op.Name!) + 1;
                        report.Add(program, static file => !IsTest(file));
                        steps.Add(program, static file => !IsTest(file));
                    }
                    foreach (var (level, counted) in rewritten)
                    {
                        List<HilShapes.ViewCheck> views = [];
                        var (other, _) = HilCompiler.Build(analysis, name, options, sources.IsOwn, null, limit.Token,
                            rewriteLevel: level, viewChecks: views);
                        HilAlternatives.Rewrite(other, level, null, analysis.Language, null, false, views);
                        wrong = [.. wrong, .. Verifier.Check(other).Select(problem => $"level {level}, rewritten: {problem}")];
                        lock (gate)
                        {
                            counted.Add(other, static file => !IsTest(file));
                            stepsAt.GetValueOrDefault(level)?.Add(other, static file => !IsTest(file));
                        }
                    }
                    lock (gate) wrongs += wrong.Count;
                    if (only is not null)
                        foreach (var module in program.Modules)
                        {
                            var to = Path.Combine(output, name, module.File + ".hil");
                            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                            File.WriteAllText(to, Printer.Print(module, true));
                        }
                    return string.Join("\n    ", new[] { $"{program.Modules.Count} files, {program.Functions.Count()} functions, {ops} operations, {program.Modules.Sum(static module => module.Errors.Count)} TypeScript errors, {missing.Count} unsupported, {wrong.Count} wrong, {clock.ElapsedMilliseconds} ms, {((options.StrictNullChecks ?? options.Strict ?? true) ? "strict" : "not strict")}" }
                        .Concat(wrong.Select(static problem => "! " + problem)).Concat(missing.Select(static op => $"! ({op.At}): not described: {op.Name}")).Concat(program.Refused.Select(static at => $"! ({at.At}): refused by the parser: {at.Message.ReplaceLineEndings(" ")}")));
                }
                catch (Exception error)
                {
                    lock (gate) failed++;
                    return $"failed: {(limit.IsCancellationRequested ? "more than twenty minutes" : $"{error.GetType().Name}: {error.Message}")}\n    {string.Join("\n    ", (error.StackTrace ?? "").Split('\n').Take(6))}";
                }
            }
        });
        if (only is null) report.Save(output);
        foreach (var at in stepsAt.Values) at.Dispose();
        foreach (var (level, counted) in rewritten)
        {
            counted.Save(Path.Combine(PlaceOf(level), Path.GetFileName(output)));
        }
        Console.WriteLine($"== {name}: {programs.Count} packages, {programs.Sum(static group => group.Count())} files, {operations} operations, {unsupported.Values.Sum()} unsupported, {wrongs} wrong, {failed} failed, {watch.Elapsed.TotalSeconds:F0} s, {packaged.Count - programs.Count} examples and the like left out, {refused} sources refused by the parser{string.Concat(unsupported.OrderByDescending(static one => one.Value).Select(static one => $"; {one.Value} {one.Key}"))}");
        return failed + wrongs + unsupported.Values.Sum() == 0 ? 0 : 1;
    }

    // Tests say little about the code people ship, so the bans are not counted there. They are compiled all the same.
    private static bool IsTest(string path) => path.Split('/') is var parts && (parts[..^1].Any(static part => part is "test" or "tests" or "__tests__" or "spec" or "specs" or "e2e" or "fixtures" or "__fixtures__" or "__mocks__" or "mocks" or "testing" or "playground" or "benchmark" or "benchmarks" or "examples" or "example" or "stories" or "samples" or "sample" or "integration" or "templates" or "sandbox" or "demos" or "demo" or "test-storybooks") ||
        parts[^1].Contains(".test.", StringComparison.Ordinal) || parts[^1].Contains(".spec.", StringComparison.Ordinal) || parts[^1].Contains(".stories.", StringComparison.Ordinal) || parts[^1].Contains(".test-d.", StringComparison.Ordinal) || parts[^1].Contains(".bench.", StringComparison.Ordinal));

    private static string? NameIn(string manifest)
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(manifest));
            return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("name", out var named) && named.ValueKind == JsonValueKind.String ? named.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The standard has fields of classes since 2022, and TypeScript makes them as before for a target that is older.
    private static bool IsBeforeFields(string? target) => target?.ToLowerInvariant() is "es3" or "es5" or "es6" or "es2015" or "es2016" or "es2017" or "es2018" or "es2019" or "es2020" or "es2021";

    // What the project asks of the checker, as far as it changes what the types are or what the code does.
    private static CompilerOptions Options(string package, string root, IReadOnlyDictionary<string, string> workspace, IReadOnlyList<string> packages)
    {
        var (written, isWhole) = ProjectSources.Options(package, root, workspace, packages);
        bool? Flag(string name) => written.TryGetValue(name, out var value) ? value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
        string? Text(string name) => written.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        // Where it is not known whether they are strict, they are, as TypeScript is by itself. Settings that were all read
        // and do not mention it are of a time when it was not.
        return HilCompiler.Ordinary with
        {
            ModuleDetection = "auto", Strict = Flag("strict") ?? !isWhole, StrictNullChecks = Flag("strictNullChecks"), NoImplicitAny = Flag("noImplicitAny"), StrictPropertyInitialization = Flag("strictPropertyInitialization"),
            StrictFunctionTypes = Flag("strictFunctionTypes"), StrictBindCallApply = Flag("strictBindCallApply"), StrictBuiltinIteratorReturn = Flag("strictBuiltinIteratorReturn"), NoImplicitThis = Flag("noImplicitThis"), UseUnknownInCatchVariables = Flag("useUnknownInCatchVariables"), ExperimentalDecorators = Flag("experimentalDecorators") ?? false, EmitDecoratorMetadata = Flag("emitDecoratorMetadata") ?? false, ExactOptionalPropertyTypes = Flag("exactOptionalPropertyTypes") ?? false,
            NoUncheckedIndexedAccess = Flag("noUncheckedIndexedAccess") ?? false, UseDefineForClassFields = Flag("useDefineForClassFields") ?? !IsBeforeFields(Text("target")), JsxImportSource = Text("jsxImportSource"), JsxFactory = Text("jsxFactory"),
        };
    }
}
