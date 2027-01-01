namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/asyncDestructuringArgumentsProperty.ts. TypeScript accepts
    // awaiting plain values. The result can be destructured after suspension.
    [Theory]
    [InlineData("{ arguments: args }", "{ arguments: 42 }")]
    [InlineData("[args]", "[42]")]
    [InlineData("args", "42")]
    public async Task AwaitOfAPlainValueAllowsDestructuring(string binding, string value)
    {
        var text = $"async function f() {{ const {binding} = await {value}; return args; }}";
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", text));
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items));
    }

    [Fact]
    public async Task AwaitOfAPromiseStillAllowsDestructuring()
    {
        const string text = """
            interface Result { arguments: number }
            async function f(p: Promise<Result>) {
                const { arguments: args } = await p;
                return args;
            }
            """;
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", text));
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items));
    }
}
