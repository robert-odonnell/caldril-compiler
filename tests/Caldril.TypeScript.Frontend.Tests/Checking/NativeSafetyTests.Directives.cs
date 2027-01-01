using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // A TypeScript error anywhere refuses the program.
    // The pinned fixtures differ in compiler options. Under the fixed Caldril
    // options, unreachable code does not consume an expected error.
    [Theory]
    [InlineData("reachabilityChecksIgnored.ts")]
    [InlineData("reachabilityChecksIgnored_promoted.ts")]
    public async Task ACommentCannotAuthorizeUnreachableCode(string path)
    {
        const string text = """
            function a() {
                throw new Error("");

                // @ts-ignore
                console.log("unreachable");
            }

            function b() {
                throw new Error("");

                // @ts-expect-error
                console.log("unreachable");
            }
            """;
        var analysis = TypeScriptCompiler.Analyze([new(path, text)]);
        Assert.False(analysis.Diagnostics.HasErrors);
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path, text } } }));
        Assert.False(result.EnteredLowering);
        Assert.Equal("rejected", result.Outcome);
        Assert.All(result.Diagnostics, d => Assert.Equal(("TS7027", "console.log(\"unreachable\");"), (d.TsCode, text[d.Start..d.End])));
        Assert.Equal(2, result.Diagnostics.Length);
    }

    [Theory]
    [InlineData("// @ts-ignore")]
    [InlineData("// @ts-nocheck\n// @ts-expect-error")]
    [InlineData("// @ts-expect-error")]
    public async Task ConsumedCommentCannotAuthorizeAnInvalidLayout(string comment)
    {
        var text = comment + "\nconst bad: number = 'no';";
        Assert.False(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.HasErrors);
        var result = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.False(result.EnteredLowering);
        Assert.Equal("rejected", result.Outcome);
        Assert.Contains(result.Diagnostics, d => d.TsCode == "TS2322");
        Assert.DoesNotContain(result.Diagnostics, d => d.TsCode == "TS2578");
    }

    // conformance/directives/ts-expect-error-nocheck.ts
    [Theory]
    [InlineData("// @ts-nocheck", false)]
    [InlineData("/* header */\n/// @TS-NOCHECK", false)]
    [InlineData("// @ts-nocheck\n// @ts-check", true)]
    [InlineData("// @ts-check\n// @ts-nocheck", false)]
    [InlineData("const first = 0;\n// @ts-nocheck", true)]
    [InlineData("/* @ts-nocheck */", true)]
    [InlineData("// @ts-nocheck-other", true)]
    public async Task OnlyAnEffectiveLeadingNoCheckDisablesUnusedExpectations(string header, bool unused)
    {
        var source = header + "\n// @ts-expect-error\nconst a = 1;";
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", source)]);
        Assert.Equal(unused, analysis.Diagnostics.Items.Any(d => d.ExternalCode == "TS2578"));
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", source));
        Assert.Equal(!unused, result.Succeeded);
        Assert.Equal(unused, result.Diagnostics.Items.Any(d => d.ExternalCode == "TS2578"));
    }
}
