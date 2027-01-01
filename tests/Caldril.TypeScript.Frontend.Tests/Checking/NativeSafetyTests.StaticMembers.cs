using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/declarationEmitClassMemberWithComputedPropertyName.ts.
    [Theory]
    [InlineData("'read' as const", "static read(): number { return 1; }", "Foo[key]()")]
    [InlineData("'count' as const", "static [key] = 1;", "Foo[key]")]
    public async Task AConstKeyReadsTheComputedStaticMember(string key, string member, string use)
    {
        var text = $"const key = {key}; class Foo {{ {member} }} export const value = {use};";
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Empty(result.CheckerErrors!);
        Assert.Equal("module", result.Outcome);
        Assert.True(result.EnteredLowering);
        var run = await Toolchain.CompileAndRunAsync(text + " console.log(value);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task LiteralStaticAccessAndComputedInstanceAccessRemainSupported()
    {
        const string text = """
            const count = "count";
            const key = Symbol();
            class Foo {
                static [count] = 1;
                static read(): number { return Foo["count"]; }
                [key](): number { return Foo.count; }
            }
            const method = Foo.read;
            const value = Foo["read"]() + Foo.read() + method() + new Foo()[key]();
            """;
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "main.ts", [], ("main.ts", text));
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Items.Select(d => d.Message)));
    }
}
