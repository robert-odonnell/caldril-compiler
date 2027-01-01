namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NodeCoreDiagnosticTests
{
    private static readonly string[] Wildcard = ["*"];

    [Theory]
    [InlineData("fs", 2591)]
    [InlineData("node:fs/promises", 2591)]
    [InlineData("node:test", 2591)]
    [InlineData("test", 2307)]
    [InlineData("node:missing", 2307)]
    [InlineData("node:node:fs", 2307)]
    [InlineData("fs/subpath", 2307)]
    [InlineData("./fs", 2307)]
    public async Task OnlyAnExactBuiltinNameGetsNodeAdvice(string name, int code)
    {
        var text = $"type T = typeof import('{name}');";
        var source = new TypeScriptSourceFile("main.ts", text);
        var error = Assert.Single(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        Assert.Equal($"TS{code}", error.ExternalCode);
        Assert.Equal($"'{name}'", text[error.Span.Start..error.Span.End]);

        // Profile §1 rule 4. An erased import must resolve before profile checking.
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == error.ExternalCode && d.Span == error.Span);
    }

    [Fact]
    public async Task ProjectAndCheckerAgreeOnAnUnlinkedNodeModule()
    {
        var source = new TypeScriptSourceFile("main.ts", "import { readFile } from 'node:fs';");
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Equal("TS2591", Assert.Single(result.Diagnostics.Items, d => d.ExternalCode is not null).ExternalCode);
    }

    [Fact]
    public void WildcardTypesChangeTheAdviceForMissingGlobalsAndImports()
    {
        const string text = "type T = typeof import('path'); require('x'); process; $; describe; Bun; import 'node:fs';";
        var result = NativeProgramTests.Check(new { noLib = true, types = Wildcard }, ("/main.ts", text));
        Assert.Equal([2580, 2580, 2580, 2581, 2582, 2867, 2882],
            result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts")
                .Select(row => row[1].GetInt32()));
    }

    [Fact]
    public void SuppliedModuleDeclarationsStillResolve()
    {
        var result = NativeProgramTests.Check(new { noLib = true },
            ("/ambient.d.ts", "declare module 'node:fs' { export const ok: true; }"),
            ("/main.ts", "type T = typeof import('node:fs').ok;"));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
    }
}
