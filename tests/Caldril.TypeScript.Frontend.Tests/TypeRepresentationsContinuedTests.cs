using Caldril.Diagnostics;

namespace Caldril.TypeScript.Frontend.Tests;

// Arrays of a type parameter and of
// generic instances as members of object types and of unions; `unknown`, read only after a
// narrowing; a class instance or a view entering a union of object types as the member it is
// assignable to; a type parameter beside other members of a union, and narrowed by a runtime test;
// methods of generic interfaces. Expected output follows Caldril's TypeScript profile.
public sealed class TypeRepresentationsContinuedTests
{
    private static async Task<string> RunAsync(string source, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    // `Result<T[], E[]>` made in generic code and read in closed code (the corpus's validation
    // program): a member of an array of a type parameter, its runtime test the exact array type
    // each stamped copy makes.
    [Fact]
    public async Task AGenericUnionHoldsArraysOfItsTypeParameters()
    {
        var output = await RunAsync("""
            type Result<T, E = string> = { ok: true; value: T } | { ok: false; error: E };
            function ok<T>(value: T): Result<T, never> { return { ok: true, value }; }
            function err<E>(error: E): Result<never, E> { return { ok: false, error }; }
            function collect<T, E>(results: Result<T, E>[]): Result<T[], E[]> {
              const values: T[] = [];
              const errors: E[] = [];
              for (const result of results) {
                if (result.ok) values.push(result.value); else errors.push(result.error);
              }
              return errors.length > 0 ? err(errors) : ok(values);
            }
            const all = collect<number, string>([ok(1), ok(2), ok(3)]);
            if (all.ok) console.log(all.value.length, all.value[0] + all.value[2]);
            const some = collect<number, string>([ok(1), err("bad"), err("worse")]);
            if (!some.ok) console.log(some.error.join("; "));
            const flags = collect<boolean, string>([ok(true), ok(false)]);
            if (flags.ok) console.log(flags.value.length, flags.value[1]);
            """);
        Assert.Equal(Lines("3 4", "bad; worse", "2 false"), output);
    }

    // An object type with a `T[]` member, built and pushed to in generic code and read in closed
    // code at number, string and boolean; `T[] | undefined` and `T[] | number`; members of arrays
    // of a generic class's instances, one of them absent.
    [Fact]
    public async Task ObjectTypesAndUnionsHoldArraysOfTypeParameters()
    {
        var output = await RunAsync("""
            interface Bag<T> { items: T[]; label: string }
            function make<T>(label: string, first: T): Bag<T> {
              const bag: Bag<T> = { items: [first], label };
              bag.items.push(first);
              return bag;
            }
            function count<T>(bag: Bag<T>): number { return bag.items.length; }
            const b = make("nums", 4);
            b.items.push(5);
            console.log(b.label + " " + count(b) + " " + b.items[2]);
            const s = make<string>("strs", "x");
            console.log(s.items.join("") + " " + count(s));
            const f = make<boolean>("flags", true);
            f.items.push(false);
            console.log(f.items.length + " " + f.items[2] + " " + count(f));
            function wrap<T>(xs: T[]): { all: T[]; n: number } { return { all: xs, n: xs.length }; }
            const w = wrap([1, 2, 3]);
            console.log(w.n + " " + w.all[1]);
            function maybe<T>(xs: T[], on: boolean): T[] | undefined { return on ? xs : undefined; }
            const m = maybe([7, 8], true);
            console.log((m === undefined ? -1 : m.length) + " " + (maybe(["a"], false) === undefined));
            function either<T>(xs: T[], on: boolean): T[] | number { return on ? xs : xs.length; }
            const e1 = either(["p", "q"], true);
            const e2 = either(["p", "q"], false);
            console.log((typeof e1 === "number" ? "n" : e1.join("+")) + " " + (typeof e2 === "number" ? e2 : -1));
            class Node<T> { constructor(readonly value: T) {} }
            interface Tree<T> { nodes: Node<T>[]; spare: Node<T>[] | null }
            function grow<T>(v: T): Tree<T> { return { nodes: [new Node(v), new Node(v)], spare: null }; }
            const t = grow("leaf");
            console.log(t.nodes.length + " " + t.nodes[1].value + " " + (t.spare === null));
            function gen<T>(t: Tree<T>, v: T): number { t.nodes.push(new Node(v)); t.spare = [new Node(v)]; return t.nodes.length + (t.spare === null ? 0 : t.spare.length); }
            console.log(gen(t, "x") + " " + t.nodes[2].value);
            function wrapOne<T>(x: T, c: boolean): T | T[] { return c ? x : [x]; }
            console.log(typeof wrapOne(1, true));
            """);
        Assert.Equal(Lines("nums 3 5", "xx 2", "3 false 3", "3 2", "2 true", "p+q 2", "2 leaf true", "4 x", "number"), output);
    }

    // `unknown`: every value enters it as it is, a number or boolean in its box; it is
    // read after `typeof`, `instanceof` (a generic class's any instantiation, an Error), a
    // comparison or `as`. A list of callbacks returning unknown (the corpus's matrix program), a
    // caught error kept in an `unknown` binding (async-pipeline), an object type's member, an
    // array, a generic class's argument, a default and an optional parameter.
    [Fact]
    public async Task UnknownHoldsAnyValueAndIsReadAfterANarrowing()
    {
        var output = await RunAsync("""
            class Point { constructor(readonly x: number) {} }
            class Box<T> { constructor(readonly value: T) {} }
            function describe(u: unknown): string {
              if (typeof u === "number") return "number " + (u + 1);
              if (typeof u === "string") return "string " + u.length;
              if (typeof u === "boolean") return "boolean " + (u ? "yes" : "no");
              if (u === null || u === undefined) return "absent";
              if (u instanceof Point) return "point " + u.x;
              if (u instanceof Box) return "box";
              if (u instanceof Error) return "error " + u.message;
              return "other";
            }
            console.log(describe(41) + ", " + describe("abc") + ", " + describe(true) + ", " + describe(null));
            console.log(describe(new Point(3)) + ", " + describe(new Box("q")) + ", " + describe([1, 2]));
            const calls: (() => unknown)[] = [() => 1, () => new Point(2), () => { if (calls.length > 0) throw new Error("boom"); return 0; }];
            for (const call of calls) {
              try { console.log(describe(call())); } catch (e) { if (e instanceof Error) console.log("caught " + e.message); }
            }
            let last: unknown = null;
            try { throw new Error("kept"); } catch (e) { last = e; }
            console.log(last instanceof Error ? last.message : "none");
            interface Envelope { tag: string; data: unknown }
            const env: Envelope = { tag: "a", data: 3 };
            env.data = "now";
            console.log(describe(env.data));
            const items: unknown[] = [];
            items.push(1, "x", new Error("bad"), undefined);
            console.log(items.map(describe).join(","));
            const box = new Box<unknown>(7);
            console.log(describe(box.value));
            function withDefault(u: number | string = 5): string { return describe(u); }
            function optional(u?: unknown): string { return describe(u); }
            console.log(withDefault() + ", " + withDefault("z") + ", " + optional() + ", " + optional(2));
            const p = new Point(5);
            const same: unknown = p;
            console.log(same === p, (same as Point).x, 4 === (4 as unknown));
            """);
        Assert.Equal(Lines(
            "number 42, string 3, boolean yes, absent",
            "point 3, box, other",
            "number 2", "point 2", "caught boom",
            "kept",
            "string 3",
            "number 2,string 1,error bad,absent",
            "number 8",
            "number 6, string 1, absent, number 3",
            "true 5 true"), output);
    }

    // A type parameter nothing infers is `unknown`, which is a type argument as any other is now;
    // a Map keyed by `unknown` compares its keys as `===` does, boxes by their values.
    [Fact]
    public async Task UnknownIsATypeArgument()
    {
        var output = await RunAsync("""
            function make<T>(): number { return 2; }
            function id<T>(x: number): number { return x; }
            class Box<T> { v: number = 1; }
            console.log(make(), id(3), new Box().v);
            const inferred = new Map();
            inferred.set(1, "one");
            console.log(inferred.has(1));
            const m = new Map<unknown, number>();
            m.set(1, 2);
            m.set(1, 3);
            m.set("1", 4);
            console.log(m.size, m.get(1), m.get("1"));
            """);
        Assert.Equal(Lines("2 3 1", "true", "2 3 4"), output);
    }

    // A class instance, or a view that is not one of the union's members, enters a union of
    // object types as the member it is assignable to: a narrowing by the discriminant,
    // `switch`, `in` and a member read on the unnarrowed union then find it. In a declaration, a
    // return, an argument, an array literal, an object literal's member, an assignment, `as`, a
    // derived class, a nullable value into `Shape | null`.
    [Fact]
    public async Task AClassInstanceOrAViewEntersAUnionAsItsMember()
    {
        var output = await RunAsync("""
            interface Circle { kind: "circle"; r: number }
            interface Square { kind: "square"; side: number }
            type Shape = Circle | Square;
            interface RoundThing { kind: "circle"; r: number; color: string }
            class Disc implements Circle { kind = "circle" as const; constructor(public r: number) {} }
            class BigDisc extends Disc { constructor() { super(10); } }
            class Tile { kind = "square" as const; constructor(public side: number) {} }
            function area(s: Shape): number {
              switch (s.kind) {
                case "circle": return 3 * s.r * s.r;
                case "square": return s.side * s.side;
              }
            }
            function name(s: Shape): string { return s.kind + ":" + ("r" in s ? "round" : "flat"); }
            const d = new Disc(2);
            let s: Shape = d;
            console.log(area(s) + " " + area(d) + " " + name(d));
            const rt: RoundThing = { kind: "circle", r: 2, color: "red" };
            console.log(area(rt) + " " + name(rt));
            function find(on: boolean): Disc | null { return on ? new Disc(1) : null; }
            let ms: Shape | null = find(true);
            console.log(ms === null ? -1 : area(ms));
            ms = find(false);
            console.log(ms === null);
            function present(value: Shape | null): number { return !value ? -1 : area(value); }
            console.log(present(null), present(d));
            function pick(big: boolean): Shape { return big ? new BigDisc() : new Tile(4); }
            console.log(area(pick(true)) + " " + area(pick(false)));
            const list: Shape[] = [new Disc(1), new Tile(2), rt, { kind: "square", side: 5 }];
            class Pushed { kind = "circle" as const; r = 8; }
            const pushed: Shape[] = [];
            pushed.push(new Pushed());
            console.log(area(pushed[0]));
            list.push(new BigDisc());
            console.log(list.map(area).join(",") + " " + list.map((x) => x.kind).join(","));
            interface Holder { shape: Shape; spare?: Shape }
            const h: Holder = { shape: new Tile(3), spare: new BigDisc() };
            console.log(area(h.shape) + " " + (h.spare === undefined ? 0 : area(h.spare)));
            h.shape = new Disc(2);
            s = new Disc(1);
            if (s.kind === "circle") { s.r = 4; }
            console.log(area(h.shape) + " " + area(s) + " " + area(new Tile(6) as Shape));
            """);
        Assert.Equal(Lines("12 12 circle:round", "12 circle:round", "3", "true", "-1 12", "300 16", "192", "3,4,12,25,300 circle,square,circle,square,circle", "9 300", "12 48 36"), output);
    }

    // A type parameter beside other members of a union: `T | string`, `T | number`
    // (T instantiated at number too), `T | Pt`, `T | T[]`, `Box<T> | number`, `T | number |
    // undefined`, a field, an array of them, and a T that is itself a union. A runtime test of a
    // member is exact in each stamped copy.
    [Fact]
    public async Task ATypeParameterIsAMemberBesideOthers()
    {
        var output = await RunAsync("""
            class Pt { constructor(readonly x: number) {} }
            class Box<T> { constructor(readonly value: T) {} }
            function first<T>(xs: T[], fallback: T | string): T | string { return xs.length > 0 ? xs[0] : fallback; }
            function show<T>(v: T | string, f: (t: T) => string): string { return typeof v === "string" ? "s:" + v : f(v); }
            console.log(show(first([1, 2], "none"), (n) => "n" + n) + " " + show(first<number>([], "none"), (n) => "n" + n));
            function pick<T>(x: T | number): number { return typeof x === "number" ? x : -1; }
            console.log(pick<string>("a") + " " + pick<string>(4) + " " + pick<number>(5));
            function unwrap<T>(x: T | Pt, g: (t: T) => number): number { return x instanceof Pt ? x.x : g(x); }
            console.log(unwrap<string>(new Pt(7), (s) => s.length) + " " + unwrap<string>("abc", (s) => s.length));
            class Holder<T> {
              slot: T | number = 0;
              set(v: T): void { this.slot = v; }
              read(): string { return typeof this.slot === "number" ? "num" + this.slot : "T"; }
            }
            const h = new Holder<string>();
            const before = h.read();
            h.set("q");
            console.log(before + " " + h.read());
            function boxed<T>(x: Box<T> | number): string { return typeof x === "number" ? "n" + x : "box"; }
            console.log(boxed(new Box("v")) + " " + boxed<string>(3));
            function many<T>(xs: (T | number)[]): number { let n = 0; for (const x of xs) { if (typeof x === "number") n += x; } return n; }
            console.log(many<string>([1, "a", 2, "b", 3]));
            function maybe<T>(x: T | number | undefined): string { return x === undefined ? "none" : typeof x === "number" ? "num" : "T"; }
            console.log(maybe<string>(undefined) + " " + maybe<string>(1) + " " + maybe<string>("z"));
            function both<T>(x: T | number): T | number { return x; }
            function kindOf<T>(v: T | number): string { return typeof v; }
            console.log(kindOf<undefined>(undefined) + " " + kindOf<string>("s") + " " + kindOf<string>(3));
            function fallback<T>(v: T | number): T | number { return v ?? 99; }
            console.log(fallback<undefined>(undefined) === 99, fallback<number>(0) === 0);
            const u = both<string | number>(5);
            console.log(typeof u === "number" ? u + 1 : u.length);
            function f<T>(b: boolean, t: T): T | number { if (b) { return t; } return 1; }
            function g<T>(t: T, n: number): number { const v = n > 0 ? n : t; return typeof v === "number" ? v : -1; }
            class Dog { name: string = "d"; }
            function h2<T>(t: T, c: boolean): string { const o = c ? new Dog() : t; return o instanceof Dog ? o.name : "T"; }
            console.log(typeof f(true, "s") + " " + g("a", 2) + " " + h2(3, true) + h2(3, false));
            """);
        Assert.Equal(Lines("n1 s:none", "-1 4 5", "7 3", "num0 T", "box n3", "6", "none num T", "undefined string number", "true true", "6", "string 2 dT"), output);
    }

    // A type parameter narrowed by a runtime test: `typeof` and `instanceof` read the
    // value out of its cell in its box, checked; `x!` and `NonNullable<T>` check presence first;
    // a type parameter at a primitive constraint joins a template and `+`, and one at a union
    // constraint is printed in its box.
    [Fact]
    public async Task ATypeParameterIsNarrowedAndReadAtItsConstraint()
    {
        var output = await RunAsync("""
            class Pt { constructor(readonly x: number) {} }
            function num<T>(v: T): number { if (typeof v === "number") return v + 1; return 0; }
            function pt<T>(v: T): number { if (v instanceof Pt) return v.x; return -1; }
            console.log(num(4) + " " + num("a") + " " + pt(new Pt(3)) + " " + pt(5));
            function kind<T>(v: T): string { return typeof v; }
            console.log(kind(1) + " " + kind("s") + " " + kind(true) + " " + kind(new Pt(1)) + " " + kind<Pt | undefined>(undefined));
            class Stack<T> {
              private items: T[] = [];
              push(v: T): void { this.items.push(v); }
              at(i: number): T | undefined { return i < this.items.length ? this.items[i] : undefined; }
              top(): T { return this.at(this.items.length - 1)!; }
              all(): T[] { const out: T[] = []; for (let i = 0; i < this.items.length; i++) { out.push(this.at(i)!); } return out; }
            }
            const s = new Stack<number>();
            s.push(1); s.push(2);
            console.log(s.top() + " " + s.all().join(","));
            function must<T>(x: T | undefined): NonNullable<T> { return x!; }
            console.log(must<string>("ok"));
            function p<T extends string | number>(x: T): void { console.log(x); }
            p(5);
            p("s");
            function q<S extends string>(x: S): string { return "<" + x + ">" + `[${x}]`; }
            function r<N extends number, B extends boolean>(n: N, b: B): string { return `${n}/${b}/` + n; }
            console.log(q("a") + " " + r(3, true));
            """);
        Assert.Equal(Lines("5 0 3 -1", "number string boolean object undefined", "2 1,2", "ok", "5", "s", "<a>[a] 3/true/3"), output);
    }

    // `x!` on a type parameter's absent value is checked at runtime.
    [Fact]
    public async Task ANonNullAssertionOnATypeParameterIsChecked()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function must<T>(x: T | undefined): NonNullable<T> { return x!; }
            console.log(must<number>(1));
            console.log(must<number>(undefined));
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("1\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("expected a value of type NonNullable<T>", run.StandardError, StringComparison.Ordinal);
    }

    // Methods of a generic interface whose types name its type parameters:
    // closed classes implement an instantiation, and
    // generic code calls the methods through the one interface of every instantiation, each
    // argument and result converted through the slot's carriers; a method read as a value is
    // bound to its object.
    [Fact]
    public async Task AGenericInterfacesMethodsNameItsTypeParameters()
    {
        var output = await RunAsync("""
            interface Container<T> { get(): T; put(value: T): void; size: number }
            class NumCell implements Container<number> {
              size = 1;
              constructor(private value: number) {}
              get(): number { return this.value; }
              put(value: number): void { this.value = value; }
            }
            class StrCell implements Container<string> {
              size = 2;
              constructor(private value: string) {}
              get(): string { return this.value; }
              put(value: string): void { this.value = value + "!"; }
            }
            function swap<T>(c: Container<T>, v: T): T { const old = c.get(); c.put(v); return old; }
            const c = new NumCell(3);
            console.log(swap(c, 4) + " " + c.get());
            const k: Container<string> = new StrCell("a");
            console.log(swap(k, "b") + " " + k.get() + " " + k.size);
            interface Mapper<T, U> { apply(value: T, times: number): U }
            class Doubler implements Mapper<number, string> { apply(value: number, times: number): string { return String(value * times); } }
            function run<T, U>(m: Mapper<T, U>, v: T): U { return m.apply(v, 2); }
            console.log(run(new Doubler(), 21));
            interface Keyed<K extends string> { key(): K; same(other: K): boolean }
            class Name implements Keyed<string> { key(): string { return "n"; } same(other: string): boolean { return other === "n"; } }
            function check<K extends string>(x: Keyed<K>): boolean { return x.same(x.key()); }
            console.log(check(new Name()));
            function reader<T>(c: Container<T>): () => T { const get = () => c.get(); return get; }
            console.log(reader(k)());
            interface Batch<T> { replace(items: T[]): T[] }
            class Append implements Batch<string> {
              replace(items: string[]): string[] { items.push("done"); return items; }
            }
            function runBatch<T>(batches: Batch<T>[], items: T[]): T[] { return batches[0].replace(items); }
            const batches: Batch<string>[] = [new Append()];
            console.log(runBatch(batches, ["start"]).join("-"));
            """);
        Assert.Equal(Lines("3 4", "a b! 2", "42", "true", "b!", "start-done"), output);
    }

    [Fact]
    public async Task UnknownAssertionChecksTheWholeValue()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function read(value: unknown): number { return value as number; }
            console.log(read(7));
            console.log(read("7"));
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("7\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("trap TypeMismatch", run.StandardError, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("number[] | string", "readonly (number | boolean)[]", "Asserting an object type without a distinguishing tag")]
    [InlineData("(number | boolean)[] | string", "number[]", "Asserting an object type without a distinguishing tag")]
    [InlineData("number[][] | string", "readonly (readonly (number | boolean)[])[]", "Asserting an object type without a distinguishing tag")]
    [InlineData("First[] | string", "readonly { a: number }[]", "Asserting an object type without a distinguishing tag")]
    [InlineData("First | string", "Second", "Asserting a narrower object type")]
    [InlineData("number[] | string", "Sized", "Using an object whose members cannot be verified against the requested type")]
    [InlineData("Cell<number> | string", "OtherCell<number>", "Asserting a narrower object type")]
    [InlineData("Marker<number> | string", "Marker<string>", "Asserting a narrower object type")]
    [InlineData("(() => number) | string", "() => number | boolean", "Asserting that a value is callable")]
    [InlineData("(() => number[]) | string", "() => readonly (number | boolean)[]", "Asserting that a value is callable")]
    public async Task RefusesUncheckedObjectAndFunctionAssertions(string sourceType, string targetType, string reason)
    {
        var assertion = $"value as {targetType}";
        var source = $$"""
            class First { a = 2; }
            class Second { a = 3; }
            class Sized { readonly length: number = 1; }
            class Cell<T> { constructor(public a: T) {} }
            class OtherCell<T> { constructor(public a: T) {} }
            class Marker<T> { a = 2; }
            function check(value: {{sourceType}}): void { const result = {{assertion}}; }
            """;
        var compilation = await Toolchain.CompileAsync(source);
        Assert.False(compilation.Succeeded);
        var diagnostic = Assert.Single(compilation.Diagnostics.Items.Where(d => d.Refusal == DiagnosticRefusal.OutOfProfile));
        Assert.StartsWith($"{reason} is not in Caldril at level 4.", diagnostic.Message, StringComparison.Ordinal);
        // A view checks the source placement. A claim checks the assertion itself.
        Assert.Equal(targetType == "Sized" ? "value" : assertion, source[diagnostic.Span.Start..diagnostic.Span.End]);
    }

    [Fact]
    public async Task CheckedAssertionsCanSelectACompatibleUnionMemberOrSubclass()
    {
        var output = await RunAsync("""
            function first(value: number[] | string): number { return (value as number[])[0]; }
            class Base { a = 2; }
            class Derived extends Base { b = 3; }
            function read(value: Base | string): number { return (value as Derived).b; }
            function nominal(value: { a: number } | string): number { return (value as Derived).b; }
            function firstText(value: string[] | number): string | null {
                if (typeof value === "number") return null;
                const texts: readonly (string | null)[] = value;
                return texts[0];
            }
            function noArgument(value: ((input: number | boolean) => number) | string): number {
                if (typeof value !== "function") return -1;
                const call: (input: number) => number = value;
                return call(0);
            }
            console.log(first([4]), read(new Derived()));
            console.log(nominal(new Derived()), firstText(["text"]) ?? "absent");
            console.log(noArgument(() => 7));
            """);
        Assert.Equal("4 3\n3 text\n7\n", output);
    }

    [Fact]
    public async Task BareTypeParameterNonNullAssertionChecksPresence()
    {
        var run = await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, """
            function must<T>(value: T): T { return value!; }
            console.log(must<string>("ok"));
            must<undefined>(undefined);
            """, expectedTrap: "TypeMismatch");
        Assert.Equal(1, run.ExitCode);
        Assert.Equal("ok\n", run.StandardOutput.Replace("\r\n", "\n"));
        Assert.Contains("expected a value of type NonNullable<T>", run.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReturnedMethodOfGenericInterfaceProducesItsInstantiatedResult()
    {
        var output = await RunAsync("""
            interface R<T> { get(): T; }
            function f<T>(r: R<T>): () => T { return r.get; }
            const n = f<number>({ get() { return 42; } });
            const s = f<string>({ get() { return "done"; } });
            console.log(n(), s());
            """);
        Assert.Equal(Lines("42 done"), output);
    }

    [Theory]
    [InlineData("function f(u: unknown): number { return u ? 1 : 0; } console.log(f(0), f(true), f({}), f(null));", "0 1 1 0")]
    [InlineData("interface Sq { kind: \"sq\"; side: number } type S = Sq | { kind: \"c\"; r: number }; class Tile { readonly kind = \"sq\"; constructor(public side: number) {} } const s: S = new Tile(2); console.log(s.kind);", "sq")]
    [InlineData("type U = { kind: \"a\"; n: number } | { kind: \"b\"; n: number }; class K { constructor(public kind: \"a\" | \"b\", public n: number) {} } function f(u: U): number { return u.n; } console.log(f(new K(\"a\", 1)));", "1")]
    public async Task ReadingTheValueDoesNotRequireAWritableView(string source, string expected)
    {
        var run = await Toolchain.RunLevel4Async(source);
        Assert.Equal((0, expected + "\n"), (run.ExitCode, run.StandardOutput));
    }

    [Theory]
    [InlineData("function two(x: unknown): x is 2 { return true; } function f(x: unknown): number { return two(x) ? x : 0; }", "Relying on a user-defined type predicate is not in Caldril at level 4. Use an inline typeof or discriminant check.")]
    [InlineData("function f(u: unknown): () => number { return u as () => number; }", "Asserting that a value is callable is not in Caldril at level 4. Pass a function with a declared signature.")]
    [InlineData("function f(u: unknown): number { return u; }", "TS2322: Type 'unknown' is not assignable to type 'number'.")]
    [InlineData("function f(u: unknown): void { const o = { ...u }; }", "TS2698: Spread types may only be created from object types.")]
    [InlineData("function f(u: unknown): void { const xs = [...u]; }", "TS2488: Type 'unknown' must have a '[Symbol.iterator]()' method that returns an iterator.")]
    [InlineData("type A = { n: number; readonly tag?: 'a' }; type B = { n: number; readonly tag?: 'b' }; class N { n = 1; } const u: B | A = new N();", "Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'N' and the destination is 'A | B'. Declare the optional member in the source type.")]
    [InlineData("type A = { a: number; tag?: string }; type B = { a: number; other?: boolean }; class Both { a = 1; } function f(u: A | B): number { return u.a; } console.log(f(new Both()));", "Assuming an undeclared optional member has the requested type is not in Caldril at level 4. The source type is 'Both' and the destination is 'A | B'. Declare the optional member in the source type.")]
    public async Task WhatTheseRepresentationsRefuse(string source, string message)
    {
        var compilation = await Toolchain.CompileAsync(source);
        Assert.Null(compilation.Image);
        Assert.True(Assert.Single(compilation.Diagnostics.Items).Matches(message));
    }

    [Fact]
    public async Task AnUnknownOperandIsReportedAsUnknown()
    {
        var compilation = await Toolchain.CompileAsync("function f(u: unknown): string { return \"x\" + u; }");
        Assert.Null(compilation.Image);
        var error = Assert.Single(compilation.Diagnostics.Items);
        Assert.Equal(DiagnosticRefusal.OutOfProfile, error.Refusal);
        Assert.Contains("unknown", error.Message);
        Assert.DoesNotContain("`any`", error.Message);
    }
}
