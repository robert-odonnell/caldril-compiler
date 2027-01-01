namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class SourceSliceRegressionTests
{
    [Fact]
    public async Task ArraySliceTakesStartAndEndPositionsWithSourceClamping()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function same(actual: number[], expected: number[]): boolean {
                if (actual.length !== expected.length) return false;
                for (let index = 0; index < actual.length; index++) if (actual[index] !== expected[index]) return false;
                return true;
            }
            function main(): number {
                const xs: number[] = [10, 20, 30, 40, 50];
                if (!same(xs.slice(1, 3), [20, 30])) return 1;
                if (!same(xs.slice(2), [30, 40, 50])) return 2;
                if (!same(xs.slice(-2), [40, 50])) return 3;
                if (!same(xs.slice(1, -1), [20, 30, 40])) return 4;
                if (!same(xs.slice(3, 1), [])) return 5;
                if (!same(xs.slice(-9, 99), xs)) return 6;
                if (!same(xs.slice(1.9, 3.9), [20, 30])) return 7;
                const nan = 0 / 0;
                if (!same(xs.slice(nan), xs)) return 8;
                const copy = xs.slice();
                copy[0] = 99;
                if (xs[0] !== 10 || copy.length !== 5) return 9;
                const start: number = 4;
                if (!same(xs.slice(start), [50])) return 10;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task ReduceWithoutInitialStartsFromTheFirstElementAndRejectsEmpty()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Area { name: string; size: number }
            function area(name: string, size: number): Area { return { name, size }; }
            function main(): number {
                const seen: string[] = [];
                const areas = [area('a', 2), area('b', 5), area('c', 5), area('d', 1)];
                const largest = areas.reduce((best: Area, next: Area): Area => {
                    seen.push(best.name + next.name);
                    return next.size > best.size ? next : best;
                });
                if (largest.name !== 'b') return 1;
                if (seen.join(',') !== 'ab,bc,bd') return 2;
                const one = [area('x', 1)];
                if (one.reduce((l: Area, r: Area): Area => r).name !== 'x') return 3;
                const empty: Area[] = [];
                try { empty.reduce((l: Area, r: Area): Area => r); } catch { return 0; }
                return 4;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
