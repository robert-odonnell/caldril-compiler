using System.Globalization;

namespace Caldril.TypeScript.Frontend.Tests;

// An array, a string, a Map, a Set and a generator where the
// library's Iterable<T> is declared.
public sealed class IterableParameterTests
{
    private const string Consumers = """
        function count<T>(xs: Iterable<T>): number { let n = 0; for (const _ of xs) n++; return n; }
        function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }

        """;

    [Fact]
    public async Task EveryBuiltinSourceEntersAGenericAndAClosedParameter()
    {
        await Output("""
            function* g(): Generator<number> { yield 1; yield 2; }
            const map = new Map([["a", 1], ["b", 2]]);
            console.log(count([1, 2, 3]), count(new Set([1, 2])), count(map), count(map.keys()), count("aé😀"), count(g()));
            console.log(sum([1, 2, 3]), sum(new Set([1, 2])), sum(map.values()), sum(g()), sum(new Uint8Array([4, 5])));
            console.log(count(map.entries()), count([7, 8].entries()), count([7, 8].keys()), count([]), sum([]));
            """, "3 2 2 2 3 2\n6 3 3 3 9\n2 2 2 0 0\n");
    }

    // The array is saved while the generator is suspended, and enters the parameter only after that.
    [Fact]
    public async Task AnArraySavedOverASuspensionEntersTheParameterOnce()
    {
        await Output("""
            function add(xs: Iterable<number>, more: number): number { return sum(xs) + more; }
            function* ask(): Generator<number, void, number> { console.log(add([1, 2], yield 1)); }
            const asked = ask();
            asked.next();
            asked.next(5);
            """, "8\n");
    }

    [Fact]
    public async Task GenericCodePassesItsOwnContainersOn()
    {
        await Output("""
            function array<T>(xs: T[]): number { return count(xs); }
            function set<T>(xs: Set<T>): number { return count(xs); }
            class Bag<T> {
                private readonly items: T[] = [];
                addAll(xs: Iterable<T>): this { for (const x of xs) this.items.push(x); return this; }
                each(): Iterable<T> { return this.items; }
            }
            const bag = new Bag<string>().addAll(["a", "b"]).addAll("xyz").addAll(new Map([["m", 1]]).keys());
            console.log(array([1, 2]), array(["a"]), set(new Set(["a"])), [...bag.each()].join(""));
            """, "2 1 1 abxyzm\n");
    }

    [Fact]
    public async Task DefaultsAndAbsentValues()
    {
        await Output("""
            function fallback(xs: Iterable<number> = [1, 2]): number { return sum(xs) + sum(xs); }
            function optional(xs?: Iterable<number>): number { return xs === undefined ? -1 : sum(xs); }
            function forward(xs?: number[]): number { return optional(xs); }
            console.log(fallback(), fallback([5]), fallback(new Set([7])), optional(), optional([3]), forward(), forward([4]));
            """, "6 10 14 -1 3 -1 4\n");
    }

    [Fact]
    public async Task EverySlotOfTheTypeTakesASource()
    {
        await Output("""
            class Box { items: Iterable<number>; constructor(xs: Iterable<number>) { this.items = xs; } }
            const box = new Box([1, 2]);
            box.items = new Set([5]);
            const arrow = (): Iterable<number> => new Set([1]);
            const field: { xs: Iterable<number> } = { xs: [1, 2, 3] };
            let v: Iterable<string> = "abc";
            const before = count(v);
            v = ["x"];
            function choose(b: boolean): number { return sum(b ? [1, 2] : new Set([5])); }
            function other(xs?: number[]): number { return sum(xs ?? new Set([8])); }
            function rest(...xs: Iterable<number>[]): number { let n = 0; for (const x of xs) n += sum(x); return n; }
            function either(x: Iterable<number> | number): number { return typeof x === "number" ? x : sum(x); }
            console.log(sum(box.items), sum(arrow()), sum(field.xs), before, count(v));
            console.log(choose(true), choose(false), other(), other([3]), rest([1], new Set([2])), either(1), either([1, 2]));
            """, "5 1 6 3 1\n3 5 8 3 3 1 3\n");
    }

    // An array, a string and a collection start again at each loop. A generator and a keys() call are
    // one cursor: leaving the loop closes the generator and leaves the call's cursor where it was.
    [Fact]
    public async Task LeavingALoopEarlyAndIteratingAgain()
    {
        await Output("""
            function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
            function twice(xs: Iterable<number>): void {
                let text = "";
                for (const x of xs) { text += x; break; }
                for (const x of xs) text += "," + x;
                console.log(text);
            }
            function fail(xs: Iterable<number>): void { for (const x of xs) throw new Error("e" + x); }
            twice([1, 2]); twice(new Set([1, 2])); twice(new Set([1, 2]).values()); twice(g());
            try { fail(g()); } catch (e) { if (e instanceof Error) console.log(e.message); }
            try { fail([5]); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "1,1,2\n1,1,2\n1,2\nclosed\n1\nclosed\ne1\ne5\n");
    }

    [Fact]
    public async Task ItsSourceIsReadLive()
    {
        await Output("""
            const a = [1, 2];
            function grow(xs: Iterable<number>): number { let n = 0; for (const x of xs) { n += x; if (a.length < 4) a.push(10); } return n; }
            const s = new Set([1, 2, 3]);
            function change(xs: Iterable<number>): string { let r = ""; for (const x of xs) { r += x; s.delete(2); if (x < 3) s.add(9); } return r; }
            function manual(xs: Iterable<number>): string {
                const it = xs[Symbol.iterator]();
                let r = "";
                for (let step = it.next(); step.done !== true; step = it.next()) r += step.value;
                r += it.next().done;
                a.push(4);
                return r + it.next().done;
            }
            console.log(grow(a), change(s));
            a.length = 2;
            console.log(manual(a));
            """, "23 139\n12truetrue\n");
    }

    [Fact]
    public async Task ItemsAreConvertedToTheDeclaredItem()
    {
        await Output("""
            interface Named { readonly name: string }
            class Dog { constructor(readonly name: string, readonly age: number) {} }
            class Cat { readonly name = "c"; }
            function names(xs: Iterable<Named>): string { let r = ""; for (const x of xs) r += x.name; return r; }
            function show(xs: Iterable<number | string>): string { let r = ""; for (const x of xs) r += typeof x + x; return r; }
            function flat(xss: Iterable<Iterable<number>>): number { let n = 0; for (const xs of xss) n += sum(xs); return n; }
            function* dogs(): Generator<Dog> { yield new Dog("g", 3); }
            const ds = [new Dog("a", 1), new Dog("b", 2)];
            const nested = [[1, 2], [3]];
            console.log(names(ds), names(new Set(ds)), names(dogs()), names([...ds, new Cat(), { name: "z" }]));
            console.log(show([1]), show(new Set(["a"])), show([1, "b"]), flat(nested), flat([[4], [5]]), flat([new Set([1])]));
            """, "ab ab g abcz\nnumber1 stringa number1stringb 6 9 1\n");
    }

    [Fact]
    public async Task OtherConsumersOfTheParameter()
    {
        await Output("""
            function array<T>(xs: Iterable<T>): T[] { return [...xs]; }
            function pick(xs: Iterable<number>): number { const [p, q = 5, ...r] = xs; return (p ?? 0) * 100 + q * 10 + r.length; }
            function* all(xs: Iterable<number>): Generator<number> { yield* xs; for (const x of xs) yield x * 10; }
            function pairs(xs: Iterable<[string, number]>): number { let n = 0; for (const [k, v] of xs) n += v + k.length; return n + new Map(xs).size; }
            async function later(xs: Iterable<number>): Promise<number> { let n = 0; for (const x of xs) { await Promise.resolve(0); n += x; } return n; }
            console.log(array([1, 2]).length, array("ab")[1], array(new Map([["k", 1]]))[0]![0], new Set(array([1, 1])).size);
            console.log(pick([1]), pick(new Set([1, 2, 3, 4])), sum(all([1, 2])), pairs(new Map([["a", 1]])), pairs([["bb", 2]]));
            void later(new Set([4, 5])).then(n => console.log(n));
            """, "2 b k 1\n150 122 33 3 5\n9\n");
    }

    // Array.from takes every source that a spread takes. It gives its mapper each item before the next
    // step, and closes the source if the mapper throws.
    [Fact]
    public async Task ArrayFromTakesTheParameter()
    {
        await Output("""
            function list(xs: Iterable<string>): string[] { return Array.from(xs); }
            function marked(xs: Iterable<string>): string[] { return Array.from(xs, (x, i) => x + i); }
            function each<T, U>(xs: Iterable<T>, map: (x: T, i: number) => U): U[] { return Array.from(xs, map); }
            class Bag<T> { readonly items: T[]; constructor(xs: Iterable<T>) { this.items = Array.from(xs); } }
            function* words(): Generator<string> { yield "p"; yield "q"; }
            console.log(list(["a", "b"]).join(), list("xy").join(), list(new Set(["s"])).join(), list(new Map([["k", 1]]).keys()).join(), list(words()).join(), list([]).length);
            console.log(marked(["a", "b"]).join(), marked("xy").join(), marked(words()).join(), each([1, 2], x => x + 1).join(), new Bag(new Set([3, 4])).items.join());
            const source = ["a"];
            const copy = list(source);
            copy.push("b");
            console.log(source.length, copy.length, new Set(list("aab")).size, each(new Map([["k", 1]]), ([k, v]) => k + v).join());
            """, "a,b x,y s k p,q 0\na0,b1 x0,y1 p0,q1 2,3 3,4\n1 2 2 k1\n");
    }

    [Fact]
    public async Task ArrayFromClosesTheSourceWhenItsMapperThrows()
    {
        await Output("""
            class Upto {
                constructor(readonly n: number) {}
                *[Symbol.iterator](): Generator<number> {
                    try { for (let i = 1; i <= this.n; i++) { console.log("give", i); yield i; } } finally { console.log("closed"); }
                }
            }
            function doubled(xs: Iterable<number>, bad: number): number[] {
                return Array.from(xs, x => { console.log("map", x); if (x === bad) throw new Error("stop"); return x * 2; });
            }
            console.log(doubled(new Upto(2), 0).join());
            try { doubled(new Upto(2), 1); } catch (e) { console.log((e as Error).message); }
            console.log(Array.from(new Upto(1)).join());
            const sized = { length: 1, *[Symbol.iterator]() { yield 3; yield 4; } };
            console.log(Array.from(sized, (x, i) => x * 10 + i).join());
            """, "give 1\nmap 1\ngive 2\nmap 2\nclosed\n2,4\ngive 1\nmap 1\nclosed\nstop\ngive 1\nclosed\n1\n30,41\n");
    }

    // A generic consumer reads each step of a hand-written iterable through its members' own views, and a
    // class whose method is a generator supplies the interface too.
    [Fact]
    public async Task UserIterablesInGenericConsumers()
    {
        await Output("""
            class Upto {
                constructor(readonly n: number) {}
                [Symbol.iterator](): Iterator<number> { return new Cursor(this.n); }
            }
            class Cursor {
                private i = 0;
                constructor(readonly n: number) {}
                next(): IteratorResult<number> {
                    return this.i < this.n ? { done: false, value: this.i++ } : { done: true, value: undefined };
                }
            }
            class Tree { constructor(readonly xs: number[]) {} *[Symbol.iterator](): Generator<number> { for (const x of this.xs) yield x; } }
            const tree = new Tree([1, 2, 3]);
            console.log(sum(new Upto(4)), count(new Upto(3)), sum(tree), sum(tree), count(tree));
            """, "6 3 6 6 3\n");
    }

    // A tag's substitution, a regular expression's match, a method read as a value and a field assigned later
    // take a source as an argument does.
    [Fact]
    public async Task OtherFormsOfTheLanguageTakeASource()
    {
        await Output("""
            function tag(s: TemplateStringsArray, xs: Iterable<number>): number { return s.length * 10 + sum(xs); }
            function text(xs: Iterable<string>): string { let r = ""; for (const x of xs) r += x + ";"; return r; }
            class Late { xs!: Iterable<number>; add(xs: Iterable<number>, by = 1): number { return sum(xs) + by; } }
            const late = new Late();
            late.xs = new Set([4]);
            const add = late.add;
            const m = "ab".match(/(a)(b)/)!;
            console.log(tag`a${[1, 2]}b`, tag`${new Map([[5, 1]]).keys()}`, text(m), sum(late.xs), add([1, 2]), add(new Set([3]), 5));
            function given(xs?: Iterable<number> | null): boolean { return xs == null; }
            console.log(given(), given(null), given([]));
            """, "23 25 ab;a;b; 4 4 8\ntrue true false\n");
    }

    // Another project's parameter is the same slot.
    [Fact]
    public async Task AnotherProjectsParameterTakesASource()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sums", [], ("sums.ts", """
            export function sum(xs: Iterable<number>): number { let n = 0; for (const x of xs) n += x; return n; }
            export class Bag { readonly held: number[] = []; add(xs: Iterable<number>): this { for (const x of xs) this.held.push(x); return this; } each(): Iterable<number> { return this.held; } }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { sum, Bag } from "Sums/sums.ts";
            function* g(): Generator<number> { yield 5; yield 6; }
            const bag = new Bag().add([1, 2]).add(new Set([3])).add(g());
            let n = 0;
            for (const x of bag.each()) n += x;
            console.log(sum([1, 2]), sum(g()), n, sum(bag.each()));
            """)]);
        Assert.True(run.StandardError == "", run.StandardError);
        Assert.Equal("3 11 17 17\n", run.StandardOutput);
    }

    // A class whose slots, constructor or fields state an Iterable<T> is extended across projects,
    // and called through the base's slot.
    [Fact]
    public async Task AnotherProjectsClassWithAnIterableIsExtended()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Sums", [], ("sums.ts", """
            export abstract class Bag {
                private readonly own: Iterable<number> = [100];
                constructor(protected readonly xs: Iterable<number>) {}
                abstract name(): string;
                each(more: Iterable<number>): Iterable<number> { return more; }
                sum(): number { let n = 0; for (const x of this.each([5])) n += x; for (const x of this.own) n += x; return n; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Bag } from "Sums/sums.ts";
            class Mine extends Bag { override name(): string { return "mine"; } }
            class More extends Mine { override each(m: Iterable<number>): Iterable<number> { return super.each(this.xs); } }
            const show = (b: Bag): string => { let s = b.name(); for (const x of b.each(new Set([1, 2]))) s += ` ${x}`; return `${s} ${b.sum()}`; };
            console.log(show(new Mine([7])));
            console.log(show(new More([8, 9])));
            """)]);
        Assert.True(run.StandardError == "", run.StandardError);
        Assert.Equal("mine 1 2 105\nmine 8 9 117\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("function f(x: Iterable<number>, y: Iterable<number>): boolean { return x === y; } const a = [1]; console.log(f(a, a), f(a, [1]));", "true false")]
    [InlineData("function f(x: Iterable<number>): boolean { return Array.isArray(x); } console.log(f([1]), f(new Set([1])));", "true false")]
    [InlineData("class A { *[Symbol.iterator](): Generator<number> { yield 1; } } function f(x: Iterable<number>): boolean { return x instanceof A; } console.log(f(new A()), f([1]));", "true false")]
    [InlineData("function f(x: Iterable<string>): string { return typeof x; } console.log(f(\"x\"), f([\"x\"]));", "string object")]
    [InlineData("function f(x?: Iterable<string>): boolean { return x ? true : false; } console.log(f(\"\"), f(\"x\"), f(undefined));", "false true false")]
    [InlineData("function f(x: Iterable<number>): unknown { return x; } const a = [1]; console.log(f(a) === a);", "true")]
    [InlineData("function f(x: Iterable<number>): object { return x; } const a = [1]; console.log(f(a) === a);", "true")]
    [InlineData("function f<I extends Iterable<string>>(x: I): string { return typeof x; } console.log(f(\"x\"), f([\"x\"]));", "string object")]
    [InlineData("function f<I extends Iterable<number>>(x: I, y: I): boolean { return x === y; } const a = [1]; console.log(f(a, a), f(a, [1]));", "true false")]
    [InlineData("function f<I extends Iterable<string>>(x: I): unknown { return x; } console.log(f(\"x\") === \"x\");", "true")]
    [InlineData("function f<I extends Iterable<string>>(x: I): I { for (const _ of x) { } return x; } f([\"a\"]); const a = [\"a\"]; console.log(f(a) === a);", "true")]
    [InlineData("const s = new Set<Iterable<number>>(); const a = [1]; s.add(a); console.log(s.has(a), s.has([1]));", "true false")]
    [InlineData("interface Own { length: number; [Symbol.iterator](): Iterator<number> } function f(x: Own): void { console.log(x.length); } f([1]);", "1")]
    [InlineData("interface S { readonly k: string } class A { readonly k = \"a\"; } class B { readonly k = \"b\"; } function f(xs: Iterable<S | number>): void { for (const x of xs) console.log(typeof x === \"number\" ? x : x.k); } const m: (A | B | number)[] = [new A()]; f(m);", "a")]
    public async Task IterableParametersRetainTheSourceValue(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnIterableDoesNotEstablishAnArrayType()
    {
        var compilation = await Toolchain.CompileAsync("function f(x: Iterable<number>): number { return (x as number[]).length; }");
        Assert.Null(compilation.Image);
        Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task WhatTheMadeObjectAnswersIsAdmitted()
    {
        await Output("""
            const list: Iterable<number>[] = [];
            const one: Iterable<number> = [1, 2];
            list.push(one);
            function has(x?: Iterable<number>): boolean { return x ? true : false; }
            function kind(x: Iterable<number> | number): string { return typeof x; }
            console.log(list.includes(one), sum(list[0]!), has(), has([]), kind([1]), kind(4));
            """, "true 3 false true object number\n");
    }

    [Fact]
    public async Task CollectionsAndSpreadsTakeAnIterableInGenericCode()
    {
        await Output("""
            function set<T>(it: Iterable<T>): Set<T> { return new Set(it); }
            function map<K, V>(it: Iterable<[K, V]>): Map<K, V> { return new Map(it); }
            function spread<T>(it: Iterable<T>, last: T): T[] { return [...it, last]; }
            class Bag<T> {
                readonly items: T[]; readonly seen: Set<T>;
                constructor(it: Iterable<T>) { this.items = Array.from(it); this.seen = new Set(it); }
                index<K>(key: (item: T) => K): Map<K, T> { return new Map(Array.from(this.items, x => [key(x), x])); }
            }
            const bag = new Bag(["a", "bb", "a"]);
            console.log(set([1, 1, 2]).size, set("aab").has("b"), map([["a", 1], ["b", 2]]).get("b"), map(new Map([[1, "x"]])).get(1));
            console.log(spread(new Set([1]), 2).join(), bag.items.length, bag.seen.size, bag.index(x => x.length).get(2));
            """, "2 true 2 x\n1,2 3 2 bb\n");
    }

    // A union of what can be iterated is iterated as one Iterable<T>, by every construct that iterates.
    [Fact]
    public async Task AUnionOfSourcesIsIterated()
    {
        await Output("""
            class Own { *[Symbol.iterator](): Generator<number> { yield 7; } }
            interface Named { name: string; }
            class Cat { name = "cat"; lives = 9; }
            function loop(it: Iterable<string> | string[]): string { let s = ""; for (const x of it) s += x; return s; }
            function uses(it: Iterable<string> | string[]): string {
                const [first] = it;
                let next: string | undefined; let rest: string[];
                [next, ...rest] = it;
                return [first, next, rest.length, [...it, "z"].join(""), new Set(it).size, Array.from(it).length, Array.from(it, x => x + "!").join("")].join();
            }
            function* passOn(it: Iterable<string> | string[]): Generator<string> { for (const x of it) yield x; yield* it; }
            async function later(it: Iterable<string> | string[]): Promise<string> { let s = ""; for (const x of it) { await Promise.resolve(); s += x; } return s; }
            function text(it: string | string[]): string { return [...it].join("-") + new Set(it).size + Array.from(it).length; }
            function arrays(it: string[] | number[]): string { let s = ""; for (const x of it) s += x; return s; }
            function bytes(it: Uint8Array | number[]): number { return Math.max(...it) + new Uint8Array(it).length; }
            function own(it: Own | number[]): number { let n = 0; for (const x of it) n += x; return n; }
            function names(it: Iterable<Named> | Cat[]): string { let s = ""; for (const x of it) s += x.name; return s; }
            function generic<T>(it: Iterable<T> | T[]): T[] { const out: T[] = []; for (const x of it) out.push(x); return [...out, ...it, ...new Set(it)]; }
            function maybe(it?: Iterable<string> | string[]): number { return new Set(it).size; }
            console.log(loop(["a", "b"]), loop(new Set(["c"])), loop("de"), uses(["a", "b"]), uses("cd"));
            console.log([...passOn(["a"]), ...passOn("b")].join(), text("aé😀"), text(["ab", "ab"]), arrays([1, 2]), arrays(["x"]));
            console.log(bytes([1, 5]), bytes(new Uint8Array([4])), own([1, 2]), own(new Own()), names([new Cat()]), names(new Set([new Cat()])));
            console.log(generic([1, 1]).join(), generic("ab").join(), maybe(["a", "a"]), maybe());
            void later(["p", "q"]).then(s => { console.log(s); });
            """, "ab c de a,a,1,abz,2,2,a!b! c,c,1,cdz,2,2,c!d!\na,a,b,b a-é-😀33 ab-ab12 12 x\n7 5 3 7 cat cat\n1,1,1,1,1 a,b,a,b,a,b 1 0\npq\n");
    }

    [Fact]
    public async Task ALoopOverAUnionReadsItsArrayLiveAndClosesItsGenerator()
    {
        await Output("""
            function* g(): Generator<number> { try { yield 1; yield 2; } finally { console.log("closed"); } }
            function first(it: Iterable<number> | number[]): number { for (const x of it) return x; return -1; }
            function grow(it: Iterable<number> | number[], source: number[]): number { let n = 0; for (const x of it) { n += x; if (source.length < 4) source.push(10); } return n; }
            const source = [1, 2];
            console.log(first(g()), first([8, 9]), grow(source, source));
            """, "closed\n1 8 23\n");
    }

    // A type parameter's value is iterated as its constraint is.
    [Fact]
    public async Task AParameterConstrainedToAnIterableIsIterated()
    {
        await Output("""
            class Own { *[Symbol.iterator](): Generator<string> { yield "s"; } }
            function loop<I extends Iterable<string>>(it: I): string { let s = ""; for (const x of it) s += x; return s; }
            function uses<I extends Iterable<string>>(it: I): string { const [first] = it; return [first, [...it].length, new Set(it).size, Array.from(it).length].join(); }
            function pairs<I extends Iterable<readonly [string, number]>>(it: I): number { let n = new Map(it).size; for (const [k, v] of it) n += k.length + v; return n; }
            function maybe<I extends Iterable<string>>(it?: I): number { return it === undefined ? -1 : [...it].length; }
            function two<A extends Iterable<string>, B extends Iterable<number>>(a: A, b: B): number { return [...a].length + new Set(b).size; }
            function forward<J extends Iterable<string>>(it: J): string { return loop(it); }
            function array<J extends string[]>(it: J): string { return loop(it) + it.length; }
            function keep<I extends Iterable<string>>(it: I): I[] { return [it]; }
            function hand<I extends Iterable<string>>(it: I, use: (it: I) => number): number { return use(it); }
            class Adder { add<I extends Iterable<number>>(it: I): number { let n = 0; for (const x of it) n += x; return n; } }
            const arrow = <I extends Iterable<number>>(it: I): number => [...it].length;
            const held: Iterable<string> = "xy";
            console.log(loop(["a", "b"]), loop(new Set(["c"])), loop("de"), loop(new Own()), loop(held), loop<string[]>(["w"]));
            console.log(uses(["a", "a"]), pairs(new Map([["a", 1]])), pairs([["bc", 2]]), maybe(["a"]), maybe(), two("ab", [1, 2, 2]));
            console.log(forward(["f"]), forward("gh"), array(["i", "j"]), keep(["k"])[0].length, hand(["l", "m"], xs => xs.length), new Adder().add([1, 2]), arrow(new Set([4])));
            """, "ab c de s xy w\na,2,1,2 3 5 1 -1 4\nf gh ij2 1 2 3 1\n");
    }

    [Fact]
    public async Task AnAssertionToAnIterableHoldsItsSource()
    {
        await Output("""
            class Own { *[Symbol.iterator](): Generator<number> { yield 9; } }
            const set = new Set([1]) as Iterable<number>;
            const map = new Map([["a", 1]]) as Iterable<[string, number]>;
            const wider = <Iterable<number | string>>new Set([2]);
            function maybe(x?: Set<number>): number { const it = x as Iterable<number> | undefined; return it === undefined ? -1 : [...it].length; }
            console.log([...set].join(), [...map].length, [...wider].join(), sum([1, 2] as Iterable<number>), count("ab" as Iterable<string>), maybe(new Set([1])), maybe());
            for (const x of new Own() as Iterable<number>) console.log(x);
            """, "1 1 2 3 2 1 -1\n9\n");
    }

    // `next` and `return` may be properties that hold functions.
    [Fact]
    public async Task ACursorsNextMayBeAProperty()
    {
        await Output("""
            interface Step { done: boolean; value: number; }
            interface Cursor { next: () => Step; return?: () => Step; }
            class Range {
                constructor(private readonly end: number) {}
                [Symbol.iterator](): Cursor {
                    let i = 0;
                    return { next: () => ({ done: i >= this.end, value: i++ }), return: () => { console.log("closed"); return { done: true, value: 0 }; } };
                }
            }
            class Down { n = 2; next = (): Step => ({ done: this.n === 0, value: this.n-- }); [Symbol.iterator](): Down { return this; } }
            console.log([...new Range(3)].join(), [...new Down()].join());
            for (const x of new Range(3)) { console.log(x); break; }
            """, "0,1,2 2,1\n0\nclosed\n");
    }

    // The items are collected in the call, and an error thrown there rejects the result.
    [Fact]
    public async Task PromiseAllTakesAnIterable()
    {
        await Output("""
            class Jobs { constructor(readonly n: number) {} *[Symbol.iterator](): Generator<Promise<string>> { for (let i = 0; i < this.n; i++) yield Promise.resolve("s" + i); } }
            class Broken { [Symbol.iterator](): Generator<Promise<number>> { throw new Error("open"); } }
            interface Row { v: number; }
            function* some(): Generator<Promise<number>> { yield Promise.resolve(4); yield Promise.resolve(5); }
            function* late(): Generator<Promise<number>> { yield Promise.resolve(1); throw new Error("late"); }
            async function one(v: number): Promise<Row> { return { v }; }
            async function fails(): Promise<number> { throw new Error("no"); }
            async function quiet(name: string): Promise<void> { console.log(name); }
            async function numbers(it: Iterable<Promise<number>>): Promise<string> { return (await Promise.all(it)).join(); }
            async function either(it: Iterable<Promise<number>> | Promise<number>[]): Promise<string> { return (await Promise.all(it)).join(); }
            async function generic<T>(it: Iterable<Promise<T>>): Promise<T[]> { return await Promise.all(it); }
            async function bound<I extends Iterable<Promise<number>>>(it: I): Promise<number> { return (await Promise.all(it)).length; }
            async function rows(it: Iterable<Promise<Row>>): Promise<number> { let n = 0; for (const row of await Promise.all(it)) n += row.v; return n; }
            async function voids(it: Iterable<Promise<void>>): Promise<void> { await Promise.all(it); console.log("all"); }
            async function caught(p: Promise<number[]>): Promise<string> { try { await p; return "none"; } catch (e) { return e instanceof Error ? e.message : "?"; } }
            async function main(): Promise<void> {
                const promises = [Promise.resolve(1), Promise.resolve(2)];
                console.log(await numbers(promises), await numbers(new Set(promises)), await numbers(some()), "[" + await numbers([]) + "]");
                console.log(await either(promises), await either(some()), (await generic(["a", "b"].map(async s => s))).join(), await bound(new Set(promises)));
                console.log(await rows([one(1), one(2)]), (await Promise.all(some())).join(), (await Promise.all(new Jobs(3))).join());
                await voids([quiet("x"), quiet("y")]);
                const started = Promise.all(late());
                const opened = Promise.all(new Broken());
                console.log("made", await caught(started), await caught(opened), await caught(Promise.all(new Set([Promise.resolve(1), fails()]) as Iterable<Promise<number>>)));
            }
            void main();
            """, "1,2 1,2 4,5 []\n1,2 4,5 a,b 2\n3 4,5 s0,s1,s2\nx\ny\nall\nmade late open no\n");
    }

    // An absent source makes an empty collection.
    [Fact]
    public async Task ACollectionTakesASourceThatMayBeAbsent()
    {
        await Output("""
            class Node { }
            function iterable(it?: Iterable<string>): number { return new Set(it).size; }
            function pairs(it?: Iterable<[string, number]> | null): number { return new Map(it).size; }
            function generic<T>(it?: Iterable<T>, xs?: T[] | null): number { return new Set(it).size + new Set(xs).size; }
            function builtin(a?: number[], b?: Set<number>, c?: string, d?: Map<string, number>, e?: [string, number][]): number {
                return new Set(a).size + new Set(b).size + new Set(c).size + new Map(d).size + new Map(e).size;
            }
            function weak(node: Node, it?: Iterable<Node>): boolean { return new WeakSet(it ?? []).has(node); }
            const node = new Node();
            console.log(iterable(["a"]), iterable(), pairs([["a", 1]]), pairs(null), generic([1], [2]), generic(), generic(undefined, null));
            console.log(builtin([1, 2], new Set([1]), "ab", new Map([["a", 1]]), [["a", 1]]), builtin(), weak(node, [node]), weak(node));
            """, "1 0 1 0 2 0 0\n7 0 true false\n");
    }

    [Fact]
    public async Task AWeakSetReadsEachYieldOnce()
    {
        await Output("""
            class Key { }
            const key = new Key();
            let reads = 0;
            function* items(): Generator<Key> { reads++; yield key; reads++; }
            function collect(xs: Iterable<Key>): WeakSet<Key> { return new WeakSet(xs); }
            const set = collect(items());
            console.log(reads, set.has(key), set.has(new Key()));
            """, "2 true false\n");
    }

    // spec: CMP-HIL-006(4)
    [Fact]
    public async Task AnOptionalIterableDoesNotFitEitherWeakSetOverload()
    {
        const string source = "class Node {} function weak(node: Node, it?: Iterable<Node>): boolean { return new WeakSet(it).has(node); }";
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("TS2769", error.ExternalCode);
        Assert.Equal(source.LastIndexOf("it)", StringComparison.Ordinal), error.Span.Start);
        Assert.Equal(2, error.Span.Length);
        Assert.Contains("Iterable<Node> | undefined", error.Message, StringComparison.Ordinal);
    }

    // A loop over an array through the parameter indexes the array: 23 units an item, where the array itself
    // takes 7 and a cursor over 150.
    [Fact]
    public async Task AnArrayIsReadByIndexThroughTheParameter()
    {
        async Task<long> Units(int items)
        {
            var compiled = await Toolchain.CompileAsync(Consumers + string.Create(CultureInfo.InvariantCulture,
                $"const a = new Array<number>({items}).fill(1); console.log(sum(a));"));
            Assert.True(compiled.Succeeded, TypeScriptProjects.Describe(compiled));
            var run = await Toolchain.RunImageAsync(compiled.Image!, nameof(AnArrayIsReadByIndexThroughTheParameter), [], instructionLimit: 10_000_000);
            Assert.True(run.ExitCode == 0, run.StandardError);
            return (long)run.Instructions;
        }

        var perItem = (await Units(3000) - await Units(1000)) / 2000.0;
        Assert.InRange(perItem, 1, 60);
    }

    private static async Task Output(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string name = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, Consumers + source, name);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    // An assertion to Iterable<T> holds the value as an annotated variable does.
    [Theory]
    [InlineData("a Map, kept, looped over and spread", """
        const m = new Map([["a", 1]]);
        const it = m as Iterable<[string, number]>;
        m.set("b", 2);
        for (const [k, v] of it) console.log(k + v);
        console.log([...(m as Iterable<[string, number]>)].length, new Map(<Iterable<[string, number]>>m).get("b"));
        """, "a1|b2|2 2")]
    [InlineData("an array, a Set, a string and a generator", """
        function* g() { yield 1; yield 2; }
        function sum(xs: Iterable<number>) { let s = 0; for (const x of xs) s += x; return s; }
        console.log(sum([1, 2] as Iterable<number>), sum(new Set([3]) as Iterable<number>), sum(g() as Iterable<number>), [...("ab" as Iterable<string>)].join("-"));
        """, "3 3 3 a-b")]
    [InlineData("an absent value and a wider element", """
        function f(m: Set<number> | undefined) { const it = m as Iterable<number> | undefined; return it === undefined ? 0 : [...it].length; }
        console.log(f(new Set([1])), f(undefined));
        for (const x of [1, 2] as Iterable<number | string>) console.log(x);
        """, "1 0|1|2")]
    public async Task AnAssertionEntersAnIterable(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, nameof(AnAssertionEntersAnIterable));
        Assert.True(run.StandardError == "", $"{what}: {run.StandardError}");
        Assert.Equal(expected.Replace('|', '\n') + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // VM-VER-019(2). The inner function's type names a shape, and the site that calls it an object.
    [Theory]
    [InlineData("an iterator written by hand in an object literal", """
        const it = { [Symbol.iterator]() { let i = 0; return { next: () => ({ done: i > 2, value: i++ }) }; } };
        for (const v of it) console.log(v);
        """, "0|1|2")]
    [InlineData("the same functions called by name", """
        const counter = { make() { let i = 40; return { next: () => ({ done: i > 41, value: ++i }) }; } };
        const c = counter.make();
        c.next();
        const last = c.next();
        console.log(last.value, last.done);
        """, "42 false")]
    [InlineData("two shapes in one program, as a parameter and a result", """
        const a = { of: (p: { n: number }) => ({ twice: p.n * 2 }) };
        const b = { of: (p: { s: string }) => ({ size: p.s.length }) };
        console.log(a.of({ n: 4 }).twice, b.of({ s: "abc" }).size);
        """, "8 3")]
    public async Task AFunctionInALiteralReturnsAnObject(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, nameof(AFunctionInALiteralReturnsAnObject));
        Assert.True(run.StandardError == "", $"{what}: {run.StandardError}");
        Assert.Equal(expected.Replace('|', '\n') + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // Each kind of value a union holds enters by its own way: an Iterable as it is, another through an object made for it.
    [Fact]
    public async Task AUnionOfIterablesEntersAnIterable()
    {
        await Output("""
            function join(xs: Iterable<string>): string { return [...xs].join("-"); }
            function given(xs: Iterable<string> | string[]): string { return join(xs); }
            function returned(x: string | string[]): Iterable<string> { return x; }
            function maybe(x?: string | string[]): string { const xs: Iterable<string> | undefined = x; return xs !== undefined ? join(xs) : "none"; }
            function bounded<T extends string | string[]>(x: T): string { const held: { xs: Iterable<string> } = { xs: x }; return join(x) + join(held.xs); }
            function generic<T>(xs: Iterable<T> | T[]): number { return count(xs); }
            function wider(xs: number[] | Iterable<number>): Iterable<number | string> { return xs; }
            console.log(given(["a", "b"]), given(new Set(["c"])), given("de"), join(returned("fg")), join(returned(["h"])));
            console.log(maybe("ij"), maybe(["k"]), maybe(), bounded("lm"), generic([1, 2]), generic(new Set(["n"])));
            console.log([...wider([1, 2])].join(), [...wider(new Set([3]))].join());
            """, "a-b c d-e f-g h\ni-j k none l-ml-m 2 1\n1,2 3\n");
    }

    // The array is read live through the slot, as through its own name, and iterated anew each time.
    // A callback takes what a direct argument does, and closes it where it leaves early.
    [Theory]
    [InlineData("a 1\n", "[new Map([[\"a\", 1]])].forEach((x: Iterable<[string, number]>) => { for (const [k, v] of x) console.log(k, v); });")]
    [InlineData("7\nclosed\n", "class C { *[Symbol.iterator](): Generator<number> { try { yield 7; yield 8; } finally { console.log(\"closed\"); } } } [new C()].forEach((x: Iterable<number>) => { for (const v of x) { console.log(v); break; } });")]
    [InlineData("1\na,b\n", "const xs: (number[] | string)[] = [[1], \"ab\"]; xs.forEach((x: Iterable<number | string>) => { console.log([...x].join()); });")]
    [InlineData("0,1\n", "class C { *[Symbol.iterator](): Generator<number> { yield 0; yield 1; } } [new C()].forEach((x: Iterable<number>) => { console.log([...x].join()); });")]
    [InlineData("7\n", "class C implements Iterable<number> { *[Symbol.iterator](): Generator<number> { yield 7; } } [new C()].forEach((x: Iterable<number>) => { console.log([...x].join()); });")]
    [InlineData("7\n1\n", "class C { *[Symbol.iterator](): Generator<number> { yield 7; } } const xs: (C | number[])[] = [new C(), [1]]; xs.forEach((x: Iterable<number>) => { console.log([...x].join()); });")]
    [InlineData("7\n", "const o = { *[Symbol.iterator](): Generator<number> { yield 7; } }; [o].forEach((x: Iterable<number>) => { console.log([...x].join()); });")]
    [InlineData("0,1 5 0,1 5\n", "class I { *[Symbol.iterator](): Generator<number> { yield 0; yield 1; } } const xs: (I | number[])[] = [new I(), [5]]; const f = (x: Iterable<number>): string => [...x].join(); console.log(f(xs[0]!), f(xs[1]!), xs.map(f).join(\" \"));")]
    [InlineData("3 3\n", "const f = (x: Iterable<Iterable<[string, number]>>): number => { let n = 0; for (const m of x) for (const [k, v] of m) n += v; return n; }; const ms = [new Map([[\"a\", 1]]), new Map([[\"b\", 2]])]; console.log(f(ms), [ms].map(f).join());")]
    [InlineData("1+2,a+b 1+2,a+b\n", "const f = (x: Iterable<Iterable<number | string>>): string => [...x].map((y) => [...y].join(\"+\")).join(); const ms: (number[] | string)[] = [[1, 2], \"ab\"]; console.log(f(ms), [ms].map(f).join());")]
    [InlineData("a1|a|1 a1|a|1,b2|b|2\n", "const xs = [...\"a1b2\".matchAll(/([a-z])([0-9])/g)]; const f = (x: Iterable<string>): string => [...x].join(\"|\"); console.log(f(xs[0]!), xs.map(f).join());")]
    [InlineData("7\nclosed\nnone\n", "class C { *[Symbol.iterator](): Generator<number> { try { yield 7; yield 8; } finally { console.log(\"closed\"); } } } const xs: (C | undefined)[] = [new C(), undefined]; xs.forEach((x?: Iterable<number>) => { if (x === undefined) { console.log(\"none\"); return; } for (const v of x) { console.log(v); break; } });")]
    [InlineData("7\nk 1\n", "class C { *[Symbol.iterator](): Generator<number> { yield 7; } } void Promise.resolve(new C()).then((x: Iterable<number>) => { console.log([...x].join()); }); void Promise.resolve(new Map([[\"k\", 1]])).then((x: Iterable<[string, number]>) => { for (const [k, v] of x) console.log(k, v); });")]
    [InlineData("1\n", "function g<T>(xs: Map<string, T>[]): number { return xs.map((x: Iterable<[string, T]>) => [...x].length).length; } console.log(g([new Map([[\"a\", 1]])]));")]
    [InlineData("7\n7\n", "interface O { [Symbol.iterator](): Generator<number>; } class C { *[Symbol.iterator](): Generator<number> { yield 7; } } const xs: O[] = [new C()]; const f = (x: Iterable<number>): string => [...x].join(); console.log(f(xs[0]!)); console.log(xs.map(f).join());")]
    [InlineData("1,2 1,2\n1,2\n", "const xs = [[1, 2]]; const f = (x: Iterable<number> | string): string => typeof x === \"string\" ? x : [...x].join(); console.log(xs.map(f).join(), f(xs[0]!)); xs.forEach((x: Iterable<number> | undefined) => { console.log(x === undefined ? \"none\" : [...x].join()); });")]
    [InlineData("1+2 1+2\n", "const xs = [new Uint8Array([1, 2])]; console.log(xs.map((x: Iterable<number>) => [...x].join(\"+\")).join(), Array.from(xs, (x: Iterable<number>) => [...x].join(\"+\")).join());")]
    [InlineData("1,5 1,5\n", "console.log([[1], [2, 3]].map(Math.sumPrecise).join(), [[1], [2, 3]].map((Math.sumPrecise)).join());")]
    [InlineData("2 1\n", "const h = { count: (x: Iterable<number>): number => [...x].length }; console.log([[1, 2]].map(h.count).join(), Array.from([new Set([1])], h.count).join());")]
    [InlineData("3 a2\n", "const n = (x: Iterable<number>): number => [...x].length; const add = (s: number, x: Iterable<number>): number => s + n(x); console.log([[1, 2], [3]].reduce(add, 0), Array.from(new Map([[\"a\", [1, 2]]]), ([k, v]) => k + n(v)).join());")]
    public async Task ACallbackTakesAnySourceAsAnIterable(string expected, string source) => await Output(source, expected);

    // Assignments, defaults and loop bindings keep the source iterable.
    [Theory]
    [InlineData("let a: Iterable<number>; [a] = [[1, 2]]; console.log([...a].join());", "1,2")]
    [InlineData("let a: Iterable<number>; const o = { a: new Set([1, 2]) }; ({ a } = o); console.log([...a].join());", "1,2")]
    [InlineData("let a: Iterable<number>; const o = [new Set([1, 2])]; [a] = o; console.log([...a].join());", "1,2")]
    [InlineData("let a: Iterable<number>; const o: { a?: number[] } = {}; ({ a = [3] } = o); console.log([...a].join());", "3")]
    [InlineData("let a: Iterable<number>; const o: { a?: Iterable<number> } = {}; ({ a = [3] } = o); console.log([...a].join());", "3")]
    [InlineData("let a: Iterable<number>; const o: { b?: Iterable<number> } = {}; ({ b: a = [3] } = o); console.log([...a].join());", "3")]
    [InlineData("let a: Iterable<number>; const o = { b: { c: [1] } }; ({ b: { c: a } } = o); console.log([...a].join());", "1")]
    [InlineData("let a: Iterable<number>; [, ...a] = [1, 2]; console.log([...a].join());", "2")]
    [InlineData("let a: Iterable<number>; for (a of [[1], [2]]) { console.log([...a].join()); }", "1\n2")]
    [InlineData("let a: Iterable<number>; for ([a] of [[[1]], [[2]]]) { console.log([...a].join()); }", "1\n2")]
    [InlineData("let a: Iterable<number>; for ({ a } of [{ a: [1] }]) { console.log([...a].join()); }", "1")]
    [InlineData("const o = { a: [1, 2] }; const { a }: { a: Iterable<number> } = o; console.log([...a].join());", "1,2")]
    [InlineData("const o: { x: Iterable<number> } = { x: [1] }; [o.x] = [[1, 2]]; console.log([...o.x].join());", "1,2")]
    [InlineData("async function* g() { yield 1; } let a: AsyncIterable<number>; [a] = [g()]; for await (const v of a) console.log(v);", "1")]
    [InlineData("function t<T extends readonly number[]>(x: T) { let a: Iterable<number>; [a] = [x]; console.log([...a].join()); } t([1]);", "1")]
    [InlineData("let a: Iterable<Iterable<number>>; const o = [[[1, 2]]]; [a] = o; for (const v of a) console.log([...v].join());", "1,2")]
    public async Task ASourceTakenOutOfAnotherValueIsIterable(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    [Theory]
    [InlineData("1,2\n", "let a: Iterable<number>; ({ a } = { a: [1, 2] }); console.log([...a].join());")]
    [InlineData("1,2\n", "let a: Iterable<number>; const x: Iterable<number> = [1, 2]; [a] = [x]; console.log([...a].join());")]
    [InlineData("1\n2\n", "let a: Iterable<number>; const xs: Iterable<number>[] = [[1], new Set([2])]; for (a of xs) console.log([...a].join());")]
    [InlineData("1 2,3\n", "let a: Iterable<number>, b: Iterable<number>; ({ a, c: b } = { a: new Set([1, 1]), c: [2, 3] }); console.log([...a].join(), [...b].join());")]
    [InlineData("3\n", "const o: { a?: Iterable<number> } = {}; const { a = [3] } = o; console.log([...a].join());")]
    [InlineData("3\n", "function f({ a = [3] }: { a?: Iterable<number> }) { return [...a].join(); } console.log(f({}));")]
    public async Task AnIterableIsTakenOutOfAnotherValue(string expected, string source) => await Output(source, expected);

    // An array of a type parameter, held as its caller's or as its bound, is iterated as one.
    [Theory]
    [InlineData("3 0\n", "const n = (x: Iterable<string | number>): number => [...x].length; function t<T extends readonly (string | number)[]>(x: T | undefined): number { return n(x ?? []); } console.log(t([1, 2, 3]), t(undefined));")]
    [InlineData("1+2 a\n", "const j = (xs: Iterable<Iterable<string | number>>): string => [...xs].map(x => [...x].join(\"+\")).join(); function t<T extends readonly (string | number)[]>(...x: T[]): string { return j(x); } console.log(t([1, 2]), t([\"a\"]));")]
    [InlineData("3\n", "const total = (x: Iterable<number>): number => { let n = 0; for (const e of x) n += e; return n; }; function present<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } console.log(total(present([1, undefined, 2])));")]
    [InlineData("3 3\n", "async function total(x: AsyncIterable<number> | Iterable<number>): Promise<number> { let n = 0; for await (const e of x) n += e; return n; } function present<T>(xs: T[]): NonNullable<T>[] { return xs.filter(x => x != null); } async function* g(): AsyncGenerator<number> { yield* present([1, null, 2]); } console.log(await total(present([1, null, 2])), await total(g()));")]
    [InlineData("1+2 a\n", "function t<T extends readonly (string | number)[]>(xs: T[]): string { return xs.map((x: Iterable<string | number>) => [...x].join(\"+\")).join(); } console.log(t([[1, 2]]), t([[\"a\"]]));")]
    [InlineData("3 1\n", "function t<T extends readonly (string | number)[]>(x: T): number { const y: Iterable<string | number> = x; return [...y].length; } console.log(t([1, 2, 3]), t([\"a\"]));")]
    [InlineData("2 1\n", "const n = (x: Iterable<string | number>): number => [...x].length; class A<T extends readonly (string | number)[]> { constructor(readonly v: T | undefined) {} n(): number { return n(this.v ?? []); } } console.log(new A([1, 2]).n(), new A([\"a\"]).n());")]
    public async Task AGenericArrayIsIterated(string expected, string source) => await Output(source, expected);

    [Theory]
    [InlineData("2\n", "console.log(Array.from([[1, 2]], (x: Iterable<number>) => [...x].length).join());")]
    [InlineData("2 1\n", "const f = (x: Iterable<number>): number => [...x].length; console.log(Array.from([[1, 2]], f).join(), Array.from(new Set([[1]]), f).join());")]
    [InlineData("2\n", "console.log(Array.from(new Map([[\"a\", [1, 2]]]).values(), (x: Iterable<number>) => [...x].length).join());")]
    [InlineData("2 1,1\n", "console.log(Array.from([\"ab\"], (x: Iterable<string>) => [...x].length).join(), Array.from(\"ab\", (x: Iterable<string>) => [...x].length).join());")]
    [InlineData("1\n", "console.log(Array.from([new Map([[\"a\", 1]])], (x: Iterable<[string, number]>) => [...x].length).join());")]
    [InlineData("4 1\n", "let n = 0; const s = (): number[][] => { n++; return [[1, 2]]; }; console.log(Array.from(s(), (x: Iterable<number>) => [...x].length + [...x].length).join(), n);")]
    [InlineData("closed\n1\n", "function* g(): Generator<number[]> { try { yield [1]; yield [2]; } finally { console.log(\"closed\"); } } try { Array.from(g(), (x: Iterable<number>): number => { throw new Error([...x].join()); }); } catch (e) { console.log((e as Error).message); }")]
    [InlineData("1+2 3\n", "function g(it: Iterable<number[]>): string { return Array.from(it, (x: Iterable<number>) => [...x].join(\"+\")).join(); } console.log(g([[1, 2]]), g(new Set([[3]])));")]
    [InlineData("a=1,b=2 a=1,b=2\n", "const m = new Map([[\"a\", 1], [\"b\", 2]]); console.log(Array.from(m, (e: Iterable<string | number>) => [...e].join(\"=\")).join(), Array.from(m.entries(), (e: Iterable<string | number>) => [...e].join(\"=\")).join());")]
    [InlineData("7 7\n", "class C { *[Symbol.iterator](): Generator<number> { yield 7; } } console.log(Array.from([new C()], (x: Iterable<number>) => [...x].join()).join(), Array.from(new Set([new C()]), (x: Iterable<number>) => [...x].join()).join());")]
    public async Task ArrayFromGivesItsMapperAnIterable(string expected, string source) => await Output(source, expected);

    // `{ next: () => ... }` is made as the result that the interface's method declares, with no return type written.
    [Theory]
    [InlineData("1\n", "const it: Iterable<number> = { [Symbol.iterator]() { let n = 0; return { next: () => n++ < 1 ? { value: n, done: false } : { value: undefined, done: true } }; } }; for (const v of it) console.log(v);")]
    [InlineData("1\n", "const it: Iterable<number> = { [Symbol.iterator]() { let n = 0; return { next() { return n++ < 1 ? { value: n, done: false } : { value: undefined, done: true }; } }; } }; for (const v of it) console.log(v);")]
    [InlineData("end\n", "const it: Iterable<number> = { [Symbol.iterator]() { return { next: () => ({ value: undefined, done: true }) }; } }; for (const v of it) console.log(v); console.log(\"end\");")]
    [InlineData("1\nret\n", "const it: Iterable<number> = { [Symbol.iterator]() { let n = 0; return { next: () => n++ < 3 ? { value: n, done: false } : { value: undefined, done: true }, return: () => { console.log(\"ret\"); return { value: undefined, done: true }; } }; } }; for (const v of it) { console.log(v); break; }")]
    [InlineData("1\n", "const it: AsyncIterable<number> = { [Symbol.asyncIterator]() { let n = 0; return { next: async () => n++ < 1 ? { value: n, done: false } : { value: undefined, done: true } }; } }; async function m(): Promise<void> { for await (const v of it) console.log(v); } void m();")]
    [InlineData("1\n", "interface N { next(): number } interface M { make(): N } const m: M = { make() { return { next: () => 1 }; } }; console.log(m.make().next());")]
    [InlineData("1\n", "interface N { next(): number } interface M { make(): Promise<N> } const m: M = { async make() { return { next: () => 1 }; } }; void m.make().then((n) => { console.log(n.next()); });")]
    [InlineData("4\n4\n", "interface N { next(): number } class C implements N { next(): number { return 4; } } interface M { make(): N } const m: M = { make() { return new C(); } }; console.log(m.make().next()); const k = { make() { return new C(); } }; const q: M = k; console.log(q.make().next());")]
    [InlineData("2 5\n", "interface N { a: number } interface M { list(): N[]; opt?(): N } const m: M = { list() { return [{ a: 1 }, { a: 2 }]; }, opt() { return { a: 5 }; } }; console.log(m.list().length, m.opt?.().a);")]
    public async Task AMethodOfALiteralMakesItsResultAsDeclared(string expected, string source) => await Output(source, expected);

    [Fact]
    public async Task AUnionHeldByAnIterableIsReadLive()
    {
        await Output("""
            function twice(xs: Iterable<number>): number { return sum(xs) + sum(xs); }
            function hold(xs: Iterable<number> | number[], first: boolean): Iterable<number> { return first ? xs : new Set([5]); }
            const items = [1, 2];
            const held = hold(items, true);
            items.push(3);
            console.log(twice(held), twice(hold(items, false)));
            """, "12 10\n");
    }

    [Fact]
    public async Task ABoundedParameterIsPassedOnAndTakesACursor()
    {
        await Output("""
            function join(xs: Iterable<string>): string { return [...xs].join("-"); }
            function on<T extends Iterable<string>>(xs: T): string { return join(xs); }
            function each<T extends Iterable<string>>(xs: T): string { let s = ""; for (const x of xs) s += x; return s; }
            const map = new Map([["k", "v"], ["l", "w"]]);
            console.log(on(["a", "b"]), on(new Set(["c"])), on(map.keys()));
            console.log(each(map.keys()), each(map.values()), each(["x"].values()), each(new Set(["s"]).keys()));
            """, "a-b c k-l\nkl vw x s\n");
    }

    [Fact]
    public async Task ALiteralIsMadeForTheIterableBesideAnArrayOfAClass()
    {
        await Output("""
            class C { n = 1; }
            interface N { n: number; }
            function total(xs: Iterable<N> | C[]): number { let t = 0; for (const x of xs) t += x.n; return t; }
            const mixed: Iterable<N> | C[] = [{ n: 2 }, new C()];
            console.log(total([{ n: 2 }]), total([new C()]), total(mixed), total([{ n: 4 }, new C()]));
            """, "2 1 3 5\n");
    }
}
