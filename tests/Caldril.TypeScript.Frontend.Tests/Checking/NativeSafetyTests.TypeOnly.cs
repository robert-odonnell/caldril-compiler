using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // A value imported through an erased edge must
    // fail in the checker even when the project also rejects the use.
    [Theory]
    [InlineData("import type { value } from './lib.ts';", "value", 1361)]
    [InlineData("import { type value } from './lib.ts';", "{ value }", 1361)]
    [InlineData("import { value } from './bridge.ts';", "value", 1362)]
    public async Task ErasedValueUsesAreCheckedBeforeTheModuleProfile(string import, string expression, int code)
    {
        var text = $"{import} export const result = {expression};";
        var files = new[]
        {
            new { path = "lib.ts", text = "export const value = 1;" },
            new { path = "bridge.ts", text = "export type { value } from './lib.ts';" },
            new { path = "main.ts", text },
        };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        var offset = text.LastIndexOf("value", StringComparison.Ordinal);
        Assert.False(result.EnteredLowering);
        Assert.Contains(result.CheckerErrors!, e => e.SequenceEqual(new object[] { "main.ts", code, offset, offset + 5 }));
        var error = Assert.Single(result.Diagnostics, d => d.TsCode == $"TS{code}");
        Assert.Equal(("main.ts", offset, offset + 5), (error.Path, error.Start, error.End));
    }

    [Fact]
    public async Task ErasedValueInTypeQueryIsLegal()
    {
        var files = new[]
        {
            new { path = "lib.ts", text = "export const value = 1;" },
            new { path = "main.ts", text = "import type { value } from './lib.ts'; export type T = typeof value;" },
        };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.Empty(result.CheckerErrors!);
        Assert.DoesNotContain(result.Diagnostics, d => d.TsCode is "TS1361" or "TS1362");
    }
}
