using System.Security.Cryptography;
using Caldril.Modules;

namespace Caldril.ModuleGuard;

// A module serialized by the rename inventory replay.
internal sealed record Observed(string Case, string Module, string Digest, string Path);

internal static class Inventory
{
    internal static bool IsObservation(string directory) =>
        Directory.EnumerateFiles(directory, "case.txt", SearchOption.AllDirectories).Any();

    // Read each suite once, including every image its cases emitted.
    internal static List<Observed> ReadAll(string directory) =>
        [.. Directory.EnumerateFiles(directory, "case.txt", SearchOption.AllDirectories)
            .Select(file => Path.GetDirectoryName(Path.GetDirectoryName(file)!)!)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .SelectMany(ReadSuite)];

    private static IEnumerable<Observed> ReadSuite(string directory)
    {
        foreach (var caseDirectory in Directory.EnumerateDirectories(directory).Order(StringComparer.Ordinal))
        {
            var label = File.ReadAllText(Path.Combine(caseDirectory, "case.txt"));
            foreach (var file in Directory.EnumerateFiles(caseDirectory, "*.rmod").Order(StringComparer.Ordinal))
            {
                var bytes = File.ReadAllBytes(file);
                var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
                if (digest != Path.GetFileNameWithoutExtension(file))
                    throw new InvalidDataException($"Observation '{file}' does not hold the image its name records.");
                var module = ModuleReader.Read(bytes).Identity.Value;
                yield return new(label, module, digest, file);
            }
        }
    }
}
