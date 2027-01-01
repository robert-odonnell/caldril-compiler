using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class NamespaceCapabilityTests
{
    [Theory]
    [InlineData("export const p = Promise.resolve(1);", "console.log(await value.part.p);")]
    [InlineData("export namespace N { export const x = 1; }", "console.log(value.part.N.x);")]
    [InlineData("export const other = 1; export type { n } from './a.ts';", "console.log(value.part.other);")]
    public async Task NestedNamespaceExportsKeepTheirValues(string exports, string use)
    {
        var main = "import * as m from './hub.ts'; const value = m; " + use;
        var result = await InspectAsync(main, exports);
        Assert.Null(result.Image);
        Assert.Empty(result.Diagnostics.Items);
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [
            ("app.ts", main), ("hub.ts", "export * as part from './part.ts';"), ("part.ts", exports),
            ("a.ts", "export const n = 1;")]);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AQualifiedSourceNamespaceCanBeStoredAndRead()
    {
        const string exports = "export namespace N { export const x = 1; }";
        const string main = "import * as m from './part.ts'; const value = m.N;";
        Assert.Empty((await InspectAsync(main, exports)).Diagnostics.Items);
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", [
            ("app.ts", main + " console.log(value.x, m.N.x);"), ("part.ts", exports)]);
        Assert.Equal((0, "1 1\n"), (run.ExitCode, run.StandardOutput));
    }

    private static async Task<TypeScriptCompilation> InspectAsync(string main, string exports) =>
        await Toolchain.CompileWithRuntimeAsync(new("app", [
            new("app.ts", main),
            new("hub.ts", "export * as part from './part.ts';"),
            new("part.ts", exports),
            new("a.ts", "export const n = 1;"),
        ], "app.ts", []), metadataOnly: true);
}
