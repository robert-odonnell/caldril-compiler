using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // A resource restriction cannot substitute
    // for the checker's grammar or protocol diagnostic. The ranges come
    // from the pinned TypeScript program under the compile settings.
    [Theory]
    [InlineData("using {x} = {x: 1};", 1492, "{x}")]
    [InlineData("for (using x in {}) {}", 1493, "using x")]
    [InlineData("for (await using x in {}) {}", 1494, "await using x")]
    [InlineData("export using x = null;", 1491, "export")]
    [InlineData("declare await using x: null;", 1495, "declare")]
    [InlineData("declare namespace N { using x: null; }", 1545, "using x: null")]
    [InlineData("declare namespace N { await using x: null; }", 1546, "await using x: null")]
    [InlineData("switch (1) { case 1: using x = null; }", 1547, "using x = null")]
    [InlineData("switch (1) { default: await using x = null; }", 1548, "await using x = null")]
    [InlineData("function f() { await using x = null; }", 2852, "await")]
    [InlineData("class A { static { await using x = null; } }", 18054, "await using x = null")]
    [InlineData("using x: null;", 1155, "x")]
    [InlineData("using x = false;", 2850, "false")]
    [InlineData("await using x = 1;", 2851, "1")]
    [InlineData("using x = { async [Symbol.asyncDispose]() {} };", 2741, "{ async [Symbol.asyncDispose]() {} }")]
    [InlineData("using x = { [Symbol.dispose](arg: number) {} };", 2850, "{ [Symbol.dispose](arg: number) {} }")]
    public async Task ResourceErrorsOriginateInTheChecker(string text, int code, string span)
    {
        const string path = "main.ts";
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path, text } } }));
        Assert.False(report.EnteredLowering);
        Assert.True(report.Outcome is "rejected" or "refused");
        var start = text.IndexOf(span, StringComparison.Ordinal);
        Assert.Equal(new object[] { path, code, start, start + span.Length }, Assert.Single(report.CheckerErrors!));
        Assert.Equal(new object[] { path, code, start, start + span.Length }, Assert.Single(report.BeforeProfileErrors!));
        // for...in and ambient namespaces have independent profile restrictions.
        if (code is not (1493 or 1494 or 1545 or 1546))
            Assert.Equal($"TS{code}", Assert.Single(report.Diagnostics).TsCode);
    }

    [Fact]
    public async Task ProgramTopLevelCanAwaitDisposalWithoutAnExplicitExport()
    {
        const string text = "await using x = null;";
        var report = await CompileAsync(JsonSerializer.Serialize(new { files = new[] { new { path = "main.ts", text } } }));
        Assert.Empty(report.CheckerErrors!);
        Assert.Empty(report.BeforeProfileErrors!);
    }
}
