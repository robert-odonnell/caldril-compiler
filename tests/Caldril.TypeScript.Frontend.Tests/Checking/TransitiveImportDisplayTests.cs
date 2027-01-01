using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed class TransitiveImportDisplayTests
{
    // declarationEmitTransitiveImportOfHtmlDeclarationItem.ts
    [Theory]
    [InlineData("widget.d.html.ts", "./widget.html")]
    [InlineData("style.d.css.ts", "./style.css")]
    [InlineData("dir.d.files/types.d.ts", "./dir.d.files/types")]
    public void DeclarationNamesUseTheResourceExtension(string file, string specifier)
    {
        var result = NativeProgramTests.Check(new { module = "CommonJS", allowArbitraryExtensions = true },
            ("/" + file, "export interface Resource {}"),
            ("/bridge.ts", $"import {{ Resource }} from '{specifier}'; export declare function load(): Resource;"),
            ("/app.ts", "import { load } from './bridge'; export const item = load();"));
        AssertDisplay(result, specifier);
    }

    // declarationEmitUnsafeImportSymbolName.ts
    [Fact]
    public void NestedPackagesRetainThePathFromTheReachableNodeModulesDirectory()
    {
        var result = NativeProgramTests.Check(new { module = "CommonJS" },
            ("/node_modules/bridge/node_modules/nested/index.d.ts", "export interface Resource {}"),
            ("/node_modules/bridge/index.d.ts", "import { Resource } from 'nested'; export function load(): Resource;"),
            ("/app.ts", "import { load } from 'bridge'; export const item = load();"));
        AssertDisplay(result, "bridge/node_modules/nested");
    }

    // symlinkedWorkspaceDependenciesNoDirectLink*.ts. A sibling's private
    // dependency keeps its node_modules path when no runtime link is known.
    [Theory]
    [InlineData("dependencies", "@scope/pkg")]
    [InlineData("optionalDependencies", "@scope/pkg")]
    [InlineData("peerDependencies", "@scope/pkg")]
    [InlineData("devDependencies", "../bridge/node_modules/@scope/pkg")]
    public void KnownWorkspaceLinksProvideAPublicPackageName(string field, string expected)
    {
        var config = JsonSerializer.SerializeToElement(new
        {
            options = new { module = "CommonJS" },
            libs = Array.Empty<string>(),
            packages = new Dictionary<string, string>
            {
                ["/app/package.json"] = $$$"""{"{{{field}}}":{"@scope/pkg":"file:../shared"}}""",
            },
            symlinks = new Dictionary<string, string>
            {
                ["/app/node_modules/bridge"] = "/bridge",
                ["/app/node_modules/@scope/pkg"] = "/shared",
                ["/bridge/node_modules/@scope/pkg"] = "/shared",
            },
            files = new[]
            {
                new { path = "/shared/index.d.ts", text = "export interface Resource {}" },
                new { path = "/bridge/index.d.ts", text = "import { Resource } from '@scope/pkg'; export function load(): Resource;" },
                new { path = "/app/index.ts", text = "import { load } from 'bridge'; export const item = load();" },
            },
        });
        AssertDisplay(JsonSerializer.SerializeToElement(NativeProgram.Check(config)), expected);
    }

    private static void AssertDisplay(JsonElement result, string specifier)
    {
        Assert.Empty(result.GetProperty("syntax").EnumerateArray());
        Assert.DoesNotContain(result.GetProperty("diagnostics").EnumerateArray(), row => row[0].GetString() != "");
        var facts = result.GetProperty("files")[2].GetProperty("facts");
        Assert.Empty(facts.GetProperty("errors").EnumerateArray());
        Assert.Contains(facts.GetProperty("types").EnumerateArray(),
            row => row[3].GetString() == $"import(\"{specifier}\").Resource");
    }
}
