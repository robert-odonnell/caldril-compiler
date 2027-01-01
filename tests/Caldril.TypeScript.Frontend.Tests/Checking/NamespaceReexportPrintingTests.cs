using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NamespaceReexportPrintingTests
{
    private const string Renderer = """
        export namespace Internal {
            interface Element { readonly rendered: true }
            interface IntrinsicElements { box: {} }
        }
        """;

    private static string? ElementType(object options, string prefix, params (string Path, string Text)[] libraries)
    {
        var result = NativeProgramTests.Check(options,
            [.. libraries, ("/view.tsx", prefix + "\nexport const View = () => <box />;")]);
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/view.tsx");
        var facts = result.GetProperty("files")[libraries.Length].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return Assert.Single(facts.GetProperty("types").EnumerateArray(),
            row => row[2].GetInt32() == (int)Kind.JsxSelfClosingElement)[3].GetString();
    }

    // jsxNamespaceImplicitImportJSXNamespaceFrom{Config,Pragma}PickedOverGlobalOne.tsx.
    // Neither a synthetic import nor a same-spelled global supplies the namespace
    // name in this scope. The package entry point has the shortest specifier.
    [Theory]
    [InlineData("react-jsx", "@demo/ui", "")]
    [InlineData("preserve", "@demo/ui", "")]
    [InlineData("react", null, "/* @jsxImportSource @demo/ui */")]
    public void TheRuntimeReexportNamesTheDeclaredNamespace(string jsx, string? jsxImportSource, string prefix)
    {
        var actual = ElementType(new { jsx, jsxImportSource, strict = true }, prefix,
            ("/global.d.ts", "declare namespace JSX { interface Element {} interface IntrinsicElements { other: {} } }"),
            ("/node_modules/@demo/ui/jsx-runtime/detail.d.ts", Renderer),
            ("/node_modules/@demo/ui/jsx-runtime/index.d.ts", "export { Internal as JSX } from './detail';"));
        Assert.Equal("import(\"@demo/ui/jsx-runtime\").JSX.Element", actual);
    }

    [Fact]
    public void ALocalImportOfTheRuntimeCanQualifyTheReexport()
    {
        var actual = ElementType(new { jsx = "react-jsx", jsxImportSource = "ui" }, "import * as Render from 'ui/jsx-runtime';",
            ("/node_modules/ui/jsx-runtime/detail.d.ts", Renderer),
            ("/node_modules/ui/jsx-runtime/index.d.ts", "export { Internal as JSX } from './detail';"));
        Assert.Equal("Render.JSX.Element", actual);
    }

    // jsxNamespaceGlobalReexport.tsx. A global alias is usable only if
    // the same spelling still reaches it from the enclosing declaration.
    [Theory]
    [InlineData("", "JSX.Element")]
    [InlineData("namespace JSX { export interface Other {} }", "import(\"ui\").Internal.Element")]
    public void GlobalNamespaceAliasRespectsShadowing(string prefix, string expected)
    {
        // No library. Even when missing globals trigger a spelling search
        // during checker setup, the alias must resolve to the imported symbol.
        const string runtime = """
            import { Internal } from '..';
            declare global { export import JSX = Internal; }
            """;
        var actual = ElementType(new { jsx = "react-jsx", jsxImportSource = "ui" }, prefix,
            ("/node_modules/ui/index.d.ts", Renderer), ("/node_modules/ui/jsx-runtime/index.d.ts", runtime));
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void AReusedAnnotationQualifiesNamespaceMembersThroughTheLocalImport()
    {
        const string module = """
            declare module "renderer" {
                export = Rendering;
                namespace Rendering {
                    interface Child { id: number }
                    interface Props { data: { nested?: Child } }
                }
            }
            """;
        const string use = "import R = require('renderer'); declare const p: R.Props; const item = p.data;";
        var result = NativeProgramTests.Check(new { strict = true, module = "commonjs" }, ("/renderer.d.ts", module), ("/app.ts", use));
        var types = result.GetProperty("files")[1].GetProperty("facts").GetProperty("types");
        Assert.Contains(types.EnumerateArray(), row => row[3].GetString() == "{ nested?: R.Child; }");
    }

    // tsxGenericAttributesType3, tsxUnionTypeComponent1 and checkJsxChildrenProperty3.
    // The package's public name is an export assignment to a script namespace.
    [Theory]
    [InlineData("import R = require('renderer');", "R")]
    [InlineData("export {};", "Rendering")]
    public void ScriptNamespaceMembersUseTheVisibleQualifier(string prefix, string qualifier)
    {
        const string library = """
            declare namespace Rendering {
                type Child = string | number;
                interface Props { data: { nested?: Child } }
            }
            declare module "renderer" { export = Rendering; }
            """;
        var use = $"{prefix} type Child = boolean; declare const p: {qualifier}.Props; const item = p.data;";
        var result = NativeProgramTests.Check(new { strict = true, module = "commonjs" }, ("/renderer.d.ts", library), ("/app.ts", use));
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/app.ts");
        var types = result.GetProperty("files")[1].GetProperty("facts").GetProperty("types");
        Assert.Contains(types.EnumerateArray(), row => row[3].GetString() == $"{{ nested?: {qualifier}.Child; }}");
    }
}
