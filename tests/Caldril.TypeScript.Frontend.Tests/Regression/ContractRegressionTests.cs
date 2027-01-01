namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ContractRegressionTests
{
    [Fact]
    public async Task ExportedOptionalDefaultsSurviveSeparateCompilation()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Options", [], ("options.ts", """
            export interface Options { title?: string; count?: number; }
            export function missing(value: Options): boolean {
              return value.title === undefined && value.count === undefined;
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { missing } from "Options/options.ts";
            console.log(missing({}), missing({title: "present"}), missing({count: 0}));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true false false", run.StandardOutput.Trim());
    }

    [Theory]
    [InlineData("console.log(1);")]
    [InlineData("async function f(): Promise<number> { return 1; } console.log(await f());")]
    public async Task TypeScriptUsesTheRequiredFlags(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.True(result.Succeeded);
        Assert.Equal(3, Caldril.Modules.ModuleContentDigest.Serialize(result.Image!)[6]);
    }
}
