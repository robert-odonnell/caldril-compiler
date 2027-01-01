namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ModuleExtensionGrammarTests
{
    private const string Ambiguous = "const x = <T>() => <T><any>(void 0);";

    private static (int Code, int Start, int End)[] Diagnostics(string path, string source)
    {
        var result = NativeProgramTests.Check(new { noLib = true }, (path, source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.Empty(result.GetProperty("files")[0].GetProperty("facts").GetProperty("errors").EnumerateArray());
        return result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == path)
            .Select(row => (row[1].GetInt32(), row[2].GetInt32(), row[3].GetInt32())).ToArray();
    }

    [Theory]
    [InlineData("/index.mts")]
    [InlineData("/nested/index.cts")]
    public void ExplicitModuleExtensionsRejectAmbiguousSyntaxAtEachOccurrence(string path)
    {
        var parameter = Ambiguous.IndexOf('T');
        var outer = Ambiguous.IndexOf("<T><", StringComparison.Ordinal);
        var end = Ambiguous.IndexOf(';');
        Assert.Equal([(7060, parameter, parameter + 1), (7059, outer, end), (7059, outer + 3, end)],
            Diagnostics(path, Ambiguous));
    }

    [Fact]
    public void OrdinaryTypeScriptAllowsBothForms() =>
        Assert.Empty(Diagnostics("/index.ts", Ambiguous));

    [Theory]
    [InlineData("/index.mts")]
    [InlineData("/index.cts")]
    public void ExplicitModuleExtensionsAllowUnambiguousAlternatives(string path)
    {
        Assert.Empty(Diagnostics(path, """
            const a = <T /* comment */,>(x: T) => x as T;
            const b = <T extends unknown>(x: T) => x;
            const c = <T, U>(x: T, y: U) => y;
            """));
    }
}
