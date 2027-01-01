using System.Text.Json;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // conformance/statements/VariableStatements/usingDeclarations/awaitUsingDeclarationsInForOf.1.ts
    [Fact]
    public async Task MixedDisposalHooksAndAbsentResourcesCompile()
    {
        const string text = """
            async function main() {
                for (await using d1 of [{ async [Symbol.asyncDispose]() {} }, { [Symbol.dispose]() {} }, null, undefined]) {}
            }
            """;
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Empty(report.CheckerErrors!);
        Assert.True(report.EnteredLowering);
        Assert.Equal("module", report.Outcome);
        Assert.Empty(report.Diagnostics);
    }

    [Theory]
    [InlineData("{ async [Symbol.asyncDispose]() {} }")]
    [InlineData("{ [Symbol.dispose]() {} }")]
    public async Task CommonDisposalHooksStillCompile(string resource)
    {
        var text = $"async function main() {{ for (await using d1 of [{resource}, {resource}]) {{}} }}";
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", text));
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
    }
}
