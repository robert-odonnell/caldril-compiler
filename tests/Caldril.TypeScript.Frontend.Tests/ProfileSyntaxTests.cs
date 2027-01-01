using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Syntax;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ProfileSyntaxTests
{
    private static (SyntaxTree Tree, SourceFile File, Checker Checker) Check(string text)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([new("sample.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var tree = Assert.Single(parsed.Trees);
        Assert.NotNull(tree);
        var checker = new Checker([ProfileLibrary.Instance.File, file], CompilerOptions.Profile);
        new CheckedProgram(checker, parsed.Files).Complete();
        return (tree, file, checker);
    }

    [Theory]
    [InlineData("with ({}) { const x = 1; }", "'with'", "TS1101 TS2410")]
    [InlineData("@d class C {}", "Decorators", "TS2304")]
    [InlineData("class C { @d f(@p x: number) {} }", "Decorators", "TS2304 TS1206")]
    [InlineData("const C = @d class {};", "Decorators", "TS2304")]
    [InlineData("class C extends f().Base {}", "A class extends another class by its name", "TS2304")]
    [InlineData("const promise = import('x');", "'import()' and 'import.meta' are refused", "TS2307")]
    [InlineData("const path = import.meta.url;", "'import()' and 'import.meta' are refused", "HirLoweringError")]
    [InlineData("import source x from 'm';", "are refused: every import is loaded before the file runs", "ReferenceReadFailed")]
    [InlineData("import defer * as x from 'm';", "are refused: every import is loaded before the file runs", "TS2307")]
    [InlineData("import x from 'm' with { type: 'json' };", "An import takes no 'with", "TS2307")]
    [InlineData("export * from 'm' with { type: 'json' };", "An import takes no 'with", "TS2307")]
    [InlineData("export { x } from 'm' with { type: 'json' };", "An import takes no 'with", "TS2307")]
    [InlineData("declare module '*.css' with { type: 'css' } {}", "An import takes no 'with", "TS2664 TS1551")]
    [InlineData("const await = 1;", "reserved word", "TS1262")]
    [InlineData("async function f(await: string) {}", "Choose another name", "TS1359")]
    [InlineData("const x = tag`\\x`;", "for a backslash that is part of the text", "TS2304")]
    [InlineData("/// <reference path='a.ts' />\nlet a = 0;", "'/// <reference ... />'", "TS6053")]
    [InlineData("const a = 0;\u0085const b = 1;", "U+0085", null)]
    [InlineData("const a = 0;\u2028const b = 1;", "U+2028", null)]
    [InlineData("const a = 0;\u2029const b = 1;", "U+2029", null)]
    public async Task ChecksProfileSyntaxAndTheFirstFailingStage(string source, string message, string? errors)
    {
        var (tree, file, _) = Check(source);
        var syntaxErrors = new DiagnosticBag();
        ProfileFixture.CheckSyntax(new SourceId(1), source, tree, file, syntaxErrors);
        Assert.Contains(syntaxErrors.Freeze().Items,
            d => d.Refusal == DiagnosticRefusal.OutOfProfile && d.Message.Contains(message, StringComparison.Ordinal));
        Assert.NotNull(DeclarationSyntax.DeclarationProblem(tree, file));

        // CMP-HIL-001. A TypeScript or project error can precede a profile check.
        if (errors is null)
        {
            // Declaration syntax is stricter than TypeScript source trivia.
            var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level4.Value, source);
            Assert.True(result.Succeeded);
            return;
        }
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal(errors.Split(' '), compilation.Diagnostics.Items.Select(d => d.ExternalCode ?? d.Code.ToString()));
    }

    [Fact]
    public async Task ConditionalInferRetainsBothBranchesAndReportsTheUnboundName()
    {
        const string source = "type T<X> = X extends (infer U extends string ? U : never) ? X : never;";
        var (_, file, _) = Check(source);
        var conditional = Assert.Single(SymbolLocator.Preorder(file),
            n => n.Kind == Kind.ConditionalType && n.CheckTypeSlot?.Kind == Kind.InferType);
        Assert.Equal(Kind.TypeReference, conditional.TrueTypeSlot!.Kind);
        Assert.Equal(Kind.NeverKeyword, conditional.FalseTypeSlot!.Kind);
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS2304", error.ExternalCode);
        Assert.Equal("Cannot find name 'U'.", error.Message);
        Assert.Equal(source.IndexOf("U :", StringComparison.Ordinal), error.Span.Start);
    }

    [Fact]
    public async Task NextLineInsideCommentsRemainsText()
    {
        var result = await Toolchain.CompileAsync("/*\u0085*/ const a = 1; //\u0085\nconsole.log(a);");
        Assert.True(result.Succeeded);
    }

    [Fact]
    public void DynamicImportsDoNotHideNameErrorsOrLoseTypedChildren()
    {
        const string text = "const known: number = 1; const x = import(known + missing); const y: string = 1;";
        var (_, file, checker) = Check(text);
        var nodes = SymbolLocator.Preorder(file).ToList();
        var call = Assert.Single(nodes, n => n.Kind == Kind.CallExpression && n.Expression()?.Kind == Kind.ImportKeyword);
        var use = nodes.Last(n => n.Kind == Kind.Identifier && n.Text == "known");
        Assert.Equal("Promise<any>", checker.TypeToString(checker.GetTypeAtLocation(call)));
        Assert.Equal("number", checker.TypeToString(checker.GetTypeAtLocation(use)));
        Assert.Contains(checker.GetDiagnostics(file), d => d.Code == 2304 && d.Message.Contains("missing", StringComparison.Ordinal));
        Assert.Contains(checker.GetDiagnostics(file), d => d.Code == 2322);
    }

    [Fact]
    public async Task MultipleIndependentRefusalsKeepTheirLocations()
    {
        const string source = "/// <reference path='a.ts' />\nwith ({}) { var a = import('nested'); }\n@d class C {}";
        var (tree, file, _) = Check(source);
        var bag = new DiagnosticBag();
        ProfileFixture.CheckSyntax(new SourceId(1), source, tree, file, bag);
        var diagnostics = bag.Freeze();
        foreach (var spelling in new[] { "///", "with", "import", "@d" })
            Assert.Contains(diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
                d.Span.Start == source.IndexOf(spelling, StringComparison.Ordinal));

        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        Assert.Equal(["TS6053", "TS1101", "TS2410", "TS2307", "TS2304"], result.Diagnostics.Items.Select(d => d.ExternalCode));
    }
}
