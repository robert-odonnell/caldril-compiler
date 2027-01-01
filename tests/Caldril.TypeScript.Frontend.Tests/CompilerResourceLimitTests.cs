using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class CompilerResourceLimitTests
{
    [Theory]
    [InlineData("const x = ", "1+", "1", "", ";")]
    [InlineData("const x = ", "(", "1", ")", ";")]
    [InlineData("const x = ", "[", "1", "]", ";")]
    [InlineData("const x = ", "{x:", "1", "}", ";")]
    [InlineData("function f(x: number) { return x; } const x = ", "f(", "1", ")", ";")]
    [InlineData("const x = ", "true ? 1 : ", "1", "", ";")]
    [InlineData("const f = ", "() => ", "1", "", ";")]
    [InlineData("type A<T> = T[]; type X = ", "A<", "number", ">", ";")]
    [InlineData("type X = ", "(number | ", "string", ")", ";")]
    public async Task DeepSyntaxStopsWithAParseDiagnostic(string prefix, string open, string value, string close, string suffix)
    {
        const int depth = 19_999;
        var source = prefix + string.Concat(Enumerable.Repeat(open, depth)) + value + string.Concat(Enumerable.Repeat(close, depth)) + suffix;
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", source));
        Assert.False(result.Succeeded);
        var diagnostic = Assert.Single(result.Diagnostics.Items, d => d.Code == DiagnosticCode.ParserNestingLimit);
        Assert.Equal(DiagnosticRefusal.Limit, diagnostic.Refusal);
        Assert.StartsWith("The Parse stage", diagnostic.Message, StringComparison.Ordinal);
        Assert.Equal("main.ts", Assert.Single(result.SourcePaths));
    }

    [Fact]
    public async Task RepeatedPostfixTypesStopAtAFrontendBudget()
    {
        var source = "type Matrix = number" + string.Concat(Enumerable.Repeat("[]", 4096)) + ";";
        var result = await Toolchain.CompileAsync(source);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.ParserNestingLimit, diagnostic.Code);
        Assert.Matches("^The (Parse|AstBuilder) stage cannot represent this program", diagnostic.Message);
    }

    [Fact]
    public async Task WideArraysAndFlatUnionsFitTheStackBudget()
    {
        const int width = 1024;
        var source = "type N = " + string.Join(" | ", Enumerable.Repeat("number", width)) +
            "; const xs: N[] = [" + string.Join(",", Enumerable.Repeat("1", width)) + "]; console.log(xs.length);";
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("1024", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task CachedArrayAliasesRespectTheStructuralTypeBudget()
    {
        var aliases = string.Concat(Enumerable.Range(1, 256).Select(i => $"type T{i} = T{i - 1}[];\n"));
        var result = await Toolchain.CompileAsync("type T0 = number;\n" + aliases + "const xs: T256 = [];");
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.False(result.Succeeded);
        Assert.Equal(DiagnosticCode.HirLoweringError, diagnostic.Code);
        Assert.Equal(DiagnosticRefusal.Limit, diagnostic.Refusal);
        Assert.Equal("The HIL stage cannot represent this program: Type nesting exceeds the storage depth limit.", diagnostic.Message);
    }

    [Fact]
    public async Task ShallowDeclarationsCanExhaustTheCheckersStack()
    {
        const int depth = 12_000;
        var aliases = string.Concat(Enumerable.Range(0, depth).Select(i => $"type T{i} = T{i + 1};\n"));
        var source = aliases + $"type T{depth} = number; const x: T0 = 1;";
        // This chain is legal TypeScript. An optimized checker can resolve
        // it on the test host's default stack. Constrain the actual stack
        // of the synchronous compile to exercise the checker's stack probe.
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var completion = new TaskCompletionSource<TypeScriptCompilation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                completion.SetResult(Toolchain.Compile("program", source, runtime));
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }, maxStackSize: 1024 * 1024);
        worker.Start();
        var result = await completion.Task;
        Assert.False(result.Succeeded);
        Assert.Null(result.Image);
        Assert.True(result.LimitExceeded);
        var diagnostic = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(DiagnosticCode.CompilationLimit, diagnostic.Code);
        Assert.Equal(DiagnosticRefusal.Limit, diagnostic.Refusal);
        Assert.StartsWith("This source was not analyzed: Insufficient stack", diagnostic.Message, StringComparison.Ordinal);
    }
}
