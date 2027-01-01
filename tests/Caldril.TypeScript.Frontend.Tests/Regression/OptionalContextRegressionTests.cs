namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class OptionalContextRegressionTests
{
    [Fact]
    public async Task AsyncFunctionsAdoptATaskTheyReturn()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Counter { count: number = 0; }
            class Document { id: string; constructor(id: string) { this.id = id; } }
            async function build(counter: Counter, id: string): Promise<Document> {
                counter.count++;
                return new Document(id);
            }
            async function part(counter: Counter): Promise<Document> {
                return build(counter, 'part');
            }
            async function assembly(counter: Counter): Promise<Document> {
                const first = await part(counter);
                return build(counter, `${first.id}+assembly`);
            }
            async function main(): Promise<number> {
                const counter = new Counter();
                const built = (await assembly(counter));
                if (built.id !== 'part+assembly') return 1;
                return counter.count === 2 ? 0 : 2;
            }
            const result = await main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task CoalescingWithAnOptionalFallbackKeepsTheOptionalUnion()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function choose(x: number | undefined, backup: number | undefined): number | undefined { return x ?? backup; }
            console.log(choose(0, 2), choose(undefined, 2), choose(undefined, undefined));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("0 2 undefined", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task AReturnedTaskOfAnotherResultTypeIsNotAdopted()
    {
        var result = await Toolchain.CompileAsync("""
            async function wrong(): Promise<number> { return Promise.resolve("wrong"); }
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }
}
