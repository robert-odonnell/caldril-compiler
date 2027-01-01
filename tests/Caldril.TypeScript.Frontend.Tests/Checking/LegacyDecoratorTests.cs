using System.Text.Json;
using Caldril.TypeScript.Frontend.Ast;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class LegacyDecoratorTests
{
    private const string Prelude = "interface TypedPropertyDescriptor<T> { value?: T; }\n";

    private static JsonElement Check(string source, bool legacy = true)
    {
        var result = NativeProgramTests.Check(new { experimentalDecorators = legacy, strict = true },
            ("/test.ts", Prelude + source));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.Empty(result.GetProperty("files")[0].GetProperty("facts").GetProperty("errors").EnumerateArray());
        return result;
    }

    private static IEnumerable<int> Codes(JsonElement result) =>
        result.GetProperty("diagnostics").EnumerateArray().Where(row => row[0].GetString() == "/test.ts")
            .Select(row => row[1].GetInt32());

    private static IEnumerable<(int Start, int End)> Spans(JsonElement result, int code) =>
        result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/test.ts" && row[1].GetInt32() == code)
            .Select(row => (row[2].GetInt32() - Prelude.Length, row[3].GetInt32() - Prelude.Length));

    [Fact]
    public void LegacyCallsUseTheStaticOrInstanceTargetAndLiteralKeys()
    {
        var result = Check("""
            declare function cls(target: typeof C): void;
            declare function field(target: C, key: "foo"): void;
            declare function method(target: typeof C, key: "read", descriptor: TypedPropertyDescriptor<() => number>): void;
            @cls
            class C {
                @field foo: string | null = null;
                @method static read() { return 1; }
            }
            """);
        Assert.Empty(Codes(result));
        var signatures = result.GetProperty("files")[0].GetProperty("facts").GetProperty("signatures").EnumerateArray()
            .Where(row => row[2].GetInt32() == (int)Kind.Decorator).ToArray();
        Assert.Equal(3, signatures.Length);
        Assert.All(signatures, row => Assert.Equal("/test.ts", row[3][0].GetString()));
    }

    [Fact]
    public void MethodAndParameterDecoratorExpressionsRunAtClassDefinition()
    {
        const string text = """
            class C { @dec run(@dec n: number) {} }
            const dec = (...args: any[]): any => {};
            """;
        var method = text.IndexOf('@') + 1;
        var parameter = text.LastIndexOf('@') + 1;
        Assert.Equal([(method, method + 3), (parameter, parameter + 3)], Spans(Check(text), 2448));
    }

    [Fact]
    public void StandardDecoratorsCannotReadTheirClassUntilInitialization()
    {
        const string text = """
            declare function dec(value: any): any;
            @dec(C)
            @dec(() => C)
            class C { @dec((() => C)()) field = 1; }
            """;
        Assert.DoesNotContain(2449, Codes(Check(text)));
        var immediate = text.IndexOf('C');
        var invoked = text.LastIndexOf('C');
        Assert.Equal([(immediate, immediate + 1), (invoked, invoked + 1)], Spans(Check(text, legacy: false), 2449));
    }

    [Fact]
    public void LegacyParameterIndicesIgnoreTheThisParameter()
    {
        const string text = """
            declare function ctor(target: typeof C, key: undefined, index: 0): void;
            declare function parameter(target: C, key: "run", index: 1): void;
            class C {
                constructor(@ctor x: number) {}
                run(this: C, first: string, @parameter second: boolean) {}
            }
            """;
        Assert.Empty(Codes(Check(text)));
        Assert.Equal([1206, 1206], Codes(Check(text, legacy: false)));
    }

    [Theory]
    [InlineData("declare function dec(x: C, key: string): number; class C { @dec a = 1; }", true, 1271)]
    [InlineData("declare function dec(x: C, key: string, index: 3): void; class C { run(@dec n: number) {} }", true, 1239)]
    [InlineData("declare let dec: any; abstract class C { @dec abstract get a(): number; }", false, 1206)]
    [InlineData("declare let dec: any; class C { @dec f(x: string): void; f(x: string) {} }", false, 1249)]
    [InlineData("declare let dec: any; class C { @dec get a() { return 42; } @dec set a(n: number) {} }", true, 1207)]
    [InlineData("declare let dec: any; @dec class C { static #field = 0; }", true, 18036)]
    [InlineData("declare let dec: any; @dec()() class C {}", false, 1497)]
    [InlineData("declare let dec: any; @dec export @dec class C {}", false, 8038)]
    public void InvalidTargetsAndSignaturesReportTheirTypeScriptCode(string source, bool legacy, int expected) =>
        Assert.Contains(expected, Codes(Check(source, legacy)));
}
