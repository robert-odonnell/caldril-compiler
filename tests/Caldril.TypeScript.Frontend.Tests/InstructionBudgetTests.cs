using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class InstructionBudgetTests
{
    [Theory]
    [InlineData("TypeMismatch", "NullDeref")]
    [InlineData("NullDeref", "TypeMismatch")]
    public void TheRuntimeGuardRequiresTheExpectedTrap(string actual, string other)
    {
        var run = new ToolRun(1, "partial output", $"trap {actual}: failed check\nstack:\n");
        Assert.Throws<Xunit.Sdk.FalseException>(() => run.AssertExpectedTrap(null));
        Assert.Throws<Xunit.Sdk.StartsWithException>(() => run.AssertExpectedTrap(other));
        run.AssertExpectedTrap(actual);
    }

    // spec: VM-DIAG-014(1), VM-DIAG-014(2), VM-DIAG-014(3)
    [Theory]
    [InlineData("console.log(42);", 0)]
    [InlineData("const a = [42]; console.log(a[2]);", 1, 3)]
    public async Task TheLastInstructionMayReturnOrTrap(string source, int exit, int level = 4)
    {
        var compilation = await Toolchain.CompileAtLevelAsync(level == 4 ? Toolchain.Level4.Value : Toolchain.Level3.Value, source);
        Assert.True(compilation.Succeeded);
        using var directory = TestDirectories.Create("instruction-budget");
        var module = Path.Combine(directory.FullName, "program.rmod");
        await File.WriteAllBytesAsync(module, ModuleContentDigest.Serialize(compilation.Image!));
        string[] arguments = ["--module-path", Path.GetDirectoryName((await Toolchain.RuntimeLibraryBuild.Value).Path)!, "--allow", "console"];
        var runTool = Toolchain.LocateRunTool();
        var trace = Path.Combine(Path.GetDirectoryName(runTool)!, "caldril-trace" + Path.GetExtension(runTool));
        var traced = await Toolchain.RunAsync(trace, module, arguments);
        Assert.Equal(exit, traced.ExitCode);
        var boundaries = traced.StandardError.Split('\n').TakeWhile(line => !line.StartsWith("trap ", StringComparison.Ordinal))
            .Count(line => line.Contains(" pc=0x", StringComparison.Ordinal));
        Assert.True(boundaries > 0);

        // The count is in charged units (VM-DIAG-014(2)): one for each
        // boundary the trace shows, and more for an intrinsic's or a string constant's work.
        var counted = await Toolchain.RunVmAsync(module, arguments, ProgramCorpusTests.InstructionBudget, report: true);
        var count = counted.Instructions;
        Assert.True(count > boundaries, $"{count} units for {boundaries} boundaries");
        var exact = await Toolchain.RunVmAsync(module, arguments, count, report: true);
        Assert.Equal(exit, exact.ExitCode);
        Assert.Equal(count, exact.Instructions);
        Assert.Equal(traced.StandardOutput, exact.StandardOutput);
        if (exit == 0)
        {
            Assert.Equal("42", exact.StandardOutput.TrimEnd());
            Assert.Empty(exact.StandardError);
        }
        else
            Assert.StartsWith("trap ", exact.StandardError, StringComparison.Ordinal);

        // One unit short stops at the last boundary when the last instruction costs one
        // unit, as a return does; a run that ends at a charge larger than that would end
        // with its own status instead, since a step that starts at it runs it.
        foreach (var limit in new[] { 0, count - 1 })
        {
            var stopped = await Toolchain.RunVmAsync(module, arguments, limit, report: true);
            Assert.Equal(Toolchain.BudgetExitCode, stopped.ExitCode);
            Assert.Equal(FormattableString.Invariant($"instruction budget {limit} exhausted at {limit}") + "\n", stopped.StandardError);
            // A corpus records the budget alone, not where the charge overdrew it (VM-DIAG-014(3)).
            Assert.Equal(FormattableString.Invariant($"budget: instruction budget {limit} exhausted"), ProgramCorpusTests.Compare(
                "expected output", stopped.StandardOutput, stopped, limit));
            if (limit == 0)
                Assert.Empty(stopped.StandardOutput);
        }
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("2x")]
    [InlineData("18446744073709551616")]
    public async Task MalformedBudgetIsAUsageError(string value)
    {
        var run = await Toolchain.RunAsync(Toolchain.LocateRunTool(), Path.Combine(TestDirectories.Root, "unused.rmod"),
            "--max-instructions", value);
        Assert.Equal(2, run.ExitCode);
        Assert.Contains($"invalid value for --max-instructions: {value}", run.StandardError, StringComparison.Ordinal);
    }
}
