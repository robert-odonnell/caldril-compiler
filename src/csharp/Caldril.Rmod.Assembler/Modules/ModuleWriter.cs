using System.Buffers;

namespace Caldril.Modules;

public static class RmodV6Writer
{
    public static void Write(ModuleImage image, IBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        var bytes = Serialize(image);
        output.Write(bytes);
    }

    public static async ValueTask WriteFileAsync(
        string path,
        ModuleImage image,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(image);

        var bytes = Serialize(image);
        cancellationToken.ThrowIfCancellationRequested();

        var targetPath = Path.GetFullPath(path);
        var fileName = Path.GetFileName(targetPath);
        if (fileName.Length == 0)
            throw new ArgumentException("The output path must name a file.", nameof(path));

        var directory = Path.GetDirectoryName(targetPath)
            ?? throw new ArgumentException("The output path has no parent directory.", nameof(path));
        Directory.CreateDirectory(directory);

        // Keeping the temporary file beside the destination keeps the final move
        // on one volume and prevents a partially-written RMOD from being published.
        var temporaryPath = Path.Combine(
            directory,
            $".{fileName}.{Guid.NewGuid():N}.tmp");

        try
        {
            await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken)
                .ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static byte[] Serialize(ModuleImage image)
    {
        return RmodV6Serializer.Serialize(image);
    }
}
