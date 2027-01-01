namespace Caldril.TypeScript.Frontend.Tests;

// What a sweep of generated programs over the library found: one table for each fault, run as one program.
// Expected values are JavaScript's.
public sealed class LibrarySweepTests
{
    private const string Show = """
        function show(x: unknown): string {
          if (x === undefined) return "undefined";
          if (x === null) return "null";
          if (typeof x === "string") return "'" + x + "'";
          if (typeof x === "number") return x === 0 && 1 / x < 0 ? "-0" : "" + x;
          if (typeof x === "boolean") return x ? "true" : "false";
          if (typeof x === "bigint") return x.toString() + "n";
          if (Array.isArray(x)) return "[" + [...x].map(y => show(y)).join() + "]";
          return "object";
        }

        """;

    // Each row's program ends in `return` of the value that is compared.
    private static async Task CheckAsync(string declarations, params (string Program, string Expected)[] rows)
    {
        var source = Show + declarations + "\n" + string.Concat(rows.Select(static (row, i) =>
            $"function row{i}(): unknown {{ {row.Program} }}\nconsole.log({i}, show(row{i}()));\n"));
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(string.Concat(rows.Select(static (row, i) => $"{i} {row.Expected}\n")), run.StandardOutput);
    }

    // A position and a 32-bit word have no -0.
    [Fact]
    public Task APositionIsNeverMinusZero() => CheckAsync("",
        ("return [1].indexOf(1, -0);", "0"),
        ("return [1].indexOf(1, -0.5);", "0"),
        ("return [1].lastIndexOf(1, -0);", "0"),
        ("return ['a'].lastIndexOf('a', -0.5);", "0"),
        ("return new Uint8Array([1]).indexOf(1, -0);", "0"),
        ("return new Float64Array([1]).lastIndexOf(1, -0.5);", "0"),
        ("return 'a'.indexOf('', -0);", "0"),
        ("return 'a'.lastIndexOf('', -0);", "0"),
        ("return 'a'.lastIndexOf('', -0.5);", "0"),
        ("return 'a'.lastIndexOf('a', -0);", "0"),
        ("return Math.imul(-0, 3);", "0"),
        ("return Math.imul(3, -0);", "0"),
        ("return Math.clz32(-0);", "32"));

    // sort orders the elements the array had when it was called, and writes them back: nothing is lost or doubled when
    // the comparator changes the array. Undefined and null go where the comparator puts them, as their types say.
    [Fact]
    public Task SortKeepsItsElements() => CheckAsync("""
        function sorted<T>(xs: T[], order: (x: T, y: T) => number): T[] { return xs.sort(order); }
        const count = (x: number | null | undefined): number => x ?? -1;
        """,
        ("const a = [4, 2, 3, 1]; a.sort((x, y) => { a[0] = 7; return x - y; }); return a;", "[1,2,3,4]"),
        ("const a = [4, 2, 3, 1]; a.sort((x, y) => { a.reverse(); return x - y; }); return a;", "[1,2,3,4]"),
        ("const a = [4, 2, 3, 1]; let n = 0; a.sort((x, y) => { if (n++ === 0) a.unshift(9); return x - y; }); return a;", "[1,2,3,4,1]"),
        ("const a = [4, 2, 3, 1]; let n = 0; a.sort((x, y) => { if (n++ === 0) a.push(9); return x - y; }); return a;", "[1,2,3,4,9]"),
        ("const a = [4, 2, 3, 1]; a.sort((x, y) => { a.length = 0; return x - y; }); return a;", "[1,2,3,4]"),
        ("const a = [2, 1, 3]; let n = 0; try { a.sort((x, y) => { if (n++ === 1) throw new Error('x'); return x - y; }); } catch { } return a;", "[2,1,3]"),
        ("const a = [2, 1]; return a.sort((x, y) => x - y) === a;", "true"),
        ("const a: (number | undefined)[] = [undefined, 0, 2]; return a.sort((x, y) => count(x) - count(y));", "[0,2,undefined]"),
        ("const a: (number | undefined)[] = [3, undefined, 1, undefined, 2]; return a.toSorted((x, y) => count(y) - count(x));", "[3,2,1,undefined,undefined]"),
        ("const a: (number | undefined)[] = [undefined, 1]; let seen = 0; a.sort(() => { seen++; return 0; }); return [seen, a];", "[0,[1,undefined]]"),
        ("const a: (number | null | undefined)[] = [undefined, 1, null, 2]; return a.sort((x, y) => count(x) - count(y));", "[null,1,2,undefined]"),
        ("const a: (string | undefined)[] = ['b', undefined, 'a']; return a.sort((x, y) => x === undefined || y === undefined ? 0 : x < y ? -1 : 1);", "['a','b',undefined]"),
        ("return sorted<number | undefined>([undefined, 2, undefined, 1], (x, y) => count(x) - count(y));", "[1,2,undefined,undefined]"),
        ("return sorted([2, 1], (x, y) => x - y);", "[1,2]"));

    // A link of an optional chain has the chain's absent value in its type; the array it is called on does not.
    [Fact]
    public Task ArrayMethodsWorkInAnOptionalChain() => CheckAsync("""
        const some = <T>(x: T): T | undefined => [x].at(0);
        const none = <T>(x: T): T | undefined => [x].at(1);
        """,
        ("return some([3, 1, 2])?.filter(x => x > 1);", "[3,2]"),
        ("return none([3, 1, 2])?.filter(x => x > 1);", "undefined"),
        ("return some([3, 1, 2])?.map(x => x + 1).filter(x => x > 2);", "[4,3]"),
        ("return some([1, undefined, 2])?.filter(x => x !== undefined);", "[1,2]"),
        ("return some<unknown[]>([3, 'a'])?.filter(x => typeof x === 'string');", "['a']"),
        ("return some([[1], [2, 3]])?.flat();", "[1,2,3]"),
        ("return some([1, 2])?.flat();", "[1,2]"),
        ("return some([1, 2])?.flatMap(x => [x, x]);", "[1,1,2,2]"),
        ("return some([1, 2])?.flatMap(x => x + 1);", "[2,3]"),
        ("return none([1, 2])?.flatMap(x => [x, x]);", "undefined"),
        ("return some([1, undefined, 0])?.join('-');", "'1--0'"),
        ("return some<(string | number)[]>(['a', 2])?.join();", "'a,2'"),
        ("return some(['b', 'a'])?.sort();", "['a','b']"),
        ("return new Map([[1, [2, 1]]]).get(1)?.toSorted((x, y) => x - y).filter(x => x > 1);", "[2]"));

    [Theory]
    [InlineData("a?.sort().join()", "10,2")]
    [InlineData("a?.filter((x): x is never => typeof x === 'string').length", "0")]
    [InlineData("o?.join()", "[object Object]")]
    [InlineData("(<T extends number[]>(x: T) => x.sort())([2, 10]).join()", "10,2")]
    [InlineData("(<T extends { q: number }[]>(x: T) => x.join())([{ q: 1 }])", "[object Object]")]
    public async Task ChainsAndConstraintsUseTheDirectCallsSemantics(string expression, string expected)
    {
        var run = await Toolchain.RunLevel4Async($$"""
            const a = [[2, 10]].at(0);
            const o = [[{ q: 1 }]].at(0);
            console.log({{expression}});
            """);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("(<T extends unknown[]>(x: T) => x.filter((y): y is { q: number } => true))([1])", "Narrowing filtered elements without testing them is not in Caldril at level 4. Test the element with typeof, instanceof or a discriminant comparison.")]
    [InlineData("u?.filter((x): x is { q: number } => true)", "Narrowing filtered elements without testing them is not in Caldril at level 4. Test the element with typeof, instanceof or a discriminant comparison.")]
    public async Task ARefusalReachesThroughAChainAndAConstraint(string expression, string message)
    {
        var compilation = await Toolchain.CompileAsync($$"""
            const a = [[2, 1]].at(0);
            const o = [[{ q: 1 }]].at(0);
            const u = [[1] as unknown[]].at(0);
            const r = {{expression}};
            """);
        Assert.False(compilation.Succeeded);
        Assert.Contains(compilation.Diagnostics.Items, item => item.Message.Contains(message, StringComparison.Ordinal));
    }

    private const string Joining = """
        interface S { j(): string }
        class O { a = 1; }
        class A<T> implements S { constructor(readonly xs: T[]) {} j() { return this.xs.join(); } }

        """;

    // A generic `join` reached through an interface, whose call does not name the receiver that has the elements: the place
    // where the instance is given as one says what they are.
    [Theory]
    [InlineData("const s: S = new A([1, 2]); console.log(s.j());", "1,2")]
    [InlineData("const a = new A([new O()]); const s: S = new A(['a']); console.log(s.j(), a.xs.length);", "a 1")]
    [InlineData("const a = new A([new O()]); const s = { j() { return 's'; } }; console.log(new A([1]).j(), s.j(), a.xs.length);", "1 s 1")]
    [InlineData("class M<T> implements S { constructor(readonly xs: T[]) {} j() { return this.xs.join(); } me(): S { return this; } } console.log(new M(['a']).me().j(), new A([2]).j());", "a 2")]
    [InlineData("interface G { j<T>(x: T[]): string } class B implements G { j<T>(x: T[]) { return x.join(); } } const g: G = new B(); console.log(g.j([1]), g.j(['a']), new A([2]).j());", "1 a 2")]
    public async Task AJoinIsReachedThroughAnInterface(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(Joining + source);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("const s: S = new A([new O()]); console.log(s.j());", "[object Object]")]
    [InlineData("const ss: S[] = [new A([1]), new A([new O()])]; console.log(ss.map(s => s.j()).join(\"|\"));", "1|[object Object]")]
    [InlineData("const o: { s: S } = { s: new A([new O()]) }; console.log(o.s.j());", "[object Object]")]
    [InlineData("const make = (): A<O> => new A([new O()]); const m: () => S = make; console.log(m().j());", "[object Object]")]
    [InlineData("const f = (s: { j(): string }) => s.j(); console.log(f(new A([new O()])));", "[object Object]")]
    [InlineData("const f = <T extends S>(s: T) => s.j(); console.log(f(new A([new O()])));", "[object Object]")]
    [InlineData("function wrap<T>(x: T): S { return new A([x]); } console.log(wrap(new O()).j());", "[object Object]")]
    [InlineData("class M<T> implements S { constructor(readonly xs: T[]) {} j() { return this.xs.join(); } me(): S { return this; } } new M([1]).j(); console.log(new M([new O()]).me().j());", "[object Object]")]
    [InlineData("abstract class C { abstract j(): string; twice() { return this.j() + this.j(); } } class B<T> extends C { constructor(readonly xs: T[]) { super(); } j() { return this.xs.join(); } } new B([1]).j(); console.log(new B([new O()]).twice());", "[object Object][object Object]")]
    [InlineData("interface G { j<T>(x: T[]): string } class B implements G { j<T>(x: T[]) { return x.join(); } } const g: G = new B(); g.j([1]); console.log(g.j([new O()]));", "[object Object]")]
    public async Task AJoinThroughAnInterfaceUsesDefaultObjectText(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(Joining + "new A([1]).j();\n" + source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // `T extends string` has a string's methods, and so for the other values with methods and no fields.
    [Fact]
    public Task AConstrainedParameterHasItsConstraintsMethods() => CheckAsync("""
        const text = <T extends string>(x: T) => [x.toUpperCase(), x.at(1), x.split('b'), x.slice(1), x.indexOf('c'), x.toString(), x.match(/b(c)/)?.at(1)];
        function maybe<T extends string>(x?: T) { return x?.padEnd(3, '-'); }
        const number = <T extends number>(x: T) => [x.toFixed(1), x.toString(2), x.toPrecision(1)];
        const big = <T extends bigint>(x: T) => x.toString();
        const date = <T extends Date>(x: T) => [x.toISOString(), x.getTime(), x.getUTCDate()];
        const joined = <T extends (number | undefined)[]>(x: T) => x.join('-');
        class P { toString() { return 'p'; } }
        function texts<T extends readonly (P | number | undefined)[]>(x: T) { return x.join('+'); }
        function written<T extends (string | null)[]>(x: T) { x.push('c'); return x.join(); }
        function named<T extends P[]>(x: T) { return x.join(); }
        const picked = <T extends unknown[]>(x: T) => x.filter(y => typeof y === 'string');
        const flat = <T extends number[][]>(x: T) => x.flat();
        const either = <T extends 'ab' | 'cd'>(x: T) => x.codePointAt(0);
        """,
        ("return text<string>('abc');", "['ABC','b',['a','c'],'bc',2,'abc','c']"),
        ("return [maybe<string>('a'), maybe<string>()];", "['a--',undefined]"),
        ("return number<number>(2);", "['2.0','10','2']"),
        ("return big<bigint>(3n);", "'3'"),
        ("return date<Date>(new Date(0));", "['1970-01-01T00:00:00.000Z',0,1]"),
        ("return joined<(number | undefined)[]>([1, undefined, 0]);", "'1--0'"),
        ("return [texts<(P | number)[]>([1, new P()]), texts([2]), texts([undefined, new P()])];", "['1+p','2','+p']"),
        ("return written<(string | null)[]>(['a', null]);", "'a,,c'"),
        ("return named([new P(), new P()]);", "'p,p'"),
        ("return picked<unknown[]>([1, 'a']);", "['a']"),
        ("return flat([[1], [2]]);", "[1,2]"),
        ("return either('cd');", "99"));

    [Fact]
    public Task AnEmptyLiteralFillsATypedArray() => CheckAsync("",
        ("return new Int8Array([]).length;", "0"),
        ("return new BigInt64Array([]).length;", "0"),
        ("return Float64Array.from([]).length;", "0"),
        ("return Uint8Array.from([], x => x).length;", "0"),
        ("const a = new Uint8Array(2); a.set([], 1); return a.join();", "'0,0'"));

    [Theory]
    [InlineData("const a = [1, 2, 3]; console.log(a.find(x => { a.length = 1; return x > 5; }));")]
    [InlineData("const a = [1, 2, 3]; console.log(a.findLastIndex(x => { a.length = 0; return x > 5; }));")]
    public async Task AShortenedArrayReportsTheLostElement(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "InvalidArray");
        Assert.Equal(1, run.ExitCode);
        Assert.Contains("The callback made the array shorter", run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("console.log((1.5).toFixed(1.7));", "1.5")]
    [InlineData("console.log(Array.from({ length: -1 }, (_, i) => i).length);", "0")]
    [InlineData("const v: Map<string, number> | string = \"a\"; console.log(v === \"a\");", "true")]
    [InlineData("console.log(JSON.stringify(new Date(0)));", "\"1970-01-01T00:00:00.000Z\"")]
    [InlineData("const d = new Date(0); console.log(JSON.stringify({ at: d }));", "{\"at\":\"1970-01-01T00:00:00.000Z\"}")]
    public async Task ConversionsAndNarrowedValuesRun(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal(expected + "\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("console.log((1.5).toPrecision(0));", "use a whole number from 1 to 100")]
    public async Task AMessageSaysWhatToWrite(string source, string advice)
    {
        var result = await Toolchain.CompileAsync(source);
        if (!result.Succeeded)
        {
            Assert.Contains(result.Diagnostics.Items, item => item.Message.Contains(advice, StringComparison.Ordinal));
            return;
        }
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.NotEqual(0, run.ExitCode);
        Assert.Contains(advice, run.StandardError, StringComparison.Ordinal);
    }
}
