using Caldril.Hosting;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// The seed that a host gives with the run: the .NET host's SeedRandom and caldril-run's --seed.
public sealed class RandomSeedTests
{
    // spec: TS-TEXT-009(3)
    [Fact]
    public async Task ASeedGivesTheSameNumbersInEveryHost()
    {
        using var first = await LoadAsync("throw new Error(String(Math.random()));");
        first.SeedRandom(7);
        first.SeedRandom(1);   // the second replaces the first
        var exit = first.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Contains("0.7029218331588505", exit.Report, StringComparison.Ordinal);
        using var other = await LoadAsync("throw new Error(String(Math.random()));");
        other.SeedRandom(ulong.MaxValue);
        Assert.DoesNotContain("0.7029218331588505", other.Run(RillRunLimits.Default, TestContext.Current.CancellationToken).Report, StringComparison.Ordinal);
    }

    // spec: TS-TEXT-009(4)
    [Fact]
    public async Task ARunWithoutASeedTrapsAtTheFirstNumber()
    {
        using var machine = await LoadAsync("const read = Math.random; read();");
        var exit = machine.Run(RillRunLimits.Default, TestContext.Current.CancellationToken);
        Assert.Equal(RillExitStatus.Trapped, exit.Status);
        Assert.Equal("GrantMissing", exit.TrapName);
        Assert.Contains("SeedRandom", exit.Message, StringComparison.Ordinal);
    }

    // spec: TS-TEXT-009(3)
    [Fact]
    public async Task TheCommandLineDrawsAFreshSeedForEachRun()
    {
        var module = await ModuleAsync("console.log(Math.random());");
        var path = Path.Combine(TestDirectories.Shared("random"), "fresh.rmod");
        await File.WriteAllBytesAsync(path, module, TestContext.Current.CancellationToken);
        async Task<string> Run(params string[] seed)
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Toolchain.LocateRunTool()!, [path, "--allow", "all", .. seed]) { RedirectStandardOutput = true })!;
            var text = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            return text.Trim();
        }
        Assert.Equal("0.7029218331588505", await Run("--seed", "1"));
        var (one, two) = (await Run(), await Run());
        Assert.NotEqual("", one);
        Assert.NotEqual(one, two);
    }

    private static async Task<byte[]> ModuleAsync(string source)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [], ("app.ts", source));
        Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
        return ModuleContentDigest.Serialize(compiled.Image!);
    }

    private static async Task<RillMachine> LoadAsync(string source)
    {
        var module = await ModuleAsync(source);
        RillRuntime.UseLibraryDirectory(Path.GetDirectoryName(Toolchain.LocateRunTool())!);
        var machine = RillMachine.Create();
        machine.LoadModule(module);
        machine.SelectEntry();
        return machine;
    }
}
