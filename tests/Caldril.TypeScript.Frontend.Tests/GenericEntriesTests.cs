namespace Caldril.TypeScript.Frontend.Tests;

// The iterators of an array whose type is a type parameter with an array for its constraint.
public sealed class GenericEntriesTests
{
    [Theory]
    [InlineData("function f<A extends readonly number[]>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f([3, 1]);", "0 3\n1 1")]
    [InlineData("function f<A extends number[]>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f([3, 1]);", "0 3\n1 1")]
    [InlineData("function f<A extends readonly string[]>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f([\"a\", \"b\"]);", "0 a\n1 b")]
    [InlineData("function f<A extends readonly boolean[]>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f([true, false]);", "0 true\n1 false")]
    [InlineData("function f<A extends readonly (number | undefined)[]>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f([3, undefined]);", "0 3\n1 undefined")]
    [InlineData("function f<T>(xs: readonly T[]): void { for (const [i, x] of xs.entries()) console.log(i, x === xs[i]); } f([3, 1]); f([\"a\"]);", "0 true\n1 true\n0 true")]
    [InlineData("function f<T extends number>(xs: readonly T[]): void { for (const [i, x] of xs.entries()) console.log(i, x + 1); } f([3, 1]);", "0 4\n1 2")]
    [InlineData("function f<A extends readonly number[]>(xs: A): void { for (const i of xs.keys()) console.log(i); for (const x of xs.values()) console.log(x + 1); } f([3, 1]);", "0\n1\n4\n2")]
    [InlineData("function f<A extends readonly number[]>(xs: A): void { for (const e of xs.entries()) console.log(e[0], e[1] + 1); } f([3, 1]);", "0 4\n1 2")]
    [InlineData("function f<A extends readonly number[]>(xs: A) { return [...xs.entries()].map(([i, x]) => i * 10 + x).join(); } console.log(f([3, 1]));", "3,11")]
    [InlineData("function f<A extends readonly number[]>(xs: A): void { [...xs.entries()].forEach(([i, x]) => console.log(i, x)); } f([3, 1]);", "0 3\n1 1")]
    [InlineData("function f<A extends readonly number[]>(xs: A) { return Array.from(xs.entries(), ([i, x]) => i + x).join(); } console.log(f([3, 1]));", "3,2")]
    [InlineData("function f<A extends readonly number[]>(xs: A) { return new Map(xs.entries()).get(1); } console.log(f([3, 1]));", "1")]
    [InlineData("class C<A extends readonly number[]> { constructor(readonly xs: A) {} show() { for (const [i, x] of this.xs.entries()) console.log(i, x); } } new C([3, 1]).show();", "0 3\n1 1")]
    [InlineData("function f<A extends readonly number[]>(xs: A): void { const g = () => { for (const [i, x] of xs.entries()) console.log(i, x); }; g(); } f([3, 1]);", "0 3\n1 1")]
    [InlineData("function f<A extends readonly number[]>(xs: A): void { let i = 0; let x = 0; for ([i, x] of xs.entries()) console.log(i, x); } f([3, 1]);", "0 3\n1 1")]
    [InlineData("function f<A extends readonly [number, number]>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f([3, 1]);", "0 3\n1 1")]
    [InlineData("function f<A extends Set<number>>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); } f(new Set([3, 1]));", "3 3\n1 1")]
    [InlineData("function f<A extends Map<number, number>>(xs: A): void { for (const [i, x] of xs.entries()) console.log(i, x); for (const [i, x] of xs) console.log(i, x); } f(new Map([[3, 1]]));", "3 1\n3 1")]
    [InlineData("function f<A extends Map<string, number>>(m: A) { return [...m].length + [...m.entries()][0][1] + [...m.values()][0] + Array.from(m.keys()).length + Array.from(m)[0][1] + new Map(m).size; } console.log(f(new Map([[\"a\", 4]])));", "15", 3)]
    [InlineData("function f<A extends Set<number>>(s: A) { for (const x of s) console.log(x + 1); return [...s].length + [...s.values()][0] + Array.from(s, x => x * 2)[0] + new Set(s).size + new Set<number | string>(s).size; } console.log(f(new Set([4])));", "5\n15", 3)]
    [InlineData("function f<A extends ReadonlyMap<number, string>>(m: A): void { for (const [k, v] of m) console.log(k, v); for (const k of m.keys()) console.log(k); for (const [k, v] of m.entries()) console.log(k, v); } f(new Map([[1, \"a\"]]));", "1 a\n1\n1 a")]
    [InlineData("async function f<A extends readonly number[]>(xs: A) { for await (const [i, x] of xs.entries()) console.log(i, x); } await f([3, 1]);", "0 3\n1 1")]
    public async Task AnIteratorOfAGenericArray(string source, string expected, int level = 4)
    {
        var selected = level == 4 ? Toolchain.Level4.Value : Toolchain.Level3.Value;
        var compilation = await Toolchain.CompileAtLevelAsync(selected, source);
        Assert.Equal("", string.Join(" | ", compilation.Diagnostics.Items.Select(static item => item.Message)));
        Assert.Equal(expected + "\n", (await Toolchain.RunAtLevelAsync(selected, source)).StandardOutput);
    }
}
