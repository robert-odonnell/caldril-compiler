namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CircularTypeArgumentTests
{
    // CMP-HIL-001. A TypeScript error anywhere refuses the
    // program, including an error in an unused or function-local type alias.
    private static async Task AssertRefusedAsync(string text, params (string Code, string Source)[] expected)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        Assert.Equal(expected, analysis.Diagnostics.Items
            .Where(d => d.ExternalCode is "TS4109" or "TS4110")
            .Select(d => (d.ExternalCode!, text[d.Span.Start..d.Span.End])));

        var compilation = await Toolchain.CompileProjectAsync(source.Path, (source.Path, source.Text));
        Assert.Null(compilation.Image);
        Assert.Equal(expected, compilation.Diagnostics.Items
            .Where(d => d.ExternalCode is "TS4109" or "TS4110")
            .Select(d => (d.ExternalCode!, text[d.Span.Start..d.Span.End])));
    }

    [Fact]
    public async Task CircularTypeArgumentsLocalAndOuterNoCrash1()
    {
        // compiler/circularTypeArgumentsLocalAndOuterNoCrash1.ts
        await AssertRefusedAsync("""
            function f<_T, _S>() {
              interface NumArray<T extends number> extends Array<T> {}
              type X = NumArray<X extends {} ? number : number>;
            }
            """, ("TS4109", "NumArray<X extends {} ? number : number>"));
    }

    [Fact]
    public async Task CircularlyReferentialInterfaceAccessNoCrash()
    {
        // compiler/circularlyReferentialInterfaceAccessNoCrash.ts
        await AssertRefusedAsync("""
            type Mxs = Mx<'list', Mxs['p1']>;

            interface Mx<T, K> {
              p1: T;
              p2: K;
            }

            type ArrElem = ['list', ArrElem[number][0]][];

            type TupleElem = [['list', TupleElem[0][0]]];
            """,
            ("TS4109", "Mx<'list', Mxs['p1']>"),
            ("TS4110", "['list', ArrElem[number][0]]"),
            ("TS4110", "['list', TupleElem[0][0]]"));
    }

    [Fact]
    public Task CircularTupleAlonePreventsEmission() =>
        AssertRefusedAsync("type T = [['list', T[0][0]]];", ("TS4110", "['list', T[0][0]]"));

    [Fact]
    public void RecursiveReferencesWithoutAnImmediateLookupRemainValid()
    {
        const string text = """
            interface Box<T> { value: T }
            type Link = Box<Link>;
            type Tree = [string, Tree[]];
            """;
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
    }
}
