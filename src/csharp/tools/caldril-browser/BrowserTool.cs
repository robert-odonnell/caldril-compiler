using System.Runtime.InteropServices.JavaScript;
using Caldril.Compiler.Driver;
using Caldril.Tools.CompileTool;

namespace Caldril.Tools.BrowserTool;

/// <summary>
/// The browser entry points for the compiler. The command contract is
/// <c>caldril-compile</c>'s, unchanged: a page passes the same argument vector a shell
/// would, and reads the same diagnostics back. Only the toolchain
/// seams differ, because a page has no directory tree.
/// </summary>
public static partial class BrowserTool
{
    private static readonly VirtualFileSystem Files = new();
    private static readonly StringWriter Output = new();
    private static readonly StringWriter Error = new();
    private static CompileToolApplication? application;

    /// <summary>
    /// Points the compiler at the directory of the virtual file system the
    /// page has already written the TypeScript runtime library into.
    /// </summary>
    [JSExport]
    internal static void Configure(string workingDirectory, string libraryDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(workingDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryDirectory);

        application = new CompileToolApplication(Output, Error, workingDirectory, libraryDirectory)
        {
            Files = Files,
            Artifacts = Files,
            FetchDeclarations = LoadDeclarationsAsync,
        };
    }

    // spec: CMP-HIL-001(5). A failed fetch is a driver input error.
    [JSImport("fetchDeclarations", "caldril-toolchain")]
    private static partial Task<JSObject> FetchDeclarationsAsync();

    // JS interop can marshal a byte array synchronously, but not as a promise result.
    [JSImport("bytes", "caldril-toolchain")]
    private static partial byte[] Bytes(JSObject buffer);

    private static async Task<byte[]> LoadDeclarationsAsync()
    {
        try
        {
            using var buffer = await FetchDeclarationsAsync().ConfigureAwait(false);
            return Bytes(buffer);
        }
        catch (JSException failure)
        {
            throw new IOException(failure.Message, failure);
        }
    }

    /// <summary>
    /// Runs one <c>caldril-compile</c> command and returns its exit code. Standard
    /// output and standard error are buffered; drain them with
    /// <see cref="TakeStandardOutput"/> and <see cref="TakeStandardError"/>.
    /// </summary>
    [JSExport]
    internal static async Task<int> RunAsync(string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (application is null)
        {
            Error.WriteLine("caldril-browser: the compiler has not been configured.");
            return (int)CompileToolExitCode.InternalError;
        }

        try
        {
            return await application.RunAsync(arguments).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A browser page must see a diagnostic, never an opaque host exception.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            Error.WriteLine($"caldril-browser: internal compiler error: {failure.Message}");
            return (int)CompileToolExitCode.InternalError;
        }
    }

    /// <summary>
    /// Does the first command's one-time work ahead of it. A failure rejects the page's promise.
    /// </summary>
    [JSExport]
    internal static Task WarmTypeScriptAsync() =>
        (application ?? throw new InvalidOperationException("The compiler has not been configured.")).WarmTypeScriptAsync();

    [JSExport]
    internal static string TakeStandardOutput() => Drain(Output);

    [JSExport]
    internal static string TakeStandardError() => Drain(Error);

    [JSExport]
    internal static void WriteTextFile(string path, string contents) =>
        Files.WriteText(path, contents);

    [JSExport]
    internal static void WriteBinaryFile(string path, byte[] contents) =>
        Files.WriteBytes(path, contents);

    [JSExport]
    internal static bool FileExists(string path) => Files.FileExists(path);

    [JSExport]
    internal static string? ReadTextFile(string path) => Files.TryReadText(path);

    [JSExport]
    internal static byte[]? ReadBinaryFile(string path) => Files.TryReadBytes(path);

    [JSExport]
    internal static bool DeleteFile(string path) => Files.Delete(path);

    [JSExport]
    internal static string[] ListFiles() => [.. Files.List()];

    /// <summary>
    /// Empties the virtual file system. The page must write its toolchain
    /// again afterwards; the configured paths are unchanged.
    /// </summary>
    [JSExport]
    internal static void ClearFileSystem() => Files.Clear();

    // The buffers accumulate across a command, and the application holds the
    // writers it was configured with, so a drain empties them in place.
    private static string Drain(StringWriter writer)
    {
        var text = writer.ToString();
        writer.GetStringBuilder().Clear();
        return text;
    }
}
