namespace Caldril.TypeScript.Frontend.Tests;

public sealed class JsxCheckerTests
{
    private const string Definitions = """
        declare namespace JSX {
            interface Element { readonly jsx: true }
            interface IntrinsicElements { div: { id: string } }
            interface ElementChildrenAttribute { children: {} }
        }
        """;

    private static TypeScriptAnalysis Analyze(string text) =>
        TypeScriptCompiler.Analyze([new("jsx.d.ts", Definitions), new("view.tsx", text)], AnalysisFixtures.Jsx);

    [Fact]
    public void ComponentNamesPropsChildrenAndIntrinsicNamesResolveToTheirDeclarations()
    {
        const string text = """
            interface Props { value: number; children: string }
            declare function Label(props: Props): JSX.Element;
            const name = "title";
            const view = <div id={name}><Label value={1}>{name}</Label></div>;
            """;
        var result = Analyze(text);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        var label = Assert.Single(result.Symbols, symbol => symbol.Name == "Label");
        Assert.Equal(2, label.References.Length);
        var div = Assert.Single(result.Symbols, symbol => symbol.Name == "div");
        Assert.Equal(2, div.References.Length);
        var name = Assert.Single(result.Symbols, symbol => symbol.Name == "name");
        Assert.Equal(2, name.References.Length);
        var value = Assert.Single(result.Symbols, symbol => symbol.Name == "value");
        var offset = text.LastIndexOf("value", StringComparison.Ordinal);
        Assert.Same(value, result.SymbolAt("view.tsx", offset));
        Assert.Equal("number", result.TypeAt("view.tsx", offset)?.Display);
        Assert.Equal("number", result.GetOccurrences().Single(o => o.Symbol == value && !o.IsDeclaration).Type?.Display);
        Assert.False(result.TypeAt("view.tsx", text.IndexOf("<div", StringComparison.Ordinal))?.IsError);
    }

    [Fact]
    public void WrongPropAndMissingChildNameAreBothChecked()
    {
        const string text = """
            declare function Label(props: { value: number; children: string }): JSX.Element;
            const view = <Label value="bad">{missing}</Label>;
            """;
        var result = Analyze(text);
        Assert.Contains(result.Diagnostics.Items, error => error.ExternalCode == "TS2322");
        Assert.Contains(result.Diagnostics.Items, error => error.ExternalCode == "TS2304");
    }

    [Fact]
    public void ExplicitTypeArgumentsAndSpreadPropsContextuallyTypeCallbacks()
    {
        const string text = """
            declare function Input<T>(props: { value: T; render: (x: T) => string }): JSX.Element;
            const props = { value: "ok" };
            const view = <><Input<string> {...props} render={x => x} /></>;
            """;
        var result = Analyze(text);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        Assert.Equal("string", result.TypeAt("view.tsx", text.LastIndexOf('x'))?.Display);
        Assert.Single(Assert.Single(result.Symbols, symbol => symbol.Name == "props" && symbol.Kind == TypeScriptSymbolKind.Variable).References);
    }

    [Fact]
    public void LibraryManagedAttributesAndClassMarkersDetermineAcceptedProps()
    {
        const string text = """
            declare namespace JSX {
                interface ElementAttributesProperty { props: {} }
                type LibraryManagedAttributes<C, P> = P & { enabled: boolean };
            }
            declare class Tag { props: { name: string } }
            const valid = <Tag enabled name="one" />;
            const invalid = <Tag enabled name={2} />;
            """;
        var result = Analyze(text);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2322");
        Assert.True(error.Span.Start > text.IndexOf("invalid", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("<div />", "TS2741")]
    [InlineData("<div id='a' id='b' />", "TS17001")]
    [InlineData("<absent />", "TS2339")]
    [InlineData("<Unknown />", "TS2304")]
    public void ReportsJsxDiagnostics(string expression, string code)
    {
        var result = Analyze($"const element = {expression};");
        Assert.Contains(result.Diagnostics.Items, error => error.ExternalCode == code);
    }
}
