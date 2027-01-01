using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ContextualGrammarTests
{
    private static SourceFile Parse(string text, string path = "a.ts")
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), text, diagnostics, path: path);
        Assert.NotNull(tree);
        Assert.Empty(diagnostics.Freeze().Items);
        return AstBuilder.Build(path, text, tree);
    }

    [Theory]
    [InlineData("await")]
    [InlineData("yield")]
    public async Task ScriptCallsResolveTheParameterBeforeModuleChecking(string name)
    {
        var text = $"function f({name}: (n: number) => string) {{ return {name}(1); }}";
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)], AnalysisFixtures.Scripts);
        var function = Assert.Single(analysis.Symbols, s => s.Name == name);
        var reference = text.LastIndexOf(name, StringComparison.Ordinal);
        Assert.Equal(new SourceSpan(new SourceId(1), reference, name.Length), Assert.Single(function.References));
        Assert.Same(function, analysis.SymbolAt("a.ts", reference));
        Assert.Equal("string", analysis.TypeAt("a.ts", text.LastIndexOf('('))?.Display);
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [new("a.ts", text)], "a.ts", []));
        if (name == "yield")
        {
            Assert.Null(result.Image);
            Assert.Equal(["TS1214", "TS1214"], result.Diagnostics.Items.Select(d => d.ExternalCode));
        }
        else
        {
            Assert.Empty(result.Diagnostics.Items);
            Assert.NotNull(result.Image);
        }
    }

    [Theory]
    [InlineData("function* g() { yield(foo); function ordinary() { yield(foo); } }", Kind.YieldExpression)]
    [InlineData("async function g() { await(foo); function ordinary() { await(foo); } }", Kind.AwaitExpression)]
    [InlineData("const g = async () => { await(foo); const inner = () => await(foo); };", Kind.AwaitExpression)]
    [InlineData("class C { async g() { await(foo); } ordinary() { await(foo); } }", Kind.AwaitExpression)]
    [InlineData("const g = { *gen() { yield(foo); }, ordinary() { yield(foo); } };", Kind.YieldExpression)]
    [InlineData("await(foo); export function ordinary() { await(foo); }", Kind.AwaitExpression)]
    public void ContextResetsAtEveryFunctionBoundary(string text, object expected)
    {
        var nodes = SymbolLocator.Preorder(Parse(text)).ToArray();
        Assert.Single(nodes, n => n.Kind == (Kind)expected);
        Assert.Single(nodes, n => n.Kind == Kind.CallExpression);
    }

    [Theory]
    [InlineData("await")]
    [InlineData("yield")]
    public void ContextualNamesAlsoChangeTheFollowingSlash(string name)
    {
        var text = $"function half({name}: number) {{ return {name} / 2; }}";
        var nodes = SymbolLocator.Preorder(Parse(text));
        Assert.Contains(nodes, n => n.Kind == Kind.BinaryExpression && n.OperatorTokenSlot?.Kind == Kind.SlashToken);
        var snapshot = TypeScriptCompiler.Analyze([new("half.ts", text)]);
        var parameter = Assert.Single(snapshot.Symbols, symbol => symbol.Name == name);
        Assert.Equal(text.LastIndexOf(name, StringComparison.Ordinal), Assert.Single(parameter.References).Start);
    }

    [Fact]
    public void JsxCanBeTheBodyOfAControlStatement()
    {
        var file = Parse("if (cond) <span />; else <b>hello</b>;", "view.tsx");
        var nodes = SymbolLocator.Preorder(file).ToArray();
        Assert.Single(nodes, n => n.Kind == Kind.JsxElement);
        Assert.Single(nodes, n => n.Kind == Kind.JsxSelfClosingElement);
    }

    [Fact]
    public void CommentsAreTriviaInTagsAndLiteralTextBetweenTags()
    {
        const string text = """
            const view = < /* leading */ >/* child */<Button
                onClick={x => x} // trailing
            /></ /* closing */ >;
            """;
        var nodes = SymbolLocator.Preorder(Parse(text, "view.tsx")).ToArray();
        Assert.Single(nodes, n => n.Kind == Kind.JsxFragment);
        Assert.Single(nodes, n => n.Kind == Kind.JsxSelfClosingElement);
        Assert.Single(nodes, n => n.Kind == Kind.ArrowFunction);
        Assert.Single(nodes, n => n.Kind == Kind.JsxText && n.Text == "/* child */");
    }

    [Fact]
    public void GenericArrowsAndAssertionsKeepTheirRespectiveSourceModes()
    {
        Assert.Contains(SymbolLocator.Preorder(Parse("const x = <number>input;")), n => n.Kind == Kind.TypeAssertionExpression);
        const string text = "const id = <T,>(x: T) => x; const page = <><Panel<number> a={id(1)} /><b>it's text</b></>;";
        var nodes = SymbolLocator.Preorder(Parse(text, "view.tsx")).ToArray();
        Assert.Single(nodes, n => n.Kind == Kind.ArrowFunction);
        Assert.Single(nodes, n => n.Kind == Kind.JsxFragment);
        Assert.Single(nodes, n => n.Kind == Kind.JsxSelfClosingElement && n.TypeArguments().Count == 1);
        Assert.Single(nodes, n => n.Kind == Kind.JsxText && n.Text == "it's text");
        Assert.DoesNotContain(nodes, n => n.Kind is Kind.Unknown or >= Kind.TemplateStringsArgument);
    }

    [Fact]
    public void NestedJsxKeepsOriginalSpansInsideTemplatesAndIsRefusedOnCompile()
    {
        const string text = "const title = '🔎'; const msg = `prefix ${<p>{<i>{title}</i>}</p>} suffix`;";
        var snapshot = TypeScriptCompiler.Analyze([new("view.tsx", text)], AnalysisFixtures.Jsx);
        var value = Assert.Single(snapshot.Symbols, s => s.Name == "title");
        Assert.Equal(text.LastIndexOf("title", StringComparison.Ordinal), Assert.Single(value.References).Start);
        var compiled = TypeScriptCompiler.CompileProject(new("p", [new("view.tsx", text)], "view.tsx", []));
        Assert.Null(compiled.Image);
        Assert.Contains(compiled.Diagnostics.Items, d => d.Code == DiagnosticCode.InputReadFailed && d.Message.Contains("view.tsx", StringComparison.Ordinal));
        Assert.DoesNotContain(compiled.Diagnostics.Items, d => d.Code == DiagnosticCode.InternalCompilerError);
    }

    [Fact]
    public void MismatchedJsxNamesReportTheClosingName()
    {
        const string text = "const el = <A.B></A.C>;";
        var snapshot = TypeScriptCompiler.Analyze([new("view.tsx", text)], AnalysisFixtures.Jsx);
        var error = Assert.Single(snapshot.Diagnostics.Items, d => d.ExternalCode == "TS17002");
        Assert.Equal(text.IndexOf("A.C", StringComparison.Ordinal), error.Span.Start);
    }
}
