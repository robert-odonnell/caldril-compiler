using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class PackageSpecifierTests
{
    [Theory]
    [InlineData("NodeNext", ".", "./dist/Thing.d.ts", "@scope/lib")]
    [InlineData("NodeNext", "./Thing", "./dist/Thing.js", "@scope/lib/Thing")]
    [InlineData("Preserve", "./*", "./dist/*.d.ts", "@scope/lib/Thing")]
    public void PackageExportsAreRelativeToTheConsumer(string module, string key, string target, string specifier)
    {
        const string physical = "/node_modules/.store/lib/node_modules/@scope/lib";
        var config = new
        {
            options = new { module },
            libs = Array.Empty<string>(),
            packages = new Dictionary<string, string>
            {
                [physical + "/package.json"] = JsonSerializer.Serialize(new
                {
                    name = "original-name",
                    type = "module",
                    exports = new Dictionary<string, object>
                    {
                        [key] = new { import = new { types = target }, require = "./cjs/index.d.cts" },
                    },
                }),
                ["/packages/s/package.json"] = """{"name":"s","type":"module","exports":"./index.js"}""",
                ["/packages/a/package.json"] = """{"name":"a","type":"module"}""",
            },
            symlinks = new Dictionary<string, string>
            {
                ["/packages/s/node_modules/@scope/lib"] = physical,
                ["/packages/a/node_modules/s"] = "/packages/s",
            },
            files = new[]
            {
                new { path = physical + "/dist/Thing.d.ts", text =
                    "export interface Thing { readonly x: number } export declare function create(): Thing;" },
                new { path = "/packages/s/index.ts", text =
                    $"import {{ create }} from '{specifier}'; export const value = create();" },
                new { path = "/packages/s/consumer.ts", text = "import { value } from './index.js'; export const result = value;" },
                new { path = "/packages/a/consumer.ts", text = "import { value } from 's'; export const result = value;" },
            },
        };

        var files = Capture(config);
        AssertType(files[2], $"import(\"{specifier}\").Thing");
        AssertType(files[3], "import(\"../s/node_modules/@scope/lib/dist/Thing.js\").Thing");
        if (module == "Preserve")
            AssertType(files[3], "import(\"../s/node_modules/@scope/lib/dist/Thing\").Thing");
    }

    [Fact]
    public void BlockedSubpathsUseRelativeNamesAndHonorImportEndings()
    {
        var files = Capture(new
        {
            options = new { module = "CommonJS" },
            libs = Array.Empty<string>(),
            packages = new Dictionary<string, string>
            {
                ["/package.json"] = """{"type":"module"}""",
                ["/node_modules/inner/package.json"] = """
                    {"type":"module","exports":{".":{"default":"./index.js"},"./other":{"default":"./other.js"}}}
                    """,
            },
            files = new[]
            {
                new { path = "/node_modules/inner/private.d.ts", text = "export interface Thing { x: number }" },
                new { path = "/node_modules/inner/other.d.ts", text =
                    "import { Thing } from './private.js'; export const create: () => Thing;" },
                new { path = "/node_modules/inner/index.d.ts", text = "export { create } from './other.js';" },
                new { path = "/main.ts", text = "import { create } from 'inner'; export const value = create();" },
            },
        });
        AssertType(files[2], "() => import(\"./private.js\").Thing");
        AssertType(files[3], "import(\"./node_modules/inner/private\").Thing");
    }

    private static JsonElement Capture(object config)
    {
        var result = JsonSerializer.SerializeToElement(NativeProgram.Check(JsonSerializer.SerializeToElement(config)));
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), d => d[0].GetString() != "");
        return result.GetProperty("files");
    }

    private static void AssertType(JsonElement file, string expected) =>
        Assert.Contains(file.GetProperty("facts").GetProperty("types").EnumerateArray(), row => row[3].GetString() == expected);
}
