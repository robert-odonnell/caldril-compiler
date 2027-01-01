namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class CapturedNarrowingRegressionTests
{
    [Fact]
    public async Task ImmutableGuardFactsHoldInLambdasCreatedAfterTheGuard()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Point { x: number; y: number; }
            interface Vertex { point?: Point; }
            function nearAny(vertex: Vertex, targets: number[]): boolean {
                const a = vertex.point;
                if (a === undefined) return false;
                return targets.some((t) => Math.abs(a.x - t) < 0.5 && targets.every((u) => a.y > u - 100));
            }
            function makeReader(vertex: Vertex): () => number {
                const a = vertex.point;
                if (a === undefined) return () => -1.5;
                return () => a.x + a.y;
            }
            function main(): number {
                const vertex: Vertex = { point: { x: 2, y: 3 } };
                const empty: Vertex = {};
                if (!nearAny(vertex, [7, 2.25])) return 1;
                if (nearAny(vertex, [7])) return 2;
                if (nearAny(empty, [2])) return 3;
                const read = makeReader(vertex);
                const readers = [read, makeReader(empty)];
                if (read() !== 5 || read() !== 5) return 4;
                if (readers[1]() !== -1.5) return 5;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task UnionAndStringChoiceCapturesUseTheirRuntimeCarrier()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Mode = 'fast' | 'slow';
            function probe(mode: Mode, value: string | undefined): () => string {
                return () => mode + ':' + (typeof value === 'undefined' ? 'none' : value);
            }
            function main(): number {
                if (probe('slow', undefined)() !== 'slow:none') return 1;
                if (probe('fast', 'abc')() !== 'fast:abc') return 2;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task StringAndUndefinedUnionsJoinTextByTheirRuntimeAlternative()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Result { feature: string; message?: string; }
            function describe(r: Result): string { return `${r.feature}: ${r.message}`; }
            function append(text: string, extra: string | undefined): string { let result = text; result = result + extra; return result; }
            function maybe(value: string | undefined | null): string { return 'value=' + value; }
            function main(): number {
                if (describe({ feature: 'f1', message: 'bad edge' }) !== 'f1: bad edge') return 1;
                if (describe({ feature: 'f2' }) !== 'f2: undefined') return 2;
                if (append('a', 'b') !== 'ab' || append('a', undefined) !== 'aundefined') return 3;
                if (maybe(null) !== 'value=null' || maybe(undefined) !== 'value=undefined' || maybe('x') !== 'value=x') return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
