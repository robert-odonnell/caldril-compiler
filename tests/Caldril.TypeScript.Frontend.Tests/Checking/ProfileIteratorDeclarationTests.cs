using Caldril.TypeScript.Frontend.Checking;
using Caldril.TypeScript.Frontend.Library;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ProfileIteratorDeclarationTests
{
    [Fact]
    public void ProfileDeclarationsHaveCompatibleBaseInterfaces()
    {
        var file = ProfileLibrary.Instance.File;
        var checker = new Checker([file], CompilerOptions.Profile);
        Assert.DoesNotContain(checker.GetDiagnostics(file), d => d.Code == 2430);
    }

    // Profile §§6 and 10. The default completion allows a generator to
    // finish after its last yield. A declared value still needs a return.
    [Theory]
    [InlineData("", "Generator")]
    [InlineData("", "IterableIterator")]
    [InlineData("async ", "AsyncGenerator")]
    [InlineData("async ", "AsyncIterableIterator")]
    public void GeneratorsDefaultToVoidAndCheckExplicitCompletions(string prefix, string protocol)
    {
        var text = $"{prefix}function* steps(): {protocol}<number> {{ yield 1; }}";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        foreach (var completion in new[] { "number", "unknown" })
        {
            var missing = $"{prefix}function* steps(): {protocol}<number, {completion}> {{ yield 1; }}";
            var errors = TypeScriptCompiler.Analyze([new("main.ts", missing)]).Diagnostics.Items;
            Assert.Equal("TS2355", Assert.Single(errors).ExternalCode);
        }
    }

    [Fact]
    public void GeneratorPreservesYieldResumeAndCompletionTypes()
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", """
            function* steps(): Generator<number, string, number> {
                const resumed: number = yield 2;
                yield resumed;
                return "done";
            }
            const cursor: IterableIterator<number, string, number> = steps();
            const protocol: Iterator<number, string | undefined, number> = cursor;
            const view: IteratorObject<number, string | undefined, number> = steps();
            const first: GeneratorResult<number, string | undefined> = cursor.next();
            const next: GeneratorResult<number, string | undefined> = cursor.next(3);
            const closed: GeneratorResult<number, string> = cursor.return("done");
            """)]);
        Assert.Empty(analysis.Diagnostics.Items);
    }

    [Fact]
    public void AsyncGeneratorPreservesPromisedResultsAndCompletionInput()
    {
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", """
            async function* steps(): AsyncGenerator<number, string, number> {
                const resumed: number = yield 2;
                yield resumed;
                return "done";
            }
            const cursor: AsyncIterableIterator<number, string, number> = steps();
            const protocol: AsyncIterator<number, string | undefined, number> = cursor;
            const view: AsyncIteratorObject<number, string | undefined, number> = steps();
            const first: Promise<GeneratorResult<number, string | undefined>> = cursor.next();
            const next: Promise<GeneratorResult<number, string | undefined>> = cursor.next(3);
            const closed: Promise<GeneratorResult<number, string>> = cursor.return(Promise.resolve("done"));
            """)]);
        Assert.Empty(analysis.Diagnostics.Items);
    }

    // Profile §10. Observing an exhausted iterator does not authorize
    // passing undefined to a numeric return method.
    [Theory]
    [InlineData("Generator<number, number>", "return(undefined)", "TS2345")]
    [InlineData("IterableIterator<number, number>", "return(undefined)", "TS2345")]
    [InlineData("AsyncGenerator<number, number>", "return(undefined)", "TS2345")]
    [InlineData("AsyncIterableIterator<number, number>", "return(undefined)", "TS2345")]
    [InlineData("Generator<number, number>", "return()", "TS2554")]
    [InlineData("AsyncGenerator<number, number>", "return()", "TS2554")]
    [InlineData("Iterator<number>", "return!(1)", "TS2345")]
    [InlineData("AsyncIterator<number>", "return!(1)", "TS2345")]
    public void ReturnStillRequiresAnAcceptedCompletion(string type, string call, string code)
    {
        var text = $"function close(i: {type}) {{ i.{call}; }}";
        var analysis = TypeScriptCompiler.Analyze([new("main.ts", text)]);
        Assert.Contains(analysis.Diagnostics.Items, d => d.ExternalCode == code);
    }
}
