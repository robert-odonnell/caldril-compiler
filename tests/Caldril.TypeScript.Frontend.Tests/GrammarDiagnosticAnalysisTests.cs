using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GrammarDiagnosticAnalysisTests
{
    [Theory]
    [InlineData("class C { public private field: number = 0; }", Kind.PropertyDeclaration, "TS1028")]
    [InlineData("class C { constructor(readonly readonly p: number) {} }", Kind.Parameter, "TS1030")]
    [InlineData("declare declare var x: number;", Kind.VariableStatement, "TS1030")]
    [InlineData("try {} catch (e = 1) {}", Kind.CatchClause, "TS1197")]
    [InlineData("throw\nvalue;", Kind.ThrowStatement, "TS1142")]
    [InlineData("export export = value;", Kind.ExportAssignment, "TS1120")]
    [InlineData("export export { value };", Kind.ExportDeclaration, "TS1193")]
    [InlineData("export * from value;", Kind.ExportDeclaration, "TS1141")]
    [InlineData("class C { public public #x = 1; }", Kind.PropertyDeclaration, "TS18010")]
    [InlineData("class C { abstract abstract m(): number; }", Kind.MethodDeclaration, "TS1244")]
    [InlineData("class C { abstract abstract field: number; }", Kind.PropertyDeclaration, "TS1253")]
    [InlineData("class C { constructor(static static x: number) {} }", Kind.Parameter, "TS1090")]
    [InlineData("class C { constructor(abstract abstract x: number) {} }", Kind.Parameter, "TS1242")]
    [InlineData("function f(in in x: number) {}", Kind.Parameter, "TS1274")]
    [InlineData("readonly readonly const v = 1;", Kind.VariableStatement, "TS1024")]
    [InlineData("class C { @decorator static {} }", Kind.ClassStaticBlockDeclaration, "TS1206")]
    [InlineData("class C { public static {} }", Kind.ClassStaticBlockDeclaration, "TS1184")]
    [InlineData("class C { #x = 1; f() { return #x; } }", Kind.PrivateIdentifier, "TS1451")]
    [InlineData("declare const tag: any; tag?.`expr`;", Kind.TaggedTemplateExpression, "TS1358")]
    public async Task InvalidDeclarationsAndExpressionsReachTheChecker(string text, object kind, string code)
    {
        var source = new TypeScriptSourceFile("a.ts", "const value = 1; " + text + " const after = value;");
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([source], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.NotNull(Assert.Single(parsed.Trees));
        Assert.Contains(SymbolLocator.Preorder(Assert.Single(parsed.Files)), n => n.Kind == (Kind)kind);

        var analysis = TypeScriptCompiler.Analyze([source]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal("value", analysis.SymbolAt("a.ts", source.Text.LastIndexOf("value", StringComparison.Ordinal))?.Name);
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [source], "a.ts", []));
        Assert.Null(result.Image);
        if (code == "TS1142")
        {
            Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS1142");
            Assert.DoesNotContain(result.Diagnostics.Items, d => d.ExternalCode == "TS2304");
        }
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TypedCatchInitializerCannotReachLowering()
    {
        var source = new TypeScriptSourceFile("a.ts", "try {} catch (e: unknown = 1) {}");
        Assert.Empty(TypeScriptCompiler.Analyze([source]).Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [source], "a.ts", []));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message.Contains("initializer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EscapeInAKeywordPropertyNameResolvesAndRuns()
    {
        const string text = "class A { \\u{69}n: number = 1; } const value = new A().in;";
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        var property = Assert.Single(analysis.Symbols, symbol => symbol.Name == "in");
        Assert.Same(property, analysis.SymbolAt("a.ts", text.LastIndexOf("in", StringComparison.Ordinal)));
        var run = await Toolchain.CompileAndRunAsync(text + " console.log(value);");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public void ALineBreakCanEndAPropertyNamedLikeAModifier()
    {
        const string text = "class A { public\n private value = 1; }";
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        Assert.DoesNotContain(analysis.Diagnostics.Items, d => d.ExternalCode == "TS1028");
        Assert.Contains(analysis.Symbols, symbol => symbol.Name == "public");
        Assert.Contains(analysis.Symbols, symbol => symbol.Name == "value");
    }
}
