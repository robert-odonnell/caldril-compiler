namespace Caldril.Compiler.Driver;

public interface ICompilerFileSystem
{
    bool FileExists(string path);

    // Virtual filesystems have lexical paths; physical filesystems also resolve links.
    string CanonicalPath(string path) => Path.GetFullPath(path);

    // NFC equality is used only to detect duplicate manifest entries. Keep the
    // actual path for containment, file lookup and the stored source name.
    string SourcePathComparisonKey(string canonicalPath) => canonicalPath.Normalize();

    ValueTask<string> ReadAllTextAsync(
        string path,
        CancellationToken cancellationToken);

    ValueTask<ReadOnlyMemory<byte>> ReadAllBytesAsync(
        string path,
        CancellationToken cancellationToken);
}

public sealed class PhysicalCompilerFileSystem : ICompilerFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public string CanonicalPath(string path)
    {
        var full = Path.GetFullPath(path);
        var current = Path.GetPathRoot(full)!;
        var pending = new Stack<string>(full[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Reverse());
        var links = 0;
        while (pending.TryPop(out var segment))
        {
            if (segment == ".") continue;
            if (segment == "..")
            {
                current = Path.GetDirectoryName(current) ?? Path.GetPathRoot(current)!;
                continue;
            }
            current = Path.Combine(current, segment);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.LinkTarget is not { } target) continue;
            if (++links > 64) throw new IOException("A source path contains a symbolic-link cycle or exceeds the link budget.");
            if (Path.IsPathFullyQualified(target))
            {
                current = Path.GetPathRoot(target)!;
                target = target[current.Length..];
            }
            // A Windows target rooted without a drive ("\\dir") is on the link's volume.
            else if (Path.IsPathRooted(target)) current = Path.GetPathRoot(current)!;
            else current = Path.GetDirectoryName(current)!;
            // Expand raw target components in filesystem order: a symlink
            // followed by '..' must resolve the link before taking its parent.
            var components = target.Split(
                [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                StringSplitOptions.RemoveEmptyEntries);
            for (var index = components.Length - 1; index >= 0; index--) pending.Push(components[index]);
        }
        return current;
    }

    public async ValueTask<string> ReadAllTextAsync(
        string path,
        CancellationToken cancellationToken) =>
        await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);

    public async ValueTask<ReadOnlyMemory<byte>> ReadAllBytesAsync(
        string path,
        CancellationToken cancellationToken) =>
        await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
}
