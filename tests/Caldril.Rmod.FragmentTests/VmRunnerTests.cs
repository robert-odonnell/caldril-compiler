namespace Caldril.Rmod.FragmentTests;

public sealed class VmRunnerTests
{
    // spec: CMP-CONFORM-004(2)
    [Fact]
    public void MissingPinnedBinaryFailsWithAnExplanationRatherThanSkipping()
    {
        using var directory = new TemporaryDirectory();
        var missing = Path.Combine(directory.Path, "absent-caldril-run.exe");
        var error = Assert.Throws<FileNotFoundException>(() => VmRunner.LocateRunTool(missing, directory.Path));
        Assert.Contains("CALDRIL_RUN_PATH", error.Message, StringComparison.Ordinal);
        Assert.Equal(missing, error.FileName);
    }

    // spec: CMP-CONFORM-004(3)
    [Fact]
    public void FragmentRunnerUsesTheSpecifiedTenSecondDefaultBound()
    {
        var field = typeof(VmRunner).GetField("DefaultTimeout", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Assert.NotNull(field);
        Assert.Equal(TimeSpan.FromSeconds(10), Assert.IsType<TimeSpan>(field.GetValue(null)));
    }

    // spec: CMP-CONFORM-005
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(-1)]
    public void DiagnosticPrefixesDetermineOutcomesIndependentlyOfProgramExitCode(int exitCode)
    {
        Assert.Equal(VmRunOutcome.Success, VmRunner.Classify(exitCode, ""));
        Assert.Equal(VmRunOutcome.Trap, VmRunner.Classify(exitCode, "trace line\ntrap AssertFail: failed\n"));
        Assert.Equal(VmRunOutcome.Trap, VmRunner.Classify(exitCode, "vm.trap: invalid entry\n"));
        Assert.Equal(VmRunOutcome.Error, VmRunner.Classify(exitCode, "error: invalid module\n"));
    }

    [Fact]
    public void ExitCodeOneWithoutADiagnosticIsAValidProgramResult()
    {
        var outcome = VmRunner.Classify(1, string.Empty);

        Assert.Equal(VmRunOutcome.Success, outcome);
    }

    [Fact]
    public void ExplicitTrapDiagnosticIsClassifiedAsATrap()
    {
        var outcome = VmRunner.Classify(
            1,
            "trap IntegerOverflow: integer divide overflow\r\nstack:\r\n  at main pc=0x0000\r\n");

        Assert.Equal(VmRunOutcome.Trap, outcome);
    }

    [Fact]
    public void LoaderDiagnosticIsClassifiedAsAnError()
    {
        var outcome = VmRunner.Classify(1, "error: invalid module 'broken.rmod': invalid magic number\n");

        Assert.Equal(VmRunOutcome.Error, outcome);
    }

    [Fact]
    public void EnvironmentOverrideTakesPrecedenceOverRepositoryDiscovery()
    {
        using var directory = new TemporaryDirectory();
        var overridePath = Path.Combine(directory.Path, "custom-caldril-run.exe");
        File.WriteAllBytes(overridePath, []);

        var resolved = VmRunner.LocateRunTool(overridePath, directory.Path);

        Assert.Equal(Path.GetFullPath(overridePath), resolved);
    }

    // spec: CMP-CONFORM-004(1)
    // The Release tools, unless some are missing or a Debug one is newer: then a VM change was built only in Debug.
    [Fact]
    public void RepositoryDiscoveryPrefersAReleaseToolThatIsNotOlderThanTheDebugOne()
    {
        using var directory = new TemporaryDirectory();
        foreach (var marker in new[] { "components/caldril-compiler", "spec", "components/caldril-vm" })
            Directory.CreateDirectory(Path.Combine(directory.Path, marker));
        var start = Directory.CreateDirectory(Path.Combine(directory.Path, "components", "caldril-compiler", "tests", "bin")).FullName;
        string Tools(string configuration) => Path.Combine(directory.Path, "components", "caldril-vm", "out", "build",
            OperatingSystem.IsWindows() ? "windows-msvc" : "linux-gcc", configuration);
        string Tool(string configuration) => Path.Combine(Tools(configuration), Caldril.Tests.VmTools.Names[0]);
        void Build(string configuration, DateTime at, params string[] tools)
        {
            Directory.CreateDirectory(Tools(configuration));
            foreach (var path in tools.Select(tool => Path.Combine(Tools(configuration), tool)))
            {
                File.WriteAllBytes(path, []);
                File.SetLastWriteTimeUtc(path, at);
            }
        }
        var built = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Build("Debug", built, Caldril.Tests.VmTools.Names[0]);
        Assert.Equal(Tool("Debug"), VmRunner.LocateRunTool(overridePath: null, start));
        Build("Release", built.AddMinutes(1), Caldril.Tests.VmTools.Names[0]);
        Assert.Equal(Tool("Debug"), VmRunner.LocateRunTool(overridePath: null, start));
        Build("Release", built.AddMinutes(1), Caldril.Tests.VmTools.Names);
        Assert.Equal(Tool("Release"), VmRunner.LocateRunTool(overridePath: null, start));
        Build("Debug", built.AddMinutes(2), Caldril.Tests.VmTools.Names[0]);
        Assert.Equal(Tool("Debug"), VmRunner.LocateRunTool(overridePath: null, start));
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        internal TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                $"caldril-vm-runner-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
