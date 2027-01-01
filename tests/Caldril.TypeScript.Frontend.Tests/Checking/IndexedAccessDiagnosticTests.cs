namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class IndexedAccessDiagnosticTests
{
    [Theory]
    [InlineData("function f<T>(x: T, k: keyof T) { return x[k]; }")]
    [InlineData("function f<T,U>(x: T & U, k: keyof T | keyof U) { return x[k]; }")]
    [InlineData("function f<T,U>(x: T | U, k: keyof (T | U)) { return x[k]; }")]
    [InlineData("class C { public field = 1 } type T<U extends C> = U['field'];")]
    public void AdmissibleKeysRemainValid(string text)
    {
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
    }

    [Theory]
    [InlineData("readonly", "return x[k];")]
    [InlineData("", "x[k] = v;")]
    [InlineData("-readonly", "x[k] = v;")]
    public async Task MappedTypesStillPermitReadsAndMutableWrites(string modifier, string operation)
    {
        var text = $"function f<T,K extends keyof T>(x:{{ {modifier} [P in keyof T]:T[P] }},k:K,v:T[K]) {{ {operation} }}";
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", text)]).Diagnostics.Items);
        var result = await Toolchain.CompileProjectAsync("main.ts", ("main.ts", text));
        Assert.Empty(result.Diagnostics.Items);
        Assert.NotNull(result.Image);
    }
}
