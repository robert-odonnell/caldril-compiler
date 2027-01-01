using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class InstantiationExpressionTests
{
    // Native compiler/typeofImportInstantiationExpression and conformance/instantiationExpressions.
    [Fact]
    public void ImportedValueSpecializesGenericSignaturesAndRetainsTheReference()
    {
        const string library = "export function identity<T>(item: T): T { return item; }";
        const string use = """
            type Text = typeof import('./lib.js').identity<string>;
            declare const fn: Text;
            const result = fn("hello");
            fn(1);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("lib.ts", library), new("use.ts", use)]);
        Assert.Same(analysis.SymbolAt("lib.ts", library.IndexOf("identity", StringComparison.Ordinal)),
            Assert.IsType<TypeScriptSymbol>(analysis.SymbolAt("use.ts", use.IndexOf("identity", StringComparison.Ordinal))));
        Assert.Equal("string", analysis.TypeAt("use.ts", use.IndexOf("result", StringComparison.Ordinal))?.Display);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2345");
        Assert.Equal(use.IndexOf('1'), error.Span.Start);
    }

    [Fact]
    public void StandaloneAndTypeQuerySelectOnlyOverloadsWithTheWrittenArity()
    {
        const string source = """
            declare function pick(value: boolean): boolean;
            declare function pick<T>(value: T): T;
            declare function pick<T, U>(x: T, y: U): U;
            const single = pick<string>;
            declare const pair: typeof pick<number, string>;
            const first = single("a");
            const second = pair(2, "b");
            """;
        var analysis = TypeScriptCompiler.Analyze([new("s.ts", source)]);
        Assert.False(analysis.Diagnostics.HasErrors, string.Join("\n", analysis.Diagnostics.Items));
        foreach (var name in new[] { "first", "second" })
            Assert.Equal("string", analysis.TypeAt("s.ts", source.IndexOf(name, StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void RecursiveAndSpecializedTypeQueriesKeepTheirArguments()
    {
        const string source = """
            declare function repeat<T>(x: T): typeof repeat<T>;
            declare const next: typeof repeat<string>;
            const result = next("ok");
            result(1);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("s.ts", source)]);
        Assert.Equal("<T>(x: T) => typeof repeat<T>", analysis.TypeAt("s.ts", source.IndexOf("repeat", StringComparison.Ordinal))?.Display);
        Assert.Equal("typeof repeat<string>", analysis.TypeAt("s.ts", source.IndexOf("next", StringComparison.Ordinal))?.Display);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2345" && d.Span.Start == source.IndexOf('1'));
    }

    [Fact]
    public void EmptyArgumentsReportGrammarErrorAndRecoverSpecializedSignature()
    {
        const string source = "declare function id<T>(x: T): T; const fn = id<>;";
        var analysis = TypeScriptCompiler.Analyze([new("s.ts", source)]);
        Assert.Equal("TS1099", Assert.Single(analysis.Diagnostics.Items).ExternalCode);
        Assert.Equal("(x: unknown) => unknown", analysis.TypeAt("s.ts", source.IndexOf("fn", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void ConstructorInstantiationPreservesStaticMembers()
    {
        const string source = """
            declare class Box<T> { constructor(value: T); value: T; static size: number }
            const TextBox = Box<string>;
            const size = TextBox.size;
            const content = new TextBox("text").value;
            new TextBox(42);
            """;
        var analysis = TypeScriptCompiler.Analyze([new("s.ts", source)]);
        Assert.Equal("string", analysis.TypeAt("s.ts", source.IndexOf("content", StringComparison.Ordinal))?.Display);
        Assert.Equal("number", analysis.TypeAt("s.ts", source.LastIndexOf("size", StringComparison.Ordinal))?.Display);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == "TS2345" && d.Span.Start == source.IndexOf("42", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("const fn = id<number, string>;", "TS2635")]
    [InlineData("type Fn = typeof id<string>;", "TS2344")]
    [InlineData("type Fn = typeof id<>;", "TS1099")]
    [InlineData("declare class Box<T> {} declare const x: unknown; x instanceof (Box<number>);", "TS2848")]
    [InlineData("import('./lib', { assert: { type: 'json' } });", "TS2880")]
    public void NativeDiagnosticsSurviveAnalysis(string expression, string code)
    {
        var analysis = TypeScriptCompiler.Analyze([
            new("use.ts", "declare function id<T extends number>(n: T): T; " + expression),
            new("lib.ts", "export const value = 1;")]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.All(analysis.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.None, d.Refusal));
    }

    [Theory]
    [InlineData("type T = typeof id< /* empty */ >;", "< /* empty */ >", "TS1099")]
    [InlineData("id<>(1);", "<>", "TS1099")]
    [InlineData("type T = Array<>;", "<>", "TS1099")]
    [InlineData("const f = id<number,>;", ",", "TS1009")]
    [InlineData("type T = typeof id<number,>;", ",", "TS1009")]
    [InlineData("id<number,>(1);", ",", "TS1009")]
    [InlineData("new Array<number,>();", ",", "TS1009")]
    public void InvalidTypeArgumentsPointAtThePunctuation(string expression, string token, string code)
    {
        var source = "declare function id<T>(x: T): T; " + expression;
        var result = TypeScriptCompiler.Analyze([new("s.ts", source)]);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(new SourceSpan(new SourceId(1), source.IndexOf(token, StringComparison.Ordinal), token.Length), error.Span);
    }

    [Fact]
    public void TypeArgumentsOnHeritageClausesAndDirectCallsRemainInProfile()
    {
        const string source = """
            class Box<T> {}
            class TextBox extends Box<string> {}
            function id<T>(x: T): T { return x; }
            const result = id<string>("hi");
            """;
        var id = new SourceId(1);
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(id, source, diagnostics);
        Assert.NotNull(tree);
        var file = AstBuilder.Build("s.ts", source, tree);
        ProfileFixture.CheckSyntax(id, source, tree, file, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
    }

    [Fact]
    public async Task StandaloneInstantiationCallsTheSpecializedFunction()
    {
        const string source = "function use(id: <T>(x: T) => T): string { const text = id<string>; return text('hi'); }";
        var run = await Toolchain.CompileAndRunAsync(source + " console.log(use(x => x));");
        Assert.Equal((0, "hi\n"), (run.ExitCode, run.StandardOutput));
    }
}
