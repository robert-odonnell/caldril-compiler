using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JsxChildrenInferenceTests
{
    // compiler/jsxFunctionTypeChildren{,_promoted}.tsx, reduced to the
    // framework declarations that participate in contextual inference.
    private const string Component = """
        declare namespace JSX {
            interface Element { readonly rendered: true }
            interface ElementChildrenAttribute { children: {} }
        }
        type BaseProps = { locale: string };
        type Props<T extends BaseProps> = { children: (props: T) => string } & T;
        declare function Comp<T extends BaseProps>(props: Props<T>): JSX.Element;
        declare const bp: BaseProps;
        """;

    [Fact]
    public void CallbackChildrenAndExplicitPropertiesInferTheSameTypeArgument()
    {
        const string source = Component + """

            const view = <Comp {...bp}>{props => props.locale}</Comp>;
            Comp({ ...bp, children: props => props.locale });
            """;
        var result = NativeProgramTests.Check(new { jsx = "preserve", strict = true }, ("/view.tsx", source));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/view.tsx");
        var facts = result.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var signatures = facts.GetProperty("signatures").EnumerateArray().ToArray();
        Assert.Equal([(int)Kind.JsxOpeningElement, (int)Kind.CallExpression], signatures.Select(row => row[2].GetInt32()));
        Assert.All(signatures, row => Assert.Equal("BaseProps", Assert.Single(row[5].EnumerateArray()).GetString()));
        var reference = source.IndexOf("props.locale", StringComparison.Ordinal);
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[1].GetInt32() == reference + "props".Length && row[3].GetString() == "BaseProps");
    }

    [Fact]
    public void CallbackBodyIsStillCheckedAfterInference()
    {
        var analysis = TypeScriptCompiler.Analyze([new("view.tsx", Component + "\nconst bad = <Comp {...bp}>{props => 1}</Comp>;")], AnalysisFixtures.Jsx);
        Assert.Contains(analysis.Diagnostics.Items, error => error.ExternalCode == "TS2322");
        Assert.DoesNotContain(analysis.Diagnostics.Items, error => error.ExternalCode == "TS7006");
    }

    // compiler/jsxNamespaceNoElementChildrenAttributeReactJsx.tsx. Both
    // intrinsic and component tags receive children without a marker.
    [Theory]
    [InlineData("react-jsx", "jsx-runtime")]
    [InlineData("react-jsxdev", "jsx-dev-runtime")]
    public void AutomaticModesUseChildrenWithoutTheMarker(string jsx, string runtime)
    {
        const string declarations = """
            declare namespace JSX {
                interface IntrinsicElements { h1: { children: string } }
                type Element = string;
            }
            """;
        const string page = """
            const Title = (props: { children: string }) => <h1>{props.children}</h1>;
            const good = <Title>Hello, world!</Title>;
            const missing = <Title/>;
            const wrong = <Title>{1}</Title>;
            """;
        var result = NativeProgramTests.Check(new { jsx, jsxImportSource = "/jsx", strict = true },
            ("/jsx.d.ts", declarations), ("/test.tsx", page), ($"/jsx/{runtime}.ts", "export {};"));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/test.tsx");
        Assert.Equal([2741, 2322], errors.Select(row => row[1].GetInt32()));
        Assert.All(errors, row => Assert.True(row[2].GetInt32() > page.IndexOf("const missing", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("preserve", "slot", "children")]
    [InlineData("react-jsx", "children", "slot")]
    [InlineData("react-jsxdev", "children", "slot")]
    public void OnlyClassicModesUseTheDeclaredMarker(string jsx, string accepted, string rejected)
    {
        var source = $$"""
            declare namespace JSX {
                interface Element { readonly rendered: true }
                interface ElementChildrenAttribute { slot: {} }
            }
            declare function Good(props: { {{accepted}}: string }): JSX.Element;
            declare function Bad(props: { {{rejected}}: string }): JSX.Element;
            const good = <Good>ok</Good>;
            const bad = <Bad>wrong</Bad>;
            """;
        var result = NativeProgramTests.Check(new { jsx, strict = true }, ("/view.tsx", source),
            ("/node_modules/react/jsx-runtime.d.ts", "export {};"),
            ("/node_modules/react/jsx-dev-runtime.d.ts", "export {};"));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/view.tsx");
        Assert.True(error[2].GetInt32() >= source.IndexOf("<Bad>", StringComparison.Ordinal));
    }
}
