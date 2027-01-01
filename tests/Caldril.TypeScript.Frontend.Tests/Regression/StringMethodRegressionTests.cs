namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class StringMethodRegressionTests
{
    [Fact]
    public async Task PartCanSearchBearingNamesSplitAndPadTheOutput()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Bearing { name: string; }
            function part(bearing: Bearing, name: string): string {
                if (!bearing.name.includes(name)) return 'missing';
                const pieces = bearing.name.split('-');
                return pieces[1].padStart(4, '0');
            }
            function main(): number {
                console.log(part({ name: 'bearing-42' }, 'bearing'));
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0042", run.StandardOutput.Trim());
    }
}
