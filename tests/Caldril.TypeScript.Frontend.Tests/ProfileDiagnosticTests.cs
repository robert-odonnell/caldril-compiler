namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ProfileDiagnosticTests
{
    [Theory]
    [InlineData("JsonValue", "type JsonValue = number; const x: JsonValue = 1; console.log(x);")]
    [InlineData("Promise", "type Promise = number;")]
    public async Task ModuleAliasesAreLocalAndOnlyScriptDeclarationsCollideWithTheLibrary(string name, string source)
    {
        // Under forced modules a local type alias can shadow a global.
        // A script declares that same alias in the global scope.
        var result = await Toolchain.CompileAsync(source);
        Assert.True(result.Succeeded);
        var file = new TypeScriptSourceFile("main.ts", source);
        Assert.Empty(TypeScriptCompiler.Analyze([file]).Diagnostics.Items);
        var script = TypeScriptCompiler.Analyze([file], AnalysisFixtures.Scripts);
        var diagnostic = Assert.Single(script.Diagnostics.Items);
        Assert.True(diagnostic.IsError);
        Assert.Equal("TS2300", diagnostic.ExternalCode);
        Assert.Equal($"Duplicate identifier '{name}'.", diagnostic.Message);
        Assert.Equal(1, diagnostic.Span.Source.Value);
        Assert.Equal(5, diagnostic.Span.Start);
        Assert.Equal(name.Length, diagnostic.Span.Length);
    }

    private const string Functions = """
        type Narrow = (x: number) => boolean;
        const f = (x: number | string): boolean => typeof x === 'number';
        """;

    [Theory]
    [InlineData("const src = { p: f }; const o: { p: Narrow | string } = { ...src };")]
    [InlineData("class C { readonly cb = f; } const o: { readonly cb: Narrow } = new C();")]
    [InlineData("const fs: Narrow[] = []; fs.push(...[[f]][0]);")]
    [InlineData("const from = new Set([f]); const s = new Set<Narrow>(from);")]
    public async Task CopiedFunctionsNameTheConversion(string use)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(Functions + "\n" + use);
        Assert.True(diagnostics.HasErrors);
        var message = Assert.Single(diagnostics.Items.Where(d => d.IsError)).Message;
        Assert.Contains("(x) => f(x)", message);
        Assert.Contains("only through a conversion", message);
        Assert.Contains("not converted here", message);
        Assert.DoesNotContain("Copy the elements", message);
    }

    [Theory]
    [InlineData("type A = { x: number, a: number }; type B = { x: string, b: number }; function set(u: A | B, v: number | string) { u.x = v; }", "Writing member 'x' through the unnarrowed union")]
    [InlineData("function loop(o: { x: number } | null, s: string | undefined) { while (o && s) {} }", "A value of type 'string | undefined' is not a condition")]
    public async Task NamesTheOffendingConstruct(string source, string expected)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        var messages = string.Join("\n", diagnostics.Items.Select(d => d.Message));
        Assert.Contains(expected, messages);
        Assert.DoesNotContain("boolean | null", messages);
    }
}
