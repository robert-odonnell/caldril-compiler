using Caldril.TypeScript.Frontend;

namespace Caldril.Hil.Tests;

public sealed partial class VmTests
{
    private const string KeyedLibrary = """
        export function set<T, K extends keyof T>(o: T, k: K, v: T[K]): void { o[k] = v; }
        export function get<T, K extends keyof T>(o: T, k: K): T[K] { return o[k]; }
        """;

    // spec: CMP-HIL-006(15), CMP-HIL-007(5)
    [Fact]
    public async Task PublishedKeyedStore()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", KeyedLibrary)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { set, get } from "Parts/lib";
            const r = { n: 1, s: "q" };
            set(r, "n", 5);
            console.log(r.n, get(r, "s"));
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "5 q\n");
    }

    // spec: CMP-HIL-006(15)
    [Theory]
    [InlineData("const r: { readonly n: number } = { n: 1 }; set(r, 'n', 5);", "keyed-write")]
    [InlineData("function pick(): 'n' | 's' { return 's'; } set({ n: 1, s: 'q' }, pick(), 5);", "keyed-write")]
    [InlineData("set({ n: 1, s: 'q' }, 'n', 'wrong');", null)]
    public void PublishedKeyedStoreRefusesUnsafeCall(string call, string? rule)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", KeyedLibrary)], null, [])));
        var app = Project(new("App", [new("main.ts", "import { set } from 'Parts/lib'; " + call)], "main.ts", [parts]));
        Assert.False(app.Succeeded);
        if (rule != null) Assert.Contains(app.Diagnostics.Items, d => d.Rule == rule);
        else Assert.Contains(app.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal));
    }

    private const string MappedLibrary = """
        export type Table<T> = { [P in keyof T]: T[P] };
        export function put<T, K extends keyof T>(o: Table<T>, k: K, v: Table<T>[K]): void { o[k] = v; }
        """;

    // spec: CMP-HIL-006(15), CMP-HIL-007(5)
    [Fact]
    public async Task PublishedMappedStore()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", MappedLibrary)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { put } from "Parts/lib";
            const r = { n: 1, s: "q" };
            put(r, "n", 5);
            put(r, "s", "ok");
            console.log(r.n, r.s);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "5 ok\n");
    }

    // spec: CMP-HIL-006(15)
    [Theory]
    [InlineData("const r: { readonly n: number } = { n: 1 }; put(r, 'n', 5);")]
    [InlineData("function pick(): 'n' | 's' { return 's'; } put({ n: 1, s: 'q' }, pick(), 5);")]
    public void PublishedMappedStoreRefusesUnsafeCall(string call)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", MappedLibrary)], null, [])));
        var app = Project(new("App", [new("main.ts", "import { put } from 'Parts/lib'; " + call)], "main.ts", [parts]));
        Assert.False(app.Succeeded);
        Assert.Contains(app.Diagnostics.Items, d => d.Rule == "keyed-write");
    }

    // spec: CMP-HIL-006(15), CMP-HIL-015(1)
    [Fact]
    public async Task PublishedMappedMethodStore()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export type Table<T> = { [P in keyof T]: T[P] };
            export class Form<T> {
                constructor(private row: Table<T>) {}
                set<K extends keyof T>(k: K, v: Table<T>[K]): void { this.row[k] = v; }
            }
            """)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Form } from "Parts/lib";
            const row = { n: 1, s: "q" };
            new Form<{ n: number, s: string }>(row).set("n", 7);
            console.log(row.n, row.s);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "7 q\n");
        var bad = Project(new("App", [new("main.ts", """
            import { Form } from "Parts/lib";
            new Form<{ readonly n: number }>({ n: 1 }).set("n", 7);
            """)], "main.ts", [parts]));
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics.Items, d => d.Rule == "keyed-write");
    }

    // spec: CMP-HIL-006(15). The object a class holds can be the caller's own wherever a T fits its
    // type, whatever the library names that type. One with members of its own is never a T.
    [Fact]
    public void AHeldObjectIsTheCallersWhereverOneFits()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            type Open<T> = { [P in keyof T]: T[P] | null };
            type Heard<T> = { [P in keyof T]?: ((v: T[P]) => void)[] };
            export class Form<T> {
                constructor(private row: Open<T>) {}
                clear<K extends keyof T>(k: K): void { this.row[k] = null; }
            }
            export class Emitter<T> {
                private heard: Heard<T> = {};
                on<K extends keyof T>(k: K, f: (v: T[K]) => void): void { (this.heard[k] ??= []).push(f); }
            }
            """)], null, [])));
        TypeScriptCompilation App(string text) => Project(new("App", [new("main.ts",
            "import { Emitter, Form } from 'Parts/lib';\n" + text)], "main.ts", [parts]));
        Assert.Contains(App("new Form<{ readonly n: number }>({ n: 1 }).clear('n');").Diagnostics.Items, d => d.Rule == "keyed-write");
        ImageOf(App("new Emitter<{ readonly n: number; s: string }>().on('n', v => console.log(v + 1));"));
    }

    // spec: CMP-HIL-006(15). The object written to is no argument of the call: a class holds it,
    // or a function that made the setter. The same program is refused with and without a link.
    private const string HeldLibrary = """
        export class Form<T> {
            private cache: Record<string, unknown> = {};
            constructor(private row: T) {}
            set<K extends keyof T>(k: K, v: T[K]): void { this.row[k] = v; }
            pass<K extends keyof T>(k: K, v: T[K]): void { store(this.row, k, v); }
            remember<K extends keyof T & string>(k: K, v: T[K]): void { this.cache[k] = v; }
            get<K extends keyof T>(k: K): T[K] { return this.row[k]; }
        }
        function store<T, K extends keyof T>(o: T, k: K, v: T[K]): void { o[k] = v; }
        export class Kept<T> extends Form<T> {}
        export function through<T, K extends keyof T>(form: Form<T>, k: K, v: T[K]): void { form.set(k, v); }
        export interface Access<T> { set<K extends keyof T>(k: K, v: T[K]): void; get<K extends keyof T>(k: K): T[K] }
        export function access<T>(o: T): Access<T> { return { set(k, v) { o[k] = v; }, get(k) { return o[k]; } }; }
        export function wrapped<T>(o: T): Access<T> { return access(o); }
        export function reader<T>(o: T): { get<K extends keyof T>(k: K): T[K] } { return { get(k) { return o[k]; } }; }
        export function each<T, K extends keyof T>(o: T, k: K, values: T[K][]): void { values.forEach(v => { o[k] = v; }); }
        """;

    private const string HeldNames = "import { Form, Kept, through, access, wrapped, reader, each } from 'Parts/lib'; ";

    private const string HeldRow = "interface Row { readonly id: number; name: string } const r: Row = { id: 1, name: 'a' }; ";

    private static IEnumerable<TypeScriptCompilation> HeldPrograms(string use)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", HeldLibrary)], null, [])));
        yield return Project(new("App", [new("main.ts", HeldNames + HeldRow + use)], "main.ts", [parts]));
        yield return Project(new("App", [new("main.ts", HeldLibrary.Replace("export ", "", StringComparison.Ordinal) + "\n" + HeldRow + use)], "main.ts", []));
    }

    // spec: CMP-HIL-006(15)
    [Theory]
    [InlineData("new Form(r).set('id', 5);")]
    [InlineData("new Form(r).pass('id', 5);")]
    [InlineData("new Kept(r).set('id', 5);")]
    [InlineData("through(new Form(r), 'id', 5);")]
    [InlineData("access(r).set('id', 5);")]
    [InlineData("wrapped(r).set('id', 5);")]
    [InlineData("each(r, 'id', [5]);")]
    [InlineData("function pick(): 'n' | 's' { return 's'; } new Form({ n: 1, s: 'q' }).set(pick(), 5);")]
    public void AStoreThroughAHeldObjectIsRefused(string use) =>
        Assert.All(HeldPrograms(use), static app =>
        {
            Assert.False(app.Succeeded);
            Assert.Contains(app.Diagnostics.Items, d => d.Rule is "keyed-write" or "readonly-to-writable");
        });

    // spec: CMP-HIL-006(15)
    [Fact]
    public async Task AStoreThroughAHeldObjectKeepsItsOrdinaryUses()
    {
        foreach (var app in HeldPrograms("""
            const form = new Form(r); form.set('name', 'b'); form.remember('id', 7);
            console.log(form.get('id'), r.name);
            through(form, 'name', 'c'); console.log(r.name);
            each(r, 'name', ['d', 'e']); console.log(reader(r).get('id'), r.name);
            const own = access({ n: 1, s: 'q' }); own.set('n', 3); console.log(own.get('n'));
            """))
            await CheckLinkedOutput(ImageOf(app), "1 b\nc\n1 e\n3\n");
    }

    // spec: VM-LAYOUT-011(5). What resolves a promise can be a list with narrower items than the promise names.
    [Fact]
    public async Task APromiseOfAWiderReadonlyListTakesANarrowerOne() =>
        await CheckLinkedOutput(ImageOf(AtLevel(4, """
            type Cells = readonly (number | string)[];
            const sizes: number[] = [1, 2];
            console.log((await new Promise<Cells>(r => r(sizes))).map(c => `<${c}>`).join(""));
            const maybe = await new Promise<Cells | undefined>(r => r(sizes));
            console.log(maybe?.length ?? -1);
            const own = await new Promise<number[]>(r => r(sizes));
            own.push(3);
            console.log(sizes.length);
            let done: (v: Cells | PromiseLike<Cells>) => void = () => {};
            const later = new Promise<Cells>(r => { done = r; });
            done(sizes);
            console.log((await later).at(2));
            """)), "<1><2>\n2\n3\n3\n");

    // spec: CMP-HIL-006(15), CMP-HIL-007(5)
    [Fact]
    public async Task PublishedMappedDictionaryStore()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", MappedLibrary)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { put } from "Parts/lib";
            const d: Record<string, number> = { a: 2 };
            put<Record<string, number>, string>(d, "b", 3);
            console.log(d["a"] ?? -1, d["b"] ?? -1);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "2 3\n");
        var bad = Project(new("App", [new("main.ts", """
            import { put } from "Parts/lib";
            const d: { readonly [key: string]: number } = { a: 2 };
            put(d, "a", 3);
            """)], "main.ts", [parts]));
        Assert.False(bad.Succeeded);
    }

    private static async Task ValidFiveLinked(string library, string client, string output, params string[] rejected)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", library)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", client)], "main.ts", [parts])));
        await CheckLinkedOutput(app, output);
        foreach (var source in rejected)
        {
            var bad = Project(new("App", [new("main.ts", source)], "main.ts", [parts]));
            Assert.False(bad.Succeeded, source);
            Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal) ||
                d.Message.Contains("string", StringComparison.Ordinal) || d.Message.Contains("readonly", StringComparison.Ordinal) ||
                d.Message.Contains("read-only", StringComparison.Ordinal));
        }
    }

    // spec: CMP-HIL-009(1), CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveMappedArray()
    {
        await ValidFiveLinked("""
            export type Lists<T> = { [P in keyof T]: T[P][] };
            export function twice<T, K extends keyof T>(xs: Lists<T>, key: K, value: T[K]): T[K][] {
                const a = xs[key]; a.push(value); return a;
            }
            """, """
            import { twice, type Lists } from "Parts/lib";
            const r: Lists<{ n: number; s: string }> = { n: [2], s: ["a"] };
            console.log(twice(r, "n", 2) === r.n, twice(r, "s", "a").join(), r.n.length);
            """, "true a,a 2\n",
            "import { twice } from 'Parts/lib'; twice<{ n: number }, 'n'>({ n: ['s'] }, 'n', 1);",
            "import { twice } from 'Parts/lib'; const n: readonly number[] = [1]; twice<{ n: number }, 'n'>({ n }, 'n', 1);");
    }

    // spec: CMP-HIL-009(1,8)
    [Fact]
    public async Task ValidFiveOpenCollection()
    {
        await ValidFiveLinked("""
            export function make<T>(x: T): Map<string, T[]> {
                const m = new Map<string, T[]>(); m.set("k", [x]); return m;
            }
            export function more<T>(x: T): (T | undefined)[] {
                const xs: (T | undefined)[] = [x]; xs.push(undefined); return xs;
            }
            """, """
            import { make, more } from "Parts/lib";
            const m = make(2); m.get("k")?.push(3);
            console.log(m.get("k")?.join(), more("s").join());
            """, "2,3 s,\n",
            "import { make } from 'Parts/lib'; make(2).set('k', ['x']);",
            "import { more } from 'Parts/lib'; more(2).push('x');");
    }

    // spec: CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveBound()
    {
        await ValidFiveLinked("""
            function take(x: { n: number }): number { return x.n; }
            export function get<T extends { n: number }>(x: T): number { return take(x); }
            export function item<T extends readonly { n: number }[]>(xs: T): T[number] { for (const x of xs) return x; throw new Error("empty"); }
            """, """
            import { get, item } from "Parts/lib";
            const p = { n: 5, s: "a" };
            console.log(get(p), item([p]).s);
            """, "5 a\n",
            "import { get } from 'Parts/lib'; get({ n: 'a' });",
            "import { item } from 'Parts/lib'; item([{ n: 'a' }]);");
    }

    // spec: CMP-HIL-009(1), VM-LAYOUT-011(5)
    [Fact]
    public async Task ValidFiveArrayDefault()
    {
        await ValidFiveLinked("""
            export function distinct<T>(xs: T[], ys: T[] = []): number {
                return new Set([...xs, ...ys]).size;
            }
            """, """
            import { distinct } from "Parts/lib";
            console.log(distinct([2, 2]), distinct(["a"], ["b"]));
            """, "1 2\n",
            "import { distinct } from 'Parts/lib'; distinct<number>([1], ['x']);");
    }

    // spec: VM-LAYOUT-011(5), CMP-HIL-009(3)
    [Fact]
    public async Task ValidFiveSetReadsSource()
    {
        const string read = """
            function count<T extends readonly (string | number)[]>(xs: T | undefined): number {
                return new Set(xs ?? []).size + (xs ?? []).length;
            }
            console.log(count([3, 3]), count(undefined));
            """;
        await CheckLinkedOutput(ImageOf(AtLevel(4, read)), "3 0\n");
        var unsafeUse = AtLevel(4, """
            function change<T extends readonly (string | number)[]>(xs: T) {
                const view = xs; new Set(view); view.push("s");
            }
            change([2]);
            """);
        Assert.False(unsafeUse.Succeeded);
        Assert.Contains(unsafeUse.Diagnostics.Items, d => d.Message.Contains("push", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveIndexedArithmetic()
    {
        await ValidFiveLinked("""
            export function twice<T extends readonly number[]>(xs: T): number {
                for (const x of xs) { const y: T[number] = x; return y * 2; }
                return 0;
            }
            """, """
            import { twice } from "Parts/lib";
            console.log(twice([4]));
            """, "8\n",
            "import { twice } from 'Parts/lib'; twice(['4']);");
    }

    // spec: CMP-IR-004(3), CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveApplication()
    {
        await ValidFiveLinked("""
            export class Cell<T> { constructor(readonly value: T, readonly next: Cell<T> | null) {} read(): T { return this.value; } }
            export const end: Cell<number> = new Cell<number>(3, null);
            export function cons<T>(v: T, next?: Cell<T>): Cell<T> { return new Cell(v, next ?? null); }
            export function get(x: Cell<number> | null): number { return x === null ? 0 : x.read(); }
            """, """
            import { cons, get, end } from "Parts/lib";
            console.log(get(cons(1, end).next), get(cons(2).next));
            """, "3 0\n",
            "import { cons, end } from 'Parts/lib'; cons<string>('x', end);",
            "import { get, cons } from 'Parts/lib'; get(cons('s'));");
    }

    // spec: CMP-HIL-009(3)
    [Fact]
    public async Task ValidFiveEntryArray()
    {
        const string entries = """
            const r: Record<string, number> = { n: 5 };
            const xs: ([string, number] | string)[] = Object.entries(r);
            """;
        var good = AtLevel(4, entries + "xs.push('tail'); console.log(JSON.stringify(xs));");
        await CheckLinkedOutput(ImageOf(good), "[[\"n\",5],\"tail\"]\n");
        var bad = AtLevel(4, entries + "xs.push(1);");
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-014(10), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveConstructorValue()
    {
        await ValidFiveLinked("""
            export class Item { constructor(readonly n: number) {} }
            export function get(): new (n: number) => Item { return Item; }
            """, """
            import { get, Item } from "Parts/lib";
            const C = get();
            console.log(C === Item, new C(4).n, new Item(2) instanceof C);
            """, "true 4 true\n",
            "import { get } from 'Parts/lib'; const C = get(); new C('s');",
            "import { get } from 'Parts/lib'; const C: new (n: string) => object = get();");
    }

    // spec: CMP-HIL-014(10)
    [Fact]
    public async Task ValidFiveConstructorResult()
    {
        await ValidFiveLinked("""
            export class Item { constructor(readonly n: number) {} }
            export class Factory { get(): typeof Item { return Item; } }
            """, """
            import { Factory } from "Parts/lib";
            const C = new Factory().get();
            console.log(new C(7).n);
            """, "7\n",
            "import { Factory } from 'Parts/lib'; const C = new Factory().get(); new C('s');");
    }

    // spec: CMP-HIL-014(10), CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveUnknownConstructorIsTested()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Base { n = 1; }
            class Local extends Base {}
            export function get(): new () => Base { return Local; }
            """)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Base, get } from "Parts/lib";
            const C = get();
            console.log(new Base() instanceof C);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "false\n");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-014(6)
    [Fact]
    public async Task ValidFiveErrorParameters()
    {
        await ValidFiveLinked("""
            export class Failure extends RangeError { code = 9; }
            """, """
            import { Failure } from "Parts/lib";
            const f = new Failure("bad");
            console.log(f.name, f.message, f.code, f instanceof Failure);
            """, "RangeError bad 9 true\n",
            "import { Failure } from 'Parts/lib'; new Failure(42);");
    }

    // spec: CMP-HIL-007(5), VM-EXEC-017(4)
    [Fact]
    public async Task ValidFiveRestField()
    {
        await ValidFiveLinked("""
            export class Box {
                count = (...xs: number[]): number => xs.length;
                fixed = (xs: number[]): number => xs.length;
                both(): number { return this.count(1, 2) + this.fixed([3]); }
            }
            """, """
            import { Box } from "Parts/lib";
            const b = new Box();
            const count = b.count;
            console.log(b.both(), b.fixed([1]), count(), count(1, 2), b.count === count);
            """, "3 1 0 2 true\n",
            "import { Box } from 'Parts/lib'; new Box().count('x');",
            "import { Box } from 'Parts/lib'; new Box().fixed(1);");
    }

    // spec: CMP-HIL-007(5), CMP-IR-004(3)
    [Fact]
    public async Task ValidFiveCallbackLoop()
    {
        await ValidFiveLinked("""
            export function collect<T>(fs: (() => T)[]): T[] {
                const out: T[] = []; for (const f of fs) out.push(f()); return out;
            }
            """, """
            import { collect } from "Parts/lib";
            console.log(collect([() => 4, () => 8]).join(), collect([() => "a"]).join());
            """, "4,8 a\n",
            "import { collect } from 'Parts/lib'; collect<number>([() => 'x']);");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-014(6)
    [Fact]
    public async Task ValidFiveInheritedParameters()
    {
        await ValidFiveLinked("""
            export class Box<T> { constructor(readonly x: T) {} get(): T { return this.x; } }
            export class Tagged extends Box<number> {}
            export class Named extends Tagged {}
            """, """
            import { Box, Tagged, Named } from "Parts/lib";
            class Mine extends Tagged {}
            const x: Box<number> = new Mine(3);
            console.log(x.get(), new Named(4).get());
            """, "3 4\n",
            "import { Named } from 'Parts/lib'; new Named('wrong');");
    }

    // spec: CMP-HIL-012(1), CMP-HIL-005(5)
    [Fact]
    public async Task ValidFiveNullableClosure()
    {
        await ValidFiveLinked("""
            export interface Item { n: number }
            export function choose(x: (a: Item) => Item | null, use: boolean): (a: Item) => Item | null {
                return use ? x : () => null;
            }
            """, """
            import { choose } from "Parts/lib";
            console.log(choose(x => x, true)({ n: 6 })?.n, choose(x => x, false)({ n: 6 }) === null);
            """, "6 true\n",
            "import { choose } from 'Parts/lib'; choose(x => ({ n: 'x' }), true);");
    }

    // spec: CMP-HIL-010(4), VM-VER-017(3)
    [Fact]
    public async Task ValidFiveFactoryResult()
    {
        await ValidFiveLinked("""
            export interface Logger { write(): string }
            export class FileLogger implements Logger { write(): string { return "file"; } }
            export function make(): FileLogger { return new FileLogger(); }
            """, """
            import { make, type Logger } from "Parts/lib";
            const factory = () => make();
            const viewed: () => Logger = factory;
            console.log(viewed === factory, viewed().write());
            """, "true file\n",
            "import { make } from 'Parts/lib'; const bad: () => { write(): number } = make;");
    }

    // spec: CMP-HIL-014(10)
    [Fact]
    public async Task ValidFiveOverloadedClassValue()
    {
        await ValidFiveLinked("""
            export class Entry {
                constructor(n: number);
                constructor(s: string);
                constructor(readonly id: number | string) {}
            }
            """, """
            import { Entry } from "Parts/lib";
            const numeric: new (n: number) => Entry = Entry;
            const text: new (s: string) => Entry = Entry;
            console.log(new numeric(1).id, new text("ok").id, new numeric(2) instanceof text);
            """, "1 ok true\n",
            "import { Entry } from 'Parts/lib'; const numeric: new (n: number) => Entry = Entry; new numeric('s');");
    }

    // spec: CMP-HIL-011(2), VM-VER-017(3)
    [Fact]
    public async Task ValidFiveFactoryAlongsideLiteralMethod()
    {
        await ValidFiveLinked("""
            export interface Sized { size(): number }
            export class Row implements Sized { size(): number { return 2; } }
            export function make(): Row { return new Row(); }
            """, """
            import { make, type Sized } from "Parts/lib";
            const other = { n: 3, size() { return this.n; } };
            const viewed: () => Sized = make;
            console.log(viewed === make, viewed().size(), other.size());
            """, "true 2 3\n",
            "import { make } from 'Parts/lib'; const bad: () => { size(): string } = make;");
    }

    // spec: CMP-HIL-012(3), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveFieldReadBeforeArgument()
    {
        await ValidFiveLinked("""
            export class Step { next = (n: number) => n + 1; }
            """, """
            import { Step } from "Parts/lib";
            const s = new Step();
            function replace(): number {
                s.next = (n: number) => n + 10;
                return 2;
            }
            console.log(s.next(replace()), s.next(2));
            """, "3 12\n",
            "import { Step } from 'Parts/lib'; const s = new Step(); s.next = (n: string) => n.length;");
    }

    // spec: CMP-HIL-007(5), VM-LAYOUT-011(5)
    [Fact]
    public async Task ValidFiveNestedCollections()
    {
        await ValidFiveLinked("""
            export class Store {
                items = new Map<number, string>();
                tables: Map<number, string>[] = [this.items];
                keys = new Set<number>();
                read(): string | undefined { return this.items.get(1); }
            }
            """, """
            import { Store } from "Parts/lib";
            const store = new Store();
            store.tables.at(0)?.set(1, "one");
            store.keys.add(1);
            console.log(store.read(), store.keys.has(1), store.tables.at(0) === store.items);
            """, "one true true\n",
            "import { Store } from 'Parts/lib'; new Store().items.set('x', 's');",
            "import { Store } from 'Parts/lib'; new Store().tables.push(new Map<number, number>());");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-015(1)
    [Fact]
    public async Task ValidFiveDictionaryField()
    {
        await ValidFiveLinked("""
            export interface Counts { [key: string]: number; total: number }
            export class Counter { counts: Counts = { total: 0 }; }
            """, """
            import { Counter } from "Parts/lib";
            const c = new Counter();
            const d = c.counts;
            d["a"] = 3; d.total = 4;
            console.log(c.counts.total, c.counts["a"] ?? -1, c.counts === d);
            """, "4 3 true\n",
            "import { Counter } from 'Parts/lib'; new Counter().counts['a'] = 'wrong';");
    }

    // spec: CMP-HIL-012(1), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveOptionalMethodResult()
    {
        await ValidFiveLinked("""
            export class Item {
                value(): number { return 4; }
                pick<T>(x: T): T { return x; }
                maybe(): string | undefined { return undefined; }
            }
            """, """
            import { Item } from "Parts/lib";
            function test(item: Item | undefined): void {
                console.log(item?.value(), item?.pick(2), item?.maybe());
            }
            test(new Item()); test(undefined);
            """, "4 2 undefined\nundefined undefined undefined\n",
            "import { Item } from 'Parts/lib'; function f(x?: Item): number { return x?.value(); }",
            "import { Item } from 'Parts/lib'; function f(x?: Item): string { return x?.maybe(); }");
    }

    // spec: CMP-HIL-005(3), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveNonNullableArgument()
    {
        await ValidFiveLinked("""
            export function present<T>(x: T): NonNullable<T> {
                if (x === null || x === undefined) throw new Error("absent");
                return x;
            }
            export function widen<T>(x: NonNullable<T>): T { return x; }
            """, """
            import { present, widen } from "Parts/lib";
            console.log(present<number | null>(3) + 1, present<boolean | undefined>(false),
                present<string | null>("x"), widen<number | null>(7));
            """, "4 false x 7\n",
            "import { widen } from 'Parts/lib'; widen<number | null>(null);",
            "import { present } from 'Parts/lib'; present<number | undefined>('s');");
    }

    // spec: CMP-HIL-005(3), CMP-HIL-007(5)
    [Fact]
    public void ValidFiveMissingDictionaryField()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Counter { counts: Record<string, number> = { total: 0 }; }
            """)], null, [])));
        var bad = Project(new("App", [new("main.ts", """
            import { Counter } from "Parts/lib";
            console.log(new Counter().counts["missing"]);
            """)], "main.ts", [parts]));
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("assumes the key exists", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-007(5), CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveGenericGetter()
    {
        await ValidFiveLinked("""
            export class Box<T> {
                constructor(private value: T) {}
                get(): NonNullable<T> {
                    if (this.value === null || this.value === undefined) throw new Error("absent");
                    return this.value;
                }
            }
            """, """
            import { Box } from "Parts/lib";
            class Child<T> extends Box<T> {}
            console.log(new Box<number | null>(4).get() + 1, new Child("yes").get());
            """, "5 yes\n",
            "import { Box } from 'Parts/lib'; const x: string = new Box<number | null>(2).get();");
    }

    // spec: CMP-HIL-007(5), VM-LAYOUT-011(5), VM-VER-017(3)
    [Fact]
    public async Task ValidFiveGenericArrayCallback()
    {
        await ValidFiveLinked("""
            export class Group<T> {
                constructor(readonly items: T[]) {}
                convert<R>(f: (x: T) => R): R[] { return this.items.map(f); }
            }
            """, """
            import { Group } from "Parts/lib";
            class More<T> extends Group<T> {}
            const g = new Group([1, 2]);
            console.log(g.convert(x => x + 1).join(), g.convert(x => "a" + x).join(),
                new More(["b"]).convert(x => x + "!").join());
            """, "2,3 a1,a2 b!\n",
            "import { Group } from 'Parts/lib'; new Group([1]).convert((x: string) => x);",
            "import { Group } from 'Parts/lib'; new Group([1]).convert(x => x + 1).push('a');");
    }

    // spec: CMP-HIL-011(2), CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveProducerRecord()
    {
        await ValidFiveLinked("""
            export interface Cell<T> { value: NonNullable<T> }
            export function cell<T>(x: NonNullable<T>): Cell<T> { return { value: x }; }
            """, """
            import { cell } from "Parts/lib";
            const c = cell<number | undefined>(3);
            const alias = c;
            c.value += 4;
            console.log(alias.value, alias === c, cell<string | null>("hi").value.length);
            """, "7 true 2\n",
            "import { cell } from 'Parts/lib'; cell<number | null>(1).value = 's';",
            "import { cell } from 'Parts/lib'; cell<number | null>(1).value = null;");
    }

    // spec: CMP-HIL-010(4), CMP-HIL-012(1)
    [Fact]
    public async Task ValidFiveGenericEffect()
    {
        await ValidFiveLinked("""
            export class Runner {
                run<T>(f: () => T): T { return f(); }
            }
            """, """
            import { Runner } from "Parts/lib";
            function visit(r?: Runner): void {
                console.log(r?.run(() => 3));
                r?.run(() => { console.log("called"); });
            }
            visit(); visit(new Runner());
            """, "undefined\n3\ncalled\n",
            "import { Runner } from 'Parts/lib'; new Runner().run<number>(() => {});");
    }

    // spec: CMP-HIL-007(5), CMP-IR-004(3)
    [Fact]
    public async Task ValidFiveCollectionThroughGenericField()
    {
        var boxes = LibraryOf(Project(new("Boxes", [new("box.ts", """
            export class Box<T> { constructor(public item: T) {} }
            """)], null, [])));
        var use = LibraryOf(Project(new("Usage", [new("use.ts", """
            import { type Box } from "Boxes/box";
            export class Usage<T> {
                count(box: Box<Map<string, T>>): number { return box.item.size; }
            }
            """)], null, [boxes])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Box } from "Boxes/box";
            import { Usage } from "Usage/use";
            const items = new Map<string, number>();
            items.set("a", 3);
            console.log(new Usage<number>().count(new Box(items)));
            """)], "main.ts", [boxes, use])));
        await CheckLinkedOutput(app, "1\n");
        var bad = Project(new("App", [new("main.ts", """
            import { Box } from "Boxes/box";
            import { Usage } from "Usage/use";
            new Usage<number>().count(new Box(new Map<string, string>()));
            """)], "main.ts", [boxes, use]));
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-011(2), CMP-HIL-007(5), CMP-HIL-012(2)
    [Fact]
    public async Task ValidFiveUnionFields()
    {
        await ValidFiveLinked("""
            export class A { n = 1; readonly tag = "a"; text?: string; }
            export class B { readonly tag = "b"; text?: string; n = 9; }
            export function pick(a: boolean): A | B { return a ? new A() : new B(); }
            """, """
            import { pick } from "Parts/lib";
            function bump(a: boolean): void {
                const r = pick(a);
                const old = r.n++;
                r.text = r.tag;
                console.log(old, r.n, r.text);
            }
            bump(true); bump(false);
            """, "1 2 a\n9 10 b\n",
            "import { pick } from 'Parts/lib'; pick(true).n = 's';",
            "import { pick } from 'Parts/lib'; pick(false).tag = 'a';");
    }

    // spec: CMP-HIL-014(3), CMP-HIL-014(5)
    [Fact]
    public async Task ValidFiveLibraryInstanceTest()
    {
        await ValidFiveLinked("""
            export class Item { n = 3; }
            export function is<T>(x: unknown, kind: new () => T): boolean { return x instanceof kind; }
            """, """
            import { Item, is } from "Parts/lib";
            class Other { n = 4; }
            console.log(is(new Item(), Item), is(new Other(), Item), is(new Item(), Other), is(new Other(), Other));
            """, "true false false true\n",
            "import { is, Item } from 'Parts/lib'; class Bad { n = 'x'; } is<Item>(new Bad(), Bad);");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-012(3)
    [Fact]
    public async Task ValidFiveLibraryMethodRead()
    {
        var parts = LibraryOf(AtLevel(3, """
            export interface Operation { run(): number }
            export function saved(op: Operation, replace: () => void): number {
                const call = op.run;
                replace();
                return call();
            }
            """, true));
        var app = ImageOf(AtLevel(3, """
            import { saved } from "Parts/file";
            const op = { run: () => 8 };
            class C { run(): number { return 3; } }
            console.log(saved(op, () => { op.run = () => 5; }), op.run(), saved(new C(), () => {}));
            """, false, parts));
        await CheckLinkedOutput(app, "8 5 3\n");
        var bad = AtLevel(3, "import { saved } from 'Parts/file'; saved({ run: () => 'x' }, () => {});", false, parts);
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal));
    }

    // spec: CMP-HIL-007(5), CMP-HIL-012(3)
    [Fact]
    public async Task ValidFiveUnionCalls()
    {
        await ValidFiveLinked("""
            export class A { n = 1; get tag(): string { return "a"; } sum(x: number): number { return this.n + x; } }
            export class B { pad = "q"; n = 5; get tag(): string { return "b"; } sum(x: number): number { return this.n - x; } }
            export function pick(a: boolean): A | B { return a ? new A() : new B(); }
            """, """
            import { pick } from "Parts/lib";
            let calls = 0;
            function next(): number { return ++calls; }
            const a = pick(true), b = pick(false);
            console.log(a.tag, a.sum(next()), b.tag, b.sum(next()), calls);
            """, "a 2 b 3 2\n",
            "import { pick } from 'Parts/lib'; pick(true).sum('s');");
    }

    // spec: CMP-HIL-014(6), CMP-HIL-014(10)
    [Fact]
    public async Task ValidFiveLibraryConstruct()
    {
        await ValidFiveLinked("""
            export class Point { constructor(public x: number) {} }
            export function make(kind: new (x: number) => Point, n: number): Point { return new kind(n); }
            """, """
            import { Point, make } from "Parts/lib";
            const p = make(Point, 9);
            console.log(p.x, p instanceof Point);
            """, "9 true\n",
            "import { make } from 'Parts/lib'; class Bad { constructor(public x: string) {} } make(Bad, 3);");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-011(2)
    [Fact]
    public async Task ValidFiveMixedUnion()
    {
        await ValidFiveLinked("""
            export class Box<T> { constructor(public value: T) {} }
            """, """
            import { Box } from "Parts/lib";
            function get(box: Box<number> | { value: number }): number { return box.value; }
            console.log(get({value: 7}), get(new Box(4)));
            """, "7 4\n",
            "import { Box } from 'Parts/lib'; function f(b: Box<number> | {value: number}): void { b.value = 's'; }");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-012(3)
    [Fact]
    public async Task ValidFiveLibraryMethodSlot()
    {
        await ValidFiveLinked("""
            export interface Scale { score(n?: number): number }
            export function read(v: Scale): number { return v.score(); }
            """, """
            import { read } from "Parts/lib";
            class Current { score(n = 5): number { return n; } }
            console.log(read(new Current()), read({score: (n = 4) => n}));
            """, "5 4\n",
            "import { read } from 'Parts/lib'; read({score: (s?: string) => 4});");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-011(2)
    [Fact]
    public async Task ValidFiveLibraryGenericMethodSlot()
    {
        await ValidFiveLinked("""
            export interface Copies { copy<T>(x: T): T[] }
            export function count(v: Copies): number { return v.copy(1).length; }
            """, """
            import { count } from "Parts/lib";
            class Current { copy<T>(n: T): T[] { return [n, n]; } }
            console.log(count(new Current()));
            """, "2\n",
            "import { count } from 'Parts/lib'; count({copy: (n: number) => [n]});");
    }

    // spec: CMP-TOKEN-002(1), CMP-TOKEN-004(3), CMP-HIL-011(1)
    [Fact]
    public async Task ValidFiveServiceView()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export interface Service { score(n?: number): number; }
            export const Key: Provision<Service> = Symbol("score");
            /** @composes s */
            export function run(id: string, s: Service): number { return s.score(); }
            """)], null, [])));
        var impl = LibraryOf(Project(new("Impl", [new("impl.ts", """
            import { Key, type Service } from "Parts/lib";
            export class Current implements Service { score(n = 3): number { return n; } }
            provide(Key, Current);
            """)], null, [parts])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { run, Key } from "Parts/lib";
            import { Current } from "Impl/impl";
            console.log(run("x", new Current()), providers(Key).count());
            """)], "main.ts", [parts, impl])));
        await CheckLinkedOutput(app, "3 1\n");
        var bad = Project(new("Impl", [new("impl.ts", """
            import { Key } from "Parts/lib";
            export class Wrong { score(): string { return ""; } }
            provide(Key, Wrong);
            """)], null, [parts]));
        Assert.False(bad.Succeeded);
        Assert.NotEmpty(bad.Diagnostics.Items);
    }

    // spec: CMP-HIL-014(6), CMP-HIL-014(10), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveLibraryOptionalConstructor()
    {
        await ValidFiveLinked("""
            export interface Shape { size(): number }
            export class Tile implements Shape {
                constructor(readonly w: number, readonly h = w) {}
                size(): number { return this.w * this.h; }
            }
            export function build(create: new (n: number) => Shape): Shape { return new create(3); }
            """, """
            import { Tile, build } from "Parts/lib";
            const made = build(Tile);
            console.log(made.size(), made instanceof Tile);
            """, "9 true\n",
            "import { build } from 'Parts/lib'; class Bad { constructor(n: string) {} size(): number { return 0; } } build(Bad);");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-014(2), VM-LOAD-004(1)
    [Fact]
    public async Task ValidFiveSymbolOverride()
    {
        await ValidFiveLinked("""
            export const first = Symbol("x"), second = Symbol("x");
            export class Base {
                [first] = 1;
                [second] = 2;
                sum(): number { return this[first] + this[second]; }
            }
            """, """
            import { first, second as key, Base } from "Parts/lib";
            class Sub extends Base { override [key] = 9; }
            const s = new Sub();
            const a: Base = s;
            console.log(s.sum(), s[first], s[key]);
            a[key] = 4;
            console.log(s.sum(), s[key]);
            """, "10 1 9\n5 4\n",
            "import { first, Base } from 'Parts/lib'; new Base()[first] = 'wrong';");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-014(2), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveSymbolMethod()
    {
        await ValidFiveLinked("""
            export const key = Symbol("read");
            export class Cell<T> { constructor(private item: T) {} [key](): T { return this.item; } }
            """, """
            import { Cell, key } from "Parts/lib";
            class Child extends Cell<number> { override [key](): number { return 9; } }
            const v: Cell<number> = new Child(4);
            console.log(v[key](), new Cell(3)[key]());
            """, "9 3\n",
            "import { Cell, key } from 'Parts/lib'; class Bad extends Cell<number> { override [key](): string { return ''; } }");
    }

    // spec: CMP-HIL-014(6), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveOrdinaryBase()
    {
        await ValidFiveLinked("""
            export class Base { constructor(public n: number) {} get(): number { return this.n; } }
            export class Cell<T> extends Base {
                saved = this.n;
                constructor(n: number, public item: T) { super(n); this.n++; }
            }
            """, """
            import { Cell } from "Parts/lib";
            const a = new Cell(3, "x");
            console.log(a.get(), a.saved, a.item);
            """, "4 3 x\n",
            "import { Cell } from 'Parts/lib'; new Cell(1, 3).item = 's';",
            "import { Cell } from 'Parts/lib'; new Cell('s', 1);");
    }

    // spec: CMP-HIL-015(5), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveStaticSymbol()
    {
        await ValidFiveLinked("""
            export const key = Symbol("one"), next = Symbol("one");
            export class Value {
                static [key] = 1;
                static get [next](): number { return this[key] + 1; }
            }
            """, """
            import { Value, key as first, next } from "Parts/lib";
            console.log(Value[first], Value[next]);
            Value[first] = 9;
            console.log(Value[next]);
            """, "1 2\n10\n",
            "import { Value, key } from 'Parts/lib'; Value[key] = 'no';",
            "import { Value, next } from 'Parts/lib'; Value[next] = 0;");
    }

    // spec: CMP-HIL-014(6), CMP-GENERICS-014(4)
    [Fact]
    public async Task ValidFiveImportedBase()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Box<T> { constructor(public item: T) {} }
            """)], null, [])));
        var impl = LibraryOf(Project(new("Impl", [new("impl.ts", """
            import { Box } from "Parts/lib";
            export class Count extends Box<number> { count = 1; }
            export class Child<T> extends Box<T> {
                constructor(x: T) { super(x); }
                read(): T { return this.item; }
            }
            """)], null, [parts])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import type { Box } from "Parts/lib";
            import { Count, Child } from "Impl/impl";
            const a = new Count(4);
            const b: Box<number> = a;
            b.item++;
            const c = new Child("s");
            console.log(a.count, a.item, c.read());
            """)], "main.ts", [parts, impl])));
        await CheckLinkedOutput(app, "1 5 s\n");
        var bad = Project(new("Impl", [new("impl.ts", """
            import { Box } from "Parts/lib";
            export class Bad<T> extends Box<T> { constructor() { super(3); } }
            """)], null, [parts]));
        Assert.False(bad.Succeeded);
        var misuse = Project(new("App", [new("main.ts", """
            import { Count } from "Impl/impl";
            new Count(1).item = "s";
            """)], "main.ts", [parts, impl]));
        Assert.False(misuse.Succeeded);
    }

    // spec: CMP-HIL-014(6), CMP-HIL-011(2)
    [Fact]
    public async Task ValidFiveSiblingLayouts()
    {
        await ValidFiveLinked("""
            export class Base<T> { constructor(readonly item: T) {} }
            export class Left extends Base<number> {}
            export class Right extends Base<number> {}
            export function get(x: Left | Right): number { return x instanceof Left ? x.item : -x.item; }
            """, """
            import { Left, Right, get } from "Parts/lib";
            console.log(get(new Left(2)), get(new Right(3)));
            """, "2 -3\n",
            "import { Right } from 'Parts/lib'; new Right(1).item = 3;",
            "import { Left } from 'Parts/lib'; new Left('wrong');");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-015(5)
    [Fact]
    public async Task ValidFiveRecordSymbol()
    {
        await ValidFiveLinked("""
            export const key = Symbol("slot");
            export class Base { [key] = 1; }
            export interface Entry { [key]: number; value: number; }
            export function entry(): Entry { return { [key]: 5, value: 2 }; }
            """, """
            import { entry, key, type Entry } from "Parts/lib";
            const a = entry();
            const b: Entry = { [key]: 3, value: 4 };
            a[key] += b[key];
            b[key] = 1;
            console.log(a[key], b[key], a.value);
            """, "8 1 2\n",
            "import { entry, key } from 'Parts/lib'; entry()[key] = 's';",
            "import { entry, key, type Entry } from 'Parts/lib'; const a: Readonly<Entry> = entry(); a[key] = 3;");
    }

    // spec: CMP-HIL-015(5), VM-LOAD-004(1)
    [Fact]
    public async Task ValidFiveDistinctSymbols()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export const key = Symbol("field");
            export class Left { [key] = 2; }
            """)], null, [])));
        var impl = LibraryOf(Project(new("Impl", [new("impl.ts", """
            export const key = Symbol("field");
            export class Right { [key] = 4; }
            """)], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { key as a, Left } from "Parts/lib";
            import { key as b, Right } from "Impl/impl";
            class Both extends Left { [b] = 3; }
            const v = new Both();
            console.log(v[a], v[b], new Right()[b]);
            """)], "main.ts", [parts, impl])));
        await CheckLinkedOutput(app, "2 3 4\n");
        var bad = Project(new("App", [new("main.ts", """
            import { Left } from "Parts/lib";
            import { key } from "Impl/impl";
            console.log(new Left()[key]);
            """)], "main.ts", [parts, impl]));
        Assert.False(bad.Succeeded);
        var late = Project(new("Parts", [new("lib.ts", """
            export class Bad { [key] = 1; }
            export const key = Symbol("key");
            """)], null, []));
        Assert.False(late.Succeeded);
        var mutable = Project(new("Parts", [new("lib.ts", """
            export const key = Symbol("key");
            let alias: typeof key = key;
            export class Bad { [alias] = 1; }
            """)], null, []));
        Assert.True(mutable.Succeeded); // `typeof key` has one value
    }

    // spec: CMP-GENERICS-014(4), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveNestedApplication()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Box<T> { constructor(public item: T) {} }
            export class Row<T> { constructor(public xs: (T | undefined)[]) {} }
            export function row<T>(x: T): Row<T> { return new Row<T>([x, undefined]); }
            """)], null, [])));
        var impl = LibraryOf(Project(new("Impl", [new("impl.ts", """
            import { Box, row, type Row } from "Parts/lib";
            export class Child<T> extends Box<Box<T | null>> {
                constructor(x: T) { super(new Box<T | null>(x)); }
            }
            export function wrap<T>(x: T): Row<T> { return row(x); }
            """)], null, [parts])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Child, wrap } from "Impl/impl";
            const n = new Child(5);
            const a = wrap("a");
            console.log(n.item.item, a.xs.length, a.xs[0], a.xs[1] === undefined);
            """)], "main.ts", [parts, impl])));
        await CheckLinkedOutput(app, "5 2 a true\n");
        var bad = Project(new("Impl", [new("impl.ts", """
            import { Box } from "Parts/lib";
            export class Bad<T> extends Box<Box<T | null>> {
                constructor(x: T) { super(new Box<string>("x")); }
            }
            """)], null, [parts]));
        Assert.False(bad.Succeeded);
        var wrong = Project(new("App", [new("main.ts", """
            import { wrap } from "Impl/impl";
            wrap(2).xs[0] = "bad";
            """)], "main.ts", [parts, impl]));
        Assert.False(wrong.Succeeded);
    }

    // spec: CMP-GENERICS-014(4), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveInheritedApplication()
    {
        await ValidFiveLinked("""
            export class Parent { text(): string { return "p"; } }
            export class Cell<T> extends Parent {
                constructor(public item: T) { super(); }
                override text(): string { return "c"; }
            }
            export function show(x: Parent): string { return x.text(); }
            """, """
            import { Cell, show } from "Parts/lib";
            class Local<T> extends Cell<T> { override text(): string { return "l" + super.text(); } }
            class Leaf extends Local<number> {}
            console.log(show(new Leaf(5)), new Leaf(3).text());
            """, "lc lc\n",
            "import { Cell } from 'Parts/lib'; class Middle extends Cell<number> {} new Middle('s');");
    }

    // spec: CMP-HIL-005(1), CMP-HIL-011(2)
    [Fact]
    public async Task ValidFiveJoinedPresence()
    {
        await ValidFiveLinked("""
            export class Base<T> { constructor(public x: T) {} }
            export class Row extends Base<number> {}
            """, """
            import { Row } from "Parts/lib";
            interface A { readonly tag: "a"; x: number }
            interface B { readonly tag: "b"; x: number | undefined }
            function fill(o: A | B): number { return o.x ??= 4; }
            const a: A = { tag: "a", x: new Row(2).x };
            const b: B = { tag: "b", x: undefined };
            console.log(fill(a), fill(b), b.x);
            """, "2 4 4\n",
            "import { Row } from 'Parts/lib'; const v = new Row(1); v.x = undefined;");
    }

    // spec: CMP-HIL-014(2), CMP-HIL-012(4), VM-LOAD-004(1)
    [Fact]
    public async Task ValidFiveWellKnownOverride()
    {
        await ValidFiveLinked("""
            export const key = Symbol("dispose");
            export class Job {
                [key](): number { return 1; }
                [Symbol.dispose](): void { console.log("base"); }
                end(): void { console.log(this[key]()); this[Symbol.dispose](); }
            }
            """, """
            import { Job, key } from "Parts/lib";
            class Child extends Job {
                override [key](): number { return 2; }
                override [Symbol.dispose](): void { console.log("child"); }
            }
            new Child().end();
            """, "2\nchild\n",
            "import { Job } from 'Parts/lib'; class Bad extends Job { override [Symbol.dispose](x: string): void {} }");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-005(3), CMP-HIL-005(8)
    [Fact]
    public async Task ValidFiveFileAssignment()
    {
        const string library = """
            export let port!: number;
            export function set(n: number): void { port = n; }
            export function read(): number { return port; }
            """;
        var uncheckedRead = AtLevel(4, library, true);
        Assert.False(uncheckedRead.Succeeded);
        Assert.Contains(uncheckedRead.Diagnostics.Items, d => d.Message.Contains("initialized", StringComparison.Ordinal));
        var parts = LibraryOf(AtLevel(3, library, true));
        foreach (var use in new[] { "port", "read()" })
        {
            var early = ImageOf(AtLevel(3, $$"""
                import { port, read } from "Parts/file";
                console.log({{use}});
                """, false, parts));
            await CheckLinkedOutput(early, string.Empty, expectedTrap: "NullDeref");
        }
        var app = ImageOf(AtLevel(3, """
            import { port, set, read } from "Parts/file";
            set(0);
            console.log(port, read());
            set(80);
            console.log(port, read());
            """, false, parts));
        await CheckLinkedOutput(app, "0 0\n80 80\n");
        var direct = LibraryOf(AtLevel(4, "export let port!: number; export function set(n: number): void { port = n; }", true));
        var earlyUse = ImageOf(AtLevel(4, "import { port } from 'Parts/file'; console.log(port);", false, direct));
        await CheckLinkedOutput(earlyUse, string.Empty, expectedTrap: "'port' is read before it is assigned");
        var initialized = ImageOf(AtLevel(4, "import { port, set } from 'Parts/file'; set(80); console.log(port);", false, direct));
        await CheckLinkedOutput(initialized, "80\n");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-005(3)
    [Fact]
    public async Task ValidFiveNamespaceAssignment()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export namespace Config {
                export let label: string;
                export function set(s: string): void { label = s; }
            }
            """)], null, [])));
        var early = ImageOf(Project(new("App", [new("main.ts", """
            import { Config } from "Parts/lib";
            console.log(Config.label);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(early, string.Empty, expectedTrap: "NullDeref");
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Config } from "Parts/lib";
            Config.set("on");
            console.log(Config.label);
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "on\n");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-007(5)
    [Fact]
    public async Task ValidFiveStaticOwner()
    {
        await ValidFiveLinked("""
            export class Base {
                static n = 0;
                static set value(n: number) { this.n = n; }
                static get value(): number { return Base.n; }
                static read(): number { return Base.n; }
            }
            export class Child extends Base {}
            """, """
            import { Base, Child } from "Parts/lib";
            class Local extends Child {}
            Base.value = 7;
            console.log(Child.n, Child.value, Local.read());
            """, "7 7 7\n",
            "import { Child } from 'Parts/lib'; Child.value = 's';");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveStaticReader()
    {
        await ValidFiveLinked("""
            export class Base {
                static n = 1;
                static f = (v: number) => v + 1;
                static get value(): number { return this.f(this.n); }
                static twice(): number { return this.value + this.value; }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override n = 3; static override f = (v: number) => v * 4; }
            console.log(Child.twice(), Base.twice());
            Child.n = 5;
            console.log(Child.twice());
            """, "24 4\n40\n",
            "import { Base } from 'Parts/lib'; class Bad extends Base { static override f = (s: string) => 1; }");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveIntermediateStatic()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Parent {
                static word = "p";
                static prefix(n: number): string { return "P" + n; }
                static get label(): string { return this.prefix(1) + this.word; }
            }
            """)], null, [])));
        var impl = LibraryOf(Project(new("Impl", [new("impl.ts", """
            import { Parent } from "Parts/lib";
            export class Middle extends Parent {
                static override word = "m";
                static override prefix(n: number): string { return this.word + n; }
            }
            """)], null, [parts])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Parent } from "Parts/lib";
            import { Middle } from "Impl/impl";
            class Leaf extends Middle { static override word = "l"; }
            console.log(Parent.label, Middle.label, Leaf.label);
            """)], "main.ts", [parts, impl])));
        await CheckLinkedOutput(app, "P1p m1m l1l\n");
        var bad = Project(new("App", [new("main.ts", """
            import { Middle } from "Impl/impl";
            class Bad extends Middle { static override word = 1; }
            """)], "main.ts", [parts, impl]));
        Assert.False(bad.Succeeded);
    }

    // spec: CMP-HIL-014(9), CMP-HIL-018(1)
    [Fact]
    public async Task ValidFiveStaticAsync()
    {
        await ValidFiveLinked("""
            export class Base {
                static value = "base";
                static async later(): Promise<string> {
                    await Promise.resolve(1);
                    return this.value;
                }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override value = "child"; }
            console.log(await Child.later(), await Base.later());
            """, "child base\n",
            "import { Base } from 'Parts/lib'; const n: number = await Base.later();");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-018(1)
    [Fact]
    public async Task ValidFiveStaticGenerator()
    {
        await ValidFiveLinked("""
            export class Base {
                static n = 1;
                static *items(): Generator<number> {
                    yield this.n;
                    yield this.n + 1;
                }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override n = 7; }
            const pending = Child.items();
            Child.n = 8;
            for (const n of pending) console.log(n);
            """, "8\n9\n",
            "import { Base } from 'Parts/lib'; class Bad extends Base { static override n = 'no'; }");
    }

    // spec: CMP-HIL-014(5), CMP-HIL-014(9)
    [Fact]
    public async Task ValidFiveStoredStaticGetter()
    {
        await ValidFiveLinked("""
            export class Parent {
                static namePart = "base";
                static get label(): string { return "@" + this.namePart; }
            }
            """, """
            import { Parent } from "Parts/lib";
            class Child extends Parent { static override namePart = "child"; }
            function read(c: typeof Child): string { return c.label; }
            const saved = { ctor: Child };
            console.log(read(Child), saved.ctor.label, Parent.label);
            """, "@child @child @base\n",
            "import { Parent } from 'Parts/lib'; const held = { ctor: Parent }; held.ctor.label = 'x';");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveRecursiveStatic()
    {
        await ValidFiveLinked("""
            export class Base {
                static end = ".";
                static text(n: number): string { return n === 0 ? this.end : "x" + this.text(n - 1); }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override end = "!"; }
            console.log(Child.text(3), Base.text(2));
            """, "xxx! xx.\n",
            "import { Base } from 'Parts/lib'; class Bad extends Base { static override text(n: string): string { return n; } }");
    }

    // spec: CMP-HIL-013(2), CMP-HIL-014(9)
    [Fact]
    public async Task ValidFiveStaticCapture()
    {
        await ValidFiveLinked("""
            export class Base {
                static word = "base";
                static mark(n: number): string { return "#" + n; }
                static later(): (n: number) => string { return n => this.word + this.mark(n); }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base {
                static override word = "child";
                static override mark(n: number): string { return "/" + n; }
            }
            const saved = Child.later();
            Child.word = "now";
            console.log(saved(3), Base.later()(4));
            """, "now/3 base#4\n",
            "import { Base } from 'Parts/lib'; Base.later()('bad');");
    }

    // spec: CMP-HIL-013(2), CMP-HIL-014(9)
    [Fact]
    public async Task ValidFiveStaticFactory()
    {
        await ValidFiveLinked("""
            export class Base {
                constructor(public n: number) {}
                static factory(): (n: number) => Base { return x => new this(x); }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { constructor(n: number) { super(n * 2); } }
            const make = Child.factory();
            console.log(make(4).n, make(2) instanceof Child, Base.factory()(2).n);
            """, "8 true 2\n",
            "import { Base } from 'Parts/lib'; Base.factory()('bad');");
    }

    // spec: CMP-HIL-013(2), CMP-HIL-014(9)
    [Fact]
    public async Task ValidFiveStaticMap()
    {
        await ValidFiveLinked("""
            export class Base {
                static word = "a";
                static map(ns: number[]): string { return ns.map(n => this.word + n).join(); }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override word = "b"; }
            console.log(Child.map([2, 3]), Base.map([4]));
            """, "b2,b3 a4\n",
            "import { Base } from 'Parts/lib'; Base.map(['wrong']);");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-018(7)
    [Fact]
    public async Task ValidFiveStaticStream()
    {
        await ValidFiveLinked("""
            export class Base {
                static word = "a";
                static async *items(): AsyncGenerator<string> {
                    yield this.word;
                    await Promise.resolve(1);
                    yield this.word;
                }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override word = "b"; }
            for await (const s of Child.items()) {
                console.log(s);
                Child.word = "c";
            }
            """, "b\nc\n",
            "import { Base } from 'Parts/lib'; for await (const s of Base.items()) { const n: number = s; console.log(n); }");
    }

    // spec: CMP-HIL-014(9), INTRINSIC-010(2), RMOD-SECTIONS-007(7)
    [Fact]
    public async Task ValidFivePrintedStaticResult()
    {
        await ValidFiveLinked("""
            export class Base {
                constructor(public id: number) {}
                static make(n: number): Base { return new this(n); }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { extra = 8; }
            console.log(Child.make(3), Base.make(5));
            console.log([Base.make(7)]);
            """, "Child { id: 3, extra: 8 } Base { id: 5 }\n[Base { id: 7 }]\n",
            "import { Base } from 'Parts/lib'; Base.make('bad');");
    }

    // spec: INTRINSIC-010(2), RMOD-SECTIONS-007(7)
    [Fact]
    public async Task ValidFivePublicDisplay()
    {
        await ValidFiveLinked("""
            export class Row {
                private secret = 4;
                constructor(public id: number) {}
            }
            """, """
            import { Row } from "Parts/lib";
            console.log(new Row(1));
            """, "Row { id: 1 }\n",
            "import { Row } from 'Parts/lib'; const n: string = new Row(1).id;");
    }

    // spec: CMP-HIL-014(9), CMP-HIL-012(4)
    [Fact]
    public async Task ValidFiveStaticHeldCall()
    {
        await ValidFiveLinked("""
            export class Base {
                static f = (n: number) => n + 1;
                static go(bump: () => number): number { return this.f(bump()); }
            }
            """, """
            import { Base } from "Parts/lib";
            class Child extends Base { static override f = (n: number) => n * 2; }
            function bump(): number { Child.f = x => x * 3; return 4; }
            console.log(Child.go(bump), Child.go(bump));
            """, "8 12\n",
            "import { Base } from 'Parts/lib'; Base.go(() => 'wrong');");
    }

    // spec: CMP-HIL-014(9). The arrow constructs the selected subclass.
    [Fact]
    public void ValidFiveStaticFactoryChecksSelectedConstructor()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export class Base {
                constructor(public n: number) {}
                static factory(): (n: number) => Base { return x => new this(x); }
            }
            """)], null, [])));
        foreach (var ctor in new[] {
            "constructor(n: number, x: string) { super(n + x.length); }",
            "constructor(n: 1) { super(n); }",
            "constructor(s: string) { super(s.length); }",
            "private constructor(n: number) { super(n); }"
        })
        {
            var bad = Project(new("App", [new("main.ts", $$"""
                import { Base } from 'Parts/lib';
                class Child extends Base { {{ctor}} }
                console.log(Child.factory()(2).n);
                """)], "main.ts", [parts]));
            Assert.False(bad.Succeeded, ctor);
            var refusal = Assert.Single(bad.Diagnostics.Items, d => d.Rule == "inherited-static-constructor");
            Assert.Contains("'Child'", refusal.Message, StringComparison.Ordinal);
            Assert.Contains("[n: number]", refusal.Message, StringComparison.Ordinal);
        }
    }

    // spec: INTRINSIC-010(2)
    [Fact]
    public async Task ValidFivePrivateFieldsAreNotShown()
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", "export class Box { private secret = 7; }")], null, [])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Box } from "Parts/lib";
            console.log(new Box());
            """)], "main.ts", [parts])));
        await CheckLinkedOutput(app, "Box {}\n");
    }

    // spec: CMP-HIL-007(5), CMP-HIL-011(2). A generic result
    // can name a subclass in a file that has not been lowered yet.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ValidFiveFactoryFileOrder(bool childFirst)
    {
        var parts = LibraryOf(Project(new("Parts", [new("lib.ts", """
            export abstract class Base {
                constructor(public n: number = 2) {}
                get(): number { return this.n; }
            }
            export function make<T extends Base>(f: () => T): T { return f(); }
            """)], null, [])));
        var child = new Caldril.TypeScript.Frontend.TypeScriptSourceFile("child.ts", """
            import { Base } from "Parts/lib";
            export class Later extends Base { extra = 4; }
            """);
        var build = new Caldril.TypeScript.Frontend.TypeScriptSourceFile("build.ts", """
            import { make } from "Parts/lib";
            import { Later } from "./child";
            export class Runner {
                readonly value = new Later().get();
                run(): number {
                    const given = make(() => new Later(3));
                    return this.value + given.get() + given.extra;
                }
            }
            """);
        var lib = LibraryOf(Project(new("Impl", childFirst ? [child, build] : [build, child], null, [parts])));
        var app = ImageOf(Project(new("App", [new("main.ts", """
            import { Runner } from "Impl/build";
            console.log(new Runner().run());
            """)], "main.ts", [parts, lib])));
        await CheckLinkedOutput(app, "9\n");
        var wrong = build with { Text = build.Text.Replace("new Later(3)", "new Later('bad')", StringComparison.Ordinal) };
        var bad = Project(new("Impl", childFirst ? [child, wrong] : [wrong, child], null, [parts]));
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics.Items, d => d.Message.Contains("number", StringComparison.Ordinal));
    }

    // spec: VM-LAYOUT-011(5), CMP-HIL-021(3)
    [Fact]
    public async Task AnAdoptedPromiseGivesAWiderReadonlyList()
    {
        var app = ImageOf(AtLevel(3, """
            type R = readonly (number | string)[]; const sizes: number[] = [1, 2];
            const v = await new Promise<R>(r => r(Promise.resolve(sizes))); console.log(v, v.length);
            const x = new Promise<R>(r => { void Promise.resolve(1).then(() => r(Promise.resolve(["a"]))); }); console.log(await x);
            try { await new Promise<R>(r => r(Promise.reject(new Error("no")))); } catch (e) { console.log(e instanceof Error && e.message); }
            export {};
            """));
        await CheckLinkedOutput(app, "[1, 2] 2\n[\"a\"]\nno\n");
    }

    // spec: TS-RECORD-004(1), TS-COLLECTION-002(3)
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task GroupsHaveTheTextOfANumber(int level)
    {
        var app = ImageOf(AtLevel(level, """
            const g = Object.groupBy([1, 2, 3, 10], n => n % 4); console.log(g[1], g[0], Object.keys(g).join());
            const w = Object.groupBy(["b", "cc"], (s, i) => -i - 0.5); console.log(Object.keys(w).join(" "), w[-0.5]);
            """));
        await CheckLinkedOutput(app, "[1] undefined 1,2,3\n-0.5 -1.5 [\"b\"]\n");
    }
}
