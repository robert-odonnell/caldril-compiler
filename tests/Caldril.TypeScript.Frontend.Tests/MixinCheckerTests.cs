namespace Caldril.TypeScript.Frontend.Tests;

public sealed class MixinCheckerTests
{
    private static TypeScriptAnalysis Analyze(string text) =>
        TypeScriptCompiler.Analyze([new("mixin.ts", text)]);

    [Fact]
    public void AppliedMixinPreservesGenericConstructorAndInstanceMembers()
    {
        const string text = """
            type Constructor = new (...args: any[]) => object;
            function Named<Base extends Constructor>(base: Base) {
                return class extends base { label = "node"; };
            }
            class Box<T> { constructor(public value: T) {} }
            const NamedBox = Named(Box);
            class Row extends NamedBox<number> {}
            const row = new Row(5);
            const id = row.value;
            const label = row.label;
            """;
        var analysis = Analyze(text);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        Assert.Equal("number", analysis.TypeAt("mixin.ts", text.LastIndexOf("value", StringComparison.Ordinal))?.Display);
        Assert.Equal("string", analysis.TypeAt("mixin.ts", text.LastIndexOf("label", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void MixinCanPreserveProtectedAccessToTheUnderlyingBase()
    {
        var analysis = Analyze("""
            class Parent { protected constructor() {} }
            declare function Tag<T>(c: T): T & (new (...args: any[]) => { tag: number });
            class Child extends Tag(Parent) { static create() { return new Parent(); } }
            """);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
    }

    [Fact]
    public void ConstructorShapedMixinDoesNotGrantProtectedAccess()
    {
        const string text = """
            class Parent { protected constructor() {} }
            interface Parent { new (...args: any[]): object }
            class Real {}
            interface Real { new (x: number): object }
            declare const Both: new () => Real & Parent;
            class Child extends Both { read() { return new Parent(); } }
            """;
        var error = Assert.Single(Analyze(text).Diagnostics.Items);
        Assert.Equal("TS2674", error.ExternalCode);
        Assert.Equal(text.IndexOf("new Parent()", StringComparison.Ordinal), error.Span.Start);
    }

    [Fact]
    public void PrivateBaseIsAccessibleOnlyInsideTheDeclaringClass()
    {
        const string text = """
            namespace Scope {
                export class Closed {
                    private constructor() {}
                    static nested() { return class Local extends Closed {}; }
                }
            }
            class Illegal extends Scope.Closed {}
            """;
        var error = Assert.Single(Analyze(text).Diagnostics.Items);
        Assert.Equal("TS2675", error.ExternalCode);
        Assert.Contains("Scope.Closed", error.Message, StringComparison.Ordinal);
        Assert.Equal(text.IndexOf("Scope.Closed", StringComparison.Ordinal), error.Span.Start);
    }

    [Fact]
    public void ClassLikeBaseRequiresCompatibleConstructorTypeArgumentCount()
    {
        const string text = """
            declare const Plain: new () => { n: number };
            class TooMany extends Plain<string> {}
            declare const Generic: new <T>() => { id: T };
            class TooFew extends Generic {}
            declare const Defaults: new <T = string>() => { id: T };
            class Good extends Defaults {}
            const id = new Good().id;
            """;
        var analysis = Analyze(text);
        var errors = analysis.Diagnostics.Items;
        Assert.Equal(2, errors.Length);
        Assert.All(errors, error => Assert.Equal("TS2508", error.ExternalCode));
        Assert.Equal(text.IndexOf("Plain<string>", StringComparison.Ordinal), errors[0].Span.Start);
        Assert.Equal(text.LastIndexOf("Generic", StringComparison.Ordinal), errors[1].Span.Start);
        Assert.Equal("string", analysis.TypeAt("mixin.ts", text.LastIndexOf("id", StringComparison.Ordinal))?.Display);
    }
}
