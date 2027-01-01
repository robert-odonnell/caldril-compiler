namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ArrayAliasWriteTests
{
    [Fact]
    public async Task AnAliasWritesTheSameArray()
    {
        const string source = """
            const x = [];
            x.push(5);
            const y = x;
            x.push(7);
            y.push(6);
            console.log(y === x, x.join(","));
            """;
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true 5,7,6\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("let y = x; x.push(7); y.push(6);")]
    [InlineData("let y = x; x.push(7); y[0] = 6;", 3)]
    [InlineData("x.push('s'); let y = x; y.push('s');")]
    public async Task LegalWritesCompileWithFixedArrayStorage(string writes, int level = 4)
    {
        var source = new TypeScriptSourceFile("main.ts", $"function f() {{ let x=[]; x.push(5); {writes} }} f();");
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        var result = await Toolchain.CompileAtLevelAsync(level == 3 ? Toolchain.Level3.Value : Toolchain.Level4.Value, source.Text);
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }

    [Theory]
    // spec: CMP-HIL-006(13). Shadowing y later leaves the original alias with the narrower type.
    [InlineData("let y = x; x.push('s'); { const y = ['a']; y.push('s'); }")]
    [InlineData("let y = x; x.push('s'); y.push(6);")]
    [InlineData("let y = x; x.push('s'); y[0] = 6;")]
    public async Task AnAliasThatLeavesOutAnElementIsRefused(string writes)
    {
        var result = await Toolchain.CompileAsync($"function f() {{ let x=[]; x.push(5); {writes} }} f();");
        Assert.Contains(result.Diagnostics.Items, static item => item.Rule == "untyped-array-read");
    }
}
