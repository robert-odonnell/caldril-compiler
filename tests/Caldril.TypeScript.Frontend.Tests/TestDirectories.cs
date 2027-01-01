using Caldril.TypeScript.Frontend.Tests;

[assembly: AssemblyFixture(typeof(TestDirectoryCleanup))]

namespace Caldril.TypeScript.Frontend.Tests;

// Every directory the tests write lives under one root for the run,
// <temp>/ts-frontend-<process id>-<random>, and the run removes that root when it ends
// (engineering/test-suite-speed.html, "Temporary directories"):
// - Shared(name) is a directory the whole run shares (the Std it builds, the
//   runtime library, the Caldril fixtures, the library projects, the modules it
//   runs). Nothing removes it before the run ends, because later tests read it.
// - Create(purpose) is one test's own directory, removed when the test
//   disposes it, whether the test passed or threw.
//
// RILL_TS_KEEP_TEMP=1 keeps everything, to look at what a failing test wrote:
// neither a test's directory nor the root is removed, and the root is the
// newest ts-frontend-* in the temporary directory.
//
// The random part keeps two runs apart when their process ids are equal: runs in
// separate process namespaces (sandboxes, containers) can share one temporary
// directory, and one run must not remove what the other is using.
internal static class TestDirectories
{
    private static readonly Lazy<string> RootDirectory = new(static () =>
    {
        var root = Directory.CreateTempSubdirectory($"ts-frontend-{Environment.ProcessId}-").FullName;
        // The assembly fixture removes the root when the tests end; this covers a run that
        // stops before the fixture is disposed (a cancelled run, a runner that fails).
        AppDomain.CurrentDomain.ProcessExit += static (_, _) => RemoveAll();
        return root;
    });

    internal static bool Keep { get; } = Environment.GetEnvironmentVariable("RILL_TS_KEEP_TEMP") is { Length: > 0 };

    public static string Root => RootDirectory.Value;

    public static string Shared(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    public static TestDirectory Create(string purpose) =>
        new(Directory.CreateDirectory(Path.Combine(Root, $"{purpose}-{Guid.NewGuid():N}")).FullName);

    internal static void RemoveAll()
    {
        if (RootDirectory.IsValueCreated && !Keep)
            Remove(RootDirectory.Value);
    }

    // A directory that cannot be removed must not fail the test that is done with it, or
    // hide the failure that is already on its way out.
    internal static void Remove(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

// One test's own directory: `using var directory = TestDirectories.Create("purpose");`.
internal sealed class TestDirectory(string fullName) : IDisposable
{
    public string FullName { get; } = fullName;

    public void Dispose()
    {
        if (!TestDirectories.Keep)
            TestDirectories.Remove(FullName);
    }
}

// Removes the run's root after the last test (xUnit creates one for the assembly).
public sealed class TestDirectoryCleanup : IDisposable
{
    public void Dispose() => TestDirectories.RemoveAll();
}
