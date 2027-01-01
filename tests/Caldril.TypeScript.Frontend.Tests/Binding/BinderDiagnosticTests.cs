using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Binding;

// Binder diagnostics are recorded in traversal order, before comment directives,
// checker diagnostics, diagnostic deduplication and any profile decisions.
public sealed class BinderDiagnosticTests
{
    private static SourceFile Bind(string text)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.ParseForAnalysis([new("a.ts", text)], diagnostics, AnalysisFixtures.Scripts.CompilerOptions);
        Assert.Empty(diagnostics.Freeze().Items);
        parsed.Bind();
        return Assert.Single(parsed.Files);
    }

    [Theory]
    [InlineData("var x; var x;", false)]
    [InlineData("function f(x, x) {}", true)]
    [InlineData("function f([x, x]) {}", true)]
    [InlineData("function f(x, {x}) {}", true)]
    [InlineData("interface I { x(): void; x(n: number): void; }", false)]
    [InlineData("const obj = { x() {}, x() {} };", true)]
    [InlineData("class C { get x() { return 1; } set x(n: number) {} }", false)]
    [InlineData("class C { get x() { return 1; } get x() { return 2; } }", true)]
    public void DeclarationContextDeterminesWhetherNamesMerge(string text, bool duplicate)
    {
        var errors = Bind(text).BindDiagnostics;
        if (!duplicate)
        {
            Assert.Empty(errors);
            return;
        }
        Assert.Equal([text.IndexOf('x'), text.LastIndexOf('x')], errors.Select(error => error.Pos));
        Assert.All(errors, error =>
        {
            Assert.Equal(2300, error.Code);
            Assert.Equal("x", text[error.Pos..error.End]);
        });
    }

    [Theory]
    [InlineData("let eval = 0;", 1100, "eval")]
    [InlineData("eval += 1;", 1100, "eval")]
    [InlineData("++arguments;", 1100, "arguments")]
    [InlineData("eval++;", 1100, "eval")]
    [InlineData("let {x:eval} = {x:1};", 1100, "eval")]
    [InlineData("/*😀*/ with ({}) {}", 1101, "with")]
    [InlineData("/*😀*/ delete /*hi*/ name;", 1102, "name")]
    [InlineData("class C { f(eval: number) {} }", 1210, "eval")]
    [InlineData("let s = '😀'; const static = 1;", 1212, "static")]
    [InlineData("class implements {}", 1213, "implements")]
    [InlineData("export function yield() {}", 1214, "yield")]
    [InlineData("export const arguments = true;", 1215, "arguments")]
    [InlineData("export {}; function await() {}", 1262, "await")]
    [InlineData("label: let x = 1;", 1344, "label")]
    [InlineData("async function f(await: string) {}", 1359, "await")]
    [InlineData("class C { #constructor = true; }", 18012, "#constructor")]
    public void StrictModeUsesTheContextAndOriginalToken(string text, int code, string token)
    {
        var file = Bind(text);
        var error = Assert.Single(file.BindDiagnostics);
        Assert.Same(file, error.File);
        Assert.Equal(code, error.Code);
        Assert.Equal(text.IndexOf(token, StringComparison.Ordinal), error.Pos);
        Assert.Equal(token, text[error.Pos..error.End]);
    }

    [Theory]
    [InlineData("declare function f(yield: string): void;")]
    [InlineData("declare class implements {}")]
    [InlineData("export {}; function f() { const await = 0; }")]
    [InlineData("const {yield: x} = { yield: 1 };")]
    [InlineData("class C { yield() {} private static() {} }")]
    [InlineData("const o = {public: 1}; o.public;")]
    [InlineData("import {yield as value} from './dep'; export {value as static};")]
    public void IdentifierNamesAndNonAwaitContextsRemainLegal(string text) =>
        Assert.Empty(Bind(text).BindDiagnostics);

    [Fact]
    public void BothDefaultExportErrorsPointBackToTheOtherDeclaration()
    {
        const string text = "export default 1; export default 2;";
        var errors = Bind(text).BindDiagnostics;
        Assert.Equal(2, errors.Count);
        Assert.All(errors, error => Assert.Equal(2528, error.Code));
        var next = Assert.Single(errors[0].RelatedInformation!);
        var first = Assert.Single(errors[1].RelatedInformation!);
        Assert.Equal((2753, errors[1].Pos, errors[1].End), (next.Code, next.Pos, next.End));
        Assert.Equal((2752, errors[0].Pos, errors[0].End), (first.Code, first.Pos, first.End));
    }

    [Fact]
    public void AnalysisDeduplicatesAndHonorsDirectivesWithoutChangingRawBindResults()
    {
        const string text = "try {} catch (eval) {}";
        // Both the catch clause and its binding contribute a diagnostic.
        Assert.Equal(2, Bind(text).BindDiagnostics.Count);
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)], AnalysisFixtures.Scripts);
        var error = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == "TS1100");
        Assert.Equal("Invalid use of 'eval' in strict mode.", error.Message);
        const string suppressed = "// @ts-expect-error\n" + text;
        Assert.Equal(2, Bind(suppressed).BindDiagnostics.Count);
        Assert.Empty(TypeScriptCompiler.Analyze([new("a.ts", suppressed)], AnalysisFixtures.Scripts).Diagnostics.Items);
    }

    // spec: CMP-HIL-001(1). Binding errors stop compilation. Preserve
    // independent errors without reporting the same reserved word twice.
    [Theory]
    [InlineData("async function f(await: string) {}", "TS1359")]
    [InlineData("with ({}) {}", "TS1101 TS2410")]
    [InlineData("function f() { with ({}) {} }", "TS1101 TS2410")]
    [InlineData("async function f() { with ({}) {} }", "TS1101 TS1300 TS2410")]
    public async Task CompilationPreservesTheBinderDiagnostics(string text, string codes)
    {
        var analysis = TypeScriptCompiler.Analyze([new("a.ts", text)]);
        var diagnostics = await CompileDiagnostics.CheckAsync(text);
        Assert.Equal(codes.Split(' '), diagnostics.Items.Select(d => d.ExternalCode));
        foreach (var error in diagnostics.Items)
        {
            Assert.Contains(analysis.Diagnostics.Items, d =>
                d.ExternalCode == error.ExternalCode && d.Span.Start == error.Span.Start && d.Message == error.Message);
            Assert.DoesNotContain(error.Notes, note => note.Message.Contains(error.Message, StringComparison.Ordinal));
        }
    }

    // CMP-SOURCE-009(1). On the HIL route the grammar errors have their own spans.
    [Theory]
    [InlineData("async function f(await: string) {}", "TS1359", 17, 22, "Identifier expected. 'await' is a reserved word that cannot be used here.")]
    [InlineData("with ({}) {}", "TS1101", 0, 4, "'with' statements are not allowed in strict mode.")]
    [InlineData("async function f() { with ({}) {} }", "TS1300", 21, 25, "'with' statements are not allowed in an async function block.")]
    [InlineData("function f() { with ({}) {} }", "TS2410", 15, 24, "The 'with' statement is not supported. All symbols in a 'with' block will have type 'any'.")]
    public async Task LevelFourPreservesTheBinderError(string text, string code, int start, int end, string message)
    {
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "p", "a.ts", [], ("a.ts", text));
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(message, error.Message);
        Assert.Equal((start, end), (error.Span.Start, error.Span.End));
    }
}
