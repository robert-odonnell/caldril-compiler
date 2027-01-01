using Caldril.Modules;
using Caldril.Rmod;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericsCompletenessTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // The predicates retain the type arguments that an instanceof test alone erases.
    // spec: VM-GEN-010(4)
    [Fact]
    public async Task AnInstanceIsUsedAtTheArgumentsAnAnnotationOrAGuardNames()
    {
        var output = await RunAsync("""
            class Box<T> { item: T; constructor(item: T) { this.item = item; } }
            class Node<T> { value: T; constructor(value: T) { this.value = value; } get(): T { return this.value; } }
            class Leaf<T> extends Node<T> {
              extra: number;
              constructor(value: T, extra: number) { super(value); this.extra = extra; }
              pair(): Box<T> { return new Box<T>(this.value); }
            }
            class Deep<T> extends Leaf<T> { depth: number; constructor(value: T) { super(value, 7); this.depth = 3; } }
            class Pair<A> extends Node<Box<A>> { tag: string; constructor(a: A) { super(new Box<A>(a)); this.tag = "pair"; } }
            function isDeep<T>(n: Node<T>): n is Deep<T> { return n instanceof Deep; }
            function isPair<T>(n: Node<Box<T>>): n is Pair<T> { return n instanceof Pair; }
            function isLeaf<T>(n: Node<T>): n is Leaf<T> { return n instanceof Leaf; }
            function probe(n: Node<number>): string {
              if (isDeep(n)) { const deep: Deep<number> = n; return "deep " + (deep.depth + deep.extra + deep.value); }
              if (isLeaf(n)) { return "leaf " + (n.extra + n.value) + " " + n.pair().item; }
              return "node " + n.get();
            }
            function boxed(n: Node<Box<string>>): string {
              if (isPair(n)) { const pair: Pair<string> = n; return pair.tag + " " + pair.value.item; }
              return "plain " + n.get().item;
            }
            console.log(probe(new Node<number>(1)));
            console.log(probe(new Leaf<number>(2, 10)));
            console.log(probe(new Deep<number>(-0.5)));
            console.log(boxed(new Pair<string>("x")));
            console.log(boxed(new Node<Box<string>>(new Box<string>("y"))));
            class Holder { node: Node<number>; constructor(node: Node<number>) { this.node = node; } }
            const h = new Holder(new Leaf<number>(4, 1));
            if (isLeaf(h.node)) { const leaf: Leaf<number> = h.node; console.log(leaf.extra); }
            """);
        Assert.Equal("node 1\nleaf 12 2\ndeep 9.5\npair x\nplain y\n1\n", output);
    }

    // `x instanceof Box` where the operand's type does not fix Box's arguments: an operand of a
    // closed base, of a type parameter, and of an instantiation that does not fix
    // a derived class's own parameter (`Wrap<T> extends Node<number>`). The VM tests the class
    // template's definition: any stamping on the value's base chain answers, a derived
    // template's included.
    // spec: VM-LAYOUT-008(4)
    [Fact]
    public async Task InstanceofAGenericClassTestsAnyInstantiation()
    {
        var output = await RunAsync("""
            class Shape { name(): string { return "shape"; } }
            class Box<T> extends Shape { item: T; constructor(item: T) { super(); this.item = item; } }
            class Pair<A, B> extends Shape { a: A; b: B; constructor(a: A, b: B) { super(); this.a = a; this.b = b; } }
            class Node<T> { value: T; constructor(value: T) { this.value = value; } }
            class Wrap<T> extends Node<number> { tag: T; constructor(tag: T) { super(1); this.tag = tag; } }
            class Labelled<T> extends Box<T> { label: string; constructor(item: T) { super(item); this.label = "l"; } }
            class Circle extends Shape {}
            function kinds(s: Shape): string {
              return (s instanceof Box ? "box" : "not-box") + "/" + (s instanceof Labelled ? "labelled" : "plain");
            }
            function anything(x: Shape): boolean { return x instanceof Pair; }
            function wraps(n: Node<number>): boolean { return n instanceof Wrap; }
            function generic<T>(x: T): boolean { return x instanceof Box; }
            console.log(kinds(new Box<number>(1)));
            console.log(kinds(new Box<string>("s")));
            console.log(kinds(new Labelled<boolean>(true)));
            console.log(kinds(new Circle()));
            console.log(anything(new Pair<number, string>(1, "x")));
            console.log(anything(new Box<number>(2)));
            console.log(anything(new Circle()));
            console.log(wraps(new Wrap<string>("t")));
            console.log(wraps(new Node<number>(2)));
            console.log(generic<Shape>(new Box<Box<number>>(new Box<number>(1))));
            console.log(generic<number>(4));
            console.log(generic<Circle>(new Circle()));
            """);
        Assert.Equal("box/plain\nbox/plain\nbox/labelled\nnot-box/plain\ntrue\nfalse\nfalse\ntrue\nfalse\ntrue\nfalse\nfalse\n", output);
    }

    // `class Numbers extends Box<number>`: a closed class over an instantiation, and closed classes
    // below one. Inherited fields at the base's layout (a type-parameter field's whole cell at a
    // number, -0 and 1e21 through it) through 3,000 allocations; inherited slots bound to the
    // stamped base's implementation; overrides dispatched from a `Box<number>`; `super` calls into
    // the base's templates; a slot the base inherits from its own closed base; `instanceof` and
    // narrowing both ways.
    // spec: VM-GEN-010(9)
    [Fact]
    public async Task AClosedClassOverAnInstantiationInheritsItsLayoutAndSlots()
    {
        var output = await RunAsync("""
            class Shape { kind(): string { return "shape"; } }
            class Box<T> extends Shape {
              item: T;
              count: number;
              constructor(item: T) { super(); this.item = item; this.count = 0; }
              get(): T { this.count = this.count + 1; return this.item; }
              set(item: T): void { this.item = item; }
              describe(): string { return "box"; }
              override kind(): string { return "box-kind"; }
            }
            class Numbers extends Box<number> {
              scale: number;
              constructor(item: number, scale: number) { super(item); this.scale = scale; }
              override describe(): string { return "numbers x" + this.scale + " of " + super.describe(); }
              scaled(): number { return this.item * this.scale; }
            }
            class Big extends Numbers {
              constructor() { super(1e21, 2); }
              override get(): number { return super.get() + 1; }
            }
            class Words extends Box<string> {
              constructor(word: string) { super(word); }
              shout(): string { return this.item + "!"; }
            }
            function read(b: Box<number>): string { return b.describe() + " " + b.get(); }
            function kinds(s: Shape): string { return s.kind(); }
            const n = new Numbers(-0.5, 4);
            console.log(read(n));
            console.log(n.scaled());
            n.set(2.5);
            console.log(n.get() + n.count);
            console.log(n instanceof Box);
            const big = new Big();
            console.log(read(big));
            console.log(big.count);
            console.log(kinds(big));
            const w = new Words("hey");
            console.log(w.shout() + w.get());
            const b: Box<number> = big;
            console.log(b instanceof Numbers);
            if (b instanceof Numbers) { console.log(b.scale); }
            const plain = new Box<number>(7);
            console.log(read(plain));
            console.log(plain instanceof Numbers);
            let total = 0;
            for (let i = 0; i < 3000; i++) { const t = new Numbers(i, 1); total = total + t.get(); }
            console.log(total);
            """);
        Assert.Equal("numbers x4 of box -0.5\n-2\n4.5\ntrue\nnumbers x2 of box 1e+21\n1\nbox-kind\nhey!hey\ntrue\n2\nbox 7\nfalse\n4498500\n", output);
    }

    // `Numbers extends Box<number>` is a closed class in CLASSES and VTABLES whose base is the
    // closed constructed type: the slot it inherits is an Inherited target, its override a
    // closed function, and its layout begins with the stamped base's (the type-parameter field a
    // whole cell over a reference slot and a scalar one, at its exact type). The module verifies
    // and round-trips through RMOD bytes; the verifier refuses an Inherited target without a base
    // or past the base's slots, and an override at another signature.
    // spec: VM-GEN-010(9), RMOD-TEMPLATE-005(1), RMOD-TEMPLATE-005(2), CMP-GENERICS-016(2)
    [Fact]
    public async Task AClosedClassOverAnInstantiationIsAClosedClassWithInheritedTargets()
    {
        // CMP-HIL-007. Published generic and derived classes need a typed layout.
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Shapes", [], ("lib.ts", """
            export class Box<T> {
              item: T;
              constructor(item: T) { this.item = item; }
              get(): T { return this.item; }
              name(): string { return "box"; }
            }
            export class Other extends Box<number> { override get(): number { return 0; } }
            export class Numbers extends Box<number> {
              scale: number;
              constructor(item: number) { super(item); this.scale = 2; }
              override name(): string { return "numbers"; }
            }
            """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [library.Module],
            ("app.ts", """
            import { Numbers, Box, Other } from "Shapes/lib.ts";
            function read(b: Box<number>) { console.log(b.name(), b.get()); }
            const xs = new Numbers(6);
            read(xs);
            console.log(xs.scale);
            read(new Other(4));
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var image = Assert.IsType<ModuleImage>(compilation.Image);
        var (numbersType, numbers) = image.DispatchTables.Single(pair => image.Types[pair.Key] is ModuleTypeIdentity.Nominal { Name: "Numbers" });
        var box = Assert.Single(image.DispatchTables, p => image.Types[p.Key] is ModuleTypeIdentity.Nominal { Name: "Box" });
        Assert.Equal(box.Key, numbers.BaseType);
        Assert.Equal(box.Value.VTable[0], numbers.VTable[0]);
        Assert.NotEqual(box.Value.VTable[1], numbers.VTable[1]);
        var inherited = image.TypeLayouts[box.Key].Fields;
        var fields = image.TypeLayouts[numbersType].Fields;
        Assert.Equal(inherited.ToArray(), fields.Take(inherited.Length).ToArray());
        Assert.True(fields.Length > inherited.Length);
        Assert.True(ModuleVerifier.Verify(image).IsValid, string.Join("\n", ModuleVerifier.Verify(image).Errors));
        var decoded = ModuleReader.Read(ModuleContentDigest.Serialize(image));
        var run = await Toolchain.RunImageAsync(decoded, nameof(AClosedClassOverAnInstantiationIsAClosedClassWithInheritedTargets), []);
        Assert.Equal((0, "numbers 6\n2\nbox 0\n"), (run.ExitCode, run.StandardOutput));

        void Refused(ModuleClassDispatchTable changed, string error)
        {
            var verification = ModuleVerifier.Verify(image with { DispatchTables = image.DispatchTables.SetItem(numbersType, changed) });
            Assert.Contains(verification.Errors, candidate => candidate.Contains(error, StringComparison.Ordinal));
        }
        Refused(numbers with { BaseType = null, VTable = numbers.VTable.SetItem(0, ModuleDispatchTarget.Inherited.Instance) }, "has an Inherited target, but no base");
        Refused(numbers with
        {
            VTable = numbers.VTable.Add(ModuleDispatchTarget.Inherited.Instance),
            VTableSignatures = numbers.VTableSignatures.Add(numbers.VTableSignatures[0]),
        }, "is Inherited, but its base declares no such slot");
        Refused(numbers with { VTableSignatures = numbers.VTableSignatures.SetItem(0, numbers.VTableSignatures[1]) },
            "vtable signature 0 does not match its base slot");
    }

    // Virtual generic methods: `pick<U>` and `wrap<U>` overridden in a closed hierarchy and
    // called through a `Shape`, at several of the call's own arguments, from generic code too
    // (`choose<U>`, whose call's arguments are open until it is stamped), with `super` calls
    // into the overridden implementation; `map<U>` overridden in a generic class over a generic
    // base and in a closed class over an instantiation, called through a `Node<number>` and a
    // `Node<string>`. Each implementation is stamped at load for each site that reaches it.
    // spec: VM-GEN-011(1), VM-GEN-011(3), VM-GEN-011(4), VM-GEN-011(6)
    [Fact]
    public async Task AMethodWithTypeParametersOfItsOwnIsOverriddenAndCalledVirtually()
    {
        var output = await RunAsync("""
            class Box<T> { item: T; constructor(item: T) { this.item = item; } }
            class Shape {
              tag: string;
              constructor(tag: string) { this.tag = tag; }
              wrap<U>(value: U): Box<U> { return new Box<U>(value); }
              pick<U>(a: U, b: U): U { return a; }
            }
            class Circle extends Shape {
              constructor() { super("circle"); }
              override pick<U>(a: U, b: U): U { return b; }
            }
            class Ring extends Circle {
              constructor() { super(); this.tag = "ring"; }
              override wrap<U>(value: U): Box<U> { const inner = super.wrap<U>(value); return new Box<U>(inner.item); }
              override pick<U>(a: U, b: U): U { return super.pick<U>(b, a); }
            }
            function choose<U>(s: Shape, a: U, b: U): U { return s.pick<U>(a, b); }
            const shapes: Shape[] = [new Shape("plain"), new Circle(), new Ring()];
            for (const s of shapes) {
              console.log(s.tag + " " + s.pick<number>(1, 2) + " " + s.pick<string>("a", "b") + " " + choose<boolean>(s, true, false) + " " + s.wrap<number>(7).item);
            }
            const c: Circle = new Ring();
            console.log(c.pick<string>("x", "y"));
            class Node<T> {
              value: T;
              constructor(value: T) { this.value = value; }
              map<U>(f: (t: T) => U): U { return f(this.value); }
            }
            class Leaf<T> extends Node<T> {
              constructor(value: T) { super(value); }
              override map<U>(f: (t: T) => U): U { console.log("leaf map"); return f(this.value); }
            }
            class Numbers extends Node<number> {
              constructor(n: number) { super(n); }
              override map<U>(f: (t: number) => U): U { return f(this.value * 10); }
            }
            function describe(n: Node<number>): string { return n.map<string>((v: number): string => "v=" + v); }
            console.log(describe(new Node<number>(1)));
            console.log(describe(new Leaf<number>(2)));
            console.log(describe(new Numbers(3)));
            const ls: Node<string> = new Leaf<string>("abc");
            console.log(ls.map<number>((v: string): number => v.length));
            """);
        Assert.Equal("plain 1 a true 7\ncircle 2 b false 7\nring 1 a true 7\nx\nv=1\nleaf map\nv=2\nv=30\nleaf map\n3\n", output);
    }

    [Theory]
    [InlineData("class Box<T> { item: T; constructor(item: T) { this.item = item; } } class A { m<U>(n: number, x: U): number { return n > 0 ? this.m<Box<U>>(n - 1, new Box<U>(x)) : 0; } } class B extends A { override m<U>(n: number, x: U): number { return 1; } } console.log(new B().m<number>(2, 1));")]
    [InlineData("class Box<T> { item: T; constructor(item: T) { this.item = item; } } class A { m<U>(n: number, x: U): number { return 0; } } class B extends A { override m<U>(n: number, x: U): number { return n > 0 ? this.m<Box<U>>(n - 1, new Box<U>(x)) : 1; } } class C extends B { override m<U>(n: number, x: U): number { return 2; } } console.log(new B().m<number>(2, 1));")]
    [InlineData("class Box<T> { item: T; constructor(item: T) { this.item = item; } } class Numbers extends Box<number> { constructor() { super(1); } } class Q<T> extends Numbers { tag: T; constructor(tag: T) { super(); this.tag = tag; } } console.log(new Q<string>(\"q\").item);")]
    public async Task FiniteGenericCallsAndAClosedIntermediateBaseRun(string source) =>
        Assert.Equal("1\n", await RunAsync(source));

    // An overridden `pick<U>` gives Shape and Circle one generic slot each in GENERIC_DISPATCH
    // (Circle's bound to its own template), and the call through a Shape is a CALL_VIRT with
    // flags 1 and a VirtualTemplate patch naming Shape's template. The module round-trips
    // through RMOD bytes; the verifier refuses an Inherited slot without a base, a slot bound to
    // another class's method, and a class listed with no slots.
    // spec: VM-GEN-011(1), VM-GEN-011(2), VM-GEN-011(3), RMOD-TEMPLATE-006(1), RMOD-TEMPLATE-006(2), RMOD-TEMPLATE-006(3), CMP-GENERICS-014(2)
    [Fact]
    public async Task GenericMethodsDispatchAcrossLibraries()
    {
        // CMP-HIL-007. Published generic and derived classes need a typed layout.
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Shapes", [], ("lib.ts", """
            export class Shape { pick<U>(a: U, b: U): U { return a; } }
            export class Circle extends Shape { override pick<U>(a: U, b: U): U { return b; } }
            export class Square extends Shape { }
            export function choose(s: Shape): number { return s.pick<number>(1, 2); }
            """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [library.Module],
            ("app.ts", """
            import { Shape, Circle, Square, choose } from "Shapes/lib.ts";
            console.log(choose(new Shape()), choose(new Circle()), choose(new Square()));
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var image = Assert.IsType<ModuleImage>(compilation.Image);
        var decoded = ModuleReader.Read(ModuleContentDigest.Serialize(image));
        ModuleClassDispatchTable Dispatch(string name) =>
            Assert.Single(decoded.DispatchTables, p => decoded.Types[p.Key] is ModuleTypeIdentity.Nominal n && n.Name == name).Value;
        var original = Assert.Single(Dispatch("Shape").VTable);
        Assert.Equal(original, Assert.Single(Dispatch("Square").VTable));
        Assert.NotEqual(original, Assert.Single(Dispatch("Circle").VTable));
        var choose = Assert.Single(decoded.Functions, f => f.Identity.Name == "choose");
        Assert.Equal(Caldril.Bytecode.IndirectCallDispatchKind.Virtual, Assert.Single(choose.Body.IndirectCalls).Kind);
        var run = await Toolchain.RunImageAsync(decoded, nameof(GenericMethodsDispatchAcrossLibraries), []);
        Assert.Equal((0, "1 2 1\n"), (run.ExitCode, run.StandardOutput));
    }

    [Fact]
    public async Task OpenValueComparedWithAbsenceKeepsZeroAndFalsePresent()
    {
        const string source = """
            function absent(): undefined { console.log("test"); return undefined; }
            function check<T>(x: T): void { console.log(x !== undefined, absent() === x); }
            check(0);
            check(false);
            check<string | undefined>(undefined);
            check<string | undefined>("");
            """;
        var run = await Toolchain.CompileAndRunAsync(source);
        Assert.Equal(0, run.ExitCode);
        Assert.Equal("test\ntrue false\ntest\ntrue false\ntest\nfalse true\ntest\ntrue false\n", run.StandardOutput.Replace("\r\n", "\n"));
    }
}
