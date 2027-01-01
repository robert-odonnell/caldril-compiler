using Caldril.Modules;

namespace Caldril.TypeScript.Frontend.Tests;

// Generics from TypeScript source (engineering/typescript-evolution/phase-3/
// 17-lowering-generics.html): generic functions, generic classes, methods with type parameters of
// their own, constraints, and closures and cells inside generic code, lowered to the backend's VM
// templates (09-generics.md). Expected output follows Caldril's TypeScript profile.
public sealed class GenericsLoweringTests
{
    [Fact]
    public async Task LinkedGenericDictionaryKeepsNamedMember()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("lib.ts", """
            export interface Named<T> { [key: string]: T; first: T }
            export function get<T>(n: Named<T>, k: string): T | undefined { return n[k]; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { get, type Named } from "Parts/lib.ts";
            const n: Named<number> = { first: 1, other: 2 };
            console.log(get(n, "other"), n.first + 1);
            """)]);
        Assert.Equal("2 2\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    [Fact]
    public async Task LinkedGenericOverrideKeepsInput()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Parts", [], ("lib.ts", """
            export class Table<K> { put<V>(entry: { key: K }, value: V): string { return "base"; } }
            export class Numbers extends Table<number> {
                override put<V>(entry: { key: number }, value: V): string { return "number " + (entry.key + 1); }
            }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { Table, Numbers } from "Parts/lib.ts";
            const t: Table<number> = new Numbers();
            console.log(t.put({ key: 4 }, "x"), new Table<string>().put({ key: "k" }, 1));
            """)]);
        Assert.Equal("number 5 base\n", run.StandardOutput.ReplaceLineEndings("\n"));
    }

    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.CompileAndRunAsync(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    // identity<T> at a number, a string, a class instance, a function value and a
    // boolean, with the arguments written or inferred.
    [Fact]
    public async Task IdentityKeepsNumbersStringsInstancesAndFunctionValues()
    {
        var output = await RunAsync("""
            function identity<T>(value: T): T { return value; }
            class Point { x: number; constructor(x: number) { this.x = x; } }
            console.log(identity(1.5));
            console.log(identity("text"));
            const p = new Point(3);
            console.log(identity(p).x);
            console.log(identity(p) === p);
            console.log(identity<number>(0.1 + 0.2));
            const inc = (x: number): number => x + 1;
            console.log(identity<(x: number) => number>(inc)(41));
            console.log(identity<boolean>(true));
            console.log(identity(identity(7)));
            """);
        Assert.Equal("1.5\ntext\n3\ntrue\n0.30000000000000004\n42\ntrue\n7\n", output);
    }

    // Box<T>'s field typed by T beside a number field, at a number, a string and a
    // Box<number>; `new` with the argument written and inferred.
    [Fact]
    public async Task AGenericClassHoldsNumbersStringsAndBoxes()
    {
        var output = await RunAsync("""
            class Box<T> {
              value: T;
              count: number;
              constructor(value: T) { this.value = value; this.count = 0; }
              get(): T { this.count = this.count + 1; return this.value; }
              set(value: T): void { this.value = value; }
            }
            const n = new Box<number>(2.5);
            console.log(n.get());
            n.set(n.get() * 4);
            console.log(n.get());
            console.log(n.count);
            const s = new Box("a");
            s.set(s.get() + "b");
            console.log(s.get());
            const b = new Box<Box<number>>(n);
            console.log(b.get().get());
            console.log(b.value.count);
            n.value = 1e21;
            console.log(b.get().value);
            n.count += 10;
            console.log(n.count);
            """);
        Assert.Equal("2.5\n10\n3\nab\n10\n4\n1e+21\n14\n", output);
    }

    // `===` on two values of one type parameter: IEEE equality for numbers (0 / 0 is
    // NaN: the profile's library declares no NaN yet), content for strings, identity
    // for instances; and a generic function calling itself at its own parameter.
    [Fact]
    public async Task EqualityOnATypeParametersValuesIsTheArgumentsOwn()
    {
        var output = await RunAsync("""
            function same<T>(a: T, b: T): boolean { return a === b; }
            class Point { x: number; constructor(x: number) { this.x = x; } }
            console.log(same(0.3, 0.1 + 0.2));
            console.log(same(0 / 0, 0 / 0));
            console.log(same(-0, 0));
            console.log(same("ab", "a" + "b"));
            const pt = new Point(1);
            console.log(same(pt, pt));
            console.log(same(pt, new Point(1)));
            function countdown<T>(n: number, value: T): T { return n === 0 ? value : countdown(n - 1, value); }
            console.log(countdown(100, "done"));
            """);
        Assert.Equal("false\nfalse\ntrue\ntrue\ntrue\nfalse\ndone\n", output);
    }

    // A generic class over a closed base: inherited and overridden slots, a generic
    // instance where its base is expected, constraints, `instanceof` of a closed base
    // on a type parameter's value, and `instanceof` of the generic class where the
    // operand's type fixes the instantiation.
    [Fact]
    public async Task AGenericClassDerivesFromAClosedBaseAndDispatchesThroughIt()
    {
        var output = await RunAsync("""
            class Shape {
              kind: string;
              constructor(kind: string) { this.kind = kind; }
              area(): number { return 0; }
              name(): string { return "shape " + this.kind; }
            }
            class Tagged<T> extends Shape {
              tag: T;
              size: number;
              constructor(tag: T, size: number) { super("tagged"); this.tag = tag; this.size = size; }
              override area(): number { return this.size * this.size; }
              label(): T { return this.tag; }
            }
            class Plain extends Shape {
              constructor() { super("plain"); }
              override area(): number { return 1; }
            }
            function total(a: Shape, b: Shape): number { return a.area() + b.area(); }
            const t = new Tagged<string>("red", 3);
            console.log(total(t, new Plain()));
            console.log(t.name());
            console.log(t.label());
            console.log(t.area());
            const u: Shape = new Tagged<number>(7, 2);
            console.log(u.area());
            console.log(u.name());
            console.log(u instanceof Shape);
            function areaOf<T extends Shape>(shape: T): number { return shape.area(); }
            function plusOne<T extends number>(x: T): number { return x + 1; }
            console.log(areaOf(t));
            console.log(plusOne(41));
            function isShape<T>(x: T): boolean { return x instanceof Shape; }
            console.log(isShape(1.5));
            console.log(isShape(u));
            console.log(isShape("s"));
            console.log(isShape(t));
            console.log(t instanceof Tagged);
            """);
        Assert.Equal("10\nshape tagged\nred\n9\n4\nshape tagged\ntrue\n9\n42\nfalse\ntrue\nfalse\ntrue\ntrue\n", output);
    }

    // Closures made inside generic functions: their bodies are templates over the
    // function's parameters, and a shared binding of type T lives in a generic cell.
    [Fact]
    public async Task ClosuresInsideGenericFunctionsCaptureValuesAndCells()
    {
        var output = await RunAsync("""
            function constant<T>(value: T): () => T { return () => value; }
            function twice<T>(f: (x: T) => T): (x: T) => T { return (x: T) => f(f(x)); }
            function alternate<T>(first: T, second: T): () => T {
              let current = first;
              return () => { const old = current; current = second; second = old; return old; };
            }
            const c = constant<number>(2.5);
            console.log(c());
            const s = constant("s");
            console.log(s());
            const add = twice<number>((x: number) => x + 3);
            console.log(add(1));
            const shout = twice<string>((x: string) => x + "!");
            console.log(shout("hi"));
            const flip = alternate<string>("a", "b");
            console.log(flip());
            console.log(flip());
            console.log(flip());
            const nums = alternate<number>(0.5, -1);
            console.log(nums());
            console.log(nums());
            """);
        Assert.Equal("2.5\ns\n7\nhi!!\na\nb\na\n0.5\n-1\n", output);
    }

    // map<U> and later<U> on Box<T> (a template over [T, U], and a closure over both),
    // and pick<T> on a closed class.
    [Fact]
    public async Task MethodsWithTypeParametersOfTheirOwnRunOnGenericAndClosedClasses()
    {
        var output = await RunAsync("""
            class Box<T> {
              value: T;
              constructor(value: T) { this.value = value; }
              get(): T { return this.value; }
              map<U>(f: (x: T) => U): Box<U> { return new Box<U>(f(this.value)); }
              later<U>(f: (x: T) => U): () => U { return () => f(this.get()); }
            }
            function unwrap<T>(box: Box<T>): T { return box.get(); }
            const b = new Box<number>(4);
            const s = b.map<string>((x: number) => "n=" + x);
            console.log(unwrap<string>(s));
            console.log(unwrap(b.map((x: number) => x / 2)));
            const l = s.later<string>((x: string) => x + "!");
            b.value = 5;
            console.log(l());
            console.log(b.later((x: number) => x > 4)());
            const nested = b.map((x: number) => new Box<number>(x * 10));
            console.log(unwrap(unwrap(nested)));
            class Picker {
              first: boolean;
              constructor(first: boolean) { this.first = first; }
              pick<T>(a: T, b: T): T { return this.first ? a : b; }
            }
            const picker = new Picker(true);
            console.log(picker.pick<number>(1, 2));
            console.log(picker.pick("x", "y"));
            console.log(new Picker(false).pick(b, new Box<number>(7)).get());
            """);
        Assert.Equal("n=4\n2\nn=4!\ntrue\n50\n1\nx\n7\n", output);
    }

    // Generic cells: a loop's per-iteration binding of type T, a parameter of type T
    // shared with a closure, a closure capturing a closure, and 2,000 instantiations.
    [Fact]
    public async Task GenericCellsAreSharedPerIterationAndSurviveCollections()
    {
        var output = await RunAsync("""
            function collect<T>(a: T, b: T, c: T): () => T {
              let picked: () => T = () => a;
              for (let i = 0; i < 3; i++) {
                let value = i === 0 ? a : i === 1 ? b : c;
                if (i === 1) { picked = () => value; }
                value = c;
              }
              return picked;
            }
            console.log(collect("x", "y", "z")());
            function counters<T>(start: T, step: (x: T) => T): () => T {
              let current = start;
              const next = (): T => { current = step(current); return current; };
              return next;
            }
            const tick = counters(1, (x: number) => x * 2);
            console.log(tick());
            console.log(tick());
            console.log(tick());
            const word = counters("a", (x: string) => x + "b");
            word();
            console.log(word());
            function loops<T>(x: T): T {
              let fs: () => T = () => x;
              for (let i = 0; i < 2; i++) {
                const keep = fs;
                fs = () => keep();
              }
              return fs();
            }
            console.log(loops(true));
            for (let i = 0; i < 2000; i++) { counters(i, (x: number) => x + 1)(); }
            console.log("gc ok");
            """);
        Assert.Equal("z\n2\n4\n8\nabb\ntrue\ngc ok\n", output);
    }

    // Closures in a generic class's methods: `this` captured by value at the closure's
    // view of the class's parameter, nested closures, and a closed cell beside them.
    [Fact]
    public async Task ClosuresInAGenericClassesMethodsCaptureThisAndCells()
    {
        var output = await RunAsync("""
            class Holder<T> {
              value: T;
              log: string = "";
              constructor(value: T) { this.value = value; }
              reader(): () => T { return () => this.value; }
              setter(): (v: T) => void { return (v: T) => { this.value = v; }; }
              around<U>(f: (x: T) => U): () => () => U {
                let calls = 0;
                return () => () => { calls += 1; this.log = this.log + "c" + calls; return f(this.value); };
              }
            }
            const h = new Holder<number>(1);
            const r = h.reader();
            h.setter()(42);
            console.log(r());
            const twice = h.around((x: number) => x * 2);
            const inner = twice();
            console.log(inner());
            h.value = 5;
            console.log(inner());
            console.log(h.log);
            const hs = new Holder("s");
            console.log(hs.around((x: string) => x === "")()());
            """);
        Assert.Equal("42\n84\n10\nc1c2\nfalse\n", output);
    }

    // A constrained type parameter's value at its constraint: members of a class
    // constraint, arithmetic, comparison and negation of `T extends number` (through a
    // parameter constrained by another), and a constraint that is a generic instance.
    [Fact]
    public async Task AValueOfAConstrainedTypeParameterIsUsedAtItsConstraint()
    {
        var output = await RunAsync("""
            class Shape {
              kind: string;
              constructor(kind: string) { this.kind = kind; }
              area(): number { return 1; }
            }
            class Square extends Shape {
              side: number;
              constructor(side: number) { super("square"); this.side = side; }
              override area(): number { return this.side * this.side; }
            }
            function describe<T extends Shape>(shape: T): string { shape.kind = shape.kind + "!"; return shape.kind + " " + shape.area(); }
            console.log(describe(new Square(3)));
            console.log(describe(new Shape("blob")));
            function scale<T extends number>(x: T, by: T): number { return -x * by + (x < by ? 1 : 0); }
            console.log(scale(2, 3));
            function bigger<T extends number, U extends T>(a: T, b: U): boolean { return a > b; }
            console.log(bigger<number, number>(5, 4));
            function eq<T extends number>(a: T, b: number): boolean { return a === b && b === a; }
            console.log(eq(1, 1));
            class Box<T> { value: T; constructor(value: T) { this.value = value; } get(): T { return this.value; } }
            function firstOf<T extends Box<number>>(b: T): number { return b.get() + b.value; }
            console.log(firstOf(new Box(20)));
            function show<T extends number>(x: T): void { console.log(x); }
            show(0.5);
            """);
        Assert.Equal("square! 9\nblob! 1\n-5\ntrue\ntrue\n40\n0.5\n", output);
    }

    // Type arguments the checker infers: from arguments and closures, through a default,
    // and a generic class's function field and field initializer.
    [Fact]
    public async Task TypeArgumentsComeFromTheChecker()
    {
        var output = await RunAsync("""
            class Box<T> {
              value: T;
              constructor(value: T) { this.value = value; }
              get(): T { return this.value; }
            }
            function map<T, U>(b: Box<T>, f: (x: T) => U): Box<U> { return new Box(f(b.get())); }
            function swap<A, B>(a: A, b: B, f: (b: B, a: A) => string): string { return f(b, a); }
            const b = map(new Box(3), (x: number) => "v" + x);
            console.log(b.get());
            console.log(map(b, (s: string) => s + s).value);
            console.log(swap(1, "one", (s: string, n: number) => s + "=" + n));
            function pair<T = number>(x: T): Box<T> { return new Box(x); }
            console.log(pair(9).get());
            console.log(new Box(new Box(1)) === new Box(new Box(1)));
            const same = new Box(1);
            console.log(same === same);
            function isBox<T>(x: Box<T>): boolean { return x instanceof Box; }
            console.log(isBox(same));
            class Fn<T> {
              f: (x: T) => T;
              constructor(f: (x: T) => T) { this.f = f; }
              apply(x: T): T { return this.f(x); }
            }
            const fn = new Fn((x: number) => x + 1);
            console.log(fn.f(1));
            console.log(fn.apply(2));
            class Counter<T> {
              items: T;
              total: number = 0;
              step: () => number = () => this.total + 1;
              constructor(items: T) { this.items = items; }
              bump(): number { this.total = this.step(); return this.total; }
            }
            const c = new Counter("x");
            c.bump();
            console.log(c.bump());
            """);
        Assert.Equal("v3\nv3v3\none=1\n9\nfalse\ntrue\ntrue\n2\n3\n2\n", output);
    }

    // Two type parameters permuted (Pair<B, A>, finite), closed closures over constructed
    // types, a generic cell in a for loop's head, generic methods of a closed class
    // called on `this`, and generic calls from inside closures.
    [Fact]
    public async Task PermutedArgumentsAndClosedCodeOverConstructedTypes()
    {
        var output = await RunAsync("""
            class Pair<A, B> {
              first: A;
              second: B;
              constructor(first: A, second: B) { this.first = first; this.second = second; }
              swap(): Pair<B, A> { return new Pair(this.second, this.first); }
              same(other: Pair<A, B>): boolean { return this.first === other.first && this.second === other.second; }
              withFirst<C>(c: C): Pair<C, B> { return new Pair(c, this.second); }
            }
            const p = new Pair(1, "one");
            const q = p.swap();
            console.log(q.first + "/" + q.second);
            console.log(q.swap().same(p));
            console.log(p.same(new Pair(1, "two")));
            console.log(p.withFirst(true).swap().second);
            const b = new Pair(new Pair(1, 2), 3);
            const read = (): number => b.first.second + b.second;
            console.log(read());
            b.first.second = 10;
            console.log(read());
            let last: Pair<number, string> = p;
            const remember = (x: Pair<number, string>): void => { last = x; };
            remember(new Pair(7, "seven"));
            console.log(last.second);
            function steps<T>(x: T, y: T): boolean {
              let fs: () => T = () => x;
              for (let i = 0, v = x; i < 3; i++) {
                const keep = (): T => v;
                if (i === 1) { fs = keep; }
                v = y;
              }
              return fs() === x;
            }
            console.log(steps(1, 2));
            console.log(steps("a", "a"));
            class Util {
              tag: string = "u";
              wrap<T>(x: T): Pair<string, T> { return new Pair(this.tag, x); }
              twice(): string { return this.wrap(this.wrap(2)).second.first; }
            }
            console.log(new Util().twice());
            function outer<T>(x: T): () => () => Pair<T, T> { return () => () => new Pair(x, x); }
            console.log(outer(5)()().second);
            function apply<T>(f: (x: T) => T, x: T): T { return f(x); }
            function viaClosure<T>(x: T): T { const g = (y: T): T => apply((z: T) => z, y); return g(x); }
            console.log(viaClosure("closure"));
            """);
        Assert.Equal("one/1\ntrue\nfalse\ntrue\n5\n13\nseven\nfalse\ntrue\nu\n5\nclosure\n", output);
    }

    // A closed base's method with type parameters of its own, inherited and called through
    // `super`, and compound assignments to a field of a constrained type parameter's value.
    [Fact]
    public async Task InheritedGenericMethodsAndSuperCallsUseTheTemplate()
    {
        var output = await RunAsync("""
            class Shape { size: number = 1; grow(): void { this.size += 1; } }
            class A { tag: string = "a"; pick<T>(a: T, b: T): T { return this.tag === "a" ? a : b; } }
            class B extends A { }
            console.log(new B().pick(1, 2));
            console.log(new B().pick<string>("x", "y"));
            function bump<T extends Shape>(s: T): number { s.size += 2; s.size++; s.grow(); return s.size; }
            console.log(bump(new Shape()));
            class C extends A { both(): string { return this.pick("p", "q") + super.pick<string>("r", "s"); } }
            console.log(new C().both());
            """);
        Assert.Equal("1\nx\n5\npr\n", output);
    }

    [Theory]
    [InlineData("class Shape { area(): number { return 0; } } class Tagged<T> extends Shape { tag: T; constructor(tag: T) { super(); this.tag = tag; } } const u: Shape = new Tagged<number>(7); if (u instanceof Tagged) { console.log(u.tag); }", "7")]
    [InlineData("class Box<T> { value: T; constructor(value: T) { this.value = value; } } function nest<T>(n: number, value: T): number { if (n > 0) { return nest<Box<T>>(n - 1, new Box<T>(value)); } return n; } console.log(nest(3, 1));", "0")]
    [InlineData("class Box<T> { value: T; constructor(value: T) { this.value = value; } } function f<T>(n: number, x: T): number { return n > 0 ? g<Box<T>>(n - 1, new Box<T>(x)) : n; } function g<U>(n: number, x: U): number { return f<U>(n, x); } console.log(f(2, \"a\"));", "0")]
    [InlineData("class Box<T> { value: T; constructor(value: T) { this.value = value; } wrap(): Box<Box<T>> { return new Box<Box<T>>(this); } again(n: number): number { return n > 0 ? this.wrap().again(n - 1) : n; } } console.log(new Box(1).again(3));", "0")]
    public async Task GenericMembersAndPolymorphicRecursionRunAtTheirArguments(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    // TypeScript's own errors in generic code keep TypeScript's codes: the arguments are
    // checked against the instantiated signature, and an override TypeScript rejects is its
    // error, not a refusal.
    [Theory]
    [InlineData("function identity<T>(value: T): T { return value; } console.log(identity<number>(\"x\"));",
        "TS2345: Argument of type 'string' is not assignable to parameter of type 'number'.")]
    [InlineData("class Box<T> { value: T; constructor(value: T) { this.value = value; } } console.log(new Box<number>(\"x\").value);",
        "TS2345: Argument of type 'string' is not assignable to parameter of type 'number'.")]
    [InlineData("class A { m<T>(x: T): T { return x; } } class B extends A { override m(x: number): number { return x; } } console.log(new B().m(1));",
        "TS2416: Property 'm' in type 'B' is not assignable to the same property in base type 'A'.")]
    [InlineData("function inc(x: number): number { return x + 1; } console.log(inc<number>(1));", "TS2558: Expected 0 type arguments, but got 1.")]
    public async Task TypeErrorsInGenericCodeAreTypeScripts(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    // An object literal over a type parameter is read outside the generic code at the type arguments it was made at.
    [Theory]
    [InlineData("a function without a declared result", """
        function get<T>(v: T) { return { v, n: 1 }; }
        console.log(get(4).v + 1, get("ab").v.length, get(4).n);
        """, "5 2 1")]
    [InlineData("a method of a generic class", """
        class Stack<T> {
            private items: T[] = [];
            push(x: T) { this.items.push(x); }
            peek() { return { item: this.items[this.items.length - 1], size: this.items.length }; }
            pair<U>(u: U) { return { item: this.items[0], u }; }
        }
        const s = new Stack<number>();
        s.push(3);
        const p = s.pair("x");
        console.log(s.peek().item + s.peek().size, p.item + 1, p.u.length);
        """, "4 4 1")]
    [InlineData("a member's method and closure", """
        function box<T>(v: T) { return { get() { return v; }, set(x: T) { v = x; }, read: () => v }; }
        const b = box(4);
        b.set(6);
        console.log(b.get() + 1, b.read() + 2);
        """, "7 8")]
    [InlineData("arrays, nesting and a spread", """
        function count<T>(xs: T[]) {
            const m = new Map<T, number>();
            for (const x of xs) m.set(x, (m.get(x) ?? 0) + 1);
            return [...m].map(([k, n]) => ({ k, n }));
        }
        function deep<T>(a: T) { return { inner: { a }, list: [a, a] }; }
        console.log(count(["a", "b", "a"]).map(e => e.k + e.n).join(), deep(1).inner.a + deep(2).list[1], { ...deep(1).inner, z: 1 }.a);
        """, "a2,b1 3 1")]
    [InlineData("a write through the closed type", """
        interface Wrapped<T> { v: T }
        function named<T>(v: T): Wrapped<T> { return { v }; }
        function get<T>(v: T) { return { v }; }
        const closed: { v: number } = named(4);
        closed.v = 7;
        let o = get(1);
        o.v += 1;
        const both = [o, { v: 9 }, closed];
        o = { v: 5 };
        console.log(both.map(x => x.v).join(), o.v);
        """, "2,9,7 5")]
    [InlineData("a constrained parameter and a union result", """
        function size<T extends string>(v: T) { return { v }; }
        function result<T>(v: T, ok: boolean) { return ok ? { ok: true as const, v } : { ok: false as const, error: "bad" }; }
        const r = result(4, true);
        console.log(size("ab").v.length, r.ok ? r.v + 1 : r.error);
        """, "2 5")]
    [InlineData("an awaited result", """
        async function get<T>(v: T) { return { v }; }
        console.log((await get(4)).v + 1);
        """, "5")]
    public async Task AnInferredObjectOverATypeParameterIsReadAtItsArguments(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, nameof(AnInferredObjectOverATypeParameterIsReadAtItsArguments));
        Assert.True(run.StandardError == "", $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // The promise is the one the generic function made; what it carries is read at the call's type arguments.
    [Theory]
    [InlineData("stored", "async function get<T>(v: T) { return { v }; } const p = get(4); console.log((await p).v + 1);", "5")]
    [InlineData("then", "async function get<T>(v: T) { return { v }; } console.log(await get(4).then(o => o.v + 1));", "5")]
    [InlineData("all", "async function get<T>(v: T) { return { v }; } const xs = await Promise.all([get(4), get(5)]); console.log(xs.map(x => x.v).join());", "4,5")]
    [InlineData("all of a mapped array", "async function get<T>(v: T) { return { v }; } const ps = [1, 2, 3].map(n => get(n)); console.log((await Promise.all(ps)).map(x => x.v).join());", "1,2,3")]
    [InlineData("all of two types", "async function get<T>(v: T) { return { v }; } const [a, b] = await Promise.all([get(4), get(\"xyz\")]); console.log(a.v + 1, b.v.length);", "5 3")]
    [InlineData("race", "async function get<T>(v: T) { return { v }; } console.log((await Promise.race([get(4), get(5)])).v);", "4")]
    [InlineData("any", "async function get<T>(v: T) { return { v }; } console.log((await Promise.any([get(4)])).v);", "4")]
    [InlineData("catch and finally", "async function get<T>(v: T) { return { v }; } console.log((await get(4).catch(() => ({ v: 1 })).finally(() => {})).v);", "4")]
    [InlineData("a place of the closed type", "async function get<T>(v: T) { return { v }; } const m = new Map<string, Promise<{ v: number }>>(); m.set(\"a\", get(4)); console.log((await m.get(\"a\")!).v + 1);", "5")]
    [InlineData("the same promise and object", "async function get<T>(v: T) { return { v }; } const p = get(4); const q: Promise<{ v: number }> = p; const o = await p; o.v = 9; console.log(p === q, o === await q, (await q).v);", "true true 9")]
    [InlineData("a declared interface", "interface W<T> { v: T } async function get<T>(v: T): Promise<W<T>> { return { v }; } const p: Promise<{ v: number }> = get(4); console.log((await p).v + 1);", "5")]
    [InlineData("not an async function", "function get<T>(v: T) { return Promise.resolve({ v }); } const p = get(4); console.log((await p).v + 1);", "5")]
    [InlineData("a field of a generic class", "class Box<T> { p: Promise<{ v: T }>; constructor(v: T) { this.p = Promise.resolve({ v }); } } const b = new Box(4); void b.p.then(o => console.log(o.v + 1));", "5")]
    [InlineData("a generic caller", "async function get<T>(v: T) { return { v }; } async function twice<U>(u: U) { const p = get(u); return (await p).v; } console.log(await twice(\"s\"), await twice(4));", "s 4")]
    [InlineData("into generic code", "async function un<T>(p: Promise<{ v: T }>) { return (await p).v; } class B { v = 7; } async function mk(): Promise<{ v: number }> { return new B(); } console.log((await un(mk())) + 1, await un(Promise.resolve({ v: \"q\" })));", "8 q")]
    [InlineData("into an optional generic parameter", "async function un<T>(d: T, p?: Promise<{ v: T }>) { return p === undefined ? d : (await p).v; } console.log(await un(1, Promise.resolve({ v: 3 })), await un(2));", "3 2")]
    [InlineData("two classes at two types", "async function pass<T>(o: { v: T }) { return o; } class B { v = 4; } class C { v = \"pq\"; } const a = pass(new B()), c = pass(new C()); console.log((await a).v + 1, (await c).v.length);", "5 2")]
    [InlineData("a nested object", "async function get<T>(v: T) { return { a: { v } }; } const p = get(4); const o = await p; o.a = { v: 9 }; console.log((await p).a.v, (await get(5)).a.v);", "9 5")]
    [InlineData("a recursive interface", "interface N<T> { v: T; next: N<T> | null } async function mk<T>(v: T): Promise<N<T>> { return { v, next: null }; } const p = mk(4); const n = await p; n.next = { v: 5, next: null }; console.log(n.v, n.next.v);", "4 5")]
    public async Task APromiseOfAnObjectOverATypeParameterIsHeldAtItsArguments(string what, string source, string expected)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, nameof(APromiseOfAnObjectOverATypeParameterIsHeldAtItsArguments));
        Assert.True(run.StandardError == "", $"{what}: {run.StandardError}");
        Assert.Equal(expected + "\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task APromiseOfAnObjectOverATypeParameterCrossesProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Loads", [], ("loads.ts", """
            export async function get<T>(v: T) { return { v, n: 1 }; }
            export async function read<T>(p: Promise<{ v: T; n: number }>) { return (await p).v; }
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { get, read } from "Loads/loads.ts";
            const p = get(4);
            const [a, b] = await Promise.all([get(5), get("abc")]);
            console.log((await p).v + 1, a.v, b.v.length, await get(6).then(o => o.v), await read(p));
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("5 5 3 6 4\n", run.StandardOutput);
    }

    [Fact]
    public async Task AnInferredObjectOverATypeParameterCrossesProjects()
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Store", [], ("store.ts", """
            export function get<T>(v: T) { return { v, n: 1 }; }
            export class Stack<T> { private items: T[] = []; push(x: T): void { this.items.push(x); } peek() { return { item: this.items[0] }; } }
            export const made = get(8);
            """));
        var run = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library], [("app.ts", """
            import { get, Stack, made } from "Store/store.ts";
            const s = new Stack<string>();
            s.push("abc");
            console.log(get(4).v + 1, s.peek().item.length, made.v + 1);
            """)]);
        Assert.Equal("", run.StandardError);
        Assert.Equal("5 3 9\n", run.StandardOutput);
    }
}
