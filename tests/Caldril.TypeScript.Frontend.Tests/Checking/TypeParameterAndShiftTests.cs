using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class TypeParameterAndShiftTests
{
    private static (Checker Checker, SourceFile File) Check(string text)
    {
        var diagnostics = new Caldril.Diagnostics.DiagnosticBag();
        var program = ParsedSources.ParseForAnalysis([new("test.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        return (new Checker(program.Files, new CompilerOptions()), Assert.Single(program.Files));
    }

    [Theory]
    [InlineData("class C<> {}")]
    [InlineData("class C { constructor < > () {} }")]
    [InlineData("class C { constructor< /* empty */ >() {} }")]
    public void EmptyTypeParametersPointToBothBracketsIncludingInteriorTrivia(string source)
    {
        var (checker, file) = Check(source);
        var diagnostic = Assert.Single(checker.GetDiagnostics(file), d => d.Code == 1098);
        Assert.Equal(source.IndexOf('<'), diagnostic.Pos);
        Assert.Equal(source.IndexOf('>') + 1, diagnostic.End);
        Assert.Equal("Type parameter list cannot be empty.", diagnostic.Flatten());
    }

    [Fact]
    public void OmittedAndNonemptyParameterListsStayValid()
    {
        var (checker, file) = Check("class A {} class B<T> { constructor(value: T) {} }");
        Assert.Empty(checker.GetDiagnostics(file));
    }

    [Theory]
    [InlineData("1 << 32", "1 << 0")]
    [InlineData("0xFF_FF_FF_FF >> -123", "0xFF_FF_FF_FF >> -27")]
    [InlineData("1 >>> (100 + 23)", "1 >>> 27")]
    public void EnumMemberOvershiftsAreErrorsEvenInsideParentheses(string expression, string simplified)
    {
        var source = $"enum Flags {{ A = (({expression})), B = 1 << 31 }}";
        var (checker, file) = Check(source);
        var diagnostic = Assert.Single(checker.GetDiagnostics(file), d => d.Code == 6807);
        Assert.Equal(DiagnosticCategory.Error, diagnostic.Category);
        Assert.Equal(expression, source[diagnostic.Pos..diagnostic.End]);
        Assert.Equal($"This operation can be simplified. This shift is identical to `{simplified}`.", diagnostic.Flatten());
    }

    [Theory]
    [InlineData("x <<= 32", "x <<= 0")]
    [InlineData("x >>= -32", "x >>= 0")]
    [InlineData("x >>>= shift", "x >>>= 27")]
    [InlineData("x << 123", "x << 27")]
    public void OrdinaryShiftsAreSuggestionsAndUseTheEvaluatedCount(string expression, string simplified)
    {
        var source = $"const shift = 123; let x = 1; x << 31; {expression};";
        var (checker, file) = Check(source);
        Assert.DoesNotContain(checker.GetDiagnostics(file), d => d.Code == 6807);
        var diagnostic = Assert.Single(checker.GetSuggestionDiagnostics(file), d => d.Code == 6807);
        Assert.Equal(DiagnosticCategory.Suggestion, diagnostic.Category);
        Assert.Equal(expression, source[diagnostic.Pos..diagnostic.End]);
        Assert.Equal($"This operation can be simplified. This shift is identical to `{simplified}`.", diagnostic.Flatten());
    }

    // TypeScript profile §1, rule 4. A TypeScript error anywhere refuses the program.
    // classWithEmptyTypeParameter, parserConstructorDeclaration11 and overshifts.
    [Theory]
    [InlineData("class C<> {}", "TS1098")]
    [InlineData("class C { constructor<>() {} }", "TS1098")]
    [InlineData("enum Flags { Invalid = 1 << 32 }", "TS6807")]
    public async Task AnalysisAndCompilationPublishTheSameCheckerError(string text, string code)
    {
        TypeScriptSourceFile source = new("test.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var expected = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "p", "test.ts", [], (source.Path, source.Text));
        Assert.Null(compilation.Image);
        var actual = Assert.Single(compilation.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(expected.Span.Start, actual.Span.Start);
        Assert.Equal(expected.Span.Length, actual.Span.Length);
    }
}
