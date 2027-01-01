namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class DefaultParameterPrintingTests
{
    private static (string[] Types, string[] Signatures) Print(string source, bool strictNullChecks = true)
    {
        var program = NativeProgramTests.Check(new { noLib = true, strictNullChecks }, ("/main.ts", source));
        Assert.DoesNotContain(program.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return (facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()!).ToArray(),
            facts.GetProperty("signatures").EnumerateArray().Select(row => row[4].GetString()!).ToArray());
    }

    // compiler/defaultParameterAddsUndefinedWithStrictNullChecks.ts
    [Theory]
    [InlineData(true, "string | undefined")]
    [InlineData(false, "string")]
    public void ADefaultBeforeARequiredArgumentChangesTheCallTypeOnly(bool strictNullChecks, string expected)
    {
        var (types, signatures) = Print("""
            function f(x = "default", n: number): string { return x; }
            f(undefined, 1);
            """, strictNullChecks);
        Assert.Contains($"(x: {expected}, n: number) => string", types);
        Assert.Equal($"(x: {expected}, n: number): string", Assert.Single(signatures));
    }

    [Fact]
    public void TrailingDefaultsStayOptionalAndExplicitUndefinedIsNotRepeated()
    {
        var (types, _) = Print("""
            function f(x: string | undefined = "", n: number, tail = 0): void {}
            """);
        Assert.Contains("(x: string | undefined, n: number, tail?: number) => void", types);
    }

    // transpile/declarationFunctionDeclarations.ts
    [Fact]
    public void CallbackAndUnionAnnotationsKeepTheirPrecedence()
    {
        var (types, _) = Print("""
            function f(cb: (n: number) => number = n => n, x: string | number = 1, y: number): void {}
            """);
        Assert.Contains("(cb: ((n: number) => number) | undefined, x: string | number | undefined, y: number) => void", types);
    }

    // compiler/isolatedDeclarationsAddUndefined.ts
    [Fact]
    public void AnAssertedAliasCanAlreadyIncludeUndefined()
    {
        var (types, _) = Print("""
            type T = number;
            type Maybe = number | undefined;
            function f(x = 1 as T, y = undefined as Maybe, z: number): void {}
            """);
        Assert.Contains("(x: T | undefined, y: Maybe, z: number) => void", types);
    }

    // compiler/isolatedDeclarationsAddUndefined.ts, file3.ts
    [Fact]
    public void ADefaultedIntersectionChecksEveryWrittenConstituentBeforeReduction()
    {
        var (types, _) = Print("""
            type T = number;
            const a = (p = undefined as unknown & (T | undefined), required: number): void => {};
            const b = (p = undefined as (number | undefined) & (T | undefined), required: number): void => {};
            """);
        Assert.Contains("(p: (unknown & (T | undefined)) | undefined, required: number) => void", types);
        Assert.Contains("(p: (number | undefined) & (T | undefined), required: number) => void", types);
    }

    [Fact]
    public void AnInstantiatedCallUsesTheInferredTypeInsteadOfTheTypeParameterName()
    {
        var (_, signatures) = Print("""
            function f<T>(x: T = undefined!, y: T): T { return x; }
            f<string>(undefined, "a");
            """);
        Assert.Equal("(x: string | undefined, y: string): string", Assert.Single(signatures));
    }

    // declFileRestParametersOfFunctionAndFunctionType.ts and collisionRestParameterInType.ts
    [Fact]
    public void CopiedSignatureFillsInAnyWithoutInferringAnArrayForRest()
    {
        var result = NativeProgramTests.Check(new { noLib = true, strict = false }, ("/main.ts", """
            interface Array<T> { length: number }
            function f(...args) {}
            function g(callback: (...args) => void) {}
            function h(callback: { (...args): void }) {}
            function i(callbacks: { (x): number }[]) {}
            """));
        var types = result.GetProperty("files")[0].GetProperty("facts").GetProperty("types")
            .EnumerateArray().Select(row => row[3].GetString()!).ToArray();
        Assert.Contains("(...args: any[]) => void", types);
        Assert.Contains("(callback: (...args: any) => void) => void", types);
        Assert.Contains("(callback: { (...args: any): void; }) => void", types);
        Assert.Contains("(callbacks: { (x: any): number; }[]) => void", types);
    }

    // compiler/declarationEmitResolveTypesIfNotReusable.ts
    [Fact]
    public void CopiedTypeQueriesKeepTheirWrittenPostfixParentheses()
    {
        var (types, _) = Print("""
            const a = { x: 1 };
            function f(left: typeof a['x'], right: (typeof a)['x']) {}
            """);
        Assert.Contains("(left: typeof a['x'], right: (typeof a)['x']) => void", types);
    }
}
