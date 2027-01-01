using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ObjectSpreadDiagnosticTests
{
    [Theory]
    [InlineData("[key]: 1, ...indexed", true)]
    [InlineData("...indexed, [key]: 1", true)]
    [InlineData("[key]: 1, ...indexed, plain: 2", false)]
    [InlineData("...indexed, plain: 2, ...indexed, [key]: 1", false)]
    [InlineData("...empty, [key]: 1", false)]
    public void ComputedSymbolIndexesBelongToTheirOwnStretchOfMembers(string members, bool hasSymbolIndex)
    {
        var text = "declare const key: symbol, indexed: { [k: symbol]: number }, empty: {}; const value = { " + members + " };";
        var diagnostics = new DiagnosticBag();
        var program = ParsedSources.ParseForAnalysis([new("/main.ts", text)], diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        program.Bind();
        var checker = new Checker(program.Files, new CompilerOptions { Target = "ESNext", Strict = true }, moduleHost: new(_ => null));
        var file = program.Files[0];
        Assert.Empty(checker.GetDiagnostics(file));
        var literal = Assert.Single(TypeWriter.Nodes(file), node => node.Kind == Kind.ObjectLiteralExpression);
        var type = checker.GetTypeAtLocation(literal);
        var index = checker.GetIndexInfoOfType(type, checker.EsSymbolType);
        Assert.Equal(hasSymbolIndex, index is not null);
        if (index is not null)
            Assert.Same(checker.NumberType, index.ValueType);
    }

    // Profile §1, rule 4. An error even in an unused literal prevents emission.
    [Theory]
    [InlineData("const base = { x: 1, y: 2 }; const lit = { x: 3, ...base };", "TS2783", "x: 3")]
    [InlineData("const lit = { ...42 };", "TS2698", "...42")]
    public async Task InvalidSpreadsStopBothAnalysisAndCompilation(string text, string code, string span)
    {
        var file = new TypeScriptSourceFile("main.ts", text);
        var error = Assert.Single(TypeScriptCompiler.Analyze([file]).Diagnostics.Items);
        Assert.Equal(code, error.ExternalCode);
        Assert.Equal(span, text[error.Span.Start..error.Span.End]);
        if (code == "TS2783")
        {
            var note = Assert.Single(error.Notes);
            Assert.Equal("...base", text[note.Span.Start..note.Span.End]);
            Assert.Equal("This spread always overwrites this property.", note.Message);
        }

        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "program", file.Path, [], (file.Path, file.Text));
        Assert.Null(compilation.Image);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(span, text[diagnostic.Span.Start..diagnostic.Span.End]);
    }

    // compiler/spreadUnionPropOverride.ts and conformance/types/spread/spreadDuplicate.ts
    [Fact]
    public void OnlyAnExplicitPropertyOverwrittenInEveryUnionArmIsAnError()
    {
        const string text = """
            declare const partial: { x: number } | { y: string };
            declare const maybe: { x: string } | undefined;
            declare const optional: { x?: number };
            declare const definite: { x: string } | { x: number | undefined };
            const a = { x: 1, ...partial };
            const b = { x: 2, ...maybe };
            const c = { x: 3, ...optional };
            const d = { ...definite, ...definite, x: 4 };
            const e = { x: 5, ...optional, ...definite };
            """;
        var error = Assert.Single(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        Assert.Equal("TS2783", error.ExternalCode);
        Assert.Equal("x: 5", text[error.Span.Start..error.Span.End]);
        var note = Assert.Single(error.Notes);
        Assert.Equal(text.LastIndexOf("...definite", StringComparison.Ordinal), note.Span.Start);
    }

    // The strict null setting controls overwrite detection only. Invalid
    // operands still get distinct diagnostics after the first failed spread.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InvalidOperandsDoNotHideLaterErrors(bool strictNullChecks)
    {
        const string text = "const lit = { x: 1, ...42, ...'abc', ...{ x: 2 } };";
        var result = NativeProgramTests.Check(new { noLib = true, strictNullChecks }, ("/main.ts", text));
        var errors = result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[1].GetInt32() is 2698 or 2783)
            .Select(row => (row[1].GetInt32(), text[row[2].GetInt32()..row[3].GetInt32()]));
        (int, string)[] expected = strictNullChecks
            ? [(2783, "x: 1"), (2698, "...42"), (2698, "...'abc'")]
            : [(2698, "...42"), (2698, "...'abc'")];
        Assert.Equal(expected, errors);
    }
}
