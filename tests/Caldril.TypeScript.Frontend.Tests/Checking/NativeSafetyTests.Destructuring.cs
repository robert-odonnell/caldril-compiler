using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/destructuringInVariableDeclarations{1,2,5,6,7,8}.ts.
    // spec: CMP-HIL-006(1). A binding that takes a method loses its receiver.
    [Theory]
    [InlineData("export let { toString } = 1; { let { toFixed } = 1; }", "toString", "toFixed")]
    [InlineData("let { toString } = 1; { let { toFixed } = 1; } export {};", "toString", "toFixed")]
    [InlineData("const { toString: format } = 1n; const {} = false;", "toString: format")]
    public async Task PrimitiveObjectBindingsStopBeforeLowering(string text, params string[] members)
    {
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Empty(result.CheckerErrors!);
        Assert.Equal("refused", result.Outcome);
        Assert.False(result.EnteredLowering);
        Assert.Equal(members, result.Diagnostics.Select(d => text[d.Start..d.End]));
        Assert.All(result.Diagnostics, d =>
        {
            Assert.Equal("OutOfProfile", d.Refusal);
            Assert.Equal("Taking a method that uses `this` off its receiver is not in Caldril at level 4. Call it on its receiver inside an arrow function.", d.Message);
        });
    }

    [Fact]
    public async Task NamedSlotsAndLengthBindingsRemainSupported()
    {
        const string text = """
            const { toFixed } = { toFixed: 2 };
            const { length: chars } = "text";
            const values = [1, 2, 3];
            const { length: count } = values;
            const rounded = toFixed.toFixed(count + chars);
            """;
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", text));
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Items.Select(d => d.Message)));
    }
}
