using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using Caldril.Modules;

namespace Caldril.Compiler.Driver;

public interface IRmodV6ArtifactWriter
{
    ValueTask WriteDiagnosticsAsync(string path, string json, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Diagnostic output is not supported by this host.");

    // Replaces a source file whole.
    ValueTask WriteSourceAsync(string path, byte[] contents, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Writing a source is not supported by this host.");

    // A library is one checked HIL object with its own debug records.
    ValueTask WriteLibraryAsync(string outputPath, ReadOnlyMemory<byte> hil,
        CancellationToken cancellationToken);

    ValueTask WriteAsync(
        string outputPath,
        ModuleImage image,
        CancellationToken cancellationToken);

    /// <summary>
    /// Writes the text of the debugger's names beside the module at
    /// <paramref name="outputPath"/>. A writer that publishes no sidecar may
    /// do nothing.
    /// </summary>
    ValueTask WriteDebugNamesAsync(
        string outputPath,
        string debugNames,
        CancellationToken cancellationToken) => ValueTask.CompletedTask;
}

public sealed class RmodV6ArtifactWriter : IRmodV6ArtifactWriter
{
    public async ValueTask WriteDiagnosticsAsync(string path, string json, CancellationToken cancellationToken) =>
        await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);

    // The file keeps its permissions, and a reader sees the old text or the new one.
    public async ValueTask WriteSourceAsync(string path, byte[] contents, CancellationToken cancellationToken)
    {
        var temporaryPath = TemporaryPath(Path.GetDirectoryName(Path.GetFullPath(path))!, Path.GetFileName(path));
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, contents, cancellationToken).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(temporaryPath, File.GetUnixFileMode(path));
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            DeleteIfPresent(temporaryPath);
        }
    }

    [SuppressMessage(
        "Performance",
        "CA1822:Mark members as static",
        Justification = "The instance method is an injectable output service boundary.")]
    public async ValueTask WriteAsync(
        string outputPath,
        ModuleImage image,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(image);

        // Serialization performs full module verification, so a bad image never replaces a
        // previously published module.
        var bytes = Serialize(image);
        cancellationToken.ThrowIfCancellationRequested();

        var fullOutputPath = Path.GetFullPath(outputPath);
        var outputFileName = Path.GetFileName(fullOutputPath);
        if (outputFileName.Length == 0)
            throw new ArgumentException("The output path must name a file.", nameof(outputPath));
        var directory = Path.GetDirectoryName(fullOutputPath)
            ?? throw new ArgumentException("The output path has no parent directory.", nameof(outputPath));

        Directory.CreateDirectory(directory);
        var temporaryPath = TemporaryPath(directory, outputFileName);
        try
        {
            await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, fullOutputPath, overwrite: true);
        }
        finally
        {
            DeleteIfPresent(temporaryPath);
        }
    }

    [SuppressMessage(
        "Performance",
        "CA1822:Mark members as static",
        Justification = "The instance method is an injectable output service boundary.")]
    public async ValueTask WriteDebugNamesAsync(
        string outputPath,
        string debugNames,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(debugNames);

        var sidecarPath = Path.GetFullPath(ModuleDebugNameWriter.SidecarPath(outputPath));
        var directory = Path.GetDirectoryName(sidecarPath)
            ?? throw new ArgumentException("The output path has no parent directory.", nameof(outputPath));
        Directory.CreateDirectory(directory);
        var temporaryPath = TemporaryPath(directory, Path.GetFileName(sidecarPath));
        try
        {
            await File.WriteAllTextAsync(
                    temporaryPath,
                    debugNames,
                    cancellationToken)
                .ConfigureAwait(false);
            File.Move(temporaryPath, sidecarPath, overwrite: true);
        }
        finally
        {
            DeleteIfPresent(temporaryPath);
        }
    }

    // Retire an old pair only when the new object can replace it. Roll
    // back earlier renames if the final atomic replacement fails.
    public async ValueTask WriteLibraryAsync(string outputPath, ReadOnlyMemory<byte> hil, CancellationToken cancellationToken)
    {
        var path = Path.GetFullPath(outputPath);
        if (!path.EndsWith(".rhil", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("A library output must be a .rhil file.", nameof(outputPath));
        var directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        List<(string Path, string? Staged)> changes = [];
        Stack<(string Path, string? Backup)> applied = [];
        string Temporary(string target) => TemporaryPath(directory, Path.GetFileName(target));
        try
        {
            var module = Path.ChangeExtension(path, ".rmod");
            var debug = Path.ChangeExtension(path, ".rdbg");
            if (File.Exists(module)) changes.Add((module, null));
            if (File.Exists(debug)) changes.Add((debug, null));
            var temporary = Temporary(path);
            changes.Add((path, temporary));
            await File.WriteAllBytesAsync(temporary, hil, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var (target, staged) in changes)
            {
                var backup = File.Exists(target) ? Temporary(target) : null;
                if (staged == null) File.Move(target, backup!);
                else if (backup == null) File.Move(staged, target);
                else File.Replace(staged, target, backup);
                applied.Push((target, backup));
            }
        }
        catch
        {
            while (applied.TryPop(out var change))
            {
                if (change.Backup != null) File.Move(change.Backup, change.Path, overwrite: true);
                else File.Delete(change.Path);
            }
            throw;
        }
        finally
        {
            foreach (var (_, staged) in changes)
                if (staged != null) CleanUp(staged);
            foreach (var (_, backup) in applied)
                if (backup != null) CleanUp(backup);
        }

        // Once committed, cleanup failure cannot turn publication into a failed build.
        static void CleanUp(string temporary)
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static byte[] Serialize(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return output.WrittenMemory.ToArray();
    }

    private static string TemporaryPath(string directory, string fileName) =>
        Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");

    private static void DeleteIfPresent(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }
}
