
namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class LinearSourceBoundaryTests
{
    [Theory]
    [InlineData("calls")]
    [InlineData("long-calls")]
    [InlineData("sum")]
    [InlineData("table")]
    [InlineData("ifs")]
    public async Task RealisticLinearAndNestedSourcesPass(string kind)
    {
        var source = kind switch
        {
            "calls" or "long-calls" => "export function f(x: string): string { return x" + string.Concat(Enumerable.Repeat(".slice(0)", kind == "calls" ? 64 : 500)) + "; }",
            "sum" => "export function f(x: number): number { return " + string.Join(" + ", Enumerable.Repeat("x", 200)) + "; }",
            "table" => "export function f(): number { const table = [" +
                string.Join(",", Enumerable.Range(0, 200).Select(i => $"{{key: {i}, value: {i}}}")) + "]; return table.length; }",
            _ => "export function f(x: number): number {" + string.Concat(Enumerable.Repeat("if (x > 0) {", 32)) +
                "return x;" + new string('}', 32) + "return 0;}"
        };
        var result = await Toolchain.CompileProjectAsync(null, ("boundary.ts", source));
        if (kind == "long-calls")
        {
            Assert.False(result.Succeeded);
            Assert.Contains(result.Diagnostics.Items, item => item.Code == Caldril.Diagnostics.DiagnosticCode.ParserNestingLimit);
            return;
        }
        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Items.Select(d => d.Message)));
        var library = Caldril.TypeScript.Frontend.TypeScriptLibrary.Read(result.Library!.Bytes);
        var (argument, expected) = kind switch
        {
            "calls" => ("'ok'", "ok"),
            "sum" => ("2", "400"),
            "table" => ("", "200"),
            _ => ("1", "1"),
        };
        var program = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [library],
            ("app.ts", $"import {{ f }} from '{library.Name}/boundary.ts'; console.log(f({argument}));"));
        Assert.True(program.Succeeded, TypeScriptProjects.Describe(program));
        var image = Caldril.Modules.ModuleReader.Read(Caldril.Modules.ModuleContentDigest.Serialize(program.Image!));
        var run = await Toolchain.RunImageAsync(image, nameof(RealisticLinearAndNestedSourcesPass), []);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }
}
