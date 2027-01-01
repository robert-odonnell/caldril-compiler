namespace Caldril.TypeScript.Frontend.Tests;

// Checked with the pinned native compiler using --strict --jsx preserve.
// These are analysis-only components with no runtime or package dependencies.
public sealed class JsxContextualTypingTests
{
    private const string Declarations = """
        declare namespace JSX {
            interface Element { readonly jsx: true }
            interface ElementChildrenAttribute { children: {} }
            interface IntrinsicElements {
                pair: { children: [(n: number) => number, (s: string) => string] }
            }
        }
        """;

    private static TypeScriptAnalysis Analyze(string text) =>
        TypeScriptCompiler.Analyze([new("jsx.d.ts", Declarations), new("view.tsx", text)], AnalysisFixtures.Jsx);

    private static void Check(string text, params (string Name, string Type)[] parameters)
    {
        var analysis = Analyze(text);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        foreach (var (name, type) in parameters)
        {
            var declaration = text.IndexOf(name + " =>", StringComparison.Ordinal);
            var reference = text.LastIndexOf(name, StringComparison.Ordinal);
            var symbol = Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt("view.tsx", declaration));
            Assert.Same(symbol, analysis.SymbolAt("view.tsx", reference));
            Assert.Equal(new TypeScriptTypeInfo(type, false), analysis.TypeAt("view.tsx", declaration));
            Assert.Equal(new TypeScriptTypeInfo(type, false), analysis.TypeAt("view.tsx", reference));
        }
    }

    [Fact]
    public void TupleSlotsSkipCommentsAndMultilineIndentation()
    {
        Check("""
            const pair = <pair>
                {count => count + 1}
                {/* nothing here consumes a tuple slot */}
                {title => title + "!"}
            </pair>;
            """, ("count", "number"), ("title", "string"));
    }

    [Fact]
    public void ArrayChildrenReceiveTheElementSignature()
    {
        Check("""
            declare function Many(props: { children: ((v: string) => string)[] }): JSX.Element;
            const many = <Many>{first => first}{last => last}</Many>;
            """, ("first", "string"), ("last", "string"));
    }

    // compiler/jsxChildrenGenericContextualTypes.tsx
    [Fact]
    public void GenericCallbackChildUsesTheInferredPropType()
    {
        Check("""
            declare function One<T>(props: { value: T, children: (x: T) => T }): JSX.Element;
            const one = <One value={42}>
                {item => item + 1}
            </One>;
            """, ("item", "number"));
    }

    [Fact]
    public void SpreadPropsInferAttributeAndChildCallbacksTogether()
    {
        Check("""
            declare function Foo<T>(props: { value: T; callback: (t: T) => T; children: (t: T) => T }): JSX.Element;
            const foo = <Foo {...{value: "yes"}} callback={before => before}>{after => after}</Foo>;
            """, ("before", "string"), ("after", "string"));
    }

    [Fact]
    public void GenericTupleChildrenReceiveInferencesFromArrayProps()
    {
        Check("""
            declare function Grid<T>(props: { values: T[]; children: [(n: T) => T, (n: T) => T] }): JSX.Element;
            const grid = <Grid values={[1, 2]}>{left => left + 1}{right => right + 2}</Grid>;
            """, ("left", "number"), ("right", "number"));
    }

    [Fact]
    public void LiteralPropsWidenOnlyWithoutALiteralConstraint()
    {
        Check("""
            declare function Label<T>(props: { value: T; render: (t: T) => T }): JSX.Element;
            declare function Fixed<T extends string>(props: { value: T; render: (t: T) => T }): JSX.Element;
            const label = <Label value="ready" render={text => text + "!"} />;
            const fixed = <Fixed value="ready" render={literal => literal} />;
            """, ("text", "string"), ("literal", "\"ready\""));
    }

    [Fact]
    public void ContextualInferenceStillReportsAnInvalidCallbackResult()
    {
        const string text = """
            declare function One<T>(props: { value: T; children: (arg: T) => T }): JSX.Element;
            const bad = <One value={1}>{arg => "invalid"}</One>;
            """;
        var errors = Analyze(text).Diagnostics.Items;
        Assert.Contains(errors, d => d.ExternalCode == "TS2322");
        Assert.DoesNotContain(errors, d => d.ExternalCode == "TS7006");
    }
}
