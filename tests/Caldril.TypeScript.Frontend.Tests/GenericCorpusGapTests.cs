namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericCorpusGapTests
{
    [Fact]
    public async Task LinkedAsyncCallbackKeepsContextAndResult()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Pipeline", [], ("run.ts", """
            export async function apply<C, R>(context: C, run: (context: C) => Promise<R>): Promise<R> {
                const result = await run(context);
                return result;
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [library], [("app.ts", """
            import { apply } from "Pipeline/run.ts";
            interface Request { readonly path: string }
            interface Reply { readonly length: number }
            const reply = await apply<Request, Reply>({ path: "orders" }, async request => ({ length: request.path.length }));
            console.log(reply.length);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("6\n", run.StandardOutput);
    }

    [Fact]
    public async Task LinkedMethodSelectsTheHandlerForTheEvent()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Events", [], ("events.ts", """
            export class Events<E extends object> {
                send<K extends keyof E>(name: K, data: E[K], handle: (value: E[K]) => void): void {
                    handle(data);
                }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [library], [("app.ts", """
            import { Events } from "Events/events.ts";
            interface Payloads { count: number; text: string }
            const bus = new Events<Payloads>();
            bus.send("count", 3, n => console.log(n + 1));
            bus.send("text", "abc", s => console.log(s.toUpperCase()));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("4\nABC\n", run.StandardOutput);
    }

    [Fact]
    public async Task ImportedGenericFunctionPacksItsInstantiatedRestArray()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Counts", [], ("counts.ts", """
            export function count<T>(base: number, ...items: T[]): number { return base + items.length; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [library], [("app.ts", """
            import { count } from "Counts/counts.ts";
            console.log(count<string>(2), count(3, "a", "b"), count(4, 11));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 5 5\n", run.StandardOutput);
    }

    [Fact]
    public async Task AwaitedOptionalGenericKeepsItsConcreteFields()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Entries", [], ("entries.ts", """
            export interface Entry { readonly id: string }
            export class Entries<T extends Entry> {
                constructor(private readonly item: T) {}
                async find(id: string): Promise<T | undefined> {
                    return this.item.id === id ? this.item : undefined;
                }
                async get(id: string): Promise<T> {
                    const result = await this.find(id);
                    if (!result) throw new Error("missing");
                    return result;
                }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [library], [("app.ts", """
            import { Entries } from "Entries/entries.ts";
            interface Row { readonly id: string; readonly count: number }
            const rows = new Entries<Row>({ id: "one", count: 17 });
            console.log((await rows.get("one")).count);
            try { await rows.get("two"); } catch { console.log("absent"); }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("17\nabsent\n", run.StandardOutput);
    }

    [Fact]
    public async Task ImportedMembersPackRestArguments()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Words", [], ("words.ts", """
            export class Words {
                prefix: string;
                constructor(...parts: string[]) { this.prefix = parts.join("-"); }
                show(separator: string, ...parts: string[]): string {
                    return this.prefix + ":" + parts.join(separator);
                }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level4, [library], [("app.ts", """
            import { Words } from "Words/words.ts";
            const words = new Words("a", "b");
            console.log(words.show("/"), words.show("/", "c", "d"));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("a-b: a-b:c/d\n", run.StandardOutput);
    }

    [Fact]
    public async Task ResultElementsAreConstructedAtTheDestinationType()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Slot { value: number | null }
            const xs = [1, 2];
            const slots: Slot[] = xs.map(x => ({ value: null }));
            slots[1].value = 7;
            function rows(): number[][] { return xs.map(() => []); }
            function fill(rs: number[][]): number { rs[0].push(9); return rs[0][0]; }
            console.log(slots[1].value, fill(rows()), fill(xs.map(() => [])));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("7 9 9\n", run.StandardOutput);
    }

    [Fact]
    public async Task ContextCannotWidenAnExistingWritableArray()
    {
        var result = await Toolchain.CompileAsync("""
            function keep<T>(items: T[]): T[] { return items; }
            const numbers = [1, 2];
            const both: (number | string)[] = keep(numbers);
            both.push("bad");
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Writing or deleting a field through an incompatible type is not in Caldril at level 4."));
    }

    [Fact]
    public async Task SubclassReadsTheBaseMapAtItsOwnBinders()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Entry<V> { value: V }
            class Cache<K,V> {
              entries = new Map<K,Entry<V>>();
              store(k: K, value: V): void { this.entries.set(k, { value }); }
            }
            class Derived<A,B> extends Cache<B,A> {
              read(k: B): A { return this.entries.get(k)!.value; }
            }
            const cache = new Derived<number,string>();
            cache.store("a", 17);
            console.log(cache.read("a"));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("17\n", run.StandardOutput);
    }

    [Fact]
    public async Task ProgramTemplateTakesAndReturnsAnImportedInstantiation()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lists", [], ("list.ts", """
            export class List<T> {
                private readonly items: T[] = [];
                add(value: T): void { this.items.push(value); }
                get(index: number): T { return this.items[index]; }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { List } from "Lists/list.ts";
            function append<T>(xs: List<T>, value: T): List<T> { xs.add(value); return xs; }
            console.log(append(new List<number>(), 3).get(0));
            console.log(append(new List<string>(), "text").get(0));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("3\ntext\n", run.StandardOutput);
    }

    [Fact]
    public async Task IndexedPayloadsKeepTheirMemberTypeAtEachCall()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Events = { count: number; label: string };
            function record<E, K extends keyof E>(key: K, value: E[K]): { payloads: E[K][] } {
              const payloads: E[K][] = [value];
              return { payloads };
            }
            class Bus<E> {
              on<K extends keyof E>(key: K, value: E[K], listener: (x: E[K]) => void): void {
                const log = record<E,K>(key, value);
                listener(log.payloads[0]);
              }
            }
            const bus = new Bus<Events>();
            bus.on("count", 7, n => console.log(n + 2));
            bus.on("label", "caldril", s => console.log(s.length));
            const r = record<Events, "count">("count", 5);
            r.payloads.push(3);
            console.log(r.payloads.join(","));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("9\n7\n5,3\n", run.StandardOutput);
    }

    [Fact]
    public async Task NumericKeysSelectAStringIndexSignature()
    {
        var run = await Toolchain.RunLevel4Async("""
            function pack<E, K extends keyof E>(key: K, payload: E[K]): E[K][] { return [payload]; }
            const xs = pack<{ [key: string]: number }, number>(1, 42);
            console.log(xs.join());
            """);
        Assert.Equal((0, "42\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ClassFieldsAndAliasedResultsSelectTheLiteralKeyBeforeErasure()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Events = { count: number; title: string };
            type Batch<E, P extends keyof E> = { values: E[P][] };
            class Buffer<E, K extends keyof E> {
              values: E[K][] = [];
              add(v: E[K]): void { this.values.push(v); }
            }
            function asBatch<E, K extends keyof E>(b: Buffer<E,K>): Batch<E,K> {
              return { values: b.values };
            }
            const counts = new Buffer<Events, "count">();
            counts.add(17);
            console.log(asBatch(counts).values[0] + 2);
            const titles = new Buffer<Events, "title">();
            titles.add("abc");
            console.log(asBatch(titles).values[0].length);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("19\n3\n", run.StandardOutput);
    }

    [Fact]
    public async Task StoredKeysUseEachClosedClassArgument()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            interface Registration<P> { readonly listener: (p:P)=>void; }
            type KeysOf<T> = keyof T;
            class Counts<E extends Record<string, unknown>> {
              counts = new Map<KeysOf<E>, number>();
              registrations = new Map<keyof E, Registration<never>[]>();
              add<K extends keyof E>(k: K): number {
                const n = (this.counts.get(k) ?? 0) + 1;
                this.counts.set(k, n);
                this.registrations.set(k, [{listener: () => {}}]);
                return this.registrations.get(k)!.length === 1 ? n : 0;
              }
              on<K extends keyof E>(key:K, value:E[K], listener:(p:E[K])=>void):void {
                this.counts.set(key, 0); listener(value);
              }
            }
            function make<T extends Record<string, unknown>>() { return new Counts<T>(); }
            function fixed<T extends {tick:number}>() { return make<T>(); }
            const a = fixed<{tick: number; "room-empty": string}>();
            const b = new Counts<{"other: event": boolean}>();
            console.log(a.add("tick"), b.add("other: event"), a.add("tick"), a.add("room-empty"));
            a.on("tick", 42, n => console.log(n + 1));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("1 1 2 1\n43\n", run.StandardOutput);
    }

    [Fact]
    public async Task ASymbolCanBeStoredAsAKey()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Counts<E extends Record<string, unknown>> {
              counts = new Map<keyof E, number>();
            }
            const b = new Counts<{x: number; [Symbol.iterator]: number}>();
            b.counts.set(Symbol.iterator, 42); console.log(b.counts.get(Symbol.iterator));
            """);
        Assert.Equal((0, "42\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("make<{x: number; [Symbol.iterator]: number}>()")]
    [InlineData("new Box<{x: number; [Symbol.iterator]: number}>()")]
    public async Task AForwardedKeyKeepsTheSymbol(string expression)
    {
        var run = await Toolchain.RunLevel4Async($$"""
            class Box<E extends Record<string, unknown>> { keys = new Set<keyof E>(); }
            function make<T extends Record<string, unknown>>() { return new Box<T>(); }
            const b = {{expression}};
            b.keys.add(Symbol.iterator);
            console.log(b.keys.has(Symbol.iterator), b.keys.has("x"));
            """);
        Assert.Equal((0, "true false\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const b = make<{x: number}>(); b.keys.add('other');", "not assignable")]
    public async Task StoredKeyProofsSurviveForwarding(string use, string reason)
    {
        var result = await Toolchain.CompileAsync("""
            class Box<E extends Record<string, unknown>> { keys = new Set<keyof E>(); }
            function make<T extends Record<string, unknown>>() { return new Box<T>(); }
            """ + "\n" + use);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains(reason));
    }

    [Fact]
    public async Task AParameterCanCarryASymbolKey()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Counts<E extends Record<string, unknown>> { counts = new Map<keyof E, number>(); }
            type DynamicCounts = Counts<{x: number; [Symbol.iterator]: number}>;
            function consume(value: DynamicCounts): void { console.log(value.counts.get(Symbol.iterator)); }
            const c: DynamicCounts = new Counts(); c.counts.set(Symbol.iterator, 42); consume(c);
            """);
        Assert.Equal((0, "42\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AnAssertionCannotChangeTheElementTypeOfAnExistingListenerArray()
    {
        var result = await Toolchain.CompileAsync("""
            interface Registration<T> { readonly listener: (p:T) => void }
            function bucket<E,K extends keyof E>(list:Registration<never>[]):Registration<E[K]>[] {
              return list as Registration<E[K]>[];
            }
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Message.Contains("Asserting an object type without a distinguishing tag is not in Caldril at level 4."));
    }

    [Fact]
    public async Task CallRejectsAPayloadForAnotherMember()
    {
        var result = await Toolchain.CompileAsync("""
            type Events = { count: number; title: string };
            function on<K extends keyof Events>(key: K, value: Events[K]): void {}
            on("count", "bad");
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.ExternalCode == "TS2345");
    }

    [Fact]
    public async Task GenericDispatchPassesTheSelectedPayloadToTheOverride()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Events = { count: number; title: string };
            class Base<E> {
              show<K extends keyof E>(k: K, v: E[K], f: (x: E[K]) => void): void { f(v); }
            }
            class Derived<T> extends Base<T> {
              override show<P extends keyof T>(k: P, v: T[P], f: (x: T[P]) => void): void {
                console.log("derived"); f(v);
              }
            }
            function use(b: Base<Events>): void { b.show("count", 4, n => console.log(n + 1)); }
            use(new Derived<Events>());
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("derived\n5\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnOverrideMayStoreItsArgumentInAnOptionalArray()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Base { check<T>(x: T): void {} }
            class Derived extends Base {
              override check<P>(x: P): void { const a: (P | undefined)[] = [x]; console.log(a.join()); }
            }
            const b: Base = new Derived(); b.check(42);
            """);
        Assert.Equal((0, "42\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task ForwardedAndOverloadedCallsPassTheSelectedMember()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Events = { count: number; title: string };
            function empty<E,K extends keyof E>(k: K): E[K][] { return []; }
            function forward<E,K extends keyof E>(k: K): number { return empty<E,K>(k).length; }
            function wrap<E,K extends keyof E>(k: K, v: E[K]): E[K][];
            function wrap<T,P extends keyof T>(k: P, v: T[P]): T[P][] { return [v]; }
            console.log(forward<Events,"count">("count"), wrap<Events,"title">("title", "caldril")[0].length);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("0 7\n", run.StandardOutput);
    }

    [Fact]
    public async Task AConstructedFieldCanHoldANumericIndexResult()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Buffer<E,K extends keyof E> { values: E[K][] = []; }
            const b = new Buffer<{ [key: string]: number }, number>();
            b.values.push(42); console.log(b.values.join());
            """);
        Assert.Equal((0, "42\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task SelectionPreservesUnionsAndOptionalMembers()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            type Events = { kind: "count"; item: number } | { kind: "title"; item: string };
            type Details = { count: number; title: string; extra?: boolean };
            function packet<E,K extends keyof E>(k: K, v: E[K]): E[K][] { return [v]; }
            const count = packet<Events, "item">("item", 17);
            const label = packet<Details, "count" | "title">("title", "caldril");
            const maybe = packet<Details, "extra">("extra", undefined);
            console.log(count[0]);
            console.log(label[0]);
            console.log(maybe[0] === undefined);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("17\ncaldril\ntrue\n", run.StandardOutput);
    }
}
