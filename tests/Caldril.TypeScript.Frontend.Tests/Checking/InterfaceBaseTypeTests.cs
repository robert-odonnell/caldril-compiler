namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class InterfaceBaseTypeTests
{
    // compiler/inheritFromGenericTypeParameter.ts and
    // conformance/interfaces/interfaceDeclarations/interfaceExtendsObjectIntersectionErrors.ts.
    // An invalid base must stop compilation even on an unused interface.
    [Theory]
    [InlineData("interface I<T> extends T { }", 23, "T")]
    [InlineData("interface I31<T> extends T { x: string }", 25, "T")]
    [InlineData("interface I2<T, U> extends U { }", 27, "U")]
    [InlineData("interface Unconstrained<T> extends T {}", 35, "T")]
    [InlineData("interface I<T, U> extends U { }", 26, "U")]
    [InlineData("interface I<T extends string> extends T {}", 38, "T")]
    [InlineData("type U = { a: number } | { b: string }; interface I extends U { x: string }", 60, "U")]
    [InlineData("type N = number; interface I extends N {}", 37, "N")]
    [InlineData("type U = unknown; interface I extends U {}", 38, "U")]
    [InlineData("type Identity<T> = T; interface I<T> extends Identity<T> {}", 45, "Identity<T>")]
    [InlineData("interface I<T> extends Readonly<T> {}", 23, "Readonly<T>")]
    [InlineData("type M<K extends string> = { [P in K]: number }; interface I<K extends string> extends M<K> {}", 87, "M<K>")]
    [InlineData("type U = { a: 1 } & { a: 2 }; interface I extends U {}", 50, "U")]
    public async Task InvalidBaseReportsTheWholeHeritageElement(string text, int start, string element)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items);
        Assert.Equal("TS2312", error.ExternalCode);
        Assert.Equal((start, start + element.Length), (error.Span.Start, error.Span.End));
        Assert.Equal(element, text[error.Span.Start..error.Span.End]);

        var result = await Toolchain.CompileWithRuntimeAsync(new("project", [source], source.Path, []));
        Assert.Null(result.Image);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2312");
        Assert.Equal((error.Span.Start, error.Span.End), (diagnostic.Span.Start, diagnostic.Span.End));
    }

    [Theory]
    [InlineData("type Base = { a: number } & { b: string }; interface I extends Base {}")]
    [InlineData("interface Base<T> { value: T } interface I<T> extends Base<T> {}")]
    [InlineData("type Item = { a: number }; interface I extends Readonly<Item> {}")]
    [InlineData("interface I extends Readonly<{ a: number }> {}")]
    public async Task StaticallyKnownMembersAreAllowed(string text)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        Assert.NotNull((await Toolchain.CompileWithRuntimeAsync(new("project", [source], source.Path, []))).Image);
    }

    [Theory]
    [InlineData("interface I extends Missing {}", "TS2304")]
    [InlineData("interface I extends string {}", "TS2840")]
    [InlineData("interface I<T extends object> extends T {}", "TS2884")]
    [InlineData("interface I<T extends { a: number }> extends T {}", "TS2884")]
    [InlineData("interface I extends I {}", "TS2310")]
    public void OtherBaseErrorsDoNotAlsoReportInvalidMembers(string text, string code)
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Equal(code, Assert.Single(analysis.Diagnostics.Items).ExternalCode);
    }
}
