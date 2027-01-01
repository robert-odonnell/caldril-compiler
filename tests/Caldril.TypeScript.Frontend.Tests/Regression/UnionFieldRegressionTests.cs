namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class UnionFieldRegressionTests
{
    [Fact]
    public async Task CommonFieldsDispatchOnceAndLiteralDiscriminantsNarrowVariants()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Line {type: 'line'; id: string; length: number;}
            interface Circle {type: 'circle'; id: string; radius: number;}
            class Counter {count: number = 0;}
            function next(counter: Counter, value: Line | Circle): Line | Circle {counter.count++; return value;}
            function measure(value: Line | Circle): number {
              const line = value.type === 'line';
              if (!line) return value.radius;
              else return value.length;
            }
            function reverse(value: Line | Circle): number {
              return 'circle' !== value.type ? value.length : value.radius;
            }
            function continued(value: Line | Circle): number {
              if (value.type !== 'line') return 0;
              return value.length;
            }
            function main(): number {
              const line: Line = {type: 'line', id: 'abc', length: 4};
              const circle: Circle = {type: 'circle', id: 'z', radius: 5};
              const counter = new Counter();
              const id = next(counter, line).id;
              return (id.length + counter.count + measure(line) + measure(circle) + reverse(circle) + continued(line) + continued(circle)) as number;
            }
            const result = main();
            if (result !== 22) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task CommonFieldReadPreservesEachAlternativesValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Value = {kind: "s"; data: string} | {kind: "n"; data: number}; function get(v: Value): string | number { return v.data; }
            console.log(get({kind:"s",data:"x"})); console.log(get({kind:"n",data:4}));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("x\n4", run.StandardOutput.TrimEnd());
    }
}
