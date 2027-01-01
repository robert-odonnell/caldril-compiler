using System.Buffers;
using System.Collections.Immutable;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using Caldril.Compiler.Driver;
using Caldril.Modules;

namespace Caldril.Tools.BrowserTool;

/// <summary>
/// The compiler's inputs and outputs held in memory. A browser has no
/// directory tree to read from or publish into, so the toolchain seam the
/// driver already exposes — a file reader and an artifact writer — is backed
/// by a dictionary the host page fills and drains instead.
/// </summary>
internal sealed partial class VirtualFileSystem : ICompilerFileSystem, IRmodV6ArtifactWriter
{
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal);

    public bool FileExists(string path) => files.ContainsKey(Normalize(path));

    // .NET's invariant-globalization build omits Unicode normalization. Use
    // the browser's NFC implementation for the same duplicate check as caldril-compile.
    [JSImport("globalThis.String.prototype.normalize.call")]
    private static partial string NormalizePathKey(string path);

    public string SourcePathComparisonKey(string canonicalPath) => NormalizePathKey(canonicalPath);

    public ValueTask<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(DecodeText(Read(path)));
    }

    public ValueTask<ReadOnlyMemory<byte>> ReadAllBytesAsync(
        string path,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<ReadOnlyMemory<byte>>(Read(path));
    }

    public void WriteText(string path, string contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        files[Normalize(path)] = Encoding.UTF8.GetBytes(contents);
    }

    public void WriteBytes(string path, byte[] contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        files[Normalize(path)] = (byte[])contents.Clone();
    }

    public byte[]? TryReadBytes(string path) =>
        files.TryGetValue(Normalize(path), out var contents) ? (byte[])contents.Clone() : null;

    public string? TryReadText(string path) =>
        files.TryGetValue(Normalize(path), out var contents) ? DecodeText(contents) : null;

    public bool Delete(string path) => files.Remove(Normalize(path));

    public void Clear() => files.Clear();

    public ImmutableArray<string> List() =>
        [.. files.Keys.OrderBy(static path => path, StringComparer.Ordinal)];

    public ValueTask WriteDiagnosticsAsync(string path, string json, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteText(path, json);
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteSourceAsync(string path, byte[] contents, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        WriteBytes(path, contents);
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteAsync(
        string outputPath,
        ModuleImage image,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(image);

        // Serialization performs full module verification before anything is published, as the
        // physical writer's does.
        var bytes = Serialize(image);
        cancellationToken.ThrowIfCancellationRequested();

        var fullOutputPath = Normalize(outputPath);
        if (Path.GetFileName(fullOutputPath).Length == 0)
            throw new ArgumentException("The output path must name a file.", nameof(outputPath));
        files[fullOutputPath] = bytes;
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteLibraryAsync(string outputPath, ReadOnlyMemory<byte> hil, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = Normalize(outputPath);
        files[path] = hil.ToArray();
        files.Remove(Path.ChangeExtension(path, ".rmod"));
        files.Remove(Path.ChangeExtension(path, ".rdbg"));
        return ValueTask.CompletedTask;
    }

    public ValueTask WriteDebugNamesAsync(
        string outputPath,
        string debugNames,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(debugNames);
        cancellationToken.ThrowIfCancellationRequested();
        WriteText(ModuleDebugNameWriter.SidecarPath(outputPath), debugNames);
        return ValueTask.CompletedTask;
    }

    private byte[] Read(string path)
    {
        var normalized = Normalize(path);
        return files.TryGetValue(normalized, out var contents)
            ? contents
            : throw new FileNotFoundException($"'{normalized}' is not in the virtual file system.", normalized);
    }

    private static byte[] Serialize(ModuleImage image)
    {
        var output = new ArrayBufferWriter<byte>();
        RmodV6Writer.Write(image, output);
        return output.WrittenMemory.ToArray();
    }

    // A byte-order mark reaches the compiler whenever the page hands over a
    // file it fetched rather than one it typed, and the lexer has no reason to
    // meet one.
    private static string DecodeText(byte[] contents) =>
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(contents).TrimStart('﻿');

    /// <summary>
    /// The driver normalizes every path it is handed with
    /// <see cref="Path.GetFullPath(string)"/>, so the store must key on the
    /// same form. Under browser-wasm that is the ordinal POSIX form.
    /// </summary>
    private static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return Path.GetFullPath(path);
    }
}
