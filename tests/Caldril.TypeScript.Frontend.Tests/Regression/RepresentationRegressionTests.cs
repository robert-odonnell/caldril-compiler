namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class RepresentationRegressionTests
{
    [Fact]
    public async Task AnnotatedAliasCallbacksRetainTheirClosedRuntimeRepresentation()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Row {value: number;}
            type Item = Row;
            type Amount = number;
            function main(): number {
              const rows: Item[] = [{value: 2}, {value: 3}];
              const kept = rows.filter((item: Item): boolean => item.value > 1);
              const values = kept.map((item: Item): Amount => item.value);
              return (values[0] + values[1]) as number;
            }
            const result = main();
            if (result !== 5) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ThrowMessagesDiscoverNestedCallbacksAndCapturedValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function fail(prefix: string): void { throw new Error(["a","b"].map(s => prefix + s).join(";")); }
            try { fail("!"); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("!a;!b", run.StandardOutput.TrimEnd());
    }
}
