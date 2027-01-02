using Caldril.Tools.Hil;

namespace Caldril.Hil;

// One corpus for the level 1 interpreter and the compiler at each level
// that excludes the program's use. Files beside a nested main are imports.
internal static class ExcludedPrograms
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Excluded");

    internal static IEnumerable<string> Names => Directory.EnumerateFiles(Root)
        .Concat(Directory.EnumerateFiles(Root, "main.ts", SearchOption.AllDirectories))
        .Select(path => Path.GetRelativePath(Root, path).Replace('\\', '/')).Order(StringComparer.Ordinal);

    internal static Ban Rule(string name)
    {
        var header = File.ReadLines(Path.Combine(Root, name)).First();
        return Bans.All.Single(ban => header == "// excludes: " + ban.Name && ban.Level != null);
    }

    internal static ProjectSources Sources(string name)
    {
        var path = Path.Combine(Root, name);
        return new(Path.GetDirectoryName(path)!, [], [path]);
    }

    internal static IEnumerable<string> Expected(string name) => File.ReadLines(Path.Combine(Root, name))
        .Where(static line => line.StartsWith("// > ", StringComparison.Ordinal)).Select(static line => line[5..]);
}
