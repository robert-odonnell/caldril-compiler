using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NativeFactsTests
{
    private static JsonElement Facts(params (string Path, string Text)[] sources)
    {
        var result = NativeProgramTests.Check(new { strict = true }, sources);
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        var file = result.GetProperty("files")[sources.Length - 1];
        var facts = file.GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        return facts;
    }

    [Fact]
    public void LongParameterListsKeepTheSelectedSignatureAndReturnType()
    {
        var parameters = string.Join(", ", Enumerable.Range(0, 50).Select(i => $"v{i}: number"));
        var arguments = string.Join(", ", Enumerable.Range(0, 50));
        var facts = Facts(("/a.ts", $"declare function f({parameters}): number; f({arguments});"));
        var call = Assert.Single(facts.GetProperty("signatures").EnumerateArray());
        Assert.Equal("/a.ts", call[3][0].GetString());
        Assert.Equal($"({parameters}): number", call[4].GetString());
    }

    [Fact]
    public void RepeatedCallsKeepTheirOwnOverloadAndInstantiation()
    {
        const string first = "declare function id(x: string): string;";
        const string second = "declare function id<T>(x: T): T;";
        const string source = first + second + "/* 😀 */id('a');id(1);id(2);";
        var facts = Facts(("/a.ts", source));
        var calls = facts.GetProperty("signatures");
        Assert.Equal(3, calls.GetArrayLength());
        Assert.Equal(0, calls[0][3][1].GetInt32());
        Assert.Equal(first.Length, calls[1][3][1].GetInt32());
        Assert.Equal("(x: 1): 1", calls[1][4].GetString());
        Assert.Equal("1", calls[1][5][0].GetString());
        Assert.Equal("2", calls[2][5][0].GetString());
        var end = source.IndexOf("id(1)", StringComparison.Ordinal) + "id(1)".Length;
        var type = Assert.Single(facts.GetProperty("types").EnumerateArray(),
            row => row[1].GetInt32() == end && row[2].GetInt32() == (int)Kind.CallExpression);
        Assert.Equal("1", type[3].GetString());
    }

    [Fact]
    public void ImportedNameAndTargetKeepDistinctSpansAndFullProjectPaths()
    {
        const string path = "/src/lib.box.d.ts";
        const string declaration = "export declare const value: number;";
        const string source = "import { value as local } from './lib.box'; const n = local;";
        var facts = Facts((path, declaration), ("/src/main.ts", source));
        var end = source.LastIndexOf("local", StringComparison.Ordinal) + "local".Length;
        var symbol = Assert.Single(facts.GetProperty("symbols").EnumerateArray(), row => row[1].GetInt32() == end);
        Assert.Equal("local", symbol[3][0].GetString());
        Assert.Equal("/src/main.ts", symbol[3][1][0][0].GetString());
        Assert.Equal("value", symbol[4][0].GetString());
        Assert.Equal(path, symbol[4][1][0][0].GetString());
        Assert.Equal(declaration.IndexOf(" value", StringComparison.Ordinal), symbol[4][1][0][1].GetInt32());
    }
}
