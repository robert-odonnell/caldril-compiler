namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class AsyncResultRegressionTests
{
    // spec: 03-profile.html §5
    [Fact]
    public async Task VoidTasksCompleteExplicitAndImplicitReturnsWithoutProducingValues()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Counter { count: number = 0; }
            async function explicit(counter: Counter): Promise<void> { counter.count++; return; }
            async function implicit(counter: Counter): Promise<void> { counter.count += 2; }
            async function chain(counter: Counter): Promise<void> {
                await explicit(counter);
                await implicit(counter);
            }
            async function main(): Promise<number> {
                const counter = new Counter();
                (await chain(counter));
                (await explicit(counter));
                return counter.count;
            }
            const result = await main();
            if (result !== 4) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task VoidRemainsUnavailableAsASourceValue()
    {
        var result = await Toolchain.CompileAsync("""
            function f(): void {} const n: number = f();
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("void", StringComparison.OrdinalIgnoreCase));
    }
}
