using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class NativeProgramTests
{
    // No reference checkout, profile library or oracle results are required.
    internal static JsonElement Check(object options, params (string Path, string Text)[] sources)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            options,
            libs = Array.Empty<string>(),
            files = sources.Select(source => new { path = source.Path, text = source.Text }),
        });
        return JsonSerializer.SerializeToElement(NativeProgram.Check(config));
    }

    [Theory]
    [InlineData("default")]
    [InlineData("reverse")]
    [InlineData("isolated")]
    [InlineData("typesfirst")]
    [InlineData("editorfirst")]
    public void QueryOrderKeepsFileIdentityAndIndependentDiagnostics(string checkOrder)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, strict = true },
            checkOrder,
            libs = Array.Empty<string>(),
            files = new[]
            {
                new { path = "/a.ts", text = "export const a: string = 1;" },
                new { path = "/b.ts", text = "import { a } from './a'; const n: number = a;" },
            },
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(config));
        var errors = result.GetProperty("diagnostics").EnumerateArray().Where(row => row[1].GetInt32() == 2322);
        Assert.Equal(["/a.ts", "/b.ts"], errors.Select(row => row[0].GetString()));
        var files = result.GetProperty("files");
        Assert.Equal("/a.ts", files[0].GetProperty("path").GetString());
        Assert.Contains(files[1].GetProperty("facts").GetProperty("types").EnumerateArray(), row => row[3].GetString() == "string");
    }

    [Theory]
    [InlineData("/a.ts", "/b.ts", "B<A<unknown>>", "A<unknown>")]
    [InlineData("/b.ts", "/a.ts", "B<unknown>", "A<B<unknown>>")]
    public void IsolatedQueriesFollowInputOrderWithoutReorderingFiles(string first, string second, string b, string a)
    {
        // A default-parameter cycle resolves differently at each entry point.
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, strict = true },
            checkOrder = "isolated",
            inputOrder = new[] { first, second },
            libs = Array.Empty<string>(),
            files = new[]
            {
                new { path = "/b.ts", text = "import type { A } from './a'; export interface B<U = A> { b: U } export declare const b: B;" },
                new { path = "/a.ts", text = "import type { B } from './b'; export interface A<T = B> { a: T } export declare const a: A;" },
            },
        });
        var files = JsonSerializer.SerializeToElement(NativeProgram.Check(config)).GetProperty("files");
        Assert.Equal("/b.ts", files[0].GetProperty("path").GetString());
        Assert.Equal("/a.ts", files[1].GetProperty("path").GetString());
        Assert.Contains(files[0].GetProperty("facts").GetProperty("types").EnumerateArray(), row => row[3].GetString() == b);
        Assert.Contains(files[1].GetProperty("facts").GetProperty("types").EnumerateArray(), row => row[3].GetString() == a);
    }

    [Theory]
    [InlineData("isolated", true, false, "", "never")]
    [InlineData("isolated", false, true, "", "never")]
    [InlineData("isolated", true, false, "export ", "never")]
    [InlineData("isolated", true, false, "export {}; ", "E.C")]
    [InlineData("isolated", false, false, "", "E.C")]
    [InlineData("default", true, false, "", "E.C")]
    public void DeclarationQueriesPrecedeIsolatedTypeReadsForVisibleEnums(
        string checkOrder, bool declaration, bool composite, string prefix, string expected)
    {
        // compiler/checkOrderEnumComputedMember.ts. Reading values first
        // resolves E while C's value is still unknown during B's initializer.
        const string globals = """
            interface IArguments {} interface Array<T> {} interface Boolean {} interface Function {}
            interface CallableFunction {} interface NewableFunction {} interface Number { valueOf(): number }
            interface Object {} interface RegExp {} interface String {}
            type Extract<T, U> = T extends U ? T : never;
            """;
        var text = prefix + "enum E { A = 0, B = E.A.valueOf(), C = 1 } const member: Extract<E, 1> = E.C;";
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, strict = true, target = "ESNext", declaration, composite },
            checkOrder,
            libs = Array.Empty<string>(),
            files = new[] { new { path = "/globals.d.ts", text = globals }, new { path = "/main.ts", text } },
        });
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(config));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.Empty(result.GetProperty("diagnostics").EnumerateArray());
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var member = Assert.Single(facts.GetProperty("types").EnumerateArray(),
            row => text[row[0].GetInt32()..row[1].GetInt32()].Trim() == "member");
        Assert.Equal(expected, member[3].GetString());
    }

    [Fact]
    public void EmptyProgramsHaveNoGlobalDiagnostics()
    {
        var result = Check(new { noLib = true });
        Assert.Empty(result.GetProperty("diagnostics").EnumerateArray());
    }

    [Theory]
    [InlineData(true, 10)]
    [InlineData(false, 8)]
    public void NoLibPreservesEachMissingGlobal(bool strictBindCallApply, int expected)
    {
        var result = Check(new { noLib = true, strictBindCallApply }, ("/a.ts", "const n = 0;"));
        var errors = result.GetProperty("diagnostics");
        Assert.Equal(expected, errors.GetArrayLength());
        Assert.All(errors.EnumerateArray(), row =>
        {
            Assert.Equal("", row[0].GetString());
            Assert.Equal(2318, row[1].GetInt32());
            Assert.Equal(0, row[2].GetInt32());
            Assert.Equal(0, row[3].GetInt32());
        });
    }

    [Theory]
    [InlineData("@lib/convert")]
    [InlineData("../lib/convert.js")]
    public void ResolveAliasesAndSelectedOverloadsWithinTheVirtualProgram(string specifier)
    {
        const string path = "/.src/lib/convert.ts";
        const string library = """
            export function convert(x: string): string;
            export function convert(x: number): number;
            export function convert(x: string | number): string | number { return x; }
            """;
        var result = Check(new
        {
            noLib = true,
            baseUrl = "/.src",
            paths = new Dictionary<string, string[]> { ["@lib/*"] = ["lib/*"] },
        }, (path, library), ("/.src/app/main.ts", $"import {{ convert as f }} from '{specifier}'; const n = f(10);"));
        var facts = result.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains(facts.GetProperty("symbols").EnumerateArray(), row =>
            row[3][0].GetString() == "f" && row[4].ValueKind == JsonValueKind.Array && row[4][0].GetString() == "convert" && row[4][1][0][0].GetString() == path);
        var signature = Assert.Single(facts.GetProperty("signatures").EnumerateArray());
        Assert.Equal(path, signature[3][0].GetString());
        Assert.Equal(library.IndexOf(';', StringComparison.Ordinal) + 1, signature[3][1].GetInt32());
        Assert.Contains("number", signature[4].GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StrictnessAndUtf16SpansSurviveAnInvalidSibling(bool strictNullChecks)
    {
        const string source = "const face = '😀'; const bad: number = null;";
        var result = Check(new { noLib = true, strictNullChecks },
            ("/bad.ts", "const broken = ;"), ("/good.ts", source));
        Assert.Contains(result.GetProperty("syntax").EnumerateArray(), row => row[0].GetString() == "/bad.ts");
        Assert.NotEmpty(result.GetProperty("files")[1].GetProperty("facts").GetProperty("types").EnumerateArray());
        var errors = result.GetProperty("diagnostics").EnumerateArray()
            .Where(row => row[0].GetString() == "/good.ts" && row[1].GetInt32() == 2322);
        if (strictNullChecks)
        {
            var error = Assert.Single(errors);
            var start = source.IndexOf("bad", StringComparison.Ordinal);
            Assert.Equal(start, error[2].GetInt32());
            Assert.Equal(start + 3, error[3].GetInt32());
        }
        else
            Assert.Empty(errors);
    }
}
