namespace Caldril.TypeScript.Frontend.Tests;

public sealed class LibraryAndValuesTests
{
    private static async Task Prints(string source, string expected, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The same objects accept many static orders.
    // A stored order overrides the shortcut, including after a second write.
    [Fact]
    public Task SharedOrderChecksKeepEachLiteralsInsertionOrder()
    {
        var source = string.Join("\n", Enumerable.Range(0, 36).Select(i => $$"""
            interface Row{{i}} { k{{i}}?: number; z?: number; a?: number; b?: number; y?: number }
            function show{{i}}(row: Row{{i}}): void {
                console.log(Object.keys(row).join(","));
                row.y = 4;
                row.b = 2;
                row.a = 1;
                row.b = 3;
                console.log(Object.keys(row).join(","));
            }
            show{{i}}({});
            show{{i}}({ b: 7, z: 0 });
            """));
        return Prints(source, string.Join("\n", Enumerable.Repeat("\ny,b,a\nb,z\nb,z,y,a", 36)));
    }

    // Math's and console's members are the library's only through their global names; through a
    // value of a type derived from theirs, the value's own.
    [Fact]
    public Task LibraryMembersThroughAValueOfADerivedTypeAreTheValues() => Prints("""
        const m: Pick<Math, "abs" | "PI"> = { abs: (x: number): number => { console.log("abs"); return 42; }, PI: 3 };
        const c: Pick<Console, "log"> = { log: (...xs: unknown[]): void => { console.log("log " + xs.length); } };
        console.log(Math.abs(-1), m.abs(-1), m.PI);
        c.log("a", "b");
        """, "abs\n1 42 3\nlog 2");

    [Fact]
    public Task ArrayIterationReadsTheLiveSourceOnceAndMakesFreshPairs() => Prints("""
        const xs = ["a", "b"];
        let reads = 0;
        function source(): string[] { reads++; return xs; }
        for (const [i, x] of source().entries()) {
          if (i === 0) xs.push("c");
          console.log(i, x);
        }
        const pairs = [...xs.entries()];
        pairs[0][1] = "copy";
        console.log(reads, xs[0], pairs[0][1]);
        const labels = Array.from(xs.entries(), ([i, x]) => {
          if (i === 0) xs.push("d");
          return i + x;
        });
        console.log(labels.join(",") + " " + Array.from(xs.keys()).join(",") + " " + [...xs.values()].join(","));
        """, "0 a\n1 b\n2 c\n1 a copy\n0a,1b,2c,3d 0,1,2,3 a,b,c,d");

    [Fact]
    public Task ReadonlyAndNestedArrayEntriesKeepTheirGenericPositions() => Prints("""
        class Rows<T> {
          last(xs: readonly T[]): T {
            const pairs = [...xs.entries()];
            const more = Array.from(xs.entries());
            for (const [i, x] of xs.entries()) {
              if (i === 1) return x;
            }
            return more[pairs[0][0]][1];
          }
        }
        const rows = new Rows<number[]>();
        console.log(rows.last([[1], [3, 5]]).join(","));
        console.log(new Rows<string>().last(["only"]));
        console.log(new Rows<number | null>().last([null]) === null);
        const nested = [["a"], ["b"]];
        for (const [i, [s]] of nested.entries()) console.log(i, s);
        let i = 0, s = "";
        for ([i, [s]] of nested.entries()) console.log(i, s);
        """, "3,5\nonly\ntrue\n0 a\n1 b\n0 a\n1 b");

    [Fact]
    public Task PairArraysAndIterablesBuildMapsWithCheckedViews() => Prints("""
        interface Named { name: string; }
        interface Page { name: string; url: string; }
        const pages: Page[] = [{name: "first", url: "a"}, {name: "other", url: "b"}, {name: "last", url: "a"}];
        const pairs: readonly (readonly [string, Page])[] = pages.map(p => [p.url, p] as const);
        const inferred = new Map(pairs);
        const views = new Map<string, Named>(pairs.values());
        console.log([...inferred.keys()].join(",") + " " + inferred.get("a")!.url);
        console.log(views.get("a")!.name + " " + views.size);
        pages[2].name = "changed";
        console.log(views.get("a")!.name);
        const optional: [string, Page | null][] = [["present", pages[2]], ["missing", null]];
        const named = new Map<string, Named | null>(optional);
        console.log(named.get("missing") == null, named.get("present")!.name);
        const fixed = [["one", 1], ["two", 2]] as const;
        console.log(new Map(fixed).get("two"));
        const mixed: (readonly [string, string] | readonly [string, number])[] = [["s", "word"], ["n", 3]];
        const table = new Map<string, string | number>(mixed);
        console.log(table.get("s") + ":" + table.get("n"));
        const numbered = new Map(pages.entries());
        console.log(numbered.get(1)!.name);
        const stored = new Set(pairs);
        console.log(new Map(stored).get("b")!.name);
        console.log(new Map([pairs[1]]).get("b")!.name);
        """, "a,b a\nlast 2\nchanged\ntrue changed\n2\nword:3\nother\nother\nother");

    [Fact]
    public Task MapFromGenericPairsUsesTheStampedPositions() => Prints("""
        function build<T>(pairs: readonly (readonly [string, T])[]): Map<string, T> {
          return new Map(pairs);
        }
        function index<T>(xs: readonly T[]): Map<number, T> { return new Map(xs.entries()); }
        function buildOne<T>(x: T): T { return build<T>([["x", x]]).get("x")!; }
        console.log(buildOne<string>("text") + " " + buildOne<number>(17));
        console.log(index(["a", "b"]).get(1));
        """, "text 17\nb");

    [Fact]
    public Task ReadonlyViewsOfPrimitiveLiteralArraysKeepTheirStorage() => Prints("""
        const xs: (0 | 1)[] = [0, 1];
        const view: readonly number[] = xs;
        xs[0] = 1;
        console.log(view.join(","));
        """, "1,1");

    [Fact]
    public Task ClosedKeysChooseOnlyCandidateSlotsAndEvaluateOperandsOnce() => Prints("""
        type Row = { x: number; y: number; label: string; extra?: string };
        const row: Row = { x: 1, y: 4, label: "hi" };
        const keys: (keyof Row)[] = ["label", "x", "extra"];
        for (const key of keys) console.log(`${key} ${key in row} ${row[key]}`);
        let calls = "";
        function target(): Row { calls += "t"; return row; }
        function key(): "x" | "y" { calls += "k"; return "y"; }
        function rhs(): number { calls += "r"; return 2; }
        target()[key()] += rhs();
        console.log(target()[key()]++, ++target()[key()], calls, row.y);
        function narrowed(k: string) {
          if (k === "x" || k === "label") console.log(row[k]);
        }
        narrowed("label");
        class Box { x = 1; get y(): number { return this.x; } set y(n: number) { this.x = n; } }
        function edit(b: Box, k: keyof Box) { b[k]++; return b[k]; }
        console.log(edit(new Box(), "y"));
        """, "label true hi\nx true 1\nextra false undefined\n6 8 tkrtktk 8\nhi\n2");

    [Fact]
    public Task ClosedKeysOnAUnionUseTheSelectedReceiversSlots() => Prints("""
        interface A {kind: "a"; x: number; y: string}
        interface B {kind: "b"; x: number; y: number}
        function edit(t: A | B, k: "x" | "y") { t["x"]++; console.log(t[k]); }
        const a: A = {kind: "a", x: 1, y: "hello"};
        const b: B = {kind: "b", x: 2, y: 3};
        edit(a, "y"); edit(b, "x");
        """, "hello\n3");

    [Fact]
    public Task ClosedGenericKeysUseTheConstraintView() => Prints("""
        interface Pair { left: number; right: number }
        function pick<T extends Pair, K extends keyof T>(p: T, k: K): T[K] { return p[k]; }
        const pair = { left: 2, right: 9 };
        console.log(pick(pair, "right"), pick(pair, "left"));
        function direct<T extends Pair>(p: T, k: keyof T): T[keyof T] { return p[k]; }
        function fixed<K extends keyof Pair>(p: Pair, k: K): Pair[K] { return p[k]; }
        console.log(direct(pair, "left"), fixed(pair, "right"));
        function write<T extends Pair, K extends keyof T>(p: T, k: K, v: T[K]) { p[k] = v; }
        write(pair, "right", 7);
        console.log(pair.right);
        interface Mixed { n: number; s: string }
        function read<T extends Mixed, K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
        const mixed = { n: 4, s: "name" };
        console.log(read(mixed, "n") + 1, read(mixed, "s").length);
        class Reader<T extends Mixed> {
          pick<K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
        }
        const reader = new Reader<Mixed>();
        console.log(reader.pick(mixed, "n") + 2, reader.pick(mixed, "s").length);
        """, "9 2\n2 9\n7\n5 4\n6 4");

    [Theory]
    [InlineData("interface X { a: number; readonly b: number } function f(x: X, k: keyof X) { x[k]++; }", "Cannot assign to 'b' because it is a read-only property.")]
    [InlineData("interface X { a: number; b: string } function f(x: X, k: keyof X) { x[k] = 1; }", "not assignable to type 'never'")]
    [InlineData("interface A { x: number } interface B { x: string } function f(o: A | B, k: 'x') { o[k] = 1; }", "Writing member 'x' through the unnarrowed union 'A | B' is not in Caldril at level 4.")]
    [InlineData("interface X { a: number; b: string } function f(x: X, k: keyof X) { for (x[k] of [2]) {} }", "not assignable to type 'never'")]
    [InlineData("const f = Number.parseInt;", "Caldril cannot yet compile `Number.parseInt`.")]
    [InlineData("const f = setTimeout;", "Caldril cannot yet compile `setTimeout`.")]
    [InlineData("interface X { a: 0 | 1 } function f(x: X, k: keyof X) { x[k]++; }", "has to fit each of them")]
    [InlineData("type Bit=0|1; function f(x:{b:Bit}){ --x['b']; }", "allowed literal")]
    public async Task KeyAndConversionRefusalsNameTheRule(string ts, string reason)
    {
        var result = await Toolchain.CompileAsync(ts);
        Assert.False(result.Succeeded);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason, StringComparison.Ordinal));
    }

    [Fact]
    public Task AMemberOfATypeParameterIsReadByAnyKeyOfIt() => Prints("""
        interface X { x: number }
        function get<T, K extends keyof T>(x: T, k: K) { return x[k]; }
        function f<T extends X, K extends keyof T>(x: T, k: K) { return x[k]; }
        class G<T extends X> { read<K extends keyof T>(o: T, k: K): T[K] { return o[k]; } }
        console.log(get({ a: 1, b: "s" }, "b"), get([4, 5], 1), get([4, 5], "length"), get({ a: 1 }, "a"));
        console.log(f({ x: 1, y: 2 }, "y"), new G<{ x: number; y: boolean }>().read({ x: 1, y: true }, "y"));
        """, "s 5 2 1\n2 true");

    [Fact]
    public Task ConversionValuesAreUnaryAndKeepTheirIdentity() => Prints("""
        const number = Number, text = String, bool = Boolean;
        const values: (number | boolean | string)[] = [false, 3, " 4 "];
        console.log(values.map(number).join(","));
        console.log(values.map(text).join(","));
        console.log([0, -1, NaN, 2].map(bool).join(","));
        console.log(["", "0"].map(Boolean).join(","));
        console.log(number === Number, text === String, bool === Boolean);
        console.log(number(true), bool(undefined), text(11));
        class Word { toString(): string { return "word"; } }
        console.log(text(new Word()));
        class Other { toString(): string { return "other"; } }
        console.log([new Other()].map(String).join(","));
        """, "0,3,4\nfalse,3, 4 \nfalse,true,false,true\nfalse,true\ntrue true true\n1 false 11\nword\nother");

    [Fact]
    public Task StringValuesUseDeclaredTextAndGenericArguments() => Prints("""
        const text = String;
        class Optional { toString(n = 3): string { return String(n); } }
        class Field { toString = (): string => "field"; }
        const literal = { x: 1, toString: (): string => "literal" };
        class Box<T> { value: T; constructor(x: T) { this.value = x; } toString(): string { return "box"; } }
        console.log([new Optional()].map(text).join());
        console.log(text(new Field()));
        console.log([literal].map(String).join());
        console.log(text(new Box(1)));
        console.log([new Box("x")].map(text).join());
        function show<T extends number | string>(xs: T[]) { return xs.map(String).join(","); }
        console.log(show([2, 3]));
        """, "3\nfield\nliteral\nbox\nbox\n2,3");

    // A value of TypeScript's type for String or Number, wherever it is held, is the conversion.
    [Fact]
    public Task StoredConversionsWriteWhatADirectCallWrites() => Prints("""
        class Word { toString(): string { return "word"; } }
        class Box<T> { value: T; constructor(x: T) { this.value = x; } toString(): string { return "box"; } }
        const held = { text: String, number: Number };
        function apply(text: typeof String, number: NumberConstructor, x: string | null): string { return text(number("4")) + text(x); }
        function bounded<T extends typeof String>(text: T): string { return text(new Word()); }
        const maybe: typeof String | undefined = String;
        console.log(held.text(new Word()), held.number("3"), [String][0](new Box(1)));
        console.log(apply(String, Number, null), bounded(String), maybe?.(new Error("m")));
        let text = String;
        text = globalThis.String;
        console.log(text(undefined), text(null), text === String);
        """, "word 3 box\n4null word Error: m\nundefined null true");

    [Theory]
    [InlineData("const s = String; console.log(s([1, 2]));", "1,2")]
    [InlineData("const s = String; const f = (x: Function) => s(x); console.log(typeof f(() => 1));", "string")]
    [InlineData("const s = String; function f<T>(x: T) { return s(x); } console.log(f(true));", "true")]
    [InlineData("class W { a = 1; } const o = { s: String }; console.log(o.s(new W()));", "[object Object]")]
    [InlineData("const s = String; const t: [number] = [1]; console.log(s(...t));", "1")]
    [InlineData("const s = String; console.log(s`a`);", "a")]
    [InlineData("console.log(String`a`);", "a")]
    [InlineData("console.log([[1]].map(String).join());", "1")]
    [InlineData("class W { a = 1; } console.log([new W()].map(String).join());", "[object Object]")]
    [InlineData("function f<T>(xs: T[]) { return xs.map(String); } console.log(f([1, 2]).join());", "1,2")]
    [InlineData("const f: (x: unknown) => string = String; console.log(f(3));", "3")]
    [InlineData("interface A { a: number } interface H { f(x: A): string } const h: H = { f: String }; console.log(h.f({ a: 1 }));", "[object Object]")]
    [InlineData("const n = Number; console.log(n.EPSILON === Number.EPSILON);", "true")]
    [InlineData("const n = Number; console.log(n['EPSILON'] === Number.EPSILON);", "true")]
    [InlineData("const n = Number; console.log(n.isInteger(3));", "true")]
    [InlineData("const s = String; console.log(s.fromCodePoint(65));", "A")]
    [InlineData("function f<T extends typeof Number>(n: T) { return n.EPSILON; } console.log(f(Number) === Number.EPSILON);", "true")]
    [InlineData("const { EPSILON } = Number; console.log(EPSILON === Number.EPSILON);", "true")]
    [InlineData("let e = 0; ({ EPSILON: e } = Number); console.log(e === Number.EPSILON);", "true")]
    [InlineData("for (const { EPSILON } of [Number]) { console.log(EPSILON === Number.EPSILON); }", "true")]
    [InlineData("const n = Number; console.log('EPSILON' in n);", "true")]
    [InlineData("class Box<T> { toString(): string { return 'box'; } } function f(g: typeof String) { return g(new Box<number>()); } console.log(f(String));", "box")]
    [InlineData("console.log(['1', '2'].map(parseInt).join());", "1,NaN")]
    [InlineData("class X { private s = 1; } function f(k: 's') { return k in new X(); } console.log(f(\"s\"));", "true")]
    [InlineData("const f = String; console.log(f({ a: 1 }));", "[object Object]")]
    public async Task StoredConversionsKeepTheirMembersAndCallBehavior(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level4.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AConstructorCannotProvideAWritableConstant()
    {
        var compilation = await Toolchain.CompileAsync("const o: { EPSILON: number } = Number;");
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("The source type is 'NumberConstructor' and the destination is '{ EPSILON: number; }'.", error.Message);
    }

    [Fact]
    public async Task TheCheckerOwnsAnInvalidFixedShapeIndex()
    {
        var result = await Toolchain.CompileAsync("const obj = { a: 1, b: 2 }; function get(k: string): number { return obj[k]; }");
        Assert.Equal("TS7053", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task StaticMethodValuesShareIdentityAcrossFiles()
    {
        var run = await Toolchain.CompileProjectAndRunAsync("main.ts", [
            ("main.ts", """
                import * as math from "./math.ts";
                console.log(math.Ops.twice === math.saved, math.saved(4));
                """),
            ("math.ts", """
                export class Ops { static twice(x: number): number { return x * 2; } }
                export const saved = Ops.twice;
                """),
        ]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true 8\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task VariableLengthRowsCannotPromiseAMapKeyAndValue()
    {
        var result = await Toolchain.CompileAsync("const rows: number[][] = [[1], [2, 3]]; const invalid = new Map<number, number>(rows);");
        Assert.Contains(result.Diagnostics.Items, d => d.IsError && d.Message.Contains("readonly [number, number]"));
    }

    // Computed string keys run before their values and overwrites keep insertion order.
    [Fact]
    public async Task ComputedDictionaryKeys()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            const trace: string[] = [];
            function key(): string { trace.push("key"); return "a"; }
            function value(): number { trace.push("value"); return 3; }
            const d: Record<string, number> = { a: 1, b: 2, [key()]: value() };
            for (const [k, v] of Object.entries(d)) console.log(`${k} ${v}`);
            console.log(trace.join(","));
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("a 3\nb 2\nkey,value\n", result.StandardOutput);
        var numeric = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const d: Record<string, number> = { [42]: 1 };
            console.log(Object.keys(d).join(), d["42"]);
            """);
        Assert.Equal((0, "42 1\n"), (numeric.ExitCode, numeric.StandardOutput));
    }

    // Integer index keys precede other names in the snapshot.
    [Fact]
    public Task ObjectValuesSnapshotsIndexKeysFirst() => Prints("""
        const counts: Record<string, number> = { "10": 1, "2": 2, last: 2 };
        let calls = 0;
        function source(): Record<string, number> { calls++; return counts; }
        counts["10"] = 3;
        const before = Object.values(source());
        const copy = Object.values(counts);
        counts["2"] = 4;
        counts.more = 5;
        before[0] = 9;
        console.log(calls, before.join(","), copy.join(","), Object.values(counts).join(","));
        console.log(Object.values<number>({}).length, Object.values({ a: 7 }).join(","));
        """, "1 9,3,2 2,3,2 4,3,2,5\n0 7");

    // the writable string-index interface has the same shallow snapshot.
    [Fact]
    public Task ObjectValuesPreservesReferencesAndStoredAbsentValues() => Prints("""
        class Box { constructor(public n: number) {} }
        interface Boxes { [key: string]: Box | undefined }
        const box = new Box(1);
        const boxes: Boxes = { first: box, absent: undefined, again: box };
        const values = Object.values(boxes);
        boxes.first = new Box(2);
        box.n = 7;
        console.log(values.length, values[0] === values[2], values[0]!.n, values[1] === undefined);
        """, "3 true 7 true");

    // values has the dictionary's element type at each instantiation.
    [Fact]
    public Task ObjectValuesUsesTheCheckedValueType() => Prints("""
        function snapshot<T>(d: Record<string, T>): T[] { return Object.values(d); }
        const words: Record<string, string> = { first: "one" };
        const rows: Record<string, number[]> = { first: [2, 3] };
        console.log(snapshot(words)[0].toUpperCase(), snapshot(rows)[0].join(","));
        function local(Object: { values(x: number): number }): number { return Object.values(4); }
        console.log(local({ values: (x: number) => x + 1 }));
        """, "ONE 2,3\n5");

    [Theory]
    [InlineData("class Row { x = 1; get(): number { return this.x; } } console.log(Object.values(new Row()).join());", "1")]
    [InlineData("function values(row: { x: number } | { y: number }) { return Object.values(row); } console.log(values({ x: 1 }).join(), values({ y: 2 }).join());", "1 2")]
    [InlineData("console.log(Object.values([1, 2]).join());", "1,2")]
    [InlineData("const d: Record<string, number> = { a: 1 }; const a = Object.values<number | string>(d); a.push(\"x\"); console.log(a.join(), d.a);", "1,x 1")]
    public async Task ObjectValuesReturnsAFreshArray(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // hasOwn tells a missing key from one stored with an absent value, and
    // a dictionary has no inherited keys.
    [Fact]
    public Task ObjectHasOwnTellsAStoredAbsentValueFromAMissingKey() => Prints("""
        const d: Record<string, number | undefined> = { a: 1, gone: undefined };
        console.log(Object.hasOwn(d, "a"), Object.hasOwn(d, "gone"), Object.hasOwn(d, "b"));
        console.log(Object.hasOwn(d, "toString"), Object.hasOwn(d, "__proto__"), Object.hasOwn(d, ""));
        d["b"] = undefined;
        console.log(Object.hasOwn(d, "a"), Object.hasOwn(d, "b"), globalThis.Object["hasOwn"](d, "gone"));
        console.log(Object.hasOwn({ x: 1 } as Record<string, number>, "x"));
        """, "true true false\nfalse false false\ntrue true true\ntrue");

    [Fact]
    public Task ObjectHasOwnEvaluatesTheDictionaryThenTheKeyOnce() => Prints("""
        interface Box { n: number }
        function dictionary(): Record<string, Box> { console.log("dictionary"); return { k: { n: 1 } }; }
        function key(): string { console.log("key"); return "k"; }
        function has<T>(d: Record<string, T>, k: string): boolean { return Object.hasOwn(d, k); }
        console.log(Object.hasOwn(dictionary(), key()), has({ a: "x" }, "a"), has({ a: true }, "b"));
        console.log(Object.hasOwn(dictionary(), await Promise.resolve("z")));
        const json: JsonObject = { a: null };
        console.log(Object.hasOwn(json, "a"), Object.hasOwn(json, "b"));
        """, "dictionary\nkey\ntrue true false\ndictionary\nfalse\ntrue false");

    // spec: CMP-HIL-006(1). Even an otherwise valid dictionary deletion is excluded.
    [Theory]
    [InlineData("const d: Record<string, number> = { a: 1 }; delete d.a;")]
    [InlineData("const d: Record<string, number> = {}; delete d['missing'];")]
    [InlineData("const d: Record<string, number> = { b: 1 }; delete (d).b;")]
    [InlineData("const d: Record<string, number> = { a: 1 }; delete d[await Promise.resolve('a')];")]
    [InlineData("function drop<T>(from: Record<string, T>, k: string) { delete from[k]; }")]
    [InlineData("const held: Record<string, number> = { x: 1 }; const alias = held; for (const k of Object.keys(held)) delete alias[k];")]
    [InlineData("class Box { n = 1; } const d: Record<string, Box> = { a: new Box() }; if (Object.hasOwn(d, 'a')) { delete d.a; console.log(d.a.n); }")]
    [InlineData("const row: { x?: number } = { x: 1 }; delete row.x;")]
    [InlineData("const m: Record<'a' | 'b', number | undefined> = { a: 1, b: 2 }; delete m['a'];")]
    [InlineData("const xs = [1]; delete xs[0];")]
    [InlineData("interface Mixed { [key: string]: number; size: number } function f(d: Mixed, k: string) { delete d[k]; }")]
    public async Task DeletionIsExcludedFromLevelTwo(string source)
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, source);
        Assert.Null(result.Image);
        Assert.Equal("Deleting a property with `delete` is not in Caldril at level 2. Use a Map with delete or assign undefined to an optional slot.",
            Assert.Single(result.Diagnostics.Items).Message);
    }

    [Fact]
    public async Task TypeScriptRefusesDeletionThroughAReadonlyIndex()
    {
        var result = await Toolchain.CompileAsync("function f(d: Readonly<Record<string, number>>) { delete d['a']; }");
        Assert.Null(result.Image);
        Assert.Equal("TS2542", Assert.Single(result.Diagnostics.Items).ExternalCode);
    }

    // Object.is differs from === at NaN and at the two zeros.
    [Fact]
    public Task ObjectIsComparesNumbersExactly() => Prints("""
        const zero = 0, minus = -0;
        console.log(Object.is(minus, -0), Object.is(zero, minus), Object.is(minus, zero), Object.is(zero, 0));
        console.log(Object.is(NaN, 0 / 0), Object.is(NaN, 1), Object.is(1, NaN), Object.is(1.5, 1.5), Object.is(1, 2));
        console.log(Object.is(Infinity, Infinity), Object.is(Infinity, -Infinity), Object.is(5e-324, 5e-324), Object.is(5e-324, 1e-323));
        let order = "";
        function next(name: string, n: number): number { order += name; return n; }
        console.log(globalThis.Object.is(next("a", 1), next("b", 1)), order);
        """, "true false false true\ntrue false false true false\ntrue false true false\ntrue ab");

    [Theory]
    [InlineData("const row = [{ x: 1 }][0]!; console.log(Object.hasOwn(row, \"x\"));", "true")]
    [InlineData("interface Row { x?: number } function f(row: Row) { return Object.hasOwn(row, 'x'); } console.log(f({}), f({ x: 0 }));", "false true")]
    [InlineData("const o = { a: 1 }; console.log(Object.assign(o, [o][0]) === o);", "true")]
    public async Task OwnPropertiesCanBeTestedAndCopied(string source, string expected)
    {
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ObjectFreezeNeedsALowering()
    {
        var result = await Toolchain.CompileAsync("Object.freeze({ a: 1 });");
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.NotBuiltYet, error.Refusal);
        Assert.StartsWith("Caldril cannot yet compile `Object.freeze`.", error.Message);
    }

    [Fact]
    public async Task DynamicObjectCreationIsExcluded()
    {
        var result = await Toolchain.CompileAsync("Object.create(null);");
        Assert.Null(result.Image);
        Assert.StartsWith("Defining or intercepting properties at run time is not in Caldril at level 4.", Assert.Single(result.Diagnostics.Items).Message);
    }

    // A hit skips computation and insertion happens after a missing-key callback.
    [Fact]
    public async Task MapDefaults()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            const m = new Map<string, number>();
            function compute(k: string): number { m.set(k, 9); return 4; }
            console.log(m.getOrInsertComputed("x", compute), m.getOrInsert("x", 2), m.size);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("4 4 1\n", result.StandardOutput);
        var invalid = await Toolchain.CompileAsync("""
            const m = new Map<string, number>(); m.getOrInsert("x", "bad");
            """);
        Assert.Contains(invalid.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.OrdinalIgnoreCase));
    }

    // Search runs backwards, copying methods return fresh arrays, and moves preserve overlap.
    [Fact]
    public async Task ArraySearchAndCopy()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            const a = [2, 1, 2, 3];
            console.log(a.findLastIndex(x => x === 2), a.toReversed().join(""), a.toSorted((x,y) => x-y).join(""));
            console.log(`${a.toSpliced(1, 2, 9).join("")} ${a.with(-1, 4).join("")} ${a.copyWithin(1, 0, 3).join("")}`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("2 3212 1223\n293 2124 2212\n", result.StandardOutput);
        var invalid = await Toolchain.CompileAsync("""
            const a: readonly number[] = [1]; a.copyWithin(0, 0);
            """);
        Assert.Contains(invalid.Diagnostics.Items, d => d.Message.Contains("copyWithin", StringComparison.OrdinalIgnoreCase));
    }

    // A stored mapper receives fresh pairs and visits newly appended entries.
    [Fact]
    public async Task StoredEntryMapper()
    {
        var result = await Toolchain.CompileAndRunAsync("""
            const m = new Map<string, number>([["a", 4]]);
            const fn = (entry: [string, number], index: number): string => {
                if (index === 0) m.set("b", 8);
                entry[1] += index;
                return entry[0] + entry[1];
            };
            console.log(`${Array.from(m, fn).join(",")} ${m.get("b")}`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("a4,b9 8\n", result.StandardOutput);
        var invalid = await Toolchain.CompileAsync("""
            const m = new Map<string, number>(); Array.from(m, (x: number) => x);
            """);
        Assert.Equal("TS2769", Assert.Single(invalid.Diagnostics.Items).ExternalCode);
    }

    // Copying into a wider element type converts each slot and preserves insertion order.
    [Fact]
    public async Task CollectionElementCopies()
    {
        var result = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            const xs = [2, 3, 2];
            const ys = Array.from<number | string>(xs);
            ys[0] = "x";
            const values = new Set<number | string>(xs);
            console.log(`${ys.join(",")} ${[...values].join(",")} ${xs[0]}`);
            """);
        Assert.Equal("", result.StandardError);
        Assert.Equal("x,3,2 2,3 2\n", result.StandardOutput);
        var invalid = await Toolchain.CompileAsync("""
            Array.from<string>([1, 2]);
            """);
        Assert.Contains(invalid.Diagnostics.Items, d => d.Message.Contains("string", StringComparison.OrdinalIgnoreCase));
    }
}
