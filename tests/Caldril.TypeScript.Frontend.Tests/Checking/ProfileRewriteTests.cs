using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Tests.Binding;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ProfileRewriteTests
{
    // A strict comparison narrows one absent value and `!= null` both, in the
    // language checker and in the library view alike.
    [Fact]
    public async Task AbsenceNarrowsAsTypeScriptDoes()
    {
        const string crossed = "function read(x: number | undefined): number { if (x !== null) return x + 1; return 0; }";
        var input = new TypeScriptSourceFile("main.ts", crossed);
        var position = crossed.IndexOf("x +", StringComparison.Ordinal);
        Assert.Equal("TS18048", Assert.Single(TypeScriptCompiler.Analyze([input]).Diagnostics.Items).ExternalCode);
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [input], input.Path, []));
        Assert.Null(result.Image);
        Assert.Equal(position, Assert.Single(result.Diagnostics.Items, d => d.ExternalCode == "TS18048").Span.Start);

        input = new("main.ts", crossed.Replace("!== null", "!= null", StringComparison.Ordinal));
        Assert.Empty(TypeScriptCompiler.Analyze([input]).Diagnostics.Items);
        Assert.Equal("number", ProjectedType(input, position - 1));
        Assert.NotNull((await Toolchain.CompileWithRuntimeAsync(new("p", [input], input.Path, []))).Image);
    }

    // The declared result of split is upstream's, with or without a capture, and
    // the profile's view gives the same type.
    [Theory]
    [InlineData("/ /")]
    [InlineData("/( )?/")]
    public void SplitHasTheDeclaredTypeForEveryPattern(string pattern)
    {
        var source = $"const pieces = 'a b'.split({pattern}); const word: string = pieces[0];";
        var input = new TypeScriptSourceFile("main.ts", source);
        var index = TypeScriptCompiler.Analyze([input]);
        var position = source.IndexOf("pieces", StringComparison.Ordinal);
        Assert.Empty(index.Diagnostics.Items);
        Assert.Equal("string[]", index.TypeAt(input.Path, position)!.Display);
        Assert.Equal("string[]", ProjectedType(input, position));
    }

    // The intrinsic string types are TypeScript's in both views. Where the runtime
    // converts the text otherwise, neither the type nor the error changes.
    [Fact]
    public async Task StringIntrinsicsKeepTypeScriptsMapping()
    {
        const string source = """const e: Lowercase<"AΣ́ AΣ́B İ 1ʰΣ AΣʰ"> = "aς́ aσ́b i̇ 1ʰς aσʰ";""";
        var file = new TypeScriptSourceFile("main.ts", source);
        var diagnostic = Assert.Single(TypeScriptCompiler.Analyze([file]).Diagnostics.Items);
        Assert.Equal(("TS2322", 6, 7), (diagnostic.ExternalCode, diagnostic.Span.Start, diagnostic.Span.End));
        var compiled = await Toolchain.CompileWithRuntimeAsync(new("p", [file], file.Path, []));
        Assert.Null(compiled.Image);
        Assert.Contains(compiled.Diagnostics.Items, d => (d.ExternalCode, d.Message) == ("TS2322", diagnostic.Message));
        file = new("main.ts", """const e: Lowercase<"ABC É"> = "abc é";""");
        Assert.NotNull((await Toolchain.CompileWithRuntimeAsync(new("p", [file], file.Path, []))).Image);
    }

    [Fact]
    public async Task TheDefaultCheckerUsesTheProjectOptionsWithoutExtraProfileRestrictions()
    {
        const string text = "class A { f() {} } class B extends A { f() {} }";
        var file = new TypeScriptSourceFile("main.ts", text);
        Assert.Contains(TypeScriptCompiler.Analyze([file]).Diagnostics.Items, d => d.ExternalCode == "TS4114");
        var settings = new TypeScriptAnalysisOptions(CompilerOptions: CompilerOptions.Profile with { NoImplicitOverride = false });
        Assert.Empty(TypeScriptCompiler.Analyze([file], settings).Diagnostics.Items);
        // spec: CMP-HIL-001(1). Ordinary strict compilation does not require override.
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [file], file.Path, []));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }

    [Fact]
    public async Task OnlyAnalysisConsumesExpectedErrors()
    {
        var file = new TypeScriptSourceFile("main.ts", "// @ts-expect-error\nconst n: number = 'x';");
        Assert.Empty(TypeScriptCompiler.Analyze([file]).Diagnostics.Items);
        var result = await Toolchain.CompileWithRuntimeAsync(new("p", [file], file.Path, []));
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2322");
    }

    private static string ProjectedType(TypeScriptSourceFile input, int offset)
    {
        var diagnostics = new DiagnosticBag();
        var parsed = ParsedSources.Parse([input], diagnostics);
        parsed.Bind();
        var file = Assert.Single(parsed.Files);
        var types = ProfileFixture.Project(file);
        Assert.Empty(types.Errors);
        Assert.Empty(diagnostics.Freeze().Items);
        var name = Assert.Single(SymbolLocator.Preorder(file), n => n.Kind == Kind.Identifier && parsed.Spans.Start(n) == offset);
        return types.Checker.TypeToString(types.Checker.GetTypeAtLocation(name));
    }
}
