using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class StaticStateTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static async Task<string> RunProjectAsync((string Path, string Text)[] files, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileProjectAndRunAsync("app.ts", files, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput;
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    private static async Task<IReadOnlyList<Diagnostic>> ErrorsAsync(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded, "the program compiled");
        return [.. compilation.Diagnostics.Items.Where(static d => d.Severity == DiagnosticSeverity.Error)];
    }

    // ---- static fields and static blocks -------------------------------------------------------

    // Mutable static fields, a static block and `static readonly` fields whose initializers call a
    // static method and read other static fields: initialized in source order where the class is
    // declared, then read, written, compounded and incremented through the class.
    [Fact]
    public async Task StaticFieldsAndBlocksInitializeInSourceOrder()
    {
        var output = await RunAsync("""
            class Counter {
              static count = 0;
              static readonly log: string[] = [];
              static next(): number { Counter.count += 1; Counter.log.push("n" + Counter.count); return Counter.count; }
              static { console.log("block " + Counter.count); Counter.count = 10; }
              static readonly first = Counter.next();
              static label = `first ${Counter.first}`;
            }
            console.log(Counter.count, Counter.first, Counter.label);
            Counter.count++;
            Counter.count *= 2;
            console.log(Counter.next());
            console.log(Counter.log.join(","));
            """);
        Assert.Equal(Lines("block 0", "11 11 first 11", "25", "n11,n25"), output);
    }

    // `this` in a static member is its class and `super` its base, as TypeScript types them: in
    // methods, field initializers and static blocks, for fields, methods and constants. A read of
    // a base's static field through a derived class reads the base's field.
    [Fact]
    public async Task ThisAndSuperInStaticMembersAreTheClassAndItsBase()
    {
        var output = await RunAsync("""
            class Base {
              static base = 5;
              static readonly unit = 2;
              static twice(n: number): number { return n * 2; }
              static describe(): string { return `base ${this.base} unit ${this.unit}`; }
              static bump(): void { this.base += 1; }
            }
            class Derived extends Base {
              static derived = super.twice(Base.base);
              static total(): number { return super.twice(this.derived) + this.base + Derived.base; }
              static { this.derived += 1; }
            }
            console.log(Derived.derived, Derived.total());
            Base.bump();
            console.log(`${Base.describe()} ${Derived.base} ${Derived.unit}`);
            const make = () => Base.describe();
            console.log(make());
            """);
        Assert.Equal(Lines("11 32", "base 6 unit 2 6 2", "base 6 unit 2"), output);
    }

    // A `static readonly` object is one object per isolate, so it keeps its identity; static
    // fields hold arrays, nullable objects (narrowed where they are read) and functions, and
    // `new this()` constructs the class.
    [Fact]
    public async Task StaticFieldsHoldObjectsArraysAndFunctions()
    {
        var output = await RunAsync("""
            class Point { x: number; y: number; constructor(x: number, y: number) { this.x = x; this.y = y; } }
            class Geometry {
              static readonly ORIGIN = new Point(0, 0);
              static points: Point[] = [Geometry.ORIGIN];
              static last: Point | null = null;
              static handler: (p: Point) => string = (p: Point) => `(${p.x}, ${p.y})`;
              static make(): Geometry { return new this(); }
              static remember(p: Point): void { this.last = p; this.points.push(p); }
            }
            console.log(Geometry.ORIGIN === Geometry.ORIGIN, Geometry.points[0] === Geometry.ORIGIN);
            console.log(Geometry.last === null);
            Geometry.remember(new Point(3, 4));
            if (Geometry.last !== null) console.log(Geometry.last.x + Geometry.last.y);
            console.log(Geometry.points.length, Geometry.handler(Geometry.points[1]));
            console.log(Geometry.make() instanceof Geometry);
            """);
        Assert.Equal(Lines("true true", "true", "7", "2 (3, 4)", "true"), output);
    }

    // Instances count themselves in static state from their constructor, and a static method
    // reads it through `this`.
    [Fact]
    public async Task ConstructorsWriteStaticState()
    {
        var output = await RunAsync("""
            class Item {
              static made = 0;
              static readonly all: Item[] = [];
              readonly id: number;
              constructor() { Item.made++; this.id = Item.made; Item.all.push(this); }
              static latest(): Item | null { return this.all.length === 0 ? null : this.all[this.all.length - 1]; }
            }
            console.log(Item.latest() === null);
            new Item(); new Item(); const third = new Item();
            console.log(Item.made, third.id, Item.latest() === third, Item.all.length);
            """);
        Assert.Equal(Lines("true", "3 3 true 3"), output);
    }

    // Private static state behind static accessors, a static field without an initializer whose
    // type holds the absent value, and an async static method that writes static state after an
    // await.
    [Fact]
    public async Task PrivateStaticStateAccessorsAndTasks()
    {
        var output = await RunAsync("""
            class Thermostat {
              private static celsius = 20;
              static note?: string;
              static get fahrenheit(): number { return Thermostat.celsius * 9 / 5 + 32; }
              static set fahrenheit(f: number) { Thermostat.celsius = (f - 32) * 5 / 9; }
              static async settle(target: number): Promise<number> {
                await Thermostat.pause();
                Thermostat.celsius = target;
                return Thermostat.celsius;
              }
              static async pause(): Promise<void> {}
            }
            console.log(Thermostat.fahrenheit, Thermostat.note);
            Thermostat.fahrenheit = 212;
            Thermostat.note = "boiling";
            console.log(Thermostat.fahrenheit, Thermostat.note);
            console.log(await Thermostat.settle(25), Thermostat.fahrenheit);
            """);
        Assert.Equal(Lines("68 undefined", "212 boiling", "25 77"), output);
    }

    // A read that requires a value needs proof of initialization at level 4.
    [Fact]
    public async Task AStaticFieldWithoutAnInitializerNeedsATypeWithUndefined()
    {
        Assert.Equal(Lines("undefined", "7"), await RunAsync("class Slot { static value: number | undefined; }\nconsole.log(Slot.value);\nSlot.value = 7;\nconsole.log(Slot.value);"));
        var errors = await ErrorsAsync("class Slot { static value: number; }\nconsole.log(Slot.value);");
        Assert.Equal(FirstRead, Assert.Single(errors).Message);
        var assigned = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value,
            "class Slot { static value: number; } Slot.value = 7; console.log(Slot.value);");
        Assert.Equal((0, "7\n"), (assigned.ExitCode, assigned.StandardOutput));
    }

    // A static field read before its class's declaration has run (by a function the top-level
    // code calls earlier) traps NullDeref, naming the field; it never sees a zero value.
    [Fact]
    public async Task AStaticFieldReadBeforeItsClassHasRunTraps()
    {
        var run = await Toolchain.CompileAndRunAsync("function peek(): number { return Config.level; }\nconsole.log(peek());\nclass Config { static level = 3; }", expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.Equal("", run.StandardOutput);
        Assert.Contains("trap NullDeref: program.ts:1:34: FirstValue of class Config", run.StandardError, StringComparison.Ordinal);
    }

    // ---- across files ---------------------------------------------------------------------------

    // Another file reads a class's static field live, through the class, a namespace import or a
    // function of a third file, and writes it through the class: the field is initialized when
    // its file is constructed, before any importer runs.
    [Fact]
    public async Task OtherFilesReadAndWriteStaticStateLive()
    {
        Assert.Equal("12 12 count=12 created=c0\n", await RunProjectAsync(
        [
            ("app.ts", """
                import { Counter } from "./counter.ts";
                import * as counters from "./counter.ts";
                import { report } from "./report.ts";
                Counter.bump();
                Counter.count += 10;
                counters.Counter.bump();
                console.log(Counter.count, counters.Counter.count, report());
                """),
            ("counter.ts", """
                export class Counter {
                  static count = 0;
                  static readonly created = Counter.stamp();
                  static stamp(): string { return "c" + Counter.count; }
                  static bump(): void { Counter.count++; }
                }
                """),
            ("report.ts", """
                import { Counter } from "./counter.ts";
                export function report(): string { return `count=${Counter.count} created=${Counter.created}`; }
                """),
        ]));
    }

    // A static block runs as its file is constructed, in the import graph's order: the registry
    // before the plugin that imports it, both before the program.
    [Fact]
    public async Task StaticBlocksRunInTheImportGraphsOrder()
    {
        Assert.Equal("registry ready\nplugin registered 1\nplugin,app\n", await RunProjectAsync(
        [
            ("app.ts", "import { Registry } from \"./registry.ts\";\nimport \"./plugin.ts\";\nRegistry.add(\"app\");\nconsole.log(Registry.names.join(\",\"));"),
            ("registry.ts", """
                export class Registry {
                  static names: string[] = [];
                  static { console.log("registry ready"); }
                  static add(name: string): void { Registry.names.push(name); }
                }
                """),
            ("plugin.ts", "import { Registry } from \"./registry.ts\";\nRegistry.add(\"plugin\");\nconsole.log(\"plugin registered \" + Registry.names.length);"),
        ]));
    }

    // A static block declares locals, loops with a closure per turn, uses `this` in an arrow
    // function and catches its own error, in a library file listed before the program; that
    // file's functions keep closures over their locals, as every file's do; a default-exported
    // class's static field is written through its import.
    [Fact]
    public async Task StaticBlocksAndClosuresInALibraryFile()
    {
        Assert.Equal("caught bad\n0,10,20 3 3\n", await RunProjectAsync(
        [
            ("registry.ts", """
                export class Registry {
                  static readers: (() => number)[] = [];
                  static total = 0;
                  static {
                    for (let i = 0; i < 3; i++) { Registry.readers.push(() => i * 10); }
                    [1, 2].forEach((n: number) => { this.total += n; });
                    try { throw new Error("bad"); } catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
                  }
                }
                export function counter(): () => number { let n = 0; return () => { n = n + 1; return n; }; }
                """),
            ("settings.ts", "export default class Settings { static level = 1; }"),
            ("app.ts", """
                import { Registry, counter } from "./registry.ts";
                import Settings from "./settings.ts";
                const next = counter();
                next();
                Settings.level += next();
                console.log(`${Registry.readers.map((read: () => number) => read()).join(",")} ${Registry.total} ${Settings.level}`);
                """),
        ]));
    }

    // Static fields and module bindings of one file are one construction in source order: a
    // static initializer reads a `let` declared before its class, and a later `let` reads the
    // static field.
    [Fact]
    public async Task StaticFieldsAndModuleBindingsInterleaveInSourceOrder()
    {
        Assert.Equal(Lines("6"), await RunAsync("let a = 1;\nclass C {\n  static b = a + 1;\n}\nlet c = C.b + 1;\nfunction f(): number { return c + C.b + a; }\nconsole.log(f());"));
    }

    // spec: CMP-HIL-024(1,2), RMOD-SECTIONS-008(1)
    [Fact]
    public async Task AnExecutablesStaticBlockRunsInMain()
    {
        var compilation = await Toolchain.CompileProjectAsync("app.ts",
            ("app.ts", "import { Registry } from \"./registry.ts\";\nconsole.log(Registry.names.length, Registry.size, Registry.K);"),
            ("registry.ts", "export class Registry {\n  static names: string[] = [];\n  static size: number = 0;\n  static readonly K = 1;\n  static { Registry.size = 7; }\n}"));
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var image = compilation.Image!;
        var init = Assert.IsType<ModuleInitialization>(image.Initialization);
        Assert.Equal(ModuleInitializationEffect.Inert, init.Effect);
        Assert.Equal("", init.Reason);
        Assert.Equal("<init>", image.Functions[(int)init.Initializer.Value].Identity.Name);
        Assert.Contains(image.Functions, static function => function.Identity.Name == "main");
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal((0, "0 7 1\n"), (run.ExitCode, run.StandardOutput));
        Assert.DoesNotContain(image.Functions, static function => function.Identity.Name.Contains("Registry.K", StringComparison.Ordinal));
    }

    // ---- module-level `let` without an initializer --------------------------------------------

    // A module variable whose type includes undefined holds it until assigned.
    [Fact]
    public async Task AModuleLevelLetWithoutAnInitializerHoldsUndefinedUntilAssigned()
    {
        Assert.Equal("undefined\nfast fast\n", await RunProjectAsync(
        [
            ("app.ts", "import { mode, configure, current } from \"./config.ts\";\nconsole.log(`${mode}`);\nconfigure(\"fast\");\nconsole.log(`${mode} ${current()}`);"),
            ("config.ts", "export let mode: string | undefined;\nexport function configure(m: string): void { mode = m; }\nexport function current(): string | undefined { return mode; }"),
        ]));
        Assert.Equal(Lines("undefined", "3"), await RunAsync("let cache: number | undefined;\nconst get = () => cache;\nconsole.log(get());\ncache = 3;\nconsole.log(get());"));
    }

    // A function may use a module variable assigned after
    // its declaration. A static initializer runs when its class is declared.
    [Fact]
    public async Task AModuleVariableCanBeAssignedBeforeTheFirstCall()
    {
        Assert.Equal(Lines("1"), await RunAsync("let n: number;\nfunction f(): number { return n; }\nn = 1;\nconsole.log(f());"));
    }

    [Fact]
    public async Task AStaticInitializerReadingAnUnassignedVariableTraps()
    {
        const string source = "let x: number;\nclass C { static y = x; }\nx = 1;\nconsole.log(C.y);";
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: "NullDeref");
        Assert.NotEqual(0, run.ExitCode);
        Assert.StartsWith("trap NullDeref: main.ts:2:22: 'x' is read before it is assigned", run.StandardError, StringComparison.Ordinal);
        Assert.Empty(run.StandardOutput);
    }

    private const string FirstRead =
        "Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.";

    // Testing for absence requires a type that admits it.
    [Theory]
    [InlineData("let cache: { n: number }; function get() { if (!cache) cache = { n: 1 }; return 1; } console.log(get());")]
    [InlineData("function f() { let cache: { n: number }; return () => { if (!cache) cache = { n: 1 }; return 1; }; } console.log(f()());")]
    public async Task AnAbsenceTestNeedsAnOptionalVariable(string source)
    {
        var errors = await ErrorsAsync(source);
        var error = Assert.Single(errors, d => d.Message == FirstRead);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Equal(source.IndexOf("!cache", StringComparison.Ordinal) + 1, error.Span.Start);
    }

    // ---- what the profile refuses -----------------------------------------------------------------

    // The inherited body receives the named class's canonical constructor.
    [Fact]
    public async Task InheritedStaticConstructionUsesTheNamedClass()
    {
        const string source = """
            class Base {
              constructor(readonly n: number) {}
              static create(n: number): Base { return new this(n); }
              static get sample(): Base { return (() => new this(4))(); }
              static isBase(): boolean { return this === Base; }
              static factory(): new (n: number) => Base { return this; }
            }
            class Derived extends Base {
              constructor(n: number) { super(n * 2); }
            }
            const detached = Base.create;
            try { detached(5); } catch (e) { console.log(e instanceof TypeError); }
            const makeBase = (n: number) => Base.create(n);
            const makeDerived = Derived.factory();
            console.log(Derived.create(3).n, Derived.sample instanceof Derived, Derived.isBase(),
              makeBase(5) instanceof Derived, new makeDerived(6) instanceof Derived);
            """;
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("true\n6 true false false true\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // An inherited body supplies the declaring constructor's checked
    // argument types, including when both signatures use the same carrier.
    [Fact]
    public async Task AnInheritedStaticCannotUseANarrowerConstructorParameter()
    {
        var errors = await ErrorsAsync("""
            class Base {
              constructor(n: number) {}
              static make(n: number): Base { return new this(n); }
            }
            class Derived extends Base {
              constructor(readonly literal: 1) { super(literal); }
            }
            const value = Derived.make(2);
            if (value instanceof Derived) {
              const one: 1 = value.literal;
              console.log(one);
            }
            """);
        Assert.Contains(errors, d => d.Rule == "inherited-static-constructor" &&
            d.Matches("The constructor of 'Derived' must be accessible and accept '[number]'"));
    }

    // spec: CMP-HIL-007(2), CMP-HIL-014(5)
    [Fact]
    public async Task PrivateConstructorAccessIsCheckedByTheTypedLayout()
    {
        const string classes = """
            class Base {
              static make(): Base { return new this(); }
              static factory(): new () => Base { return this; }
            }
            class Derived extends Base {
              private constructor() { super(); }
              static own(): Derived { return new this(); }
            }
            console.log(Derived.own() instanceof Derived);
            """;
        Assert.Equal(Lines("true"), await RunAsync(classes));
        const string calls = classes + """

            console.log(Derived.make() instanceof Derived, new (Derived.factory())() instanceof Derived);
            """;
        var compilation = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value, calls);
        Assert.False(compilation.Succeeded);
        var errors = compilation.Diagnostics.Items.Where(d => d.Rule == "inherited-static-constructor").ToArray();
        Assert.Equal(2, errors.Length);
        Assert.All(errors, d => Assert.Contains("The constructor of 'Derived' must be accessible and accept '[]'", d.Message));
        Assert.Contains(errors, d => calls.Substring(d.Span.Start, d.Span.Length) == "Derived.make()");
        Assert.Contains(errors, d => calls.Substring(d.Span.Start, d.Span.Length) == "Derived.factory()");
    }

    // also after an await, and in an arrow function that outlives the call.
    [Fact]
    public async Task AnAsynchronousStaticKeepsTheClassItIsCalledOn()
    {
        Assert.Equal(Lines("d", "d2", "c"), await RunAsync("""
            class C {
              static label = "c";
              static async later(): Promise<string> { await Promise.resolve(); return this.label; }
              static keep(n: number): () => string { return () => this.label + n; }
            }
            class D extends C { static override label = "d"; }
            console.log(await D.later());
            console.log(D.keep(2)());
            console.log(await C.later());
            export {};
            """));
    }

    // spec: CMP-HIL-014(3,5)
    [Theory]
    [InlineData("class A { static n = 1; } class B extends A {} B.n = 2; console.log(A.n, B.n);", "1 2")]
    [InlineData("class A { static n = 1; } class B extends A { static bump(): void { this.n++; } } B.bump(); console.log(A.n, B.n);", "1 2")]
    [InlineData("class A { static self(): typeof A { return this; } } class B extends A {} console.log(A.self() === A, B.self() === B);", "true true")]
    public async Task AStaticWriteAndTheConstructorValueUseTheActualReceiver(string source, string expected)
    {
        Assert.Equal(Lines(expected), await RunAsync(source));
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // A constructor must fit the inherited body's checked signature.
    // Static member lookup and writes still require their declaring-class guarantees.
    [Theory]
    [InlineData("class A { static make(): A { return new this(); } }\nclass B extends A { constructor(n: number) { super(); console.log(n); } }\nB.make();", "The constructor of 'B' must be accessible and accept '[]'")]
    [InlineData("class A { static readonly V: number; } console.log(A.V);", FirstRead)]
    public async Task WhatWouldChangeMeaningIsRefused(string source, string expected)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, d => d.Matches(expected));
    }

    // A derived class's own static members, and `super.m()` of a base method that does not use
    // `this`, are reached through the derived class. (`override` on a static member
    // that hides a base one: noImplicitOverride covers static members too.)
    [Fact]
    public async Task ADerivedClassReachesWhatDoesNotDependOnThis()
    {
        var output = await RunAsync("""
            class A {
              static n = 1;
              static who(): string { return "A" + this.n; }
              static plain(): string { return "plain"; }
            }
            class B extends A {
              static n2 = A.n + 1;
              static override who(): string { return "B" + this.n2 + super.plain(); }
            }
            console.log(`${A.who()} ${B.who()} ${B.plain()} ${B.n}`);
            """);
        Assert.Equal(Lines("A1 B2plain plain 1"), output);
    }
}
