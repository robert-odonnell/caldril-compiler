using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    // spec: CMP-HIL-014(2), CMP-HIL-014(9)
    [Fact]
    public async Task LinkedStaticLiteralsShareTheInitializedBinding()
    {
        const string library = """
            export class C {
                static readonly one = 1;
                static readonly label = "item" + C.one;
                static value = C.one;
                static read(): number { return C.value; }
            }
            """;
        await CheckLayouts(library, """
            import { C } from "Parts/lib";
            C.value += C.one;
            console.log(C.label, C.read());
            """, "item1 2\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = TypeScriptCompiler.CompileProject(new TypeScriptProject("App",
            [new("main.ts", "import { C } from 'Parts/lib'; C.one = 1;")], "main.ts", [parts]) { RuntimeLibrary = Runtime });
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, d => d.ExternalCode == "TS2540");
    }

    // spec: CMP-HIL-014(9)
    [Fact]
    public async Task LinkedStaticReceiverReadsTheSelectedClass()
    {
        const string library = """
            export class Base {
                static label = "base";
                static get nameOf(): string { return this.label; }
                static make(): Base { return new this(); }
                static touch(cb: () => void): string { const s = this.label; cb(); return s + this.label; }
            }
            """;
        await CheckLayouts(library, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override label = "child"; }
            console.log(Base.nameOf, Child.nameOf, Child.make() instanceof Child);
            console.log(Child.touch(() => { Child.label = "changed"; }));
            class Other extends Base {}
            console.log(Other.nameOf);
            console.log(Child.nameOf);
            """, "base child true\nchildchanged\nbase\nchanged\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var source in new[] {
            "class Bad extends Base { constructor(n: number) { super(); } } Bad.make();",
            "class Bad extends Base { static override label = 2; } console.log(Bad.nameOf);"
        })
        {
            var bad = TypeScriptCompiler.CompileProject(new TypeScriptProject("App",
                [new("main.ts", "import { Base } from 'Parts/lib'; " + source)], "main.ts", [parts]) { RuntimeLibrary = Runtime });
            Assert.Null(bad.Image);
        }
    }

    // spec: CMP-HIL-014(1)
    [Fact]
    public async Task DetachedReceiverIsMissingOnlyOnPlainCall()
    {
        var app = ImageOf(AtLevel(3, """
            class C { value = 4; read() { return this.value; } }
            const c = new C();
            const f = c.read;
            try { console.log(f()); } catch (e) { console.log(e instanceof TypeError); }
            console.log(c.read());
            """));
        await CheckLinkedOutput(app, "true\n4\n");
    }

    // spec: VM-LAYOUT-011(5)
    [Fact]
    public async Task LinkedReadViewsOfMappedArrays()
    {
        const string library = """
            export type Table<E> = { [K in keyof E]: E[K][] };
            export function size<E, K extends keyof E>(t: Table<E>, k: K): number { return t[k].length; }
            """;
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { size } from "Parts/lib";
            type Row = { n: number; s: string };
            const row = { n: [3], s: ["a", "b"] };
            console.log(size<Row, "n">(row, "n"), size<Row, "s">(row, "s"));
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "1 2\n");
        var bad = Project(new("App", [new("main.ts", """
            import { size } from "Parts/lib";
            console.log(size<{n:number}, "n">({ n: ["bad"] }, "n"));
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
    }

    // spec: VM-LAYOUT-011(5)
    [Fact]
    public async Task LinkedReadViewsOfClassArrays()
    {
        const string library = """
            export class Base { constructor(readonly label: string) {} }
            export class Child extends Base {}
            export function names<T extends readonly Base[]>(xs: T): string {
                return xs.map(x => x.label).join();
            }
            """;
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Child, names } from "Parts/lib";
            console.log(names([new Child("a"), new Child("b")]));
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "a,b\n");
        var bad = Project(new("App", [new("main.ts", """
            import { names } from "Parts/lib";
            console.log(names([{label:3}]));
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
    }

    // spec: CMP-HIL-017(4)
    [Fact]
    public async Task LinkedGeneratorForwardsSharedSteps()
    {
        const string library = """
            export class Bag {
                *items(): Generator<string> { yield "a"; }
                all(): string[] { return [...this.items()]; }
            }
            """;
        await CheckLayouts(library, """
            import { Bag } from "Parts/lib";
            class More extends Bag { override *items(): Generator<string> { yield "b"; yield* super.items(); } }
            console.log(new More().all().join());
            """, "b,a\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { Bag } from "Parts/lib";
            class Bad extends Bag { override *items(): Generator<number> { yield 1; } }
            console.log(new Bad().all());
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
    }

    // spec: CMP-HIL-013(2), CMP-GENERICS-015
    [Fact]
    public async Task NestedArrowCapturesOpenCallbackSignature()
    {
        const string library = """
            export class Bag<T> {
                constructor(private items: T[]) {}
                map<U>(change: (item: T) => U): U[] { return this.items.map(x => change(x)); }
            }
            """;
        await CheckLayouts(library, """
            import { Bag } from "Parts/lib";
            const nums = new Bag([1, 2]);
            console.log(nums.map(n => "n" + n).join(), new Bag(["abc"]).map(s => s.length).join());
            """, "n1,n2 3\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { Bag } from "Parts/lib";
            console.log(new Bag([1]).map((s: string) => s.length));
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
    }

    // spec: CMP-HIL-014(9), CMP-HIL-015(1)
    [Fact]
    public async Task ExportedGenericArrowKeepsOneCheckedClosure()
    {
        const string library = """
            export const has = <T, K extends keyof T>(o: T, k: K): boolean => o[k] !== null;
            """;
        await CheckLayouts(library, """
            import { has } from "Parts/lib";
            const same = has;
            console.log(same === has, same({ n: 1 }, "n"), has({ s: null }, "s"));
            """, "true true false\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { has } from "Parts/lib";
            console.log(has({ n: 1 }, "s"));
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, d => d.ExternalCode == "TS2345");
    }

    // spec: CMP-HIL-015(1)
    [Fact]
    public async Task ExportedGenericArrowWritesOnlyOneCheckedType()
    {
        const string library = """
            export const put = <T extends object, K extends keyof T>(o: T, k: K, v: T[K]): void => { o[k] = v; };
            export const read = <T extends object, K extends keyof T>(o: T, k: K): T[K] => o[k];
            """;
        await CheckLayouts(library, """
            import { put, read } from "Parts/lib";
            const p = { n: 1, s: "ok" };
            const update = put;
            update(p, "n", 8);
            console.log(read(p, "n") + 1, p.s);
            """, "9 ok\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var use in new[] {
            "const p: {readonly n: number} = {n: 1}; put(p, 'n', 2);",
            "const p: {readonly n: number} = {n: 1}; const f = put; f(p, 'n', 2);",
            "function set(k: 'n' | 's') { put({ n: 1, s: 'a' }, k, 2); } set('s');",
            "put({ n: 1 }, 'n', 'bad');"
        })
        {
            var bad = Project(new("App", [new("main.ts", "import { put } from 'Parts/lib'; " + use)], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    [Fact]
    public async Task MethodWitnessUsesTheActualParameterList()
    {
        var app = ImageOf(AtLevel(3, """
            interface Logger { log(s: string): string }
            const unrelated = { x: 5, get() { return this.x; } };
            const pack = (...xs: [string, number | undefined]): string => xs.join();
            const a: Logger = { log: (s: string, n?: number) => s + (n ?? 4) };
            const b: Logger = { log: (s: string, ...r: number[]) => s + r.length };
            console.log(a.log("a"), b.log("b"), unrelated.get(), pack("c", 3));
            """));
        await CheckLinkedOutput(app, "a4 b0 5 c,3\n");
        var extra = AtLevel(3, "[1, 2].forEach((...a: [number]) => { console.log(a.length); });");
        Assert.Null(extra.Image);
    }

    // spec: CMP-HIL-005(2,6)
    [Fact]
    public async Task FreshArrayLengthStartsAfterItsElements()
    {
        var app = ImageOf(AtLevel(4, """
            function shorten(a: number[]): number { return a.pop() ?? 0; }
            const other = [3];
            const fresh = [shorten(other)];
            console.log(fresh[0], other.length);
            """));
        await CheckLinkedOutput(app, "3 0\n");
        var bad = AtLevel(4, """
            function shorten(a: number[]) { a.pop(); }
            const fresh = [3];
            const alias = fresh;
            shorten(alias);
            console.log(fresh[0] + 1);
            """);
        Assert.Null(bad.Image);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("indexed read"));
    }

    // spec: CMP-HIL-017(1), CMP-HIL-017(4)
    [Fact]
    public async Task LinkedIterableOpensAndClosesTheClientsSource()
    {
        const string library = """
            export function first(xs: Iterable<number>): number {
                for (const n of xs) return n;
                return 0;
            }
            """;
        await CheckLayouts(library, """
            import { first } from "Parts/lib";
            const other = Symbol("Symbol.iterator");
            class Source {
                n = 3;
                *[Symbol.iterator](): Generator<number> {
                    try { yield ++this.n; } finally { console.log("close"); }
                }
                *[other](): Generator<number> { yield 99; }
            }
            const source = new Source();
            console.log(first([2, 3]), first(source), first(source), first(new Set([9])));
            """, "close\nclose\n2 4 5 9\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var source in new[] { "['bad']", "{}", "{ *[Symbol('Symbol.iterator')]() { yield 1; } }", "{ [Symbol.iterator]() { return {next: 3}; } }" })
        {
            var bad = Project(new("App", [new("main.ts", "import { first } from 'Parts/lib'; console.log(first(" +
                source + "));")], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: CMP-HIL-017(1)
    [Fact]
    public async Task LinkedLoopOpensEachArrayWithItsOwnElementSlots()
    {
        const string library = """
            export function names<T extends readonly { readonly name: string }[]>(xs: T): string {
                return xs.map(x => x.name).join();
            }
            export function sum<T extends readonly { a: number }[]>(xs: T): number {
                let n = 0; for (const x of xs) n += x.a; return n;
            }
            export function count<T extends readonly (number | string)[]>(xs: T): number {
                let n = 0; for (const x of xs) n += typeof x === "number" ? 10 : 1; return n;
            }
            """;
        await CheckLayouts(library, """
            import { count, sum, names } from "Parts/lib";
            class Point { a = 4; b = 3; name = "pt"; }
            console.log(names([new Point()]));
            console.log(sum([new Point()]), sum([{a: 1, more: "x"}, {a: 2, more: "y"}]));
            console.log(count([1,2]), count(["a"]), count(["a", 1]));
            """, "pt\n4 3\n20 1 11\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { count } from "Parts/lib";
            console.log(count([false]));
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
        var badRecord = Project(new("App", [new("main.ts", """
            import { sum } from "Parts/lib";
            console.log(sum([{ a: "wrong" }]));
            """)], "main.ts", [parts]));
        Assert.Null(badRecord.Image);
    }

    // spec: CMP-HIL-017(4), CMP-HIL-017(1), VM-LAYOUT-011(5)
    [Fact]
    public async Task LinkedIteratorRecognizesAnExternalGeneratorAndKeepsTheResultArray()
    {
        const string library = """
            export function take(xs: Iterable<string>): string[] {
                const it = xs[Symbol.iterator]();
                const r = it.next();
                it.return?.();
                return r.done === true ? [] : [r.value];
            }
            """;
        await CheckLayouts(library, """
            import { take } from "Parts/lib";
            function list<T>(x: T): T[] { return [x]; }
            function* values(): Generator<string> {
                try { yield "a"; yield "b"; } finally { console.log("closed"); }
            }
            console.log(list("local").join(), take(values()).join(), take(["c"]).join());
            """, "closed\nlocal a c\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { take } from "Parts/lib";
            take(["ok"]).push(42);
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
    }

    // spec: CMP-HIL-017(4), CMP-HIL-017(1)
    [Fact]
    public async Task LinkedIteratorStoredByAGenericClassKeepsItsPosition()
    {
        const string library = """
            export class Reader<T> {
                constructor(private readonly cursor: Iterator<T>) {}
                take(): T | undefined {
                    const r = this.cursor.next();
                    return r.done === true ? undefined : r.value;
                }
            }
            export function reader<T>(xs: Iterable<T>): Reader<T> {
                return new Reader(xs[Symbol.iterator]());
            }
            """;
        await CheckLayouts(library, """
            import { reader } from "Parts/lib";
            const r = reader([1, 2]);
            console.log(r.take(), r.take(), r.take());
            """, "1 2 undefined\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { Reader } from "Parts/lib";
            new Reader<number>(["bad"].values());
            """)], "main.ts", [parts]));
        Assert.Null(bad.Image);
    }

    // spec: CMP-HIL-012(11)
    [Fact]
    public async Task LinkedFunctionValueUsesOneFieldForAllItsOverloads()
    {
        const string library = """
            export function f(n: number): number;
            export function f(s: string, i?: number): string;
            export function f(x: number | string, i = 2): number | string {
                return typeof x === "number" ? x + i : x + i;
            }
            export class A { static inc(x: number): number { return x + 1; } }
            export const saved: (x: number) => number = f;
            """;
        const string consumer = """
            import { f, A, saved } from "Parts/lib";
            import * as p from "Parts/lib";
            const a: (n: number) => number = f;
            const b = f;
            const seen = new Set([a]);
            const inc = A.inc;
            console.log(a === saved, b === p.f, seen.has(p.f), inc === A.inc);
            console.log(a(1), b("s"), ["a","b"].map(f).join(), inc(5));
            """;
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var source = new TypeScriptProject("App", [new("main.ts", consumer)], "main.ts", [parts]) { RuntimeLibrary = Runtime };
        foreach (var level in new[] { 2, 3, 4 })
        {
            var app = ImageOf(TypeScriptCompiler.CompileHil(source, level, HilTests.Library.Value, TestContext.Current.CancellationToken));
            await CheckLinkedOutput(app, "true true true true\n3 s2 a0,b1 6\n");
        }
        foreach (var value in new[] { "const g: (x: number) => string = f;", "const g = f; g(false);",
            "const g: (x: string) => number = A.inc;" })
        {
            var bad = Project(new("App", [new("main.ts", "import { f, A } from 'Parts/lib'; " + value)], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: VM-VER-017(3), CMP-HIL-012(11)
    [Fact]
    public async Task LinkedFunctionValuePreservesDefaultsAndThrowingResults()
    {
        const string library = """
            export function scale(n: number, factor = 2): number { return n * factor; }
            export function fail(message: string): never { throw new Error(message); }
            """;
        await CheckLayouts(library, """
            import { scale, fail } from "Parts/lib";
            const f: (x: number) => number = scale;
            const g: (s: string) => boolean = fail;
            console.log(f === scale, f(4), scale(4, 3), g === fail);
            try { console.log(g("unreachable")); } catch (e) { if (e instanceof Error) console.log(e.message); }
            """, "true 8 12 true\nunreachable\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "const g: () => boolean = fail;", "const f: (n: string) => number = scale;" })
        {
            var bad = Project(new("App", [new("main.ts", "import { fail, scale } from 'Parts/lib'; " + value)], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: CMP-HIL-012(11)
    [Fact]
    public async Task LinkedFunctionValueReusesThePublishedGenericTable()
    {
        const string library = """
            export function id<T>(x: T): T { return x; }
            export function opt<T>(x: T): (T | undefined)[] { return [x, undefined]; }
            export function other<T>(x: T): T { return x; }
            export function* each<T>(xs: T[]): Generator<T> { for (const x of xs) yield x; }
            """;
        await CheckLayouts(library, """
            import { id, opt, other, each } from "Parts/lib";
            import * as lib from "Parts/lib";
            const n: (x: number) => number = id;
            const o = opt;
            const f = each;
            console.log(n === id, n === lib.id, n === other, n(4), id("word"));
            console.log(o === opt, o(1).length, o("s").at(0), [...f([1,2])].join(), [...f(["a"])].join());
            """, "true true false 4 word\ntrue 2 s 1,2 a\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "const f: (n: number) => string = id;",
            "const f = opt; f(2).push('bad');", "const f = each; console.log(f(true));" })
        {
            var bad = Project(new("App", [new("main.ts", "import { id, opt, each } from 'Parts/lib'; " + value)], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: CMP-HIL-012(11)
    [Fact]
    public async Task LinkedFunctionValueHasOneIdentityAcrossThreeModules()
    {
        const string library = """
            export function id<T>(x: T): T { return x; }
            export function is(f: (x: number) => number): boolean { return f === id; }
            """;
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        const string client = """
            import { id } from "Parts/lib";
            export const saved: (x: number) => number = id;
            """;
        var middle = LibraryOf(Project(new("Client", [new("save.ts", client)], null, [parts])));
        const string source = """
            import { id, is } from "Parts/lib";
            import { saved } from "Client/save";
            const f: (x: number) => number = id;
            console.log(is(saved), is(f), id === saved, f === saved, saved(3), f(4));
            """;
        var app = ImageOf(Project(new("App", [new("main.ts", source)], "main.ts", [middle, parts])));
        await CheckLinkedOutput(app, "true true true true 3 4\n");
        var bad = Project(new("App", [new("main.ts", "import { saved } from 'Client/save'; saved('bad');")],
            "main.ts", [middle, parts]));
        Assert.Null(bad.Image);
    }

    [Fact]
    public async Task LinkedTupleSlotsAreChosenAfterSubstitution()
    {
        const string library = """
            export function pair<A, B>(a: A, b: B): [A, B] { return [a, b]; }
            export function at<T>(x: T): [number, T] { return [1, x]; }
            """;
        await CheckLayouts(library, """
            import { pair, at } from "Parts/lib";
            const mixed = pair(2, "abc");
            const same = pair(2, 3);
            const optional = pair<string | undefined, number>(undefined, 4);
            console.log(mixed[0] + 1, mixed[1].length, same[0] + same[1], at("a")[1], optional[0], optional[1]);
            """, "3 3 5 a undefined 4\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "const p = pair(2, 'abc'); p[0] = 'bad';", "const s: string = at(2)[1];" })
        {
            var bad = Project(new("App", [new("main.ts", "import { pair, at } from 'Parts/lib'; " + value)], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: VM-LAYOUT-011(5), CMP-HIL-005(3)
    [Fact]
    public async Task LinkedTupleSlotsAndConstrainedCopiesKeepTheirElementTypes()
    {
        const string library = """
            export function copy<T extends readonly (string | number)[]>(xs: T): T[number][] { return [...xs]; }
            export function words<K extends string>(xs: K[]): number { return new Set(xs).size; }
            export function functions<K extends () => void>(xs: K[]): number { return new Set(xs).size; }
            """;
        await CheckLayouts(library, """
            import { copy, words, functions } from "Parts/lib";
            const ns = [1, 2];
            const out = copy(ns);
            out.push(9);
            const f = (): void => {};
            console.log(ns.join(), out.join(), copy(["s"]).at(0), words(["a", "a", "b"]), functions([f, f]));
            """, "1,2 1,2,9 s 2 1\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "copy([1]).push('bad');", "words([1]);", "functions([(x: number) => x]);" })
        {
            var bad = Project(new("App", [new("main.ts", "import { copy, words, functions } from 'Parts/lib'; " + value)],
                "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: CMP-HIL-017(4)
    [Fact]
    public async Task LinkedTupleSlotsKeepTheRowInANestedLoop()
    {
        const string library = """
            export function* flatten<T extends readonly unknown[]>(rows: readonly T[]): Generator<T[number]> {
                for (const row of rows) for (const item of row) yield item;
            }
            """;
        await CheckLayouts(library, """
            import { flatten } from "Parts/lib";
            console.log([...flatten([[1, 2], [3]])].map(n => n + 1).join(), [...flatten([["abc"]])].map(s => s.length).join());
            """, "2,3,4 3\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "flatten([1]);", "const s: string[] = [...flatten([[1]])];" })
        {
            var bad = Project(new("App", [new("main.ts", "import { flatten } from 'Parts/lib'; " + value)], "main.ts", [parts]));
            Assert.Null(bad.Image);
        }
    }

    // spec: CMP-HIL-005(5)
    [Fact]
    public async Task LinkedTupleSlotsPreserveTheBoundArrayAndCheckAbsence()
    {
        var parts = LibraryOf(AtLevel(3, """
            type Row = readonly (string | number)[];
            export function choose<T extends Row>(first: boolean, a: T, b: T): T { return first && a.length > 0 ? a : b; }
            export function describe<T extends number | string>(x: T): string { return `item ${x}`; }
            export function* checked<T extends readonly unknown[]>(xs: T): Generator<T[number]> { yield xs[0]!; }
            """, true));
        var app = ImageOf(AtLevel(3, """
            import { choose, describe, checked } from "Parts/file";
            const a = [1]; const b = [2];
            console.log(choose(false, a, b) === b, choose(true, a, b) === a, describe("s"), describe(3));
            console.log([...checked([7])].join());
            """, false, parts));
        await CheckLinkedOutput(app, "true true item s item 3\n7\n");
        var bad = ImageOf(AtLevel(3, """
            import { checked } from "Parts/file";
            console.log([...checked([undefined])].length);
            """, false, parts));
        await CheckLinkedOutput(bad, "", expectedTrap: "TypeMismatch");
        Assert.Null(AtLevel(3, "export function describe<T>(x: T): string { return `item ${x}`; }", true).Image);
        Assert.Null(AtLevel(3, "import { choose } from 'Parts/file'; choose(true, [1], [false]);", false, parts).Image);
    }

    // spec: VM-GEN-010(9), CMP-HIL-014(8)
    [Fact]
    public async Task LinkedInheritanceKeepsTheBaseTemplateSlots()
    {
        const string library = """
            export class Base<T> {
                get size(): number { return 1; }
                set size(n: number) { console.log(n); }
                take(x: T): T { return x; }
            }
            export class Derived extends Base<number> { own(): string { return "own"; } }
            """;
        await CheckLayouts(library, """
            import { Derived } from "Parts/lib";
            const d = new Derived();
            const { size } = d;
            d.size = 3;
            console.log(size, d.take(2), d.own());
            """, "3\n1 2 own\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "new Derived().size = 'wrong';", "new Derived().take('wrong');" })
            Assert.Null(Project(new("App", [new("main.ts", "import { Derived } from 'Parts/lib'; " + value)], "main.ts", [parts])).Image);
    }

    [Fact]
    public async Task LinkedInheritanceUsesTheProvidersBoundMethod()
    {
        const string library = """
            export class Base {
                n = 4;
                same<T>(x: T): T { return x; }
                total<T>(xs: T[]): number { return xs.length + this.value(); }
                value(): number { return this.n; }
            }
            """;
        await CheckLayouts(library, """
            import { Base } from "Parts/lib";
            class Child extends Base { override value(): number { return 7; } }
            const c = new Child();
            const b: Base = c;
            console.log(c.same(2), b.same("word"), c.total([1, 2]), b.total(["s"]), c instanceof Base);
            """, "2 word 9 8 true\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "const n: number = new Child().same('s');", "new Child().total(2);",
            "class Bad extends Base { override same<T>(x: T): boolean { return false; } }" })
            Assert.Null(Project(new("App", [new("main.ts", "import { Base } from 'Parts/lib'; class Child extends Base {} " + value)],
                "main.ts", [parts])).Image);
    }

    // spec: VM-GEN-010(9), CMP-HIL-014(6)
    [Fact]
    public async Task LinkedInheritanceInstantiatesTheConstructorAtTheBase()
    {
        const string library = """
            export class Base<T> { constructor(readonly item: T) {} get(): T { return this.item; } }
            export class Text extends Base<string> {}
            export class Count extends Base<number> { constructor(n: number) { super(n + 1); } }
            """;
        await CheckLayouts(library, """
            import { Text, Count } from "Parts/lib";
            console.log(new Text("abc").get().length, new Count(6).get());
            """, "3 7\n");
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        foreach (var value in new[] { "new Text(1);", "new Text();", "new Count('bad');" })
            Assert.Null(Project(new("App", [new("main.ts", "import { Text, Count } from 'Parts/lib'; " + value)], "main.ts", [parts])).Image);
    }

    // spec: VM-VER-017(3), CMP-HIL-012(4), CMP-HIL-005(3)
    [Fact]
    public async Task LinkedInheritanceConvertsAtTheVirtualSlot()
    {
        var parts = LibraryOf(AtLevel(3, """
            export class A { n = 1; }
            export class B extends A { extra = 2; }
            export class Base {
                make(): A { return new A(); }
                use(b: B): number { return b.extra; }
                run(): number { return this.use(new B()) + this.make().n; }
            }
            """, true));
        var app = ImageOf(AtLevel(3, """
            import { A, B, Base } from "Parts/file";
            class Mid extends Base {
                override make(): B { return new B(); }
                override use(a: A): number { return a.n + 3; }
            }
            class Last extends Mid { override use(a: A): number { return super.use(a) + 2; } }
            const v = new Last(), b: Base = v, m: Mid = v;
            console.log(b.run(), v.use(new A()), m.make().extra, (b.make() as B).extra);
            """, false, parts));
        await CheckLinkedOutput(app, "7 6 2 2\n");
        var bad = ImageOf(AtLevel(3, """
            import { B, Base } from "Parts/file";
            console.log((new Base().make() as B).extra);
            """, false, parts));
        await CheckLinkedOutput(bad, "", expectedTrap: "TypeMismatch");
        var narrowed = AtLevel(3, """
            import { B, Base } from "Parts/file";
            class Extra extends B { n2 = 7; }
            class Narrow extends Base { override use(b: Extra): number { return b.n2; } }
            console.log(new Narrow().run());
            """, false, parts);
        await CheckLinkedOutput(ImageOf(narrowed), "", expectedTrap: "TypeMismatch");
        foreach (var invalid in new[] { "override make(): number { return 1; }", "override use(a: string): number { return 1; }" })
            Assert.Null(AtLevel(3, "import { Base } from 'Parts/file'; class Bad extends Base { " + invalid + " }", false, parts).Image);
    }

    // spec: CMP-HIL-011(2)
    [Fact]
    public async Task LinkedInheritanceReadsTheOriginalRecord()
    {
        var parts = LibraryOf(AtLevel(3, """
            export interface Entry { readonly n: number; readonly name: string }
            class Row implements Entry { constructor(readonly n: number, readonly name: string) {} }
            export class Base {
                use(a: Entry, b?: Entry): string { return a.name; }
                run(): string { return this.use(new Row(1, "A"), new Row(2, "B")) + this.use({ n: 3, name: "C" }); }
            }
            """, true));
        var app = ImageOf(AtLevel(3, """
            import { Base } from "Parts/file";
            class Sub extends Base {
                override use(a: { readonly name: string }, b?: { readonly n: number }): string {
                    const get = () => a.name;
                    return get() + ("name" in a) + (b === undefined ? "-" : b.n);
                }
            }
            console.log(new Sub().run());
            """, false, parts));
        await CheckLinkedOutput(app, "Atrue2Ctrue-\n");
        var escape = ImageOf(AtLevel(3, """
            import { Base } from "Parts/file";
            function save(a: { readonly name: string }): string { return a.name; }
            class Sub extends Base {
                override use(a: { readonly name: string }, b?: { readonly n: number }): string { return save(a); }
            }
            console.log(new Sub().run());
            """, false, parts));
        await CheckLinkedOutput(escape, "AC\n");
    }

    [Fact]
    public async Task LinkedInheritancePublishesMappedConstructorInputs()
    {
        var parts = LibraryOf(AtLevel(4, """
            type Fields<T> = { readonly [K in keyof T]: T[K] };
            export class Box<T> {
                constructor(private fields: Fields<T>) {}
                read<K extends keyof T>(k: K): Fields<T>[K] { return this.fields[k]; }
            }
            """, true));
        const string source = """
            import { Box } from "Parts/file";
            interface Item { label: string; count: number }
            class Cart extends Box<Item> {
                item(): string { return super.read("label") + this.read("count"); }
            }
            """;
        var app = ImageOf(AtLevel(4, source + """

            console.log(new Cart({ label: "a", count: 3 }).item(), new Box<{ count: string }>({ count: "bc" }).read("count").length);
            """, false, parts));
        await CheckLinkedOutput(app, "a3 2\n");
        foreach (var invalid in new[] { "new Cart({ label: 'a', count: 'b' });", "new Cart({ label: 'a', count: 1 }).read('absent');" })
            Assert.Null(AtLevel(4, source + "\n" + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-012(4), VM-LAYOUT-011(5)
    [Fact]
    public async Task LinkedInheritancePreservesBothVectorsOnSuperAndOnResults()
    {
        var parts = LibraryOf(AtLevel(4, """
            export interface Pair<K, V> { left: K; right: V[] }
            export class Base<K> {
                constructor(readonly key: K) {}
                make<T>(value: T): Pair<K, T> { return { left: this.key, right: [value] }; }
                use<T>(key: K, value: T): T { return value; }
            }
            export class Sub<K> extends Base<K> {
                override make<T>(value: T): Pair<K, T> { return { left: this.key, right: [value, value] }; }
                override use<T>(key: K, value: T): T { return super.use(key, value); }
            }
            export class Text extends Base<string> {}
            export function text(): Base<string> { return new Text("t"); }
            """, true));
        const string source = """
            import { Base, Sub, text } from "Parts/file";
            const b: Base<number> = new Sub(4);
            """;
        var app = ImageOf(AtLevel(4, source + """

            const p = b.make("a");
            console.log(p.left + 1, p.right.join(), b.use(1, "ok"), text().make(true).left.length);
            """, false, parts));
        await CheckLinkedOutput(app, "5 a,a ok 1\n");
        foreach (var invalid in new[] { "b.use('x', 1);", "const bad: string = b.make(1).left;", "b.make(1).right.push(false);" })
            Assert.Null(AtLevel(4, source + "\n" + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-020(1)
    [Fact]
    public async Task LinkedInheritancePreservesThisAndTheVoidTaskSlot()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Parent {
                s = "";
                private async update(): Promise<void> {}
                add(t: string): this { this.s += t; return this; }
            }
            """, true));
        var app = ImageOf(AtLevel(4, """
            import { Parent } from "Parts/file";
            class Child<V> extends Parent {
                value: V | null = null;
                override add(t: string): this { return super.add(t + "!"); }
            }
            const c = new Child<number>();
            const p: Parent = c;
            console.log(p.add("a").add("b") === c, c.s, c.add("c").value);
            """, false, parts));
        await CheckLinkedOutput(app, "true a!b! null\n");
        foreach (var invalid in new[] { "new Parent().update();", "class Bad extends Parent { override add(t: string): this { return new Parent(); } }" })
            Assert.Null(AtLevel(4, "import { Parent } from 'Parts/file'; " + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-005(3)
    [Fact]
    public async Task LinkedInheritanceReadsGenericDiscriminantsWithoutChangingTheReceiver()
    {
        var parts = LibraryOf(AtLevel(4, """
            type Answer<T> = { readonly ok: true; readonly value: T } | { readonly ok: false; readonly error: string };
            export abstract class Source<T> { abstract read(ready: boolean): Answer<T>; }
            class Single<T> extends Source<T> {
                constructor(private item: T) { super(); }
                read(ready: boolean): Answer<T> { return ready ? { ok: true, value: this.item } : { ok: false, error: "empty" }; }
            }
            export function make<T>(item: T): Source<T> { return new Single(item); }
            """, true));
        const string source = """
            import { make } from "Parts/file";
            const s = make("abc"), yes = s.read(true), no = s.read(false);
            """;
        var app = ImageOf(AtLevel(4, source + """

            console.log(yes.ok ? yes.value.length : yes.error, no.ok ? no.value : no.error);
            """, false, parts));
        await CheckLinkedOutput(app, "3 empty\n");
        foreach (var invalid in new[] { "console.log(no.value);", "if (yes.ok) { const n: number = yes.value; }" })
            Assert.Null(AtLevel(4, source + "\n" + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-012(11), CMP-HIL-014(10)
    [Fact]
    public async Task LinkedValuesKeepStaticMethodAndClassIdentity()
    {
        var parts = LibraryOf(AtLevel(3, """
            export class Counter {
                static n = 2;
                static add(a: number, b = 1): number { return a + b; }
            }
            """, true));
        const string source = """
            import { Counter } from "Parts/file";
            const cs: (typeof Counter)[] = [Counter];
            const { add } = Counter;
            """;
        var app = ImageOf(AtLevel(3, source + """

            console.log(cs[0] === Counter, cs[0].n, add(4), add(1, 2), add === Counter.add);
            """, false, parts));
        await CheckLinkedOutput(app, "true 2 5 3 true\n");
        foreach (var invalid in new[] { "add(1, 'a');", "cs[0].n = false;", "Counter();" })
            Assert.Null(AtLevel(3, source + "\n" + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-014(10)
    [Fact]
    public async Task LinkedValuesUseTheSelectedConstructorAtEachUse()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Item {
                readonly kind: string;
                constructor();
                constructor(n: number);
                constructor(s: string);
                constructor(value?: string | number) { this.kind = typeof value; }
            }
            """, true));
        const string source = """
            import { Item } from "Parts/file";
            const empty: new () => Item = Item;
            const create: new (n: number) => Item = Item;
            """;
        var app = ImageOf(AtLevel(4, source + """

            const all: (new (n: number) => Item)[] = [Item];
            for (const c of all) console.log(c === create, new c(5).kind, new empty().kind, new c(1) instanceof c);
            """, false, parts));
        await CheckLinkedOutput(app, "true number undefined true\n");
        foreach (var invalid in new[] { "new create('bad');", "new create();", "new empty(3);", "create(3);" })
            Assert.Null(AtLevel(4, source + "\n" + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-015(8)
    [Fact]
    public async Task LinkedValuesCopyOwnFields()
    {
        var parts = LibraryOf(AtLevel(3, """
            export class Item { n = 1; }
            class Extra extends Item { other = "hidden"; }
            export function widened(): Item { return new Extra(); }
            """, true));
        const string source = """
            import { Item, widened } from "Parts/file";
            const item = new Item();
            const copy = { ...item, extra: 3 };
            """;
        var app = ImageOf(AtLevel(3, source + """

            copy.n += 1;
            console.log(copy.n, item.n, copy.extra);
            """, false, parts));
        await CheckLinkedOutput(app, "2 1 3\n");
        Assert.Null(AtLevel(3, source + "\ncopy.n = 'bad';", false, parts).Image);
        var wider = ImageOf(AtLevel(3, source + "\nconsole.log({ ...widened() }.n);", false, parts));
        await CheckLinkedOutput(wider, "1\n");
    }

    // spec: CMP-HIL-017(4)
    [Fact]
    public async Task LinkedValuesDistinguishCollectionAndGeneratorMethods()
    {
        const string source = """
            const a = [1].values(), b = new Set([1]).values();
            """;
        var app = ImageOf(AtLevel(4, source + """

            console.log(a.return?.(undefined), b.throw?.("unused"));
            """, false));
        await CheckLinkedOutput(app, "undefined undefined\n");
        Assert.Null(AtLevel(4, source + "\na.return(undefined);", false).Image);
    }

    // spec: CMP-HIL-014(10), VM-LAYOUT-008(4)
    [Fact]
    public async Task LinkedValuesConstructThroughPublishedAliasesAndTestGenericDefinitions()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Item { constructor(readonly n: number) {} }
            export class Box<T> { constructor(readonly value: T) {} }
            """, true));
        const string source = """
            import { Item, Box } from "Parts/file";
            const k: new (n: number) => Item = Item;
            function boxed(v: unknown): boolean { return v instanceof Box; }
            """;
        var app = ImageOf(AtLevel(4, source + """

            const v = new k(1);
            console.log(v.n, v instanceof k, Item === k, new Box(1) instanceof k);
            console.log(boxed(new Box(1)), boxed(new Box("s")), boxed(v));
            """, false, parts));
        await CheckLinkedOutput(app, "1 true true false\ntrue true false\n");
        foreach (var invalid in new[] { "new k('bad');", "new k();", "const bad: new (s: string) => Item = Item;" })
            Assert.Null(AtLevel(4, source + "\n" + invalid, false, parts).Image);
    }

    // spec: CMP-HIL-014(10)
    [Fact]
    public async Task LinkedValuesOverloadsShareOneClassAcrossSignatures()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Item {
                readonly kind: string;
                constructor(n: number);
                constructor(s: string);
                constructor(x: number | string) { this.kind = typeof x; }
            }
            """, true));
        const string source = """
            import { Item } from "Parts/file";
            const a: new (n: number) => Item = Item, b: new (s: string) => Item = Item;
            """;
        var app = ImageOf(AtLevel(4, source + """

            const same: unknown = a;
            console.log(same === b, new a(1).kind, new b("s").kind);
            """, false, parts));
        await CheckLinkedOutput(app, "true number string\n");
        Assert.Null(AtLevel(4, source + "\nconst bad: new (b: boolean) => Item = Item;", false, parts).Image);
    }

    // spec: CMP-HIL-015(8), CMP-HIL-005(3)
    [Fact]
    public async Task LinkedValuesCopyGenericFieldsAndGuardDestinationOnlyMembers()
    {
        var parts = LibraryOf(AtLevel(3, """
            export class Point { x = 1; }
            class Extra extends Point { y = "not a number"; }
            export class Pair<T> { constructor(readonly a: T, readonly b: T) {} }
            export function wider(): Point { return new Extra(); }
            """, true));
        const string source = """
            import { Pair, Point, wider } from "Parts/file";
            const pair = { ...new Pair(2, 3) };
            function read(p: Point | null) { return { x: 0, ...p }; }
            """;
        var app = ImageOf(AtLevel(3, source + """

            console.log(pair.a + pair.b, read(null).x, read(new Point()).x);
            """, false, parts));
        await CheckLinkedOutput(app, "5 0 1\n");
        Assert.Null(AtLevel(3, source + "\npair.a = 'bad';", false, parts).Image);
        var bad = ImageOf(AtLevel(3, source + """

            function copy(p: Point): { x: number; y?: number } { return { ...p }; }
            const y = copy(wider()).y;
            if (y !== undefined) console.log(y + 1);
            """, false, parts));
        await CheckLinkedOutput(bad, "", expectedTrap: "expected Number");
    }

    // spec: CMP-HIL-014(5), CMP-HIL-014(9)
    [Fact]
    public async Task LinkedStaticUsesTheStoredSubclassAsItsReceiver()
    {
        var parts = LibraryOf(AtLevel(4, """
            export class Base {
                constructor(readonly n: number) {}
                static make(n: number): Base { return new this(n); }
            }
            """, true));
        const string source = """
            import { Base } from "Parts/file";
            class Small extends Base {}
            class Large extends Base { constructor(n: number) { super(n + 10); } }
            let current = Small;
            const o = { ctor: Large };
            """;
        var app = ImageOf(AtLevel(4, source + """

            console.log(current.make(2) instanceof Small, o.ctor.make(3).n);
            let parent = Base;
            console.log(parent.make(4) instanceof Small, parent.make(4).n);
            let selected: typeof Base = Small;
            const a = selected.make(4);
            selected = Large;
            const b = selected.make(3);
            console.log(a instanceof Small, a.n, b instanceof Large, b.n);
            """, false, parts));
        await CheckLinkedOutput(app, "true 13\nfalse 4\ntrue 4 true 13\n");
        foreach (var invalid in new[] { "current.make('bad');", "current = class {};", "o.ctor.make();",
            "class One extends Base { constructor(n: 1) { super(n); } } let wrong: typeof Base = One; wrong.make(4);",
            "current = Base;" })
            Assert.Null(AtLevel(4, source + "\n" + invalid, false, parts).Image);
    }
}
