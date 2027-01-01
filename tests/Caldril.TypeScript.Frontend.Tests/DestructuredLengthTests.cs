namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DestructuredLengthTests
{
    // spec: TypeScript profile section 4
    [Fact]
    public async Task LengthReadsUseTheEvaluatedSourceAndSkipDefaults()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let calls = 0;
            function items(): number[] { calls++; return [4, 5, 6]; }
            const { length: size = ++calls } = items();
            let n = 0;
            ({ length: n } = "abcd");
            console.log(size, n, calls);
            """, nameof(LengthReadsUseTheEvaluatedSourceAndSkipDefaults));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 4 1", run.StandardOutput.Trim());
    }

    // spec: TypeScript profile section 4
    [Theory]
    [InlineData("const { length, ...rest } = [1, 2];")]
    [InlineData("const { length, ...rest } = 'abc';")]
    public async Task DynamicNumericKeysHaveNoObjectRestLayout(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.NotEmpty(result.Diagnostics.Items);
    }
}
