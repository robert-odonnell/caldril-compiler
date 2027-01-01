using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class StaticBlockFlowTests
{
    [Theory]
    [InlineData("static x: number; static { this.x = 1; }", "x")]
    [InlineData("static #x: number; static { this.#x = 1; }", "#x")]
    [InlineData("static x; static { this.x = 1; }", "x")]
    [InlineData("static x: number; static { if (flag) this.x = 1; else this.x = 2; }", "x")]
    [InlineData("static x: number; static {} static { this.x = 1; }", "x")]
    [InlineData("static x: number; static { this.x = 1; } static {}", "x")]
    public void EarlierStaticBlockInitializesTheFieldBeforeItsRead(string members, string field)
    {
        var text = $"declare const flag: boolean; class C {{ {members} static cached = this.{field}; }}";
        var analysis = TypeScriptCompiler.Analyze([new("c.ts", text)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal("number", analysis.TypeAt("c.ts", text.IndexOf("cached", StringComparison.Ordinal))?.Display);
    }

    [Theory]
    [InlineData("static cached = this.x; static { this.x = 1; }")]
    [InlineData("static { if (flag) this.x = 1; } static cached = this.x;")]
    [InlineData("static {} static cached = this.x;")]
    public void LaterOrIncompleteAssignmentStillReportsUseBeforeInitialization(string members)
    {
        var text = $"declare const flag: boolean; class C {{ static x: number; {members} }}";
        var analysis = TypeScriptCompiler.Analyze([new("c.ts", text)]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2729", error.ExternalCode);
        Assert.Equal(text.IndexOf("cached = this.x", StringComparison.Ordinal) + "cached = this.".Length, error.Span.Start);
    }

    [Fact]
    public async Task StaticBlockInitializesTheFieldBeforeTheNextRead()
    {
        const string text = "class C { static x: number; static { this.x = 1; } static cached = this.x; }";
        var run = await Toolchain.CompileAndRunAsync(text + " console.log(C.cached);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }
}
