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
    [InlineData("const src = { p: f }; const o: { p: Narrow | string } = { ...src }; console.log(o.p === f, typeof o.p === 'function' && o.p(1));")]
    [InlineData("class C { readonly cb = f; } const o: { readonly cb: Narrow } = new C(); console.log(o.cb === f, o.cb(1));")]
    [InlineData("const fs: Narrow[] = []; fs.push(...[[f]][0]); console.log(fs[0] === f, fs[0](1));")]
    [InlineData("const from = new Set([f]); const s = new Set<Narrow>(from); console.log(s.has(f), [...s][0](1));")]
    public async Task CopiedFunctionsStayTheSameFunction(string use)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Functions + "\n" + use);
        Assert.Equal(("", "true true\n"), (run.StandardError, run.StandardOutput));
    }

    [Fact]
    public async Task AConditionTakesAnObjectAndAText()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function loop(o: { x: number } | null, s: string | undefined) { let n = 0; while (o && s) { n++; s = undefined; } return n; }
            console.log(loop({ x: 1 }, "a"), loop({ x: 1 }, ""), loop(null, "a"), loop({ x: 1 }, undefined));
            """);
        Assert.Equal(("", "1 0 0 0\n"), (run.StandardError, run.StandardOutput));
    }

    [Theory]
    [InlineData("type A = { x: number, a: number }; type B = { x: string, b: number }; function set(u: A | B, v: number | string) { u.x = v; }", "Writing member 'x' through the unnarrowed union")]
    public async Task NamesTheOffendingConstruct(string source, string expected)
    {
        var diagnostics = await CompileDiagnostics.CheckAsync(source);
        var messages = string.Join("\n", diagnostics.Items.Select(d => d.Message));
        Assert.Contains(expected, messages);
        Assert.DoesNotContain("boolean | null", messages);
    }
}
