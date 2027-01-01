namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class UnionTemplateRegressionTests
{
    [Fact]
    public async Task MapAndFlatMapInstantiateOverARecordUnion()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface A { readonly kind: 'a'; readonly x: number; }
            interface B { readonly kind: 'b'; readonly y: string; }
            type U = A | B;
            function pick(i: number): U { return i % 2 === 0 ? { kind: 'a', x: i } : { kind: 'b', y: 'b' }; }
            function main(): number {
              const xs: number[] = [1, 2, 3, 4];
              const us: U[] = xs.map((i) => pick(i));
              const kinds = us.map((u) => u.kind);
              const flat: U[] = us.flatMap((u) => [u, u]);
              let n = 0;
              for (const u of us) { if (u.kind === 'a') n += u.x; }
              return (n + flat.length + kinds.length) as number;
            }
            const result = main();
            if (result !== 18) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    [Fact]
    public async Task UndefinedStringAndTaskShapesInstantiateOverAUnion()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface A { readonly kind: 'a'; readonly x: number; }
            interface B { readonly kind: 'b'; readonly y: string; }
            type U = A | B;
            type S = string | A | B;
            function pick(i: number): U { return i % 2 === 0 ? { kind: 'a', x: i } : { kind: 'b', y: 'b' }; }
            function pickS(i: number): S { if (i > 2) return 'big'; return pick(i); }
            async function later(i: number): Promise<U> { return pick(i); }
            async function main(): Promise<number> {
              const xs: number[] = [1, 2, 3, 4];
              const us: U[] = xs.map((i) => pick(i));
              const maybe: (A | undefined)[] = us.map((u) => (u.kind === 'a' ? u : undefined));
              let n = 0;
              for (const m of maybe) { if (m !== undefined) n += m.x; }
              const nested: U[][] = us.map((u) => [u, u]);
              const flat: U[] = nested.flat();
              const onlyA: U[] = us.filter((u) => u.kind === 'a');
              const anyB = us.some((u) => u.kind === 'b');
              const ss: S[] = xs.map((i) => pickS(i));
              const labels = ss.map((s) => (typeof s === 'string' ? s : s.kind));
              const w: U = (await later(3));
              const fromTasks: U[] = [(await later(2)), (await later(4))];
              console.log(`${n} ${flat.length} ${onlyA.length} ${anyB} ${labels.join(',')} ${fromTasks.length} ${w.kind}`);
              return 0;
            }
            const result = await main();
            if (result !== 0) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("6 8 2 true b,a,big,big 2 b", run.StandardOutput.Trim());
    }
}
