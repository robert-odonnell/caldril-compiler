namespace Caldril.TypeScript.Frontend.Tests;

// The type representations of wave 8 (engineering/typescript-evolution/phase-3/
// 35-type-representations.html): unions with object-type members, nullable object types, generic
// instances and type parameters; object types holding arrays and unions; generic interfaces and
// generic union aliases, alike in every instantiation; arrays of type parameters; fresh array
// literals at the element type they flow into. Expected output follows Caldril's TypeScript profile.
public sealed class TypeRepresentationTests
{
    private static async Task<string> RunAsync(string source, TestLevel level = TestLevel.Level4, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var run = level == TestLevel.Level3
            ? await Toolchain.RunAtLevelAsync(Toolchain.Level3.Value, source, test)
            : await Toolchain.RunLevel4Async(source, test);
        Assert.True(run.ExitCode == 0, $"exit {run.ExitCode}: {run.StandardError}");
        return run.StandardOutput.Replace("\r\n", "\n");
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    // A tagged union of type literals: a `switch` and an `if` on the discriminant narrow to a
    // member, a literal with an omitted optional member is built as its member, and an array of
    // the union holds each literal.
    [Fact]
    public async Task ATaggedUnionOfObjectTypesNarrowsByItsDiscriminant()
    {
        var output = await RunAsync("""
            type Shape =
              | { kind: "circle"; radius: number; label?: string }
              | { kind: "square"; side: number }
              | { kind: "rect"; width: number; height: number };
            function area(s: Shape): number {
              switch (s.kind) {
                case "circle": return 3 * s.radius * s.radius;
                case "square": return s.side * s.side;
                case "rect": return s.width * s.height;
              }
            }
            function describe(s: Shape): string {
              if (s.kind === "circle") {
                return "circle " + s.radius + " " + (s.label ?? "-");
              }
              return s.kind + " " + area(s);
            }
            const shapes: Shape[] = [{ kind: "circle", radius: 2 }, { kind: "square", side: 3 }, { kind: "rect", width: 2, height: 5 }, { kind: "circle", radius: 1, label: "unit" }];
            let total = 0;
            for (const s of shapes) {
              total += area(s);
              console.log(describe(s));
            }
            console.log(total);
            console.log(shapes.map((s) => s.kind).join(","));
            """);
        Assert.Equal(Lines("circle 2 -", "square 9", "rect 10", "circle 1 unit", "34", "circle,square,rect,circle"), output);
    }

    // A recursive tagged union (an array of itself as a member), and `in` on a union of shapes:
    // the member that declares the key, and an optional member's presence.
    [Fact]
    public async Task ARecursiveUnionAndInOnAUnion()
    {
        var output = await RunAsync("""
            type Json = { kind: "num"; value: number } | { kind: "str"; text: string } | { kind: "arr"; items: Json[] };
            function show(j: Json): string {
              switch (j.kind) {
                case "num": return String(j.value);
                case "str": return '"' + j.text + '"';
                case "arr": return "[" + j.items.map(show).join(",") + "]";
              }
            }
            const doc: Json = { kind: "arr", items: [{ kind: "num", value: 1 }, { kind: "arr", items: [{ kind: "str", text: "x" }] }, { kind: "num", value: 2 }] };
            console.log(show(doc));
            type A = { a: number };
            type B = { b: string; c?: number };
            function pick(x: A | B): string {
              if ("a" in x) {
                return "A" + x.a;
              }
              return "B" + x.b + ("c" in x ? "+" : "-");
            }
            console.log(pick({ a: 1 }) + " " + pick({ b: "q" }) + " " + pick({ b: "r", c: 2 }));
            """);
        Assert.Equal(Lines("[1,[\"x\"],2]", "A1 Bq- Br+"), output);
    }

    // `Item | null` as a member and a binding, a class instance into `Sized | null` (the
    // structural conversion through the nullable view), and `?.` with `??` on `Sized | undefined`.
    [Fact]
    public async Task AnObjectTypeMayBeAbsent()
    {
        var output = await RunAsync("""
            interface Item { value: number; next: Item | null }
            let head: Item | null = null;
            for (let i = 1; i <= 4; i++) {
              head = { value: i, next: head };
            }
            let sum = 0;
            const seen: number[] = [];
            for (let n = head; n !== null; n = n.next) {
              sum += n.value;
              seen.push(n.value);
            }
            console.log(sum, seen.join(" "));
            interface Sized { size: number }
            class Box { size = 7; }
            let s: Sized | null = new Box();
            console.log(s === null ? -1 : s.size);
            s = null;
            console.log(s === null);
            function sizeOf(x: Sized | undefined): number {
              return x?.size ?? -2;
            }
            console.log(sizeOf(new Box()), sizeOf(undefined), sizeOf({ size: 3 }));
            """);
        Assert.Equal(Lines("10 4 3 2 1", "7", "true", "7 -2 3"), output);
    }

    // Array, union and optional array members of object types: the array a member holds is the
    // same array (a push through the member is seen by a later read).
    [Fact]
    public async Task AnObjectTypeHoldsArraysAndUnions()
    {
        var output = await RunAsync("""
            interface Rule { name: string; born: number[]; survives: number[] }
            const life: Rule = { name: "B3/S23", born: [3], survives: [2, 3] };
            const high: Rule = { name: "B36/S23", born: [3, 6], survives: [2, 3] };
            function check(rule: Rule, alive: boolean, neighbours: number): boolean {
              return alive ? rule.survives.includes(neighbours) : rule.born.includes(neighbours);
            }
            console.log(check(life, false, 6), check(high, false, 6), check(life, true, 2));
            high.born.push(8);
            console.log(high.born.length, high.name, high.born.join(","));
            type Statement = { owner: string; lines: string[]; balance: number | string; note?: string[] };
            function statement(owner: string): Statement {
              return { owner, lines: ["opened", "deposit 10"], balance: 10 };
            }
            const st = statement("ann");
            st.lines.push("withdraw 3");
            console.log(st.owner + ": " + st.lines.join("; ") + " (" + st.balance + ") " + (st.note === undefined));
            """);
        Assert.Equal(Lines("false true true", "3 B36/S23 3,6,8", "ann: opened; deposit 10; withdraw 3 (10) true"), output);
    }

    // `ListNode<T> | null` fields, `T | undefined` results from `return undefined`, `?.` and `??`,
    // at number and at string.
    [Fact]
    public async Task AGenericClassHoldsANullableInstanceAndANullableTypeParameter()
    {
        var output = await RunAsync("""
            class ListNode<T> {
              next: ListNode<T> | null = null;
              constructor(public value: T) {}
            }
            class Stack<T> {
              private head: ListNode<T> | null = null;
              private count = 0;
              push(value: T): void {
                const node = new ListNode(value);
                node.next = this.head;
                this.head = node;
                this.count++;
              }
              pop(): T | undefined {
                const node = this.head;
                if (node === null) {
                  return undefined;
                }
                this.head = node.next;
                this.count--;
                return node.value;
              }
              peek(): T | undefined {
                return this.head?.value;
              }
              first(fallback: T): T {
                return this.peek() ?? fallback;
              }
              get size(): number {
                return this.count;
              }
            }
            const numbers = new Stack<number>();
            console.log(numbers.pop() === undefined, numbers.first(-1));
            numbers.push(1);
            numbers.push(2);
            console.log(numbers.peek(), numbers.size, numbers.pop(), numbers.pop(), numbers.pop() === undefined);
            const words = new Stack<string>();
            words.push("a");
            words.push("b");
            console.log(words.first("z") + words.pop() + words.pop() + (words.peek() ?? "-"));
            """);
        Assert.Equal(Lines("true -1", "2 2 2 1 true", "bba-"), output);
    }

    // A generic interface's instantiation passed into generic code, written there, built there and
    // returned, alone and in an array: one shape interface for every instantiation.
    [Fact]
    public async Task AGenericInterfaceCrossesIntoAndOutOfGenericCode()
    {
        var output = await RunAsync("""
            interface Cell<T> { label: string; value: T }
            function show<T>(cell: Cell<T>, text: (value: T) => string): string {
              return cell.label + "=" + text(cell.value);
            }
            function update<T>(cell: Cell<T>, value: T): void {
              cell.value = value;
            }
            function make<T>(label: string, value: T): Cell<T> {
              return { label, value };
            }
            const n: Cell<number> = { label: "n", value: 3 };
            console.log(show(n, (v) => String(v * 2)));
            update(n, 9);
            console.log(n.value + 1);
            const s = make("s", "text");
            console.log(s.value.length, show(s, (v) => v.toUpperCase()));
            function total<T>(cells: Cell<T>[], weight: (value: T) => number): number {
              let sum = 0;
              for (const cell of cells) {
                sum += weight(cell.value);
              }
              return sum;
            }
            const cells: Cell<number>[] = [n, { label: "m", value: 4 }, make("k", 5)];
            console.log(total(cells, (v) => v));
            """);
        Assert.Equal(Lines("n=6", "10", "4 s=TEXT", "18"), output);
    }

    // A binary tree whose nodes are a generic interface built and walked inside a generic class, a
    // closure included, at number and at string.
    [Fact]
    public async Task AGenericInterfaceInsideAGenericClass()
    {
        var output = await RunAsync("""
            interface TreeNode<T> { value: T; left: TreeNode<T> | null; right: TreeNode<T> | null }
            class Tree<T> {
              private root: TreeNode<T> | null = null;
              constructor(private readonly compare: (a: T, b: T) => number) {}
              insert(value: T): void {
                const node: TreeNode<T> = { value, left: null, right: null };
                if (this.root === null) {
                  this.root = node;
                  return;
                }
                let current = this.root;
                while (true) {
                  if (this.compare(value, current.value) < 0) {
                    if (current.left === null) {
                      current.left = node;
                      return;
                    }
                    current = current.left;
                  } else {
                    if (current.right === null) {
                      current.right = node;
                      return;
                    }
                    current = current.right;
                  }
                }
              }
              min(): T | undefined {
                let current = this.root;
                if (current === null) {
                  return undefined;
                }
                while (current.left !== null) {
                  current = current.left;
                }
                return current.value;
              }
              toArray(): T[] {
                const out: T[] = [];
                const walk = (node: TreeNode<T> | null): void => {
                  if (node === null) {
                    return;
                  }
                  walk(node.left);
                  out.push(node.value);
                  walk(node.right);
                };
                walk(this.root);
                return out;
              }
            }
            const numbers = new Tree<number>((a, b) => a - b);
            console.log(numbers.min() === undefined);
            for (const v of [5, 2, 8, 1, 9, 3]) {
              numbers.insert(v);
            }
            console.log(numbers.min(), numbers.toArray().join(" "));
            const words = new Tree<string>((a, b) => (a < b ? -1 : a > b ? 1 : 0));
            for (const w of ["pear", "apple", "fig"]) {
              words.insert(w);
            }
            console.log(words.min() + " " + words.toArray().join(","));
            """, TestLevel.Level3);
        Assert.Equal(Lines("true", "1 1 2 3 5 8 9", "apple apple,fig,pear"), output);
    }

    // `Column<Row>[]` as a parameter property: columns written as literals of `Column<Planet>` are
    // read inside `Table<Row>`, a function-typed member called and an optional member defaulted.
    [Fact]
    public async Task AnArrayOfAGenericInterfaceInAParameterProperty()
    {
        var output = await RunAsync("""
            interface Column<Row> { title: string; width?: number; value: (row: Row) => string }
            class Table<Row> {
              private readonly rows: Row[] = [];
              constructor(private readonly columns: Column<Row>[]) {}
              add(row: Row): void {
                this.rows.push(row);
              }
              render(): string {
                const lines: string[] = [];
                const header: string[] = [];
                for (const column of this.columns) {
                  header.push(column.title.padEnd(column.width ?? 6));
                }
                lines.push(header.join("|"));
                for (const row of this.rows) {
                  const cells: string[] = [];
                  for (const column of this.columns) {
                    cells.push(column.value(row).padEnd(column.width ?? 6));
                  }
                  lines.push(cells.join("|"));
                }
                return lines.join("\n");
              }
            }
            interface Planet { name: string; moons: number }
            const table = new Table<Planet>([
              { title: "name", width: 8, value: (p) => p.name },
              { title: "moons", value: (p) => String(p.moons) },
            ]);
            table.add({ name: "Earth", moons: 1 });
            table.add({ name: "Mars", moons: 2 });
            console.log(table.render());
            """);
        Assert.Equal(Lines("name    |moons ", "Earth   |1     ", "Mars    |2     "), output);
    }

    // `S extends string` members are strings in every instantiation (their carrier), compared and
    // stored by generic code; an optional function member is called.
    [Fact]
    public async Task AMemberTypedByAStringConstrainedParameter()
    {
        var output = await RunAsync("""
            interface Transition<S extends string, E extends string> { from: S; event: E; to: S; guard?: () => boolean }
            class Machine<S extends string, E extends string> {
              private current: S;
              private readonly path: S[];
              constructor(initial: S, private readonly transitions: Transition<S, E>[]) {
                this.current = initial;
                this.path = [initial];
              }
              send(event: E): S {
                for (const t of this.transitions) {
                  if (t.from === this.current && t.event === event && (t.guard === undefined || t.guard())) {
                    this.current = t.to;
                    this.path.push(t.to);
                    break;
                  }
                }
                return this.current;
              }
              history(): readonly S[] {
                return this.path;
              }
            }
            type Light = "red" | "green" | "amber";
            let allowed = false;
            const light = new Machine<Light, "next" | "stop">("red", [
              { from: "red", event: "next", to: "green" },
              { from: "green", event: "next", to: "amber" },
              { from: "amber", event: "next", to: "red", guard: () => allowed },
              { from: "green", event: "stop", to: "red" },
            ]);
            console.log(light.send("next") + " " + light.send("next") + " " + light.send("next"));
            allowed = true;
            console.log(light.send("next") + " " + light.send("stop") + " " + light.history().join(">"));
            """);
        Assert.Equal(Lines("green amber amber", "red red red>green>amber>red"), output);
    }

    // `Result<T, E>`: a generic union of type literals, instantiated at `never` (whose member with
    // an error of type `never` has no values), narrowed in generic code, and a type argument
    // `never`.
    [Fact]
    public async Task AGenericUnionAliasWithNever()
    {
        var output = await RunAsync("""
            type Result<T, E = string> = { ok: true; value: T } | { ok: false; error: E };
            function ok<T>(value: T): Result<T, never> {
              return { ok: true, value };
            }
            function err<E>(error: E): Result<never, E> {
              return { ok: false, error };
            }
            function map<T, U, E>(result: Result<T, E>, fn: (value: T) => U): Result<U, E> {
              return result.ok ? ok(fn(result.value)) : result;
            }
            function unwrapOr<T, E>(result: Result<T, E>, fallback: T): T {
              return result.ok ? result.value : fallback;
            }
            function parse(text: string): Result<number> {
              const n = parseInt(text);
              return n === n ? ok(n) : err("not a number: " + text);
            }
            const good = parse("21");
            const bad = parse("x");
            console.log(unwrapOr(map(good, (n) => n * 2), -1), unwrapOr(map(bad, (n) => n * 2), -1));
            if (!bad.ok) {
              console.log(bad.error);
            }
            const lengths = map(ok("abc"), (s) => s.length);
            console.log(lengths.ok ? lengths.value : -1);
            """);
        Assert.Equal(Lines("42 -1", "not a number: x", "3"), output);
    }

    // A fresh empty array where `readonly number[]` is expected, arrays of a type parameter read,
    // pushed and returned by generic code, and an array of a type literal returned as the same
    // written type.
    [Fact]
    public async Task ArraysOfTypeParametersAndFreshArrays()
    {
        var output = await RunAsync("""
            function sum(xs: readonly number[]): number {
              let s = 0;
              for (const x of xs) {
                s += x;
              }
              return s;
            }
            console.log(sum([]), sum([1, 2]));
            function count<T>(xs: readonly T[]): number {
              return xs.length;
            }
            console.log(count<number>([]), count(["a", "b"]));
            function bins(): { from: number; to: number; count: number }[] {
              const out: { from: number; to: number; count: number }[] = [];
              for (let i = 0; i < 3; i++) {
                out.push({ from: i, to: i + 1, count: i * 2 });
              }
              return out;
            }
            const b = bins();
            console.log(b.length, b[2].count, b[1].from);
            function collect<T>(items: T[], keep: (item: T) => boolean): T[] {
              const out: T[] = [];
              for (let i = 0; i < items.length; i++) {
                if (keep(items[i])) {
                  out.push(items[i]);
                }
              }
              return out;
            }
            console.log(collect([1, 2, 3, 4], (n) => n % 2 === 0).join(",") + " " + collect(["a", "bb", "c"], (s) => s.length === 1).join(""));
            """, TestLevel.Level3);
        Assert.Equal(Lines("0 3", "0 2", "3 4 1", "2,4 ac"), output);
    }

    // A conditional of a class instance and an object literal, and a function returning a number
    // or a literal: their union is carried as an object, tested by `instanceof` and `typeof`.
    [Fact]
    public async Task AConditionalOfAClassAndALiteralJoinsAtTheirUnion()
    {
        var output = await RunAsync("""
            class Dog { name = "rex"; }
            const pick = (b: boolean) => (b ? new Dog() : { age: 3 });
            const d = pick(true);
            const o = pick(false);
            console.log(d instanceof Dog, o instanceof Dog, typeof d);
            function f(b: boolean) {
              if (b) {
                return 1;
              }
              return { x: 2 };
            }
            const r = f(false);
            console.log(typeof r === "number" ? r : r.x);
            const n = 1;
            const v = n > 0 ? n : { x: n };
            console.log(typeof v);
            """);
        Assert.Equal(Lines("true false object", "2", "number"), output);
    }

    // A method returning `this`, declared or inferred, called on an instance of a derived class:
    // the result is the receiver, narrowed to the receiver's class, and chained calls on a generic
    // class keep its instantiation.
    [Fact]
    public async Task AMethodReturningThisReturnsTheReceiversClass()
    {
        var output = await RunAsync("""
            class A {
              v = 1;
              self() {
                return this;
              }
              bump(): this {
                this.v++;
                return this;
              }
            }
            class B extends A {
              w = 2;
            }
            console.log(new B().self().w);
            const b = new B();
            console.log(b.bump().bump().w, b.v);
            class Builder<T> {
              private readonly items: T[] = [];
              add(item: T): this {
                this.items.push(item);
                return this;
              }
              get count(): number {
                return this.items.length;
              }
            }
            console.log(new Builder<string>().add("a").add("b").count);
            """);
        Assert.Equal(Lines("2", "2 3", "2"), output);
    }

    // `instanceof` on a value of an interface type narrows it to a class implementing it: the
    // value is the instance's raw handle, cast to the class.
    [Fact]
    public async Task InstanceofNarrowsAViewToAClass()
    {
        var output = await RunAsync("""
            interface Shape {
              readonly name: string;
              area(): number;
            }
            class Square implements Shape {
              readonly name = "square";
              constructor(readonly side: number) {}
              area(): number {
                return this.side * this.side;
              }
            }
            class Circle implements Shape {
              readonly name = "circle";
              constructor(readonly radius: number) {}
              area(): number {
                return 3 * this.radius * this.radius;
              }
            }
            const shapes: Shape[] = [new Square(2), new Circle(1), new Square(3)];
            for (const shape of shapes) {
              const extra = shape instanceof Square ? " side " + shape.side : "";
              console.log(shape.name + " " + shape.area() + extra);
            }
            function largestSquare(all: readonly Shape[]): number {
              let best = 0;
              for (const s of all) {
                if (s instanceof Square && s.side > best) {
                  best = s.side;
                }
              }
              return best;
            }
            console.log(largestSquare(shapes));
            """);
        Assert.Equal(Lines("square 4 side 2", "circle 3", "square 9 side 3", "3"), output);
    }

    // A generic interface as a generic class's type argument and inside another generic interface,
    // a generic union alias of a type literal with no members of its own beside its tag, and
    // promises of views (nullable or not) across awaits.
    [Fact]
    public async Task GenericInterfacesNestAndAPromiseHoldsAView()
    {
        var output = await RunAsync("""
            interface Cell<T> { value: T }
            class Box<T> { constructor(public item: T) {} }
            const b = new Box<Cell<number>>({ value: 4 });
            console.log(b.item.value);
            interface Pair<A, B> { first: A; second: B }
            function swap<A, B>(p: Pair<A, B>): Pair<B, A> { return { first: p.second, second: p.first }; }
            const s = swap({ first: 1, second: "x" });
            console.log(s.first + s.second);
            interface Wrapper<T> { inner: Cell<T>; tag: string }
            function unwrap<T>(w: Wrapper<T>): T { return w.inner.value; }
            console.log(unwrap({ inner: { value: true }, tag: "t" }));
            type Maybe<T> = { some: true; value: T } | { some: false };
            function get<T>(m: Maybe<T>, d: T): T { return m.some ? m.value : d; }
            console.log(get<number>({ some: false }, 5), get({ some: true, value: 6 }, 5));
            async function later(): Promise<Cell<string> | null> { return { value: "async" }; }
            const c = await later();
            console.log(c === null ? "none" : c.value);
            interface Doc { id: number; text: string }
            async function fetchDoc(id: number): Promise<Doc> { return { id, text: "doc" + id }; }
            async function all(): Promise<number> { const a = await fetchDoc(1); const b = await fetchDoc(2); return a.id + b.id; }
            console.log(await all(), (await fetchDoc(3)).text);
            """);
        Assert.Equal(Lines("4", "x1", "true", "5 6", "async", "3 doc3"), output);
    }

    // Members of `Map`, `Set`, an optional function type and a union; an optional member typed by
    // a type parameter, defaulted by `??` in generic code; and an array of arrays of a type
    // parameter.
    [Fact]
    public async Task AnObjectTypeHoldsCollectionsAndOptionalGenericMembers()
    {
        var output = await RunAsync("""
            interface State { counts: Map<string, number>; tags: Set<string>; onChange?: (n: number) => void; value: number | string }
            const st: State = { counts: new Map<string, number>(), tags: new Set<string>(), value: "v" };
            st.counts.set("a", 1);
            st.tags.add("x");
            console.log(st.counts.get("a"), st.tags.has("x"), st.onChange === undefined, typeof st.value);
            st.onChange = (n) => console.log("changed", n);
            if (st.onChange !== undefined) st.onChange(5);
            interface Opt<T> { value?: T; label: string }
            function valueOr<T>(o: Opt<T>, d: T): T { return o.value ?? d; }
            console.log(valueOr({ label: "a" }, 3), valueOr({ label: "b", value: 4 }, 3));
            function levels<T>(xs: T[]): T[][] { const out: T[][] = []; out.push(xs); out.push([xs[0]]); return out; }
            const lv = levels([1, 2, 3]);
            console.log(lv.length, lv[0].length, lv[1][0]);
            """, TestLevel.Level3);
        Assert.Equal(Lines("1 true true string", "changed 5", "3 4", "2 3 1"), output);
    }

    // A literal that several members of a union without a discriminant take is built as the one
    // that declares every member it writes, and `in` then narrows to it.
    [Fact]
    public async Task ALiteralUnderAUnionWithoutADiscriminantIsTheMemberDeclaringItsKeys()
    {
        var output = await RunAsync("""
            type Entry = { readonly name: string; readonly size?: number } | { readonly name: string; readonly children?: readonly Entry[] };
            function childCount(e: Entry): number {
              if ("children" in e && e.children !== undefined) {
                return e.children.length;
              }
              return 0;
            }
            function sizeOf(e: Entry): number {
              return "size" in e ? e.size ?? 0 : -1;
            }
            const file: Entry = { name: "a.txt", size: 3 };
            const dir: Entry = { name: "src", children: [file, { name: "b.txt", size: 5 }] };
            console.log(childCount(file), childCount(dir), sizeOf(file), sizeOf(dir));
            console.log(file.name + " " + dir.name);
            """);
        Assert.Equal(Lines("0 2 3 -1", "a.txt src"), output);
    }

    [Fact]
    public async Task ALiteralFittingBothMembersHasOnlyItsOwnKeys()
    {
        var output = await RunAsync("""
            type U = { a: number; b?: string } | { a: number; c?: boolean };
            const u: U = { a: 1 };
            console.log(u.a, "b" in u, "c" in u);
            """);
        Assert.Equal("1 false false\n", output);
    }

    [Fact]
    public async Task AnAwaitedLiteralKeepsItsOwnShape()
    {
        var run = await Toolchain.CompileAndRunAsync("""
            async function f(): Promise<number> { const u = await { a: 1 }; return u.a; }
            console.log(await f());
            """, nameof(AnAwaitedLiteralKeepsItsOwnShape));
        Assert.Equal("1", run.StandardOutput.Trim());
    }
}
