namespace Caldril.TypeScript.Frontend.Tests;

// `f([])` where `T extends number[]`: TypeScript infers never[] for T.
// The callee uses the array through its constraint, so the fresh array holds the constraint's elements.
public sealed class EmptyArrayArgumentTests
{
    [Theory]
    [InlineData("""
        function fill<T extends number[]>(a: T): number { a.push(1); a.push(2); a[0] = 5; return a[0] + a.length; }
        console.log(fill([]), fill([7]));
        function touch<T extends number[]>(a: T): T { a.push(1); console.log(a.length); return a; }
        touch([]);
        """, "7 8\n1\n")]
    [InlineData("""
        function both<T extends string[]>(a: T, b: T): number { a.push("x"); return a.length + b.length; }
        function of<E, T extends E[]>(e: E, a: T): number { a.push(e); return a.length; }
        function two<T extends number[], U extends string[]>(a: T, b: U, n: number): number { a.push(n); b.push("q"); return a.length + b.length; }
        console.log(both([], ["y"]), both([], []), of(3, []), of("s", []), two([], [], 3));
        """, "2 1 1 1 2\n")]
    [InlineData("""
        interface P { x: number }
        function points<T extends P[]>(a: T): number { a.push({ x: 4 }); return a[0].x; }
        function mixed<T extends (number | string)[]>(a: T): number { a.push(1); a.push("s"); return a.length; }
        function rows<T extends number[][]>(a: T): number { a.push([1]); a[0].push(2); return a[0].length; }
        console.log(points([]), mixed([]), rows([]), rows([[]]));
        """, "4 2 2 1\n")]
    [InlineData("""
        const stored = <T extends number[]>(a: T): number => { a.push(1); return a.length; };
        class M { put<T extends number[]>(a: T): number { a.push(1); return a.length; } static put<T extends number[]>(a: T): number { a.push(2); return a[0]; } }
        function outer<T extends number[]>(a: T): number { return stored2(a); }
        function stored2<T extends number[]>(a: T): number { a.push(1); return a.length; }
        console.log(stored([]), new M().put([]), M.put([]), outer([]));
        """, "1 1 2 1\n")]
    [InlineData("""
        function next<T extends readonly number[]>(a: T): string { return a.map(x => x + 1).join("-") + a.indexOf(3); }
        function size<T extends number[] | string>(a: T): number { return a.length; }
        console.log(next([]), next([1]), size([]), size("ab"));
        """, "-1 2-1 0 2\n")]
    // A tag's substitution is an argument.
    [InlineData("""
        function tag<T extends number[]>(s: TemplateStringsArray, a: T): number { a.push(1); return a.length + s.length; }
        console.log(tag`a${[]}b`, tag`a${[4]}`);
        """, "3 4\n")]
    // Another parameter or a used result sees the inferred never[]: the array keeps that type.
    [InlineData("""
        function same<T extends number[]>(a: T): T { return a; }
        function count<T extends number[]>(a: T, f: (t: T) => number): number { return f(a); }
        const r = same([]);
        console.log(r.length, count([], t => t.length));
        """, "0 0\n")]
    public async Task AnEmptyLiteralHoldsTheConstraintsElements(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput);
        Assert.Equal(0, run.ExitCode);
    }

    // `length` read in a function that also writes the array.
    [Fact]
    public async Task TheLengthIsReadThroughTheConstraint()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function add<T extends number[]>(a: T): number { a.push(1); return a.length; }
            console.log(add([4, 5]));
            """);
        Assert.Equal("3\n", run.StandardOutput);
    }
}
