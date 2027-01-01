using Caldril.Bytecode;
using Caldril.Diagnostics;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Level 3 checks spreads, optional reads and detached methods at run time.
// Refusals of incompatible views use level 4.
public sealed class StructuralTypesTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // An optional member read as `number | undefined` (with the unions slice, which Phase A
    // refused before).
    [Fact]
    public async Task AnOptionalMemberReadsAsNullable()
    {
        var output = await RunAsync("""
            interface P { x?: number }
            const p: P = {};
            const v = p.x;
            console.log(v === undefined);
            const q: P = { x: 4 };
            console.log(q.x ?? 0);
            """);
        Assert.Equal("true\n4\n", output);
    }

    // Shapes across the other wave-3 features: a switch, a comma expression, a labelled loop
    // with continue, an uninitialized binding assigned in both branches, and an async function.
    [Fact]
    public async Task ShapesFlowThroughSwitchCommaLabelsAndAsync()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface Named { name: string }
            class Dog { name: string; constructor(n: string) { this.name = n; } }
            function pick(k: number): Named {
              switch (k) {
                case 1: return new Dog("rex");
                case 2: return { name: "lit" };
                default: return { name: "anon" };
              }
            }
            let count = 0;
            const first: Named = (count++, new Dog("seq"));
            console.log(first.name + " " + count);
            outer: while (count < 4) {
              count++;
              let n: Named;
              if (count % 2 === 0) { n = new Dog("even"); } else { n = { name: "odd" }; }
              if (count === 3) continue outer;
              console.log(n.name);
            }
            async function later(): Promise<number> { const n: Named = pick(2); return n.name.length; }
            console.log(pick(1).name + " " + pick(2).name + " " + pick(3).name);
            console.log(await later());
            """);
        Assert.True(run.ExitCode == 0, run.StandardError);
        Assert.Equal("seq 1\neven\neven\nrex lit anon\n3\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task LiteralsAndInterfacesRunThroughShapeInterfaces()
    {
        var output = await RunAsync("""
            interface Point { x: number; y: number }
            type Named = { readonly name: string; size?: number };
            function len(p: Point): number { return p.x * p.x + p.y * p.y; }
            const p: Point = { x: 3, y: 4 };
            console.log(len(p));
            p.x = 6;
            console.log(p.x);
            const q = { x: 1, y: 2 };
            console.log(len(q));
            const n: Named = { name: "box" };
            console.log(n.name);
            console.log("size" in n);
            const m: Named = { name: "big", size: 10 };
            console.log("size" in m);
            const same: Point = p;
            console.log(same === p);
            """);
        Assert.Equal("25\n6\n5\nbox\nfalse\ntrue\ntrue\n", output);
    }

    // Classes become shapes where the closure proves it: a field is read and written through
    // an accessor, a method is its own slot, a subclass repeats its base's conformances and its
    // override is what the slot calls.
    [Fact]
    public async Task ClassesConvertToShapesWithOverridesAndSubclasses()
    {
        var output = await RunAsync("""
            interface Shape { area(): number; readonly name: string }
            interface Named { readonly name: string }
            class Circle {
              readonly name: string = "circle";
              r: number;
              constructor(r: number) { this.r = r; }
              area(): number { return 3 * this.r * this.r; }
            }
            class Square {
              name: string = "square";
              side: number;
              constructor(side: number) { this.side = side; }
              area(): number { return this.side * this.side; }
            }
            class Unit extends Square {
              constructor() { super(1); }
              override area(): number { return 100; }
            }
            function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
            function label(n: Named): string { return n.name; }
            const c = new Circle(2);
            const s = new Square(3);
            const u = new Unit();
            console.log(total(c, s));
            console.log(total(s, u));
            const view: Shape = u;
            console.log(view.area());
            console.log(label(view));
            console.log(label(c));
            const again: Shape = c;
            console.log(again === view);
            console.log(again === c);
            console.log(view instanceof Unit);
            console.log(view instanceof Circle);
            """);
        Assert.Equal("21\n109\n100\nsquare\ncircle\nfalse\ntrue\ntrue\nfalse\n", output);
    }

    // An omitted optional member is undefined; `in` tests it (R8); a
    // destructuring default applies when it is absent. A literal viewed as a shape with an
    // optional writable member it lacks gets hidden storage for it (R4 allows literals).
    [Fact]
    public async Task OptionalMembersAreAbsentUntilWrittenAndLiteralsGetHiddenStorage()
    {
        var output = await RunAsync("""
            interface Box { width: number; height: number; label?: string; depth?: number }
            interface Flat { width: number; height: number }
            interface Tagged { readonly width: number; label?: string }
            function area(f: Flat): number { return f.width * f.height; }
            function describe(t: Tagged): string {
              const { label = "none" } = t;
              return label + " " + t.width;
            }
            const b: Box = { width: 2, height: 3 };
            console.log(area(b));
            console.log("label" in b);
            console.log(describe(b));
            b.label = "crate";
            console.log("label" in b);
            console.log(describe(b));
            const { width, depth = 7, ...rest } = b;
            console.log(width + depth);
            console.log(rest.height);
            const flat: Flat & Tagged = { width: 5, height: 1 };
            const t: Tagged = flat;
            console.log(describe(t));
            t.label = "late";
            console.log(describe(t));
            console.log("label" in t);
            const nested = { inner: { width: 1, height: 2 }, n: 4 };
            console.log(area(nested.inner) + nested.n);
            nested.inner = { width: 10, height: 10 };
            console.log(area(nested.inner));
            """);
        Assert.Equal("6\nfalse\nnone 2\ntrue\ncrate 2\n9\n3\nnone 5\nlate 5\ntrue\n6\n100\n", output);
    }

    // Spread copies the members of each operand's static type, left to right: a later key
    // overrides in place, an absent optional member does not override, and each operand is
    // evaluated once, in order. A class instance's fields spread like a view's members.
    [Fact]
    public async Task SpreadCopiesStaticMembersLeftToRight()
    {
        var output = await RunAsync("""
            interface Point { x: number; y: number }
            interface Style { color?: string; width?: number }
            class Pixel { x: number = 1; y: number = 2; on: boolean = true; }
            class Log { text: string = ""; }
            function first(log: Log, p: Point): Point { log.text = log.text + "a"; return p; }
            function second(log: Log): Point { log.text = log.text + "b"; return { x: 7, y: 8 }; }
            function show(s: Style): string {
              const { color = "none", width = 0 } = s;
              return color + "/" + width;
            }
            function run(): void {
              const base: Point = { x: 1, y: 2 };
              const moved = { ...base, x: 10 };
              console.log(moved.x + moved.y);
              console.log(base.x);
              const lit = { ...{ x: 3 }, ...base };
              console.log(lit.x);
              const pixel = new Pixel();
              const copy = { ...pixel, y: 20 };
              console.log(copy.x + copy.y);
              console.log(copy.on);
              const dflt: Style = { color: "red", width: 1 };
              const over: Style = { width: 5 };
              console.log(show({ ...dflt, ...over }));
              console.log(show({ ...over, ...dflt }));
              console.log(show({ ...over }));
              console.log("color" in { ...over, color: "blue" });
              const log = new Log();
              const both = { ...first(log, base), ...second(log) };
              console.log(log.text + " " + both.x);
            }
            run();
            """);
        Assert.Equal("12\n1\n1\n21\ntrue\nred/5\nred/1\nnone/5\ntrue\nab 7\n", output);
    }

    // P-1: one object is one identity through every view and every carrier: a local, a
    // parameter and a result, a class field, a literal's member, a closure's capture, a shared
    // binding's cell, a method slot's adapter (which converts its coarse carriers and calls the
    // override). No box is ever stored.
    [Fact]
    public async Task IdentityHoldsThroughEveryView()
    {
        var output = await RunAsync("""
            interface Node2 { readonly id: number }
            interface Visitor { visit(n: Node2): Node2; count(): number }
            class Leaf { readonly id: number; constructor(id: number) { this.id = id; } }
            class Holder { node: Node2; constructor(node: Node2) { this.node = node; } }
            class Echo {
              seen: number = 0;
              visit(n: Node2): Node2 { this.seen += 1; return n; }
              count(): number { return this.seen; }
            }
            class LoudEcho extends Echo {
              override visit(n: Node2): Node2 { this.seen += 10; return n; }
            }
            function same(n: Node2): Node2 { return n; }
            function run(): void {
              const leaf = new Leaf(1);
              const asNode: Node2 = leaf;
              const lit = { id: 2 };
              const litNode: Node2 = lit;
              console.log(asNode === leaf);
              console.log(litNode === lit);
              console.log(same(asNode) === leaf);
              const holder = new Holder(lit);
              console.log(holder.node === litNode);
              holder.node = leaf;
              console.log(holder.node === asNode);
              const boxed = { inner: asNode };
              console.log(boxed.inner === leaf);
              const capture = () => asNode;
              console.log(capture() === leaf);
              let cell: Node2 = lit;
              const read = () => cell;
              cell = leaf;
              console.log(read() === leaf);
              const echo: Visitor = new Echo();
              console.log(echo.visit(leaf) === leaf);
              console.log(echo.visit(lit) === litNode);
              console.log(echo.count());
              const loud: Visitor = new LoudEcho();
              console.log(loud.visit(asNode) === leaf);
              console.log(loud.count());
              const fn = { apply: (n: Node2) => n.id * 100 };
              console.log(fn.apply(lit));
              console.log(asNode === litNode);
            }
            run();
            """);
        Assert.Equal("true\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\n2\ntrue\n10\n200\nfalse\n", output);
    }

    // Mutually assignable shapes (one key, two views) convert by a move; nested destructuring
    // reads through each level; a method's shape result and a function-typed readonly member
    // pass through their carriers.
    [Fact]
    public async Task MutuallyAssignableShapesNestedPatternsAndFunctionMembers()
    {
        var output = await RunAsync("""
            interface A { x: number; y: string }
            interface B { y: string; x: number }
            interface Pair { first: A; readonly second: { label: string } }
            interface Maker { make(n: number): A; readonly scale: (n: number) => number }
            class Factory {
              readonly scale: (n: number) => number;
              constructor(k: number) { this.scale = (n: number) => n * k; }
              make(n: number): A { return { x: this.scale(n), y: "made" }; }
            }
            function flip(a: A): B { return a; }
            function back(b: B): A { return b; }
            function run(): void {
              const a: A = { x: 1, y: "one" };
              const b = flip(a);
              console.log(back(b) === a);
              b.x += 41;
              console.log(a.x);
              const pair: Pair = { first: a, second: { label: "L" } };
              const { first: { x, y }, second: { label } } = pair;
              console.log(x + " " + y + " " + label);
              const maker: Maker = new Factory(3);
              const made = maker.make(5);
              console.log(made.x + " " + made.y);
              console.log(maker.scale(7));
              const counter = { n: 0 };
              for (let i = 0; i < 4; i++) { counter.n += i; }
              console.log(counter.n);
            }
            run();
            """);
        Assert.Equal("true\n42\n42 one L\n15 made\n21\n6\n", output);
    }

    // Interfaces that extend interfaces, intersections, a recursive shape with an optional
    // member, a class's shape-typed field read through a readonly view of the class and written
    // through a view of the field, a closure made at its context's shape type, and identity
    // between views of different keys.
    [Fact]
    public async Task ExtendedIntersectedRecursiveAndNestedShapes()
    {
        var output = await RunAsync("""
            interface Point { x: number; y: number }
            interface HasP { readonly p: Point }
            interface Link { value: number; next?: Link }
            interface Base { id: number }
            interface Child extends Base { name: string }
            type Both = Base & { tag: string };
            class H { p: Point = { x: 1, y: 2 }; }
            function run(): void {
              const hp: HasP = new H();
              console.log(hp.p.x + hp.p.y);
              const chain: Link = { value: 1, next: { value: 2 } };
              console.log("next" in chain);
              const { next = chain } = chain;
              console.log(next.value);
              const child: Child = { id: 7, name: "c" };
              const asBase: Base = child;
              console.log(asBase.id + " " + (asBase === child));
              const both: Both = { id: 3, tag: "t" };
              console.log(both.id + both.tag);
              const mk: () => Point = () => ({ x: 5, y: 6 });
              console.log(mk().y);
              const named: { readonly x: number } = mk();
              console.log(named.x);
              const p: Point = { x: 1, y: 1 };
              const onlyX: { readonly x: number } = p;
              console.log(onlyX === p);
              const h = new H();
              const viewOfField: Point = h.p;
              viewOfField.x = 40;
              console.log(h.p.x);
            }
            run();
            """);
        Assert.Equal("3\ntrue\n2\n7 true\n3t\n6\n5\ntrue\n40\n", output);
    }

    // Two concrete layouts implement the same shape.
    [Fact]
    public async Task ShapesAreProgramWideIdentitiesWithItables()
    {
        var compilation = await Toolchain.CompileAsync("""
            interface Point { x: number; y: number }
            interface Other { y: number; x: number }
            class Pt { x: number = 1; y: number = 2; }
            function sum(p: Point): number { return p.x + p.y; }
            function other(o: Other): number { return o.x; }
            console.log(sum(new Pt()) + sum({ x: 3, y: 4 }) + other(new Pt()));
            """);
        Assert.True(compilation.Succeeded, string.Join("\n", compilation.Diagnostics.Items.Select(static d => d.Message)));
        var image = compilation.Image!;
        // E2: a shape is a program-wide TYPES kind-8 identity with its exact
        // member types, not Phase A's module-owned `$shape` nominal named by its key.
        Assert.DoesNotContain(image.Types.Values, static type => type is ModuleTypeIdentity.Nominal { Namespace.Segments: ["$shape"] });
        var shapes = image.Types.Values.OfType<ModuleTypeIdentity.Shape>().ToList();
        Assert.Equal(["{1:x=f64;1:y=f64}"], shapes.Select(static shape => shape.RuntimeForm()));
        Assert.All(shapes[0].Members, static member => Assert.Equal(ShapeMemberFlags.None, member.Flags));
        var listing = image.DispatchTables.Values.Where(static table => table is not null && !table.Interfaces.IsDefaultOrEmpty).ToList();
        Assert.Equal(2, listing.Count);   // Pt and the literal class, each listing the one key once
        Assert.All(listing, static table => Assert.Single(table!.Interfaces));
        ModuleContentDigest.Serialize(image);   // the assembler verifies the module as it writes it
    }

    // spec: CMP-HIL-006(1,12,14)
    [Theory]
    [InlineData("class C { x: number = 1; } const c: C = { x: 2 };", "Using a plain object as a class instance")]
    [InlineData("class C { x: number = 1; } class D { x: number = 2; } const c: C = new D();", "Using an object whose members cannot be verified against the requested type")]
    [InlineData("class C { x: number = 1; } interface I { x: number } const i: I = { x: 1 }; const c: C = i;", "Using a plain object as a class instance")]
    [InlineData("interface R { readonly x: number } interface W { x: number } const r: R = { x: 1 }; const w: W = r;", "Treating a readonly member as writable")]
    [InlineData("interface Opt { x: number; tag?: string } class K { x: number = 1; } const o: Opt = new K();", "Assuming an undeclared optional member has the requested type")]
    [InlineData("type U = { kind: \"a\"; v: number } | { kind: \"b\"; v: number }; interface S { kind: \"a\" | \"b\"; v: number } const s: S = { kind: \"a\", v: 1 }; const u: U = s;", "Keeping a narrowed object type while another reference can change it")]
    [InlineData("class K { x: number = 1; f(): number { return 1; } } const s = { ...new K() };", "Copying properties missing from the declared type")]
    [InlineData("interface F { f(n: number | string): void } const x: F = { f(n: number) {} };", "Assigning a method that accepts fewer values than callers may pass")]
    [InlineData("interface F { f(): number } const o = {} as F;", "Asserting an object type without a distinguishing tag")]
    public async Task ARefusalIdentifiesTheStructuralConversion(string source, string form)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith($"{form} is not in Caldril at level 4.", error.Message);
    }

    [Theory]
    [InlineData("class C { x: number = 1; } class D implements C { x: number = 2; } console.log(new D().x);", "2")]
    [InlineData("class A { n: number = 1; } class B extends A { m: number = 2; } interface HasA { a: A } interface HasB { a: B } const hb: HasB = { a: new B() }; const ha: HasA = hb; console.log(ha.a.n, ha === hb);", "1 true")]
    [InlineData("interface Req { x: number } interface Opt { x?: number } const q: Req = { x: 1 }; const o: Opt = q; console.log(o.x, o === q);", "1 true")]
    [InlineData("interface P { x: number } const f = (p: P) => \"y\" in p; console.log(f({ x: 1 }));", "false")]
    [InlineData("interface P { x: number } function has(k: string, p: P) { return k in p; } console.log(has(\"x\", { x: 1 }), has(\"y\", { x: 1 }));", "true false")]
    [InlineData("interface F { f: () => number } class K { f(): number { return 1; } } const x: F = new K(); console.log(x.f());", "1")]
    [InlineData("interface F { f<T>(x: T): T } function g<U>(u: U) { const o = { f: (): U => u }; const x: { f(): U } = o; console.log(x.f()); } g(1);", "1")]
    [InlineData("interface F { f: () => number } const o = { f() { return 2; } }; const x: F = o; console.log(x.f());", "2")]
    [InlineData("interface F { f(...pair: [number[], number]): string } const o: F = { f(a: { readonly length: number }, b: number) { return `${b}`; } }; console.log(o.f([], 3));", "3")]
    public async Task AReadThroughACompatibleViewKeepsTheValue(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("interface I { x: number; y: number } class D implements I { x: number = 2; }", "TS2420")]
    [InlineData("interface F { f(): number } const x: F = { f(): number { return 'wrong'; } };", "TS2322")]
    public async Task TypeScriptChecksTheDeclaredContract(string source, string code)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Equal(code, Assert.Single(compilation.Diagnostics.Items).ExternalCode);
    }

    [Fact]
    public async Task GenericClassAliasesStillRequireInstances()
    {
        const string source = """
            class Box<T> { constructor(public value: T) {} }
            type NumberBox = Box<number>;
            const original = new Box(1);
            const alias: NumberBox = original;
            const other: NumberBox = { value: 2 };
            """;
        Assert.Empty(TypeScriptCompiler.Analyze([new("main.ts", source)]).Diagnostics.Items);
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, diagnostic.Refusal);
        Assert.Equal(source.IndexOf("{ value: 2 }", StringComparison.Ordinal), diagnostic.Span.Start);
        Assert.StartsWith("Using a plain object as a class instance is not in Caldril at level 4.", diagnostic.Message);
    }

    [Fact]
    public async Task TheCheckerOwnsAnAssignmentFromAPrivateMember()
    {
        var compilation = await Toolchain.CompileAsync(
            "interface P { readonly x: number } class K { private x: number = 1; } const p: P = new K();");
        var diagnostic = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal("TS2322", diagnostic.ExternalCode);
        Assert.Equal(DiagnosticRefusal.None, diagnostic.Refusal);
    }

    // spec: CMP-HIL-006(14)
    private const string Unrelated = "Using an object whose members cannot be verified against the requested type";
    private const string Plain = "Using a plain object as a class instance";

    [Theory]
    [InlineData("const a: A = new B();", Unrelated)]
    [InlineData("let a: A = new A(); a = (new B());", Unrelated)]
    [InlineData("function f(a: A): void { } f(new B());", Unrelated)]
    [InlineData("function f(): A { return new B(); }", Unrelated)]
    [InlineData("class C { f: A = new B(); }", Unrelated)]
    [InlineData("function f(a: A = new B()): void { }", Plain)]
    [InlineData("const k: () => A = () => new B();", Unrelated)]
    [InlineData("const k: (n: number) => A = (n) => { return new B(); };", Unrelated)]
    [InlineData("async function f(): Promise<A> { return new B(); }", Unrelated)]
    [InlineData("async function g(): Promise<B> { return new B(); } async function f(): Promise<A> { return g(); }", Unrelated)]
    [InlineData("const k: () => Promise<A> = async () => new B();", Plain)]
    [InlineData("const xs: A[] = [new A()]; xs[0] = new B();", Unrelated)]
    [InlineData("const c: A | null = new B();", Unrelated)]
    [InlineData("function f(b: B | null): void { const a: A | null = b; }", Plain)]
    [InlineData("const f: () => A = function(){return new B()};", Unrelated)]
    public async Task UnrelatedClassesAreRefusedOnce(string source, string form)
    {
        var compilation = await Toolchain.CompileAsync("class A { x: number = 1; } class B { x: number = 2; }\n" + source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith($"{form} is not in Caldril at level 4.", error.Message);
        Assert.Contains("The source type is 'B", error.Message);
        Assert.Contains("and the destination is 'A", error.Message);
    }

    // TypeScript's assignability is not transitive with optional members: Wide is a Mid, a Mid
    // is a Narrow (it lacks the optional `a`), but Wide's `a` is a number where Narrow's is a
    // string. The closure finds the occupant and refuses the conversion, naming it, where
    // TypeScript accepts the program and `"a" in f(m)` would see a number as a string.
    [Fact]
    public async Task TheClosureRefusesAConversionTypeScriptAcceptsOnlyBecauseItIsNotTransitive()
    {
        var compilation = await Toolchain.CompileAsync("""
            interface Wide { a: number; c: number }
            interface Mid { c: number }
            interface Narrow { c: number; readonly a?: string }
            function f(m: Mid): Narrow { return m; }
            const w: Wide = { a: 1, c: 2 };
            const m: Mid = w;
            console.log("a" in f(m));
            """);
        Assert.Null(compilation.Image);
        Assert.Equal("Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Mid' and the destination is 'Narrow' at 'a'. Use a readonly view with stable member types.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    // The same, where the object is seen as Mid by way of a member of a union, a callback's argument or a type
    // parameter's constraint. An object that gives Narrow what it asks goes the same way.
    [Theory]
    [InlineData("function f(m: Mid | string): Narrow | undefined { return typeof m === \"string\" ? undefined : m; } console.log(f(new Wide())?.a);")]
    [InlineData("function f(m: Mid | string): Narrow | undefined { return typeof m === \"string\" ? undefined : m; } const w = new Wide(); console.log(f(w)?.a);")]
    [InlineData("const all: (Mid | number)[] = []; all.push(new Wide()); for (const m of all) if (typeof m !== \"number\") { const n: Narrow = m; console.log(n.a); }")]
    [InlineData("const all: Mid[] = [new Wide()]; all.forEach((n: Narrow) => { console.log(n.a); });")]
    [InlineData("const all: (Mid | Narrow)[] = [new Wide()]; all.forEach((n: Narrow) => { console.log(n.a); });")]
    [InlineData("function f<T extends Mid>(m: T): Narrow { return m; } console.log(f(new Wide()).a);")]
    public async Task TheClosureFollowsAnObjectThroughUnionsCallbacksAndConstraints(string uses)
    {
        const string types = "interface Mid { c: number } interface Narrow { c: number; readonly a?: string } ";
        var refused = await Toolchain.CompileAsync(types + "class Wide { c = 1; readonly a: number = 2; } " + uses);
        Assert.Null(refused.Image);
        var error = Assert.Single(refused.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("and the destination is 'Narrow' at 'a'.", error.Message);
        var declared = types.Replace("interface Mid {", "interface Mid { readonly a?: string;", StringComparison.Ordinal);
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, declared + "class Wide { c = 1; readonly a: string = \"x\"; } " + uses);
        Assert.Equal((0, "x\n"), (run.ExitCode, run.StandardOutput.ReplaceLineEndings("\n")));
    }

    // The same, where the object is an instance of a generic class, of one below it, or of one below
    // a class that is not generic.
    [Theory]
    [InlineData("class Box<T> { constructor(public v: T, public a: number) {} }", "new Box(1, 2)")]
    [InlineData("class Box<T> { constructor(public v: T, public a: T) {} } console.log(new Box(\"a\", \"b\").a);", "new Box(1, 2)")]
    [InlineData("class Box<T> { constructor(public v: T) {} } class Tagged<T> extends Box<T> { a = 2; }", "((b: Box<number>) => b)(new Tagged(1))")]
    [InlineData("class Base { v = 1; } class Tagged<T> extends Base { constructor(public w: T) { super(); } a = 2; }", "((b: Base) => b)(new Tagged(\"w\"))")]
    public async Task AViewThatAnInstanceOfAGenericClassCannotGiveIsRefused(string classes, string value)
    {
        var compilation = await Toolchain.CompileAsync($$"""
            {{classes}}
            interface Mid { readonly v: number }
            interface Narrow { readonly v: number; readonly a?: string }
            const m: Mid = {{value}};
            const n: Narrow = m;
            console.log(n.a);
            """);
        Assert.Null(compilation.Image);
        Assert.Equal("Keeping a narrowed object type while another reference can change it is not in Caldril at level 4. The source type is 'Mid' and the destination is 'Narrow' at 'a'. Use a readonly view with stable member types.",
            Assert.Single(compilation.Diagnostics.Items).Message);
    }

    // The source declares each optional member exposed by the view.
    [Fact]
    public async Task AnInstanceOfAGenericClassGivesTheViewsItsTypeArgumentsAllow()
    {
        var output = await RunAsync("""
            class Box<T, Tag = string, Mark = boolean> { declare readonly tag?: Tag; declare readonly mark?: Mark; constructor(public v: T) {} }
            class Tagged<T> extends Box<T> { tag = "t"; }
            class Named extends Box<string, number> { tag = 4; }
            interface Mid { readonly v: number; readonly tag?: string }
            interface Narrow { readonly v: number; readonly tag?: string }
            interface Holds { readonly item: Mid }
            class Holder { readonly item = new Box(4); }
            function f(b: Box<number>): Narrow { const m: Mid = b; return m; }
            console.log(f(new Tagged(1)).tag, f(new Box(2)).tag, new Named("q").tag);
            const held: Holds = new Holder();
            const maybe: Mid | undefined = held.item;
            const all: (Mid | null)[] = [new Box(5), null, held.item];
            console.log(maybe?.v, all.map(x => x?.v ?? 0).join());
            class Listed<U> extends Box<U[], string, number> { mark = 5; }
            class Numbers extends Listed<number> {}
            interface HasText { readonly v: string; readonly mark?: boolean }
            interface Marked { readonly v: string; readonly mark?: boolean }
            const text: HasText = new Box("s");
            const marked: Marked = text;
            console.log(marked.v, marked.mark, new Numbers([1]).v.length);
            """);
        Assert.Equal("t undefined 4\n4 5,0,4\ns undefined 1\n", output);
    }

    // Allowed by the same rules: readonly members are covariant (a derived class where a base is
    // declared), and a class lacking a readonly optional member reads it as absent.
    [Fact]
    public async Task ReadonlyMembersAreCovariantAndAMissingReadonlyOptionalMemberIsAbsent()
    {
        var output = await RunAsync("""
            class A { n: number = 1; }
            class B extends A { m: number = 2; }
            interface HasA { readonly a: A }
            interface HasB { a: B }
            interface Opt { x: number; readonly tag?: string }
            class K { x: number = 1; declare readonly tag?: string; }
            const hb: HasB = { a: new B() };
            const ha: HasA = hb;
            console.log(ha.a.n);
            console.log(ha.a === hb.a);
            const o: Opt = new K();
            console.log("tag" in o);
            console.log(o.x);
            """);
        Assert.Equal("1\ntrue\nfalse\n1\n", output);
    }

    // A call through the view keeps its receiver. A detached call loses it.
    [Fact]
    public async Task LiteralMethodsDispatchThroughViewsAndKeepTheirReceiver()
    {
        var output = await RunAsync("""
            interface Counter { n: number; next(step: number): number }
            interface Next { next(step: number): number }
            function make(start: number): Counter {
                let calls = 0;
                return { n: start, next(step) {
                    calls++;
                    this.n += step;
                    const read = () => this.n;
                    return read() + calls;
                } };
            }
            const a = make(10);
            const b = make(100);
            const alias: Next = a;
            const detached = alias.next;
            try { detached(2); } catch (error) { console.log(error instanceof TypeError); }
            console.log(alias === a, a === b);
            console.log(alias.next(2), b.next(3), a.next(2), a.n);
            const c: Counter = { n: 7, next: function (step) { return this.n + step; } };
            console.log(c.next(1));
            class Owner {
                n: number = 30;
                make(): Counter { return { n: 1, next: step => this.n + step }; }
            }
            console.log(new Owner().make().next(5));
            const inferred = { f() { return 1; } };
            console.log(inferred.f());
            interface Handler { handle(value: number): void }
            const ignored: Handler = { ["handle"]() { console.log("called"); return 1; } };
            const wide: Handler = { handle(value: string | number) { console.log(typeof value); } };
            ignored.handle(4);
            wide.handle(8);
            """);
        Assert.Equal("true\ntrue false\n14 104 17 14\n8\n35\n1\ncalled\nnumber\n", output);
    }

    [Fact]
    public async Task LiteralMethodSlotsCarryArrayResultsAndClosedGenericArguments()
    {
        var output = await RunAsync("""
            interface Reader<T> { read(): T }
            function use<T>(reader: Reader<T>): T { return reader.read(); }
            function wrap<T>(value: T): Reader<T> { return { read() { return value; } }; }
            console.log(use(wrap(12)));
            const text = "hello";
            const reader: Reader<string[]> = { read() { return [text]; } };
            console.log(use(reader).join());
            const fields = { n: 8 };
            const other = { ...fields, read() { return this.n; } };
            console.log(use(other));
            """);
        Assert.Equal("12\nhello\n8\n", output);
    }

    // Reading a function property preserves identity. Calling it detached loses this.
    [Fact]
    public async Task MethodSyntaxCanInitializeAFunctionProperty()
    {
        var output = await RunAsync("""
            interface Counter { count: number; read: () => number }
            const counter: Counter = { count: 4, read() { return this.count; } };
            const read = counter.read;
            const same = read === counter.read;
            counter.count = 7;
            counter.read = () => 8;
            try { read(); } catch (error) { console.log(error instanceof TypeError); }
            console.log(counter.read(), same);
            """);
        Assert.Equal("true\n8 true\n", output);
    }

    // A spread that always gives a member replaces its earlier value, whatever the types of the two.
    // A member that is optional does not replace it when absent, and an explicit undefined is present.
    [Fact]
    public async Task ASpreadReplacesAnEarlierValueOfAnotherType()
    {
        var output = await RunAsync("""
            interface Held { k: number | undefined; j: number }
            interface Named { k: string }
            interface Patch { k?: number }
            const base = { k: 1, j: 1 };
            const held: Held = { k: undefined, j: 2 };
            console.log({ ...base, ...held }.k, { ...held, ...base }.k + 1, { ...held, k: 3 }.k + 1, "k" in held);
            const named: Named = { k: "n" };
            console.log({ ...base, ...named }.k.length, { ...named, ...base }.k + 1);
            function patched(p: Patch): string | number { return { ...named, ...p }.k; }
            console.log(patched({ k: 4 }), patched({}));
            """);
        Assert.Equal("undefined 2 4 true\n1 2\n4 n\n", output);
    }

    [Theory]
    [InlineData("function f(r: readonly number[]) { return r as number[]; }")]
    [InlineData("function f(r: readonly number[]) { return <number[]>r; }")]
    [InlineData("function f<T>(r: readonly T[]) { return r as T[]; }")]
    [InlineData("function f(r: readonly [number, string]) { return r as [number, string]; }")]
    [InlineData("function f(r: readonly number[] | undefined) { return r as number[] | undefined; }")]
    [InlineData("function f(r: readonly (readonly number[])[]) { return r as readonly number[][]; }")]
    [InlineData("interface H { readonly xs: readonly number[] } function f(r: H) { return r as { xs: number[] }; }")]
    [InlineData("function f(m: ReadonlyMap<string, number>) { return m as Map<string, number>; }")]
    [InlineData("function f(s: ReadonlySet<string>) { return s as Set<string>; }")]
    [InlineData("function f(s: ReadonlySet<string> | null) { return s as Set<string> | null; }")]
    [InlineData("interface H { readonly m: ReadonlyMap<string, number> } function f(h: H) { return h as { m: Map<string, number> }; }")]
    [InlineData("function f(m: ReadonlyMap<string, readonly number[]>) { return m as ReadonlyMap<string, number[]>; }")]
    public async Task AnAssertionDoesNotMakeAReadonlyCollectionWritable(string source)
    {
        var result = await Toolchain.CompileAsync(source);
        Assert.Null(result.Image);
        var error = Assert.Single(result.Diagnostics.Items);
        Assert.Equal("Asserting an object type without a distinguishing tag is not in Caldril at level 4. Declare a discriminant and check it first.", error.Message);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
    }

    // A copy is writable, and an assertion to a readonly type is a view.
    [Fact]
    public async Task ACopyOfAReadonlyCollectionIsWritable()
    {
        var output = await RunAsync("""
            const held: readonly number[] = [1, 2];
            const copy = [...held];
            copy.push(3);
            const own: number[] = [4];
            const view = own as readonly number[];
            own.push(5);
            console.log(held.join(), copy.join(), view.join());
            const names: ReadonlyMap<string, number> = new Map([["a", 1]]);
            const table = new Map(names);
            table.set("b", 2);
            const seen: ReadonlySet<string> = new Set(["x"]);
            const marks = new Set(seen);
            marks.add("y");
            const shown = table as ReadonlyMap<string, number>;
            console.log(names.size, shown.size, seen.size, marks.size);
            """);
        Assert.Equal("1,2 1,2,3 4,5\n1 2 1 2\n", output);
    }

    // A spread copies the members its operand writes, and no other member of the object around it.
    [Theory]
    [InlineData("x ? { a: 2 } : undefined", "2,1 -,1")]
    [InlineData("x ? { a: 2 } : null", "2,1 -,1")]
    [InlineData("x ? null : { a: 2 }", "-,1 2,1")]
    [InlineData("x ? { a: 2 } : {}", "2,1 -,1")]
    [InlineData("x && { a: 2 }", "2,1 -,1")]
    [InlineData("x && ({ a: 2 } as const)", "2,1 -,1")]
    [InlineData("x && { ...y }", "3,1 -,1")]
    [InlineData("x ? { b: 5 } : {}", "-,5 -,1")]
    [InlineData("x ? { b: 5 } : null", "-,5 -,1")]
    [InlineData("x ? (y.a > 0 ? { a: 5 } : null) : undefined", "5,1 -,1")]
    [InlineData("x ? { a: 5 } : y", "5,1 3,1")]
    [InlineData("(x ? y : undefined) ?? { a: 7 }", "3,1 7,1")]
    [InlineData("(x ? y : null) || { a: 7 }", "3,1 7,1")]
    [InlineData("{ ...y }", "3,1 3,1")]
    public async Task ASpreadCopiesOnlyWhatItsOperandWrites(string operand, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, $$"""
            interface P { a?: number; b: number }
            function made(x: boolean, y: { a: number }): P { return { b: 1, ...({{operand}}) }; }
            function show(p: P) { return (p.a ?? "-") + "," + p.b; }
            console.log(show(made(true, { a: 3 })), show(made(false, { a: 3 })));
            """, nameof(ASpreadCopiesOnlyWhatItsOperandWrites));
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The literal takes its values' types from the object around it, though it does not write all of that object.
    [Fact]
    public async Task AGuardedSpreadLiteralIsTypedByTheObjectAroundIt()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            interface P { f?: (n: number) => number; inner?: { z?: number }; b: string }
            function made(x: boolean): P { return { b: "q", ...(x ? { f: n => n + 1, inner: { z: 1 } } : null) }; }
            console.log(made(true).f?.(1), made(true).inner?.z, made(true).b, made(false).inner === undefined, made(false).b);
            """, nameof(AGuardedSpreadLiteralIsTypedByTheObjectAroundIt));
        Assert.Equal("", run.StandardError);
        Assert.Equal("2 1 q true q\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // A union's value enters an object type that each of its members can be.
    [Fact]
    public async Task AUnionEntersAShapeEachOfItsMembersCanBe()
    {
        var output = await RunAsync("""
            class C { n = 1; }
            class D { n = 2; }
            class G<T> { constructor(public n: number, public held: T) {} }
            interface N { n: number; }
            interface P { n: number; p: string; }
            function push(v: C | N): number { const out: N[] = []; out.push(v); out.unshift(v); return out[0].n + out.length; }
            function keep(v: C | P): number {
                const set = new Set<N>(); const map = new Map<string, N>();
                set.add(v); map.set("k", v);
                return set.has(v) ? map.get("k")!.n : -1;
            }
            function build(v: C | D): N[] { const held: { v: N } = { v }; return [v, held.v]; }
            function back(v: G<string> | D | undefined): N | undefined { return v; }
            const c = new C();
            const same: N = c as C | N;
            console.log(push(new C()), push({ n: 5 }), keep(new C()), keep({ n: 6, p: "" }));
            console.log(build(new D()).map(x => x.n).join(), back(new G(7, "g"))?.n, back(new D())?.n, back(undefined) === undefined, same === c);
            """);
        Assert.Equal("3 7 1 6\n2,2 7 2 true true\n", output);
    }

    [Fact]
    public async Task AConstrainedParameterEntersWhatItsConstraintDoes()
    {
        var output = await RunAsync("""
            class C { n = 1; k = "c"; }
            class E extends C { m = 3; }
            interface N { n: number; }
            interface P { n: number; p: string; }
            function n(x: N): number { return x.n; }
            function k(x: C): string { return x.k; }
            function shape<T extends P>(x: T, out: N[]): T { out.push(x); return n(x) === x.n ? x : x; }
            function either<T extends C | P>(x: T): N { return x; }
            function derived<T extends E, U extends T>(x: U): string { return k(x) + n(x); }
            const out: N[] = [];
            const given = { n: 4, p: "p", more: true };
            console.log(shape(given, out).more, out[0] === given, either(new C()).n, either({ n: 2, p: "" }).n, derived(new E()));
            """);
        Assert.Equal("true true 1 2 c1\n", output);
    }

    // What one member cannot be, the union cannot.
    [Theory]
    [InlineData("function f(x: C | D, out: W[]): void { out.push(x); }")]
    [InlineData("function f(x: C | D): W { return x; }")]
    [InlineData("function f(x: C | D): W[] { return [x]; }")]
    [InlineData("function f<T extends D>(x: T, out: W[]): void { out.push(x); }")]
    public async Task AWritableFieldKeepsItsTypeThroughAUnion(string source)
    {
        var result = await Toolchain.CompileAsync("class C { n: number | string = 1; } class D { n = 2; } interface W { n: number | string; } " + source);
        Assert.Null(result.Image);
        Assert.Contains(result.Diagnostics.Items, static item => item.Refusal == DiagnosticRefusal.OutOfProfile &&
            item.Message.Contains("Giving one object two incompatible writable types is not in Caldril at level 4.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APropertyHoldsATask()
    {
        var output = await RunAsync("""
            interface J { p: Promise<number>; }
            interface K { readonly p?: Promise<number>; done: Promise<void> }
            type R = { k: "a"; p: Promise<string> } | { k: "b"; n: number };
            class Job { p = Promise.resolve(3); done = Promise.resolve(); }
            async function add(j: J): Promise<number> { return await j.p + 1; }
            async function read(r: R): Promise<string> { return r.k === "a" ? await r.p : "" + r.n; }
            async function main(): Promise<void> {
                const j: J = { p: Promise.resolve(1) };
                const { p } = j;
                console.log(await add(j), await p, j.p === p, await { ...j }.p, await add(new Job()));
                j.p = Promise.resolve(5);
                const jobs: J[] = [j, { p: Promise.resolve(6) }];
                console.log((await Promise.all(jobs.map(x => x.p))).join(), await read({ k: "a", p: Promise.resolve("x") }), await read({ k: "b", n: 2 }));
                const k: K = new Job();
                await k.done;
                if (k.p !== undefined) console.log(await k.p);
                const bare: K = { done: k.done };
                console.log(bare.p === undefined);
            }
            await main();
            """);
        Assert.Equal("2 1 true 1 4\n5,6 x 2\n3\ntrue\n", output);
    }

    // Generic code gives the instance back as the object type at the call's type arguments, beside another object of that type.
    [Theory]
    [InlineData("const wrap = <T,>(o: { v: T }) => ({ a: o }); const s: { a: { v: string } } = { a: { v: 'pq' } }; console.log(wrap(new B(4)).a.v + 1, s.a.v, wrap(new B('k')).a.v);", "5 pq k")]
    [InlineData("function wrap<T>(o: { v: T }) { return { a: o }; } const s: { a: { v: string } } = wrap(new B('k')); console.log(s.a.v);", "k")]
    [InlineData("function wrap<T>(o: { v: T }) { return { a: o }; } const s: { a: { v: string } } = { a: { v: 'pq' } }; console.log(wrap(new C()).a.v, s.a.v);", "c pq")]
    [InlineData("function id<T>(o: { v: T }) { return o; } const s: { v: string } = { v: 'pq' }; console.log(id(new B('k')).v, id(new B(3)).v, id(new D('d')).v, s.v);", "k 3 d pq")]
    [InlineData("function id<T>(o: { get(): T }) { return [o]; } const s: { get(): string } = { get() { return 'pq'; } }; console.log(id(new B('k'))[0].get(), id(new B(3))[0].get(), s.get());", "k 3 pq")]
    public async Task AnInstanceComesBackFromGenericCodeAtTheCallsTypeArguments(string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            class B<T> { constructor(public v: T) {} get(): T { return this.v; } }
            class C { v = "c"; }
            class D extends B<string> {}

            """ + source);
        Assert.Equal("", run.StandardError);
        Assert.Equal(expected, run.StandardOutput.Trim());
    }
}
