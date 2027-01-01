using Caldril.Compiler.Driver;
using Caldril.Diagnostics;

namespace Caldril.Compiler.Tests.Driver;

public sealed class ManifestPathHardeningTests
{
    [Theory]
    [InlineData(@"..\outside.ts")]
    [InlineData(@"C:\outside.ts")]
    [InlineData(@"C:outside.ts")]
    [InlineData(@"\server\share\outside.ts")]
    [InlineData("/outside.ts")]
    public void NonPortableOrEscapingSourcePathsAreRejected(string file)
    {
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(directory.Path, "app.rproj"),
            "module: App\nfiles:\n  " + file, diagnostics));
        Assert.True(diagnostics.HasErrors);
    }

    [Fact]
    public void WindowsSeparatorsResolveToTheSameSource()
    {
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(directory.Path, "app.rproj"),
            "module: App\nfiles:\n  parts/a.ts\n  parts\\a.ts", diagnostics));
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains("duplicate", StringComparison.Ordinal));
    }

    [Fact]
    public void UnicodeEquivalentSourcePathsAreRejectedAsDuplicates()
    {
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(directory.Path, "app.rproj"),
            "module: App\nfiles:\n  caf\u00e9.ts\n  cafe\u0301.ts", diagnostics));
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains("duplicate", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SymlinkTargetsCannotHideAnEscapingParentSymlink(bool parentTraversal)
    {
        if (OperatingSystem.IsWindows()) return;
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var root = Path.Combine(directory.Path, "project");
        var outside = Path.Combine(directory.Path, "outside");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "payload.ts"), "");
        var target = parentTraversal ? Path.Combine(outside, "child") : outside;
        Directory.CreateDirectory(target);
        Directory.CreateSymbolicLink(Path.Combine(root, "escape"), target);
        File.CreateSymbolicLink(Path.Combine(root, "source.ts"), parentTraversal
            ? "escape/../payload.ts" : Path.Combine(root, "escape", "payload.ts"));
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(root, "app.rproj"),
            "module: App\nfiles:\n  source.ts", diagnostics, fileSystem: new PhysicalCompilerFileSystem()));
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains("within", StringComparison.Ordinal));
    }

    [Fact]
    public void InternalSymlinkAliasesAreDuplicates()
    {
        if (OperatingSystem.IsWindows()) return;
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var original = Path.Combine(directory.Path, "a.ts");
        File.WriteAllText(original, "");
        File.CreateSymbolicLink(Path.Combine(directory.Path, "b.ts"), original);
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(directory.Path, "app.rproj"),
            "module: App\nfiles:\n  a.ts\n  b.ts", diagnostics, fileSystem: new PhysicalCompilerFileSystem()));
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains("duplicate", StringComparison.Ordinal));
    }
    [Fact]
    public void InternalAbsoluteAndWindowsRelativePathsRemainUsable()
    {
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        foreach (var spelling in new[] { Path.Combine(directory.Path, "parts", "a.ts"), @"parts\a.ts" })
        {
            var diagnostics = new DiagnosticBag();
            var manifest = ProjectManifestParser.Parse(Path.Combine(directory.Path, "app.rproj"),
                "module: App\nfiles:\n  " + spelling, diagnostics);
            Assert.NotNull(manifest);
            Assert.Equal(Path.Combine(directory.Path, "parts", "a.ts"), Assert.Single(manifest.SourceFiles));
        }
    }

    // spec: CMP-EMIT-013(2)
    [Fact]
    public void AbsoluteSourceInAnAliasedProjectRetainsItsProjectRelativeName()
    {
        if (OperatingSystem.IsWindows()) return;
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        var root = Directory.CreateDirectory(Path.Combine(directory.Path, "checkout")).FullName;
        var alias = Path.Combine(directory.Path, "link");
        Directory.CreateSymbolicLink(alias, root);
        var source = Path.Combine(root, "main.ts");
        File.WriteAllText(source, "");
        var manifest = ProjectManifestParser.Parse(Path.Combine(alias, "app.rproj"),
            $"module: App\nfiles:\n  {source}", new DiagnosticBag(), fileSystem: new PhysicalCompilerFileSystem());
        Assert.NotNull(manifest);
        Assert.Equal("main.ts", Path.GetRelativePath(manifest.ProjectDirectory, Assert.Single(manifest.SourceFiles)));
    }

    [Fact]
    public void SymlinkCyclesAreABoundedDiagnostic()
    {
        if (OperatingSystem.IsWindows()) return;
        using var directory = new Vm.VmProgram.TemporaryDirectory();
        File.CreateSymbolicLink(Path.Combine(directory.Path, "a.ts"), "b.ts");
        File.CreateSymbolicLink(Path.Combine(directory.Path, "b.ts"), "a.ts");
        var diagnostics = new DiagnosticBag();
        Assert.Null(ProjectManifestParser.Parse(Path.Combine(directory.Path, "app.rproj"),
            "module: App\nfiles:\n  a.ts", diagnostics, fileSystem: new PhysicalCompilerFileSystem()));
        Assert.Contains(diagnostics.Freeze().Items, d => d.Message.Contains("cycle", StringComparison.Ordinal));
    }

}
