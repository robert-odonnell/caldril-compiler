using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Enums, static members and accessors.
public sealed class EnumsStaticsAccessorsTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    [Fact]
    public async Task ClosedBaseAccessorsDispatchOnAConstructedReceiver()
    {
        var output = await RunAsync("""
            class Base {
                stored = 0;
                get count(): number { return this.stored; }
                set count(n: number) { this.stored = n; }
            }
            class Box<T> extends Base { value: T; constructor(v: T) { super(); this.value = v; } }
            class Doubled extends Box<string> {
                override get count(): number { return this.stored * 2; }
                override set count(n: number) { this.stored = n + 1; }
            }
            function use<T>(box: Box<T>): void { box.count = 6; console.log(box.count); }
            use(new Box(1));
            use(new Doubled("one"));
            """);
        Assert.Equal("6\n14\n", output);
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    private static async Task<IReadOnlyList<Diagnostic>> ErrorsAsync(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded, "the program compiled");
        return [.. compilation.Diagnostics.Items.Where(static d => d.Severity == DiagnosticSeverity.Error)];
    }

    // ---- enums ---------------------------------------------------------------------------------

    [Fact]
    public async Task OptionalEnumReadsInlineTheMemberAndContinueTheChain()
    {
        var output = await RunAsync("""
            enum Count { One = 1, Two }
            const enum Word { First = "one", Second = "two" }
            Count?.Two;
            Word?.["First"];
            console.log(Count?.One);
            console.log(Count?.["Two"]);
            console.log(Word?.First);
            console.log(Word?.["Second"].length);
            """);
        Assert.Equal(Lines("1", "2", "one", "3"), output);
    }

    // Numeric enums count up from 0 or from the member before; string and `const` enums read their
    // members, by name or by a string literal. An enum value is a number or a string, so `typeof`,
    // templates and `===` see that, and `keyof typeof E` is the members' names as strings.
    [Fact]
    public async Task NumericStringAndConstEnumsReadTheirMembers()
    {
        var output = await RunAsync("""
            enum Color { Red, Green = 5, Blue }
            enum Weekday { Monday = 1, Tuesday, Wednesday }
            const enum Dir { Up = "UP", Down = "DOWN" }
            console.log(Color.Red);
            console.log(Color.Green);
            console.log(Color.Blue);
            console.log(Weekday.Wednesday);
            console.log(Dir.Up + " " + Dir["Down"]);
            console.log(typeof Color.Blue);
            console.log(typeof Dir.Up);
            console.log(`${Color.Blue}-${Dir.Down}`);
            const favourite: Color = Color.Green;
            console.log(favourite === Color.Green);
            const all: Color[] = [Color.Red, Color.Blue];
            console.log(all.length + all[1]);
            const named: keyof typeof Color = "Blue";
            console.log(named);
            """);
        Assert.Equal(Lines("0", "5", "6", "3", "UP DOWN", "number", "string", "6-DOWN", "true", "8", "Blue"), output);
    }

    // Members computed from other members with the constant operators, the bit operators included,
    // and string members joined from others and from templates: each read is the value the checker
    // gave the member's literal type.
    [Fact]
    public async Task ConstantMembersAreComputedAsTheCheckerComputesThem()
    {
        var output = await RunAsync("""
            enum Flags { None = 0, Read = 1 << 0, Write = 1 << 1, Both = Read | Write, Masked = ~Read & 7, Shifted = -8 >> 1, Unsigned = -1 >>> 28 }
            enum Sizes { Small = 2, Medium = Small * 3, Large = Medium + Small / 4 - 1, Rest = Large % 4 }
            enum Labels { Prefix = "item", Joined = Prefix + "-x", Templated = `${Joined}:${Sizes.Medium}` }
            console.log(Flags.Both);
            console.log(Flags.Masked);
            console.log(Flags.Shifted);
            console.log(Flags.Unsigned);
            console.log(Sizes.Large);
            console.log(Sizes.Rest);
            console.log(Labels.Templated);
            const both: number = Flags.Read + Flags.Write;
            console.log(both === Flags.Both);
            """);
        Assert.Equal(Lines("3", "6", "-4", "15", "5.5", "1.5", "item-x:6", "true"), output);
    }

    // An exhaustive `switch` over an enum ends its function (the checker's reachability, as
    // upstream's functionHasImplicitReturn judges it), an enum member is a default parameter
    // value, an enum is declared in a function, a member is named by a string literal, and an
    // optional enum value takes `??`.
    [Fact]
    public async Task EnumsNarrowSwitchesDefaultAndLiveInBlocks()
    {
        var output = await RunAsync("""
            enum Kind { Circle = "circle", Square = "square" }
            interface Shape { kind: Kind; size: number }
            function area(s: Shape): number {
              switch (s.kind) {
                case Kind.Circle: return 3 * s.size * s.size;
                case Kind.Square: return s.size * s.size;
              }
            }
            function describe(k: Kind = Kind.Square): string {
              if (k === Kind.Circle) return "round";
              return "angular";
            }
            function local(): number {
              enum Step { First = 10, Second }
              return Step.Second;
            }
            enum Quoted { "two words" = 2, plain = 3 }
            console.log(area({ kind: Kind.Circle, size: 2 }));
            console.log(area({ kind: Kind.Square, size: 3 }));
            console.log(describe());
            console.log(describe(Kind.Circle));
            console.log(local());
            console.log(Quoted["two words"] + Quoted.plain);
            let maybe: Kind | undefined = undefined;
            console.log(maybe ?? Kind.Circle);
            maybe = Kind.Square;
            console.log(maybe);
            """);
        Assert.Equal(Lines("12", "9", "angular", "round", "11", "5", "circle", "square"), output);
    }

    // ---- static members ------------------------------------------------------------------------

    // Static methods are called through their class or a class derived from it, call each other
    // and recurse; `static readonly` fields with constant initializers (other constants, `!`, `-`,
    // templates) and a static getter are read through the class.
    [Fact]
    public async Task StaticMethodsAndConstantsAreReadThroughTheClass()
    {
        var output = await RunAsync("""
            class Temperature {
              static readonly FREEZING = 32;
              static readonly SCALE: string = "F";
              static readonly BOILING = Temperature.FREEZING + 180;
              static readonly LABEL = `${Temperature.BOILING}${Temperature.SCALE}`;
              static readonly HOT = !false;
              static readonly HALF = -Temperature.FREEZING / 2;
              degrees: number;
              constructor(degrees: number) { this.degrees = degrees; }
              static fromCelsius(c: number): Temperature { return new Temperature(c * 9 / 5 + Temperature.FREEZING); }
              static between(a: number, b: number): boolean { return a < b; }
              static get range(): number { return Temperature.BOILING - Temperature.FREEZING; }
              isFreezing(): boolean { return !Temperature.between(Temperature.FREEZING, this.degrees); }
            }
            class Kelvin extends Temperature {
              static offset(): number { return 273; }
            }
            console.log(Temperature.FREEZING);
            console.log(Temperature.SCALE);
            console.log(Temperature.BOILING);
            console.log(Temperature.LABEL);
            console.log(Temperature.HOT);
            console.log(Temperature.HALF);
            console.log(Temperature.fromCelsius(100).degrees);
            console.log(Temperature.range);
            console.log(new Temperature(10).isFreezing());
            console.log(Kelvin.fromCelsius(0).degrees + Kelvin.offset());
            console.log(Kelvin.BOILING);
            function fact(n: number): number { return n <= 1 ? 1 : n * fact(n - 1); }
            class MathBox {
              static fib(n: number): number { return n < 2 ? n : MathBox.fib(n - 1) + MathBox.fib(n - 2); }
              static twice(f: (x: number) => number, x: number): number { return f(f(x)); }
            }
            console.log(MathBox.fib(15));
            console.log(MathBox.twice((x: number) => x + fact(3), 1));
            """);
        Assert.Equal(Lines("32", "F", "212", "212F", "true", "-16", "212", "180", "true", "305", "212", "610", "13"), output);
    }

    // A static getter and setter (a compound assignment reads, then writes), a static and an
    // instance member of one name, and an async static method, awaited.
    [Fact]
    public async Task StaticAccessorsAndAsyncStaticMethodsRun()
    {
        var output = await RunAsync("""
            class Registry {
              private items: string[] = [];
              static get version(): string { return "v2"; }
              static set version(v: string) { console.log("asked to set " + v); }
              get version(): string { return "instance " + Registry.version; }
              add(item: string): void { this.items.push(item); }
              static async load(n: number): Promise<number> { return n * 2; }
              static create(): Registry { const r = new Registry(); r.add("a"); return r; }
              get count(): number { return this.items.length; }
            }
            Registry.version = "v3";
            Registry.version += "!";
            console.log(Registry.version);
            console.log(Registry.create().version);
            console.log(Registry.create().count);
            async function run(): Promise<void> {
              const n = await Registry.load(21);
              console.log(n);
            }
            await run();
            """);
        Assert.Equal(Lines("asked to set v3", "asked to set v2!", "v2", "instance v2", "1", "42"), output);
    }

    // ---- accessors -----------------------------------------------------------------------------

    // A getter and a setter, compound assignment and `++` with the object evaluated once
    // (`accounts[1].balance -= 4`), an override that calls `super`'s accessor and is dispatched
    // through the base type, and destructuring, which calls the getter.
    [Fact]
    public async Task AccessorsReadAndWriteThroughTheirSlots()
    {
        var output = await RunAsync("""
            class Account {
              private cents = 0;
              get balance(): number { return this.cents / 100; }
              set balance(value: number) { this.cents = Math.round(value * 100); }
              get summary(): string { return "balance " + this.balance; }
            }
            class Audited extends Account {
              writes = 0;
              override get balance(): number { return super.balance; }
              override set balance(value: number) { this.writes++; super.balance = value; }
            }
            const a = new Account();
            a.balance = 12.5;
            console.log(a.balance);
            a.balance += 0.25;
            console.log(a.balance);
            a.balance++;
            console.log(a.summary);
            const base: Account = new Audited();
            base.balance = 3;
            base.balance *= 2;
            console.log(base.balance);
            console.log((base as Audited).writes);
            const accounts = [new Account(), new Account()];
            accounts[1].balance -= 4;
            console.log(accounts[0].balance + " " + accounts[1].balance);
            const { summary } = a;
            console.log(summary);
            """);
        Assert.Equal(Lines("12.5", "12.75", "balance 13.75", "6", "2", "0 -4", "balance 13.75"), output);
    }

    // An interface's property is a class's accessor through a view (read, written, readonly);
    // interfaces and type literals declare accessors as the checker types them, and a literal
    // implements them with a field; a spread copies no accessor (TypeScript's spread type has
    // none).
    [Fact]
    public async Task InterfacesAndTypeLiteralsReachAccessors()
    {
        var output = await RunAsync("""
            interface Sized { get size(): number; set size(n: number); }
            interface ReadSized { get size(): number; }
            interface Declared { get area(): number; set area(value: number); }
            type Measured = { get length(): number };
            class Square implements Declared {
              side = 1;
              get size(): number { return this.side * 4; }
              set size(value: number) { this.side = value / 4; }
              get area(): number { return this.side * this.side; }
              set area(value: number) { this.side = Math.sqrt(value); }
            }
            class Fixed { get size(): number { return 7; } get length(): number { return 2; } }
            function grow(s: Sized): void { s.size = s.size + 4; }
            function read(s: ReadSized): number { return s.size; }
            const sq = new Square();
            grow(sq);
            console.log(sq.side);
            console.log(read(new Fixed()));
            const d: Declared = sq;
            d.area = 9;
            console.log(sq.side + " " + d.area);
            const plain: Declared = { area: 4 };
            plain.area += 1;
            console.log(plain.area);
            const m: Measured = new Fixed();
            console.log(m.length);
            const copy = { ...new Fixed(), extra: true };
            console.log(copy.extra);
            """);
        Assert.Equal(Lines("2", "7", "3 9", "5", "2", "true"), output);
    }

    // A getter in an optional chain, a getter of a nullable type, a setter called by the
    // constructor, a static method called in a closure, a static constant holding an enum member,
    // an override's setter reached through a view, and a getter read from a union whose members
    // are a class with the accessor and one with a field.
    [Fact]
    public async Task AccessorsMeetChainsConstructorsViewsAndUnions()
    {
        var output = await RunAsync("""
            enum Color { Red, Green, Blue }
            class Gauge {
              private v = 1;
              kind = Color.Green;
              get level(): number { return this.v; }
              set level(n: number) { this.v = n; }
              get label(): string | undefined { return this.v > 1 ? "high" : undefined; }
              constructor() { this.level = 5; }
              doubled(): number { const f = (): number => Gauge.twice(this.level); return f(); }
              static twice(n: number): number { return n * 2; }
              static readonly DEFAULT = Color.Blue;
            }
            class Pinned extends Gauge {
              override get level(): number { return 40; }
              override set level(n: number) { super.level = n + 1; }
            }
            function maybe(b: boolean): Gauge | undefined { return b ? new Gauge() : undefined; }
            console.log(maybe(true)?.level);
            console.log(maybe(false)?.level);
            console.log(new Gauge().label ?? "none");
            console.log(new Gauge().kind);
            console.log(new Gauge().doubled());
            console.log(Gauge.DEFAULT);
            interface Leveled { get level(): number; set level(n: number); }
            const viewed: Leveled = new Pinned();
            viewed.level = 10;
            console.log(viewed.level);
            class Plain { level = 2; }
            function either(c: boolean): Gauge | Plain { return c ? new Gauge() : new Plain(); }
            console.log(either(true).level + either(false).level);
            """);
        Assert.Equal(Lines("5", "undefined", "high", "1", "10", "2", "40", "7"), output);
    }

    // Folding and VM execution agree on the
    // binary64 power result and on the sign of zero in source-number text.
    [Fact]
    public async Task EnumPowersAndNumberTextMatchRuntime()
    {
        var output = await RunAsync("""
            enum Power { Value = 10 ** -4 }
            const base = 10;
            const exponent = -4;
            let zero = 0;
            zero = -zero;
            const runtime = base ** exponent;
            console.log(Power.Value, runtime, Power.Value === runtime, `${zero}`);
            """);
        Assert.Equal(Lines("0.00009999999999999999 0.00009999999999999999 true 0"), output);
    }

    // ---- what the profile refuses ----------------------------------------------------------------

    [Theory]
    [InlineData("enum C { A = \"x\".length } console.log(C.A);", "1")]
    [InlineData("enum M { A }\nenum M { B = 2 } console.log(M.A, M.B);", "0 2")]
    [InlineData("function f() { enum E { A } return E; } console.log(f().A);", "0")]
    [InlineData("enum E { A, B }\nlet e = E.A;\ne++; console.log(e);", "1")]
    [InlineData("enum E { A, B }\nlet e: E = E.A;\ne += 1; console.log(e);", "1")]
    public async Task EnumValuesAreComputedAndUpdated(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("enum E { A, B }\nfunction pick(n: number): E { return n; }")]
    [InlineData("enum E { A, B }\nfunction f(e: E): void {}\nconst n: number = 0;\nf(n);")]
    [InlineData("enum E { A, B }\nconst n: number = 1;\nlet e: E = E.A;\ne = n;")]
    public async Task ANumberIsNotAnEnumsValue(string source)
    {
        var errors = await ErrorsAsync(source);
        Assert.Equal("Using a number as an enum member is not in Caldril at level 4. Use a declared enum member.",
            Assert.Single(errors).Message);
    }

    [Fact]
    public async Task AMembersValueAndAnEnumAsANumberStayAssignable()
    {
        var output = await RunAsync("""
            enum E { A, B }
            const e: E = 1;
            const n: number = E.B;
            console.log(e === E.B);
            console.log(n + 1);
            """);
        Assert.Equal(Lines("true", "2"), output);
    }

    // The getter's and the setter's types are one type when they have the same structure, each written out.
    [Fact]
    public async Task AnAccessorsTypesAreComparedByTheirStructure()
    {
        var output = await RunAsync("""
            class Part {
                private v: { a: number; b?: string } = { a: 1 };
                get size(): { a: number; b?: string } { return this.v; }
                set size(v: { a: number; b?: string }) { this.v = v; }
                private fs: { run(n: number): number }[] = [];
                get steps(): { run(n: number): number }[] { return this.fs; }
                set steps(v: { run(n: number): number }[]) { this.fs = v; }
            }
            const p = new Part(), made: { a: number; b?: string } = { a: 2, b: "x" };
            p.size = made;
            console.log(p.size === made, p.size.a, p.size.b);
            p.size = { a: 3 };
            console.log(p.size.a, p.size.b === undefined);
            p.steps = [{ run(n: number) { return n + 1; } }];
            console.log(p.steps[0]!.run(4));
            """);
        Assert.Equal(Lines("true 2 x", "3 true", "5"), output);
    }

    [Fact]
    public async Task ALibrarysAutoAccessorsAreAccessorsToAProgram()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Boxes", [], ("boxes.ts", """
            export class Box<T> { accessor v: T; constructor(v: T) { this.v = v; } pair(): T[] { return [this.v, this.v]; } }
            export abstract class Counter { abstract accessor n: number; up(): number { return ++this.n; } }
            export class Own extends Counter { accessor n = 1; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Box, Counter, Own } from "Boxes/boxes.ts";
            class Loud extends Box<string> { override get v(): string { return super.v + "!"; } override set v(s: string) { super.v = s; } }
            class Twice extends Counter { #n = 5; get n(): number { return this.#n * 2; } set n(v: number) { this.#n = v; } }
            const b = new Box(1); b.v += 2; console.log(b.v, b.pair().join());
            const l: Box<string> = new Loud("a"); l.v = "b"; console.log(l.v, l.pair().join());
            console.log(new Own().up(), new Twice().up());
            """)]);
        Assert.Equal("3 3,3\nb! b!,b!\n2 11\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // An accessor can implement a library's abstract field. The library's own readers take a field, so the
    // object is not given to them.
    [Fact]
    public async Task ALibrarysAbstractFieldCanBeImplementedByAnAccessor()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Shapes", [], ("shapes.ts", "export abstract class Shape { abstract readonly size: number; }"));
        const string source = """
            import { Shape } from "Shapes/shapes.ts";
            class Unit extends Shape { get size(): number { return 1; } }
            console.log(new Unit().size);
            """;
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", source)]);
        Assert.Equal((0, "1\n"), (run.ExitCode, run.StandardOutput));
        var result = await TypeScriptProjects.CompileAsync(TestLevel.Level3, "app", "app.ts", [library.Module],
            ("app.ts", source + " const shape: Shape = new Unit(); console.log(shape.size);"));
        Assert.Null(result.Image);
        Assert.StartsWith("Exposing a class accessor as a data property", Assert.Single(result.Diagnostics.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAccessorCanNameDifferentClassesForReadAndWrite()
    {
        var result = await Toolchain.CompileAsync("""
            namespace Outer { export class C { n = 1; private p = 1; } }
            class C { n = 2; private q = 2; }
            interface A { get x(): Outer.C; set x(v: C); }
            function g(a: A): Outer.C { a.x = new C(); return a.x; }
            """);
        Assert.True(result.Succeeded, TypeScriptProjects.Describe(result));
    }

    [Theory]
    [InlineData("const o = { set x(v: number) {} };")]
    [InlineData("const more: { x?: number } = { x: 3 }; const o = { get x(): number { return 1; }, ...more };")]
    public async Task ObjectLiteralAccessorsAreExcluded(string source)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, static d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Matches("Declaring getters or setters in object literals is not in Caldril at level 4. Use a class getter or an explicit method."));
    }

    [Theory]
    [InlineData("class A { set x(v: number) { console.log(v); } } new A().x = 3;", "3")]
    [InlineData("interface A { get x(): string; set x(v: string | number); } class C implements A { s = ''; get x(): string { return this.s; } set x(v: string | number) { this.s = String(v); } } const a: A = new C(); a.x = 3; console.log(typeof a.x, a.x);", "string 3")]
    public async Task ClassAccessorsUseTheDeclaredGetterAndSetter(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task StaticMethodValuesShareTheirDeclaringMethodsIdentity()
    {
        var output = await RunAsync("""
            class Base { static op(x: number): number { return x + 1; } }
            class Child extends Base {}
            class Other<T> { static op(x: number): number { return x * 2; } }
            const f = Base.op;
            console.log(f === Child.op, f === Other.op);
            const used = new Set([f, Other.op]);
            console.log(used.has(Child.op), [1, 5].map(Base.op).join(","));
            """);
        Assert.Equal(Lines("true false", "true 2,6"), output);
    }

    [Fact]
    public async Task AStaticOverloadCanBeReadWithoutAContext()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class S { static m(x: number): void; static m(x: string): string; static m(x: number | string): string | undefined { return typeof x === "string" ? x : undefined; } }
            const f = S.m;
            console.log(f(1), f("s"));
            """);
        Assert.Equal((0, "undefined s\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task AGetterOnlyOverrideCannotSupplyAWritableView()
    {
        var errors = await ErrorsAsync("""
            class A { private v = 0; get x(): number { return this.v; } set x(v: number) { this.v = v; } }
            class B extends A { override get x(): number { return 1; } }
            const a: A = new B();
            a.x = 3;
            """);
        Assert.Equal("Treating a readonly member as writable is not in Caldril at level 4. The source type is 'B' and the destination is 'A' at 'x'. Make a writable copy first.",
            Assert.Single(errors).Message);
    }

    [Fact]
    public async Task AnUninitializedStaticFieldNeedsACheckOnRead()
    {
        var result = await Toolchain.CompileAsync("class S { static readonly V: number; } console.log(S.V);");
        Assert.Null(result.Image);
        Assert.Contains("Reading a binding or field before it is known to be initialized is not in Caldril at level 4.", Assert.Single(result.Diagnostics.Items).Message);
    }

    // ---- the module ---------------------------------------------------------------------------

    // A static method and a static accessor are functions that carry their class's name in RMOD, beside an
    // instance accessor of the same name; an enum leaves nothing in the module.
    [Fact]
    public async Task StaticMembersAreFunctionsNamedByTheirClass()
    {
        var compilation = await Toolchain.CompileAsync("""
            enum Color { Red, Green }
            class Gauge {
              private level = 1;
              static zero(): number { return Color.Green - 1; }
              static get unit(): string { return "bar"; }
              get unit(): string { return Gauge.unit + this.level; }
            }
            console.log(Gauge.zero() + " " + new Gauge().unit);
            """);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var image = Assert.IsType<ModuleImage>(compilation.Image);
        var zero = Assert.Single(image.Functions, static function => function.Identity.Name == "Gauge/Gauge.zero");
        Assert.Equal(SymbolDeclarationKind.FreeFunction, zero.Identity.Kind);
        Assert.Single(image.Functions, static function => function.Identity.Name == "Gauge/Gauge.get unit" && function.Identity.Kind == SymbolDeclarationKind.FreeFunction);
        var instance = Assert.Single(image.Functions, static function => function.Identity.Name.StartsWith("Gauge.get unit", StringComparison.Ordinal));
        Assert.Equal(SymbolDeclarationKind.InstanceMethod, instance.Identity.Kind);
        Assert.Equal("Gauge", Assert.IsType<SymbolOwnerIdentity.Type>(instance.Identity.Owner).Definition.Name);
        Assert.DoesNotContain(image.Functions, static function => function.Identity.Name.Contains("Color", StringComparison.Ordinal));
        var run = await Toolchain.RunImageAsync(image);
        Assert.Equal("0 bar1\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
