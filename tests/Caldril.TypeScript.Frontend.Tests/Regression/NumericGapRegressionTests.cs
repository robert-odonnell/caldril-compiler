namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class NumericGapRegressionTests
{
    [Fact]
    public async Task NumberRemainderPreservesSignsAndHandlesNonFiniteOperands()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
              const infinity = 1 / 0;
              const negativeZero = -4.0 % 2.0;
              let angle: number = 8.5;
              angle %= 3;
              if (angle !== 2.5 || -8.5 % 3 !== -2.5 || 8.5 % -3 !== 2.5) return 1;
              if (1 / negativeZero !== -infinity || 8.5 % infinity !== 8.5) return 2;
              const zeroDivisor = 8.5 % 0;
              const infiniteDividend = infinity % 3;
              if (zeroDivisor === zeroDivisor || infiniteDividend === infiniteDividend) return 3;
              return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
