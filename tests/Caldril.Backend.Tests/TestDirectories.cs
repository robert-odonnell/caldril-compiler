using Caldril.Backend.Tests;

[assembly: AssemblyFixture(typeof(TestDirectoryCleanup))]

namespace Caldril.Backend.Tests;

// Every directory the tests write lives under one root for the run,
// <temp>/caldril-backend-<process id>-<random>, which the run removes when it ends
// (engineering/test-suite-speed.html, "Temporary directories"). Shared(name) is a directory
// the whole run shares (the Std it builds, the modules it runs); Create(purpose) is one
// test's own, removed when the test disposes it. RILL_BACKEND_KEEP_TEMP=1 keeps everything.
internal static class TestDirectories
{
    private static readonly Lazy<string> RootDirectory = new(static () =>
    {
        var root = Directory.CreateTempSubdirectory($"caldril-backend-{Environment.ProcessId}-").FullName;
        AppDomain.CurrentDomain.ProcessExit += static (_, _) => RemoveAll();
        return root;
    });

    internal static bool Keep { get; } = Environment.GetEnvironmentVariable("RILL_BACKEND_KEEP_TEMP") is { Length: > 0 };

    public static string Root => RootDirectory.Value;

    public static string Shared(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    public static TestDirectory Create(string purpose) =>
        new(Directory.CreateDirectory(Path.Combine(Root, $"{purpose}-{Guid.NewGuid():N}")).FullName);

    internal static void RemoveAll()
    {
        if (RootDirectory.IsValueCreated && !Keep)
            Remove(RootDirectory.Value);
    }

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

internal sealed class TestDirectory(string fullName) : IDisposable
{
    public string FullName { get; } = fullName;

    public void Dispose()
    {
        if (!TestDirectories.Keep)
            TestDirectories.Remove(FullName);
    }
}

public sealed class TestDirectoryCleanup : IDisposable
{
    public void Dispose() => TestDirectories.RemoveAll();
}
