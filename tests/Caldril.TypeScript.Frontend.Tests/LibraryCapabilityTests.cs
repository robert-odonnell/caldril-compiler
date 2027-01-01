using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LibraryCapabilityTests
{
    // Metadata inspection checks the source. A missing lowering is reported when building an image.
    [Theory]
    [InlineData("function f(x: unknown) { return Promise.reject(x); }")]
    [InlineData("console.log(typeof JSON);")]
    [InlineData("async function f() { return await Promise.resolve(1).then<string>(); }")]
    [InlineData("function f(x: Uint8Array | Float64Array) { x.keys(); }")]
    public async Task InspectionAcceptsStandardLibrarySignatures(string source)
    {
        var result = await InspectAsync(source);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Null(result.Image);
        Assert.All(TypeScriptCompiler.Analyze([new("input.ts", source)]).Diagnostics.Items,
            entry => Assert.Equal(DiagnosticRefusal.None, entry.Refusal));
    }

    [Theory]
    [InlineData("console.log(await Promise.resolve(1)['then'](v => v));", "1")]
    [InlineData("console.log(Number['parseInt']('12', 10));", "12")]
    [InlineData("const m = new Map([[1, 2]]); const n = m['size']; console.log(n);", "1")]
    [InlineData("const m = new Map([['a', 2]]); const key = 'get'; console.log(m[key]('a'));", "2")]
    [InlineData("function f<T extends Error>(e: T) { return e['message']; } console.log(f(new Error('m')));", "m")]
    [InlineData("const a: [Map<string, number>] = [new Map([['a', 1]])]; console.log(Object.fromEntries(...a).a);", "1")]
    public async Task LibraryOperationsUseComputedKeysAndSpreadArguments(string source, string expected)
    {
        Assert.Empty((await InspectAsync(source)).Diagnostics.Items);
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task TakingParseIntAsAValueNeedsALowering()
    {
        const string source = "const f = Number['parseInt'];";
        Assert.Empty((await InspectAsync(source)).Diagnostics.Items);
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.StartsWith("Caldril cannot yet compile `Number.parseInt`.", error.Message);
        Assert.Equal("Number['parseInt']", source[error.Span.Start..error.Span.End]);
    }

    [Fact]
    public async Task AMemberIsReadByAKeyWhereTheKeyNamesIt()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Failure extends Error { code = 4; }
            interface Step { then: number }
            const failure = new Failure("m"), step: Step = { then: 2 }, sizes: Record<string, number> = { size: 1 };
            console.log(failure["message"], failure["code"], step["then"], sizes["size"]);
            console.log(globalThis["Math"]["max"](1, 2), JSON["stringify"](1));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("m 4 2 1\n2 1\n", run.StandardOutput);
    }

    [Fact]
    public async Task InspectionReportsIndependentViolationsInOneFile()
    {
        var result = await InspectAsync("""
            function refuse(x: unknown) { Promise.reject(x); }
            function take(value: any) { return value.n; }
            const map = [1].map;
            """);
        Assert.Null(result.Image);
        Assert.All(result.Diagnostics.Items, d => Assert.Equal(DiagnosticRefusal.OutOfProfile, d.Refusal));
        Assert.Collection(result.Diagnostics.Items,
            d => Assert.StartsWith("Ignoring a promise without handling it is not in Caldril at level 4.", d.Message),
            d => Assert.StartsWith("Using a value of type `any` without narrowing it is not in Caldril at level 4.", d.Message),
            d => Assert.StartsWith("Taking a method that uses `this` off its receiver is not in Caldril at level 4.", d.Message));
    }

    // CMP-HIL-006(14) excludes specific conversions, not every generic join.
    [Theory]
    [InlineData("console.log(render([1, 2]));", "1,2")]
    [InlineData("function forward<U>(value: U) { return render([value]); } console.log(forward({ n: 1 }));", "[object Object]")]
    [InlineData("const f = render; console.log(f([1, 2]));", "1,2")]
    public async Task GenericJoinWorksDirectlyAndThroughAnotherFunction(string use, string expected)
    {
        string source = "function render<T>(xs: T[]) { return xs.join(); } " + use;
        var result = await InspectAsync(source);
        Assert.Empty(result.Diagnostics.Items);
        Assert.Null(result.Image);
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ALocalOperationWithTheSameSpellingIsOrdinaryCode()
    {
        var result = await InspectAsync("""
            function use(Promise: { reject(x: unknown): void }, JSON: { stringify(x: unknown): string }) {
                Promise.reject(1);
                return JSON.stringify(undefined);
            }
            """);
        Assert.False(result.Diagnostics.HasErrors, string.Join("\n", result.Diagnostics.Items));
        Assert.Null(result.Image);
    }

    private static async Task<TypeScriptCompilation> InspectAsync(string source) =>
        await Toolchain.CompileWithRuntimeAsync(new("libraryChecks", [new("input.ts", source)], "input.ts", []), metadataOnly: true);
}
