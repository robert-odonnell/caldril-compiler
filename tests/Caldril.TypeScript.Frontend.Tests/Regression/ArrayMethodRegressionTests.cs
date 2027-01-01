namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class ArrayMethodRegressionTests
{
    [Fact]
    public async Task NestedArraysFlattenAndFoldRightWithoutReversingOrDuplicatingElements()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class Item { value: number = 4; }
            function main(): number {
                const item = new Item();
                const nested: Item[][] = [[item], [], [item]];
                const flat = nested.flat();
                if (flat.length !== 2 || flat[0] !== item || flat[1] !== item) return 1;
                flat[0].value = 7;
                if (nested[2][0].value !== 7) return 2;
                const terms: string[][] = [['a', 'b'], ['c']];
                const result = terms.flat().reduceRight((acc, term) => `max(${term}, ${acc})`);
                if (result !== 'max(a, max(b, c))') return 3;
                const values: number[] = [1, 2, 3];
                if (values.reduceRight((acc, term) => acc * 10 + term, 0) !== 321) return 4;
                const empty: number[] = [];
                if (empty.reduceRight((acc, term) => acc + term, 9) !== 9) return 5;
                const single = ['last'];
                if (single.reduceRight((acc, term) => 'called') !== 'last') return 6;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task EmptyRightFoldWithoutInitialValueThrows()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function main(): number {
                const empty: string[] = [];
                try { empty.reduceRight((acc, term) => acc + term); } catch { return 42; }
                return 1;
            }
            const result = main();
            if (result !== 42) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task CollectionCallbacksInferTypesAndPreserveTupleContext()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Row { readonly name: string; readonly value: number; }
            function main(): number {
                const rows: Row[] = [{name: 'a', value: 2}, {name: 'b', value: 3}];
                const pairs: [string, number][] = rows.map(p => [p.name, p.value]);
                if (pairs[1][0] !== 'b' || pairs[0][1] !== 2) return 1;
                const selected = rows.filter(p => p.value > 2);
                if (selected.length !== 1 || selected[0] !== rows[1]) return 2;
                const labels = rows.map((p, index) => p.name + index.toFixed(0));
                if (labels.join('/') !== 'a0/b1' || labels.join() !== 'a0,b1') return 3;
                const values = rows.flatMap(p => [p.value, p.value + 1]);
                if (values.reduce((sum, value) => sum + value, 0) !== 12) return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task CallbackIterationCapturesInitialLengthAndSeesUpdatedElements()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function main(): number {
                const values: number[] = [1, 2];
                const mapped = values.map((value, index) => {
                    if (index === 0) { values[1] = 7; values.push(9); }
                    return value;
                });
                if (mapped.length !== 2 || mapped[1] !== 7 || values.length !== 3) return 1;
                const empty: string[] = [];
                if (empty.join('/') !== '') return 2;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task PushMutatesAliasesAndCollectsVariadicAndSpreadValuesOnce()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Counter { calls: number = 0; }
            function receiver(values: number[], counter: Counter): number[] { counter.calls++; return values; }
            function value(counter: Counter): number { counter.calls++; return counter.calls; }
            function main(): number {
                const counter = new Counter();
                const values: number[] = [10];
                const alias = values;
                const length = receiver(values, counter).push(value(counter), value(counter));
                if (length !== 3 || counter.calls !== 3 || alias.length !== 3 || alias[1] !== 2 || alias[2] !== 3) return 1;
                if (values.push() !== 3) return 2;
                if (values.push(...alias) !== 6 || alias[3] !== 10 || alias[5] !== 3) return 3;
                const words: string[] = [];
                const same = words;
                words.push('a', 'b');
                if (same.length !== 2 || same[1] !== 'b') return 4;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task IndexedCallbacksForEachAndSearchesFollowTypeScript()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Log { lines: string[] = []; }
            function main(): number {
                const log = new Log();
                const names: string[] = ['a', 'b', 'c'];
                names.forEach((name) => { log.lines.push(name); });
                names.forEach((name, k) => { log.lines.push(`${name}${k}`); });
                if (log.lines.join(',') !== 'a,b,c,a0,b1,c2') return 1;
                const values: number[] = [5, 6, 7, 8];
                const evens = values.filter((v, k) => k % 2 === 0);
                if (evens.length !== 2 || evens[0] !== 5 || evens[1] !== 7) return 2;
                if (!values.some((v, k) => k === 3 && v === 8) || values.some((v, k) => k > 3)) return 3;
                if (!values.every((v, k) => v === k + 5) || values.every((v, k) => k < 3)) return 4;
                if (values.findIndex((v) => v > 6) !== 2 || values.findIndex((v) => v > 60) !== -1) return 5;
                if (values.indexOf(7) !== 2 || values.indexOf(9) !== -1 || !values.includes(8) || values.includes(4)) return 6;
                if (names.indexOf('c') !== 2 || !names.includes('b')) return 7;
                const flags: boolean[] = [false, true];
                if (flags.indexOf(true) !== 1 || !flags.includes(false)) return 8;
                return 0;
            }
            const result = main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task EntriesInAForOfBindsTheIndexAndTheElement()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Section { readonly u: number; readonly name: string; }
            function main(): number {
                const sections: Section[] = [{ u: 2, name: 'a' }, { u: 3, name: 'b' }, { u: 5, name: 'c' }, { u: 7, name: 'd' }];
                let total = 0;
                let seen = '';
                for (const [i, s] of sections.entries()) {
                    if (i === 1) continue;
                    if (i === 3) break;
                    total += s.u * (i + 1) / 2;
                    seen += `${s.name}${i}`;
                }
                if (seen !== 'a0c2') return 1;
                return Math.trunc(total);
            }
            const result = main();
            if (result !== 8) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task SomeStopsAtItsFirstMatchAndIncludesComparesStringsByValue()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            const trace: number[] = [];
            console.log([1, 2, 3].some(n => { trace.push(n); return n === 2; }));
            console.log(trace.join(",")); console.log(["ab"].includes("a" + "b"));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n1,2\ntrue", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task ClassesKeepTheirOwnPushMethod()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box { push(n: number): number { return n + 1; } }
            console.log(new Box().push(8));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("9", run.StandardOutput.TrimEnd());
    }

    [Fact]
    public async Task PushChecksElementsAgainstReceiverType()
    {
        var result = await Toolchain.CompileAsync("""
            const a: number[] = []; a.push("wrong");
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }
}
