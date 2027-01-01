namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericArrayMethodTests
{
    private static async Task Prints(string source, string expected,
        [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public Task StackAndSortedListKeepTheirElementAndCallbackTypes() => Prints("""
        class Stack<T> {
          private values: T[] = [];
          push(x: T): void { this.values.push(x); }
          pop(): T { return this.values.pop()!; }
        }
        class SortedList<T> {
          values: T[] = [];
          add(x: T, cmp: (a: T, b: T) => number): void {
            this.values.unshift(x);
            this.values.sort(cmp);
          }
          project<U>(f: (x: T) => U): U[] { return this.values.map(f); }
        }
        class Box { n: number; constructor(n: number) { this.n = n; } }
        function exercise<T>(x: T, y: T, rank: (t: T) => number): void {
          const stack = new Stack<T>(); stack.push(y); stack.push(x);
          const list = new SortedList<T>();
          list.add(stack.pop(), (a, b) => rank(a) - rank(b));
          list.add(stack.pop(), (a, b) => rank(a) - rank(b));
          console.log(list.project(rank).join(","));
        }
        exercise<number>(2, 1, n => n);
        exercise<string>("aa", "b", s => s.length);
        exercise<Box>(new Box(2), new Box(1), b => b.n);
        exercise<string | number>(2, "b", x => typeof x === "number" ? x : x.length);
        """, "1,2\n1,2\n1,2\n1,2");

    [Fact]
    public Task HeapUsesGenericArrayStorage() => Prints("""
        class Heap<T> {
          data: T[] = [];
          rank: (x: T) => number;
          constructor(rank: (x: T) => number) { this.rank = rank; }
          add(x: T): void {
            let i = this.data.push(x) - 1;
            while (i > 0) {
              const parent = Math.floor((i - 1) / 2);
              if (this.rank(this.data[parent]) <= this.rank(x)) break;
              this.data[i] = this.data[parent]; i = parent;
            }
            this.data[i] = x;
          }
          take(): T {
            const top = this.data[0];
            const last = this.data.pop()!;
            if (this.data.length === 0) return top;
            let i = 0;
            while (2 * i + 1 < this.data.length) {
              let j = 2 * i + 1;
              if (j + 1 < this.data.length && this.rank(this.data[j+1]) < this.rank(this.data[j])) j++;
              if (this.rank(last) <= this.rank(this.data[j])) break;
              this.data[i] = this.data[j]; i = j;
            }
            this.data[i] = last;
            return top;
          }
        }
        function drain<T>(xs: T[], rank: (x: T) => number): void {
          const heap = new Heap<T>(rank);
          for (const x of xs) heap.add(x);
          const out: number[] = [];
          while (heap.data.length > 0) out.push(rank(heap.take()));
          console.log(out.join(","));
        }
        class Box { n: number; constructor(n: number) { this.n = n; } }
        drain<number>([3, 1, 4, 2], x => x);
        drain<string>(["aaa", "a", "aaaa", "aa"], x => x.length);
        drain<Box>([new Box(3), new Box(1), new Box(4), new Box(2)], x => x.n);
        drain<string | number>(["aaa", 1, 4, "aa"], x => typeof x === "number" ? x : x.length);
        """, "1,2,3,4\n1,2,3,4\n1,2,3,4\n1,2,3,4");

    [Fact]
    public Task SearchesAndDedupeUseTheInstantiatedElementsEquality() => Prints("""
        function dedupe<T>(xs: readonly T[]): T[] {
          const result: T[] = [];
          for (const x of xs) { if (!result.includes(x)) result.push(x); }
          return result;
        }
        function search<T>(xs: readonly T[], x: T): void {
          console.log(xs.indexOf(x), xs.lastIndexOf(x), xs.includes(x), dedupe(xs).length);
        }
        search<number>([NaN, -0, 0, NaN], NaN);
        search<number>([-0, 0], 0);
        search<string>(["aa", "a".repeat(2), "x"], "aa");
        class Box { n = 1; }
        const box = new Box();
        search<Box>([box, new Box(), box], box);
        search<boolean | string | number>([1, "1", true, 1, NaN, NaN], 1);
        search<number | string>([NaN, "NaN", NaN], NaN);
        search<number | undefined>([undefined, 1, undefined], undefined);
        const counts = [1, 2, 1];
        console.log(counts.lastIndexOf(1, -2), counts.lastIndexOf(1, -4), counts.lastIndexOf(1, undefined));
        """, "-1 -1 true 2\n0 1 true 1\n0 1 true 2\n0 2 true 2\n0 3 true 4\n-1 -1 true 2\n0 2 true 2\n0 -1 0");

    [Fact]
    public Task CopiesMutationAndVisitsOnOpenElements() => Prints("""
        function pipeline<T, U>(xs: readonly T[], keep: (x: T) => boolean, map: (x: T) => U): U[] {
          return Array.from(xs).filter(keep).map(map);
        }
        function visit<T>(xs: readonly T[], first: T, last: T): T[] {
          const copy = [...xs].reverse();
          const removed = copy.splice(1, 1, first);
          copy.fill(last, 0, 1);
          copy.unshift(removed.shift()!);
          const pairs = copy.flatMap(x => [x, x]);
          const chunks: T[][] = [pairs.slice(1, 3), copy.slice(-1)];
          const all: T[] = chunks.flat();
          return all.concat(copy);
        }
        function ranks<T>(xs: readonly T[], rank: (x: T) => number): void {
          const keep = (x: T) => rank(x) > 0;
          const seen: number[] = [];
          xs.forEach(x => seen.push(rank(x)));
          console.log(xs.some(keep), xs.every(keep), xs.findIndex(keep), seen.join(","));
          console.log(rank(xs.find(keep) ?? xs[0]), rank(xs.findLast(keep) ?? xs[0]), rank(xs.at(-1) ?? xs[0]));
          console.log(xs.find(x => false) === undefined, xs.findLast(x => false) === undefined);
          console.log(xs.reduce((total, x) => total + rank(x), 0), rank(xs.reduce((a, b) => a)));
          console.log(Array.from(xs, rank).join(","));
          console.log(pipeline(visit(xs, xs[0], xs[2]), keep, rank).join(","));
        }
        class Box { n: number; constructor(n: number) { this.n = n; } }
        ranks<number>([0,1,2], n => n);
        ranks<string>(["","a","bb"], s => s.length);
        ranks<Box>([new Box(0),new Box(1),new Box(2)], b => b.n);
        ranks<string | number>(["",1,2], x => typeof x === "number" ? x : x.length);
        """, string.Join("\n", Enumerable.Repeat("true false 1 0,1,2\n1 2 2\ntrue true\n3 0\n0,1,2\n1,2,1,2", 4)));

    [Fact]
    public Task MapConvertsCallbackParametersAndResultsInTheTemplate() => Prints("""
        class Source<T> {
          xs: T[];
          constructor(xs: T[]) { this.xs = xs; }
          present(): boolean[] {
            const f = (x: T | undefined): boolean => x !== undefined;
            return this.xs.map(f);
          }
          maybe(): T { return this.xs.map<T | undefined>(x => x)[1] ?? this.xs[0]; }
        }
        const n = new Source<number>([1,2]);
        const s = new Source<string>(["a","bb"]);
        console.log("n", n.present().join(","), n.maybe());
        console.log("s", s.present().join(","), s.maybe());
        """,
        "n true,true 2\ns true,true bb");

    [Fact]
    public Task PrimitiveConstraintsAndUnionElementsUseTheirOwnText() => Prints("""
        function join<T extends string | number | boolean>(xs: readonly T[]): string {
          return xs.flat().join("/");
        }
        function sorted<T extends string>(xs: T[]): string { return xs.sort(undefined).join("|"); }
        function optional<T extends string>(xs: T[], cmp?: (a: T, b: T) => number): string {
          return xs.sort(cmp).join("|");
        }
        console.log("sorted", optional<string>(["a","bbb"]), optional<string>(["a","bbb"], (a,b) => b.length-a.length));
        const mixed: (string | number | boolean)[] = ["x", 21, false, "😀", true];
        console.log(mixed.join(" ")); console.log(join(mixed)); console.log(join<number>([1,2]));
        console.log(sorted<string>(["2", "1", "11"]));
        """,
        "sorted a|bbb bbb|a\nx 21 false 😀 true\nx/21/false/😀/true\n1/2\n1|11|2");

    [Fact]
    public async Task ConcatNeedsTheFlattenedElementType()
    {
        var compilation = await Toolchain.CompileAsync("""
            function rows<T extends readonly number[]>(xs: readonly T[]): number[] {
              return xs.flat().concat(xs.flatMap(row => row));
            }
            """);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2769", error.ExternalCode);
        Assert.StartsWith("No overload matches this call.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public Task FlatteningUsesAnArrayConstraint() => Prints("""
        function rows<T extends readonly number[]>(xs: readonly T[]): number[] {
          const left: number[] = xs.flat();
          return left.concat(xs.flatMap(row => row));
        }
        function scores<T extends number>(xs: T[], score: (x: number) => string): string[] {
          return xs.map(score);
        }
        console.log(rows([[1,2],[],[3]]).join(","));
        console.log(scores([7,8], n => "#" + n).join(","));
        """, "1,2,3,1,2,3\n#7,#8");

    [Fact]
    public async Task AnImporterStampsTheLibrarysPrivateArrayHelpers()
    {
        var search = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Search", [], ("search.ts", """
            export function contains<T>(first: T, second: T, key: T): boolean {
              const values: T[] = [first, second];
              return values.slice().includes(key);
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [search], [("app.ts", """
            import { contains } from "Search/search.ts";
            class Box { n = 2; }
            const one = new Box();
            console.log(contains<number>(1, NaN, NaN), contains<string>("ab", "cd", "a" + "b"));
            console.log(contains<Box>(one, new Box(), one), contains<Box>(one, one, new Box()));
            """)]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("true true\ntrue false\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("function flatten<T>(xs: T[]) { return xs.flat(); } console.log(flatten([[1,2],[3]]).length);", "3")]
    [InlineData("function flatten<T>(xs: T[]): number { const inner = () => ({ all: xs.flat() }); return inner().all.length; } console.log(flatten([[1,2],[3]]));", "3")]
    [InlineData("class Box<T> { items: T[] = []; all = this.items.flat(); } console.log(new Box<number[]>().all.length);", "0")]
    public Task WhatFlatLeavesOfATypeParameterStaysInTheGenericCode(string source, string expected) =>
        Prints(source, expected);

    [Fact]
    public async Task AnOpenFlattenedResultCannotBeAssertedAsT()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value,
            "function flatten<T extends { type: string }>(value: T | T[]): T[] { return [value].flat() as T[]; }");
        Assert.Null(result.Image);
        Assert.Contains("Asserting an object type without a distinguishing tag is not in Caldril at level 2.", Assert.Single(result.Diagnostics.Items).Message);
    }

    [Theory]
    [InlineData("function flatten<T extends { type: string }>(value: T | T[]) { return [value].flat(); } const e = { type: 'add' }; console.log(flatten(e).length, flatten([e, e]).length);", "1 2")]
    [InlineData("function flatten<T>(xs: T[]): number { return xs.flat().length; } console.log(flatten([1, 2]), flatten([[1, 2], [3]]));", "2 3")]
    [InlineData("function flatten<T>(xs: (T | undefined)[]): string { return xs.flat().map(x => typeof x).join(); } console.log(flatten([1, undefined]), flatten([[1, 2], undefined]));", "number,undefined number,number,undefined")]
    [InlineData("function flatten<T>(xs: T[]): T[] { return xs.flatMap(x => x); } console.log(flatten([1, 2]).join(), flatten<number | number[]>([1, [2, 3]]).length);", "1,2 3")]
    public async Task AnElementOfATypeParameterIsFlattenedWhenItIsAnArray(string source, string expected) =>
        Assert.Equal(expected + "\n", (await Toolchain.CompileAndRunAsync(source)).StandardOutput.Replace("\r\n", "\n"));

    [Theory]
    [InlineData("xs.flat()")]
    [InlineData("xs.flatMap(x => x)")]
    public async Task AnArrayConstraintIsFlattenedAsTheArrayThatIsThere(string operation) =>
        Assert.Equal("1,2 a,1\n", (await Toolchain.CompileAndRunAsync(
            $"function rows<T extends readonly (number | string)[]>(xs: T[]) {{ return {operation}; }} const a: number[][] = [[1], [2]]; console.log(rows(a).join(), rows([[\"a\", 1]]).join());")).StandardOutput.Replace("\r\n", "\n"));

    [Fact]
    public async Task JoinChecksForwardedPrimitiveInstantiations()
    {
        var output = await Toolchain.CompileAndRunAsync("""
            function speak<T>(xs: T[]): string { return xs.join(":"); }
            function forward<U>(a: U, b: U): string { return speak([a,b]); }
            console.log(forward(2,3) + " " + forward("a","b") + " " + forward(true,false));
            """);
        Assert.Equal(0, output.ExitCode);
        Assert.Equal("2:3 a:b true:false\n", output.StandardOutput.Replace("\r\n", "\n"));
    }

    [Theory]
    [InlineData("function show<T>(x: T[]): string { return x.join('|'); } console.log(show<undefined>([undefined, undefined]));", "|")]
    [InlineData("class Items<T> { show(x: T[]): string { return x.join('|'); } } console.log(new Items<number | undefined>().show([0, undefined]));", "0|")]
    [InlineData("function show<T extends unknown>(x: T[]): string { return x.join('|'); } console.log(show<string | boolean>(['a', false]));", "a|false")]
    [InlineData("function show<T extends number | undefined>(x: T[]): string { return x.join('|'); } console.log(show([1, undefined]));", "1|")]
    [InlineData("""
        class Items<T> { line(xs: T[]): string { return xs.join(); } }
        class Derived<T> extends Items<T> {}
        const other = new Derived<{n: number}>();
        console.log(new Derived<number>().line([1,2]));
        """, "1,2")]
    public Task JoinAtPrimitiveAndAbsentArguments(string source, string output) => Prints(source, output);

    [Theory]
    [InlineData("function join<T>(a: T[]): string { return a.join(); } console.log(join([1,2]));", "1,2")]
    [InlineData("function j<T>(a: T[]) { return a.join(); } console.log(j<unknown>([42]));", "42")]
    [InlineData("function j<T>(a: T[]) { return a.join(); } console.log(j<number | undefined>([1]), j<number | {n:number}>([1]));", "1 1")]
    [InlineData("function j<T>(a: T[]) { return a.join(); } function f<U>(x: U) { return j([x]); } console.log(f(1), f({a:1}));", "1 [object Object]")]
    [InlineData("function join(a: (string | { x: number })[]): string { return a.join(); } console.log(join([\"a\",{x:1}]));", "a,[object Object]")]
    [InlineData("""
        class Base { show<U>(tag: U): string { return ""; } }
        class Child<T> extends Base {
            constructor(readonly xs: T[]) { super(); }
            override show<U>(tag: U): string { return this.xs.join(); }
        }
        console.log(new Child([1]).show(0));
        const other: Base = new Child([{x: 1}]);
        console.log(other.show(0));
        """, "1\n[object Object]")]
    public Task JoinWritesTheInstantiatedElements(string source, string expected) =>
        Prints(source, expected);

    [Theory]
    [InlineData("function sort<T>(a: T[]): T[] { return a.sort(); } console.log(sort([\"b\",\"a\"]).join());", "Array.sort")]
    [InlineData("function sort<T>(a: T[], cmp?: (x: T, y: T) => number): T[] { return a.sort(cmp); } console.log(sort([1,2],(a,b)=>b-a).join());", "an array callback without a signature")]
    public async Task AnUnsupportedSortRequiresAComparator(string source, string reason)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, d => d.Refusal == Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet &&
            d.Message.Contains("cannot yet compile " + reason));
    }
}
