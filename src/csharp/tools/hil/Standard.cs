using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Caldril.Hil;
using Caldril.Hil.Run;
using Caldril.TypeScript.Frontend;
using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.Tools.Hil;

// The conformance tests of the ECMAScript standard (tc39/test262), run by the interpreter. A test says at its top what it needs:
//
//   /*---
//   includes: [compareArray.js]        scripts of `harness/` that run before it, after assert.js and sta.js
//   flags: [onlyStrict]                once and strict; noStrict, once and as it is; module; raw, with nothing before it; async
//   negative: { phase, type }          it is to be refused before it runs, or to throw an error of that name
//   features: [...]
//   ---*/
//
// Without a flag it runs twice, as it is and strict. It passes when it ends without an error.
internal static partial class Standard
{
    [GeneratedRegex(@"/\*---(?<said>.*?)---\*/", RegexOptions.Singleline)]
    private static partial Regex Top();

    [GeneratedRegex(@"^\s+phase:\s*(?<phase>\w+)[^\S\n]*\n\s+type:\s*(?<type>\w+)", RegexOptions.Multiline)]
    private static partial Regex Negative();

    [GeneratedRegex(@"(?:\bfrom|\bimport|\b(?:import(?:\s*\.\s*(?:defer|source))?|importValue)\s*\()\s*['""](?<name>\.[^'""\r\n]+)['""]")]
    private static partial Regex Imports();

    [GeneratedRegex(@"'[^']*'|""[^""]*""|«[^»]*»|\d+")]
    private static partial Regex Particular();

    // What the tests expect of their host, as far as it is here.
    private const string Host = "var print = function (text) { console.log(text); }; var $262 = globalThis.__bindings; delete globalThis.__bindings;";

    internal static Func<string, ScriptContext, Caldril.Hil.Program> Compiler(ImmutableArray<TypeScriptSourceFile> library)
    {
        int next = 0;
        return (text, context) =>
        {
            var file = "script-" + Interlocked.Increment(ref next).ToString(CultureInfo.InvariantCulture) + ".js";
            return HilCompiler.Script(file, text, library, context);
        };
    }

    // Test262 defines a host module that supplies an opaque source object.
    private static readonly HashSet<string> ModuleSources = ["<module source>"];
    private static readonly string[] Always = ["assert.js", "sta.js"];

    private enum Verdict { Passed, Failed, NotRun, NotRead }
    private sealed record Outcome(string Path, string Mode, Verdict Verdict, string Said, IReadOnlyList<string> Features, string Faults);

    internal static int Run(string root, ImmutableArray<TypeScriptSourceFile> library, int atOnce, List<string> only, string? output)
    {
        root = Path.GetFullPath(root);
        if (!Directory.Exists(Path.Combine(root, "test")) || !Directory.Exists(Path.Combine(root, "harness")))
        {
            Console.Error.WriteLine($"{root} has no `test` and `harness`: it is to be a checkout of tc39/test262.");
            return 2;
        }
        var watch = Stopwatch.StartNew();
        var harness = Directory.EnumerateFiles(Path.Combine(root, "harness"), "*.js", SearchOption.AllDirectories).ToDictionary(file => Path.GetRelativePath(Path.Combine(root, "harness"), file), File.ReadAllText, StringComparer.Ordinal);
        var queue = new ConcurrentQueue<string>(Directory.EnumerateFiles(Path.Combine(root, "test"), "*.js", SearchOption.AllDirectories)
            .Where(file => !file.Contains("_FIXTURE", StringComparison.Ordinal) && (only.Count == 0 || only.Exists(text => file.Contains(text, StringComparison.Ordinal)))).Order(StringComparer.Ordinal));
        var outcomes = new ConcurrentBag<Outcome>();
        // Tests that start agents need the other worker slots while they run.
        var teams = new ConcurrentQueue<string>();
        // What is known when a run is stopped.
        using var sofar = output is null ? null : TextWriter.Synchronized(new StreamWriter(output) { AutoFlush = true });
        Thread[] workers = [.. Enumerable.Range(0, atOnce).Select(_ => new Thread(() =>
        {
            while (queue.TryDequeue(out var path))
            {
                if (queue.Count % 1000 == 0) Console.Error.WriteLine($"{queue.Count} left, {watch.Elapsed.TotalSeconds:F0} s");
                var source = File.ReadAllText(path);
                if (source.Contains("$262.agent", StringComparison.Ordinal)) teams.Enqueue(path);
                else Record(path, source);
            }
        }, 1 << 30))];
        foreach (var worker in workers) worker.Start();
        foreach (var worker in workers) worker.Join();
        if (!teams.IsEmpty)
        {
            var lead = new Thread(() =>
            {
                while (teams.TryDequeue(out var path)) Record(path, File.ReadAllText(path));
            }, 1 << 30);
            lead.Start();
            lead.Join();
        }

        void Record(string path, string text)
        {
            foreach (var outcome in Test(root, path, text, harness, library))
            {
                outcomes.Add(outcome);
                sofar?.WriteLine(Line(outcome));
            }
        }

        var all = outcomes.OrderBy(static one => one.Path, StringComparer.Ordinal).ThenBy(static one => one.Mode, StringComparer.Ordinal).ToList();
        var refusals = all.Where(static one => one.Mode == "refused").ToList();
        var ran = all.Except(refusals).ToList();
        int Count(IEnumerable<Outcome> some, Verdict verdict) => some.Count(one => one.Verdict == verdict);
        Console.WriteLine($"{Count(ran, Verdict.Passed)} of {ran.Count} runs pass; {Count(ran, Verdict.Failed)} fail, {Count(ran, Verdict.NotRun)} ask for what is not run, {Count(ran, Verdict.NotRead)} are refused. {watch.Elapsed.TotalSeconds:F0} s");
        if (refusals.Count > 0) Console.WriteLine($"{Count(refusals, Verdict.Passed)} of {refusals.Count} programs that are to be refused before they run are.");
        Console.WriteLine();
        foreach (var area in ran.GroupBy(static one => string.Join('/', one.Path.Split('/').Take(3))).OrderByDescending(some => some.Count() - Count(some, Verdict.Passed)))
            Console.WriteLine($"{Count(area, Verdict.Passed),6} of {area.Count(),6}  {area.Key}");
        Console.WriteLine();
        foreach (var said in ran.Where(static one => one.Verdict != Verdict.Passed).GroupBy(static one => Particular().Replace(one.Said, "…")).OrderByDescending(static some => some.Count()).Take(60))
            Console.WriteLine($"{said.Count(),6}  {said.Key}   ({said.First().Path})");
        sofar?.Dispose();
        if (output is not null) File.WriteAllLines(output, all.Select(Line));
        return 0;
    }

    private static string Line(Outcome one) => $"{one.Verdict}\t{one.Mode}\t{one.Path}\t{string.Join(' ', one.Features)}\t{one.Said.ReplaceLineEndings(" ")}\t{one.Faults}";

    private static IEnumerable<Outcome> Test(string root, string path, string text, Dictionary<string, string> harness, ImmutableArray<TypeScriptSourceFile> library)
    {
        var name = Path.GetRelativePath(root, path);
        var said = Top().Match(text).Groups["said"].Value.ReplaceLineEndings("\n");
        var (flags, features) = (List(said, "flags"), List(said, "features"));
        var negative = Negative().Match(said) is { Success: true } found ? found : null;
        var isEarly = negative is not null && negative.Groups["phase"].Value != "runtime";
        var isModule = flags.Contains("module");
        List<TypeScriptSourceFile> before = [];
        if (!flags.Contains("raw"))
        {
            before.Add(new("host.js", Host) { Format = JavaScriptFormat.Script });
            foreach (var file in Always.Concat(flags.Contains("async") ? ["doneprintHandle.js"] : []).Concat(List(said, "includes")).Distinct())
                before.Add(new("harness/" + file, harness[file]) { Format = JavaScriptFormat.Script });
        }
        foreach (var isStrict in isModule || flags.Contains("raw") || flags.Contains("noStrict") ? [false] : flags.Contains("onlyStrict") ? [true] : new[] { false, true })
        {
            var mode = isEarly ? "refused" : isModule ? "module" : isStrict ? "strict" : "as it is";
            var (verdict, message, faults) = Try(root, name, isStrict ? "\"use strict\";" + text : text, before, isModule, isEarly, negative?.Groups["type"].Value, flags.Contains("async"), !flags.Contains("CanBlockIsFalse"), library);
            yield return new(name, mode, verdict, message, features, faults);
        }
    }

    private static (Verdict, string, string) Try(string root, string name, string text, List<TypeScriptSourceFile> before, bool isModule, bool isEarly, string? expected, bool isAsync, bool canBlock, ImmutableArray<TypeScriptSourceFile> library)
    {
        var faults = "";
        var (verdict, said) = Judge();
        return (verdict, said, faults);

        (Verdict, string) Judge()
        {
        try
        {
            // The same file can be evaluated as a script and imported as a module.
            var entry = isModule ? name : name + ".script.js";
            List<TypeScriptSourceFile> files = [.. before, new(entry, text) { Format = isModule ? JavaScriptFormat.Module : JavaScriptFormat.Script }];
            Dictionary<string, byte[]> data = new(StringComparer.Ordinal);
            // A module comes with those that it asks for.
            for (var next = before.Count; next < files.Count; next++)
                foreach (Match import in Imports().Matches(files[next].Text))
                    if (Path.GetRelativePath(root, Path.GetFullPath(import.Groups["name"].Value, Path.GetDirectoryName(Path.Combine(root, files[next].Path))!)) is var asked &&
                        !asked.StartsWith("../", StringComparison.Ordinal) && !data.ContainsKey(asked) && File.Exists(Path.Combine(root, asked)))
                    {
                        data[asked] = File.ReadAllBytes(Path.Combine(root, asked));
                        if (asked.EndsWith(".js", StringComparison.Ordinal) && !files.Exists(file => file.Path == asked))
                            files.Add(new(asked, File.ReadAllText(Path.Combine(root, asked))) { Format = JavaScriptFormat.Module });
                    }
            var program = HilCompiler.Compile(name, [.. files], library);
            faults = string.Join(' ', program.Modules.Where(module => module.File == entry).SelectMany(static module => module.Errors).Select(static error => error.Code).Distinct());
            if (!isEarly && program.Modules.FirstOrDefault(module => module.File == entry && module.Refusal is not null) is { Refusal: { } refusal }) return (Verdict.NotRead, refusal.Message);
            using var written = new StringWriter(CultureInfo.InvariantCulture);
            // Building a string over the full Unicode range can itself take over twenty million steps.
            var result = Runner.RunOnCurrentThread(program, written, new(Steps: 50_000_000, Bytes: 2L << 30, Seconds: 60), entries: [.. before.Select(static file => file.Path), entry], host: new(static () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), before.Count == 0 ? null : "__bindings", data, Compiler(library), canBlock, ModuleSources));
            // Its first line would throw something else if it ran.
            if (isEarly) return result.Thrown == expected ? (Verdict.Passed, "") : (Verdict.Failed, "it is taken");
            if (result.Error is not null && result.Thrown is null) return (Verdict.NotRun, result.Error);
            if (expected is not null) return result.Thrown == expected ? (Verdict.Passed, "") : (Verdict.Failed, $"it is to throw {expected}: {result.Error ?? "nothing is thrown"}");
            if (result.Error is not null) return (Verdict.Failed, result.Error);
            if (isAsync && !written.ToString().Contains("Test262:AsyncTestComplete", StringComparison.Ordinal)) return (Verdict.Failed, written.ToString() is { Length: > 0 } told ? told.Trim() : "it does not come to its end");
            return (Verdict.Passed, "");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return (Verdict.NotRun, $"{error.GetType().Name}: {error.Message}");
        }
        }
    }

    // `name: [a, b]`, or one on each line after it.
    private static List<string> List(string said, string name)
    {
        var at = Regex.Match(said, $@"^{name}:[^\S\n]*(?:\[(?<one>[^\]]*)\]|\n(?<many>(?:\s+-[^\n]*\n?)+))", RegexOptions.Multiline);
        return [.. (at.Groups["one"].Success ? at.Groups["one"].Value.Split(',') : at.Groups["many"].Value.Split('\n').Select(static line => line.Trim().TrimStart('-'))).Select(static one => one.Trim()).Where(static one => one.Length > 0)];
    }
}
