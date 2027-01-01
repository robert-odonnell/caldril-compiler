using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// The wave-7 gap sweep of classes, generics, async and types
// (engineering/typescript-evolution/phase-3/30-gap-sweep-classes-generics-async-and-types.html):
// constructs ordinary TypeScript code writes that the new compiler used to refuse, from TypeScript
// source, compiled and run on the native VM. Expected output follows Caldril's TypeScript profile.
// The native = WASM parity run covers the kept modules (RILL_TS_KEEP_DIR).
public sealed class GapSweepClassesTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static async Task<IReadOnlyList<Diagnostic>> ErrorsAsync(string source)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded, "the program compiled");
        return [.. compilation.Diagnostics.Items.Where(static d => d.Severity == DiagnosticSeverity.Error)];
    }

    // ---- abstract classes ----------------------------------------------------------------------

    // An abstract class with an abstract field, method and getter, implemented by concrete
    // classes (a field, a method without `override`, as TypeScript allows for an abstract member,
    // and with it), called through the base and through a generic base.
    [Fact]
    public async Task AbstractClassesAndMembersAreImplementedBelow()
    {
        var output = await RunAsync("""
            abstract class Shape {
              abstract readonly kind: string;
              abstract area(): number;
              abstract get sides(): number;
              describe(): string { return this.kind + " " + this.area() + " " + this.sides; }
            }
            class Square extends Shape {
              readonly kind = "square";
              side: number;
              constructor(side: number) { super(); this.side = side; }
              area(): number { return this.side * this.side; }
              get sides(): number { return 4; }
            }
            class Triangle extends Shape {
              readonly kind: string = "triangle";
              override area(): number { return 0.5; }
              override get sides(): number { return 3; }
            }
            abstract class Source<T> { abstract get current(): T; abstract next(): T; peek(): T { return this.current; } }
            class Counter extends Source<number> {
              private n = 0;
              get current(): number { return this.n; }
              next(): number { this.n = this.n + 1; return this.n; }
            }
            const shapes: Shape[] = [new Square(3), new Triangle()];
            for (const s of shapes) console.log(s.describe());
            const c: Source<number> = new Counter();
            c.next();
            console.log(c.next());
            console.log(c.peek());
            """);
        Assert.Equal("square 9 4\ntriangle 0.5 3\n2\n2\n", output);
    }

    // TypeScript's own errors: `new` of an abstract class, and a concrete class that leaves an
    // abstract member unimplemented.
    [Theory]
    [InlineData("abstract class Base { run(): number { return 1; } }\nconst b = new Base();\nconsole.log(b.run());",
        "TS2511: Cannot create an instance of an abstract class.")]
    [InlineData("abstract class Base { abstract go(): void; }\nclass Impl extends Base { }\nnew Impl();",
        "TS2515: Non-abstract class 'Impl' does not implement inherited abstract member go from class 'Base'.")]
    public async Task AbstractClassesKeepTypeScriptsErrors(string source, string expected)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, d => d.Matches(expected));
    }

    // ---- override fields, parameter properties, overloads, constructors ------------------------

    // An `override` field initializes the base's field again, after the base constructor, in
    // declaration order among the class's own initializers (so it may read one declared before it).
    [Fact]
    public async Task AnOverrideFieldInitializesTheBaseFieldAgain()
    {
        var output = await RunAsync("""
            class A { kind: string = "a"; n = 1; show(): string { return this.kind + this.n; } }
            class B extends A { extra = 10; override kind = "b" + this.extra; }
            class C extends B { override n = 5; }
            console.log(new A().show());
            console.log(new B().show());
            console.log(new C().show());
            """);
        Assert.Equal("a1\nb101\nb105\n", output);
    }

    // A declare field emits no initialization, including after super().
    [Fact]
    public async Task DeclareFieldsPreserveInheritedValuesAndAcceptLaterStores()
    {
        var output = await RunAsync("""
            class Base { value = 17; extra: number = 1; note?: string; }
            class Derived extends Base {
              declare value: number;
              first = this.readValue();
              readValue(): number { return this.value; }
              declare extra: number;
              declare note?: string;
            }
            const d = new Derived();
            const b: Base = d;
            b.value = 23;
            d.extra = 8;
            console.log(d.first, d.value, d.extra, d.note ?? "absent");
            d.value = 31;
            console.log(b.value);
            """);
        Assert.Equal("17 23 8 absent\n31\n", output);
    }

    // spec: CMP-HIL-006(12). Exposing cause for writes could break the refinement.
    [Fact]
    public async Task ADeclaredReadonlyCauseCannotBeExposedForWriting()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level2.Value, """
            class E extends Error { declare readonly cause: number; }
            const e = new E("wrapped", { cause: 4 });
            const base: Error = e;
            base.cause = "changed";
            """);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message == "Treating a readonly member as writable is not in Caldril at level 2. The source type is 'E' and the destination is 'Error' at 'cause'. Make a writable copy first.");
    }

    [Fact]
    public async Task ADeclaredReadonlyFieldCanCarryATypeWithoutStorage()
    {
        var output = await RunAsync("""
            class Marker<T> { declare readonly item: T; }
            const marker = new Marker<number>();
            const value: typeof marker.item = 7;
            console.log(value);
            """);
        Assert.Equal("7\n", output);
    }

    [Theory]
    [InlineData("console.log(marker.item);")]
    [InlineData("console.log(marker['item']);")]
    public async Task ATypeOnlyFieldCannotBeRead(string use)
    {
        var errors = await ErrorsAsync("class Marker<T> { declare readonly item: T; } const marker = new Marker<number>(); " + use);
        Assert.Contains(errors, d => d.Refusal == DiagnosticRefusal.OutOfProfile &&
            d.Message == "Reading a binding or field before it is known to be initialized is not in Caldril at level 4. Initialize the value before its first read.");
    }

    [Fact]
    public async Task ATypeOnlyFieldIsAbsent()
    {
        Assert.Equal("false\n", await RunAsync(
            "class Marker<T> { declare readonly item: T; } const marker = new Marker<number>(); console.log('item' in marker);"));
    }

    [Fact]
    public async Task DestructuringAMissingFieldIsNotBuiltYet()
    {
        var errors = await ErrorsAsync("class Marker<T> { declare readonly item: T; } const marker = new Marker<number>(); const { item } = marker;");
        Assert.Contains(errors, d => d.Refusal == DiagnosticRefusal.NotBuiltYet &&
            d.Message.Contains("reading a field missing from the declared type"));
    }

    [Fact]
    public async Task ReadingADeclaredStaticWithNoStorageIsNotBuiltYet()
    {
        var result = await Toolchain.CompileAtLevelAsync(Toolchain.Level3.Value,
            "class A { declare static x: number; } A.x = 2; console.log(A.x);");
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, d => d.Refusal == DiagnosticRefusal.NotBuiltYet &&
            d.Message.Contains("a static member without a field"));
    }

    [Theory]
    [InlineData("class A { x: number = 2; } class B extends A { declare x: 1; } console.log(new B().x);", "2")]
    [InlineData("class A { readonly x: number = 2; } class B extends A { declare readonly x = 2; } console.log(new B().x);", "2")]
    [InlineData("class A { x?: number; } class B extends A { declare x: number | undefined; } console.log('x' in new B());", "true")]
    [InlineData("class A { declare x: number; } console.log('x' in new A());", "false")]
    [InlineData("abstract class A { abstract x: number; } class B extends A { declare x: number; } console.log('x' in new B());", "false")]
    public async Task ADeclarationDoesNotInitializeAField(string source, string expected) =>
        Assert.Equal(expected + "\n", await RunAsync(source));

    // Parameter properties are fields, stored after the base constructor and the field
    // initializers, as the body's first statements (TypeScript's class fields: a field initializer
    // that reads one is its error TS2729); a private constructor and overload signatures (of
    // methods and constructors) lay nothing out.
    [Fact]
    public async Task ParameterPropertiesOverloadsAndPrivateConstructors()
    {
        var output = await RunAsync("""
            class P {
              total: number;
              doubled = 2 * 2;
              constructor(private x: number, public readonly y: number, z: number) { this.total = x + y + z; }
              sum(): number { return this.x + this.y; }
            }
            class Q extends P { constructor(public label: string) { super(4, 5, 6); } }
            const p = new P(1, 2, 3);
            console.log(p.sum());
            console.log(p.y);
            console.log(p.total);
            console.log(p.doubled);
            const q = new Q("q");
            console.log(q.label);
            console.log(q.sum());
            class Single { private constructor(readonly id: number) {} static make(): Single { return new Single(7); } }
            console.log(Single.make().id);
            class Fmt {
              constructor();
              constructor(prefix: string);
              constructor(prefix?: string) { this.prefix = prefix ?? "v"; }
              prefix: string;
              show(x: number): string;
              show(x: string): string;
              show(x: number | string): string { return this.prefix + x; }
            }
            console.log(new Fmt().show(1));
            console.log(new Fmt("s=").show("t"));
            """);
        Assert.Equal("3\n2\n6\n4\nq\n9\n7\nv1\ns=t\n", output);
    }

    [Theory]
    [InlineData("class A { x: number = 1; }\nclass B extends A { x = 2; }\nconsole.log(new B().x);")]
    [InlineData("class A { m(): number { return 1; } }\nclass B extends A { m(): number { return 2; } }\nconsole.log(new B().m());")]
    public async Task AnOverrideModifierIsOptional(string source) =>
        Assert.Equal("2\n", await RunAsync(source));

    [Theory]
    [InlineData("class A { }\nclass B extends A { override x: number = 1; }\nconsole.log(new B().x);",
        "TS4113: This member cannot have an 'override' modifier because it is not declared in the base class 'A'.")]
    [InlineData("class P { doubled = this.x * 2; constructor(private x: number) {} }\nconsole.log(new P(1).doubled);",
        "TS2729: Property 'x' is used before its initialization.")]
    public async Task OverridesKeepTypeScriptsErrors(string source, string expected)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, d => d.Matches(expected));
    }

    // ---- bridges -------------------------------------------------------------------------------

    // An override with a narrower result, a wider parameter, a parameter the base lacks (optional),
    // fewer parameters, a default the base lacks, a union parameter, a view result, and a getter
    // with a narrower type: the base's slot holds a bridge to the override's own slot, so a call
    // through the base, through the class and through a class below each reach the right method.
    [Fact]
    public async Task AnOverrideWithOtherSlotTypesIsCalledThroughABridge()
    {
        var output = await RunAsync("""
            class Animal { name(): string { return "animal"; } }
            class Dog extends Animal { override name(): string { return "dog"; } bark(): string { return "woof"; } }
            class Puppy extends Dog { override name(): string { return "puppy"; } }
            class Maker { make(): Animal { return new Animal(); } }
            class DogMaker extends Maker { override make(): Dog { return new Dog(); } }
            class PuppyMaker extends DogMaker { override make(): Puppy { return new Puppy(); } }
            const makers: Maker[] = [new Maker(), new DogMaker(), new PuppyMaker()];
            for (const m of makers) console.log(m.make().name());
            const d: DogMaker = new PuppyMaker();
            console.log(d.make().bark());
            class Keeper { feed(d: Dog): string { return "keeper " + d.name(); } }
            class AnyKeeper extends Keeper { override feed(a: Animal): string { return "any " + a.name(); } }
            const k: Keeper = new AnyKeeper();
            console.log(k.feed(new Puppy()));
            class A {
              describe(): string { return "a"; }
              count(x: number): number { return x; }
              note(x: number, y: number): string { return "" + (x + y); }
              scale(x: number): number { return x; }
            }
            class B extends A {
              override describe(prefix?: string): string { return (prefix ?? "") + "b"; }
              override count(x: number | string): number { return typeof x === "number" ? x * 2 : -1; }
              override note(x: number): string { return "only " + x; }
              override scale(x: number = 1): number { return x * 3; }
            }
            class C extends B { override describe(prefix?: string): string { return "c" + (prefix ?? "!"); } }
            const a: A = new B();
            console.log(a.describe());
            console.log(new B().describe("> "));
            console.log(a.count(4));
            console.log(new B().count("s"));
            console.log(a.note(1, 2));
            console.log(a.scale(2));
            console.log(new B().scale());
            const c: A = new C();
            console.log(c.describe());
            interface Named { name: string }
            class Pet implements Named { name = "rex"; }
            class Shelter { adopt(): Named { return { name: "anon" }; } }
            class PetShelter extends Shelter { override adopt(): Pet { return new Pet(); } }
            const s: Shelter = new PetShelter();
            console.log(s.adopt().name);
            class Base { get v(): Animal { return new Animal(); } }
            class Derived extends Base { override get v(): Dog { return new Dog(); } }
            const b: Base = new Derived();
            console.log(b.v.name());
            """);
        Assert.Equal("animal\ndog\npuppy\nwoof\nany puppy\nb\n> b\n8\n-1\nonly 1\n6\n3\nc!\nrex\ndog\n", output);
    }

    // ---- accessors of generic classes ----------------------------------------------------------

    // A generic class's getter and setter are templates, dispatched as its methods are: read,
    // written and compound-assigned at an instantiation, overridden below, inherited by a closed
    // class over an instantiation, and read through a type parameter's instantiation.
    [Fact]
    public async Task AccessorsOfAGenericClassAreTemplates()
    {
        var output = await RunAsync("""
            class Cell<T> {
              private v: T;
              constructor(v: T) { this.v = v; }
              get value(): T { return this.v; }
              set value(x: T) { this.v = x; }
              get described(): string { return "cell"; }
            }
            const c = new Cell<number>(1);
            c.value = c.value + 41;
            console.log(c.value);
            c.value += 1;
            console.log(c.value);
            const s = new Cell<string>("a");
            s.value = s.value + "b";
            console.log(s.value);
            console.log(s.described);
            class Named<T> extends Cell<T> { override get described(): string { return "named"; } }
            const n: Cell<number> = new Named<number>(5);
            console.log(n.described);
            class Numbers extends Cell<number> { get doubled(): number { return this.value * 2; } }
            const k = new Numbers(4);
            console.log(k.doubled);
            console.log(k.value);
            function read<T>(cell: Cell<T>): T { return cell.value; }
            console.log(read(new Cell<boolean>(true)));
            """);
        Assert.Equal("42\n43\nab\ncell\nnamed\n8\n4\ntrue\n", output);
    }

    // ---- async generic functions and methods ----------------------------------------------------

    // An async generic function, and async methods of a generic class (overridden, called through
    // `super` and through a base), are templates: their task is the generic task class at their
    // result, and their worker and start environment are templates too. The body still runs at the
    // call, and an error its body throws is thrown again at the await.
    [Fact]
    public async Task AsyncGenericFunctionsAndMethodsRunAsTemplates()
    {
        var output = await RunAsync("""
            class Box<T> { value: T; constructor(value: T) { this.value = value; } }
            async function first<T>(x: T, y: T): Promise<T> { return x; }
            async function wrap<T>(x: T): Promise<Box<T>> { return new Box<T>(x); }
            async function later<T>(x: T): Promise<T> { const b = await wrap(x); return b.value; }
            async function noop<T>(x: T): Promise<void> { console.log("noop"); }
            async function fails<T>(x: T): Promise<T> { throw new Error("boom"); }
            class Store<T> {
              private item: T;
              constructor(item: T) { this.item = item; }
              async load(): Promise<T> { return this.item; }
              async swap(next: T): Promise<T> { const old = this.item; this.item = next; return old; }
            }
            class Tagged<T> extends Store<T> { override async load(): Promise<T> { console.log("tagged"); return super.load(); } }
            async function run(): Promise<void> {
              console.log(await first<number>(7, 8));
              console.log(await first("a", "b"));
              console.log(await first(true, false));
              console.log((await wrap<number>(3)).value);
              const p = later<number>(-0.5);
              console.log("started");
              console.log(await p);
              await noop(1);
              try { await fails(1); } catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
              const s = new Store<number>(1);
              console.log(await s.swap(2));
              console.log(await s.load());
              const t: Store<string> = new Tagged<string>("x");
              console.log(await t.load());
            }
            await run();
            """);
        Assert.Equal("7\na\ntrue\n3\nstarted\n-0.5\nnoop\ncaught boom\n1\n2\ntagged\nx\n", output);
    }

    // An async closure made in generic code is a closure template whose task is the generic task
    // class at its result. The body runs at the call, so "running" prints before
    // "started", and so does a task nobody awaits ("void" before "1").
    [Fact]
    public async Task AsyncClosuresInGenericCodeRunAsTemplates()
    {
        var output = await RunAsync("""
            function make<T>(x: T): () => Promise<T> { return async (): Promise<T> => x; }
            class Queue<T> {
              private item: T;
              constructor(item: T) { this.item = item; }
              later(): () => Promise<T> { return async () => { console.log("running"); return this.item; }; }
            }
            function h<T>(x: T): number { const go = async (): Promise<void> => { console.log("void"); }; void go(); return 1; }
            async function run(): Promise<void> {
              const f = make<number>(4);
              console.log(await f());
              const g = new Queue<string>("q").later();
              const p = g();
              console.log("started");
              console.log(await p);
              console.log(h(true));
            }
            await run();
            """);
        Assert.Equal("4\nrunning\nstarted\nq\nvoid\n1\n", output);
    }

    // ---- callbacks of other shapes ---------------------------------------------------------------

    // A callback the library calls with values its parameters take in another representation (a
    // number where it takes `number | string`, a class instance where it takes a view, a Dog where it
    // takes an Animal beside a number), or whose result is in another one, is called through an
    // adapter; the library never keeps the callback, so nothing can tell the two apart.
    [Fact]
    public async Task ACallbackOfAnotherShapeIsCalledThroughAnAdapter()
    {
        var output = await RunAsync("""
            const nums = [3, 1, 2];
            nums.forEach((x: number | string) => console.log(typeof x));
            nums.sort((a: number | string, b: number | string) => (typeof a === "number" && typeof b === "number" ? a - b : 0));
            console.log(nums.join(","));
            interface Named { name: string }
            class Pet implements Named { name: string; constructor(name: string) { this.name = name; } }
            const pets = [new Pet("x"), new Pet("y")];
            console.log(pets.map((n: Named) => n.name).join(","));
            console.log(pets.filter((n: Named) => n.name === "y").length);
            const lengths = pets.map((p: Pet): number | string => p.name.length);
            console.log(typeof lengths[0]);
            class Animal { name(): string { return "animal"; } }
            class Dog extends Animal { override name(): string { return "dog"; } }
            const dogs: Dog[] = [new Dog(), new Dog()];
            console.log(dogs.reduce((total: number, a: Animal) => total + a.name().length, 0));
            const m = new Map<string, number>([["a", 1]]);
            m.forEach((v: number | string) => console.log(typeof v));
            """);
        Assert.Equal("number\nnumber\nnumber\n1,2,3\nx,y\n1\nnumber\n6\nnumber\n", output);
    }

    [Theory]
    [InlineData("class Bag { [key: string]: number; }\nconsole.log(1);")]
    [InlineData("class Animal { n = 1; }\nclass Dog extends Animal { d = 2; }\nclass Pen { pet: Animal = new Animal(); }\nclass DogPen extends Pen { override pet: Dog = new Dog(); }\nconsole.log(new DogPen().pet.n);")]
    public async Task AnIndexSignatureAndAnOverrideAreAllowed(string source) =>
        Assert.Equal("1\n", await RunAsync(source));

    [Theory]
    [InlineData("const a: (number | undefined)[] = [1, , 3];\nconsole.log(a.length);", "An omitted array element is not in Caldril at level 4. Use a dense list with a presence tag or store the present indices separately.")]
    [InlineData("const xs = [1];\nfor (var x of xs) { console.log(x); }", "A var declaration is not in Caldril at level 4. Use let or const and declare the binding before its first use.")]
    [InlineData("class A { n = 1; }\nfunction mixin(b: typeof A): typeof A { return b; }\nclass B extends mixin(A) { }\nconsole.log(new B().n);", "Choosing a base class at run time is not in Caldril at level 4. Extend a named class or a const alias of it.")]
    public async Task TheProfilesClassRulesAreRefusedForGood(string source, string expected)
    {
        var errors = await ErrorsAsync(source);
        Assert.Contains(errors, d => d.Refusal == DiagnosticRefusal.OutOfProfile && d.Message == expected);
        Assert.DoesNotContain(errors, d => d.Refusal == DiagnosticRefusal.NotBuiltYet);
    }

    [Fact]
    public async Task TheCheckerOwnsAnInvalidClassIndex()
    {
        var errors = await ErrorsAsync("class P { x = 1; }\nconst p = new P();\nfunction get(k: string) { return p[k]; }");
        var diagnostic = Assert.Single(errors);
        Assert.Equal("TS7053", diagnostic.ExternalCode);
        Assert.Equal(DiagnosticRefusal.None, diagnostic.Refusal);
    }
}
