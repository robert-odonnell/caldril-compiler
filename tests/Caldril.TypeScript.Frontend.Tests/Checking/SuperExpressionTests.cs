using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class SuperExpressionTests
{
    // Profile §1 rule 4. An illegal use of super is already an error
    // when indexing, including uses inside an otherwise unused member.
    [Theory]
    [InlineData("class C { f() { return super.x; } }", "TS2335")]
    [InlineData("function f() { return super.x; }", "TS2660")]
    [InlineData("const obj = { f() { return function () { return super.x; }; } };", "TS2660")]
    [InlineData("class C { [super.x]() {} }", "TS2466")]
    [InlineData("class A {} class C extends A { [(super(), 'prop')]() {} }", "TS2466")]
    [InlineData("class A {} class B extends A { constructor() { const f = () => super(); super(); } }", "TS2337")]
    [InlineData("class A { f() {} } class B extends A { constructor() { super.f(); super(); } }", "TS17011")]
    public async Task ReportsTheNativeErrorAtTheSuperKeyword(string text, string code)
    {
        var source = new TypeScriptSourceFile("app.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.IsError);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(text.IndexOf("super", StringComparison.Ordinal), error.Span.Start);
        Assert.Equal("super", text[error.Span.Start..error.Span.End]);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == code && d.Span.Start == error.Span.Start);
    }

    [Fact]
    public void ParameterDefaultAlsoRunsBeforeTheBaseConstructor()
    {
        const string text = "class A { f() { return 1; } } class B extends A { constructor(x = super.f()) { super(); } }";
        var analysis = TypeScriptCompiler.Analyze([new("app.ts", text)]);
        var site = text.IndexOf("super", StringComparison.Ordinal);
        foreach (var code in new[] { "TS2336", "TS17011" })
            Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code && d.Span.Start == site);
    }

    [Fact]
    public void AFailedExtendsClauseDoesNotImplyTheClassHasNoExtendsClause()
    {
        const string text = "class B extends Missing { f() { return super.x; } }";
        var analysis = TypeScriptCompiler.Analyze([new("app.ts", text)]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2304");
        Assert.DoesNotContain(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2335");
    }

    // Profile §10. Only a class can supply the base implementation.
    [Theory]
    [InlineData("super.f()")]
    [InlineData("(() => { (() => { super.f(); })(); })()")]
    public async Task AnObjectMethodHasAnAnySuperReceiverOnlyInAnalysis(string call)
    {
        var text = $"const obj = {{ run(): void {{ {call}; }} }};";
        var source = new TypeScriptSourceFile("app.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        Assert.Empty(analysis.Diagnostics.Items);
        var site = text.IndexOf("super", StringComparison.Ordinal);
        var type = Assert.IsType<TypeScriptTypeInfo>(analysis.TypeAt(source.Path, site));
        Assert.Equal("any", type.Display);
        Assert.False(type.IsError);

        var diagnostics = await CompileDiagnostics.CheckAsync(text);
        var error = Assert.Single(diagnostics.Items, d => d.IsError);
        Assert.StartsWith("Using a value of type `any` without narrowing it is not in Caldril at level 4.", error.Message, StringComparison.Ordinal);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal(site, error.Span.Start);
        Assert.Equal("super.f", text[error.Span.Start..error.Span.End]);
    }

    [Fact]
    public async Task ADerivedMethodStillCallsTheBaseImplementation()
    {
        const string text = """
            class A { f(): number { return 1; } }
            class B extends A { run(): number { return super.f(); } }
            export const result = new B().run();
            """;
        Assert.Empty(TypeScriptCompiler.Analyze([new("app.ts", text)]).Diagnostics.Items);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", "app.ts", [], ("app.ts", text));
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Diagnostics.Items.Select(d => d.Message)));
    }
}
