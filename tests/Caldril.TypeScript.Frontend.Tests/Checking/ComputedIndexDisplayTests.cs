using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ComputedIndexDisplayTests
{
    private static string[] ObjectTypes(string source, string target = "ESNext", string path = "/main.ts")
    {
        var result = NativeProgramTests.Check(new { target, strict = true, noLib = true, jsx = "preserve" }, (path, source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var facts = result.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts.GetProperty("types").EnumerateArray()
            .Where(row => row[2].GetInt32() == (int)Kind.ObjectLiteralExpression)
            .Select(row => row[3].GetString()!).ToArray();
    }

    // tsxReactEmitSpreadAttribute and tsxEmitSpreadAttribute. A computed
    // expression and a computed string literal have different displays.
    [Theory]
    [InlineData("ES2015")]
    [InlineData("ES2018")]
    [InlineData("ESNext")]
    public void SpreadUsesTheBindingOnlyForAnExpression(string target)
    {
        var displays = ObjectTypes("""
            declare namespace JSX { interface IntrinsicElements { div: any; } }
            declare const __proto__: string;
            const dynamicKey = <div {...{ [__proto__]: null }} />;
            const fixedKey = <div {...{ ["__proto__"]: null }} />;
            const shorthand = <div {...{ __proto__ }} />;
            """, target, "/main.tsx");
        Assert.Equal(["{ [__proto__]: null; }", "{ __proto__: null; }", "{ __proto__: string; }"], displays);
    }

    [Fact]
    public void QualifiedAndRepeatedKeysKeepTheirOwnTypesInSourceOrder()
    {
        var displays = ObjectTypes("""
            declare const key: string;
            declare const keys: { label: string };
            const object = { [key]: 1, [keys.label]: "text", [key]() {} };
            """);
        Assert.Equal("{ [key]: number; [keys.label]: string; [key]: () => void; }", Assert.Single(displays));
    }

    // compiler/duplicateObjectLiteralProperty_computedNameNegative1.ts.
    [Fact]
    public void ParameterBindingsAreVisibleButLocalBindingsAreNot()
    {
        var displays = ObjectTypes("""
            function local(props: { x: string; y: string }) {
                const { x, y } = props;
                return { [x]: 1, [y]: 2 };
            }
            function parameter({ x, y }: { x: string; y: string }) {
                return { [x]: 1, [y]: 2 };
            }
            """);
        Assert.Equal(["{ [x: string]: number; }", "{ [x]: number; [y]: number; }"], displays);
    }

    [Fact]
    public void OneNonEntityForcesTheEntireIndexToUseTheFallback()
    {
        var displays = ObjectTypes("""
            declare const key: string;
            declare function nextKey(): string;
            const object = { [key]: 1, [nextKey()]: 2 };
            """);
        Assert.Equal("{ [x: string]: number; }", Assert.Single(displays));
    }

    [Fact]
    public void LiteralKeyIsNotDuplicatedWhenItAlsoContributesToTheIndex()
    {
        var displays = ObjectTypes("""
            declare const key: string;
            const fixed = "name";
            const object = { [key]: 1, [fixed]: 2 };
            """);
        Assert.Equal("{ [key]: number; name: number; }", Assert.Single(displays));
    }

    [Fact]
    public void SymbolAndReadonlyKeysArePreserved()
    {
        var displays = ObjectTypes("""
            declare const key: symbol;
            const object = { [key]: 1 } as const;
            """);
        Assert.Equal("{ readonly [key]: 1; }", Assert.Single(displays));
    }

    [Fact]
    public void ComputedSymbolCannotUseAnAmbientModuleAsAQualifier()
    {
        var result = NativeProgramTests.Check(new { noLib = true }, ("/app.ts", """
            declare module "Any/Type" {
                const symbol: unique symbol;
                export type Type<A extends any, Id extends string> = A & { [K in typeof symbol]: Id; };
            }
            declare module "Any/x" {
                import { Type } from "Any/Type";
                export type x = Type<{}, 'x'>;
            }
            """));
        var facts = result.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains("{ [symbol]: \"x\"; }", facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()));
    }
}
