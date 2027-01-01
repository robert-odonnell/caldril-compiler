namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class TypeLocationDisplayTests
{
    internal static string TypeAt(string source, string token, string library = "", bool strict = false)
    {
        const string globals = """
            interface IArguments {} interface Array<T> {} interface Boolean {} interface Function {}
            interface CallableFunction {} interface NewableFunction {} interface Number {}
            interface Object {} interface RegExp {} interface String {}
            """;
        var program = NativeProgramTests.Check(new { target = "es2015", noLib = true, strict },
            ("/globals.d.ts", globals),
            ("/lib.ts", library), ("/main.ts", source));
        Assert.Empty(program.GetProperty("syntax").EnumerateArray());
        Assert.Empty(program.GetProperty("diagnostics").EnumerateArray());
        var facts = program.GetProperty("files")[2].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var start = source.LastIndexOf(token, StringComparison.Ordinal);
        Assert.NotEqual(-1, start);
        return Assert.Single(facts.GetProperty("types").EnumerateArray(),
            row => row[1].GetInt32() == start + token.Length &&
                   source[row[0].GetInt32()..row[1].GetInt32()].TrimStart() == token)[3].GetString()!;
    }

    // conformance/types/typeRelationships/assignmentCompatibility/assignmentCompatWithObjectMembers.ts
    [Fact]
    public void ARecursivePropertyCanReuseItsWrittenTypeQuery()
    {
        const string source = "declare var a: { foo: typeof a }; var copy = a;";
        Assert.Equal("{ foo: typeof a; }", TypeAt(source, "copy"));
        Assert.Equal("{ foo: any; }", TypeAt(source + " function f(a: number) { return copy; }", "copy"));
        Assert.Equal("{ foo: any; }", TypeAt("var a = { foo: a };", "{ foo: a }"));
    }

    // compiler/declarationEmitFirstTypeArgumentGenericFunctionType.ts
    [Fact]
    public void GenericFunctionArgumentsUseTheSameSyntaxInEveryPosition()
    {
        const string source = "class Box<A,B> {} declare const pair: Box< (<T>() => T), <U>() => U>;";
        Assert.Equal("Box<<T>() => T, <U>() => U>", TypeAt(source, "pair"));
    }

    // compiler/declarationEmitUnserializableTypes.ts, local.ts
    [Fact]
    public void ARecursiveInstantiationQueryNeedsAVisibleFunction()
    {
        const string inner = "function inner<T>(): typeof inner<T> { return inner<T>; }";
        Assert.Equal("<T>() => any", TypeAt("export function make() { " + inner + " return inner<number>; }", "inner"));
        Assert.Equal("<T>() => typeof inner<T>", TypeAt("export " + inner + " const use = inner<number>;", "inner"));
    }

    // compiler/isolatedModulesShadowGlobalTypeNotValue.ts
    [Theory]
    [InlineData("function f() { return 0 as Event.T; }", "() => Event.T")]
    [InlineData("const f = () => (0 as Event.T);", "() => Event.T")]
    [InlineData("function f(b: boolean) { if (b) return 0 as Event.T; return 1; }", "(b: boolean) => any")]
    public void AUniqueAssertionCanSupplyAnInferredReturnTypeName(string declaration, string expected)
    {
        const string types = "export namespace Event { export type T = any; }";
        var text = "import type { Event } from './lib'; " + declaration + " const use = f;";
        Assert.Equal(expected, TypeAt(text, "use", types));
    }

    // compiler/importElisionTypeofImportTypeQualifier.ts and
    // conformance/moduleResolution/resolutionModeImportType1.ts
    [Theory]
    [InlineData("ns.y", "any")]
    [InlineData("y", "error")]
    public void TypeOfImportAndItsQualifierAreDifferentQueries(string qualifier, string tokenType)
    {
        const string lib = "export namespace ns { export const y = 1; } export const y = 1;";
        var source = $"export declare const value: typeof import('./lib').{qualifier};";
        Assert.Equal("1", TypeAt(source, "value", lib));
        Assert.Equal(tokenType, TypeAt(source, "y", lib));

        var index = TypeScriptCompiler.Analyze([new("lib.ts", lib), new("main.ts", source)]);
        Assert.Empty(index.Diagnostics.Items);
        var offset = source.LastIndexOf('y');
        Assert.Equal("1", index.TypeAt("main.ts", offset)?.Display);
        Assert.Equal("y", index.SymbolAt("main.ts", offset)?.Name);
    }
}
