namespace Caldril.TypeScript.Frontend.Tests;

public sealed class ErasedCarrierAndOpenMethodTests
{
    [Fact]
    public async Task NestedParameterAndLoopPatternsReadTheInstantiatedPosition()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Row<A, B> = [[A, B], string];
            function first<A, B>([[a], label]: Row<A, B>): A {
              console.log(label);
              return a;
            }
            function seconds<A, B>(rows: Row<A, B>[]): B[] {
              const result: B[] = [];
              for (const [[, b], label] of rows) { console.log(label); result.push(b); }
              return result;
            }
            const numbers: Row<number, number> = [[1, 2], "numbers"];
            const mixed: Row<string, boolean> = [["yes", false], "mixed"];
            console.log(first(numbers), first(mixed));
            console.log(seconds([numbers])[0], seconds([mixed])[0]);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("numbers\nmixed\n1 yes\nnumbers\nmixed\n2 false\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task NestedPairBuiltAndOpenedInsideAGenericCallback()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function pair<A, B>(a: A, b: B): [A, B] { return [a, b]; }
            function map<T, U>(value: T, transform: (value: T) => U): U { return transform(value); }
            function three<A, B, C>(a: A, b: B, c: C): [A, B, C] {
              return map(pair(pair(a, b), c), ([[x, y], z]): [A, B, C] => [x, y, z]);
            }
            console.log(three(1, 2, 3).join(","));
            console.log(three("left", false, "right").join(","));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("1,2,3\nleft,false,right\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task OptionalMethodInFieldAndRequiredMethodAsCallbackKeepTheirSignatures()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Action<T> { apply(value: T): T; undo?(value: T): T; }
            class Saved<T> {
              readonly undo: ((value: T) => T) | undefined;
              readonly apply: (value: T) => T;
              constructor(action: Action<T>) { this.undo = action.undo; this.apply = action.apply; }
            }
            function apply<T>(action: Action<T>, values: T[]): T[] { return values.map(action.apply); }
            function getUndo<T, C extends Action<T>>(action: C): ((v: T) => T) | undefined {
              const { undo } = action;
              return undo;
            }
            function undo<T>(action: Action<T>, values: T[]): T[] {
              const callback = action.undo;
              return callback === undefined ? values : values.map(callback);
            }
            const n: Action<number> = { apply(v) { return v + 1; }, undo(v) { return v - 1; } };
            const s: Action<string> = { apply(v) { return v + "!"; } };
            console.log(`${apply(n, [1, 2]).join(",")} ${apply(s, ["hi"])[0]}`);
            console.log(new Saved(n).undo?.(5), getUndo<string, Action<string>>(s) === undefined);
            console.log(getUndo<number, Action<number>>(n)?.(9), new Saved(s).apply("ok"));
            console.log(`${undo(n, [7])[0]} ${undo(s, ["unchanged"])[0]}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("2,3 hi!\n4 true\n8 ok!\n6 unchanged\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    // Two detached reads have the same identity and neither supplies a receiver.
    [Fact]
    public async Task ReturnedMethodEvaluatesItsConstrainedReceiverOnce()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Reader<T> { read(value: T): T; }
            class Source { value = 2; read(n: number): number { return this.value + n; } }
            function pick<T, C extends Reader<T>>(next: () => C): (v: T) => T { return next().read; }
            const source = new Source();
            let reads = 0;
            function next(): Source { reads++; return source; }
            const a = pick<number, Source>(next);
            const b = pick<number, Source>(next);
            const alias = a;
            source.value = 5;
            try { a(3); } catch (e) { console.log(e instanceof TypeError); }
            console.log(source.read(3), source.read(2), reads, a === alias, a === b);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true\n8 7 2 true true\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task TupleCarriersInConstraintsReachMethodAndFieldReads()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Rows<A, B> { row: [A, B]; read(): [A, B]; }
            function first<A, B, C extends Rows<A, B>>(rows: C): A {
              const get = rows.read;
              const [a] = get();
              return a;
            }
            function second<A, B, C extends Rows<A, B>>({row: [, b]}: C): B { return b; }
            function forwarded<A, B, C extends Rows<A, B>>(rows: C): A { return first<A, B, C>(rows); }
            class Numbers {
              row: [number, number] = [1, 2];
              read(): [number, number] { return [3, 4]; }
            }
            const rows = new Numbers();
            console.log(forwarded<number, number, Numbers>(rows), second<number, number, Numbers>(rows));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("3 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task AReadonlyTupleCanBeReadThroughAWiderConstraint()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Rows<A, B> { read(): readonly [A, B]; }
            function first<A, B, C extends Rows<A, B>>(v: C): unknown {
              const get = v.read;
              return get()[0];
            }
            class Items { read(): [number, number] { return [1, 2]; } }
            console.log(first<unknown, unknown, Items>(new Items()) === 1);
            """);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task NullableElementWitnessReachesAConstrainedMethodRead()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Rows<A> { read(): (A | undefined)[]; }
            function first<A, C extends Rows<A>>(v: C): A | undefined {
              const get = v.read;
              return get()[0];
            }
            class Items { read(): (string | undefined)[] { return ["ok"]; } }
            console.log(first<string, Items>(new Items()));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("ok\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task ForwardedConstraintCanReadReadonlyElementsInOpenCode()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Rows<T> { read(): readonly T[]; }
            function first<T, C extends Rows<T>>(v: C): T { const get = v.read; return get()[0]; }
            function wider<T>(v: Rows<T>): unknown { return first<unknown, Rows<T>>(v); }
            const numbers: Rows<number> = { read() { return [1]; } };
            console.log(wider(numbers) === 1);
            """);
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task NullableArgumentOfReturnedClassKeepsItsNominalInstantiation()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Cell<T> {
              value: T;
              constructor(v: T) { this.value = v; }
              optional(): Cell<T | undefined> { return new Cell<T | undefined>(this.value); }
            }
            const cell = new Cell("hello").optional();
            console.log(cell.value);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("hello\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task CatchRequiresNarrowingBeforeDestructuring()
    {
        var compilation = await Toolchain.CompileAsync("""
            try { throw new Error("failed"); } catch ([first]) { console.log(first); }
            """);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2488", error.ExternalCode);
        Assert.StartsWith("Type 'unknown' must have a '[Symbol.iterator]()' method", error.Message, StringComparison.Ordinal);
    }
}
