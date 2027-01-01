namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class DictionaryRegressionTests
{
    [Fact]
    public async Task DictionaryAccessPreservesMissingValuesAndEvaluatesAssignmentsOnce()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Pt {x: number; y: number;}
            class Counter { value: number = 0; }
            function main(): number {
              const points: Record<string, Pt | undefined> = {};
              const counter = new Counter();
              const target = (): Record<string, Pt | undefined> => { counter.value += 1; return points; };
              const key = (): string => { counter.value += 10; return 'first'; };
              const point = (): Pt => { counter.value += 100; return {x: 5, y: 6}; };
              const written = (target()[key()] = point());
              if (counter.value !== 111) return (20 + counter.value) as number;
              if (written.x !== 5) return 1;
              points.extra = {x: 7, y: 8};
              const first = points['first'];
              if (first === undefined) return 2;
              if (first.y !== 6) return 3;
              const extra = points.extra;
              if (extra === undefined) return 4;
              if (extra.x !== 7 || points.missing !== undefined) return 5;
              const numeric: Record<string, number | undefined> = {};
              numeric['answer'] = 9007199254740991;
              const answer = numeric.answer;
              if (typeof answer !== 'number') return 6;
              if (answer !== 9007199254740991 || typeof numeric.absent !== 'undefined') return 7;
              return Object.entries(points).length === 2 ? 0 : 8;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task SatisfiesRecordChecksEveryFieldAgainstTheValueType()
    {
        var result = await Toolchain.CompileAsync("""
            const values = { good: 1, bad: "wrong" } satisfies Record<string, number>;
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }
}
