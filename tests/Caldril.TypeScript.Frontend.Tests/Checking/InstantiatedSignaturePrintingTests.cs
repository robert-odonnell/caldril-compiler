namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class InstantiatedSignaturePrintingTests
{
    private static (string[] Types, string[] Signatures) Print(string source)
    {
        const string declarations = """
            interface Array<T> { [n: number]: T; length: number }
            type PropertyKey = string | number | symbol;
            """;
        var program = NativeProgramTests.Check(new { noLib = true, strict = true },
            ("/lib.d.ts", declarations), ("/main.ts", source));
        Assert.DoesNotContain(program.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() == "/main.ts");
        var facts = program.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return (facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()!).ToArray(),
            facts.GetProperty("signatures").EnumerateArray().Select(row => row[4].GetString()!).ToArray());
    }

    // compiler/pipeCallbackInferenceCheckOrder.ts
    [Fact]
    public void ConstructConstraintKeepsItsSyntaxWhileTheReturnedClassIsSpecialized()
    {
        var (types, signatures) = Print("""
            export const categoriesKey = "@effect/error/categories";
            export declare const withCategory: <Categories extends Array<PropertyKey>>(
                ...categories: Categories
            ) => <Args extends Array<any>, Ret, C extends { new (...args: Args): Ret }>(
                C: C
            ) => C & {
                new (...args: Args): Ret & {
                    [categoriesKey]: { [Cat in Categories[number]]: true };
                };
            };
            withCategory("domain");
            withCategory("system", "domain");
            """);
        Assert.Contains("<Categories extends Array<PropertyKey>>(...categories: Categories) => " +
            "<Args extends Array<any>, Ret, C extends { new (...args: Args): Ret; }>(C: C) => " +
            "C & { new (...args: Args): Ret & { [categoriesKey]: { [Cat in Categories[number]]: true; }; }; }", types);
        Assert.Contains("<Args extends Array<any>, Ret, C_1 extends { new (...args: Args): Ret; }>(C: C_1) => " +
            "C_1 & (new (...args: Args) => Ret & { \"@effect/error/categories\": { domain: true; }; })", types);
        const string result = "<Args extends Array<any>, Ret, C extends { new (...args: Args): Ret; }>(C: C) => " +
            "C & (new (...args: Args) => Ret & { \"@effect/error/categories\": ";
        Assert.Equal([
            "(categories_0: \"domain\"): " + result + "{ domain: true; }; })",
            "(categories_0: \"system\", categories_1: \"domain\"): " + result + "...; })"
        ], signatures);
    }

    [Fact]
    public void UnshadowedConstructorParameterKeepsItsNameAndSubstitutesTheOuterArgument()
    {
        var (types, signatures) = Print("""
            declare function choose<T>(value: T): <C extends { new (): T }>(input: C) => C;
            choose<number>(1);
            """);
        const string expected = "<C extends { new (): number; }>(input: C) => C";
        Assert.Contains(expected, types);
        Assert.Equal("(value: number): " + expected, Assert.Single(signatures));
    }

    [Fact]
    public void AShadowedComputedKeyFallsBackToItsResolvedLiteral()
    {
        var (types, _) = Print("""
            declare const key: "outer";
            declare function factory(): { [key]: string };
            function f(key: "inner") { return factory; }
            """);
        Assert.Contains("() => { [key]: string; }", types);
        Assert.Contains("(key: \"inner\") => () => { outer: string; }", types);
    }
}
