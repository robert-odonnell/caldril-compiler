using Caldril.Core;
using Caldril.Diagnostics;
using Caldril.TypeScript.Frontend.Ast;
using Caldril.TypeScript.Frontend.Projects;

namespace Caldril.TypeScript.Frontend.Tests;

// Unions, absence and narrowing from TypeScript source
// (engineering/typescript-evolution/phase-3/16-lowering-unions-and-narrowing.html): `T | null`
// and `T | undefined`, optional parameters and fields, defaults, `??`, `?.`, `!`, `as`,
// unions of primitives and of classes, literal unions, narrowing by `typeof`, `instanceof`,
// equality and a discriminant, `if (o)` on a nullable object, and `===` across
// representations. The profile defines these results.
// - null and undefined are two values, and `typeof null` is "object";
// - a failed `as` or `!` traps.
public sealed class UnionsAndNarrowingTests
{
    private static async Task<string> RunAsync(string source)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    // A read takes one member of a union out, though the member is of that union's type itself;
    // a join lets a union in, each of its members as the interface.
    [Fact]
    public async Task AUnionIsReadByItsMembersAndEntersAJoinByThem()
    {
        Assert.Equal(Lines("(1+(2*3))", "two", "none"), await RunAsync("""
            type Expr = { kind: "num"; value: number; name: string } | { kind: "add"; left: Expr; right: Expr; name: string } |
                { kind: "mul"; left: Expr; right: Expr; name: string };
            interface Named { name: string; }
            const num = (value: number, name: string): Expr => ({ kind: "num", value, name });
            const text = (e: Expr): string => e.kind === "num" ? String(e.value) : `(${text(e.left)}${e.kind === "add" ? "+" : "*"}${text(e.right)})`;
            const label = (e: Expr | undefined, other: Named): string => { const named: Named = e ?? other; return named.name; };
            const product: Expr = { kind: "mul", left: num(2, "two"), right: num(3, "three"), name: "product" };
            console.log(text({ kind: "add", left: num(1, "one"), right: product, name: "sum" }));
            console.log(label(product.kind === "mul" ? product.left : undefined, { name: "none" }));
            console.log(label(undefined, { name: "none" }));
            """));
    }

    [Fact]
    public async Task NullableValuesFlowThroughParametersReturnsAndFields()
    {
        var output = await RunAsync("""
            class Holder {
              value: number | null;
              name: string | undefined;
              next: Holder | null;
              constructor(value: number | null, name: string | undefined, next: Holder | null) {
                this.value = value;
                this.name = name;
                this.next = next;
              }
            }
            function same(n: number | null): number | null { return n; }
            function sameText(s: string | undefined): string | undefined { return s; }
            function show(n: number | null): string { return n === null ? "absent" : "" + n; }
            console.log(show(same(1.5)));
            console.log(show(same(null)));
            console.log(sameText("hi") ?? "absent");
            console.log(sameText(undefined) ?? "absent");
            const inner = new Holder(2.25, "inner", null);
            const outer = new Holder(null, undefined, inner);
            console.log(show(outer.next!.value));
            console.log(outer.value === null);
            console.log(outer.value == null);
            console.log(outer.name === undefined);
            console.log(inner.next === null);
            console.log(inner.name !== undefined);
            outer.value = 7;
            console.log(show(outer.value));
            outer.next = null;
            console.log(outer.next === null);
            """);
        Assert.Equal(Lines("1.5", "absent", "hi", "absent", "2.25", "true", "true", "true", "true", "true", "7", "true"), output);
    }

    [Fact]
    public async Task OptionalParametersAreAbsentAndDefaultsApplyWhenTheArgumentIs()
    {
        var output = await RunAsync("""
            function greet(name: string, greeting?: string): string {
              return (greeting ?? "Hello") + ", " + name;
            }
            console.log(greet("Ada"));
            console.log(greet("Ada", "Hi"));
            console.log(greet("Ada", undefined));
            function scale(x: number, factor: number = 2, offset = 0.5): number { return x * factor + offset; }
            console.log(scale(3));
            console.log(scale(3, 10));
            console.log(scale(3, 10, 1));
            console.log(scale(3, undefined, 1));
            class Counter {
              count: number;
              constructor(start: number = 10) { this.count = start; }
              bump(by = 1): number { this.count += by; return this.count; }
            }
            const k = new Counter();
            console.log(k.bump());
            console.log(k.bump(5));
            console.log(new Counter(1).count);
            function fresh(): Counter { return new Counter(100); }
            function take(c: Counter = fresh()): number { return c.bump(); }
            console.log(take());
            console.log(take());
            console.log(take(k));
            function span(from: number, to: number = from + 10): number { return to - from; }
            console.log(span(5));
            console.log(span(5, 6));
            """);
        // A default is evaluated at each call that omits the argument, and may use the
        // parameters before it.
        Assert.Equal(Lines("Hello, Ada", "Hi, Ada", "Hello, Ada", "6.5", "30.5", "31", "7", "11", "16", "1", "101", "101", "17", "10", "1"), output);
    }

    // A default applies to a missing argument and to undefined.
    [Fact]
    public async Task ADefaultAppliesToUndefined()
    {
        var output = await RunAsync("""
            function d(x: number | undefined = 5): number { return x ?? -1; }
            console.log(d());
            console.log(d(undefined));
            console.log(d(2));
            """);
        Assert.Equal(Lines("5", "5", "2"), output);
    }

    // A default may be a closure, may be captured, and an implicit constructor passes the
    // absent argument on to its base's default.
    [Fact]
    public async Task DefaultsAreOrdinaryExpressionsOfTheCallee()
    {
        var output = await RunAsync("""
            function apply(g: () => number = () => 5, times: number = 2): number { return g() * times; }
            console.log(apply());
            console.log(apply(() => 1));
            function capture(base: number, add: number = base * 2): () => number { return () => base + add; }
            console.log(capture(1)());
            console.log(capture(1, 1)());
            class P { x: number; constructor(x: number = 3) { this.x = x; } }
            class Q extends P { }
            console.log(new Q().x);
            console.log(new Q(8).x);
            """);
        Assert.Equal(Lines("10", "2", "3", "2", "3", "8"), output);
    }

    // A virtual call runs the override's own default.
    [Fact]
    public async Task EachOverrideAppliesItsOwnDefault()
    {
        var output = await RunAsync("""
            class A { m(x: number = 5): number { return x; } }
            class B extends A { override m(x: number = 1): number { return x * 2; } }
            const a: A = new B();
            console.log(a.m());
            console.log(new A().m());
            console.log(a.m(4));
            """);
        Assert.Equal(Lines("2", "5", "8"), output);
    }

    [Fact]
    public async Task OptionalFieldsAndUnassignedBindingsHoldTheAbsentValue()
    {
        var output = await RunAsync("""
            class Settings {
              title?: string;
              width?: number;
              parent?: Settings;
              depth(): number { return this.parent === undefined ? 0 : 1 + this.parent.depth(); }
            }
            const root = new Settings();
            console.log(root.title === undefined);
            console.log(root.width ?? -1);
            console.log(root.depth());
            const child = new Settings();
            child.parent = root;
            child.width = 640;
            child.title = "child";
            console.log(child.depth());
            console.log((child.width ?? 0) * 2);
            console.log(child.title ?? "untitled");
            let later: Settings | undefined;
            console.log(later === undefined);
            later = child;
            console.log(later.depth());
            let count: number | undefined;
            console.log(count === undefined);
            """);
        Assert.Equal(Lines("true", "-1", "0", "1", "1280", "child", "true", "1", "true"), output);
    }

    [Fact]
    public async Task CoalescingAndOptionalChainsReadTheirOperandOnceAndShortCircuit()
    {
        var output = await RunAsync("""
            class Link {
              value: number;
              next: Link | null;
              constructor(value: number, next: Link | null) { this.value = value; this.next = next; }
              sum(): number { return this.value + (this.next?.sum() ?? 0); }
              describe(): void { console.log("link " + this.value); }
            }
            const chain = new Link(1, new Link(2, new Link(3, null)));
            console.log(chain.next?.next?.value ?? -1);
            console.log(chain.next?.next?.next?.value ?? -1);
            console.log(chain.sum());
            console.log(chain.next?.sum() ?? 0);
            chain.next?.describe();
            chain.next?.next?.next?.describe();
            function at(link: Link | null, steps: number): Link | null {
              let current = link;
              for (let i = 0; i < steps; i++) current = current?.next ?? null;
              return current;
            }
            console.log(at(chain, 2)?.value ?? -1);
            console.log(at(chain, 5)?.value ?? -1);
            console.log(at(null, 0)?.value ?? -1);
            class Source {
              reads: number = 0;
              link: Link;
              constructor(link: Link) { this.link = link; }
              read(): Link | null { this.reads += 1; return this.reads === 1 ? this.link : null; }
            }
            const source = new Source(chain);
            console.log(source.read()?.value ?? 0);
            console.log(source.read()?.value ?? 0);
            console.log(source.reads);
            function thunk(n: number): (() => number) | null { return n > 0 ? () => n * 2 : null; }
            console.log(thunk(21)?.() ?? 0);
            console.log(thunk(0)?.() ?? 0);
            function firstOf(a: number | null, b: number | null, c: number): number { return a ?? b ?? c; }
            console.log(firstOf(1, 2, 3));
            console.log(firstOf(null, 2, 3));
            console.log(firstOf(null, null, 3));
            console.log(firstOf(0, 2, 3));
            """);
        Assert.Equal(Lines("3", "-1", "6", "5", "link 2", "3", "-1", "-1", "1", "0", "2", "42", "0", "1", "2", "3", "0"), output);
    }

    // `typeof null` is "object".
    [Fact]
    public async Task TypeofNarrowsAUnionAndNamesItsKind()
    {
        var output = await RunAsync("""
            class Point { x: number; constructor(x: number) { this.x = x; } }
            function describe(x: number | string | boolean | Point | null): string {
              if (x === null) return "absent";
              if (typeof x === "number") return "number " + (x * 2);
              if (typeof x === "string") return "string " + x;
              if (typeof x === "boolean") return x ? "yes" : "no";
              return "point " + x.x;
            }
            console.log(describe(21));
            console.log(describe("hi"));
            console.log(describe(false));
            console.log(describe(new Point(5)));
            console.log(describe(null));
            function kind(x: number | string | boolean | Point | (() => number)): string { return typeof x; }
            console.log(kind(1));
            console.log(kind("a"));
            console.log(kind(true));
            console.log(kind(new Point(1)));
            console.log(kind(() => 1));
            function isText(x: number | string): boolean { return typeof x !== "number"; }
            console.log(isText("t"));
            console.log(isText(2));
            function call(f: (() => number) | number): number { return typeof f === "function" ? f() : f; }
            console.log(call(() => 7));
            console.log(call(8));
            function objectOrNot(x: Point | number): string { return typeof x === "object" ? "object " + x.x : "number " + x; }
            console.log(objectOrNot(new Point(3)));
            console.log(objectOrNot(4));
            const n: number = 5;
            console.log(typeof n);
            console.log(typeof "s");
            function absent(p: Point | undefined): string { return typeof p; }
            console.log(absent(undefined));
            console.log(absent(new Point(0)));
            """);
        Assert.Equal(Lines("number 42", "string hi", "no", "point 5", "absent", "number", "string", "boolean", "object", "function",
            "true", "false", "7", "8", "object 3", "number 4", "number", "string", "undefined", "object"), output);
    }

    [Fact]
    public async Task InstanceofAndCastsNarrowClassesAndAUnionUsesItsCommonBase()
    {
        var output = await RunAsync("""
            class Shape {
              name: string;
              constructor(name: string) { this.name = name; }
              area(): number { return 0; }
            }
            class Circle extends Shape {
              radius: number;
              constructor(r: number) { super("circle"); this.radius = r; }
              override area(): number { return 3 * this.radius * this.radius; }
            }
            class Square extends Shape {
              side: number;
              constructor(s: number) { super("square"); this.side = s; }
              override area(): number { return this.side * this.side; }
            }
            function info(s: Shape): string {
              if (s instanceof Circle) return "circle r=" + s.radius;
              if (s instanceof Square) return "square s=" + s.side;
              return "shape " + s.name;
            }
            console.log(info(new Circle(2)));
            console.log(info(new Square(3)));
            console.log(info(new Shape("plain")));
            function pick(flag: boolean): Circle | Square { return flag ? new Circle(1) : new Square(2); }
            const p = pick(true);
            console.log(p.area());
            console.log(p.name);
            const q = pick(false);
            console.log(q instanceof Square ? q.side : -1);
            const widened: Shape = q;
            console.log(widened.area());
            const maybe: Shape | null = pick(true);
            console.log(maybe.area());
            function lookup(n: number): Shape | null { return n > 0 ? new Square(n) : null; }
            const found = lookup(4);
            if (found) console.log("found " + found.name + " " + found.area());
            if (!lookup(0)) console.log("not found");
            console.log(lookup(5)!.area());
            console.log((lookup(6) as Square).side);
            console.log((q as Shape).area());
            """);
        Assert.Equal(Lines("circle r=2", "square s=3", "shape plain", "3", "circle", "2", "4", "3", "found square 16", "not found", "25", "6", "4"), output);
    }

    [Fact]
    public async Task UnionsOfUnrelatedClassesReadFieldsAndCallMethodsPerMember()
    {
        var output = await RunAsync("""
            class Dog { sound: string = "woof"; legs: number = 4; speak(times: number): string { return this.sound + " x" + times; } greet(): void { console.log("the dog wags"); } }
            class Bird { sound: string = "tweet"; legs: number = 2; speak(times: number): string { return this.sound + " *" + times; } greet(): void { console.log("the bird sings"); } }
            class Fish { sound: string = "..."; legs: number = 0; speak(times: number): string { return "blub"; } greet(): void { console.log("the fish swims"); } }
            function animal(n: number): Dog | Bird | Fish { return n === 0 ? new Dog() : n === 1 ? new Bird() : new Fish(); }
            for (let i = 0; i < 3; i++) {
              const a = animal(i);
              console.log(a.sound + " " + a.legs);
              console.log(a.speak(i + 1));
              a.greet();
              if (a instanceof Bird) console.log("a bird with " + a.legs + " legs");
            }
            function maybeAnimal(n: number): Dog | Bird | null { return n === 0 ? new Dog() : n === 1 ? new Bird() : null; }
            console.log(maybeAnimal(1)?.speak(2) ?? "none");
            console.log(maybeAnimal(2)?.speak(2) ?? "none");
            maybeAnimal(0)?.greet();
            maybeAnimal(2)?.greet();
            console.log(maybeAnimal(0)?.legs ?? -1);
            """);
        Assert.Equal(Lines("woof 4", "woof x1", "the dog wags", "tweet 2", "tweet *2", "the bird sings", "a bird with 2 legs",
            "... 0", "blub", "the fish swims", "tweet *2", "none", "the dog wags", "4"), output);
    }

    [Fact]
    public async Task DiscriminatedUnionsNarrowByTheirReadonlyLiteralField()
    {
        var output = await RunAsync("""
            class Circle { readonly kind: "circle" = "circle"; radius: number; constructor(r: number) { this.radius = r; } }
            class Square { readonly kind: "square" = "square"; side: number; constructor(s: number) { this.side = s; } }
            class Rect { readonly kind: "rect" = "rect"; width: number; height: number; constructor(w: number, h: number) { this.width = w; this.height = h; } }
            type Shape = Circle | Square | Rect;
            function area(s: Shape): number {
              if (s.kind === "circle") return 3 * s.radius * s.radius;
              if (s.kind === "square") return s.side * s.side;
              return s.width * s.height;
            }
            function name(s: Shape): string { return s.kind; }
            function make(n: number): Shape { return n === 0 ? new Circle(2) : n === 1 ? new Square(3) : new Rect(4, 5); }
            let total = 0;
            for (let i = 0; i < 3; i++) {
              const s = make(i);
              console.log(name(s) + " " + area(s));
              total += area(s);
            }
            console.log(total);
            function isRound(s: Shape): boolean { return s.kind === "circle"; }
            console.log(isRound(make(0)));
            console.log(isRound(make(2)));
            function width(s: Shape): number { return s.kind !== "rect" ? -1 : s.width; }
            console.log(width(make(2)));
            console.log(width(make(1)));
            """);
        Assert.Equal(Lines("circle 12", "square 9", "rect 20", "41", "true", "false", "4", "-1"), output);
    }

    [Fact]
    public async Task StrictEqualityComparesAcrossRepresentations()
    {
        var output = await RunAsync("""
            class Box { v: number = 1; }
            function num(n: number): number | string | null { return n; }
            function str(s: string): number | string | null { return s; }
            function none(): number | string | null { return null; }
            function flag(b: boolean): boolean | null { return b; }
            console.log(num(1) === num(1));
            console.log(num(1) === str("1"));
            console.log(str("ab") === str("a" + "b"));
            console.log(num(0 / 0) === num(0 / 0));
            console.log(num(-0) === num(0));
            console.log(num(2) === 2);
            console.log(2 === num(2));
            console.log(num(2) !== 3);
            console.log(str("x") === "x");
            console.log(none() === null);
            console.log(none() == null);
            console.log(none() === num(1));
            console.log(flag(true) === true);
            console.log(flag(false) === true);
            console.log(flag(false) === num(0));
            const a = new Box();
            const b = new Box();
            function boxOrNull(x: Box | null): Box | null { return x; }
            console.log(boxOrNull(a) === a);
            console.log(boxOrNull(a) === b);
            console.log(boxOrNull(null) === null);
            console.log(boxOrNull(a) !== boxOrNull(b));
            """);
        Assert.Equal(Lines("true", "false", "true", "false", "true", "true", "true", "true", "true", "true", "true", "false", "true",
            "false", "false", "true", "false", "true", "true"), output);
    }

    [Fact]
    public async Task NarrowedNullablesNumbersAndLoopsOverNullableLinks()
    {
        var output = await RunAsync("""
            class Link { value: number; next: Link | null; constructor(v: number, n: Link | null) { this.value = v; this.next = n; } }
            function total(head: Link | null): number {
              let sum = 0;
              let node = head;
              while (node !== null) {
                sum += node.value;
                sum += node.value * 10;
                node = node.next;
              }
              return sum;
            }
            console.log(total(new Link(1, new Link(2, null))));
            function joined(head: Link | null): string {
              let text = "";
              let node = head;
              while (node) {
                text = text + node.value;
                node = node.next;
              }
              return text;
            }
            console.log(joined(new Link(4, new Link(5, new Link(6, null)))));
            function both(x: number | string, y: number | null): string {
              if (typeof x === "number" && y !== null) return "" + (x + y) + " " + (x * y) + " " + (x - y);
              return "no";
            }
            console.log(both(3, 4));
            console.log(both("a", 4));
            console.log(both(3, null));
            function counted(start: number | null): number {
              let n = start;
              if (n === null) return 0;
              n++;
              n += 10;
              return n;
            }
            console.log(counted(1));
            console.log(counted(null));
            function pick(b: boolean): number | string { return b ? 1 : "one"; }
            const e = pick(false);
            console.log(typeof e === "string" ? e : "n");
            """);
        Assert.Equal(Lines("33", "456", "7 12 -1", "no", "no", "12", "0", "one"), output);
    }

    // A literal union is its primitive; comparing with a literal narrows a union to it.
    [Fact]
    public async Task LiteralUnionsAndEqualityNarrowing()
    {
        var output = await RunAsync("""
            type Direction = "left" | "right";
            function flip(d: Direction): Direction { return d === "left" ? "right" : "left"; }
            console.log(flip("left"));
            console.log(flip(flip("left")));
            type Small = 1 | 2 | 3;
            function next(n: Small): Small { return n === 3 ? 1 : n === 1 ? 2 : 3; }
            console.log(next(3) + next(1) * 10);
            function exact(x: number | string): string {
              if (x === 3) return "three " + (x + 1);
              if (x === "three") return "word " + x;
              return "other";
            }
            console.log(exact(3));
            console.log(exact("three"));
            console.log(exact(4));
            function shout(text: string, suffix?: string): string {
              if (suffix !== undefined) return text + suffix;
              return text + "!";
            }
            console.log(shout("hey"));
            console.log(shout("hey", "?"));
            function side(d: Direction | null): string { return d === null ? "none" : d; }
            console.log(side(null));
            console.log(side("right"));
            """);
        Assert.Equal(Lines("right", "left", "21", "three 4", "word three", "other", "hey!", "hey?", "none", "right"), output);
    }

    // A user type predicate narrows as TypeScript says; every read it narrows is checked
    // (Q3), so a predicate that lies traps at the first use (AFailedNarrowingTraps).
    [Fact]
    public async Task TypePredicatesNarrowAndAreChecked()
    {
        var output = await RunAsync("""
            class Shape { name: string = "shape"; }
            class Circle extends Shape { radius: number = 2; }
            class Square extends Shape { side: number = 3; }
            function isCircle(s: Shape): s is Circle { return s instanceof Circle; }
            function describe(s: Shape): string { return isCircle(s) ? "circle " + s.radius : "other " + s.name; }
            console.log(describe(new Circle()));
            console.log(describe(new Square()));
            function isText(x: number | string): x is string { return typeof x === "string"; }
            function len(x: number | string): number { return isText(x) ? 100 : x + 1; }
            console.log(len("abc"));
            console.log(len(4));
            """);
        Assert.Equal(Lines("circle 2", "other shape", "100", "5"), output);
    }

    // A failed narrowing traps: a
    // wrong `as` to a class or out of a box, or a lying type predicate, is the VM's
    // TypeMismatch, a failed `!` NullDeref.
    [Theory]
    [InlineData("""
        class Shape { }
        class Circle extends Shape { r: number = 1; }
        class Square extends Shape { s: number = 2; }
        function make(): Shape { return new Square(); }
        console.log("before");
        const c = make() as Circle;
        console.log(c.r);
        """, "before\n", "trap TypeMismatch: main.ts:6:11: expected a value of type Circle")]
    [InlineData("""
        function find(n: number): string | null { return n > 0 ? "found" : null; }
        console.log(find(1)!);
        console.log(find(0)!);
        """, "found\n", "trap TypeMismatch: main.ts:3:13: expected a value of type string")]
    [InlineData("""
        function read(b: boolean): number | string { return b ? 1 : "text"; }
        console.log((read(true) as number) + 1);
        console.log((read(false) as number) + 1);
        """, "2\n", "trap TypeMismatch: main.ts:3:14: expected a value of type number")]
    [InlineData("""
        class Shape { name: string = "shape"; }
        class Circle extends Shape { radius: number = 2; }
        class Square extends Shape { side: number = 3; }
        function lies(s: Shape): s is Circle { return true; }
        const s: Shape = new Square();
        console.log("checking");
        if (lies(s)) console.log(s.radius);
        """, "checking\n", "trap TypeMismatch: main.ts:7:5: PredicateHolds")]
    // TypeScript keeps a narrowing across a call that changes the value.
    [InlineData("""
        class Box { v: number | null = 1; clear(): void { this.v = null; } }
        const b = new Box();
        if (b.v !== null) { b.clear(); console.log("after clear"); console.log(b.v + 1); }
        """, "after clear\n", "trap TypeMismatch: main.ts:3:72: Unchanged for number")]
    // ... and across a closure that assigns the variable.
    [InlineData("""
        function f(): void {
          let x: number | null = 1;
          const reset = () => { x = null; };
          if (x !== null) {
            console.log(x + 1);
            reset();
            console.log(x + 2);
          }
        }
        f();
        """, "2\n", "trap TypeMismatch: main.ts:7:17: Unchanged for number")]
    public async Task AFailedNarrowingTraps(string source, string printed, string trap)
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, expectedTrap: trap["trap ".Length..trap.IndexOf(':')]);
        Assert.Equal(1, run.ExitCode);
        Assert.Equal(printed, run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains(trap, run.StandardError, StringComparison.Ordinal);
    }

    // `if (o)` and `!o` judge the declared type (14, item 17): allowed on a variable, parameter
    // or field declared nullable, even where TypeScript has narrowed it to the object (after a
    // test, an assignment or a declaration), and on one narrowed to null. The test reads the
    // binding as it is: where a closure has set it to null, TypeScript still narrows it to the
    // object, and the test sees null.
    [Fact]
    public async Task AConditionOnAnObjectJudgesItsDeclaredType()
    {
        var output = await RunAsync("""
            class Node2 { v: number; next: Node2 | null = null; constructor(v: number) { this.v = v; } }
            function describe(o: Node2 | null): string {
              if (o === null) return "none";
              if (o) return "present " + o.v;
              return "unreachable";
            }
            console.log(describe(new Node2(1)) + " " + describe(null));
            let best: Node2 | null = new Node2(2);
            if (best) console.log("best " + best.v);
            if (!best) console.log("no best");
            let empty: Node2 | null = null;
            if (empty) console.log("not printed");
            if (!empty) console.log("empty is absent");
            const f: (() => number) | null = () => 3;
            if (f) console.log("f " + f());
            const head = new Node2(4);
            head.next = new Node2(5);
            if (head.next) console.log("next " + head.next.v);
            console.log(head.next ? "has next" : "no next");
            let count = 0;
            let cur: Node2 | null = head;
            while (cur) { count++; cur = cur.next; }
            console.log("count " + count);
            class Holder { item: Node2 | null = null; clear(): boolean { this.item = null; return !this.item; } }
            const h = new Holder();
            h.item = new Node2(6);
            if (h.item) console.log("held " + h.item.v);
            console.log(h.clear());
            function run(): void {
              let o: Node2 | null = new Node2(7);
              const reset = () => { o = null; };
              reset();
              if (o) console.log("present"); else console.log("absent");
              console.log(!o);
            }
            run();
            """);
        Assert.Equal(Lines("present 1 none", "best 2", "empty is absent", "f 3", "next 5", "has next", "count 2", "held 6", "true", "absent", "true"), output);
    }

    [Theory]
    [InlineData("function m(n: number): number | null { return n > 0 ? n : null; } const v = m(1); if (v) { console.log(\"v\"); }", "v")]
    [InlineData("function m(n: number): string | null { return n > 0 ? \"s\" : null; } console.log(!m(1));", "false")]
    [InlineData("class C { private toString(): string { return \"c\"; } } function m(n: number): C[] | null { return n > 0 ? [new C()] : null; } console.log(m(1));", "[c]")]
    public async Task NullableValuesHaveTruthAndConsoleText(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    // TypeScript's own errors.
    [InlineData("class A { v: number = 1; } function m(n: number): A | null { return n > 0 ? new A() : null; } console.log(m(1).v);", "TS2531: Object is possibly 'null'.")]
    [InlineData("function f(x: number): number { return x; } console.log(f(null));", "TS2345: Argument of type 'null' is not assignable to parameter of type 'number'.")]
    [InlineData("class A { f(x: number): number { return x; } } function m(n: number): A | null { return n > 0 ? new A() : null; } console.log(m(1)?.f(\"a\") ?? 0);",
        "TS2345: Argument of type 'string' is not assignable to parameter of type 'number'.")]
    [InlineData("let count: number | null; console.log(count === null);", "TS2454: Variable 'count' is used before being assigned.")]
    [InlineData("function f(x: number = \"a\"): number { return x; }", "TS2322: Type 'string' is not assignable to type 'number'.")]
    [InlineData("function f(x: number = missing): number { return x; }", "TS2304: Cannot find name 'missing'.")]
    [InlineData("class A { v: number = 1; } class B { v: string = \"2\"; } function pick(n: number): A | B { return n === 1 ? new A() : new B(); } function put(w: number | string): void { pick(1).v = w; }", "Writing member 'v' through the unnarrowed union 'A | B' is not in Caldril at level 4. Narrow the receiver first or write a value that fits every member.")]
    public async Task RefusedWithTheReason(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.Contains(compilation.Diagnostics.Items, diagnostic => diagnostic.Matches(message));
    }

    // ---- the vocabulary and the IR -----------------------------------------------------

    // The object's public type must preserve both the present and the
    // absent arms through a real import.
    [Theory]
    [InlineData("number | null", "null", "null")]
    [InlineData("string | undefined", "undefined", "undefined")]
    [InlineData("boolean | undefined", "true", "true")]
    [InlineData("1 | 'one'", "1", "1")]
    public async Task UnionValuesSurviveObjectPublication(string type, string value, string expected)
    {
        var library = await TypeScriptProjects.LibraryAsync(TestLevel.Level3, "Values", [],
            ("value.ts", $"export const value: {type} = {value};"));
        var result = await TypeScriptProjects.RunAsync(TestLevel.Level3, [library],
            [("app.ts", $"import {{ value }} from 'Values/value'; const v: {type} = value; console.log(v);")]);
        Assert.Equal("", result.StandardError);
        Assert.Equal(expected + "\n", result.StandardOutput);
    }

    // Repeated uses share the refinement until assignment changes the local.
    [Fact]
    public async Task NarrowingsFollowTheCurrentValue()
    {
        var run = await Toolchain.RunLevel4Async("""
            class Link { value: number; next: Link | null; constructor(v: number, n: Link | null) { this.value = v; this.next = n; } }
            function total(head: Link | null): number {
              let sum = 0;
              let node = head;
              while (node !== null) {
                sum += node.value;
                sum += node.value * 10;
                node = node.next;
              }
              return sum;
            }
            function first(x: number | string, y: number | null): number {
              if (typeof x === "number" && y !== null) return x + y + x * y + (x - y);
              return 0;
            }
            console.log(total(null), total(new Link(2, new Link(3, null))));
            console.log(first(1, 2), first("x", 2), first(1, null));
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("0 55\n4 0 0\n", run.StandardOutput);
    }

    // The member read has the type of the union it is read from: a tree of expressions.
    [Fact]
    public async Task AMemberOfSeveralUnionMembersMayHoldTheUnionItself()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            type Expr = { readonly kind: "num"; readonly value: number } | { readonly kind: "add"; readonly left: Expr; readonly right: Expr } |
                { readonly kind: "sub"; readonly left: Expr; readonly right: Expr };
            const num = (value: number): Expr => ({ kind: "num", value });
            function evaluate(e: Expr): number {
                if (e.kind === "add" || e.kind === "sub") {
                    const left = evaluate(e.left);
                    return e.kind === "add" ? left + evaluate(e.right) : left - evaluate(e.right);
                }
                return e.value;
            }
            function first(e: Expr): Expr { return e.kind === "num" ? e : first(e.left); }
            const tree: Expr = { kind: "sub", left: { kind: "add", left: num(3), right: num(4) }, right: num(2) };
            console.log(evaluate(tree), first(tree).kind);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("5 num\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task AnInstanceOfAGenericClassIsAssertedToItsBase()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            class Box<T> { constructor(public v: T) {} text(): string { return "box"; } }
            class Named<T> extends Box<T> { override text(): string { return "named"; } }
            const named = new Named(1);
            const box = named as Box<number>, maybe = named as Box<number> | undefined;
            console.log(box.text(), box === named, maybe?.v);
            """);
        Assert.Equal("", run.StandardError);
        Assert.Equal("named true 1\n", run.StandardOutput.Replace("\r\n", "\n"));
    }

    // An instance is made at its own arguments. Each of these reached lowering before.
    [Theory]
    [InlineData("class Box<T> { constructor(public v: T) {} } function f<T>(b: Box<T>): Box<number> { return b as Box<number>; }", "Asserting an object type without a distinguishing tag")]
    [InlineData("const m = new Map<string, number>(); const n = m as Map<string, unknown>;", "Assigning a method that accepts fewer values than callers may pass")]
    [InlineData("function f<T>(s: Set<T>): Set<number> { return s as Set<number>; }", "Asserting an object type without a distinguishing tag")]
    public async Task AnInstanceIsNotAssertedToOtherArguments(string source, string reason)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items, static d => d.IsError);
        Assert.Equal(Caldril.Diagnostics.DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.StartsWith($"{reason} is not in Caldril at level 4.", error.Message);
    }

    [Fact]
    public async Task WideningToAnyPreservesTheInstance()
    {
        var run = await Toolchain.RunLevel4Async("class Box<T> { constructor(public v: T) {} } const a = new Box<number>(1); const b = a as Box<any>; console.log(a === b);");
        Assert.Equal((0, "true\n"), (run.ExitCode, run.StandardOutput));
    }
}
