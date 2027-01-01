namespace Caldril.TypeScript.Frontend.Tests;

// Programs whose parts live in a library: each row is a file of a library and a file of the program that imports it, and
// says what it prints. The same files as one project must print the same. All rows of a layout are compiled together.
public sealed class ProjectSweepTests
{
    private sealed record Row(string Name, string Library, string Program, string Expected, string Middle = "");

    private static readonly Row[] Rows =
    [
        new("a generic function as a callback of an array",
            """
            export function isAbsent<T>(x: T | undefined): boolean { return x === undefined; }
            export function identity<T>(x: T): T { return x; }
            export function wrap<T>(x: T): T[] { return [x]; }
            export function pair<T>(x: T, i: number): { x: T; i: number } { return { x, i }; }
            export function last<T>(a: T, b: T): T { return b; }
            """,
            """
            import { isAbsent, identity, wrap, pair, last } from "LIB";
            const xs = [undefined, "a"];
            console.log(xs.some(isAbsent), ["a"].every(isAbsent), xs.filter(isAbsent).length, xs.findIndex(isAbsent), ["a"].find(isAbsent) === undefined);
            console.log([1, 2].map(identity).join(), [1, 2].flatMap(wrap).join(), ["a", "b"].map(pair)[1].x, [1, 2].reduce(last), ["a"].reduce(last, "z"));
            console.log(Array.from([1, 2], identity).join(), "abcb".replace(/b/g, identity), "abc".replace("b", identity));
            """,
            "true false 1 0 true\n1,2 1,2 b 2 a\n1,2 abcb abc\n"),
        new("a generic type guard as a filter",
            "export function isPresent<T>(x: T | undefined | null): x is T { return x != null; }",
            """
            import { isPresent } from "LIB";
            const ns: number[] = [1, undefined, 3].filter(isPresent);
            console.log(ns.join(), ["a", null].filter(isPresent)[0].length);
            """,
            "1,3 1\n"),
        new("a generic function as a method of an object literal",
            """
            export function identity<T>(x: T): T { return x; }
            export interface Mapper { apply(x: string): string }
            export function run(m: Mapper): string { return m.apply("q"); }
            """,
            """
            import { identity, run } from "LIB";
            console.log(run({ apply: identity }));
            """,
            "q\n"),
        new("a callback that gives nothing, for a type parameter",
            """
            export function run<T>(f: () => T): T { return f(); }
            export const hold = <T,>(f: () => T): (() => T) => () => f();
            export function each<T, U>(xs: T[], f: (x: T) => U): U[] { return xs.map(f); }
            export function all<T>(...fs: (() => T)[]): number { for (const f of fs) f(); return fs.length; }
            export class Batch<T> { constructor(private f: (n: number) => T) {} go(): T { return this.f(1); } }
            export class Lock { n = 0; within<T>(f: () => T): T { this.n++; return f(); } }
            """,
            """
            import { run, hold, each, all, Batch, Lock } from "LIB";
            run(() => { console.log("run"); });
            hold(() => { console.log("hold"); })();
            console.log(each([1, 2], x => { console.log("each", x); }).length, all(() => { console.log("all"); }, () => { }));
            new Batch(n => { console.log("batch", n); }).go();
            const lock = new Lock();
            lock.within(() => { console.log("lock"); });
            console.log(lock.within(() => 5), lock.n, new Batch(n => n + 1).go());
            """,
            "run\nhold\neach 1\neach 2\nall\n2 2\nbatch 1\nlock\n5 2 2\n"),
        new("a callback that only throws",
            """
            export function fail(n: number): never { throw new Error("n" + n); }
            export function attempt<T>(f: () => T): T | string { try { return f(); } catch (e) { return e instanceof Error ? e.message : "?"; } }
            """,
            """
            import { fail, attempt } from "LIB";
            console.log(attempt(() => fail(3)), attempt(() => { throw new Error("x"); }), attempt(() => 4));
            """,
            "n3 x 4\n"),
        new("an async callback that gives nothing",
            """
            export async function retry<T>(f: (n: number) => Promise<T>, times: number): Promise<T> {
                for (let i = 0; ; i++) { try { return await f(i); } catch (e) { if (i >= times) throw e; } }
            }
            """,
            """
            import { retry } from "LIB";
            await retry(async i => { if (i < 2) throw new Error("e"); console.log("done", i); }, 3);
            await Promise.all([retry(async () => { await Promise.resolve(); console.log("a"); }, 0), retry(async () => { console.log("b"); }, 0)]);
            await retry(async i => { if (i < 1) return; console.log("no"); }, 0);
            console.log(await retry(async i => i, 0));
            """,
            "done 2\nb\na\n0\n"),
        new("a class that names an interface it cannot be used as",
            """
            export interface Shape { area(): number; label?: string }
            export class Square implements Shape { constructor(public side: number) {} area(): number { return this.side ** 2; } }
            """,
            """
            import { Square } from "LIB";
            console.log(new Square(3).area());
            """,
            "9\n"),
        new("a library's class where its interface is one of several types",
            """
            export interface Named { label(): string }
            export class Tag implements Named { constructor(private text: string) {} label(): string { return this.text; } }
            export class Sub extends Tag { more = 1; }
            export function show(x?: Named): string { return x ? x.label() : "-"; }
            export function either(x: Named | string): string { return typeof x === "string" ? x : x.label(); }
            """,
            """
            import { Tag, Sub, show, either, type Named } from "LIB";
            const tag = new Tag("a");
            console.log(show(tag), show(new Sub("s")), show(), either(tag), either("b"));
            const kept: { n?: Named } = {};
            kept.n = tag;
            const found: Named | null = [tag].find(t => t.label() === "a") ?? null;
            console.log(kept.n.label(), found === tag, [tag].find(t => t.label() === "z") === undefined);
            const all = new Map<string, Named>([["k", tag]]);
            console.log(all.get("k")?.label(), all.get("q")?.label());
            """,
            "a s - a b\na true true\na undefined\n"),
        new("a list assigned to an Iterable member",
            """
            export interface Batch { items: Iterable<number>; more?: Iterable<number> }
            export class Queue { items: Iterable<number> = []; }
            export type Either = { kind: "a"; items: Iterable<number> } | { kind: "b"; items: Iterable<number>; n: number };
            export const size = (items: Iterable<number>): number => [...items].length;
            export function fill(batch: Batch): Batch { batch.items = [7, 8, 9]; return batch; }
            """,
            """
            import { Queue, size, fill, type Batch, type Either } from "LIB";
            const batch: Batch = { items: [1] };
            batch.items = [1, 2];
            batch.more ??= new Set([1]);
            console.log(size(batch.items), size(batch.more), size(fill(batch).items));
            const queue = new Queue();
            queue.items = [1, 2];
            const widen = (either: Either): number => { either.items = [1, 2, 3]; return size(either.items); };
            console.log(size(queue.items), widen({ kind: "a", items: [] }));
            """,
            "2 1 3\n2 3\n"),
        new("a visitor of any result",
            """
            export interface Visitor<R> { num(n: number): R; add(a: Expr, b: Expr): R }
            export abstract class Expr { abstract accept<R>(v: Visitor<R>): R; }
            class Num extends Expr { constructor(readonly n: number) { super(); } accept<R>(v: Visitor<R>): R { return v.num(this.n); } }
            class Add extends Expr { constructor(readonly a: Expr, readonly b: Expr) { super(); } accept<R>(v: Visitor<R>): R { return v.add(this.a, this.b); } }
            export const num = (n: number): Expr => new Num(n);
            export const add = (a: Expr, b: Expr): Expr => new Add(a, b);
            """,
            """
            import { add, num, type Expr, type Visitor } from "LIB";
            const sum: Visitor<number> = { num: n => n, add: (a, b) => a.accept(sum) + b.accept(sum) };
            const text: Visitor<string> = { num: n => `${n}`, add: (a, b) => `(${a.accept(text)}+${b.accept(text)})` };
            const e = add(num(1), add(num(2), num(3)));
            console.log(e.accept(sum), e.accept(text));
            """,
            "6 (1+(2+3))\n"),
        new("an empty list for a type parameter with an object constraint",
            """
            export interface Shape { area(): number }
            export function total<S extends Shape>(all: S[]): number { return all.reduce((sum, one) => sum + one.area(), 0); }
            """,
            """
            import { total } from "LIB";
            console.log(total([]), total([{ area() { return 2; } }]));
            """,
            "0 2\n"),
        new("three projects in a chain, each giving to the next",
            """
            export enum Level { Low, High }
            export interface Entry { readonly key: string; level: Level }
            export abstract class Store { protected all: Entry[] = []; abstract accepts(x: Entry): boolean; add(x: Entry): boolean { if (!this.accepts(x)) return false; this.all.push(x); return true; } each(f: (x: Entry) => void): void { for (const x of this.all) f(x); } }
            export class Entries extends Store { accepts(x: Entry): boolean { return x.key !== ""; } }
            export async function load<T>(from: () => Promise<T>, otherwise: T): Promise<T> { try { return await from(); } catch { return otherwise; } }
            """,
            """
            import { Report, gather, type Line } from "MID";
            import { Level, type Entry } from "LIB";
            const seen: Entry = { key: "a", level: Level.Low };
            const report: Report = await gather([seen, { key: "", level: Level.High }], async () => ({ key: "z", level: Level.High }));
            report.raise(entry => entry === seen);
            console.log(seen.level === Level.High, report.lines((line: Line) => `${line.text}:${line.level}`).join());
            const failed = await gather([], async () => { throw new Error("no"); });
            console.log(failed.lines(line => line.text).length, failed instanceof Report);
            """,
            "true a:1,z:1\n0 true\n",
            """
            import { Entries, Level, load, type Entry } from "LIB";
            export type Line = { text: string; level: Level };
            export class Report {
                constructor(private store: Entries) {}
                raise(which: (entry: Entry) => boolean): void { this.store.each(entry => { if (which(entry)) entry.level = Level.High; }); }
                lines<R>(make: (line: Line) => R): R[] { const made: R[] = []; this.store.each(entry => { made.push(make({ text: entry.key, level: entry.level })); }); return made; }
            }
            export async function gather(entries: Entry[], last: () => Promise<Entry>): Promise<Report> {
                const store = new Entries();
                for (const entry of entries) store.add(entry);
                store.add(await load<Entry>(last, { key: "", level: Level.Low }));
                return new Report(store);
            }
            """),
        new("instanceof with a class the value cannot have",
            """
            export class Cat { lives = 9; }
            export class Dog { tricks = 2; }
            """,
            """
            import { Cat, Dog } from "LIB";
            const pet: Cat | Dog = new Dog();
            console.log(pet instanceof Cat ? pet.lives : pet.tricks);
            if (pet instanceof Cat) { pet.lives = 1; pet.lives++; }
            """,
            "2\n"),
        new("an emitter of a library in a generic class of another, for the events of the program",
            """
            export type EventMap = Record<string, readonly unknown[]>;
            type Listeners<E extends EventMap> = { [K in keyof E]?: ((...args: E[K]) => void)[] };
            export class Emitter<E extends EventMap> {
              private readonly listeners: Listeners<E> = {};
              on<K extends keyof E>(event: K, f: (...args: E[K]) => void): void { (this.listeners[event] ??= []).push(f); }
              emit<K extends keyof E>(event: K, ...args: E[K]): void { for (const f of this.listeners[event] ?? []) f(...args); }
            }
            """,
            """
            import { Bus } from "MID";
            const bus = new Bus<{ add: [n: number]; say: [text: string, times: number] }>();
            bus.on("add", n => console.log(n + 1));
            bus.on("say", (text, times) => console.log(text.repeat(times)));
            bus.send("add", 1);
            bus.send("say", "ab", 2);
            console.log(bus.log.join());
            """,
            "2\nabab\nadd,say\n",
            """
            import { Emitter, type EventMap } from "LIB";
            export class Bus<E extends EventMap> {
              private readonly inner = new Emitter<E>();
              readonly log: string[] = [];
              on<K extends keyof E>(event: K, f: (...args: E[K]) => void): void { this.inner.on(event, f); }
              send<K extends keyof E>(event: K, ...args: E[K]): void { this.log.push(String(event)); this.inner.emit(event, ...args); }
            }
            """),
    ];

    // Refused before the program runs, with the form to write.
    private const string Reader = """
        export function run<T>(f: () => T): T { return f(); }
        export async function later<T>(f: () => Promise<T>): Promise<T> { return await f(); }
        export interface Source<T> { next(): T }
        export function read<T>(s: Source<T>): T { return s.next(); }
        export function find(k: string) { return k === "a" ? { k, v: 1 } : undefined; }
        export function count<A extends unknown[]>(...all: A): number { all.push(1); return all.length; }
        export class Tag { a = 1; }
        export interface Batch { items: Iterable<number> }
        """;

    [Theory]
    [InlineData("import { run } from \"Lib/l.ts\"; function h(): void { console.log(1); } run(h);", "1")]
    [InlineData("import { later } from \"Lib/l.ts\"; async function h(): Promise<void> { console.log(2); } await later(h);", "2")]
    [InlineData("import { later } from \"Lib/l.ts\"; const p = later(async () => { console.log(3); }); await p;", "3")]
    [InlineData("import { read } from \"Lib/l.ts\"; read({ next() { console.log(4); } });", "4")]
    [InlineData("import type { Batch } from \"Lib/l.ts\"; function f(b: Batch, lists: number[][]): void { [b.items] = lists; console.log([...b.items].join()); } f({ items: [] }, [[5, 6]]);", "5,6")]
    [InlineData("import type { Batch } from \"Lib/l.ts\"; function f(b: Batch, lists: number[][]): void { for (b.items of lists) { } console.log([...b.items].join()); } const b: Batch = { items: [] }; f(b, [[5], [6, 7]]);", "6,7")]
    public async Task ImportedSignaturesPreserveVoidCallbacksAndIterableWrites(string program, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("l.ts", Reader));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", program)]);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("const t = { a: 1 } as Tag;")]
    [InlineData("const t: Tag = { a: 1 };")]
    public async Task APlainObjectCannotStandInForAnImportedClass(string statement)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("l.ts", Reader));
        var program = $"import type {{ Tag }} from \"Lib/l.ts\"; {statement} console.log(t.a);";
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", program));
        Assert.False(compilation.Succeeded);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.StartsWith("Using a plain object as a class instance is not in Caldril at level 3.", diagnostic.Message);
    }

    // The callee writes the array
    // made at the call, including when the caller spreads an existing tuple.
    [Fact]
    public async Task AWritableRestArrayBelongsToTheLibraryCall()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("l.ts", Reader));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { count } from "Lib/l.ts";
            const pair: [number, string] = [1, "a"];
            console.log(count(1, "a"), count(), count(...pair), pair.length, pair[1]);
            """)]);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("3 1 3 2 a\n", run.StandardOutput);
    }

    // spec: CMP-HIL-004(5), CMP-HIL-006(12)
    [Fact]
    public async Task AWritableArrayParameterCannotAliasTheCallersTuple()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("l.ts", """
            export function count<A extends unknown[]>(all: A): number { all.push(1); return all.length; }
            """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module], ("app.ts", """
            import { count } from "Lib/l.ts";
            const pair: [number, string] = [1, "a"];
            count(pair);
            """));
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.False(compilation.Succeeded);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Equal("Using '[number, string]' under the writable array constraint 'unknown[]' is not in Caldril at level 3. " +
            "The call is unsafe because both would be one array, and what is written through the second type could be wrong for the first. " +
            "Use a readonly array constraint or declare the array with the wider item type.", diagnostic.Message);
    }

    [Fact]
    public async Task APatternGivesTheDefaultForAMemberThatOneSideLacks()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], ("l.ts", Reader));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { find } from "Lib/l.ts";
            for (const name of ["a", "b"]) {
                const { k, v = -1 } = find(name) ?? { k: "none" };
                console.log(k, v);
            }
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("a 1\nnone -1\n", run.StandardOutput);
    }

    private static string Expected => string.Concat(Rows.Select(static row => $"# {row.Name}\n{row.Expected}"));

    private static (string Path, string Text)[] Program(string prefix, string middle) =>
        [("app.ts", string.Concat(Rows.Select((_, i) => $"import {{ row as row{i} }} from \"./p{i}\";\n")) +
            string.Concat(Rows.Select((row, i) => $"console.log(\"# {row.Name}\");\nawait row{i}();\n"))),
         .. Rows.Select((row, i) => ($"p{i}.ts", Body(row, $"{prefix}l{i}", $"{middle}m{i}")))];

    // The imports stay at the top of the file; the statements run when the row's turn comes.
    private static string Body(Row row, string from, string middle)
    {
        var lines = row.Program.ReplaceLineEndings("\n").Split('\n');
        var imports = lines.TakeWhile(static line => line.StartsWith("import ", StringComparison.Ordinal)).ToArray();
        return string.Join('\n', imports).Replace("\"LIB\"", $"\"{from}\"").Replace("\"MID\"", $"\"{middle}\"") +
            "\nexport async function row(): Promise<void> {\n" + string.Join('\n', lines.Skip(imports.Length)) + "\n}\n";
    }

    private static (string Path, string Text)[] Library => [.. Rows.Select(static (row, i) => ($"l{i}.ts", row.Library))];

    private static (string Path, string Text)[] Middle(string prefix) =>
        [.. Rows.Select((row, i) => ($"m{i}.ts", row.Middle.Replace("\"LIB\"", $"\"{prefix}l{i}\""))).Where(static file => file.Item2 != "")];

    [Fact]
    public async Task ALibraryAndAProgramMeanWhatTheirFilesMeanTogether()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Lib", [], Library);
        var middle = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Mid", [library], Middle("Lib/"));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library, middle], Program("Lib/", "Mid/"));
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(Expected, run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task TheSameFilesInOneProject()
    {
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [], [.. Program("./", "./"), .. Middle("./"), .. Library]);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal(Expected, run.StandardOutput.Replace("\r\n", "\n"));
    }
}
