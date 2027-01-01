using System.Text.Json;
using Caldril.TypeScript.Frontend.Checking;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class IntrinsicMappingTests
{
    private const string Intrinsics = """
        type Uppercase<S extends string> = intrinsic;
        type Lowercase<S extends string> = intrinsic;
        type Capitalize<S extends string> = intrinsic;
        type Uncapitalize<S extends string> = intrinsic;
        type Record<K extends string, T> = { [P in K]: T };
        """;

    private static JsonElement Check(string source) =>
        NativeProgramTests.Check(new { noLib = true, strict = true }, ("/lib.d.ts", Intrinsics), ("/main.ts", source));

    private static IEnumerable<int> Errors(JsonElement program) =>
        program.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/main.ts")
            .Select(row => row[1].GetInt32());

    private static IEnumerable<string?> Types(JsonElement program) =>
        program.GetProperty("files")[1].GetProperty("facts").GetProperty("types").EnumerateArray().Select(row => row[3].GetString());

    // compiler/stringMappingSpecialCasing.ts
    [Fact]
    public void AnalysisMapsExpandedLiteralsAndComputedRecordKeys()
    {
        var program = Check("""
            type Lower = Lowercase<"İSPANYOL" | "ΟΣ">;
            const lower: Record<Lower, string> = { ["i̇spanyol"]: "a", ["ος"]: "b" };
            const upper: Record<Uppercase<"ßfoo" | "ﬁoo">, string> = { ["SSFOO"]: "a", ["FIOO"]: "b" };
            const initial: Capitalize<"ßfoo"> = "SSfoo";
            const first: Uncapitalize<"İfoo"> = "i̇foo";
            """);
        Assert.Empty(Errors(program));
        Assert.Contains("\"i̇spanyol\" | \"ος\"", Types(program));
        Assert.Contains("Record<\"FIOO\" | \"SSFOO\", string>", Types(program));
    }

    [Fact]
    public void SignatureKeepsTheWrittenTemplateUntilItIsInstantiated()
    {
        var program = Check("""
            declare function tag<T extends string>(value: Uppercase<`pre${T}post`>): T;
            const item = tag<"x">("PREXPOST");
            """);
        Assert.Empty(Errors(program));
        Assert.Contains("<T extends string>(value: Uppercase<`pre${T}post`>) => T", Types(program));
        var calls = program.GetProperty("files")[1].GetProperty("facts").GetProperty("signatures");
        Assert.Equal("(value: \"PREXPOST\"): \"x\"", Assert.Single(calls.EnumerateArray())[4].GetString());
    }

    [Fact]
    public void ComposedMappingsAreAppliedInsideOutAndRejectIncorrectLiterals()
    {
        var program = Check("""
            const allowed: Uppercase<Lowercase<string>> = "A";
            const wrongCase: Uppercase<Lowercase<string>> = "a";
            const wrongExpansion: Uppercase<"ß"> = "ß";
            const wrongKey: Record<Lowercase<"ΟΣ">, number> = { ["οσ"]: 1 };
            """);
        Assert.Equal([2322, 2322, 2353], Errors(program));
    }

    // spec: INTRINSIC-STRING-020(2)
    [Fact]
    public void AnalysisUsesThePinnedUnicodeVersionAndTheProfileKeepsItsVmSemantics()
    {
        const string text = "ʰΣ AΣʰ \u1C89Σ";
        Assert.Equal("ʰσ aςʰ \u1C89σ", UnicodeCase.Map(text, upper: false, initialOnly: false, typeScript: true));
        Assert.Equal("ʰσ aςʰ \u1C8Aς", UnicodeCase.Map(text, upper: false, initialOnly: false));
    }

    // compiler/intrinsicStringMappingLoneSurrogate.ts
    [Fact]
    public void LoneSurrogatesRemainSingleCodeUnitsAndAreEscapedForDisplay()
    {
        var program = Check("""
            type L = Lowercase<"A\uD800B">;
            type U = Uncapitalize<"\uD834X">;
            type P = Capitalize<"𐐨x">;
            """);
        Assert.Empty(Errors(program));
        Assert.Contains("\"a\\uD800b\"", Types(program));
        Assert.Contains("\"\\uD834X\"", Types(program));
        Assert.Contains("\"𐐀x\"", Types(program));
    }

    // compiler/symbolObserverMismatchingPolyfillsWorkTogether.ts
    [Fact]
    public void GlobalSymbolConstructorPolyfillsShareOneUniqueSymbol()
    {
        var program = Check("""
            interface SymbolConstructor { readonly observer: symbol }
            interface SymbolConstructor { readonly observer: unique symbol }
            declare var Symbol: SymbolConstructor;
            const obj = { [Symbol.observer]: 0 };
            """);
        Assert.Empty(Errors(program));
        Assert.Contains("{ [Symbol.observer]: number; }", Types(program));
    }

    [Fact]
    public void LocalSymbolConstructorNamesDoNotEnableThePolyfillException()
    {
        var program = Check("""
            interface SymbolConstructor { readonly observer: symbol }
            interface SymbolConstructor { readonly observer: unique symbol }
            export {};
            """);
        Assert.Contains(2717, Errors(program));
    }
}
