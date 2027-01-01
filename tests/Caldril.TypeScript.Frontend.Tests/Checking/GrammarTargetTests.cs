namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class GrammarTargetTests
{
    private static string[] Spans(string path, string text, object options, int code)
    {
        var report = NativeProgramTests.Check(options, (path, text));
        Assert.Empty(report.GetProperty("syntax").EnumerateArray());
        return report.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == path && row[1].GetInt32() == code)
            .Select(row => text[row[2].GetInt32()..row[3].GetInt32()]).ToArray();
    }

    [Theory]
    [InlineData("type T<X extends -false> = X;", "-")]
    [InlineData("function f<T extends ++x>() {}", "++")]
    [InlineData("type T<X extends ~x = number> = X;", "~")]
    [InlineData("type T<X extends +1> = X;", "+")]
    public void UnaryExpressionConstraintPreservesTheClosingAngle(string source, string token)
    {
        Assert.Equal(token, Assert.Single(Spans("/a.ts", source, new { noLib = true }, 1110)));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("-1n")]
    [InlineData("-0xFF | -42")]
    [InlineData("- /* sign */ 2n")]
    public void NegativeLiteralConstraintIsAType(string constraint)
    {
        var source = $"type T<X extends {constraint}> = X; type S = T<true>;";
        var options = new { noLib = true };
        Assert.Empty(Spans("/a.ts", source, options, 1110));
        Assert.Equal("true", Assert.Single(Spans("/a.ts", source, options, 2344)));
    }

    [Theory]
    [InlineData("es2019", true)]
    [InlineData("es2020", false)]
    public void BigIntTargetCheckExemptsAmbientAndLiteralTypes(string target, bool rejected)
    {
        const string source = "declare const a = 1n; type T = 2n | -3n; const b = 4n;";
        var spans = Spans("/a.ts", source, new { noLib = true, target }, 2737);
        if (rejected)
            Assert.Equal("4n", Assert.Single(spans));
        else
            Assert.Empty(spans);
    }

    [Theory]
    [InlineData("es2015", true)]
    [InlineData("es2020", true)]
    [InlineData("es2022", false)]
    [InlineData("esnext", false)]
    public void StringExportNamesDependOnModuleAndFileKind(string module, bool rejected)
    {
        var options = new { noLib = true, module };
        const string source = "const x = 1; export { x as \"x-y\" };";
        var spans = Spans("/a.ts", source, options, 18057);
        if (rejected)
            Assert.Equal("\"x-y\"", Assert.Single(spans));
        else
            Assert.Empty(spans);
        Assert.Empty(Spans("/a.d.ts", "declare " + source, options, 18057));
    }

    [Fact]
    public void ReactRejectsComponentNamespacesOnly()
    {
        const string source = "const a = <Ns:tag />; const b = <svg:path />;";
        Assert.Equal("Ns:tag", Assert.Single(Spans("/a.tsx", source, new { noLib = true, jsx = "react" }, 2639)));
        Assert.Empty(Spans("/a.tsx", source, new { noLib = true, jsx = "preserve" }, 2639));
    }

    [Fact]
    public void MissingPrivateNameHasADedicatedPlainJsDiagnostic()
    {
        const string source = "class A { #a; m() { this.#a; this.#b; } }";
        var options = new { noLib = true, allowJs = true };
        Assert.Equal("#b", Assert.Single(Spans("/a.js", source, options, 1111)));
        Assert.Empty(Spans("/a.js", "// @ts-check\n" + source, options, 1111));
    }

    [Theory]
    [InlineData("function f() { import 'x'; }", 1473, "import")]
    [InlineData("function f() { export {}; }", 1474, "export")]
    public void JavaScriptModuleContextErrorsOmitNamespaces(string text, int code, string keyword)
    {
        var options = new { noLib = true, allowJs = true, checkJs = true };
        Assert.Equal(keyword, Assert.Single(Spans("/a.js", text, options, code)));
        Assert.Empty(Spans("/a.ts", text, options, code));
    }

    [Theory]
    [InlineData("export const x = 1;", true)]
    [InlineData("export namespace X { export const x = 1; }", true)]
    [InlineData("export namespace X { export type T = string; }", false)]
    [InlineData("export interface I {}", false)]
    [InlineData("export declare const x: number;", false)]
    public void VerbatimCommonJsRejectsOnlyTopLevelValueExports(string text, bool rejected)
    {
        var options = new { noLib = true, module = "commonjs", verbatimModuleSyntax = true };
        var spans = Spans("/a.ts", text, options, 1287);
        if (rejected)
            Assert.Equal("export", Assert.Single(spans));
        else
            Assert.Empty(spans);
    }
}
