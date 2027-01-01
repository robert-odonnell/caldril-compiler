namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ParameterScopeTests
{
    // The target can force the whole parameter list into the body scope.
    // In that scope the reference to x must diagnose the later var, even
    // when only another parameter requires a temporary.
    [Theory]
    [InlineData("p = a?.b", "ES2019", null, true)]
    [InlineData("p = a?.b", "ES2020", null, false)]
    [InlineData("p = a ?? 1", "ES2019", null, true)]
    [InlineData("p = a ?? 1", "ES2020", null, false)]
    [InlineData("{ p, ...rest } = a", "ES2016", null, true)]
    [InlineData("{ p, ...rest } = a", "ES2017", null, false)]
    [InlineData("p = class { static s = 1 }", "ES2021", true, true)]
    [InlineData("p = class { static s = 1 }", "ES2022", null, false)]
    [InlineData("p = class { static s = 1 }", "ESNext", false, true)]
    [InlineData("p = () => a?.b", "ES2019", null, false)]
    [InlineData("p = class { s = a?.b }", "ES2019", null, false)]
    public void ParameterLookupUsesTheTargetAndClassFieldMode(string first, string target, bool? useDefineForClassFields, bool captured)
    {
        var source = $"declare const a: any; const x = 1; function f({first}, y = x) {{ var x; }}";
        var result = NativeProgramTests.Check(new { target, useDefineForClassFields, strict = false }, ("/main.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts");
        if (!captured)
        {
            Assert.Empty(errors);
            return;
        }
        var error = Assert.Single(errors);
        Assert.Equal(2373, error[1].GetInt32());
        var start = source.IndexOf("y = x", StringComparison.Ordinal) + 4;
        Assert.Equal(start, error[2].GetInt32());
        Assert.Equal(start + 1, error[3].GetInt32());
    }
}
