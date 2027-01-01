namespace Caldril.TypeScript.Frontend.Tests;

public sealed class IntersectionConversionTests
{
    private const string Terms = """
        type Term = { readonly kind: "binary"; value: number } | { readonly kind: "other" };
        type Binary = Term & { kind: "binary" };
        """;

    [Fact]
    public async Task NarrowedMemberEntersIntersectionAndKeepsWritableFields()
    {
        var run = await Toolchain.CompileAndRunAsync(Terms + """

            function increment(term: Binary): void { term.value++; }
            function visit(term: Term): void {
              if (term.kind === "binary") {
                increment(term);
                console.log(`${term.kind} ${term.value}`);
              }
            }
            visit({kind: "binary", value: 4});
            """, nameof(NarrowedMemberEntersIntersectionAndKeepsWritableFields));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("binary 5\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("term.kind")]
    [InlineData("term['kind']")]
    public async Task RestatingAReadonlyDiscriminantCannotPermitAWrite(string target)
    {
        var compilation = await Toolchain.CompileAsync(Terms + $"\nfunction change(term: Binary): void {{ {target} = 'binary'; }}");
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("intersection-readonly-write", error.Rule);
        Assert.Equal("Writing 'kind', which is readonly in one of the intersected types is not in Caldril at level 4. " +
            "Make a writable copy before changing this member.", error.Message);
    }
}
