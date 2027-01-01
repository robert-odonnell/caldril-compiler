namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class NullableArrayRegressionTests
{
    [Fact]
    public async Task NullableNumbersRemainBoxesAcrossArrayReadsWritesAndIteration()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function total(xs: (number | null)[]): number {
              let sum: number = 0;
              for (const x of xs) sum += x ?? 0;
              return sum;
            }
            function main(): number {
              const xs: (number | null)[] = [1.5, null, 4];
              if (xs[1] !== null || xs[0]! !== 1.5) return 1;
              xs[1] = 2.5;
              xs[2] = null;
              if (total(xs) !== 4 || xs[2] !== null) return 2;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
