namespace Caldril.Tools.CompileTool;

internal static class CompileToolToolchainPaths
{
    // spec: CMP-SOURCE-005(7)
    // AppContext.BaseDirectory is the real app host's directory for a single-file publish.
    // A project or a directory above the installation must never supply a missing runtime.
    public static string ResolveLibraryDirectory(string toolDirectory)
    {
        var tool = new DirectoryInfo(toolDirectory);
        var beside = Path.Combine(tool.FullName, "std");
        if (Directory.Exists(beside) || !File.Exists(Path.Combine(tool.FullName, "caldril-compile.dll")))
            return beside;

        // Unpublished dotnet builds and tests inside components/caldril-compiler use
        // their checkout's bin/std. No working-directory search.
        for (var directory = tool.Parent; directory is not null; directory = directory.Parent)
        {
            if (directory.Name == "caldril-compiler" && directory.Parent is { Name: "components", Parent: { } root })
                return Path.Combine(root.FullName, "bin", "std");
        }
        return beside;
    }
}
