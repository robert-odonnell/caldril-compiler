namespace Caldril.TypeScript.Frontend.Tests;

// Focused equivalents of the pinned conformance/jsx cases. The declarations
// are supplied by the caller so these examples need no renderer or package.
public sealed class JsxParityTests
{
    private const string Definitions = """
        declare namespace JSX {
            interface Element { readonly jsx: true }
            interface IntrinsicElements { h1: { title: string }; h2: { title: string } }
            interface ElementChildrenAttribute { children: {} }
            interface ElementAttributesProperty { props: {} }
        }
        """;

    private static TypeScriptAnalysis Analyze(string text) =>
        TypeScriptCompiler.Analyze([new("jsx.d.ts", Definitions), new("view.tsx", text)], AnalysisFixtures.Jsx);

    // tsxDynamicTagName1, 3, 4 and 6.
    [Fact]
    public void IntrinsicAliasRetainsItsValueSymbolAndChecksTheDeclaredAttributes()
    {
        const string text = """
            const Heading = "h1";
            const good = <Heading title="ok">Hello</Heading>;
            const bad = <Heading title={1}/>;
            """;
        var result = Analyze(text);
        Assert.Equal("TS2322", Assert.Single(result.Diagnostics.Items).ExternalCode);
        var alias = Assert.Single(result.Symbols, s => s.Name == "Heading");
        Assert.Equal(3, alias.References.Length);
        var title = text.IndexOf("title", StringComparison.Ordinal);
        Assert.Equal("string", result.TypeAt("view.tsx", title)?.Display);
        Assert.Equal("jsx.d.ts", result.SymbolAt("view.tsx", title)?.Key.Path);
    }

    [Fact]
    public void MissingLiteralTagReportsTheUnknownIntrinsicAndTheUncallableReference()
    {
        const string text = """const Heading = "missing"; const page = <Heading />;""";
        var result = Analyze(text);
        Assert.Contains(result.Diagnostics.Items, e => e.ExternalCode == "TS2339" && e.Message.Contains("missing", StringComparison.Ordinal));
        Assert.Contains(result.Diagnostics.Items, e => e.ExternalCode == "TS2604");
    }

    [Fact]
    public void StringAndUnionValuedTagsAcceptCompatibleProps()
    {
        const string text = """
            const tags = { heading: "h1" };
            const custom = <tags.heading arbitrary />;
            declare const Heading: "h1" | "h2";
            const page = <Heading title="ok" />;
            """;
        var result = Analyze(text);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
    }

    // jsxElementTypeLiteral and tsxDynamicTagName2.
    [Fact]
    public void ElementTypeAndIntrinsicLookupCheckDifferentConstraints()
    {
        const string text = """
            declare namespace JSX { type ElementType = "h1"; }
            const good = <h1 title="yes"/>;
            const bad = <h2 title="no"/>;
            const unknown = <missing></missing>;
            """;
        var errors = Analyze(text).Diagnostics.Items;
        Assert.Equal(2, errors.Count(e => e.ExternalCode == "TS2786"));
        Assert.Equal(2, errors.Count(e => e.ExternalCode == "TS2339"));
        Assert.Contains(errors, e => e.ExternalCode == "TS2339" && e.Span.Start == text.IndexOf("</missing>", StringComparison.Ordinal));
    }

    [Fact]
    public void IntrinsicAndValueTagsReportTheSameComponentErrorAtEachName()
    {
        const string text = """
            declare namespace JSX { type ElementType = "h1"; }
            declare function Heading(props: {}): JSX.Element;
            const intrinsic = <h2 title="no" />;
            const value = <Heading />;
            """;
        var errors = Analyze(text).Diagnostics.Items;
        Assert.Equal(["h2", "Heading"], errors.Select(error => text[error.Span.Start..error.Span.End]));
        Assert.All(errors, error =>
        {
            Assert.Equal("TS2786", error.ExternalCode);
            Assert.Contains($"'{text[error.Span.Start..error.Span.End]}' cannot be used as a JSX component.", error.Message,
                StringComparison.Ordinal);
        });
    }

    // tsxElementResolution12.
    [Fact]
    public void AClassWithoutTheAttributesMarkerMemberAcceptsOnlyEmptyAttributes()
    {
        const string text = """
            declare class Label {}
            const empty = <Label />;
            const supplied = <Label title="bad" />;
            """;
        var error = Assert.Single(Analyze(text).Diagnostics.Items);
        Assert.Equal("TS2607", error.ExternalCode);
        Assert.Contains("'props'", error.Message, StringComparison.Ordinal);
        Assert.Equal(text.LastIndexOf("<Label", StringComparison.Ordinal), error.Span.Start);
    }

    [Fact]
    public void AmbiguousMarkerReportsItsDeclaration()
    {
        const string text = """
            declare namespace JSX { interface ElementAttributesProperty { other: {} } }
            declare class Label { props: { title: string } }
            const view = <Label title="ok" />;
            """;
        Assert.Contains(Analyze(text).Diagnostics.Items, e => e.ExternalCode == "TS2608");
    }

    // checkJsxChildrenProperty2 and checkJsxChildrenProperty13.
    [Fact]
    public void OnlyAnExplicitChildAttributeAndRealChildrenReportAnOverwrite()
    {
        const string text = """
            declare function Label(props: { children: string }): JSX.Element;
            const a = <Label children="old">new</Label>;
            const b = <Label {...{ children: "old" }}>new</Label>;
            const c = <Label children="only">{/* comment */}</Label>;
            const d = <Label children="only">
            </Label>;
            """;
        var error = Assert.Single(Analyze(text).Diagnostics.Items);
        Assert.Equal("TS2710", error.ExternalCode);
        Assert.Equal(text.IndexOf("children=", StringComparison.Ordinal), error.Span.Start);
    }

    // jsxSpreadOverwritesAttributeStrict and tsxAttributeResolution3.
    [Fact]
    public void OnlyRequiredPropertiesInLaterSpreadsOverwriteAnExplicitAttribute()
    {
        const string text = """
            declare function Label(props: { title: string }): JSX.Element;
            declare const maybe: { title?: string };
            const definite = { title: "last" };
            const a = <Label title="first" {...maybe} {...definite}/>;
            const b = <Label title="first" {...maybe}/>;
            const c = <Label {...definite} title="last"/>;
            """;
        var error = Assert.Single(Analyze(text).Diagnostics.Items);
        Assert.Equal("TS2783", error.ExternalCode);
        Assert.Equal(text.IndexOf("title=", StringComparison.Ordinal), error.Span.Start);
        Assert.Contains(error.Notes, note => note.Message.Contains("spread", StringComparison.Ordinal));
    }
}
