namespace Caldril.TypeScript.Frontend.Tests;

public sealed class MappedFieldsAndArgumentsTests
{
    [Fact]
    public async Task TemplateAndStringConvertEachConstrainedArmOnce()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            let calls = 0;
            function next<T extends string | number>(x: T): T { calls++; return x; }
            function show<T extends string | number>(x: T): string {
                return `[${next(x)}] ` + String(next(x));
            }
            console.log(show(12.75)); console.log(show("007")); console.log(calls);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("[12.75] 12.75\n[007] 007\n4\n", run.StandardOutput);
    }

    [Fact]
    public async Task OptionalCallRecoversThePresentTypeParametersConstraint()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Described { describe(prefix: string): string }
            class Entry implements Described { describe(prefix: string): string { return prefix + "entry"; } }
            let calls = 0;
            function prefix(): string { calls++; return ":"; }
            function text<T extends Described>(value: T | undefined): string {
                return value?.describe(prefix()) ?? "missing";
            }
            console.log(text(new Entry())); console.log(text<Entry>(undefined)); console.log(calls);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal(":entry\nmissing\n1\n", run.StandardOutput);
    }

    [Fact]
    public async Task CallingAUnionUsesEachClosuresOwnResultConvention()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type F = ((x: number) => string) | ((x: number) => number | undefined);
            let calls = 0;
            function choose(f: F): F { calls++; return f; }
            const text = (x: number): string => "n" + x;
            const number = (x: number): number | undefined => x === 3 ? undefined : x * 2;
            const fs: F[] = [text, number, number];
            for (const f of fs) console.log(choose(f)(calls) ?? "missing");
            console.log(calls);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("n1\n4\nmissing\n3\n", run.StandardOutput);
    }

    [Fact]
    public async Task UnionCallAcceptsATupleSpread()
    {
        var run = await Toolchain.RunLevel4Async("""
            function use(f: ((x: number) => number) | (() => { n: number }), xs: [number]): void {
                const result = f(...xs);
                console.log(typeof result === "number" ? result : result.n);
            }
            use((x: number) => x + 1, [1]);
            use(() => ({n: 3}), [4]);
            """);
        Assert.Equal((0, "2\n3\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ConstructedClassSuppliesItsDeclaredSelfConstraint()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Copy<T> { copy(): T }
            class Cell<X> implements Copy<Cell<X>> {
                value: X;
                constructor(value: X) { this.value = value; }
                copy(): Cell<X> { return new Cell(this.value); }
            }
            function twice<T extends Copy<T>>(x: T): T { return x.copy().copy(); }
            function relay<U extends Copy<U>>(x: U): U { return twice(x); }
            console.log(twice(new Cell(3)).value); console.log(relay(new Cell("one")).value);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3\none\n", run.StandardOutput);
    }

    [Fact]
    public async Task SpreadSharesTheNestedRecordWithItsReadonlyView()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Key = "x" | "y";
            interface Report { readonly counts: Readonly<Record<Key, number>> }
            const counts: Record<Key, number> = { x: 1, y: 2 };
            const initial = { counts };
            const report: Report = { ...initial };
            counts.y = 17;
            console.log(report.counts === counts, report.counts.y);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true 17\n", run.StandardOutput);
    }

    [Fact]
    public async Task ImportedReferencesSurviveShapeSlots()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lists", [], ("list.ts", """
            export class List<T> {
                private readonly items: T[] = [];
                add(value: T): void { this.items.push(value); }
                get(index: number): T { return this.items[index]; }
                length(): number { return this.items.length; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { List } from "Lists/list.ts";
            interface Tokens { words: List<string> }
            const words = new List<string>();
            const tokens: Tokens = { words };
            tokens.words.add("one");
            console.log(tokens.words === words, words.get(0));
            tokens.words = new List<string>();
            console.log(tokens.words === words, tokens.words.length());
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true one\nfalse 0\n", run.StandardOutput);
    }

    [Fact]
    public async Task VoidArgumentOccupiesAFieldAndPassesThroughACallback()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Signal<T> {
                value: T;
                constructor(value: T) { this.value = value; }
                send(f: (v: T) => void): void { f(this.value); }
            }
            function act(): void { console.log("act"); }
            const signal = new Signal<void>(act());
            signal.send(v => console.log(typeof v));
            signal.send(() => console.log("done"));
            const saved = signal.value;
            function read(): void { console.log(typeof saved); }
            class Stored { value: void = saved; static last: void = saved; }
            function inspect(): void {
                let empty: void;
                const unit = read();
                console.log([typeof unit, typeof empty, typeof new Stored().value, typeof Stored.last].join(" "));
            }
            inspect();
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("act\nundefined\ndone\nundefined\nundefined undefined undefined undefined\n", run.StandardOutput);
    }

    [Fact]
    public async Task MappedFieldsChooseTheMemberAtEachInstantiation()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Columns<E> = { [P in keyof E]: E[P][] };
            class Table<E extends Record<string, unknown>> {
                fields: Columns<E>;
                constructor(fields: Columns<E>) { this.fields = fields; }
                get<K extends keyof E>(key: K): E[K][] { return this.fields[key]; }
                replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
            }
            type Row = { n: number; text: string };
            const numbers = [2];
            const a = new Table<Row>({ n: numbers, text: ["one"] });
            const b = new Table<{ flags: boolean }>({ flags: [false] });
            const subset = new Table<{ n: number }>(a.fields);
            const c = new Table<{ n: string }>({ n: ["nine"] });
            subset.get("n").push(3);
            a.replace("text", ["two"]);
            console.log(numbers.join(",") + " " + a.fields.text[0]);
            console.log(b.get("flags")[0], c.get("n")[0], a.get("text")[0]);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2,3 two\nfalse nine two\n", run.StandardOutput);
    }

    [Fact]
    public async Task MappedFieldAcceptsASymbolKeyInASignature()
    {
        var result = await Toolchain.CompileAsync("""
            type Columns<E> = { [P in keyof E]: E[P][] };
            class Table<E extends Record<string, unknown>> {
                fields: Columns<E>;
                constructor(fields: Columns<E>) { this.fields = fields; }
            }
            function f(t: Table<{ x: number; [Symbol.iterator]: number }>): void {}
            """);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
    }

    [Fact]
    public async Task VoidReturningCallbackKeepsItsIdentityAndDiscardsTheResult()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function call<T>(body: () => T, original: () => T): T {
                console.log(body === original);
                return body();
            }
            let times = 0;
            const effect: () => void = () => { times++; };
            call<void>(effect, effect);
            console.log(call<number>(() => 5, () => 6));
            console.log(times);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("true\nfalse\n5\n1\n", run.StandardOutput);
    }

    [Theory]
    [InlineData("t.replace(\"id\", [3]);", "readonly")]
    [InlineData("t.replace<\"name\" | \"active\">(\"name\", [true]);", "different member types")]
    public async Task MappedWritesNeedTheSelectedMember(string write, string reason)
    {
        var result = await Toolchain.CompileAsync("""
            type Columns<E> = { [P in keyof E]: E[P][] };
            class Table<E extends Record<string, unknown>> {
                fields: Columns<E>;
                constructor(fields: Columns<E>) { this.fields = fields; }
                replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
            }
            const t = new Table<{ readonly id: number; name: string; active: boolean }>({ id: [2], name: ["a"], active: [] });
            """ + "\n" + write);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason));
    }

    [Fact]
    public async Task ImportedClassReadThroughAShapeRetainsItsDeclaredType()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("shapes.ts", """
            export class Size { constructor(readonly width: number, readonly height: number) {} }
            export class Square { constructor(readonly side: number) {} }
            export function sizeOf(square: Square): Size { return new Size(square.side, square.side); }
            export function sameSize(a: Size, b: Size): boolean { return a.width === b.width && a.height === b.height; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Square, sizeOf, sameSize, type Size } from "Shapes/shapes.ts";
            interface Result { size: Size }
            const size = sizeOf(new Square(3));
            const result: Result = { size };
            console.log(result.size.width, sameSize(result.size, size));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3 true\n", run.StandardOutput);
    }

    [Fact]
    public async Task OmittedAndExplicitVoidSlotsHoldTheSameUnit()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            function f<T>(x: T): number { return 1; }
            const use: (x: void) => number = (x: void) => f<void>(x);
            console.log(f<void>(undefined), use());
            function act(): void { console.log("act"); }
            interface Cell<T> { value: T }
            const cell: Cell<void> = { value: act() };
            const array: void[] = [act(), undefined];
            const map = new Map<string, void>();
            map.set("key", act());
            console.log(typeof cell.value); console.log(array.length, map.has("key"));
            const units = [1, 2].map(x => console.log(x));
            console.log(units.length, typeof units[0]);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 1\nact\nact\nact\nundefined\n2 true\n1\n2\n2 undefined\n", run.StandardOutput);
    }

    // spec: CMP-HIL-006(15)
    [Fact]
    public async Task AnInstantiatedKeyMaySelectEqualWritableTypes()
    {
        var run = await Toolchain.RunLevel4Async("""
            type Row={readonly id:number; a:number; b:number};
            type Columns={ [P in keyof Row]: Row[P][] };
            function set<K extends keyof Row>(c:Columns,k:K,v:Row[K][]){ c[k]=v; }
            const c:Columns={id:[1],a:[2],b:[3]};
            set<'a'|'b'>(c,'b',[4]);
            console.log(c.id.join(), c.b.join());
            """);
        Assert.Equal((0, "1 4\n"), (run.ExitCode, run.StandardOutput));
    }

    // spec: CMP-HIL-006(15)
    [Fact]
    public async Task WiderGenericArgumentsCanSupplyAMatchingPair()
    {
        var run = await Toolchain.RunLevel4Async("""
            type Columns<E> = { [P in keyof E]: E[P][] };
            class Table<E extends Record<string, unknown>> {
                fields: Columns<E>;
                constructor(fields: Columns<E>) { this.fields = fields; }
                replace<K extends keyof E>(key: K, values: E[K][]): void { this.fields[key] = values; }
            }
            const t = new Table<{name:string; active:boolean}>({ name: ['a'],active:[true] });
            t.replace<'name'|'active'>('name', ['b']);
            console.log(t.fields.name.join());
            """);
        Assert.Equal((0, "b\n"), (run.ExitCode, run.StandardOutput));
    }
}
