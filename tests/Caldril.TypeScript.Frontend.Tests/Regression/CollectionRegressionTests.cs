namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class CollectionRegressionTests
{
    [Fact]
    public async Task MapGetBoxesScalarsAndKeepsReferenceIdentity()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Cell { count: number = 0; }
            function main(): number {
                const cells = new Map<string, Cell>();
                const cell = new Cell();
                cells.set('a', cell);
                const found = cells.get('a');
                if (found === undefined) return 1;
                found.count = 5;
                if (cell.count !== 5 || found !== cell) return 2;
                const flags = new Map<number, boolean>([[1, true], [2, false]]);
                const two = flags.get(2);
                if (two === undefined || two) return 3;
                if (flags.get(3) !== undefined) return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
