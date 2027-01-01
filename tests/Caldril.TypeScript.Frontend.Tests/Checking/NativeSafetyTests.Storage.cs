using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // A destination can select storage only after
    // TypeScript's own generic inference has accepted the program.
    [Fact]
    public async Task InferenceErrorsRemainVisibleAcrossFilesAndDirectives()
    {
        const string source = """
            import { pair } from "./pair.ts";
            // @ts-expect-error
            const values: (number | string)[] = pair(1, "s");
            """;
        const string pair = "export function pair<T>(left:T, right:T):T[] {return [left, right];}";
        var files = new[] { new { path = "main.ts", text = source }, new { path = "pair.ts", text = pair } };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.False(result.EnteredLowering);
        var start = source.IndexOf("\"s\"", StringComparison.Ordinal);
        Assert.Equal(new object[] { "main.ts", 2345, start, start + 3 }, Assert.Single(result.CheckerErrors!));
        Assert.Equal("TS2345", Assert.Single(result.Diagnostics).TsCode);
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", source), new("pair.ts", pair)]).Diagnostics.Items);
    }

    [Theory]
    [InlineData("async function f<T>(x:Promise<T>) { return await x; } await f(Promise.resolve(42));")]
    [InlineData("async function f<T>(x:Promise<T>):Promise<unknown> { return await x; }")]
    [InlineData("async function f<T>(x:Promise<T>) { const v=await x; return {value:v}; } await f(Promise.resolve(42));")]
    [InlineData("function pair<T>(a:T,b:T):T[]{return [a,b];} const r:(number|string)[]=pair<number|string>(1,'s');")]
    [InlineData("function wrap<T>(a:T):T[]{return [a];} const r:(number|string)[]=wrap(1);")]
    public async Task ValidGenericResultsRetainTheirStorage(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", text));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }
}
