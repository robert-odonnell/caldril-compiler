using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // compiler/arrayConcat3.ts. Both array slots name the same stored
    // declaration. Its constraint refers to the alias's type parameter.
    [Fact]
    public async Task StoredAliasConstraintCompiles()
    {
        const string text = """
            type Fn<T extends object> = <U extends T>(subj: U) => U;
            function doStuff<T extends object, T1 extends T>(a: Array<Fn<T>>, b: Array<Fn<T1>>) {
                b.concat(a);
            }
            """;
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Empty(result.CheckerErrors!);
        Assert.Equal("module", result.Outcome);
        Assert.Empty(result.Diagnostics);
        Assert.True(result.EnteredLowering);
    }

    [Theory]
    [InlineData("(<A,B,C,D,E,F,G,H,I,J,K,L,M,N,O,P,Q>(x: A) => A)[]")]
    public async Task NestedSlotsCanStoreSignaturesWithSeventeenTypeParameters(string slot)
    {
        var text = $"function consume(value: {slot}) {{}}";
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Empty(result.CheckerErrors!);
        Assert.Equal("module", result.Outcome);
        Assert.Empty(result.Diagnostics);
        Assert.True(result.EnteredLowering);
    }

    [Fact]
    public async Task RepresentableStoredSignatureAndUnusedAliasRemainSupported()
    {
        const string text = """
            type Unused<T extends object> = <U extends T>(x: U) => U;
            type Fn = <U extends object>(x: U) => U;
            function consume(values: Fn[], callbacks: { run: <A>(x: A) => void }) {}
            """;
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", text));
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Items.Select(d => d.Message)));
    }
}
