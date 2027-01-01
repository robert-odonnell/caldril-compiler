using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class ModuleSpecifierDisplayTests
{
    [Theory]
    [InlineData("one.tsx", "./one.js")]
    [InlineData("lib/index.ts", "./lib/index.js")]
    [InlineData("other.ts", "./other.ts")]
    public void NamespaceExportsKeepTheResolvedSpecifier(string path, string specifier)
    {
        var program = NativeProgramTests.Check(new { noLib = true, module = "CommonJS", allowImportingTsExtensions = true },
            ("/project/" + path, "export const value = 1;"),
            ("/project/main.ts", $"export * as Api from '{specifier}';"));
        var facts = program.GetProperty("files")[1].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == $"typeof import(\"{specifier}\")");
    }

    [Theory]
    [InlineData("main.mts", "./api.mjs", "typeof import(\"./api.mjs\")")]
    [InlineData("main.cts", "./api.mjs", "typeof import(\"./api.mjs\", { with: { \"resolution-mode\": \"import\" } })")]
    public void DynamicImportRetainsSourceSpellingAndMode(string file, string specifier, string expected)
    {
        var program = NativeProgramTests.Check(new { noLib = true, module = "NodeNext" },
            ("/project/globals.d.ts", "interface Promise<T> { value: T } declare const Promise: any;"),
            ("/project/api.mts", "export const value = 1;"),
            ("/project/" + file, $"export const result = import('{specifier}');"));
        var facts = program.GetProperty("files")[2].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == $"Promise<{expected}>");
    }

    [Theory]
    [InlineData("./bridge.js", "./api.js")]
    [InlineData("./bridge", "./api")]
    public void IndirectImportsFollowTheFirstRelativeSpecifier(string written, string expected)
    {
        var program = NativeProgramTests.Check(new { noLib = true },
            ("/api.ts", "export interface Item { id: number }"),
            ("/bridge.ts", "import { Item } from './api'; export declare const item: Item;"),
            ("/consumer.ts", $"import {{ item }} from '{written}'; const result = item;"));
        var facts = program.GetProperty("files")[2].GetProperty("facts");
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == $"import(\"{expected}\").Item");
    }

    // compiler/checkOrderParameterInTypeQuery.ts
    [Theory]
    [InlineData("default", "typeof a.#secret")]
    [InlineData("isolated", "number")]
    [InlineData("typesfirst", "number")]
    public void CopiedReturnTypeQueryMustNameTheSameParameter(string checkOrder, string display)
    {
        const string source = """
                export class Outer {
                    #secret = 1;
                    read() {
                        class Inner {
                            method(a: Outer): typeof a.#secret { return 1; }
                        }
                        return new Inner().method(this);
                    }
                }
                function original(a: number): typeof a { return a; }
                """;
        var input = JsonSerializer.SerializeToElement(new
        {
            options = new { noLib = true, strict = true, target = "esnext" },
            checkOrder,
            libs = Array.Empty<string>(),
            files = new[] { new { path = "/project/main.ts", text = source } },
        });
        var program = JsonSerializer.SerializeToElement(NativeProgram.Check(input));
        var facts = program.GetProperty("files")[0].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        var types = facts.GetProperty("types").EnumerateArray().Select(row => row[3].GetString()).ToArray();
        const string selection = "new Inner().method";
        var end = source.IndexOf(selection, StringComparison.Ordinal) + selection.Length;
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[1].GetInt32() == end && row[3].GetString() == $"(a: Outer) => {display}");
        Assert.Contains("(a: number) => typeof a", types);
    }
}
