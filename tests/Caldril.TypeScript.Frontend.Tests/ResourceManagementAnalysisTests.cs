namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ResourceManagementAnalysisTests
{
    private static readonly string[] DisposalErrors = ["TS2741", "TS2850", "TS2851", "TS2850", "TS2851"];

    private static TypeScriptAnalysis Analyze(string source) =>
        TypeScriptCompiler.Analyze([new("app.ts", source)]);

    [Fact]
    public void AResourceTypeTestConsumesTheExpectedDiagnostic()
    {
        var result = Analyze("""
            export {};
            declare function getAsync(): AsyncDisposable;
            // @ts-expect-error An async-only resource cannot be disposed synchronously.
            using first = getAsync();
            await using second = getAsync();
            """);
        Assert.Empty(result.Diagnostics.Items);
    }

    [Fact]
    public void SyncAndAsyncResourcesRetainTheirOwnTypes()
    {
        const string source = """
            export {};
            using a = null, b = undefined, c = { n: 1, [Symbol.dispose]() {} };
            await using d = c;
            const count = d.n;
            async function task<T extends Disposable>(items: T[], asyncItems: AsyncDisposable[]) {
                for (using resource of items) { const copy: T = resource; }
                for await (using value of items) { value[Symbol.dispose](); }
                for await (await using x of asyncItems) { await x[Symbol.asyncDispose](); }
                await using handle = { async [Symbol.asyncDispose]() {} };
            }
            """;
        var result = Analyze(source);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Equal("number", result.TypeAt("app.ts", source.IndexOf("count", StringComparison.Ordinal))?.Display);
    }

    [Fact]
    public void InvalidResourcesAreDiagnosedAtTheirInitializers()
    {
        const string source = """
            export {};
            declare function getAsync(): AsyncDisposable;
            using a = getAsync();
            using b = false;
            await using c = 123;
            using d = { [Symbol.dispose](arg: number) {} };
            await using e = { [Symbol.asyncDispose]() {} };
            """;
        var errors = Analyze(source).Diagnostics.Items;
        Assert.Equal(DisposalErrors, errors.Select(e => e.ExternalCode));
        Assert.Equal(source.LastIndexOf("getAsync", StringComparison.Ordinal), errors[0].Span.Start);
        Assert.Contains("Did you mean to use 'await using'?", errors[0].Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("using {x} = {x: 1};", "TS1492")]
    [InlineData("for (using x in {}) {}", "TS1493")]
    [InlineData("export {}; for (await using x in {}) {}", "TS1494")]
    [InlineData("export using x = null;", "TS1491")]
    [InlineData("declare await using x: null;", "TS1495")]
    [InlineData("declare namespace N { using x: null; }", "TS1545")]
    [InlineData("declare namespace N { await using x: null; }", "TS1546")]
    [InlineData("switch (1) { case 1: using x = null; }", "TS1547")]
    [InlineData("export {}; switch (1) { default: await using x = null; }", "TS1548")]
    [InlineData("function f() { await using x = null; }", "TS2852")]
    [InlineData("await using x = null;", "TS2853")]
    [InlineData("class A { static { await using x = null; } }", "TS18054")]
    [InlineData("using x: null;", "TS1155")]
    public void ChecksDeclarationContext(string source, string code) =>
        Assert.Equal(code, Assert.Single(TypeScriptCompiler.Analyze(
            [new("app.ts", source)], AnalysisFixtures.Scripts).Diagnostics.Items).ExternalCode);

    [Fact]
    public void ReplacementLibraryProvidesTheProtocols()
    {
        const string globals = """
            interface Array<T> { length: number; [n: number]: T; }
            interface Boolean {} interface Function {} interface CallableFunction extends Function {}
            interface NewableFunction extends Function {} interface IArguments {} interface Number {}
            interface Object {} interface RegExp {} interface String { length: number; }
            """;
        const string protocols = """
            interface Disposable { close(): void; }
            interface AsyncDisposable { finish(): void; }
            """;
        TypeScriptSourceFile input = new("app.ts", """
            export {};
            using a = { close() {} };
            await using b = { finish() {} };
            """);
        var missing = new TypeScriptAnalysisOptions([new("custom.d.ts", globals)]);
        var errors = TypeScriptCompiler.Analyze([input], missing).Diagnostics.Items;
        Assert.Equal(2, errors.Length);
        Assert.All(errors, error => Assert.Equal("TS2318", error.ExternalCode));
        Assert.Contains(errors, error => error.Message.Contains("'Disposable'", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Message.Contains("'AsyncDisposable'", StringComparison.Ordinal));

        var supplied = new TypeScriptAnalysisOptions([new("custom.d.ts", globals + protocols)]);
        Assert.Empty(TypeScriptCompiler.Analyze([input], supplied).Diagnostics.Items);
        Assert.Equal(2, Analyze(input.Text).Diagnostics.Items.Length);
    }
}
