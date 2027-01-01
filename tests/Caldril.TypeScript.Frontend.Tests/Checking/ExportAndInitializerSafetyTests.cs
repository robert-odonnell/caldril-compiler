namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ExportAndInitializerSafetyTests
{
    private const string Shadowed = """
        const x = 1
        class C {
            p = x
            constructor(x: string) { }
        }
        """;

    // An erased export still has to resolve.
    // The first case is compiler/duplicateErrorNameNotFound.ts at 502a981.
    [Theory]
    [InlineData("type RoomInterfae = {};\n\nexport type {\n    RoomInterface\n}", "RoomInterface", "TS2552")]
    [InlineData("type RoomInterfae = {}; export type { RoomInterface as Room };", "RoomInterface", "TS2552")]
    [InlineData("export type { MissingDeclaration };", "MissingDeclaration", "TS2304")]
    public async Task MissingLocalTypeExportsBlockModuleCreation(string text, string name, string code)
    {
        var source = new TypeScriptSourceFile("main.ts", text);
        var compilation = await Toolchain.CompileWithRuntimeAsync(new("example", [source], source.Path, []));
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items, item => item.ExternalCode == code);
        Assert.Equal(text.IndexOf(name, StringComparison.Ordinal), error.Span.Start);
        Assert.Equal(name.Length, error.Span.Length);
        if (code == "TS2552")
            Assert.Contains("RoomInterfae", error.Message, StringComparison.Ordinal);
    }

    // Standard fields cannot see constructor locals.
    [Fact]
    public async Task ConstructorParameterAloneCannotSupplyAFieldInitializer()
    {
        const string text = "class C { p = parameterOnly; constructor(parameterOnly: string) {} }";
        var result = await Toolchain.CompileWithRuntimeAsync(new("example", [new("main.ts", text)], "main.ts", []));
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items, item => item.ExternalCode == "TS2304");
        Assert.Equal(text.IndexOf("parameterOnly", StringComparison.Ordinal), error.Span.Start);
    }

    // compiler/classMemberInitializerScoping2.ts is valid under the profile's standard field semantics.
    [Fact]
    public async Task StandardFieldsKeepTheOuterBindingEvenWithASameNamedParameter()
    {
        var source = new TypeScriptSourceFile("main.ts", Shadowed);
        var analysis = TypeScriptCompiler.Analyze([source]);
        Assert.Empty(analysis.Diagnostics.Items);
        var outer = analysis.SymbolAt(source.Path, Shadowed.IndexOf('x'));
        Assert.NotNull(outer);
        Assert.Same(outer, analysis.SymbolAt(source.Path, Shadowed.IndexOf("= x", StringComparison.Ordinal) + 2));
        var compilation = await Toolchain.CompileWithRuntimeAsync(new("example", [source], source.Path, []));
        Assert.False(compilation.Diagnostics.HasErrors, string.Join("\n", compilation.Diagnostics.Items));
        Assert.NotNull(compilation.Image);
    }

    [Theory]
    [InlineData("ES2017", false, true)]
    [InlineData("ES2017", true, true)]
    [InlineData("ESNext", false, true)]
    [InlineData("ESNext", true, false)]
    [InlineData("ES2022", null, false)]
    public void OnlyDownlevelFieldsDiagnoseConstructorCapture(string target, bool? useDefineForClassFields, bool capture)
    {
        var result = NativeProgramTests.Check(new { target, useDefineForClassFields, strict = false }, ("/main.ts", Shadowed));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts");
        if (!capture)
        {
            Assert.Empty(errors);
            return;
        }
        var diagnostic = Assert.Single(errors);
        Assert.Equal(2301, diagnostic[1].GetInt32());
        var start = Shadowed.IndexOf("= x", StringComparison.Ordinal) + 2;
        Assert.Equal(start, diagnostic[2].GetInt32());
        Assert.Equal(start + 1, diagnostic[3].GetInt32());
    }

    [Fact]
    public void DownlevelDiagnosticsDistinguishTypeQueriesAndMissingThis()
    {
        const string source = """
            class C { a = x; b: typeof x; constructor(x: number) {} }
            class D { a = x; b: typeof x; constructor(public x: number) {} }
            """;
        var result = NativeProgramTests.Check(new { target = "ES2015", strict = false }, ("/main.ts", source));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts");
        Assert.Equal([2301, 2844, 2663, 2844], errors.Select(row => row[1].GetInt32()));
    }
}
