namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JsxIntrinsicSignatureTests
{
    // conformance/jsx/tsxEmitSpreadAttribute.ts. A missing JSX namespace
    // in non-strict code leaves an intrinsic signature with one parameter.
    [Theory]
    [InlineData("<div className='title' {...attrs}>text</div>")]
    [InlineData("<div {...attrs} />")]
    public void UndeclaredIntrinsicsKeepTheirPropsParameter(string expression)
    {
        var source = "declare const React: any, attrs: any; const view = " + expression + ";";
        var program = NativeProgramTests.Check(new { jsx = "react", strict = false }, ("/view.tsx", source));
        Assert.DoesNotContain(program.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/view.tsx");
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var signature = Assert.Single(facts.GetProperty("signatures").EnumerateArray());
        Assert.Equal("(props: any): any", signature[4].GetString());
    }

    [Fact]
    public void MissingIntrinsicKeepsTheElementTypeAndChecksAttributes()
    {
        const string source = """
            declare namespace JSX { type Element = string; interface IntrinsicElements {} }
            const view = <absent title={missing} />;
            """;
        var program = NativeProgramTests.Check(new { jsx = "preserve", strict = true }, ("/view.tsx", source));
        var diagnostics = program.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/view.tsx");
        Assert.Equal([2339, 2304], diagnostics.Select(row => row[1].GetInt32()));
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        var signature = Assert.Single(facts.GetProperty("signatures").EnumerateArray());
        Assert.Equal("(props: any): string", signature[4].GetString());
    }
}
