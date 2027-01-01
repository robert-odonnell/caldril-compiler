using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class CheckedGrammarTests
{
    // The parser consumes an unquoted constructor as a constructor
    // declaration. A quoted field parses and is rejected by checkGrammarProperty.
    [Theory]
    [InlineData("class C { constructor: number = 1; }", 21)]
    [InlineData("class C { static constructor = 1; }", 29)]
    [InlineData("class C { constructor; }", 21)]
    [InlineData("class C { constructor? : number; }", 21)]
    public void AnUnquotedConstructorNeedsAnOpeningParenthesis(string text, int start)
    {
        var diagnostics = new DiagnosticBag();
        SyntaxParser.Parse(new SourceId(1), text, diagnostics);
        var first = diagnostics.Freeze().Items[0];
        Assert.Equal("TS1005", first.ExternalCode);
        Assert.Equal("'(' expected.", first.Message);
        Assert.Equal(new SourceSpan(new SourceId(1), start, 1), first.Span);
    }

    [Theory]
    [InlineData("'constructor'")]
    [InlineData("\"constructor\"")]
    [InlineData("'constr\\u0075ctor'")]
    public async Task AQuotedConstructorFieldIsCheckedAfterParsing(string name)
    {
        var text = "class C { " + name + ": number = 1; }";
        var source = new TypeScriptSourceFile("main.ts", text);
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([source], diagnostics);
        Assert.NotNull(Assert.Single(parsed.Trees));
        Assert.Empty(diagnostics.Freeze().Items);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        foreach (var snapshot in new[] { analysis.Diagnostics, result.Diagnostics })
        {
            var first = snapshot.Items[0];
            Assert.Equal("TS18006", first.ExternalCode);
            Assert.Equal("Classes may not have a field named 'constructor'.", first.Message);
            Assert.Equal(new SourceSpan(new SourceId(1), 10, name.Length), first.Span);
        }
    }

    [Theory]
    [InlineData("class C { constructor() {} }")]
    [InlineData("class C { ['constructor'] = 1; }")]
    [InlineData("interface C { constructor: number; }")]
    public void OtherConstructorNamesAreLegalInTypeScript(string text) =>
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);

    // Profile §1, rule 4. Grammar diagnostics from a well-formed AST must
    // also be visible to analysis and cannot depend on a profile refusal.
    [Theory]
    [InlineData("function f(...x: number[] /*,*/,) {}", "TS1013", ",")]
    [InlineData("const [...x,] = [1];", "TS1013", ",")]
    [InlineData("const {...x,} = {};", "TS1013", ",")]
    [InlineData("let x: number[]; [...x,] = [1];", "TS1013", ",")]
    [InlineData("let x: {}; ({...x,} = {});", "TS1013", ",")]
    [InlineData("interface A { [key: string /* hi */,]: number; }", "TS1025", ",")]
    [InlineData("function f() { new.targ; }", "TS17012", "targ")]
    [InlineData("const x = new.target;", "TS17013", "new.target")]
    [InlineData("import.foo;", "TS17012", "foo")]
    [InlineData("import.foo();", "TS18061", "foo")]
    public async Task AGrammarErrorHasThePinnedLocation(string text, string code, string token)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var analysis = TypeScriptCompiler.Analyze([source]);
        var expected = Assert.Single(analysis.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal(text.LastIndexOf(token, StringComparison.Ordinal), expected.Span.Start);
        Assert.Equal(token, text[expected.Span.Start..expected.Span.End]);
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "project", source.Path, [], (source.Path, source.Text));
        Assert.Null(result.Image);
        var actual = Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == code);
        Assert.Equal((expected.Span.Start, expected.Span.End), (actual.Span.Start, actual.Span.End));
        if (code is "TS17012" or "TS17013")
            Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("does not know how it was called", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("function f(x: number,) { return x; }")]
    [InlineData("declare function f(...x: number[],): void;")]
    [InlineData("const [x,] = [1]; const { y, } = { y: 1 };")]
    [InlineData("function f(...args: number[] /*,*/) { return args; }")]
    public void OrdinarySeparatorsAndAmbientRestParametersAreAllowed(string text) =>
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);

    [Theory]
    [InlineData("commonjs", "/a.ts", 1343)]
    [InlineData("es2015", "/a.ts", 1343)]
    [InlineData("node16", "/a.cts", 1470)]
    [InlineData("nodenext", "/a.ts", 1470)]
    [InlineData("node18", "/a.mts", 0)]
    [InlineData("system", "/a.ts", 0)]
    [InlineData("es2020", "/a.ts", 0)]
    public void ImportMetaChecksTheEffectiveFileFormat(string module, string path, int code)
    {
        const string text = "const data = import.meta;";
        var result = NativeProgramTests.Check(new { noLib = true, module }, (path, text));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() is 1343 or 1470);
        if (code == 0)
            Assert.Empty(errors);
        else
        {
            var error = Assert.Single(errors);
            Assert.Equal(code, error[1].GetInt32());
            Assert.Equal("import.meta", text[error[2].GetInt32()..error[3].GetInt32()]);
        }
    }
}
