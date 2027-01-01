using System.Text.Json;

namespace Caldril.TypeScript.Frontend.Tests.Checking;

public sealed partial class NativeSafetyTests
{
    // The augmentation rule must run during checking,
    // even if a separate profile refusal already prevents compilation.
    [Theory]
    [InlineData("declare global { export {}; }", 2666)]
    [InlineData("declare global { export { x } from './mod.ts'; }", 2666)]
    [InlineData("declare global { import { x } from './mod.ts'; }", 2667)]
    public async Task GlobalAugmentationChecksPrecedeProfile(string text, int code)
    {
        var files = new[] { new { path = "main.ts", text }, new { path = "mod.ts", text = "export const x = 1;" } };
        var result = await CompileAsync(JsonSerializer.Serialize(new { main = "main.ts", files }));
        Assert.False(result.EnteredLowering);
        Assert.True(result.Outcome is "rejected" or "refused");
        Assert.Contains(result.CheckerErrors!, entry => (int)entry[1] == code && (int)entry[2] == 17 && (int)entry[3] == 23);
        Assert.DoesNotContain(result.CheckerErrors!, entry => (int)entry[1] == 2439);
    }
}
