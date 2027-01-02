using Caldril.TypeScript.Frontend.Library;
using System.Text.Json;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

// Profile section 8.6, "Intrinsics": a tagged `declare function` is the VM intrinsic it names.
public sealed class IntrinsicFunctionTests
{
    [Fact]
    public async Task AnyFileCallsAnIntrinsicItDeclares()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            /** @intrinsic regex_match */
            declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;
            /** @intrinsic bigint_parse */
            declare function parse(text: string, radix: number): bigint | number;
            console.log(regexMatch("b+", "", "abba", 0, 0)?.join(), regexMatch("c", "", "abba", 0, 0) === undefined);
            const small = parse("12", 10);
            console.log(typeof small === "bigint" ? small * 2n : 0n, parse("1z", 10) === 2);
            """);
        Assert.Equal(("", "1,0,3,1,1,3 true\n24n true\n"), (run.StandardError, run.StandardOutput.Replace("\r\n", "\n")));
    }

    // spec: INTRINSIC-013(6)
    [Fact]
    public async Task BytesCrossAsAUint8Array()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            /** @intrinsic string_to_bytes_utf8 */
            declare function encode(s: string): Uint8Array;
            /** @intrinsic string_from_bytes_utf8 */
            declare function decode(b: Uint8Array): string;
            /** @intrinsic read_json */
            declare function read(text: string, dictionary: unknown, mode: number): unknown;
            /** @intrinsic render_value */
            declare function render(value: unknown, names: unknown, gap: string, style: number, level: number): unknown;
            const dictionary: Record<string, unknown> = {};
            console.log(encode("é!").join(), decode(encode("é😀")), decode(new Uint8Array(0)) === "");
            const result = read("[1, true]", dictionary, 0);
            console.log(read("[", dictionary, 0) === 2, Array.isArray(result) ? render(result[0], null, "", 0, 0) : "");
            """);
        Assert.Equal(("", "195,169,33 é😀 true\ntrue [1,true]\n"), (run.StandardError, run.StandardOutput.Replace("\r\n", "\n")));
    }

    // A tag passes the pieces of its template, a read-only array, first. No intrinsic takes one, so the
    // checker refuses the call before the intrinsic's own arguments are read.
    [Fact]
    public async Task ATagIsNoArgumentOfAnIntrinsic()
    {
        var compiled = await Toolchain.CompileAsync("""
            /** @intrinsic provider_not_found */
            declare function notFound(data: string[], moduleName: string, digest: string, typeName: string): void;
            notFound`a${"b"}c${"d"}e${"f"}`;
            """);
        Assert.Contains("TemplateStringsArray", Assert.Single(TypeScriptProjects.Messages(compiled)), StringComparison.Ordinal);
    }

    // A literal and a computed argument are the same i32.
    [Fact]
    public async Task AnI32ArgumentKeepsItsValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            /** @intrinsic bigint_parse */
            declare function parse(text: string, radix: number): bigint | number;
            const radix = "ff".length * 8;
            console.log(parse("ff", 16) === 255n, parse("ff", radix) === 255n);
            """);
        Assert.Equal(("", "true true\n"), (run.StandardError, run.StandardOutput.Replace("\r\n", "\n")));
    }

    [Theory]
    [InlineData("string_from_bytes_utf8", "string", "InvalidString")]
    public async Task BytesThatAreNotTheIntrinsicsTrap(string name, string result, string trap)
    {
        await Toolchain.CompileAndRunAsync($$"""
            /** @intrinsic {{name}} */
            declare function f(b: Uint8Array): {{result}};
            f(new Uint8Array([195]));
            """, expectedTrap: trap);
    }

    [Theory]
    [InlineData("1.5")]
    [InlineData("2147483648")]
    public async Task AnI32ArgumentMustBeAnIntegerInRange(string start)
    {
        var run = await Toolchain.CompileAndRunAsync($$"""
            /** @intrinsic regex_match */
            declare function regexMatch(pattern: string, flags: string, text: string, start: number, mode: number): number[] | undefined;
            regexMatch("b", "", "abba", {{start}}, 0);
            """, expectedTrap: "IntegerOverflow");
        Assert.Contains("argument 'start'", run.StandardError);
    }

    [Theory]
    [InlineData("regex_test", "f(a: string): string;", "is not an intrinsic a TypeScript function can declare")]
    [InlineData("regex_check", "f(pattern: string, flags: string): string;", "Declare the intrinsic 'regex_check' once as a private ambient function with signature (pattern: string, flags: string): number.")]
    [InlineData("regex_check", "f(pattern: string, flags?: string): number;", "must be declared with the signature")]
    [InlineData("regex_check", "f(...both: string[]): number;", "Declare the intrinsic 'regex_check' once as a private ambient function with signature (pattern: string, flags: string): number.")]
    [InlineData("bigint_from_f64", "f(value: number): bigint;", "Declare the intrinsic 'bigint_from_f64' once as a private ambient function with signature (value: number): bigint | undefined.")]
    [InlineData("string_to_bytes_utf8", "f(s: string): Uint8Array; class Uint8Array { x = 1; }", "Declare the intrinsic 'string_to_bytes_utf8' once as a private ambient function with signature (s: string): Uint8Array.")]
    [InlineData("json_parse", "f(text: string): number | Uint8Array; class Uint8Array { x = 1; }", "is not an intrinsic a TypeScript function can declare")]
    [InlineData("regex_check", "f(pattern: string, flags: string): number; const g = f;", "can only be called")]
    [InlineData("regex_check", "f(pattern: string, flags: string): number; export { f };", "can only be called")]
    public async Task ADeclarationThatIsNotTheIntrinsicsIsRefused(string name, string declaration, string message)
    {
        var compiled = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "Library", null, [], ("library.ts", $"/** @intrinsic {name} */\ndeclare function {declaration}\nexport const x = 1;"));
        Assert.False(compiled.Succeeded);
        Assert.Contains(compiled.Diagnostics.Items, item => item.Message.Contains(message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task EveryRowHasTheContractsSignature()
    {
        using var contract = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "intrinsics.json")));
        var signatures = contract.RootElement.GetProperty("intrinsics").EnumerateArray()
            .Where(static entry => entry.TryGetProperty("prelude", out var name) && name.ValueKind == JsonValueKind.String)
            .ToDictionary(static entry => entry.GetProperty("prelude").GetString()!, static entry =>
                "(" + string.Join(", ", entry.GetProperty("parameters").EnumerateArray().Select(static p => $"{p.GetProperty("name")}: {p.GetProperty("type")}")) +
                ") -> " + entry.GetProperty("result"));
        foreach (var (name, row) in IntrinsicFunctions.All)
        {
            var result = row.Result.StartsWith("result<", StringComparison.Ordinal) ? "result" : row.IsGeneric ? "object" : row.Result;
            Assert.Equal($"({string.Join(", ", row.Parameters.Select(static p => $"{p.Name}: {p.Type}"))}) -> {result}", signatures[name]);
            Assert.True(IntrinsicCatalog.TryGet(row.Id, out var entry));
            Assert.Equal(row.Parameters.Length + (row.TakesWitness ? 1 : 0), entry.RuntimeArity);
        }
    }
}
