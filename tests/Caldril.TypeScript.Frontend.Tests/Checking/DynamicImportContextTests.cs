namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class DynamicImportContextTests
{
    // compiler/asyncImportNestedYield and dynamicImport/importCallExpressionReturnPromiseOfAny.
    // A yield used as an import argument contributes its context to the generator's TNext.
    [Theory]
    [InlineData("function* f() { import(yield 'path'); }", "Generator<string, void, string>")]
    [InlineData("async function* f() { import((await import(yield 'foo')).default); }", "AsyncGenerator<string, void, string>")]
    [InlineData("function* f(path: string) { import(path, yield 'options'); }", "Generator<string, void, ImportCallOptions>")]
    public void ImportArgumentsContextuallyTypeTheNextInput(string source, string expected)
    {
        const string library = """
            interface Generator<Y, R, N> {}
            interface AsyncGenerator<Y, R, N> {}
            interface Promise<T> {}
            interface ImportCallOptions { with?: { type: string } }
            """;
        var result = NativeProgramTests.Check(new { noLib = true, strict = true, module = "ESNext" },
            ("/lib.d.ts", library), ("/main.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() is 1324 or 7057);
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row =>
            row[3].GetString()!.EndsWith(" => " + expected, StringComparison.Ordinal));
    }

    [Fact]
    public void UntypedArgumentAndInvalidSpecifierStillReportErrors()
    {
        const string source = "declare function use(path: any): void; function* f() { use(yield 'x'); import(123); }";
        var result = NativeProgramTests.Check(new { noLib = true, strict = true }, ("/main.ts", source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var errors = result.GetProperty("diagnostics").EnumerateArray();
        var implicitAny = Assert.Single(errors, row => row[1].GetInt32() == 7057);
        Assert.Equal("yield", source[implicitAny[2].GetInt32()..implicitAny[3].GetInt32()]);
        Assert.Contains(errors, row => row[1].GetInt32() == 7036);
    }
}
