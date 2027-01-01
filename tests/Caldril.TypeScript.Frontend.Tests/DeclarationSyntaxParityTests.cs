using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Syntax;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class DeclarationSyntaxParityTests
{
    private static SourceFile Parse(string source)
    {
        var diagnostics = new DiagnosticBag();
        var tree = SyntaxParser.Parse(new SourceId(1), source, diagnostics);
        Assert.Empty(diagnostics.Freeze().Items);
        Assert.NotNull(tree);
        return AstBuilder.Build("input.ts", source, tree);
    }

    [Fact]
    public void HeritageSeparatesTypeNamesFromRuntimeExpressions()
    {
        const string text = "interface I extends N.A<string> {} class C extends N.Base implements N.A<string> {}";
        var statements = Parse(text).Statements();
        var extend = Assert.Single(statements[0].HeritageClausesList!);
        var clauses = statements[1].HeritageClausesList!;
        var baseClass = Assert.Single(clauses[0].TypesList!);
        Assert.Equal(Kind.ExpressionWithTypeArguments, baseClass.Kind);
        Assert.Equal(Kind.PropertyAccessExpression, baseClass.Expression()!.Kind);
        foreach (var clause in new[] { extend, clauses[1] })
        {
            var reference = Assert.Single(clause.TypesList!);
            Assert.Equal(Kind.TypeReference, reference.Kind);
            var qualified = reference.Name()!;
            Assert.Same(reference, qualified.Parent);
            Assert.Equal(Kind.QualifiedName, qualified.Kind);
            Assert.Equal("N", qualified.LeftSlot!.Text);
            Assert.Equal("A", qualified.RightSlot!.Text);
            Assert.Equal(Kind.StringKeyword, Assert.Single(reference.TypeArguments()).Kind);
            Assert.Equal(" N.A<string>", text[reference.Pos..reference.End]);
        }
    }

    [Fact]
    public void ABindingHoleIsAnUnnamedZeroWidthBindingElement()
    {
        const string text = "const [, second] = [1, 2];";
        var list = Assert.Single(Parse(text).Statements()).DeclarationListSlot!;
        var pattern = Assert.Single(list.DeclarationsList!).Name()!;
        var missing = pattern.ElementsList![0];
        Assert.Equal(Kind.BindingElement, missing.Kind);
        Assert.Empty(missing.Children);
        Assert.Null(missing.Name());
        Assert.Equal((7, 7), (missing.Pos, missing.End));
        var analysis = TypeScriptCompiler.Analyze([new("input.ts", text)]);
        Assert.Empty(analysis.Diagnostics.Items);
        Assert.Equal("number", analysis.TypeAt("input.ts", text.IndexOf("second", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public async Task ABindingHoleStillConsumesTheCorrespondingValue()
    {
        var result = await Toolchain.CompileAndRunAsync("const [, second] = [1, 2]; console.log(second);");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("2\n", result.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("class Base {} class D extends Base, {}", "TS1009")]
    [InlineData("class D extends A, implements B, {}", "TS1009")]
    [InlineData("class implements {}", "TS1213")]
    [InlineData("class D extends {}", "TS1097")]
    [InlineData("interface T extends {}", "TS1097")]
    [InlineData("var x,;", "TS1009")]
    [InlineData("const { ...a: b } = {a: 1};", "TS2566")]
    [InlineData("accessor export { V1 };", "TS1275")]
    [InlineData("const obj = { foo(); }", "TS1005")]
    [InlineData("const obj = { [0, 1]: 0 };", "TS1171")]
    [InlineData("interface I { [public a] }", "TS1018")]
    [InlineData("import alias = require(name);", "TS1141")]
    [InlineData("import defer './a';", "TS18117")]
    [InlineData("import source './a';", "TS18111")]
    [InlineData("import<string>", "TS1326")]
    [InlineData("const x = import<string>('./m');", "TS1326")]
    public async Task InvalidGrammarStillBuildsAnAstAndCannotCompile(string source, string expected)
    {
        Assert.NotEmpty(Parse(source).Statements());
        var analysis = TypeScriptCompiler.Analyze([new("input.ts", source)]);
        Assert.Contains(analysis.Diagnostics.Items, error => error.ExternalCode == expected);
        var result = await Toolchain.CompileAsync(source);
        Assert.False(result.Succeeded);
        Assert.DoesNotContain(result.Diagnostics.Items, d => d.Message.Contains("Internal error", StringComparison.Ordinal));
    }
}
