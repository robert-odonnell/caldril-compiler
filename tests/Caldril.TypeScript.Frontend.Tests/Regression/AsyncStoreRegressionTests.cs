namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class AsyncStoreRegressionTests
{
    [Fact]
    public async Task AsyncSourceFunctionsReadModuleStateAndReturnNewValues()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Box {
                key: string;
                value: number;
                constructor(key: string, value: number) { this.key = key; this.value = value; }
            }
            const SCALE = [2, 3, 5];
            async function make(key: string, index: number): Promise<Box> {
                return new Box(key, key.length * SCALE[index]);
            }
            async function run(): Promise<number> {
                const boxes: Box[] = [];
                for (let index = 0; index < 3; index++) boxes.push(await make('ab', index));
                return boxes[0].value + boxes[1].value + boxes[2].value === 20 && boxes[2].key === 'ab' ? 0 : 1;
            }
            async function main(): Promise<number> { return (await run()); }
            const result = await main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task AsyncSourceFunctionsCanStoreTheirValuesInModuleState()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box { value: number; constructor(value: number) { this.value = value; } }
            const boxes: Box[] = [];
            async function remember(value: number): Promise<number> {
                boxes.push(new Box(value));
                return value;
            }
            async function main(): Promise<number> { return (await remember(3)) as number; }
            const result = await main();
            if (result !== 3) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
