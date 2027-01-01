namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ReadonlyArrayParameterTests
{
    // The actual array remains live and each
    // read is checked against the element type of the declared constraint.
    [Fact]
    public async Task LoopsAndSpreadsReadTheActualSlots()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function count(...items: (number | string)[]): number { return items.length; }
            function loop<T extends (number | string)[]>(p: T): number {
              let n = 0;
              for (const x of p) if (typeof x === "number") n += x;
              return n;
            }
            function index<T extends (number | string)[]>(p: T): string {
              let text = "";
              for (let i = 0; i < p.length; i++) text += String(p[i]);
              return text;
            }
            function copy<T extends (number | string)[]>(p: T): number {
              return [...p].length + count(...p);
            }
            const xs: number[] = [1, 2, 3];
            console.log(loop(xs), index(xs), index(["a", "b"]), copy(xs));
            """);
        Assert.Equal("6 123 ab 6\n", run.StandardOutput);
    }

    // Built-in iterators are consumed at the call.
    [Fact]
    public async Task IteratorsConsumeTheActualArray()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function walk<T extends readonly (number | string)[]>(p: T): void {
              let pairs = "";
              for (const [i, x] of p.entries()) pairs += String(i) + String(x);
              console.log(pairs, [...p.values()].join(","), Array.from(p.keys()).join(","));
            }
            const xs: number[] = [4, 5];
            walk(xs);
            """);
        Assert.Equal("0415 4,5 0,1\n", run.StandardOutput);
    }

    // The recursive call gets A[] whether the
    // element came from a fold (ExercismGapTests), a loop or an index.
    [Theory]
    [InlineData("for (const item of xs) {")]
    [InlineData("for (let i = 0; i < xs.length; i++) { const item = xs[i];")]
    public async Task RecursiveLoopsKeepTheElementWitness(string start)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            function visit<A, T extends (A | A[])[]>(xs: T): A[] {
              let out: A[] = [];
              {{start}}
                if (Array.isArray(item)) out = out.concat(visit(item));
                else out.push(item);
              }
              return out;
            }
            const xs: (number | number[])[] = [1, [2, 3], 4];
            console.log(visit<number, (number | number[])[]>(xs).join(","));
            """);
        Assert.Equal("1,2,3,4\n", run.StandardOutput);
    }

    // A read-only callback observes the actual
    // source, including changes made through another reference between calls.
    [Fact]
    public async Task CallbacksCanReadTheirArrayWithoutWideningIt()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const xs: number[] = [1, 2, 3];
            function show(x: number | string, i: number, source: (number | string)[]): string {
              return String(source[i]) + String(x);
            }
            function named<T extends (number | string)[]>(p: T): string { return p.map(show).join(","); }
            function render<T extends (number | string)[]>(p: T): string {
              return p.map((x, i, source) => {
                if (i === 0) xs[1] = 8;
                return String(source[i]) + String(x);
              }).filter(x => x !== "33").join(",");
            }
            function keep<T extends (number | string)[]>(p: T): string {
              return p.filter(((x, i, source) => i < source.length - 1)).join(",");
            }
            function fold<T extends (number | string)[]>(p: T): number {
              return p.reduceRight((n: number, x, i, source) => n + source.length, 0);
            }
            console.log(render(xs), keep(xs), fold(xs), named(xs));
            """);
        Assert.Equal("11,88 1,8 9 11,88,33\n", run.StandardOutput);
    }

    // Proofs follow the resolved helper body.
    [Fact]
    public async Task ForwardingPreservesTheOriginalElementType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function last<U extends (number | string)[]>(q: U) { return q[q.length - 1]; }
            function size(q: (number | string)[]): number { return q.length; }
            function generic<U>(q: readonly U[]): U { return q[0]; }
            function first(q: readonly (number | string)[]) { return q[0]; }
            function read<T extends (number | string)[]>(p: T): void {
              console.log(first(p), size(p), last(p), generic(p));
            }
            const ns: number[] = [1, 2, 3];
            const ss: string[] = ["a", "b"];
            read(ns);
            read(ss);
            """);
        Assert.Equal("1 3 3 1\na 2 b a\n", run.StandardOutput);
    }

    // Only a fresh result or an accumulator can
    // take other arms of the constraint. A search need not match a slot.
    [Fact]
    public async Task SearchAndFreshResultsUseTheReadType()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function read<T extends (number | string)[]>(p: T): void {
              console.log(p.join(":"), p.includes("no"), p.indexOf(3), p.at(-1));
              console.log(p.slice(1).join(","), p.concat("end").join(","), p.reduce((a, x) => "ok"));
              console.log(p.some(x => x === 2), p.every(x => x !== "no"), p.find(x => x === 2), p.findIndex(x => x === 3));
            }
            const xs: number[] = [1, 2, 3];
            read(xs);
            console.log(xs.join(","));
            """);
        Assert.Equal("1:2:3 false 2 3\n2,3 1,2,3,end ok\ntrue true 2 2\n1,2,3\n", run.StandardOutput);
    }

    // With exact writable storage the ordinary
    // invariant path still permits mutation.
    [Fact]
    public async Task ExactWritableArgumentsStillWork()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function append<T extends (number | string)[]>(p: T): void { p.push("ok"); }
            const xs: (number | string)[] = [1];
            append(xs);
            console.log(xs.join(","));
            """);
        Assert.Equal("1,ok\n", run.StandardOutput);
    }

    // spec: CMP-HIL-006(12)
    [Fact]
    public async Task AClosureThatOnlyReadsTheLengthCanCaptureTheArray()
    {
        var run = await Toolchain.RunLevel4Async("""
            function visit<T extends (number | string)[]>(p: T) { const f = () => p.length; return f(); }
            const xs: number[] = [1, 2];
            console.log(visit(xs));
            """);
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
    }

    // CMP-HIL-006(12). A wider writable constraint is refused at the call.
    [Theory]
    [InlineData("p.push('bad')")]
    [InlineData("p.pop()")]
    [InlineData("p.shift()")]
    [InlineData("p.unshift('bad')")]
    [InlineData("p.splice(0, 1)")]
    [InlineData("p.sort()")]
    [InlineData("p.reverse()")]
    [InlineData("p.fill('bad')")]
    [InlineData("p.copyWithin(0, 1)")]
    [InlineData("p[0] = 'bad'")]
    [InlineData("p['push']('bad')")]
    [InlineData("p.length = 0")]
    [InlineData("p = p")]
    [InlineData("const q = p; q[0] = 'bad'")]
    [InlineData("const box = { p }")]
    [InlineData("return p")]
    [InlineData("return p.values()")]
    [InlineData("mutate(p)")]
    [InlineData("p.forEach(change)")]
    [InlineData("if (p.length === 0) p.pop()")]
    [InlineData("p.forEach((x, i, q) => { q[0] = 'bad' })")]
    [InlineData("p.reduce((n: number, x, i, q) => { q.push('bad'); return n; }, 0)")]
    public async Task EscapesRequireInvariantStorage(string body)
    {
        var source = $$"""
            function mutate(q: (number | string)[]) { q.push("bad"); }
            function change(x: number | string, i: number, q: (number | string)[]) { q.push("bad"); }
            function visit<T extends (number | string)[]>(p: T) { {{body}}; }
            const xs: number[] = [1, 2];
            visit(xs);
            """;
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var errors = result.Diagnostics.Items;
        var error = Assert.Single(errors, static diagnostic => diagnostic.Rule == "profile-assignability");
        // An indexed store is checked independently against the instantiated element type.
        if (body is "p[0] = 'bad'" or "const q = p; q[0] = 'bad'")
        {
            var store = Assert.Single(errors, static diagnostic => diagnostic.Rule == "keyed-write");
            Assert.Equal("visit(xs)", source[store.Span.Start..store.Span.End]);
            Assert.Equal(2, errors.Length);
        }
        else Assert.Single(errors);
        Assert.Equal("visit", source[error.Span.Start..error.Span.End]);
        Assert.Equal("Using 'number[]' under the writable array constraint '(string | number)[]' is not in Caldril at level 4. The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. Use a readonly array constraint or declare the array with the wider item type.",
            error.Message);
    }
}
