using Caldril.Bytecode;
using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

public sealed class GenericBasesLoweringTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // class Node<T> and class Leaf<T> extends Node<T>: an inherited type-parameter field at a
    // number (its whole 64-bit cell), an override reached through the base's slot, an
    // inherited method called directly, `super` calls, and `instanceof` of the instantiation
    // the operand's type fixes, down the chain and up it, with narrowing.
    // spec: VM-GEN-010(2), VM-GEN-010(3), VM-GEN-010(5), VM-GEN-010(8)
    [Fact]
    public async Task ALeafOverANodeInheritsItsFieldsAndDispatchesThroughItsSlots()
    {
        var output = await RunAsync("""
            class Node<T> {
              value: T;
              count: number;
              constructor(value: T) { this.value = value; this.count = 0; }
              get(): T { this.count = this.count + 1; return this.value; }
              describe(): string { return "node"; }
              set(value: T): void { this.value = value; }
            }
            class Leaf<T> extends Node<T> {
              extra: number;
              constructor(value: T, extra: number) { super(value); this.extra = extra; }
              override describe(): string { return "leaf of " + super.describe(); }
              bump(): number { this.extra = this.extra + 1; return this.extra; }
            }
            function show(n: Node<number>): string { return n.describe() + " " + n.get(); }
            const a = new Node<number>(1.5);
            const b = new Leaf<number>(-0.25, 10);
            console.log(show(a));
            console.log(show(b));
            b.set(1e21);
            console.log(b.get());
            console.log(b.count);
            console.log(b.bump());
            const s = new Leaf<string>("text", 3);
            console.log(s.describe());
            console.log(s.get() + "!");
            console.log(b instanceof Node);
            console.log(a instanceof Leaf);
            const n: Node<number> = b;
            console.log(n instanceof Leaf);
            const m: Node<number> = a;
            console.log(m instanceof Leaf);
            """);
        Assert.Equal("node 1.5\nleaf of node -0.25\n1e+21\n2\n11\nleaf of node\ntext!\ntrue\nfalse\ntrue\nfalse\n", output);
    }

    // A chain over a closed base: `Holder<T> extends Shape`, `Pair<A, B> extends Holder<Box<A>>`
    // (a base constructed from the class's parameters) and `Tagged<T> extends Holder<number>`
    // (a closed instantiation). Overrides of a slot whose signature names a function type and
    // a constructed type are dispatched through the base at the receiver's arguments (the
    // evidence the RMOD verifier now substitutes to closed identities); a slot the closed base
    // declares is dispatched through it; a Pair<string, number> is passed as a
    // Holder<Box<string>>.
    // spec: VM-GEN-010(1), VM-GEN-010(4), VM-GEN-010(6)
    [Fact]
    public async Task OverridesInAChainOfConstructedBasesAreDispatchedAtTheBasesArguments()
    {
        var output = await RunAsync("""
            class Shape {
              kind: string;
              constructor(kind: string) { this.kind = kind; }
              area(): number { return 0; }
              name(): string { return "shape " + this.kind; }
            }
            class Box<T> {
              item: T;
              constructor(item: T) { this.item = item; }
            }
            class Holder<T> extends Shape {
              held: T;
              constructor(held: T) { super("holder"); this.held = held; }
              reader(): () => T { const h = this.held; return () => h; }
              boxed(): Box<T> { return new Box<T>(this.held); }
              override area(): number { return 1; }
            }
            class Pair<A, B> extends Holder<Box<A>> {
              second: B;
              constructor(first: A, second: B) { super(new Box<A>(first)); this.second = second; }
              override reader(): () => Box<A> { const s = this.held; return () => new Box<A>(s.item); }
              override area(): number { return 2; }
            }
            class Tagged<T> extends Holder<number> {
              tag: T;
              constructor(tag: T) { super(42); this.tag = tag; }
              override boxed(): Box<number> { return new Box<number>(this.held + 1); }
            }
            function readHeld(h: Holder<Box<string>>): string { return h.reader()().item; }
            function areaOf(s: Shape): number { return s.area(); }
            const p = new Pair<string, number>("first", 2);
            console.log(readHeld(p));
            console.log(p.second);
            console.log(areaOf(p));
            console.log(p.name());
            console.log(p.boxed().item.item);
            const t = new Tagged<boolean>(true);
            const h: Holder<number> = t;
            console.log(h.boxed().item);
            console.log(h.reader()());
            console.log(t.tag);
            console.log(t instanceof Holder);
            console.log(areaOf(t));
            console.log(t.name());
            const plain = new Holder<number>(7);
            console.log(plain.boxed().item + plain.reader()());
            """);
        Assert.Equal("first\n2\n2\nshape holder\nfirst\n43\n42\ntrue\ntrue\n1\nshape holder\n14\n", output);
    }

    // An inherited type-parameter field holding object references keeps them alive through
    // 6,000 allocations and the collections they cause (one every 2,048), and at a number
    // keeps all 64 bits of -0 (its sign shows in 1 / -0), NaN and a small value written through the base's
    // field.
    // spec: VM-GEN-010(3), VM-LAYOUT-004(4)
    [Fact]
    public async Task InheritedTypeParameterFieldsSurviveCollectionsAndKeepTheirBits()
    {
        var output = await RunAsync("""
            class Cell<T> {
              value: T;
              constructor(value: T) { this.value = value; }
              read(): T { return this.value; }
            }
            class Link<T> extends Cell<T> {
              label: string;
              constructor(value: T, label: string) { super(value); this.label = label; }
            }
            class Point { x: number; constructor(x: number) { this.x = x; } }
            const a = new Link<Point>(new Point(1), "a");
            const b = new Link<Cell<Point>>(new Cell<Point>(new Point(2)), "b");
            let total = 0;
            for (let i = 0; i < 3000; i++) {
              const garbage = new Link<Point>(new Point(i), "g");
              total = total + garbage.read().x;
            }
            console.log(a.read().x + b.read().read().x);
            console.log(a.label + b.label);
            console.log(total);
            const z = new Link<number>(-0, "z");
            console.log(1 / z.read());
            const q = new Link<number>(0 / 0, "q");
            console.log(q.read());
            q.value = 2.5e-300;
            console.log(q.read() * 1e300);
            """);
        Assert.Equal("3\nab\n4498500\n-Infinity\nNaN\n2.5\n", output);
    }

    // `Leaf<T> extends Node<T>` is a class type template whose base is `Node<T>` constructed
    // over the template's own parameter: the slot it inherits binds the base's implementation
    // (an Inherited recipe, at the base slot's signature), and its override a template of its
    // own. A call on a `Node<number>` of the overridden slot is dispatched (CALL_VIRT with
    // evidence); a call of the slot no class overrides is direct.
    // spec: VM-GEN-010(1), VM-GEN-010(5), CMP-GENERICS-011(2)
    [Fact]
    public async Task ALeafInheritsSlotsAcrossLibraries()
    {
        // CMP-HIL-007. Published generic and derived classes need a typed layout.
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level4, "Shapes", [], ("lib.ts", """
            export class Node<T> {
              value: T;
              constructor(value: T) { this.value = value; }
              get(): T { return this.value; }
              name(): string { return "node"; }
            }
            export class Other<T> extends Node<T> { override get(): T { return this.value; } }
            export class Leaf<T> extends Node<T> {
              constructor(value: T) { super(value); }
              override name(): string { return "leaf"; }
            }
            export function show(n: Node<number>): string { return n.name() + n.get(); }
            """));
        var compilation = await TypeScriptProjects.CompileAsync(TestLevel.Level4, "app", "app.ts", [library.Module],
            ("app.ts", """
            import { Leaf, Node, Other, show } from "Shapes/lib.ts";
            console.log(show(new Leaf(4)), show(new Node(7)), show(new Other(8)));
            """));
        Assert.True(compilation.Succeeded, TypeScriptProjects.Describe(compilation));
        var image = Assert.IsType<ModuleImage>(compilation.Image);
        var decoded = ModuleReader.Read(ModuleContentDigest.Serialize(image));
        var leaf = Assert.Single(decoded.DispatchTables, p => decoded.Types[p.Key] is ModuleTypeIdentity.Nominal { Name: "Leaf" });
        var parent = Assert.Single(decoded.DispatchTables, p => decoded.Types[p.Key] is ModuleTypeIdentity.Nominal { Name: "Node" });
        Assert.Equal(parent.Key, leaf.Value.BaseType);
        Assert.Equal(parent.Value.VTable[0], leaf.Value.VTable[0]);
        Assert.NotEqual(parent.Value.VTable[1], leaf.Value.VTable[1]);
        Assert.Equal(decoded.TypeLayouts[parent.Key].Fields.ToArray(), decoded.TypeLayouts[leaf.Key].Fields.ToArray());
        var run = await Toolchain.RunImageAsync(decoded, nameof(ALeafInheritsSlotsAcrossLibraries), []);
        Assert.Equal((0, "leaf4 node7 node8\n"), (run.ExitCode, run.StandardOutput));
        var show = Assert.Single(image.Functions, static function => function.Identity.Name == "show");
        Assert.Equal([1u, 0u], show.Body.IndirectCalls.Select(call => call.Slot));
        Assert.All(show.Body.IndirectCalls, call => Assert.Equal(IndirectCallDispatchKind.Virtual, call.Kind));
    }

    [Fact]
    public async Task InstanceofWrapAcceptsAnInstantiationWithAnIndependentArgument()
    {
        Assert.Equal("x\n", await RunAsync("""
            class Node<T> { constructor(public value: T) {} }
            class Wrap<T> extends Node<number> { constructor(public tag: T) { super(1); } }
            const n: Node<number> = new Wrap<string>("x");
            if (n instanceof Wrap) { console.log(n.tag); }
            """));
    }

    // The row GenericsLoweringTests pinned as refused before generic bases were built.
    [Fact]
    public async Task TheLeafOverANodeThatWasRefusedNowRuns()
    {
        var output = await RunAsync("class Node<T> { value: T; constructor(value: T) { this.value = value; } } class Leaf<T> extends Node<T> { constructor(value: T) { super(value); } } console.log(new Leaf<number>(1).value);");
        Assert.Equal("1\n", output);
    }

    // A generic class viewed as an interface at one instantiation lists it for all of them. A class
    // over another instantiation, or over one the interface cannot match (`U[]`), repeats the
    // entry from its base and is never viewed through it.
    // spec: VM-GEN-010(7), VM-GEN-010(9)
    [Fact]
    public async Task AClassOverAnotherInstantiationRepeatsItsBasesInterface()
    {
        var output = await RunAsync("""
            class B<T> { constructor(readonly s: T) {} m(x: T): T { return x; } }
            class G extends B<number> {}
            class H<U> extends B<U[]> {}
            class I extends H<number> {}
            class K extends B<string> { override m(x: string): string { return this.s + x; } }
            interface V { m(x: string): string }
            const vs: V[] = [new B<string>("q"), new K("k")];
            console.log(vs[0].m("a"), vs[1].m("a"), new G(1).m(2), new H<string>(["h"]).m([]).length, new I([1]).m([2, 3]).length);
            """);
        Assert.Equal("a ka 2 0 2\n", output);
    }

    // The same across projects: the importer's class repeats the library's entry, and a view the
    // library makes calls the importer's override.
    // spec: VM-GEN-010(7), VM-GEN-010(9)
    [Fact]
    public async Task AnImportersClassRepeatsTheInterfaceOfALibrarysGenericBase()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Views", [], ("lib.ts", """
            export class B<T> {
              constructor(readonly s: T) {}
              m(x: T): T { return x; }
              name(): string { return "B"; }
              get n(): T { return this.s; }
            }
            interface V { m(x: string): string; name(): string; get n(): string }
            export function show(b: B<string>): string { const vs: V[] = [b]; return vs[0].m("z") + vs[0].name() + vs[0].n; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { B, show } from "Views/lib.ts";
            class G extends B<number> {}
            class K extends B<string> {
              override m(x: string): string { return "K" + x; }
              override name(): string { return "K"; }
              override get n(): string { return "!"; }
            }
            class J extends K {}
            class H<U> extends B<U> { override m(x: U): U { return this.s; } }
            console.log(show(new B<string>("b")), show(new K("k")), show(new J("j")), show(new H<string>("h")), new G(1).m(2));
            """)]);
        Assert.Equal("zBb KzK! KzK! hBh 2\n", run.StandardOutput);
    }
}
