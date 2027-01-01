using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class SharedTypeTests
{
    // Two compilations sharing a decoded runtime must not observe a
    // partially initialized type or affect one another's output.
    [Fact]
    public async Task SharedRuntimeTypesHaveStableDefinitions()
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var project = new TypeScriptProject("app", [new("main.ts",
            "const options: ErrorOptions = {cause: 1}; console.log(new Error('oops', options).message);")],
            "main.ts", []) { RuntimeLibrary = runtime };
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            Task.Run(() => TypeScriptProjects.Compile(TestLevel.Level4, project), TestContext.Current.CancellationToken)));
        foreach (var result in results)
        {
            Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
            Assert.NotNull(result.Image);
            Assert.Equal(ModuleContentDigest.Serialize(results[0].Image!), ModuleContentDigest.Serialize(result.Image));
        }
    }
}
