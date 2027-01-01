using Caldril.TypeScript.Frontend.Hil;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class HilLibraryTests
{
    // spec: CMP-EMIT-013(1), CMP-DRIVER-008(5). Nominal lineage
    // includes ambient declarations such as Error. No checker run, including
    // a metadata pass in a long-lived worker, may affect the provider key.
    [Fact]
    public async Task ObjectBytesAreIndependentOfEarlierInspections()
    {
        var project = new TypeScriptProject("Shapes", [new("api.ts", """
            export class Trouble extends Error { constructor() { super("bad"); } }
            export function message(reason: Error): string { return reason.message; }
            """)], null, []) { RuntimeLibrary = await Toolchain.RuntimeLibraryAsync() };
        var first = Toolchain.CompileProject(project);
        Assert.True(first.Succeeded, TypeScriptProjects.Describe(first));
        var inspection = TypeScriptCompiler.CompileProject(project, metadataOnly: true);
        Assert.False(inspection.Diagnostics.HasErrors, TypeScriptProjects.Describe(inspection));
        var second = Toolchain.CompileProject(project);
        Assert.True(second.Succeeded, TypeScriptProjects.Describe(second));
        Assert.Equal(first.Library!.Bytes.ToArray(), second.Library!.Bytes.ToArray());
        Assert.Equal(first.Library.Digest, second.Library.Digest);
    }

    // spec: CMP-HIL-007. Round-trip without an RMOD, including a
    // growing tuple argument and an effect the importer never requests.
    [Fact]
    public async Task PublicationDoesNotStartUnrequestedFiles()
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var declarations = TypeScriptDeclarations.Read(Path.Combine(AppContext.BaseDirectory, "typescript"),
            "lib.esnext.full.d.ts", required: true);
        Frontend.TypeScriptLibrary[] inputs = [];
        TypeScriptCompilation Compile(string name, string? main, params TypeScriptSourceFile[] files) =>
            TypeScriptCompiler.CompileHil(new(name, [.. files], main, [.. inputs]) { RuntimeLibrary = runtime },
                4, declarations, TestContext.Current.CancellationToken);
        var library = Compile("Lib", null,
            new("lib.ts", """
                console.log("loaded");
                export class Seq<T> {
                    constructor(readonly x: T) {}
                    zip<U>(y: U): Seq<[T, U]> { return new Seq<[T, U]>([this.x, y]); }
                }
                """),
            new("unused.ts", """console.log("unused"); export const unused = 1;"""));
        Assert.False(library.Diagnostics.HasErrors, TypeScriptProjects.Describe(library));
        Assert.Null(library.Image);
        inputs = [Frontend.TypeScriptLibrary.Read(library.Library!.Bytes)];
        var app = Compile("App", "app.ts", new TypeScriptSourceFile("app.ts",
            """import {Seq} from "Lib/lib"; console.log(new Seq(1).zip("a").x.length);"""));
        Assert.True(app.Succeeded, TypeScriptProjects.Describe(app));
        var run = await Toolchain.RunImageAsync(app.Image!);
        Assert.Equal("loaded\n2\n", run.StandardOutput);
    }

    // spec: CMP-HIL-009(3). A record declared in one library and returned in a
    // readonly list by another is decoded once for each. One call must settle
    // the slots of both: a second pass lowers the whole program again.
    [Fact]
    public async Task AReadonlyListOfAnotherLibrarysRecordsIsLoweredOnce()
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        List<Frontend.TypeScriptLibrary> inputs = [];
        TypeScriptCompilation Compile(string name, string? main, string text)
        {
            var made = Toolchain.CompileProject(new TypeScriptProject(name, [new("main.ts", text)], main, [.. inputs]) { RuntimeLibrary = runtime });
            Assert.True(made.Succeeded, TypeScriptProjects.Describe(made));
            if (made.Library is { } library) inputs.Add(Frontend.TypeScriptLibrary.Read(library.Bytes));
            return made;
        }
        Compile("ListRows", null, "export interface Row { readonly name: string; readonly size?: number; readonly inner?: readonly Row[] }");
        Compile("ListTable", null, """
            import type { Row } from "ListRows/main.ts";
            export class Table {
                private readonly rows: Row[] = [];
                add(name: string): this { this.rows.push({ name }); return this; }
                inputs(): readonly Row[] { return this.rows; }
            }
            """);
        List<string> repeated = [];
        void Repeats(string module) { lock (repeated) repeated.Add(module); }
        TypeScriptCompiler.LoweringRepeated += Repeats;
        try
        {
            var app = Compile("ListApp", "main.ts", """
                import type { Row } from "ListRows/main.ts"; import { Table } from "ListTable/main.ts";
                class Part { readonly inputs: readonly Row[] = new Table().add("a").inputs(); }
                console.log(new Part() instanceof Part);
                """);
            Assert.Equal("true\n", (await Toolchain.RunImageAsync(app.Image!)).StandardOutput);
        }
        finally { TypeScriptCompiler.LoweringRepeated -= Repeats; }
        lock (repeated) Assert.DoesNotContain("ListApp", repeated);
    }

    // With CalledOnly a program compiles the methods of a linked class that it can call: directly, through a base class, through
    // an override of its own, through an interface, as a value, through toString, a getter or a symbol. The others are left out.
    // Without it every method is compiled, and the program does the same.
    // spec: VM-VER-017(3)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyTheCalledMethodsOfALinkedClassAreCompiled(bool calledOnly)
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var library = Toolchain.CompileProject(new TypeScriptProject("Zoo", [new("main.ts", """
            export abstract class Animal {
                constructor(readonly name: string) {}
                abstract sound(): string;
                speak(): string { return this.name + " " + this.sound(); }
                unusedInBase(): string { return this.unusedToo(); }
                unusedToo(): string { return "unused"; }
                legs(): number { return 4; }
                toString(): string { return "<" + this.name + ">"; }
                get size(): number { return this.legs() * 10; }
            }
            export class Dog extends Animal { sound(): string { return "woof"; } dig(): string { return "digs"; } }
            export class Bird extends Animal {
                sound(): string { return "tweet"; }
                override legs(): number { return 2; }
                *[Symbol.iterator](): Generator<number> { yield 7; yield 8; }
            }
            export class Oops extends Error { constructor() { super("bad"); } hint(): string { return "hint"; } unusedHint(): string { return "x"; } }
            export function legsOf(animals: readonly Animal[]): number { let n = 0; for (const a of animals) n += a.legs(); return n; }
            """)], null, []) { RuntimeLibrary = runtime });
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        var app = Toolchain.CompileProject(new TypeScriptProject("App", [new("main.ts", """
            import { Animal, Bird, Dog, Oops, legsOf } from "Zoo/main.ts";
            class Cat extends Animal { sound(): string { return "meow"; } override legs(): number { return 3; } mine(): string { return "mine"; } }
            interface Digger { dig(): string }
            const digger: Digger = new Dog("rex");
            const all: Animal[] = [new Dog("rex"), new Bird("tit"), new Cat("tom")];
            for (const a of all) console.log(a.speak(), a.size, String(a));
            console.log(legsOf(all), digger.dig(), [...new Bird("b")].join());
            try { throw new Oops(); } catch (e) { if (e instanceof Oops) console.log(e.hint(), e.message); }
            """)], "main.ts", [Frontend.TypeScriptLibrary.Read(library.Library!.Bytes)]) { RuntimeLibrary = runtime, CalledOnly = calledOnly });
        Assert.True(app.Succeeded, TypeScriptProjects.Describe(app));
        var run = await Toolchain.RunImageAsync(app.Image!);
        Assert.Equal("rex woof 40 <rex>\ntit tweet 20 <tit>\ntom meow 30 <tom>\n9 digs 7,8\nhint bad\n", run.StandardOutput);
        var names = app.Image!.Functions.Select(function => function.Identity.Name).ToArray();
        Assert.Contains("Animal.speak", names);
        Assert.Contains("Cat.mine", names);
        Assert.Equal(!calledOnly, names.Contains("Animal.unusedInBase"));
        Assert.Equal(!calledOnly, names.Contains("Animal.unusedToo"));
        Assert.Equal(!calledOnly, names.Contains("Oops.unusedHint"));
    }

    // A method reached only through an interface is compiled late. The records it makes still
    // have the views and the tests that other code asked for before that.
    // spec: CMP-HIL-011(2), VM-EXEC-015(1)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARecordMadeByALateMethodHasEveryViewAndTest(bool calledOnly)
    {
        var runtime = await Toolchain.RuntimeLibraryAsync();
        var library = Toolchain.CompileAtLevel(Toolchain.Level3.Value, new TypeScriptProject("Late", [new("main.ts", """
            export class Box<T> { constructor(readonly value: T) {} }
            export interface Item { readonly name: string; readonly size?: number; readonly unit?: string }
            export interface Maker { make(): Box<Item>; list(): Map<string, Item> }
            class Hidden implements Maker {
                make(): Box<Item> { return new Box<Item>({ name: "a", size: 1 }); }
                list(): Map<string, Item> { const m = new Map<string, Item>(); m.set("k", { name: "b", unit: "mm" }); return m; }
            }
            export function maker(): Maker { return new Hidden(); }
            export type Tagged = { readonly kind: "a"; readonly left: number } | { readonly kind: "b"; readonly right: number };
            export interface Tagger { tag(): Box<Tagged> }
            class HiddenTagger implements Tagger { tag(): Box<Tagged> { return new Box<Tagged>({ kind: "b", right: 2 }); } }
            export function tagger(): Tagger { return new HiddenTagger(); }
            """)], null, []) { RuntimeLibrary = runtime });
        Assert.True(library.Succeeded, TypeScriptProjects.Describe(library));
        var app = Toolchain.CompileAtLevel(Toolchain.Level3.Value, new TypeScriptProject("App", [new("main.ts", """
            import { maker, tagger } from "Late/main.ts";
            const made = maker();
            const item = made.make().value;
            console.log(item.name, item.size, item.unit === undefined);
            for (const one of made.list().values()) console.log(one.name, one.size === undefined, one.unit);
            const tagged = tagger().tag().value as { readonly kind: "b"; readonly right: number };
            console.log(tagged.kind, tagged.right);
            """)], "main.ts", [Frontend.TypeScriptLibrary.Read(library.Library!.Bytes)]) { RuntimeLibrary = runtime, CalledOnly = calledOnly });
        Assert.True(app.Succeeded, TypeScriptProjects.Describe(app));
        var run = await Toolchain.RunImageAsync(app.Image!);
        Assert.Equal("a 1 true\nb true mm\nb 2\n", run.StandardOutput);
    }
}
