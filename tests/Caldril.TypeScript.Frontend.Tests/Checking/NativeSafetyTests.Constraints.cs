using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/deepIndexedAccessChainConstraintCheckOrder.ts. The later
    // upstream fix #65555 preserves the finite constraint, not arbitrary
    // properties on its result. Missing members still block compilation.
    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    public async Task DeepFiniteConstraintsStillRejectUnknownMembers(int depth)
    {
        var chain = string.Concat(Enumerable.Repeat("[\"a\"]", depth));
        var text = $$"""
            interface Box { a: Box; b: string }
            const f: typeof victim = <U extends Box>(x: U, y: { b: string }) => x.b;
            function victim<T extends Box>(x: T, y: T{{chain}}): string { return x.invalid + y.invalid; }
            """;
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.False(result.EnteredLowering);
        var sites = new[] { text.IndexOf("invalid", StringComparison.Ordinal), text.LastIndexOf("invalid", StringComparison.Ordinal) };
        Assert.Equal(sites, result.CheckerErrors!.Where(e => (int)e[1] == 2339).Select(e => (int)e[2]));
        var valid = text.Replace(".invalid", ".b", StringComparison.Ordinal);
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", valid)]).Diagnostics.Items);
    }
}
