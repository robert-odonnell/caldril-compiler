using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class JsxNamespaceTests
{
    private const string Renderer = """
        export namespace JSX {
            interface Element { readonly rendered: true }
            interface IntrinsicElements { box: { size: number } }
        }
        """;

    [Theory]
    [InlineData("react-jsx", "jsx-runtime")]
    [InlineData("react-jsxdev", "jsx-dev-runtime")]
    public void AutomaticFactoryUsesTheConfiguredRuntimeDeclarations(string jsx, string runtime)
    {
        var path = $"/node_modules/renderer/{runtime}.d.ts";
        var result = NativeProgramTests.Check(new { jsx, jsxImportSource = "renderer", strict = true },
            (path, Renderer), ("/app.tsx", "const view = <box size={1}/>; const proof = view.rendered;"));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/app.tsx");
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains(facts.GetProperty("symbols").EnumerateArray(), row =>
            row[3][0].GetString() == "box" && row[3][1][0][0].GetString() == path);
        Assert.Contains(facts.GetProperty("types").EnumerateArray(), row =>
            row[2].GetInt32() == (int)Kind.PropertyAccessExpression && row[3].GetString() == "true");
    }

    [Fact]
    public void ClassicFactoryNamespacePrecedesGlobalJsxInItsOwnFile()
    {
        const string page = """
            /** @jsx draw.createElement */
            import * as draw from './renderer';
            const view = <box size={1}/>;
            const proof = view.rendered;
            """;
        var result = TypeScriptCompiler.Analyze([
            new("global.d.ts", "declare namespace JSX { interface Element {} interface IntrinsicElements { div: {} } }"),
            new("renderer.d.ts", Renderer + " export function createElement(): JSX.Element;"),
            new("page.tsx", page),
            new("other.tsx", "const view = <div />;"),
        ], AnalysisFixtures.Jsx);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("renderer.d.ts", result.SymbolAt("page.tsx", page.IndexOf("box", StringComparison.Ordinal))?.Key.Path);
        Assert.Equal("true", result.TypeAt("page.tsx", page.IndexOf("rendered", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void AnImplicitChildCallbackIsPresentWhenDiscriminatingThePropsUnion()
    {
        const string source = """
            declare namespace JSX {
                interface Element { readonly view: true }
                interface ElementChildrenAttribute { children: {} }
            }
            type Props =
                | { children(props: { onClose: () => void }): JSX.Element; controls?: never }
                | { controls: string[]; children?: never };
            declare function Menu(props: Props): JSX.Element;
            declare const item: JSX.Element;
            const view = <Menu>{({ onClose }) => { onClose(); return item; }}</Menu>;
            """;
        var result = TypeScriptCompiler.Analyze([new("app.tsx", source)], AnalysisFixtures.Jsx);
        Assert.Empty(result.Diagnostics.Items);
        var pos = source.LastIndexOf("onClose", StringComparison.Ordinal);
        Assert.Equal("() => void", result.TypeAt("app.tsx", pos)?.Display);
    }

    [Fact]
    public void MissingClassicFragmentFactoryIsCheckedOncePerFile()
    {
        const string source = "const first = <></>; const next = <></>;";
        var result = NativeProgramTests.Check(new { jsx = "react" }, ("/app.tsx", source));
        var error = Assert.Single(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 2879);
        var pos = source.IndexOf("<>", StringComparison.Ordinal);
        Assert.Equal(pos, error[2].GetInt32());
        Assert.Equal(pos + 2, error[3].GetInt32());
    }

    [Theory]
    [InlineData("<><box /></>", "<>")]
    [InlineData("<box><box /></box>", "<box><box /></box>")]
    public void MissingRuntimeIsReportedOnceAtTheFirstTag(string expression, string expected)
    {
        var source = "/** @jsxImportSource missing */ const first = " + expression + "; const next = <box />;";
        var result = TypeScriptCompiler.Analyze([new("view.tsx", source)], AnalysisFixtures.Jsx);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS2875");
        Assert.Equal(source.IndexOf(expected, StringComparison.Ordinal), diagnostic.Span.Start);
        Assert.Equal(expected.Length, diagnostic.Span.Length);
        Assert.Contains("missing/jsx-runtime", diagnostic.Message);
    }

    [Theory]
    [InlineData("/** @jsxImportSource missing */\n/** @jsxRuntime classic */")]
    [InlineData("/** a@example.org @jsxImportSource missing */")]
    [InlineData("// @jsxImportSource missing\n")]
    public void ClassicOverrideAndNonPragmasDoNotTriggerImplicitImports(string prefix)
    {
        var result = NativeProgramTests.Check(new { jsx = "react" }, ("/view.tsx", prefix + " const x = <div />;"));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[1].GetInt32() == 2875);
    }
}
