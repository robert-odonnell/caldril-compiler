namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class TypeQueryRegressionTests
{
    [Fact]
    public async Task ConcreteTypeQueriesAndIndexedFieldsPreserveTheirTypes()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Item { readonly value: number; readonly label: string; }
            const initial: Item = {value: 3, label: "ok"};
            type Factory = typeof make;
            type Value = Item['value'];
            function make(value: Value): Item { return {value, label: "made"}; }
            function main(): number {
                const copy: typeof initial = initial;
                const factory: Factory = make;
                const result: ReturnType<Factory> = factory(4);
                return (copy.value + result.value) as number;
            }
            const result = main();
            if (result !== 7) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task AsyncFunctionReturnTypeIsTheTaskType()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            async function value(): Promise<number> { return 8; }
            async function main(): Promise<number> { const task: ReturnType<typeof value> = value(); return await task; }
            const result = await main();
            if (result !== 8) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
