using Caldril.Compiler.Driver;
using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.Compiler.Tests.Driver;

[Collection("Resource budgets")]
public sealed class CompilerResourceLimitTests
{
    [Theory]
    [InlineData("a.ts\n  ./a.ts", "duplicate")]
    [InlineData("../outside.ts", "within")]
    [InlineData("/outside.ts", "within")]
    public void ManifestRefusesUntrustedFileLists(string files, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "caldril-project-limit-tests");
        var diagnostics = new DiagnosticBag();
        var manifest = ProjectManifestParser.Parse(Path.Combine(root, "app.rproj"),
            "module: App\nfiles:\n  " + files, diagnostics);
        Assert.Null(manifest);
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void VerifierBoundsSharedTypeGraphsWithoutAReader()
    {
        var builder = new ModuleBuilder(new Caldril.Modules.ModuleIdentity("budget"));
        ModuleTypeIdentity type = new ModuleTypeIdentity.BuiltIn(ModuleBuiltInType.Int32);
        builder.InternType(type);
        for (var depth = 0; depth < 20; depth++)
        {
            type = new ModuleTypeIdentity.Tuple([new(type, ModuleNullability.Oblivious), new(type, ModuleNullability.Oblivious)]);
            builder.InternType(type);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        var result = ModuleVerifier.Verify(builder.Build());
        Assert.False(result.IsValid);
        Assert.Contains("Expanded type size", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 16_000_000);
    }

    [Fact]
    public void PhysicalProjectCannotEscapeThroughASymbolicLink()
    {
        if (OperatingSystem.IsWindows()) return; // Creating symlinks requires an OS privilege there.
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var project = Path.Combine(directory.Path, "project");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(directory.Path, "outside.ts"), "");
        File.CreateSymbolicLink(Path.Combine(project, "inside.ts"), Path.Combine(directory.Path, "outside.ts"));
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(project, "app.rproj"),
            "module: App\nfiles:\n  inside.ts", diagnostics, fileSystem: new PhysicalCompilerFileSystem()));
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains("within", StringComparison.Ordinal));
    }
}
