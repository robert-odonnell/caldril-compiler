using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Caldril.Tests;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Xunit.TestFramework(typeof(GatedTestFramework))]

namespace Caldril.Tests;

// What every test run of this solution goes through, however it is started (dotnet test, the test executable, an IDE):
//
// - Tiers. A test with the trait Tier=Weekly is a sweep: a corpus, an upstream baseline, a matrix. An ordinary run
//   leaves it out. RILL_TEST_TIER=weekly runs only those, RILL_TEST_TIER=all runs both. Nothing else chooses the tier:
//   a run that records or measures a sweep names it too (RILL_TEST_TIER=weekly RILL_TS_EXERCISM_RECORD=1).
// - Passes. A test that passed is recorded under the digest of its inputs (TestInputs), in a directory all worktrees
//   share, and is left out while those inputs are unchanged. A test that failed, was skipped or did not finish is never
//   recorded. RILL_TEST_FORCE=1 runs everything the tier selects. A run with a RILL_TS_ setting
//   (recording, measuring, keeping modules) neither reads nor writes passes.
// - One heavy run at a time. A run of more than HeavyRun tests holds the machine-wide lock that VM builds take too
//   (rl_heavy in scripts/lib/common.sh); a second one waits and says who holds it. The system releases the lock when the process ends,
//   however it ends. RILL_HEAVY_LOCK=held says the caller already has it.
// - Threads. A run uses at most half the processors, so that others can work; RILL_TEST_THREADS overrides it.
public sealed class GatedTestFramework : XunitTestFramework
{
    private readonly string? configuration;

    public GatedTestFramework()
    {
    }

    public GatedTestFramework(string? configuration)
        : base(configuration) => this.configuration = configuration;

    protected override ITestFrameworkExecutor CreateExecutor(Assembly assembly) =>
        new GatedExecutor(new XunitTestAssembly(assembly, configuration, assembly.GetName().Version));
}

// What this run was asked for, for a fixture that prepares its cases' work ahead.
internal static class GatedRun
{
    private static HashSet<(string Class, string Argument)> selected = [];

    // The tier, which only RILL_TEST_TIER chooses, and whether the run is a plain check, whose passes count.
    internal static (string Tier, bool Plain) AskedFor(IDictionary environment)
    {
        var tier = environment["RILL_TEST_TIER"] is string { Length: > 0 } named ? named : "everyday";
        if (tier is not ("everyday" or "weekly" or "all"))
            throw new InvalidOperationException($"RILL_TEST_TIER is '{tier}'; it is everyday, weekly or all.");
        return (tier, !environment.Keys.Cast<string>().Any(static name =>
            name.StartsWith("RILL_TS_", StringComparison.Ordinal) && name is not ("RILL_TS_UPSTREAM" or "RILL_TS_KEEP_TEMP")));
    }

    // The single string arguments of the class's cases that this run executes.
    internal static HashSet<string> ArgumentsOf(string testClass) =>
        [.. selected.Where(entry => entry.Class == testClass).Select(static entry => entry.Argument)];

    internal static void Select(IEnumerable<IXunitTestCase> tests) =>
        selected = [.. tests.OfType<XunitTestCase>().Where(static test => test.TestMethodArguments is [string])
            .Select(static test => (test.TestClassName, (string)test.TestMethodArguments[0]!))];
}

internal sealed class GatedExecutor(IXunitTestAssembly assembly) : XunitTestFrameworkExecutor(assembly)
{
    private const int HeavyRun = 1000;

    public override async ValueTask RunTestCases(IReadOnlyCollection<IXunitTestCase> testCases, IMessageSink executionMessageSink,
        ITestFrameworkExecutionOptions executionOptions, CancellationToken cancellationToken)
    {
        void Say(string message) => executionMessageSink.OnMessage(new DiagnosticMessage(message));

        var (tier, plain) = GatedRun.AskedFor(Environment.GetEnvironmentVariables());
        var passes = !plain ? null : TestPasses.Open(TestAssembly.AssemblyName.Split(',')[0], Say);
        var force = Environment.GetEnvironmentVariable("RILL_TEST_FORCE") is { Length: > 0 };

        var running = new List<IXunitTestCase>();
        var (passed, weekly, everyday) = (0, 0, 0);
        foreach (var test in testCases)
        {
            var isWeekly = test.Traits.TryGetValue("Tier", out var tiers) && tiers.Contains("Weekly");
            if (isWeekly && tier == "everyday")
                weekly++;
            else if (!isWeekly && tier == "weekly")
                everyday++;
            else if (!force && passes?.Passed(test) == true)
                passed++;
            else
                running.Add(test);
        }
        var run = running.Count;
        GatedRun.Select(running);

        // The tests left out are not reported one by one: thousands of lines would bury the ones that ran.
        var left = string.Join(" ", new[]
        {
            passed == 0 ? "" : $"{passed} tests already passed on the same inputs and are not run again (RILL_TEST_FORCE=1 runs them).",
            weekly == 0 ? "" : $"{weekly} tests are of the weekly tier and are not run (rl run verify.weekly runs them; RILL_TEST_TIER=all with a filter runs a few).",
            everyday == 0 ? "" : $"{everyday} tests are of the everyday tier and are not run (RILL_TEST_TIER=weekly).",
        }.Where(static text => text.Length != 0));
        if (left.Length != 0)
            Say($"{run} tests run. {left}");
        // A run that reports no test at all looks broken, so one of them carries the reason.
        if (run == 0 && testCases.FirstOrDefault() is { } first)
            running.Add(Skipped(first, "Nothing to run. " + left));

        var threads = int.TryParse(Environment.GetEnvironmentVariable("RILL_TEST_THREADS"), CultureInfo.InvariantCulture, out var asked) && asked > 0
            ? asked : (Environment.ProcessorCount + 1) / 2;
        executionOptions.SetValue("xunit.execution.MaxParallelThreads", (int?)threads);

        using var held = run > HeavyRun ? await HeavyLock.TakeAsync($"{run} tests of {TestAssembly.AssemblyName.Split(',')[0]}", Say, cancellationToken) : null;
        await base.RunTestCases(running, passes is null ? executionMessageSink : new PassRecorder(executionMessageSink, passes, testCases), executionOptions, cancellationToken);
    }

    // The same case with a reason not to run: the runner reports it as skipped.
    private static XunitTestCase Skipped(IXunitTestCase test, string reason) =>
        new(test.TestMethod, test.TestCaseDisplayName, test.UniqueID, @explicit: false, skipReason: reason,
            traits: test.Traits.ToDictionary(static trait => trait.Key, static trait => trait.Value.ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal),
            sourceFilePath: test.SourceFilePath, sourceLineNumber: test.SourceLineNumber);
}

// Watches a run's messages and records each class's passed cases when the class ends.
internal sealed class PassRecorder(IMessageSink inner, TestPasses passes, IEnumerable<IXunitTestCase> tests) : IMessageSink
{
    // Named before the run: running a case converts its arguments to the parameters' types, which changes its name.
    private readonly Dictionary<string, (string Class, string Name)> cases = tests.DistinctBy(static test => test.UniqueID)
        .ToDictionary(static test => test.UniqueID, static test => (test.TestClassName, TestPasses.Name(test)));
    private readonly ConcurrentDictionary<string, ConcurrentQueue<(string Class, string Name)>> passedInClass = new();
    private readonly ConcurrentDictionary<string, bool> spoiled = new();

    public bool OnMessage(IMessageSinkMessage message)
    {
        switch (message)
        {
            case ITestCaseFinished { TestsFailed: 0, TestsSkipped: 0, TestsNotRun: 0, TestsTotal: > 0, TestClassUniqueID: { } id } finished
                when cases.TryGetValue(finished.TestCaseUniqueID, out var test):
                passedInClass.GetOrAdd(id, static _ => new()).Enqueue(test);
                break;
            case ITestCleanupFailure { TestClassUniqueID: { } id }:
                spoiled[id] = true;
                break;
            case ITestCaseCleanupFailure { TestClassUniqueID: { } id }:
                spoiled[id] = true;
                break;
            case ITestMethodCleanupFailure { TestClassUniqueID: { } id }:
                spoiled[id] = true;
                break;
            case ITestClassCleanupFailure { TestClassUniqueID: { } id }:
                spoiled[id] = true;
                break;
            case ITestClassFinished { TestClassUniqueID: { } id } when passedInClass.TryRemove(id, out var passed) && !spoiled.ContainsKey(id):
                passes.Record(passed.First().Class, passed.Select(static test => test.Name));
                break;
        }
        return inner.OnMessage(message);
    }
}

// The record of passes: ~/.cache/caldril/test-passes/<assembly>/<digest of the class's inputs>/, one file for each run
// that added to it: when and where it ran, then one line for each case. Runs never write the same file, so they need no lock.
internal sealed class TestPasses
{
    private static readonly TimeSpan Kept = TimeSpan.FromDays(14);

    private readonly string directory;
    private readonly TestInputs inputs;
    private readonly ConcurrentDictionary<string, string> digests = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, HashSet<string>> known = new(StringComparer.Ordinal);

    private TestPasses(string directory, TestInputs inputs)
    {
        this.directory = directory;
        this.inputs = inputs;
    }

    internal static string CacheDirectory =>
        Path.Combine(Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } cache ? cache
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"), "caldril");

    // Null when the inputs cannot be read: then nothing is skipped and nothing recorded.
    internal static TestPasses? Open(string assembly, Action<string> say)
    {
        try
        {
            if (TestInputs.Read(assembly) is not { } inputs)
                return null;
            foreach (var notice in inputs.Notices)
                say(notice);
            var directory = Path.Combine(CacheDirectory, "test-passes", assembly);
            Directory.CreateDirectory(directory);
            foreach (var old in Directory.EnumerateDirectories(directory).Where(static path => DateTime.UtcNow - Directory.GetLastWriteTimeUtc(path) > Kept).ToArray())
                Directory.Delete(old, recursive: true);
            return new(directory, inputs);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or BadImageFormatException)
        {
            say($"Passes are neither used nor recorded: {error.Message}");
            return null;
        }
    }

    internal bool Passed(IXunitTestCase test) =>
        known.GetOrAdd(DirectoryFor(test.TestClassName), static path => Directory.Exists(path)
            ? [.. Directory.EnumerateFiles(path, "*.passes").SelectMany(static file => File.ReadLines(file).Skip(1))] : []).Contains(Name(test));

    internal void Record(string testClass, IEnumerable<string> names)
    {
        var path = DirectoryFor(testClass);
        var file = Path.Combine(path, Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(path);
            File.WriteAllLines(file, [$"{DateTime.Now:yyyy-MM-dd HH:mm} in {AppContext.BaseDirectory}", .. names]);
            // A reader sees the whole file or none of it.
            File.Move(file, file + ".passes");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // An unrecorded pass only runs again.
        }
    }

    private string DirectoryFor(string testClass) => Path.Combine(directory, digests.GetOrAdd(testClass, inputs.DigestFor));

    // The runner's own identifiers hold the assembly's path. Two rows of a theory can share a display name, so the
    // arguments count too.
    internal static string Name(IXunitTestCase test)
    {
        var arguments = test is XunitTestCase { TestMethodArguments: { Length: > 0 } values }
            ? "#" + TestInputs.Hash(System.Text.Encoding.UTF8.GetBytes(SerializationHelper.Instance.Serialize(values)))
            : "";
        return $"{test.TestClassName}.{test.TestMethod.MethodName}{arguments}";
    }
}

// The machine-wide lock on heavy work: flock on ~/.cache/caldril/heavy.lock, which is what FileShare.None takes on Linux
// and what scripts/lib/heavy.sh takes with flock(1). heavy.holder beside it says who has it.
internal static class HeavyLock
{
    internal static async Task<IDisposable?> TakeAsync(string work, Action<string> say, CancellationToken cancellation)
    {
        if (Environment.GetEnvironmentVariable("RILL_HEAVY_LOCK") == "held")
            return null;
        Directory.CreateDirectory(TestPasses.CacheDirectory);
        var path = Path.Combine(TestPasses.CacheDirectory, "heavy.lock");
        var holder = Path.Combine(TestPasses.CacheDirectory, "heavy.holder");
        string? told = null;
        while (true)
        {
            try
            {
                var held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                await File.WriteAllTextAsync(holder, $"{work}, process {Environment.ProcessId}, since {DateTime.Now:HH:mm}, in {AppContext.BaseDirectory}\n", cancellation);
                return held;
            }
            catch (IOException) when (File.Exists(path))
            {
                var now = File.Exists(holder) ? (await File.ReadAllTextAsync(holder, cancellation)).Trim() : "unknown";
                if (now != told)
                    say($"Waiting for the machine-wide lock on heavy work, held by: {told = now}");
                await Task.Delay(TimeSpan.FromSeconds(2), cancellation);
            }
        }
    }
}
