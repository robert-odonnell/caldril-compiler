namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class RenamedParameterTests
{
    // compiler/renamingDestructuredPropertyInFunctionType.ts and its constructor variants.
    [Theory]
    [InlineData("type F = ({ x: n }: { x: number }) => void;")]
    [InlineData("type F = new ({ x: n }: { x: number }) => object;")]
    [InlineData("interface F { method({ outer: { x: n } }: { outer: { x: number } }): void }")]
    [InlineData("declare function f({ x: n }: { x: number }): void;")]
    public async Task SignatureRenamesMustBeUsedEvenWithoutUnusedChecks(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var diagnostic = Assert.Single(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        Assert.Equal("TS2842", diagnostic.ExternalCode);
        Assert.Equal("n", text[diagnostic.Span.Start..diagnostic.Span.End]);
        Assert.Contains("'n' is an unused renaming of 'x'", diagnostic.Message, StringComparison.Ordinal);

        // Profile §1, rule 4. Even errors in unused declarations must block emission.
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2842");
    }

    [Theory]
    [InlineData("type F = ({ x: n }: { x: number }) => typeof n;")]
    [InlineData("type F = ({ x }: { x: number }) => void;")]
    [InlineData("function f({ x: n }: { x: number }) {}")]
    [InlineData("const f = ({ x: n }: { x: number }) => 1;")]
    public void UsedAliasesAndImplementationParametersAreLegal(string text) =>
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);

    [Fact]
    public void RenameChecksAreScopedToTheSourceFile()
    {
        const string text = "export type F = ({ x: n }: { x: number }) => void;";
        var result = NativeProgramTests.Check(new { noLib = true }, ("/lib.d.ts", text), ("/a.ts", text));
        var report = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 2842);
        Assert.Equal("/a.ts", report[0].GetString());
    }

    [Fact]
    public void ReturnTypeCanReferenceOneRenameOfMany()
    {
        const string text = "type F = ({ a: string, b: number }) => typeof number;";
        var result = NativeProgramTests.Check(new { noLib = true }, ("/a.ts", text));
        var report = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 2842);
        Assert.Equal("string", text[report[2].GetInt32()..report[3].GetInt32()]);
    }
}
