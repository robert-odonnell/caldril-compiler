namespace Caldril.TypeScript.Frontend.Tests.Regression;

public sealed class TupleRegressionTests
{
    // the supplied positions determine length, and the
    // checker determines the type of each optional, rest and trailing position.
    [Fact]
    public async Task OptionalAndRestPositionsKeepTheirLengthAndTypes()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function f(x?: number): void {}
            function size(p: Parameters<typeof f>): number { return p.length; }
            function score(t: [name: string, ...scores: number[]]): number {
                const [name, ...tail] = t;
                tail[0] = 100;
                if (t.push(...tail) !== 5 || t[3] !== 100) throw new Error("append");
                return name.length + t.length + t[1];
            }
            function suffix(t: [...number[], string]): number {
                return t.length;
            }
            function optional(t: [string, number?]): number {
                const [, x = 10] = t;
                return x;
            }
            function sum(...args: [string, ...number[]]): number { return args[0].length + args[1]; }
            const args: Parameters<typeof sum> = ["a", 4, 2];
            if (sum(...args) !== 5) throw new Error("spread");
            function missing(t: [number?]): boolean {
                const [x] = t;
                return x === undefined;
            }
            const [omitted]: [number?] = [];
            if (omitted !== undefined) throw new Error("literal");
            if (!missing([]) || !missing([undefined]) || missing([3])) throw new Error("binding");
            if (size([]) !== 0 || size([undefined]) !== 1 || size([1]) !== 1) throw new Error("length");
            if (optional(["x"]) !== 10 || optional(["x", 4]) !== 4) throw new Error("optional");
            if (score(["abc", 7, 8]) !== 15 || suffix([1, 2, "end"]) !== 3 || suffix(["end"]) !== 1)
                throw new Error("rest");
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // an optional position that the tuple leaves out reads as undefined.
    [Fact]
    public async Task MissingOptionalSubscriptIsUndefined()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function read(t: [number?]): number | undefined { return t[0]; }
            console.log(read([]));
            """);
        Assert.Equal("undefined", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task TruncatingThePrefixInAnAppendArgumentIsRefused()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            function append(t: [string, ...number[]]): void {
                function truncate(): number { t.length = 0; return 1; }
                t.push(truncate());
            }
            append(["head"]);
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message == LengthChange);
    }

    // A writable array constraint could add to the tuple that T names, so only a readonly one takes it.
    [Fact]
    public async Task AVariadicTupleNeedsAReadonlyConstraint()
    {
        const string body = "(t: readonly [string, ...T]): number { const [, ...rest] = t; return rest.length; } console.log(size([\"a\", 1, 2]));";
        var run = await Toolchain.CompileAndRunAsync("function size<T extends readonly number[]>" + body);
        Assert.Equal((0, "2\n"), (run.ExitCode, run.StandardOutput));
        var result = await Toolchain.CompileAsync("function size<T extends number[]>" + body);
        Assert.Null(result.Image);
        Assert.StartsWith("Using '[1, 2]' under the writable array constraint 'number[]'", Assert.Single(result.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    private const string LengthChange =
        "Changing the length of a tuple is not in Caldril at level 2. Use an array for a variable number of items.";

    // spec: CMP-HIL-006(13)
    [Theory]
    [InlineData("function f(t: [string, ...number[]], i: number) { t[i] = 1; }", "Writing through an index that can select incompatible tuple positions is not in Caldril at level 2. Write a known position such as t[0], or use an array with one element type.")]
    [InlineData("function f(t: [number, string], i: number) { t[i] = 5; }", "Writing through an index that can select incompatible tuple positions is not in Caldril at level 2. Write a known position such as t[0], or use an array with one element type.")]
    [InlineData("function f(t: [number, string]) { t.push(1); }", LengthChange)]
    [InlineData("function f(t: [string, ...number[]]) { t.reverse(); }", "Array.reverse on a tuple with incompatible position types is not in Caldril at level 2. Use toReversed() to make a copy.")]
    [InlineData("function f(t: [number?]) { t.push(2); }", LengthChange)]
    [InlineData("function f(t: [number, ...number[]]) { const a: number[] = t; a.push(2); }", "Writing or deleting a field through an incompatible type is not in Caldril at level 2. The source type is '[number, ...number[]]' and the destination is 'number[]'. Write through the original type or make a separate copy.")]
    public async Task InvalidVariableTupleWritesAreRefused(string source, string reason)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile && d.Message == reason);
    }

    [Theory]
    [InlineData("function f(t: [string, ...number[]]) { t.push('bad'); console.log(t[1] + 1); } f(['a']);", "t.push('bad')")]
    [InlineData("function f(t: [number]) { const a: [number, ...number[]] = t; a.push(2); console.log(t.length); } f([1]);", "t")]
    [InlineData("type List = [string,...number[]]; function f(t:List){ const u=t; u['push'](...['bad']); }", "u['push'](...['bad'])")]
    public async Task AnAppendCannotInvalidateTheOriginalTuple(string source, string at)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile &&
            source[d.Span.Start..d.Span.End] == at);
    }

    [Fact]
    public async Task TheCheckerRejectsAStringInANumericRest()
    {
        var result = await Toolchain.CompileAsync("const t: [string, ...number[]] = ['a', 'b'];");
        Assert.Null(result.Image);
        Assert.Equal("TS2322", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task AFixedTupleIsWrittenWhereEachPossiblePositionTakesTheValue()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const pair: [number, number] = [1, 2];
            for (let i = 0; i < 2; i++) pair[i] = pair[i] * 2;
            pair.reverse();
            function set(t: [number, number | string], i: 0 | 1): void { t[i] = 7; }
            const mixed: [number, number | string] = [1, "a"];
            set(mixed, 1);
            mixed[0]++;
            console.log(pair.join(), mixed[0], mixed[1]);
            """);
        Assert.Equal((0, "4,2 2 7\n"), (run.ExitCode, run.StandardOutput.Replace("\r\n", "\n")));
    }

    [Fact]
    public async Task FixedTuplesPreserveHeterogeneousTypesThroughCallsAndDestructuring()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function pair(value: number, label: string): [number, string] { return [value, label]; }
            function main(): number {
                const values: [number, string][] = [pair(4, 'four'), [7, 'seven']];
                const [value, label] = values[0];
                const second: [number, string] = values[1];
                second[0] = 9;
                return (value + second[0] + label.length + second.length) as number;
            }
            const result = main();
            if (result !== 19) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Empty(run.StandardError);
    }

    [Fact]
    public async Task PartStyleRowsKeepCallbacksRecordsArraysAndWideFields()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Quantity { readonly value: number; }
            interface Document { readonly bodies: number; }
            async function build(): Promise<Document> { return {bodies: 3}; }
            const rows: readonly [string, string, readonly string[], () => Promise<Document>, Quantity, number][] = [
                ['part', 'Part name', ['body'], build, {value: 4}, 5]
            ];
            async function main(): Promise<number> {
                const [id, , names, builder, width, bottom] = rows[0];
                const built = (await builder());
                return (id.length + names.length + built.bodies + width.value + bottom) as number;
            }
            const result = await main();
            if (result !== 17) throw new Error(`unexpected result ${result}`);
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }

    // A tuple of different types holds its elements in one carrier, and the chain's own undefined is not the element's.
    [Theory]
    [InlineData("[string[], number]", "[['a', 'b'], 1]", "t?.[0].length", "2", "undefined")]
    [InlineData("[string, number]", "['abc', 1]", "t?.[0].toUpperCase()", "ABC", "undefined")]
    [InlineData("[string, number]", "['abc', 1]", "t?.[1].toFixed(1)", "1.0", "undefined")]
    [InlineData("[Set<string>, number]", "[new Set(['a']), 1]", "t?.[0].size", "1", "undefined")]
    [InlineData("[{ a: number }, string]", "[{ a: 5 }, '']", "t?.[0].a", "5", "undefined")]
    [InlineData("[C, string]", "[new C(), '']", "t?.[0].twice()", "8", "undefined")]
    [InlineData("[(x: number) => number, string]", "[x => x + 1, '']", "t?.[0](2)", "3", "undefined")]
    [InlineData("[string, ...number[]]", "['ab', 1, 2]", "t?.[0].length", "2", "undefined")]
    [InlineData("[string[] | undefined, number]", "[undefined, 1]", "t?.[0]?.length", "undefined", "undefined")]
    [InlineData("[string[] | undefined, number]", "[['a'], 1]", "t?.[0]?.[0]?.length", "1", "undefined")]
    [InlineData("[number, string?]", "[1]", "t?.[1]?.length", "undefined", "undefined")]
    [InlineData("[number, string?]", "[1, 'xy']", "t?.[1]?.length", "2", "undefined")]
    public async Task AMemberIsReadFromAnElementOfAnOptionalTuple(string type, string value, string read, string present, string absent)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            class C { n = 4; twice(): number { return this.n * 2; } }
            function use(t: {{type}} | undefined): string { return `${{{read}}}`; }
            console.log(use({{value}}), use(undefined));
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal($"{present} {absent}", run.StandardOutput.Trim());
    }

    [Fact]
    public async Task InvalidTupleValuesAreRejected()
    {
        var result = await Toolchain.CompileAsync("""
            const pair: [number, string] = [1, 2];
            """);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("string", StringComparison.OrdinalIgnoreCase));
    }
}
