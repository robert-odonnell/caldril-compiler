using System.Runtime.CompilerServices;
using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Map and Set from TypeScript source
// (engineering/typescript-evolution/phase-3/29-map-and-set.html): the runtime library's own hash
// tables, closed per key and value carrier. Each program runs on the native VM, and the modules
// are kept for the WASM VM's re-run (RILL_TS_KEEP_DIR). Expected output follows Caldril's TypeScript
// profile.
public sealed class MapAndSetTests
{
    // spec: TS-COLLECTION-002(3)
    [Fact]
    public async Task ObjectGroupByConvertsNumericKeysToPropertyNames()
    {
        var run = await Toolchain.RunLevel4Async("""
            const groups = Object.groupBy([1, 2, 3], n => n % 2);
            console.log(Object.keys(groups).join(), groups[1]?.join(), groups[0]?.length);
            """);
        Assert.Equal((0, "0,1 1,3 1\n"), (run.ExitCode, run.StandardOutput));
    }

    private static async Task<string> RunAsync(string source, [CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    [Fact]
    public async Task GroupByReadsEachItemBeforeCallingTheSelectorAndKeepsTheFirstKeyOrder()
    {
        var output = await RunAsync("""
            const xs = [1, 2];
            const calls: number[] = [];
            const groups = Map.groupBy(xs, (x, i) => {
                calls.push(i);
                if (i === 0) { xs.push(3); xs[0] = 99; }
                return x % 2;
            });
            console.log(calls.join(), [...groups.keys()].join(), groups.get(1)?.join(), groups.get(0)?.join());
            const dict = Object.groupBy([1, 2, 3], (_, i): string => i % 2 === 0 ? "__proto__" : "toString");
            const group = (name: string) => dict[name]?.join();
            console.log(Object.keys(dict).join(), group("__proto__"), group("toString"), dict.missing === undefined);
            console.log(Map.groupBy([], () => 1).size);
            """);
        Assert.Equal("0,1,2 1,0 1,3 2\n__proto__,toString 1,3 2 true\n0\n", output);
    }

    [Fact]
    public async Task GroupByUsesMapKeyEqualityAndSupportsGenericReadonlyInputs()
    {
        var output = await RunAsync("""
            function by<T, K>(xs: readonly T[], key: (item: T) => K) { return Map.groupBy(xs, key); }
            function all<T>(xs: readonly T[]) { return Object.groupBy(xs, (): string => "all"); }
            const a = {}, b = {};
            const ids = by([a, b, b], x => x);
            console.log(ids.get(a)?.length, ids.get(b)?.length, by([NaN, NaN], x => x).get(NaN)?.length);
            console.log(all(["a", "b"]).all?.join());
            """);
        Assert.Equal("1 2 2\na,b\n", output);
    }

    [Theory]
    [InlineData("Map", "groups.get('1')")]
    [InlineData("Object", "groups['1']")]
    public async Task GroupByTakesASpreadPair(string owner, string lookup)
    {
        var run = await Toolchain.RunLevel4Async($$"""
            const args: [number[], (x: number) => string] = [[1, 2, 1], x => String(x)];
            const groups = {{owner}}.groupBy(...args);
            console.log({{lookup}}?.join());
            """);
        Assert.Equal((0, "1,1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnIteratorNamedMethodCanBeCalledDirectly()
    {
        var run = await Toolchain.RunLevel4Async("class C { [Symbol.iterator]() { return 1; } } console.log(new C()[Symbol.iterator]());");
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task FromEntriesReplacesValuesAtTheirFirstInsertionPosition()
    {
        var output = await RunAsync("""
            const pairs: [string, number][] = [["b", 1], ["a", 2], ["b", 3]];
            const dict = Object.fromEntries(pairs.map(([key, n]) => [key, n * 2]));
            for (const [key, value] of Object.entries(dict)) console.log(key + " " + value);
            const literal = Object.fromEntries([["first", 42]]);
            console.log(literal.first);
            """);
        Assert.Equal("b 6\na 4\n42\n", output);
    }

    // size, get, set, has, delete and clear; set and add return the collection itself; a key set
    // again keeps its place, and one deleted and set again goes to the end; get of a missing key
    // is undefined.
    [Fact]
    public async Task MapsAndSetsKeepInsertionOrderAndReplaceValuesInPlace()
    {
        var output = await RunAsync("""
            const m = new Map<string, number>();
            console.log(m.size);
            m.set("b", 2).set("a", 1).set("c", 3);
            m.set("b", 20);
            console.log(m.size + " " + m.get("b") + " " + m.get("z") + " " + m.has("a") + " " + m.has("z"));
            console.log([...m.keys()].join(",") + " " + [...m.values()].join(","));
            console.log(m.delete("b") + " " + m.delete("b") + " " + m.size);
            m.set("b", 200);
            console.log([...m.keys()].join(","));
            const same = m.set("d", 4);
            console.log(same === m);
            m.clear();
            console.log(m.size + " " + m.has("a") + " " + [...m.keys()].length);
            m.set("x", 9);
            console.log(m.get("x"));
            const s = new Set<string>();
            console.log((s.add("p") === s) + " " + s.add("p").size + " " + s.has("p") + " " + s.delete("q"));
            """);

        Assert.Equal("""
            0
            3 20 undefined true false
            b,a,c 20,1,3
            true false 2
            a,c,b
            true
            0 false 0
            9
            true 1 true false
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Keys and elements compare as `===` does: numbers and booleans by value, -0 equal to 0, strings
    // by content, objects, functions and arrays by identity, a union carrier's boxed number by its
    // value. NaN is one key, however it was made. An entry
    // keeps the key it was created with, except that -0 is held as 0, as in JavaScript.
    // The hash is @hash_builtin's, which agrees with equality.
    // spec: INTRINSIC-CORE-009(2), INTRINSIC-CORE-009(3)
    [Fact]
    public async Task KeysCompareAsStrictEqualityWithNaNAsOneKey()
    {
        var output = await RunAsync("""
            const numbers = new Map<number, string>();
            numbers.set(NaN, "nan");
            numbers.set(0 / 0, "also nan");
            numbers.set(0, "zero");
            numbers.set(-0, "minus zero");
            numbers.set(1, "one");
            console.log(numbers.size + " " + numbers.get(NaN) + " " + numbers.get(0) + " " + numbers.get(-0) + " " + numbers.has(Math.sqrt(-1)));
            for (const k of numbers.keys()) console.log(k);
            const minusFirst = new Set<number>([-0, 0]);
            for (const k of minusFirst) console.log(k);
            const words = new Map<string, number>();
            const ab = "a" + "b";
            words.set(ab, 1);
            console.log(words.get("ab") + " " + words.has("a" + "b") + " " + words.has("ba"));
            class Point { x: number; constructor(x: number) { this.x = x; } }
            const p = new Point(1), q = new Point(1);
            const points = new Set<Point>([p, q, p]);
            console.log(points.size + " " + points.has(p) + " " + points.has(new Point(1)));
            const mixed = new Map<number | string | boolean, string>();
            mixed.set(1, "number").set("1", "string").set(true, "boolean").set(NaN, "nan").set(NaN, "nan again");
            console.log(mixed.size + " " + mixed.get(1) + " " + mixed.get("1") + " " + mixed.get(true) + " " + mixed.get(false) + " " + mixed.get(NaN));
            const flags = new Set<boolean>([true, false, true]);
            console.log(flags.size);
            const fns = new Map<() => number, string>();
            const f = () => 1, g = () => 1;
            fns.set(f, "f").set(g, "g");
            console.log(fns.size + " " + fns.get(f) + " " + fns.get(g));
            const arrays = new Set<number[]>();
            const a = [1];
            arrays.add(a).add([1]).add(a);
            console.log(arrays.size + " " + arrays.has(a));
            """);

        Assert.Equal("""
            3 also nan minus zero minus zero true
            NaN
            0
            1
            0
            1 true false
            2 true false
            4 number string boolean undefined nan again
            2
            2 f g
            2 true
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // for…of and forEach read the collection as they go: an entry added during the iteration is
    // visited, one deleted before it is reached is not, a key deleted and set again is visited
    // again at the end, a value replaced is read as replaced, and after clear() only what is added
    // after it is visited. Rebuilds under an iteration (growth, and deletes that leave dead
    // entries) move nothing it has still to visit. break and continue leave and continue the loop.
    [Fact]
    public async Task IterationReadsTheCollectionAsItGoes()
    {
        var output = await RunAsync("""
            const m = new Map<number, string>([[1, "a"], [2, "b"], [3, "c"]]);
            for (const [k, v] of m) {
              console.log(k + v);
              if (k === 1) { m.delete(2); m.set(4, "d"); }
              if (k === 3) { m.delete(1); m.set(1, "again"); }
              m.set(k, v + "!");
            }
            console.log([...m.values()].join(" "));
            const s = new Set<string>(["x", "y", "z"]);
            for (const e of s) {
              console.log("visit " + e);
              if (e === "x") { s.clear(); s.add("q"); }
            }
            console.log(s.size);
            const grow = new Set<number>([0]);
            let visits = 0;
            for (const n of grow) { visits++; if (n < 40) grow.add(n + 1); }
            console.log(visits + " " + grow.size);
            const churn = new Map<number, number>();
            for (let i = 0; i < 12; i++) churn.set(i, i * i);
            let total = 0;
            for (const [k, v] of churn) {
              total += v;
              if (k % 2 === 0) churn.delete(k + 1);
              for (let j = 0; j < 6; j++) { churn.set(1000 + j, 0); churn.delete(1000 + j); }
            }
            console.log(total + " " + churn.size);
            const each = new Map<string, number>([["a", 1], ["b", 2]]);
            each.forEach((v, k) => { console.log(k + v); if (k === "a") { each.set("c", 3); each.delete("b"); } });
            const done = new Set<number>([1, 2]);
            for (const x of done) { if (x === 2) break; console.log("first " + x); }
            const it = new Set<number>([5, 6, 7]);
            for (const x of it.values()) { if (x === 6) continue; console.log("value " + x); }
            """);

        Assert.Equal("""
            1a
            3c
            4d
            1again
            c! d again!
            visit x
            visit q
            1
            41 41
            220 6
            a1
            c3
            first 1
            value 5
            value 7
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // A Map from [key, value] pair literals (a repeated key keeps its first place and takes the last
    // value), from another Map or its entries(); a Set from an array literal or value, a string's
    // code points, another Set, or keys() or values(); null and undefined give an empty one. A Set,
    // keys() and values() spread into arrays and array destructuring; keys(), values() and entries()
    // drive for…of, entries destructured in the head, with holes and nested patterns. Each turn's
    // bindings are new, so closures keep their own.
    [Fact]
    public async Task CollectionsAreBuiltFromPairsArraysStringsAndOtherCollectionsAndSpread()
    {
        var output = await RunAsync("""
            const pairs = new Map<string, number>([["one", 1], ["two", 2], ["one", 11]]);
            console.log(pairs.size + " " + pairs.get("one"));
            const copy = new Map<string, number>(pairs);
            copy.set("three", 3);
            const fromEntries = new Map(pairs.entries());
            console.log(copy.size + " " + pairs.size + " " + fromEntries.size + " " + (copy !== pairs));
            const empty = new Map<string, number>(null);
            const alsoEmpty = new Set<number>(undefined);
            console.log(empty.size + alsoEmpty.size);
            const fromArray = new Set<number>([3, 1, 3, 2, 1]);
            const numbers = [4, 5, 4];
            const fromValue = new Set<number>(numbers);
            const fromString = new Set<string>("banana");
            const fromSet = new Set<number>(fromArray);
            fromSet.add(9);
            const fromKeys = new Set<string>(pairs.keys());
            const fromValues = new Set<number>(pairs.values());
            console.log([...fromArray].join(",") + " " + [...fromValue].join(",") + " " + [...fromString].join("") + " " +
              [...fromSet].join(",") + " " + fromArray.size + " " + [...fromKeys].join(",") + " " + [...fromValues].join(","));
            const spread = [0, ...fromArray, ...pairs.values(), ...fromArray.keys(), 10];
            console.log(spread.join(","));
            for (const k of pairs.keys()) console.log("key " + k);
            for (const v of pairs.values()) console.log("value " + v);
            for (const [k, v] of pairs.entries()) console.log(k + "=" + v);
            for (const [, v] of pairs) console.log("only " + v);
            for (const [k] of pairs) console.log("just " + k);
            const nested = new Map<string, number[]>([["a", [1, 2]], ["b", [3]]]);
            for (const [name, [first]] of nested) console.log(name + first);
            const closures: (() => string)[] = [];
            for (const [k, v] of pairs) closures.push(() => k + v);
            console.log(closures[0]() + closures[1]());
            let [x, y] = [...fromArray];
            console.log(x + y);
            """);

        Assert.Equal("""
            2 11
            3 2 2 true
            0
            3,1,2 4,5 ban 3,1,2,9 3 one,two 11,2
            0,3,1,2,11,2,3,1,2,10
            key one
            key two
            value 11
            value 2
            one=11
            two=2
            only 11
            only 2
            just one
            just two
            a1
            b3
            one11two2
            4
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // forEach passes the value, the key (a Set passes the value again) and the collection, to a
    // callback that takes as many as it declares, a class instance as a base class. A Map or Set is
    // a field of a class or an object type, a value of a Map, and nullable (`?.`, `if (m)`);
    // collections compare by identity.
    [Fact]
    public async Task CollectionsAreFieldsValuesOfUnionsAndTakeCallbacks()
    {
        var output = await RunAsync("""
            class Shape { area(): number { return 0; } }
            class Circle extends Shape { r: number; constructor(r: number) { super(); this.r = r; } override area(): number { return 3 * this.r * this.r; } }
            const shapes = new Map<string, Shape>();
            shapes.set("c", new Circle(2)).set("s", new Shape());
            let total = 0;
            shapes.forEach((shape) => { total += shape.area(); });
            shapes.forEach((shape, name, all) => console.log(name + " " + shape.area() + " " + all.size));
            const set = new Set<string>(["x", "y"]);
            set.forEach((value, again, whole) => console.log(value + again + whole.size));
            console.log(total);
            class Counter {
              counts = new Map<string, number>();
              add(word: string): void { this.counts.set(word, (this.counts.get(word) ?? 0) + 1); }
            }
            const counter = new Counter();
            for (const w of "the cat and the hat and the bat".split(" ")) counter.add(w);
            for (const [w, n] of counter.counts) console.log(w + " " + n);
            interface Graph { edges: Map<string, string[]>; }
            const graph: Graph = { edges: new Map<string, string[]>() };
            graph.edges.set("a", ["b", "c"]).set("b", ["c"]);
            for (const [from, to] of graph.edges) console.log(from + "->" + to.join(""));
            const tree = new Map<string, Map<string, number>>();
            tree.set("x", new Map<string, number>([["y", 2]]));
            console.log(tree.get("x")!.get("y") + " " + (tree.get("z") === undefined));
            let maybe: Map<string, number> | undefined;
            console.log(maybe?.get("q"));
            maybe = new Map<string, number>([["q", 4]]);
            if (maybe) console.log(maybe.size + " " + maybe.get("q"));
            const a = new Set<number>(), b = new Set<number>();
            console.log((a === b) + " " + (a === a));
            """);

        Assert.Equal("""
            c 12 2
            s 0 2
            xx2
            yy2
            12
            the 3
            cat 1
            and 2
            hat 1
            bat 1
            a->bc
            b->c
            2 true
            undefined
            1 4
            false true
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    // Three thousand entries, a third of them deleted, exercise growth, rebuilds and the probe, in
    // insertion order. A Map with class-instance keys built in an async function keeps finding them
    // after its task ends. The task starts after the long part: a
    // budgeted step drive (the WASM host) would otherwise run its body before the caller suspends
    [Fact]
    public async Task IdentityKeysSurviveATaskAndLargeTablesRebuild()
    {
        var output = await RunAsync("""
            const big = new Map<number, number>();
            for (let i = 0; i < 3000; i++) big.set(i * 37 % 3001, i);
            let found = 0;
            for (let i = 0; i < 3001; i++) if (big.has(i)) found++;
            for (let i = 0; i < 3000; i += 3) big.delete(i * 37 % 3001);
            let sum = 0;
            for (const [, v] of big) sum += v;
            const order: number[] = [...big.keys()].slice(0, 5);
            console.log(found + " " + big.size + " " + sum + " " + order.join(","));
            class Key { name: string; constructor(name: string) { this.name = name; } }
            async function build(keys: Key[]): Promise<Map<Key, number>> {
              const m = new Map<Key, number>();
              for (let i = 0; i < keys.length; i++) m.set(keys[i], i);
              m.set(new Key("made in the task"), 99);
              return m;
            }
            async function run(): Promise<void> {
              const keys = [new Key("a"), new Key("b"), new Key("c")];
              const m = await build(keys);
              let total = 0;
              for (const k of keys) total += m.get(k)!;
              console.log(total + " " + m.size);
              for (const [k, v] of m) if (v === 99) console.log(k.name + " " + m.has(k));
            }
            await run();
            """);

        Assert.Equal("""
            3000 2000 3000000 37,74,148,185,259
            3 4
            made in the task true
            """.ReplaceLineEndings("\n") + "\n", output);
    }

    [Fact]
    public async Task GenericCacheRefreshesAndEvictsTheOldestEntry()
    {
        var output = await RunAsync("""
            class Entry<V> { value: V; constructor(value: V) { this.value = value; } }
            class Cache<K, V> {
              items = new Map<K, Entry<V>>();
              put(k: K, v: V): void {
                this.items.delete(k);
                this.items.set(k, new Entry(v));
                if (this.items.size > 2) {
                  for (const key of this.items.keys()) { this.items.delete(key); break; }
                }
              }
              get(k: K): V | undefined {
                const entry = this.items.get(k);
                if (entry === undefined) return undefined;
                this.items.delete(k);
                this.items.set(k, entry);
                return entry.value;
              }
            }
            const c = new Cache<string, number>();
            c.put("a", 1); c.put("b", 2); console.log(c.get("a"));
            c.put("c", 3); console.log(c.get("b"), c.get("c"));
            """);
        Assert.Equal("1\nundefined 3\n", output);
    }

    [Fact]
    public async Task TopicBusSharesItsSignalsAcrossLookups()
    {
        var output = await RunAsync("""
            class Signal<T> {
              listeners: ((v: T) => void)[] = [];
              emit(v: T): void { for (const listener of this.listeners) listener(v); }
            }
            class Bus {
              topics = new Map<string, Signal<string>>();
              on(topic: string, cb: (s: string) => void): void {
                const signal = this.topics.get(topic) ?? new Signal<string>();
                signal.listeners.push(cb);
                this.topics.set(topic, signal);
              }
            }
            const b = new Bus();
            b.on("news", s => console.log("first " + s));
            b.on("news", s => console.log("second " + s));
            b.topics.get("news")!.emit("today");
            """);
        Assert.Equal("first today\nsecond today\n", output);
    }

    [Fact]
    public async Task GenericGroupsAndCountsUseTheInstantiatedKeyEquality()
    {
        var output = await RunAsync("""
            function groupBy<T, K>(xs: T[], key: (x: T) => K): Map<K, T[]> {
              const m = new Map<K, T[]>();
              for (const x of xs) {
                const k = key(x);
                const group = m.get(k);
                if (group === undefined) m.set(k, [x]);
                else group.push(x);
              }
              return m;
            }
            function countBy<K>(keys: K[]): Map<K, number> {
              const counts = new Map<K, number>();
              for (const k of keys) counts.set(k, (counts.get(k) ?? 0) + 1);
              return counts;
            }
            function unique<K>(xs: K[]): Set<K> { return new Set<K>(xs); }
            const words = groupBy(["a", "bb", "c"], w => w.length);
            console.log(words.get(1)!.join(",") + " " + words.get(2)!.join(","));
            const n = countBy([NaN, 0 / 0, -0, 0]);
            console.log(n.size, n.get(NaN), n.get(0));
            interface Label { text: string; }
            const x: Label = { text: "key" }, y: Label = { text: "key" };
            console.log(unique([x, y, x]).size);
            """);
        Assert.Equal("a,c bb\n2 2 2\n2\n", output);
    }

    // A generic function that is declared in another function, or is a value, takes keys of its caller's types.
    [Theory]
    [InlineData("""
        function f(): number {
            function uniq<T, K>(xs: readonly T[], g: (x: T) => K): T[] { const seen = new Set<K>(); return xs.filter(x => { const k = g(x); if (seen.has(k)) return false; seen.add(k); return true; }); }
            return uniq([1, 1, 2], x => x).length;
        }
        console.log(f());
        """, "2")]
    [InlineData("""
        class C {}
        function f(): string {
            function count<K>(xs: K[]): number { const m = new Map<K, number>(); for (const x of xs) m.set(x, (m.get(x) ?? 0) + 1); return m.size; }
            const c = new C(), t: [number, string] = [1, "a"];
            return [count([NaN, NaN, -0, 0]), count(["a", "a"]), count([c, c, new C()]), count([t, t]), count<number | null>([1, null, null]), count<unknown>([1, "1", 1, undefined])].join();
        }
        console.log(f());
        """, "2,1,2,1,2,3")]
    [InlineData("""
        function uniq<K>(xs: K[]): number { return new Set<K>(xs).size; }
        const run = (g: <T>(xs: T[]) => number): number => g([1, 1]) * 10 + g(["a", "b"]);
        const kept = uniq, own = <K>(xs: K[]): number => uniq(xs);
        console.log(run(uniq), run(kept), run(own));
        """, "12 12 12")]
    public async Task ALocalOrStoredGenericTakesKeysOfItsCallersTypes(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    // Every way a key enters: construction, set and add, an inserted default (whose callback is given
    // the key), a union carrier's boxed number and a type parameter's value. The text "-0" stays.
    [Fact]
    public async Task ANegativeZeroKeyIsHeldAsZero()
    {
        var output = await RunAsync("""
            const zero = (x: number) => Object.is(x, 0);
            const built = new Map<number, string>([[-0, "a"]]);
            const added = new Set<number>().add(-0);
            const inserted = new Map<number, boolean>();
            console.log(zero([...built.keys()][0]), zero([...added][0]), inserted.getOrInsertComputed(-0, zero));
            const mixed = new Map<number | string, number>([[-0, 1], ["-0", 2]]);
            for (const k of mixed.keys()) console.log(typeof k === "number" ? zero(k) : k);
            function first<T>(x: T): T { return [...new Set<T>([x])][0]; }
            console.log(zero(first(-0)), Number.isNaN(first(NaN)), first("text"));
            """);
        Assert.Equal("true true true\ntrue\n-0\ntrue true text\n", output);
    }

    [Fact]
    public async Task EntriesAreFreshFixedTuplesInInsertionOrder()
    {
        var output = await RunAsync("""
            function pair(s: string, n: number): [string, number] { return [s, n]; }
            class Row { cells: [string, number] = pair("initial", 0); }
            function show(p: [string, number]): void { const [k, v] = p; console.log(k + "=" + (v + 1)); }
            const m = new Map<string, number>([["a", 1], ["b", 2]]);
            const copy: [string, number][] = [...m.entries()];
            copy[0][1] = 10;
            const row = new Row();
            row.cells = copy[0];
            show(row.cells);
            for (const [key, value] of [...m]) console.log(key + value);
            for (const entry of m) show(entry);
            console.log([...m.entries()][1][0] + " " + Array.from(m)[0][1] + " " + m.get("a"));
            """);
        Assert.Equal("a=11\na1\nb2\na=2\nb=3\nb 1 1\n", output);
    }

    // entries() is an iterator, as in TypeScript, and an iterator is not a value: a program that keeps the entries copies them.
    [Fact]
    public async Task StoredEntriesSurviveChangesToTheMap()
    {
        var output = await RunAsync("""
            const m = new Map<string, number>([["a", 1], ["b", 2]]);
            const snapshot = [...m.entries()];
            m.clear();
            m.set("c", 3);
            console.log(snapshot.length, snapshot[0][1], snapshot[1][0]);
            """);
        Assert.Equal("2 1 b\n", output);
    }

    [Fact]
    public async Task GenericEntryPositionsKeepTheirTypesAndReferences()
    {
        var output = await RunAsync("""
            class Box<T> { value: T; constructor(v: T) { this.value = v; } }
            function visit<K, V>(m: Map<K, V>, f: (k: K, v: V) => void): void {
              const pairs = [...m];
              for (const [k, v] of pairs) f(k, v);
            }
            function entries<K,V>(m: Map<K,V>): [K,V][] { return [...m]; }
            function pair<K,V>(k: K, v: V): [K,V] { return [k, v]; }
            function groups<T>(m: Map<string, T[]>): T {
              const [key, row] = [...m][0];
              console.log(key + " " + row.length);
              return row[0];
            }
            const grouped = new Map<string, number[]>([["g", [9, 7]]]);
            console.log(groups(grouped));
            const numbers = entries(new Map<number, number>([[4, 3]]));
            const tuple = pair(2, 3);
            console.log(numbers[0][0], numbers[0][1], tuple[0] + tuple[1]);
            const b = new Box(7);
            const m = new Map<string, Box<number>>([["a", b]]);
            const [key, value] = Array.from(m)[0];
            console.log(key + value.value);
            visit(m, (k, v) => console.log(k + " " + (v === b)));
            const refs = new Set<Box<number>>([b, new Box(7), b]);
            console.log(refs.size, refs.has(b));
            const n = new Map<null, string>([[null, "null key"]]);
            console.log([...n][0][1]);
            """);
        Assert.Equal("g 2\n9\n4 3 5\na7\na true\n2 true\nnull key\n", output);
    }

    [Fact]
    public async Task GenericFieldsPreserveNullableTypeArguments()
    {
        var output = await RunAsync("""
            class Store<T> {
              map = new Map<T, T>();
              set = new Set<T>();
              put(k: T, v: T): void { this.map.set(k, v); this.set.add(k); }
            }
            const a = new Store<string>();
            const b = new Store<string | null>();
            a.put("key", "present");
            b.put(null, "null key");
            b.put("key", null);
            console.log(a.map.get("key"));
            console.log(b.map.get(null));
            console.log(b.set.has(null), b.map.get("key") == null);
            """);
        Assert.Equal("present\nnull key\ntrue true\n", output);
    }

    [Fact]
    public async Task TaskValuesKeepTheirIdentityAcrossEntries()
    {
        var output = await RunAsync("""
            async function run(): Promise<void> {
              const p = Promise.resolve(4);
              const m = new Map<string, Promise<number>>();
              m.set("key", p);
              const [key, value] = [...m][0];
              console.log(value === p, await value, await m.get(key)!);
            }
            await run();
            """);
        Assert.Equal("true 4 4\n", output);
    }

    [Fact]
    public async Task DictionaryEntriesRetainStringKeysAndValues()
    {
        var output = await RunAsync("""
            const counts: Record<string, number> = { b: 2, a: 1 };
            const tables = new Map<string, Record<string, number>>();
            tables.set("counts", counts);
            console.log(tables.get("counts")!.a);
            for (const [key, value] of Object.entries(counts)) console.log(key + " " + value);
            """);
        Assert.Equal("1\nb 2\na 1\n", output);
    }

    [Fact]
    public async Task ClosedRecordsDispatchThroughTheirFixedKeys()
    {
        var output = await RunAsync("""
            type Category = "hot" | "ice-cold";
            const counts: Record<Category, number> = { hot: 2, "ice-cold": 3 };
            function increment(key: Category): number { return ++counts[key]; }
            console.log(increment("hot"), increment("ice-cold"), counts.hot, counts["ice-cold"]);
            type Code = 1 | "01";
            const labels: Record<Code, string> = {1: "one", "01": "padded"};
            function label(key: Code): string { return labels[key]; }
            console.log(label(1) + " " + label("01"));
            enum NumericCode { Low = -3, High = 7 }
            let calls = 0;
            function key(): NumericCode { calls++; return NumericCode.High; }
            let order = "";
            function item(label: string, value: number): number { order += label; return value; }
            const table: Record<NumericCode, number> = {
              [NumericCode.High]: item("h", 10), [NumericCode.Low]: item("l", 2)
            };
            function update(entries: Record<NumericCode, number>): number { return entries[key()] += 5; }
            const answer = update(table);
            console.log(order + " " + answer + " " + table[NumericCode.High] + " " + table[NumericCode.Low] + " " + calls);
            """);
        Assert.Equal("3 4 3 4\none padded\nhl 15 15 2 1\n", output);
    }

    [Fact]
    public async Task LinkedClassKeysAndRecordValuesKeepTheirTypes()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("shapes.ts", """
            export class Point { constructor(readonly x: number, readonly y: number) {} }
            export interface Size { readonly width: number; readonly height: number }
            export class Square { constructor(readonly side: number) {} }
            export function sizeOf(square: Square): Size { return { width: square.side, height: square.side }; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import {Point, type Size, Square, sizeOf} from "Shapes/shapes.ts";
            const point = new Point(1, 2);
            const m = new Map<Point, Size>();
            m.set(point, sizeOf(new Square(3)));
            const [k, value] = [...m][0];
            console.log(k === point, m.has(point), value.width, m.get(k)!.height);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true true 3 3\n", run.StandardOutput);
    }

    [Fact]
    public async Task ClosedRecordsRejectUnknownKeys()
    {
        var compilation = await Toolchain.CompileAsync("""
            type Category = "a" | "b";
            const names: Record<Category, string> = { a: "first", b: "last" };
            console.log(names["c"]);
            """);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.ExternalCode == "TS7053");
    }

    // What the profile refuses, and what lowering does not support yet, each with what to write.
    [Theory]
    [InlineData("const m = new Map<string, 'a'>(); const widened: Map<string, string> = m;", "Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'Map<string, \"a\">' and the destination is 'Map<string, string>' at 'set'. Match the method parameter types at the declaration.")]
    [InlineData("const s = new Set<'a'>(); const widened: Set<string> = s;", "Assigning a method that accepts fewer values than callers may pass is not in Caldril at level 4. The source type is 'Set<\"a\">' and the destination is 'Set<string>' at 'add'. Match the method parameter types at the declaration.")]
    [InlineData("enum E { A, B } type U = Record<E, number> | { name: string }; function f(r: Record<E, 1>): U { return r; }", "Giving one object two incompatible writable types is not in Caldril at level 4. The source type is 'Record<E, 1>' and the destination is 'U' at '0'. Expose a readonly view or copy the fields.")]
    [InlineData("enum E { A, B } function f(r: Record<E, 1>): void { const w = r as Record<E, number>; w[E.A] = 2; }", "Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Record<E, 1>' and the destination is 'Record<E, number>' at '0'. Write through the original type or make a separate copy.")]
    [InlineData("enum E { A, B } function f(r: Record<E, 1>): void { const w: Record<E, number> = r; w[E.A] = 2; }", "Writing or deleting a field through an incompatible type is not in Caldril at level 4. The source type is 'Record<E, 1>' and the destination is 'Record<E, number>' at '0'. Write through the original type or make a separate copy.")]
    // Name Map in a construction expression.
    [InlineData("const M = Map;", "Caldril cannot yet compile `Map`. Specify the key and value types and add each entry separately.")]
    [InlineData("const s = new Set<number>(); s.size = 3;", "TS2540: Cannot assign to 'size' because it is a read-only property.")]
    public async Task UnsupportedCollectionFormsAreRefusedAtTheirSource(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    [Fact]
    public async Task TheCheckerOwnsAnInvalidRecordIndex()
    {
        var compilation = await Toolchain.CompileAsync(
            "enum E { A, B } function f(r: Record<E, string>, k: number): string { return r[k]; }");
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS7053", diagnostic.ExternalCode);
        Assert.Equal(DiagnosticRefusal.None, diagnostic.Refusal);
    }
}
