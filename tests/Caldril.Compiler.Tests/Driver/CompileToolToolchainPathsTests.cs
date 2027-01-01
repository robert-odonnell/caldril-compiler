using Caldril.Tools.CompileTool;

namespace Caldril.Compiler.Tests.Driver;

public sealed class CompileToolToolchainPathsTests
{
    // spec: CMP-SOURCE-005(7)
    [Fact]
    public void AnInstalledToolUsesOnlyItsOwnLibrary()
    {
        var root = Directory.CreateTempSubdirectory("caldril-toolchain-paths-").FullName;
        try
        {
            var tool = Directory.CreateDirectory(Path.Combine(root, "toolchain", "bin")).FullName;
            AddLibrary(Path.Combine(root, "toolchain"));
            Assert.Equal(Path.Combine(tool, "std"), CompileToolToolchainPaths.ResolveLibraryDirectory(tool));
            Assert.Equal(AddLibrary(tool), CompileToolToolchainPaths.ResolveLibraryDirectory(tool));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string AddLibrary(string home)
    {
        var library = Directory.CreateDirectory(Path.Combine(home, "std")).FullName;
        File.WriteAllBytes(Path.Combine(library, Caldril.TypeScript.Runtime.RuntimeModule.FileName), []);
        return library;
    }
}
