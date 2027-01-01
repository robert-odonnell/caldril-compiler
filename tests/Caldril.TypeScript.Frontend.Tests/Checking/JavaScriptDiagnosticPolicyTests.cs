using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JavaScriptDiagnosticPolicyTests
{
    // The JS project option has three states. A leading file pragma takes
    // precedence and a later comment in source cannot change the policy.
    [Theory]
    [InlineData(null, "", false, true)]
    [InlineData(false, "", false, false)]
    [InlineData(true, "", true, false)]
    [InlineData(null, "// @ts-check", true, false)]
    [InlineData(false, "/* header */\n/// @TS-CHECK", true, false)]
    [InlineData(true, "// @ts-nocheck", false, false)]
    [InlineData(false, "// @ts-nocheck\n// @ts-check", true, false)]
    [InlineData(true, "// @ts-check\n// @ts-nocheck", false, false)]
    [InlineData(null, "const first = true;\n// @ts-check", false, true)]
    [InlineData(null, "/* // @ts-check */", false, true)]
    [InlineData(null, "// @ts-check-other", false, true)]
    public void SpreadDiagnosticFollowsEachJavaScriptFilesPolicy(bool? checkJs, string header, bool published, bool plain)
    {
        object options = checkJs is null
            ? new { noLib = true, allowJs = true, strict = true }
            : new { noLib = true, allowJs = true, strict = true, checkJs = checkJs.Value };
        var text = header + "\nconst value = { ...42 };";
        var result = NativeProgramTests.Check(options, ("/value.js", text));
        Assert.Equal(published, HasCode(result.GetProperty("diagnostics"), "/value.js", 2698));
        Assert.Equal(plain, result.TryGetProperty("rawPlainJsDiagnostics", out var raw));
        if (plain)
            Assert.True(HasCode(raw, "/value.js", 2698));
    }

    [Fact]
    public void PlainJsRetainsBinderErrorsAndLeavesCheckedFilesAlone()
    {
        var result = NativeProgramTests.Check(new { noLib = true, strict = true, allowJs = true },
            ("/plain.js", "const a = 1; const a = 2; const b = { ...42 };"),
            ("/checked.js", "// @ts-check\nconst c = { ...42 };"),
            ("/always.ts", "const d = { ...42 };"));
        var diagnostics = result.GetProperty("diagnostics");
        Assert.True(HasCode(diagnostics, "/plain.js", 2451));
        Assert.False(HasCode(diagnostics, "/plain.js", 2698));
        Assert.True(HasCode(diagnostics, "/checked.js", 2698));
        Assert.True(HasCode(diagnostics, "/always.ts", 2698));
        var raw = result.GetProperty("rawPlainJsDiagnostics");
        Assert.True(HasCode(raw, "/plain.js", 2451));
        Assert.True(HasCode(raw, "/plain.js", 2698));
        Assert.All(raw.EnumerateArray(), row => Assert.Equal("/plain.js", row[0].GetString()));
    }

    private static bool HasCode(JsonElement rows, string path, int code) =>
        rows.EnumerateArray().Any(row => row[0].GetString() == path && row[1].GetInt32() == code);
}
